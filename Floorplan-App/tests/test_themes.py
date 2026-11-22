"""Theme persistence, state preservation and usable minimum-window layouts."""
from copy import deepcopy

from PIL import Image
from PySide6.QtCore import QSettings, Qt, QPoint
from PySide6.QtGui import QColor
from PySide6.QtWidgets import QTabWidget, QFileDialog, QLabel

from floorplan_app.core.theme import get_palette
from floorplan_app.ui.main_window import MainWindow


def settings_at(tmp_path):
    return QSettings(str(tmp_path / 'appearance.ini'), QSettings.Format.IniFormat)


def test_theme_choice_survives_reopen_and_invalid_setting_falls_back(qtbot, tmp_path):
    settings = settings_at(tmp_path)
    first = MainWindow(settings=settings)
    qtbot.addWidget(first)
    assert first.theme_mode == 'light'
    first.toolbar.theme_combo.setCurrentIndex(first.toolbar.theme_combo.findData('dark'))
    assert settings.value('appearance/theme') == 'dark'
    first.close()
    second = MainWindow(settings=settings_at(tmp_path))
    qtbot.addWidget(second)
    assert second.theme_mode == 'dark'
    assert second.toolbar.theme_combo.currentData() == 'dark'
    second.close()
    settings.setValue('appearance/theme', 'invalid')
    settings.sync()
    third = MainWindow(settings=settings_at(tmp_path))
    qtbot.addWidget(third)
    assert third.theme_mode == 'light'


def test_theme_switch_preserves_work_and_busy_controls(qtbot, tmp_path, monkeypatch):
    path = tmp_path / 'örnek plan.png'
    Image.new('RGB', (320, 160), 'white').save(path)
    window = MainWindow(settings=settings_at(tmp_path))
    qtbot.addWidget(window)
    window.show()
    assert window._handle_file_selected(path)
    window.tabs.setCurrentIndex(1)
    panel = window.annotation_panel
    assert panel.load_image(path)
    panel.commit_stroke(dict(mode='add', diameter=12, points=[[30, 40], [150, 40]]))
    before = deepcopy(panel.document.to_dict())
    history_index = panel.history.index()
    for mode in ('dark', 'light', 'dark'):
        window.apply_theme(mode)
        assert panel.document.to_dict() == before
        assert panel.history.index() == history_index
        assert not panel.history.isClean()
        assert window.workspace_panel.canvas.has_image()
        assert panel.canvas.backgroundBrush().color() == QColor(get_palette(mode).BG_SUBTLE)
        assert window.workspace_panel.viewer_3d._theme == get_palette(mode)
    panel.tool_buttons['eraser'].click()
    assert panel.canvas.tool == 'eraser'
    assert panel.tool_combo.currentData() == 'eraser'
    panel.worker = object()
    panel.refresh()
    window.apply_theme('light')
    assert not window.toolbar.save_btn.isEnabled()
    assert not any(button.isEnabled() for button in panel.tool_buttons.values())
    panel.worker = None
    panel.refresh()
    assert window.toolbar.save_btn.isEnabled()
    saved = tmp_path / 'theme-preserved.json'
    monkeypatch.setattr(QFileDialog, 'getSaveFileName', lambda *args: (str(saved), ''))
    window.toolbar.save_btn.click()
    assert saved.is_file() and panel.history.isClean()
    panel.history.setClean()


def test_minimum_window_all_inspector_tabs_and_3d_controls_fit(qtbot, tmp_path):
    window = MainWindow(settings=settings_at(tmp_path))
    qtbot.addWidget(window)
    window.show()
    panel = window.annotation_panel
    window.tabs.setCurrentIndex(1)
    for mode in ('light', 'dark'):
        window.apply_theme(mode)
        window.resize(1024, 640)
        qtbot.wait(10)
        assert window.width() == 1024 and window.height() == 640
        assert panel.canvas.width() >= 300 and panel.canvas.height() >= 180
        tabs = panel.findChild(QTabWidget)
        assert tabs.tabBar().tabRect(2).right() < tabs.tabBar().width()
        for i in range(3):
            tabs.setCurrentIndex(i)
            qtbot.wait(1)
            assert window.rect().contains(tabs.mapTo(window, tabs.rect().bottomRight()))
    model = tmp_path / 'simple.obj'
    model.write_text('v 0 0 0\nv 4 0 0\nv 4 2 0\nv 0 2 0\nf 1 2 3 4\n')
    window.tabs.setCurrentIndex(0)
    assert window.workspace_panel.load_3d_model(model)
    window.resize(1024, 640)
    qtbot.wait(10)
    assert window.width() == 1024
    assert window.workspace_panel.bar_3d_controls.isVisible()
    control = window.workspace_panel.btn_reset_cam
    assert window.workspace_panel.bar_3d_controls.rect().contains(control.geometry())
    original = deepcopy(window.workspace_panel.viewer_3d._vertices)
    window.apply_theme('light')
    assert window.workspace_panel.viewer_3d._vertices == original


def test_theme_text_contrast():
    def luminance(hex_color):
        color = QColor(hex_color)
        channels = [color.redF(), color.greenF(), color.blueF()]
        channels = [v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in channels]
        return sum(v * weight for v, weight in zip(channels, [.2126, .7152, .0722]))

    for mode in ('light', 'dark'):
        colors = get_palette(mode)
        for foreground, background in [(colors.TEXT_PRIMARY, colors.BG_SURFACE),
            (colors.TEXT_SECONDARY, colors.BG_WINDOW), (colors.TEXT_INVERTED, colors.PRIMARY)]:
            a, b = sorted([luminance(foreground), luminance(background)])
            assert (b + .05) / (a + .05) >= 4.5


def test_styled_brush_size_buttons_work_in_both_themes(qtbot, tmp_path):
    path = tmp_path / 'control-check.png'
    Image.new('RGB', (320, 160), 'white').save(path)
    window = MainWindow(settings=settings_at(tmp_path))
    qtbot.addWidget(window)
    window.show()
    window.tabs.setCurrentIndex(1)
    panel = window.annotation_panel
    panel.load_image(path)
    for mode in ('light', 'dark'):
        window.apply_theme(mode)
        qtbot.wait(10)
        panel.brush_size.setValue(12)
        qtbot.mouseClick(panel.brush_size, Qt.MouseButton.LeftButton,
                         pos=QPoint(panel.brush_size.width()-9, 7))
        assert panel.brush_size.value() == 13
        assert panel.canvas.brush_diameter == 13


def test_header_has_no_logo_or_toolbar_context_menu(qtbot, tmp_path):
    window = MainWindow(settings=settings_at(tmp_path))
    qtbot.addWidget(window)
    assert window.createPopupMenu() is None
    assert window.toolbar.contextMenuPolicy() == Qt.ContextMenuPolicy.PreventContextMenu
    for label in window.toolbar.findChildren(QLabel):
        pixmap = label.pixmap()
        assert pixmap is None or pixmap.isNull()
