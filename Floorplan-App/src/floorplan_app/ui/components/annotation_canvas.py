"""Class-colored regions with source-pixel brush and eraser editing."""

from copy import deepcopy
import math

from PySide6.QtCore import QPointF, QRectF, Qt, Signal
from PySide6.QtGui import QColor, QPainterPath, QPen, QPalette
from PySide6.QtWidgets import QGraphicsPathItem, QGraphicsEllipseItem

from floorplan_app.services.annotations import COLORS, CLASS_COLORS, new_region, region_path
from floorplan_app.ui.components.plan_canvas import PlanCanvas


class AnnotationCanvas(PlanCanvas):
    regions_edited = Signal(object)
    region_selected = Signal(str)
    notice = Signal(str)
    stroke_edited = Signal(object)

    def __init__(self, parent=None):
        super().__init__(parent)
        self.regions = []
        self.selected_id = ''
        self.tool = 'select'
        self.label = ('room', 11)
        self.visible_categories = set(COLORS)
        self.opacity = .28
        self._overlay_items = []
        self._points = []
        self._drag_vertex = None
        self._selected_vertex = None
        self._rectangle_start = None
        self._pan_position = None
        self.brush_diameter = 12
        self._stroke = None
        self._stroke_center = QPainterPath()
        self._cursor_point = None
        self.setMouseTracking(True)
        self.viewport().setMouseTracking(True)
        self.setDragMode(self.DragMode.NoDrag)
        self.setAcceptDrops(False)

    def set_regions(self, regions):
        self.regions = deepcopy(regions)
        if not any(r['id'] == self.selected_id for r in self.regions):
            self.selected_id = ''
        self._selected_vertex = None
        self.redraw()

    def set_tool(self, tool):
        self.tool = tool
        self.cancel_drawing()

    def cancel_drawing(self):
        self._points = []
        self._rectangle_start = None
        self._drag_vertex = None
        self._stroke = None
        self.redraw()

    def load_image(self, path):
        self._overlay_items = []
        self.regions = []
        self.selected_id = ''
        self._points = []
        self._stroke = None
        return super().load_image(path)

    def select_region(self, region_id):
        self.selected_id = region_id
        self._selected_vertex = None
        self.redraw()
        self.region_selected.emit(region_id)

    def redraw(self):
        for item in self._overlay_items:
            self._scene.removeItem(item)
        self._overlay_items = []
        image_bounds = QPainterPath()
        if self.has_image():
            image_bounds.addRect(self._pixmap_item.boundingRect())
        for region in self.regions:
            if region['category'] not in self.visible_categories:
                continue
            color = QColor(CLASS_COLORS[(region['category'], region['class_id'])])
            pen = QPen(color.darker(150), 2 if region['id'] == self.selected_id else 1)
            pen.setCosmetic(True)
            item = QGraphicsPathItem(region_path(region).intersected(image_bounds))
            # Keep brush corrections free of individual stroke outlines.
            painted = bool(region.get('edits'))
            item.setPen(QPen(Qt.PenStyle.NoPen) if painted else pen)
            color.setAlphaF(self.opacity)
            item.setBrush(color)
            item.setZValue(1)
            self._scene.addItem(item)
            self._overlay_items.append(item)
            if region['id'] == self.selected_id and self.tool == 'select':
                radius = 4 / max(self.transform().m11(), .001)
                for ring_index, ring in enumerate([region['points'], *region.get('holes', [])]):
                    for index, (x, y) in enumerate(ring):
                        handle = QGraphicsEllipseItem(x-radius, y-radius, radius*2, radius*2)
                        handle.setPen(QPen(QColor('#163952')))
                        handle.setBrush(QColor('#ffffff' if (ring_index, index) != self._selected_vertex else '#ffcc33'))
                        handle.setZValue(2)
                        self._scene.addItem(handle)
                        self._overlay_items.append(handle)
        if self._points:
            path = QPainterPath(QPointF(*self._points[0]))
            for point in self._points[1:]:
                path.lineTo(QPointF(*point))
            item = QGraphicsPathItem(path)
            pen = QPen(QColor('#de4055'), 2)
            pen.setCosmetic(True)
            item.setPen(pen)
            item.setZValue(3)
            self._scene.addItem(item)
            self._overlay_items.append(item)

    def drawForeground(self, painter, rect):
        super().drawForeground(painter, rect)
        painter.save()
        if self.has_image():
            painter.setClipRect(self._pixmap_item.boundingRect())
        if self._stroke:
            color = QColor('#ffffff' if self.tool == 'eraser' else CLASS_COLORS[self.label])
            color.setAlphaF(self.opacity)
            if len(self._stroke['points']) == 1:
                painter.setPen(Qt.PenStyle.NoPen)
                painter.setBrush(color)
                radius = self._stroke['diameter'] / 2
                painter.drawEllipse(QPointF(*self._stroke['points'][0]), radius, radius)
            else:
                pen = QPen(color, self._stroke['diameter'], Qt.PenStyle.SolidLine,
                           Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin)
                painter.setPen(pen)
                painter.setBrush(Qt.BrushStyle.NoBrush)
                painter.drawPath(self._stroke_center)
        if self._cursor_point and self._stroke is None and self.tool in ('brush', 'eraser'):
            painter.setBrush(Qt.BrushStyle.NoBrush)
            pen = QPen(self.palette().color(QPalette.ColorRole.Text), 1)
            pen.setCosmetic(True)
            painter.setPen(pen)
            radius = self.brush_diameter / 2
            painter.drawEllipse(QPointF(*self._cursor_point), radius, radius)
        painter.restore()

    def _image_point(self, event):
        point = self.mapToScene(event.position().toPoint())
        bounds = self._pixmap_item.boundingRect()
        return [min(bounds.width(), max(0, point.x())), min(bounds.height(), max(0, point.y()))]

    def _selected(self):
        return next((r for r in self.regions if r['id'] == self.selected_id), None)

    def mousePressEvent(self, event):
        if not self.has_image():
            return
        self.setFocus()
        if event.button() == Qt.MouseButton.MiddleButton or (event.button() == Qt.MouseButton.LeftButton and self.tool == 'pan'):
            self._pan_position = event.position()
            return
        if event.button() == Qt.MouseButton.RightButton:
            self.cancel_drawing()
            return
        if event.button() != Qt.MouseButton.LeftButton:
            return
        point = self._image_point(event)
        if self.tool in ('brush', 'eraser'):
            if self.label[0] not in self.visible_categories:
                self.notice.emit('Boyamak için seçili sınıfın katmanını görünür yap.')
                return
            self._stroke = dict(points=[point], diameter=self.brush_diameter,
                                mode='subtract' if self.tool == 'eraser' else 'add')
            self._stroke_center = QPainterPath(QPointF(*point))
            self.viewport().update()
        elif self.tool == 'rectangle':
            self._rectangle_start = point
        elif self.tool == 'select':
            region = self._selected()
            tolerance = 8 / max(self.transform().m11(), .001)
            if region and region['category'] in self.visible_categories:
                for ring_index, ring in enumerate([region['points'], *region.get('holes', [])]):
                    for index, node in enumerate(ring):
                        if math.dist(point, node) <= tolerance:
                            self._selected_vertex = (ring_index, index)
                            self._drag_vertex = (ring_index, index)
                            self.redraw()
                            return
            hit = next((r for r in reversed(self.regions)
                        if r['category'] in self.visible_categories and region_path(r).contains(QPointF(*point))), None)
            self.select_region(hit['id'] if hit else '')

    def mouseMoveEvent(self, event):
        if not self.has_image():
            return
        previous_cursor = self._cursor_point
        self._cursor_point = self._image_point(event)
        if self._pan_position is not None:
            delta = event.position()-self._pan_position
            self._pan_position = event.position()
            self.horizontalScrollBar().setValue(self.horizontalScrollBar().value()-round(delta.x()))
            self.verticalScrollBar().setValue(self.verticalScrollBar().value()-round(delta.y()))
        elif self._stroke is not None:
            point = self._image_point(event)
            if math.dist(point, self._stroke['points'][-1]) >= .5:
                self._stroke['points'].append(point)
                self._stroke_center.lineTo(QPointF(*point))
            self._update_brush_area(previous_cursor, point)
        elif self._drag_vertex is not None:
            ring_index, index = self._drag_vertex
            region = self._selected()
            rings = [region['points'], *region.get('holes', [])]
            rings[ring_index][index] = self._image_point(event)
            self.redraw()
        elif self.tool in ('brush', 'eraser'):
            self._update_brush_area(previous_cursor, self._cursor_point)
        elif self._rectangle_start is not None:
            x, y = self._rectangle_start
            xx, yy = self._image_point(event)
            self._points = [[x, y], [xx, y], [xx, yy], [x, yy], [x, y]]
            self.redraw()

    def mouseReleaseEvent(self, event):
        if event.button() != Qt.MouseButton.LeftButton:
            self._pan_position = None
            return
        self._pan_position = None
        if self._stroke is not None:
            stroke = self._stroke
            point = self._image_point(event)
            if math.dist(point, stroke['points'][-1]) > .01:
                stroke['points'].append(point)
            self._stroke = None
            self.stroke_edited.emit(stroke)
            # The synchronous document update already redraws committed geometry.
            self.viewport().update()
        elif self._drag_vertex is not None:
            self._drag_vertex = None
            self.regions_edited.emit(deepcopy(self.regions))
        elif self._rectangle_start is not None:
            x, y = self._rectangle_start
            xx, yy = self._image_point(event)
            self._points = [[min(x, xx), min(y, yy)], [max(x, xx), min(y, yy)],
                            [max(x, xx), max(y, yy)], [min(x, xx), max(y, yy)]]
            self.finish_rectangle()

    def finish_rectangle(self):
        points = self._points
        self._points = []
        self._rectangle_start = None
        if len(points) >= 3:
            region = new_region(*self.label, points)
            self.selected_id = region['id']
            self.regions_edited.emit(deepcopy(self.regions) + [region])
        else:
            self.notice.emit('Dikdörtgen çizmek için sürükleyip bırakın.')
            self.redraw()

    def mouseDoubleClickEvent(self, event):
        if self.tool == 'select' and self._selected() and self._selected()['category'] in self.visible_categories:
            point = self._image_point(event)
            region = self._selected()
            best = None
            for ri, ring in enumerate([region['points'], *region.get('holes', [])]):
                for i, (a, b) in enumerate(zip(ring, ring[1:]+ring[:1])):
                    dx, dy = b[0]-a[0], b[1]-a[1]
                    length = dx*dx+dy*dy
                    if not length:
                        continue
                    t = min(1, max(0, ((point[0]-a[0])*dx+(point[1]-a[1])*dy)/length))
                    projected = [a[0]+t*dx, a[1]+t*dy]
                    distance = math.dist(projected, point)
                    if best is None or distance < best[0]:
                        best = (distance, ri, i+1, projected)
            if best and best[0]*self.transform().m11() < 10:
                _, ri, i, projected = best
                [region['points'], *region.get('holes', [])][ri].insert(i, projected)
                self._drag_vertex = None
                self.regions_edited.emit(deepcopy(self.regions))

    def delete_selected(self, vertex=False):
        region = self._selected()
        if region is None:
            return
        if vertex and self._selected_vertex:
            ri, index = self._selected_vertex
            ring = [region['points'], *region.get('holes', [])][ri]
            if len(ring) <= 3:
                self.notice.emit('Bölgede en az üç nokta kalmalı.')
                return
            ring.pop(index)
            self.regions_edited.emit(deepcopy(self.regions))
        else:
            self.regions_edited.emit([deepcopy(r) for r in self.regions if r['id'] != self.selected_id])

    def keyPressEvent(self, event):
        if event.key() == Qt.Key.Key_Escape:
            self.cancel_drawing()
        elif event.key() == Qt.Key.Key_Delete:
            self.delete_selected(vertex=True)
        else:
            super().keyPressEvent(event)

    def wheelEvent(self, event):
        super().wheelEvent(event)
        self.redraw()

    def leaveEvent(self, event):
        self._cursor_point = None
        self.viewport().update()
        super().leaveEvent(event)

    def _update_brush_area(self, previous, current):
        radius = self.brush_diameter / 2 + 2 / max(self.transform().m11(), .001)
        previous = previous or current
        bounds = QRectF(QPointF(min(previous[0], current[0])-radius,
                               min(previous[1], current[1])-radius),
                        QPointF(max(previous[0], current[0])+radius,
                                max(previous[1], current[1])+radius))
        self.viewport().update(self.mapFromScene(bounds).boundingRect().adjusted(-2, -2, 2, 2))
