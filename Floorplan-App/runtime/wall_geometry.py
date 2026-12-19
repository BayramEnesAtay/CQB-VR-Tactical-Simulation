"""Display-oriented cleanup and architectural regularization for exported wall footprints."""

import math
import shapely
from shapely.geometry import Polygon


def _regularize_ring(coords, angle_deg=14.0, max_jog=3.5):
    """Snap near-orthogonal wall edges to clean axes while keeping diagonal walls intact."""
    pts = list(coords)[:-1]
    if len(pts) < 4:
        return list(coords)
    tan_lim = math.tan(math.radians(angle_deg))

    edges = []
    n = len(pts)
    for i in range(n):
        x0, y0 = pts[i]
        x1, y1 = pts[(i + 1) % n]
        dx, dy = x1 - x0, y1 - y0
        length = math.hypot(dx, dy)
        if length < 1e-6:
            continue
        if abs(dx) >= abs(dy) and abs(dy) <= abs(dx) * tan_lim and abs(dy) <= max_jog:
            kind = "H"
        elif abs(dy) > abs(dx) and abs(dx) <= abs(dy) * tan_lim and abs(dx) <= max_jog:
            kind = "V"
        else:
            kind = "D"
        edges.append([kind, x0, y0, x1, y1, length])

    if len(edges) < 3:
        return list(coords)

    # Rotate so the ring starts on a real corner rather than splitting a straight run.
    for idx in range(len(edges)):
        if edges[idx][0] != edges[idx - 1][0]:
            edges = edges[idx:] + edges[:idx]
            break

    for e in edges:
        if e[0] == "H":
            ym = 0.5 * (e[2] + e[4])
            e[2] = e[4] = ym
        elif e[0] == "V":
            xm = 0.5 * (e[1] + e[3])
            e[1] = e[3] = xm

    # Merge consecutive collinear runs and absorb tiny perpendicular stair-steps.
    changed = True
    while changed and len(edges) >= 4:
        changed = False
        m = len(edges)
        out = []
        i = 0
        while i < m:
            e = edges[i]
            if (i + 2 < m and e[0] in ("H", "V") and edges[i + 2][0] == e[0]
                    and edges[i + 1][5] <= max_jog):
                e2 = edges[i + 2]
                if e[0] == "H" and abs(e[2] - e2[2]) <= max_jog:
                    w = e[5] + e2[5]
                    y_avg = (e[2] * e[5] + e2[2] * e2[5]) / w
                    out.append(["H", e[1], y_avg, e2[3], y_avg, abs(e2[3] - e[1])])
                    i += 3
                    changed = True
                    continue
                if e[0] == "V" and abs(e[1] - e2[1]) <= max_jog:
                    w = e[5] + e2[5]
                    x_avg = (e[1] * e[5] + e2[1] * e2[5]) / w
                    out.append(["V", x_avg, e[2], x_avg, e2[4], abs(e2[4] - e[2])])
                    i += 3
                    changed = True
                    continue
            if out and out[-1][0] == e[0] and e[0] in ("H", "V"):
                prev = out[-1]
                if e[0] == "H" and abs(prev[2] - e[2]) <= max_jog:
                    w = prev[5] + e[5]
                    y_avg = (prev[2] * prev[5] + e[2] * e[5]) / w
                    out[-1] = ["H", prev[1], y_avg, e[3], y_avg, abs(e[3] - prev[1])]
                    i += 1
                    changed = True
                    continue
                if e[0] == "V" and abs(prev[1] - e[1]) <= max_jog:
                    w = prev[5] + e[5]
                    x_avg = (prev[1] * prev[5] + e[1] * e[5]) / w
                    out[-1] = ["V", x_avg, prev[2], x_avg, e[4], abs(e[4] - prev[2])]
                    i += 1
                    changed = True
                    continue
            out.append(e)
            i += 1

        if len(out) >= 4 and out[-1][0] == out[0][0] and out[0][0] in ("H", "V"):
            prev, nxt = out[-1], out[0]
            if prev[0] == "H" and abs(prev[2] - nxt[2]) <= max_jog:
                w = prev[5] + nxt[5]
                y_avg = (prev[2] * prev[5] + nxt[2] * nxt[5]) / w
                out[0] = ["H", prev[1], y_avg, nxt[3], y_avg, abs(nxt[3] - prev[1])]
                out.pop()
                changed = True
            elif prev[0] == "V" and abs(prev[1] - nxt[1]) <= max_jog:
                w = prev[5] + nxt[5]
                x_avg = (prev[1] * prev[5] + nxt[1] * nxt[5]) / w
                out[0] = ["V", x_avg, prev[2], x_avg, nxt[4], abs(nxt[4] - prev[2])]
                out.pop()
                changed = True

        edges = [e for e in out if e[5] > 0.35]

    if len(edges) < 3:
        return list(coords)

    def _intersect(e1, e2):
        k1, x1, y1, x2, y2, _ = e1
        k2, x3, y3, x4, y4, _ = e2
        if k1 == "H" and k2 == "V":
            return (x3, y1)
        if k1 == "V" and k2 == "H":
            return (x1, y3)
        if k1 == "H" and k2 == "D":
            dy = y4 - y3
            if abs(dy) > 1e-6:
                t = (y1 - y3) / dy
                if -0.5 <= t <= 1.5:
                    return (x3 + t * (x4 - x3), y1)
            return (x3, y1)
        if k1 == "D" and k2 == "H":
            dy = y2 - y1
            if abs(dy) > 1e-6:
                t = (y3 - y1) / dy
                if -0.5 <= t <= 1.5:
                    return (x1 + t * (x2 - x1), y3)
            return (x2, y3)
        if k1 == "V" and k2 == "D":
            dx = x4 - x3
            if abs(dx) > 1e-6:
                t = (x1 - x3) / dx
                if -0.5 <= t <= 1.5:
                    return (x1, y3 + t * (y4 - y3))
            return (x1, y3)
        if k1 == "D" and k2 == "V":
            dx = x2 - x1
            if abs(dx) > 1e-6:
                t = (x3 - x1) / dx
                if -0.5 <= t <= 1.5:
                    return (x3, y1 + t * (y2 - y1))
            return (x3, y2)
        return (0.5 * (x2 + x3), 0.5 * (y2 + y3))

    new_pts = []
    for i in range(len(edges)):
        p = _intersect(edges[i - 1], edges[i])
        if not new_pts or math.hypot(p[0] - new_pts[-1][0], p[1] - new_pts[-1][1]) > 0.35:
            new_pts.append(p)
    if len(new_pts) >= 2 and math.hypot(new_pts[0][0] - new_pts[-1][0], new_pts[0][1] - new_pts[-1][1]) <= 0.35:
        new_pts.pop()
    if len(new_pts) < 3:
        return list(coords)
    new_pts.append(new_pts[0])
    return new_pts


