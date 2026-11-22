"""Regression checks for source-coordinate editing and reviewable label files."""

from copy import deepcopy
import json

from PIL import Image
import pytest
from PySide6.QtCore import QPoint, QPointF, Qt
from PySide6.QtWidgets import QFileDialog, QMessageBox

from floorplan_app.services.annotations import AnnotationDocument, new_region, LABELS
from floorplan_app.ui.annotation_panel import AnnotationPanel


@pytest.fixture
def plan(tmp_path):
    path = tmp_path / 'dikdörtgen plan.png'
    Image.new('RGB', (320, 160), 'white').save(path)
    return path


def test_roundtrip_identity_holes_and_partial_masks(qapp, plan, tmp_path):
    doc = AnnotationDocument.create(plan)
    room = new_region('room', 5, [[10, 10], [140, 10], [140, 140], [10, 140]])
    room['holes'] = [[[50, 50], [80, 50], [80, 80], [50, 80]]]
    other = new_region('room', 5, [[180, 10], [300, 10], [300, 140], [180, 140]])
    doc.regions = [room, other]
    doc.initial_prediction = deepcopy(doc.regions)
    doc.reviewed = True
    labels = tmp_path / 'labels.json'
    doc.save(labels)
    loaded = AnnotationDocument.from_dict(json.loads(labels.read_text(encoding='utf-8')), plan)
    assert loaded.to_dict() == doc.to_dict()
    loaded.export_masks(tmp_path / 'masks')
    with Image.open(tmp_path / 'masks/rooms.png') as mask:
        assert mask.size == (320, 160)
        assert mask.getpixel((30, 30)) == 5
        assert mask.getpixel((60, 60)) == 255
        assert mask.getpixel((160, 100)) == 255
    with Image.open(tmp_path / 'masks/room_instances.png') as mask:
        assert mask.getpixel((30, 30)) != mask.getpixel((200, 30))
        assert mask.getpixel((60, 60)) == 0
    Image.new('RGB', (320, 160), 'black').save(plan)
    with pytest.raises(ValueError, match='eşleşmiyor'):
        AnnotationDocument.from_dict(doc.to_dict(), plan)


def test_invalid_regions_and_review_gates(plan):
    doc = AnnotationDocument.create(plan)
    doc.regions = [new_region('room', 4, [[10, 10], [200, 140], [10, 140], [200, 10]])]
    with pytest.raises(ValueError):
        doc.validate()
    doc.regions = [new_region('room', 4, [[10, 10], [150, 10], [150, 100], [10, 100]]),
                   new_region('room', 5, [[100, 10], [200, 10], [200, 100], [100, 100]])]
    assert any('örtüşüyor' in error for error in doc.review_errors())
    doc.regions = [new_region('ignore', 255, [[10, 10], [20, 10], [20, 20]])]
    assert doc.review_errors()
    with pytest.raises(ValueError):
        AnnotationDocument.from_dict([], plan)
    doc.regions = [None]
    with pytest.raises(ValueError):
        doc.validate()


def test_canvas_rectangle_move_undo_and_reopen(qtbot, plan, tmp_path, monkeypatch):
    panel = AnnotationPanel()
    qtbot.addWidget(panel)
    panel.resize(1250, 720)
    panel.show()
    assert panel.load_image(plan)
    qtbot.wait(30)
    canvas = panel.canvas
    panel.tool_combo.setCurrentIndex(panel.tool_combo.findData('rectangle'))
    canvas.label = ('room', 5)
    start = canvas.mapFromScene(QPointF(30, 30))
    end = canvas.mapFromScene(QPointF(130, 120))
    qtbot.mousePress(canvas.viewport(), Qt.MouseButton.LeftButton, pos=start)
    qtbot.mouseMove(canvas.viewport(), end)
    qtbot.mouseRelease(canvas.viewport(), Qt.MouseButton.LeftButton, pos=end)
    assert len(panel.document.regions) == 1
    region_id = panel.document.regions[0]['id']
    original = deepcopy(panel.document.regions)
    panel.tool_combo.setCurrentIndex(0)
    panel.canvas.select_region(region_id)
    first = canvas.mapFromScene(QPointF(*original[0]['points'][0]))
    shifted = first + QPoint(12, 8)
    qtbot.mousePress(canvas.viewport(), Qt.MouseButton.LeftButton, pos=first)
    qtbot.mouseMove(canvas.viewport(), shifted)
    qtbot.mouseRelease(canvas.viewport(), Qt.MouseButton.LeftButton, pos=shifted)
    assert panel.document.regions != original
    panel.history.undo()
    assert panel.document.regions == original
    monkeypatch.setattr(QMessageBox, 'question', lambda *args: QMessageBox.StandardButton.Yes)
    panel.review()
    assert panel.document.reviewed
    output = tmp_path / 'edit.json'
    monkeypatch.setattr(QFileDialog, 'getSaveFileName', lambda *args: (str(output), ''))
    assert panel.save()
    panel.apply_label()
    assert not panel.document.reviewed
    panel.history.undo()
    assert panel.document.reviewed
    panel.history.setClean()
    monkeypatch.setattr(QFileDialog, 'getOpenFileName', lambda *args: (str(output), ''))
    panel.open_labels()
    assert panel.document.reviewed and panel.document.regions == original
    assert panel.history.isClean()


