"""Model-assisted labeling workspace with review and persistent edit history."""

from copy import deepcopy
import json
from pathlib import Path
import tempfile
from uuid import uuid4

from PySide6.QtCore import QThreadPool, Qt, QPointF, Signal
from PySide6.QtGui import QUndoCommand, QUndoStack, QColor, QIcon, QPixmap
from PySide6.QtWidgets import QFileDialog, QListWidgetItem, QMessageBox, QWidget

from floorplan_app.core.config import DEFAULT_OUTPUT_DIR
from floorplan_app.services.annotations import AnnotationDocument, CLASS_COLORS, LABELS, new_region, region_path, stroke_path, semantic_layer
from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter
from floorplan_app.services.validator import ImageValidationService
from floorplan_app.workers.pipeline_worker import PipelineWorker


class DocumentEdit(QUndoCommand):
    def __init__(self, panel, after, title):
        super().__init__(title)
        self.panel = panel
        self.before = deepcopy(panel.document)
        self.after = deepcopy(after)

    def redo(self):
        self.panel.document = deepcopy(self.after)
        self.panel.refresh()

    def undo(self):
        self.panel.document = deepcopy(self.before)
        self.panel.refresh()


class AnnotationPanel(QWidget):
    workspace_changed = Signal()

    def __init__(self, parent=None):
        super().__init__(parent)
        self.document = None
        self.document_path = None
        self.worker = None
        self._new_region = False
        self.history = QUndoStack(self)
        self._build_ui()
        self.history.cleanChanged.connect(self.refresh_status)
        self.history.indexChanged.connect(self.refresh_status)
        self.history.canUndoChanged.connect(self.refresh_history)
        self.history.canRedoChanged.connect(self.refresh_history)
        self.refresh()

    def _build_ui(self):
        from floorplan_app.ui.annotation_layout import build_annotation_layout
        build_annotation_layout(self)

    def show_notice(self, message):
        self.status.setText(message)

    def refresh_status(self, *args):
        if not self.document:
            self.status.setText('Bir plan aç veya kayıtlı etiket çalışmasına devam et.')
        elif self.worker:
            return
        else:
            state = 'İncelendi' if self.document.reviewed else 'Taslak'
            dirty = ' • Kaydedilmemiş değişiklik' if not self.history.isClean() else ''
            self.status.setText(f'{Path(self.document.image["path"]).name} • {state} • '
                                f'{len(self.document.regions)} bölge{dirty}')

    def refresh(self):
        enabled = self.document is not None and self.worker is None
        for widget in (self.save_button, self.save_as_button, self.predict_button,
                       self.review_button, self.apply_button, self.delete_button,
                       self.class_combo, self.tool_combo, self.source_edit, self.project_edit):
            widget.setEnabled(enabled)
        self.open_image_button.setEnabled(self.worker is None)
        self.open_labels_button.setEnabled(self.worker is None)
        self.canvas.setEnabled(enabled)
        self.change_tool_controls()
        self.undo_action.setEnabled(enabled and self.history.canUndo())
        self.redo_action.setEnabled(enabled and self.history.canRedo())
        self.export_button.setEnabled(enabled and self.document.reviewed)
        self.region_list.blockSignals(True)
        self.region_list.clear()
        if self.document:
            self.canvas.set_regions(self.document.regions)
            for index, region in enumerate(self.document.regions):
                item = QListWidgetItem(f'{index+1}. {LABELS[(region["category"], region["class_id"])]}')
                item.setData(Qt.ItemDataRole.UserRole, region['id'])
                swatch = QPixmap(14, 14)
                swatch.fill(QColor(CLASS_COLORS[(region['category'], region['class_id'])]))
                item.setIcon(QIcon(swatch))
                self.region_list.addItem(item)
                if region['id'] == self.canvas.selected_id:
                    self.region_list.setCurrentItem(item)
            self.source_edit.setText(self.document.source)
            self.project_edit.setText(self.document.project)
        self.region_list.blockSignals(False)
        self.sync_selection(self.canvas.selected_id)
        self.refresh_status()
        self.new_region_button.setEnabled(enabled)
        for button in self.tool_buttons.values():
            button.setEnabled(enabled)
        self.class_list.setEnabled(enabled)
        self.file_title.setText(Path(self.document.image["path"]).name if self.document else "Etiketleme çalışma alanı")
        self.file_title.setToolTip(self.document.image['path'] if self.document else '')
        self.workspace_changed.emit()

    def change_label(self):
        if hasattr(self, 'canvas') and self.class_combo.currentData() is not None:
            self.canvas.label = self.class_combo.currentData()
            self.canvas.redraw()

    def refresh_history(self, *args):
        enabled = self.worker is None and self.document is not None
        self.undo_action.setEnabled(enabled and self.history.canUndo())
        self.redo_action.setEnabled(enabled and self.history.canRedo())
        self.undo_action.setToolTip(self.history.undoText() or 'Geri al')
        self.redo_action.setToolTip(self.history.redoText() or 'Yinele')

    def navigate_history(self, redo):
        self.canvas.cancel_drawing()
        if redo:
            self.history.redo()
        else:
            self.history.undo()

    def change_tool(self):
        if self.tool_combo.currentData() is None:
            return
        self.canvas.set_tool(self.tool_combo.currentData())
        self.tool_buttons[self.tool_combo.currentData()].setChecked(True)
        descriptions = {
            'select': 'Seçim: bölgeye tıkla. Sınıfını soldan değiştir veya bölgeyi sil. Eski sınır noktalarını sürükleyebilirsin.',
            'brush': 'Fırça: sınıfı seç ve sol tuşa basılı tutarak boya. Çap, özgün görselin pikselidir. Ayrı oda için Yeni bölge seç.',
            'eraser': 'Silgi: basılı tutarak seçili sınıfın grubundaki etiketleri sil. Oda / duvar / kapı-pencere grupları ayrıdır.',
            'rectangle': 'Dikdörtgen: bir köşeden karşı köşeye basılı tutarak sürükle, bırakınca etiket oluşur.',
            'pan': 'Kaydırma: sol tuşa basılı tutarak planı kaydır.',
        }
        self.tool_help.setText(descriptions[self.tool_combo.currentData()])
        self.change_tool_controls()

    def change_tool_controls(self):
        enabled = self.document is not None and self.worker is None and self.tool_combo.currentData() in ('brush', 'eraser')
        self.brush_size.setEnabled(enabled)
        self.brush_slider.setEnabled(enabled)

    def change_brush_size(self, value):
        self.canvas.brush_diameter = value
        self.canvas.redraw()

    def start_region(self):
        self.canvas.cancel_drawing()
        self._new_region = True
        self.canvas.select_region('')
        self.show_notice('Yeni bölge: sınıfı seçip fırçayla boya veya dikdörtgen çiz.')

    def commit_stroke(self, stroke):
        if not self.document or self.worker:
            return
        regions = deepcopy(self.document.regions)
        key = self.class_combo.currentData()
        shape = stroke_path(stroke)
        target = None
        if stroke['mode'] == 'add':
            if not self._new_region:
                target = next((r for r in regions if r['id'] == self.canvas.selected_id
                               and (r['category'], r['class_id']) == key), None)
                if target is None:
                    target = next((r for r in reversed(regions) if (r['category'], r['class_id']) == key
                                   and region_path(r).contains(QPointF(*stroke['points'][0]))), None)
            if target is None:
                target = new_region(*key, [])
                regions.append(target)
            target.setdefault('edits', []).append(deepcopy(stroke))
            self.canvas.selected_id = target['id']
        for region in regions:
            if region is target or semantic_layer(region['category']) != semantic_layer(key[0]):
                continue
            if region_path(region).intersects(shape):
                subtraction = deepcopy(stroke)
                subtraction['mode'] = 'subtract'
                region.setdefault('edits', []).append(subtraction)
        regions = [r for r in regions if not region_path(r).isEmpty()]
        self._new_region = False
        self.commit_regions(regions)

    def toggle_layer(self, category, checked):
        if checked:
            self.canvas.visible_categories.add(category)
        else:
            self.canvas.visible_categories.discard(category)
        self.canvas.redraw()

    def change_opacity(self, value):
        self.canvas.opacity = value / 100
        self.canvas.redraw()

    def select_list_region(self, item, previous):
        if item:
            self.canvas.select_region(item.data(Qt.ItemDataRole.UserRole))

    def sync_selection(self, region_id):
        self.region_list.blockSignals(True)
        for i in range(self.region_list.count()):
            item = self.region_list.item(i)
            item.setSelected(item.data(Qt.ItemDataRole.UserRole) == region_id)
        self.region_list.blockSignals(False)
        region = next((r for r in self.canvas.regions if r['id'] == region_id), None)
        self.selection_label.setText('Bölge seçilmedi' if not region else
                                    f'{LABELS[(region["category"], region["class_id"])]}\n'
                                    f'Kimlik: {region_id[:10]}\n{len(region["points"])} dış sınır noktası\n'
                                    f'{len(region.get("holes", []))} iç boşluk')

    def commit_regions(self, regions):
        if not self.document or self.worker:
            return
        candidate = deepcopy(self.document)
        candidate.regions = regions
        candidate.reviewed = False
        try:
            candidate.validate()
        except (ValueError, KeyError, TypeError) as exc:
            self.canvas.set_regions(self.document.regions)
            self.show_notice(str(exc))
            return
        if candidate.regions != self.document.regions:
            self._new_region = False
            self.history.push(DocumentEdit(self, candidate, 'Etiketleri düzenle'))

    def apply_label(self):
        regions = deepcopy(self.document.regions)
        for region in regions:
            if region['id'] == self.canvas.selected_id:
                region['category'], region['class_id'] = self.class_combo.currentData()
        self.commit_regions(regions)

    def commit_metadata(self):
        if not self.document or self.worker:
            return
        if (self.source_edit.text(), self.project_edit.text()) != (self.document.source, self.document.project):
            candidate = deepcopy(self.document)
            candidate.source, candidate.project = self.source_edit.text(), self.project_edit.text()
            candidate.reviewed = False
            self.history.push(DocumentEdit(self, candidate, 'Kaynak bilgisini düzenle'))

    def can_leave(self):
        if self.worker:
            QMessageBox.information(self, 'Tahmin çalışıyor', 'İşlem tamamlandığında pencereyi kapatabilirsin.')
            return False
        if self.canvas._points or self.canvas._rectangle_start is not None or self.canvas._stroke is not None:
            QMessageBox.information(self, 'Yarım çizim', 'Önce fare tuşunu bırak veya Esc ile çizimi iptal et.')
            return False
        self.commit_metadata()
        if self.history.isClean():
            return True
        choice = QMessageBox.question(self, 'Kaydedilmemiş etiketler', 'Değişiklikleri kaydetmek ister misin?',
                                      QMessageBox.StandardButton.Save | QMessageBox.StandardButton.Discard | QMessageBox.StandardButton.Cancel,
                                      QMessageBox.StandardButton.Save)
        return choice == QMessageBox.StandardButton.Discard or (choice == QMessageBox.StandardButton.Save and self.save())

    def open_image(self):
        if not self.can_leave():
            return
        path, _ = QFileDialog.getOpenFileName(self, 'Etiketlenecek plan', '', 'Plan (*.png *.jpg *.jpeg *.bmp *.tiff)')
        if path:
            self.load_image(Path(path), check_dirty=False)

    def load_image(self, path, check_dirty=True):
        if check_dirty and not self.can_leave():
            return False
        result = ImageValidationService.validate_image_file(path)
        if not result.is_valid:
            self.show_error(result.error_message)
            return False
        try:
            candidate = AnnotationDocument.create(path)
            if not self.canvas.load_image(Path(path)):
                raise ValueError('Plan görüntülenemedi.')
            self.document = candidate
            self._new_region = False
            self.document_path = None
            self.history.clear()
            self.refresh()
            return True
        except (OSError, ValueError) as exc:
            self.show_error(str(exc))
            return False

    def open_labels(self):
        if not self.can_leave():
            return
        path, _ = QFileDialog.getOpenFileName(self, 'Etiket çalışmasını aç', '', 'Etiket (*.json)')
        if not path:
            return
        try:
            label_path = Path(path)
            if label_path.stat().st_size > 20_000_000:
                raise ValueError('Etiket dosyası çok büyük.')
            data = json.loads(label_path.read_text(encoding='utf-8'))
            if not isinstance(data, dict):
                raise ValueError('Geçersiz etiket dosyası.')
            image = Path(data['image']['path'])
            if not image.is_absolute():
                image = label_path.parent / image
            if not image.is_file():
                selected, _ = QFileDialog.getOpenFileName(self, 'Bu etiketin özgün görselini seç')
                if not selected:
                    return
                image = Path(selected)
            validation = ImageValidationService.validate_image_file(image)
            if not validation.is_valid:
                raise ValueError(validation.error_message)
            candidate = AnnotationDocument.from_dict(data, image)
            if not self.canvas.load_image(image):
                raise ValueError('Plan görüntülenemedi.')
            self.document, self.document_path = candidate, label_path
            self._new_region = False
            self.history.clear()
            self.refresh()
        except (OSError, ValueError, KeyError, TypeError, IndexError) as exc:
            self.show_error(str(exc))

    def save(self, checked=False, save_as=False):
        if not self.document:
            return False
        if self.canvas._points or self.canvas._rectangle_start is not None or self.canvas._stroke is not None:
            self.show_notice('Önce çizimi bitir veya Esc ile iptal et.')
            return False
        self.commit_metadata()
        path = self.document_path
        if path is None or save_as:
            selected, _ = QFileDialog.getSaveFileName(self, 'Etiketleri kaydet',
                str(path or Path(self.document.image['path']).with_suffix('.labels.json')), 'Etiket (*.json)')
            if not selected:
                return False
            path = Path(selected)
        try:
            self.document.save(path)
            self.document_path = path
            self.history.setClean()
            self.refresh_status()
            return True
        except (OSError, ValueError) as exc:
            self.show_error(str(exc))
            return False

    def review(self):
        if self.canvas._points or self.canvas._rectangle_start is not None or self.canvas._stroke is not None:
            self.show_notice('Önce çizimi tamamla.')
            return
        try:
            errors = self.document.review_errors()
            if errors:
                self.show_notice(' • '.join(errors))
                return
            if QMessageBox.question(self, 'İnceleme onayı', 'Tüm planı ve etiketleri kontrol ettiğini onaylıyor musun?') != QMessageBox.StandardButton.Yes:
                return
            candidate = deepcopy(self.document)
            candidate.reviewed = True
            self.history.push(DocumentEdit(self, candidate, 'Planı incelendi olarak işaretle'))
        except ValueError as exc:
            self.show_error(str(exc))

    def export(self):
        if self.canvas._points or self.canvas._rectangle_start is not None or self.canvas._stroke is not None:
            self.show_notice('Önce çizimi bitir veya Esc ile iptal et.')
            return
        self.commit_metadata()
        if not self.document or not self.document.reviewed:
            self.show_notice('Önce etiketleri inceleyip onayla.')
            return
        folder = QFileDialog.getExistingDirectory(self, 'Maske çıktısının üst klasörünü seç')
        if folder:
            try:
                destination = Path(folder) / ('labels-' + uuid4().hex[:12])
                self.document.export_masks(destination)
                self.show_notice(f'Maskeler kaydedildi: {destination}')
            except (OSError, ValueError) as exc:
                self.show_error(str(exc))

    def predict(self):
        if not self.document or self.worker:
            return
        if self.canvas._points or self.canvas._rectangle_start is not None or self.canvas._stroke is not None:
            self.show_notice('Önce çizimi tamamla.')
            return
        if self.document.regions and QMessageBox.question(self, 'Tahmini yeniden oluştur',
                'Düzenlenen bölgeler yeni tahminle değiştirilecek. Geri al ile dönebilirsin. Devam edilsin mi?') != QMessageBox.StandardButton.Yes:
            return
        DEFAULT_OUTPUT_DIR.mkdir(exist_ok=True, parents=True)
        output = Path(tempfile.mkdtemp(prefix='label-prediction-', dir=DEFAULT_OUTPUT_DIR))
        self.worker = PipelineWorker(CubiCasaRuntimeAdapter(model="hybrid"), Path(self.document.image['path']), output)
        self.worker.signals.progress.connect(lambda percent, message: self.show_notice(f'Tahmin hazırlanıyor • %{percent} • {message}'))
        self.worker.signals.finished.connect(self.prediction_finished)
        self.worker.signals.error.connect(self.prediction_failed)
        self.worker.signals.cancelled.connect(lambda: self.prediction_failed('Tahmin iptal edildi.'))
        self.refresh()
        QThreadPool.globalInstance().start(self.worker)

    def prediction_finished(self, result):
        self.worker = None
        try:
            path = next(p for p in result.output_files if p.name.endswith('_annotations.json'))
            data = json.loads(path.read_text(encoding='utf-8'))
            candidate = AnnotationDocument.from_dict(data, self.document.image['path'])
            candidate.source, candidate.project = self.document.source, self.document.project
            # Keep the first model draft even after later prediction requests.
            if self.document.prediction:
                candidate.initial_prediction = deepcopy(self.document.initial_prediction)
                candidate.prediction = deepcopy(self.document.prediction)
            self.history.push(DocumentEdit(self, candidate, 'Model tahminini getir'))
        except (OSError, ValueError, KeyError, TypeError, StopIteration) as exc:
            self.show_error(str(exc))
        self.refresh()

    def prediction_failed(self, message):
        self.worker = None
        self.refresh()
        self.show_error(message)

    def show_error(self, message):
        QMessageBox.warning(self, 'Etiketleme', str(message))