def _clean_polygon_part(part, tolerance):
    kept_holes = [ring for ring in part.interiors if Polygon(ring).area >= 12.0]
    base = Polygon(part.exterior, kept_holes)
    if not base.is_valid or base.is_empty:
        base = part

    simp = base
    for tol in (tolerance, tolerance * 0.65, 1.0):
        cand = base.simplify(tol, preserve_topology=True)
        if not cand.is_empty and cand.is_valid and abs(cand.area - base.area) <= base.area * 0.06:
            simp = cand
            break

    if simp.geom_type == "Polygon":
        ext = _regularize_ring(simp.exterior.coords)
        holes = [_regularize_ring(ring.coords) for ring in simp.interiors]
        snapped = Polygon(ext, holes)
        if not snapped.is_valid:
            snapped = shapely.make_valid(snapped)
            polys = [g for g in shapely.get_parts(snapped) if g.geom_type == "Polygon" and g.area > 0]
            snapped = shapely.union_all(polys) if polys else Polygon()
        if (not snapped.is_empty and snapped.is_valid
                and abs(snapped.area - base.area) <= base.area * 0.06):
            old_hole_area = sum(Polygon(h).area for h in base.interiors)
            new_hole_area = sum(
                Polygon(h).area
                for p in shapely.get_parts(snapped) if p.geom_type == "Polygon"
                for h in p.interiors
            )
            if old_hole_area == 0 or abs(new_hole_area - old_hole_area) <= max(old_hole_area * 0.1, 20.0):
                simp = snapped.simplify(0.25, preserve_topology=True)
    return simp


def simplify_wall_footprint(walls, tolerance=2.0):
    """Remove pixel staircases, spikes, and wobbles while preserving wall topology and area."""
    if walls.is_empty or tolerance <= 0:
        return walls

    total_area = walls.area
    morphed = walls
    if total_area > 200:
        for radius in (1.05, 0.75):
            closed = walls.buffer(radius, join_style="mitre", mitre_limit=2.0).buffer(
                -radius, join_style="mitre", mitre_limit=2.0
            )
            opened = closed.buffer(-radius, join_style="mitre", mitre_limit=2.0).buffer(
                radius, join_style="mitre", mitre_limit=2.0
            )
            if (not opened.is_empty and opened.is_valid
                    and abs(opened.area - total_area) <= total_area * 0.05):
                morphed = opened
                break

    parts = []
    for part in shapely.get_parts(morphed):
        if part.geom_type != "Polygon" or part.area <= 0:
            continue
        if total_area > 200 and part.area < 12.0:
            continue
        cleaned = _clean_polygon_part(part, tolerance)
        if not cleaned.is_empty and cleaned.is_valid:
            parts.append(cleaned)

    if not parts:
        return walls
    result = shapely.union_all(parts)
    if result.is_empty or not result.is_valid or abs(result.area - total_area) > total_area * 0.08:
        fallback = [
            p.simplify(min(tolerance, 1.0), preserve_topology=True)
            for p in shapely.get_parts(walls)
            if p.geom_type == "Polygon"
        ]
        fb = shapely.union_all([p for p in fallback if p.is_valid and not p.is_empty])
        return fb if fb.is_valid and not fb.is_empty else walls
    return result