def test_prediction_result_keeps_initial_and_can_undo(qtbot, plan, tmp_path):
    from floorplan_app.services.pipeline.base import PipelineResult
    panel = AnnotationPanel()
    qtbot.addWidget(panel)
    assert panel.load_image(plan)
    draft = AnnotationDocument.create(plan)
    draft.regions = [new_region('wall', 2, [[10, 10], [300, 10], [300, 18], [10, 18]])]
    draft.initial_prediction = deepcopy(draft.regions)
    draft.prediction = {'model_input_size': 512}
    file = tmp_path / 'plan_annotations.json'
    draft.save(file)
    panel.prediction_finished(PipelineResult(True, [file]))
    assert panel.document.initial_prediction == draft.regions
    original = deepcopy(panel.document.initial_prediction)
    panel.canvas.select_region(panel.document.regions[0]['id'])
    panel.canvas.delete_selected()
    assert not panel.document.regions and panel.document.initial_prediction == original
    panel.history.undo()
    assert panel.document.regions == original
    panel.history.setClean()


def test_rectangle_vertex_edit_and_unfinished_export(qtbot, plan, monkeypatch):
    panel = AnnotationPanel()
    qtbot.addWidget(panel)
    panel.resize(1250, 720)
    panel.show()
    panel.load_image(plan)
    qtbot.wait(30)
    canvas = panel.canvas
    assert panel.tool_combo.findData('polygon') == -1
    panel.tool_combo.setCurrentIndex(panel.tool_combo.findData('rectangle'))
    qtbot.mousePress(canvas.viewport(), Qt.MouseButton.LeftButton, pos=canvas.mapFromScene(QPointF(30, 30)))
    qtbot.mouseRelease(canvas.viewport(), Qt.MouseButton.LeftButton, pos=canvas.mapFromScene(QPointF(130, 120)))
    assert len(panel.document.regions) == 1
    panel.tool_combo.setCurrentIndex(0)
    qtbot.mouseDClick(canvas.viewport(), Qt.MouseButton.LeftButton,
                      pos=canvas.mapFromScene(QPointF(80, 30)))
    assert len(panel.document.regions[0]['points']) == 5
    node = panel.document.regions[0]['points'][1]
    qtbot.mouseClick(canvas.viewport(), Qt.MouseButton.LeftButton,
                     pos=canvas.mapFromScene(QPointF(*node)))
    qtbot.keyClick(canvas, Qt.Key.Key_Delete)
    assert len(panel.document.regions[0]['points']) == 4
    panel.tool_combo.setCurrentIndex(panel.tool_combo.findData('rectangle'))
    qtbot.mousePress(canvas.viewport(), Qt.MouseButton.LeftButton,
                     pos=canvas.mapFromScene(QPointF(180, 30)))
    monkeypatch.setattr(QFileDialog, 'getExistingDirectory', lambda *args: pytest.fail('Yarım çizim dışa aktarılmamalı'))
    panel.export()
    assert 'Önce çizimi' in panel.status.text()
    qtbot.keyClick(canvas, Qt.Key.Key_Escape)
    qtbot.mouseRelease(canvas.viewport(), Qt.MouseButton.LeftButton,
                       pos=canvas.mapFromScene(QPointF(180, 30)))
    panel.history.setClean()


