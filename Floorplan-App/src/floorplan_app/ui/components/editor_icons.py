"""Small, theme-colored tool icons drawn with Qt; no external icon dependency."""
from PySide6.QtCore import QPointF, QRectF, Qt
from PySide6.QtGui import QColor, QIcon, QPainter, QPen, QPixmap, QPolygonF


def tool_icon(kind, color):
    pixmap = QPixmap(24, 24)
    pixmap.fill(Qt.GlobalColor.transparent)
    painter = QPainter(pixmap)
    painter.setRenderHint(QPainter.RenderHint.Antialiasing)
    painter.setPen(QPen(QColor(color), 1.6, Qt.PenStyle.SolidLine,
                       Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin))
    if kind == 'brush':
        painter.drawPolygon(QPolygonF([QPointF(6, 14), QPointF(16, 3), QPointF(20, 7), QPointF(10, 18)]))
        painter.drawArc(QRectF(2, 13, 8, 8), 150*16, 250*16)
    elif kind == 'eraser':
        painter.drawPolygon(QPolygonF([QPointF(3, 14), QPointF(13, 3), QPointF(21, 10), QPointF(11, 21)]))
        painter.drawLine(5, 21, 22, 21)
    elif kind == 'rectangle':
        painter.drawRect(QRectF(4, 5, 16, 14))
    elif kind == 'select':
        painter.drawPolygon(QPolygonF([QPointF(5, 3), QPointF(19, 14), QPointF(12, 15), QPointF(9, 21)]))
    else:
        painter.drawLine(4, 12, 20, 12)
        painter.drawLine(12, 4, 12, 20)
        for a,b,c,d in [(4,12,7,9),(4,12,7,15),(20,12,17,9),(20,12,17,15),
                         (12,4,9,7),(12,4,15,7),(12,20,9,17),(12,20,15,17)]:
            painter.drawLine(a,b,c,d)
    painter.end()
    return QIcon(pixmap)