def test_brush_erase_repaint_and_roundtrip(qtbot, plan, tmp_path):
    from floorplan_app.services.annotations import region_path
    panel = AnnotationPanel()
    qtbot.addWidget(panel)
    panel.resize(1250, 720)
    panel.show()
    panel.load_image(plan)
    qtbot.wait(30)
    panel.class_combo.setCurrentIndex(list(LABELS).index(('wall', 2)))
    panel.brush_size.setValue(20)
    canvas = panel.canvas
    start, end = [canvas.mapFromScene(QPointF(x, 50)) for x in (40, 140)]
    before = panel.history.count()
    qtbot.mousePress(canvas.viewport(), Qt.MouseButton.LeftButton, pos=start)
    qtbot.mouseMove(canvas.viewport(), end)
    qtbot.mouseRelease(canvas.viewport(), Qt.MouseButton.LeftButton, pos=end)
    assert panel.history.count() == before + 1
    painted = canvas._overlay_items[0]
    assert painted.pen().style() == Qt.PenStyle.NoPen
    assert abs(painted.brush().color().alphaF() - canvas.opacity) < .005
    panel.change_opacity(50)
    assert abs(canvas._overlay_items[0].brush().color().alphaF() - .5) < .005
    assert canvas._overlay_items[0].pen().style() == Qt.PenStyle.NoPen
    assert panel.undo_action.text() == 'Geri al'
    assert panel.redo_action.text() == 'Yinele'
    wall_id = panel.document.regions[0]['id']
    panel.commit_stroke(dict(mode='subtract', points=[[90, 50]], diameter=10))
    assert not region_path(panel.document.regions[0]).contains(QPointF(90, 50))
    panel.commit_stroke(dict(mode='add', points=[[90, 50]], diameter=10))
    assert panel.document.regions[0]['id'] == wall_id
    assert region_path(panel.document.regions[0]).contains(QPointF(90, 50))
    panel.document.reviewed = True
    panel.document.save(tmp_path / 'brush.json')
    loaded = AnnotationDocument.from_dict(json.loads((tmp_path / 'brush.json').read_text()), plan)
    assert loaded.to_dict() == panel.document.to_dict()
    loaded.export_masks(tmp_path / 'brush-masks')
    with Image.open(tmp_path / 'brush-masks/walls.png') as mask:
        assert mask.getpixel((90, 50)) == 2
        assert mask.getpixel((90, 65)) == 255
    panel.history.undo()
    assert not region_path(panel.document.regions[0]).contains(QPointF(90, 50))
    panel.document.reviewed = True
    panel.document.export_masks(tmp_path / 'erased-masks')
    with Image.open(tmp_path / 'erased-masks/walls.png') as mask:
        assert mask.getpixel((90, 50)) == 255
        assert mask.getpixel((60, 50)) == 2
    panel.history.redo()
    assert region_path(panel.document.regions[0]).contains(QPointF(90, 50))
    # Zoom affects only the display; the saved brush diameter stays in source pixels.
    canvas.scale(2, 2)
    assert canvas.brush_diameter == 20
    panel.history.setClean()


def test_geometry_cache_reuses_paths_and_extends_only_latest_edit(monkeypatch):
    from collections import OrderedDict
    from floorplan_app.services import annotations
    monkeypatch.setattr(annotations, '_PATH_CACHE', OrderedDict())
    original = annotations.stroke_path
    calls = []

    def tracked(stroke):
        calls.append(stroke)
        return original(stroke)

    monkeypatch.setattr(annotations, 'stroke_path', tracked)
    region = new_region('wall', 2, [])
    region['edits'] = [dict(mode='add', diameter=20, points=[[30, 40], [140, 40]])]
    first = annotations.region_path(region)
    first.translate(1000, 1000)
    assert annotations.region_path(deepcopy(region)).contains(QPointF(60, 40))
    assert len(calls) == 1
    region['edits'].append(dict(mode='subtract', diameter=10, points=[[60, 40]]))
    corrected = annotations.region_path(region)
    assert not corrected.contains(QPointF(60, 40))
    assert len(calls) == 2
    annotations._PATH_CACHE.clear()
    rebuilt = annotations.region_path(region)
    assert rebuilt == corrected
    assert len(calls) == 4


def test_brush_room_instances_and_semantic_layer_isolation(qtbot, plan):
    from floorplan_app.services.annotations import region_path
    panel = AnnotationPanel()
    qtbot.addWidget(panel)
    panel.load_image(plan)
    panel.class_combo.setCurrentIndex(list(LABELS).index(('room', 4)))
    panel.commit_stroke(dict(mode='add', points=[[60, 60], [100, 60]], diameter=40))
    first_id = panel.document.regions[0]['id']
    panel.start_region()
    panel.commit_stroke(dict(mode='add', points=[[100, 60], [140, 60]], diameter=40))
    assert len(panel.document.regions) == 2
    assert panel.document.regions[1]['id'] != first_id
    assert not panel.document.review_errors()
    panel.class_combo.setCurrentIndex(list(LABELS).index(('wall', 2)))
    panel.commit_stroke(dict(mode='add', points=[[60, 60]], diameter=8))
    panel.commit_stroke(dict(mode='subtract', points=[[60, 60]], diameter=12))
    assert all(r['category'] == 'room' for r in panel.document.regions)
    assert region_path(panel.document.regions[0]).contains(QPointF(60, 60))
    assert panel.document.regions[0]['id'] == first_id
    panel.history.setClean()
