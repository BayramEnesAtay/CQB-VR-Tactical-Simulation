"""Offline, 512px inference using the exact validated Hybrid checkpoint pair."""
from dataclasses import dataclass
from pathlib import Path
from copy import deepcopy
import hashlib
import sys

import cv2
import numpy as np
from PIL import Image
import shapely
import torch
from torch.nn import functional as F

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parent / "model-train" / "src"))
from data import letterbox, ICONS
from endpoint_model import EndpointMiT, load_base
from endpoint_geometry import mask_doors, filter_doors, baseline_stage
from endpoint_metrics import peaks
from evaluate_endpoints import apply_endpoints
from endpoint_center_alignment import align_centers

SIZE = 512
BASE_SHA = "6086b7fb94d2cae2d273bf39239024ba7aa4135590030fe32ed1c93dc3e194e3"
JOINT_SHA = "ed6bcdbe1bb6ef777d8e335389e44b92ef666858e7b50a05328f1c86edaaed27"
MANIFEST_SHA = "d83b7aadc4fda4e1d24b813057d0fedde6fde76b8da91d94ae522c8dfd242d9b"
DEFAULT_WEIGHTS = ROOT / "weights"

# Calibrated on real 512px floor plans to drop floating furniture/text false-positive
# wall blobs while preserving real disconnected short walls and structural columns.
ISOLATED_WALL_MAX_AREA = 200
ISOLATED_WALL_MIN_MEAN_PROB = 0.64
ISOLATED_WALL_MIN_P90_PROB = 0.78
ISOLATED_SPECK_MAX_AREA = 12
ISOLATED_SPECK_MIN_MEAN_PROB = 0.70
# Wall breaks narrower than this (grid px, about 10-15 cm) are model dropouts, not doorways.
WALL_GAP_MAX = 6
WALL_GAP_MAX_THICKNESS = 14


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def load_hybrid(weights_dir=DEFAULT_WEIGHTS, device=None):
    weights = Path(weights_dir)
    base_path, joint_path = weights / "mit-base.zip", weights / "best-joint.pt"
    for path in (base_path, joint_path):
        if not path.is_file():
            raise FileNotFoundError(f"Hybrid model ağırlığı bulunamadı: {path}")
    if digest(joint_path) != JOINT_SHA:
        raise ValueError("Ortak eğitim ağırlığının SHA-256 değeri doğrulanamadı.")
    state = torch.load(joint_path, map_location="cpu", weights_only=True)
    config = state["config"]
    if (state["epoch"], state["manifest_sha256"], config["checkpoint_sha256"],
            config["peak_threshold"]) != (14, MANIFEST_SHA, BASE_SHA, .25):
        raise ValueError("Hybrid checkpoint beklenen nihai deneyle eşleşmiyor.")
    base, _, identity = load_base(base_path, BASE_SHA)
    if identity != MANIFEST_SHA:
        raise ValueError("Ana model veri kimliği doğrulanamadı.")
    joint = EndpointMiT(deepcopy(base))
    joint.base.blocks[-1].load_state_dict(state["modules"]["decoder_tail"], strict=True)
    joint.base.head.load_state_dict(state["modules"]["segmentation"], strict=True)
    joint.endpoint.load_state_dict(state["modules"]["endpoint"], strict=True)
    device = torch.device(device or ("cuda" if torch.cuda.is_available() else "cpu"))
    return base.to(device).eval().requires_grad_(False), joint.to(device).eval().requires_grad_(False), config, device


def prepare_hybrid(image):
    rgb = Image.fromarray(cv2.cvtColor(image, cv2.COLOR_BGR2RGB))
    canvas, _ = letterbox(rgb, [Image.new("L", rgb.size)], SIZE)
    w, h = rgb.size
    scale = SIZE / max(w, h)
    rw, rh = max(1, round(w * scale)), max(1, round(h * scale))
    x, y = (SIZE-rw)//2, (SIZE-rh)//2
    valid = np.zeros((SIZE, SIZE), dtype=bool)
    valid[y:y+rh, x:x+rw] = True
    tensor = torch.from_numpy(canvas).permute(2,0,1).float()/255
    tensor = (tensor-torch.tensor([.485,.456,.406])[:,None,None])/torch.tensor([.229,.224,.225])[:,None,None]
    return tensor[None], (x, y, rw, rh), valid


def filter_isolated_walls(
    rooms,
    icons,
    wall_prob,
    max_area=ISOLATED_WALL_MAX_AREA,
    min_mean_prob=ISOLATED_WALL_MIN_MEAN_PROB,
    min_p90_prob=ISOLATED_WALL_MIN_P90_PROB,
):
    """Remove low-confidence wall islands disconnected from the main structural network.

    Reassigns dropped pixels to the dominant surrounding room class so 2D overlays,
    3D OBJ walls, and Unity scene exports stay consistent without losing real columns.
    """
    wall_mask = (rooms == 2).astype(np.uint8)
    if not wall_mask.any():
        return rooms.copy()

    opening_mask = np.isin(icons, [1, 2]).astype(np.uint8)
    railing_mask = (rooms == 8).astype(np.uint8)
    structural = ((wall_mask | railing_mask | opening_mask) > 0).astype(np.uint8)
    structural_dil = cv2.dilate(structural, np.ones((3, 3), np.uint8), iterations=1)
    n_struct, struct_labels, struct_stats, _ = cv2.connectedComponentsWithStats(structural_dil, connectivity=8)
    if n_struct <= 1:
        return rooms.copy()
    main_struct_id = 1 + int(np.argmax(struct_stats[1:, cv2.CC_STAT_AREA]))

    cleaned = rooms.copy()
    n_wall, wall_labels, wall_stats, _ = cv2.connectedComponentsWithStats(wall_mask, connectivity=8)
    kernel = np.ones((5, 5), np.uint8)

    for cid in range(1, n_wall):
        comp = wall_labels == cid
        if np.any(struct_labels[comp] == main_struct_id):
            continue
        area = int(wall_stats[cid, cv2.CC_STAT_AREA])
        if area > max_area:
            continue
        probs = wall_prob[comp]
        mean_p = float(probs.mean())
        p90_p = float(np.percentile(probs, 90))
        is_low_conf_blob = mean_p < min_mean_prob and p90_p < min_p90_prob
        is_tiny_speck = area <= ISOLATED_SPECK_MAX_AREA and mean_p < ISOLATED_SPECK_MIN_MEAN_PROB
        if not (is_low_conf_blob or is_tiny_speck):
            continue

        border = cv2.dilate(comp.astype(np.uint8), kernel, iterations=1).astype(bool) & ~comp
        neighbors = cleaned[border]
        non_wall = neighbors[neighbors != 2]
        non_bg = non_wall[non_wall > 0]
        if non_bg.size > 0:
            vals, counts = np.unique(non_bg, return_counts=True)
            fill_class = int(vals[int(np.argmax(counts))])
        else:
            fill_class = 0
        cleaned[comp] = fill_class

    return cleaned


def close_wall_gaps(rooms, icons, max_gap=WALL_GAP_MAX, max_thickness=WALL_GAP_MAX_THICKNESS):
    """Bridge short through-wall breaks that have no detected door or window.

    A candidate bridge must cut fully across a wall (open space on both of its
    perpendicular sides); notches on the side of an existing wall are ignored.
    """
    wall = rooms == 2
    if not wall.any():
        return rooms.copy()
    blocked = cv2.dilate(np.isin(icons, [1, 2]).astype(np.uint8), np.ones((5, 5), np.uint8)).astype(bool)
    bridges = np.zeros_like(wall)
    # Odd kernel of size (max_gap + 1) when max_gap is even is symmetric: bridges gaps <= max_gap with zero edge drift.
    k = max_gap + 1 if max_gap % 2 == 0 else max_gap + 2
    for horizontal in (True, False):
        kernel = np.ones((1, k) if horizontal else (k, 1), np.uint8)
        closed = cv2.morphologyEx(wall.astype(np.uint8), cv2.MORPH_CLOSE, kernel).astype(bool)
        candidates = closed & ~wall & ~blocked
        n, labels, stats, _ = cv2.connectedComponentsWithStats(candidates.astype(np.uint8), connectivity=4)
        for i in range(1, n):
            x, y, w, h = (int(v) for v in stats[i, :4])
            along, across = (w, h) if horizontal else (h, w)
            if across < 2 or across > max_thickness or along > max_gap:
                continue
            y0, y1, x0, x1 = max(0, y - 1), min(wall.shape[0], y + h + 1), max(0, x - 1), min(wall.shape[1], x + w + 1)
            g = labels[y0:y1, x0:x1] == i
            axis = 0 if horizontal else 1
            side = (np.roll(g, -1, axis) | np.roll(g, 1, axis)) & ~g
            local_wall = wall[y0:y1, x0:x1]
            if not side.any() or local_wall[side].mean() > 0.35:
                continue
            bridges[y0:y1, x0:x1] |= g
    result = rooms.copy()
    result[bridges] = 2
    return result


@torch.no_grad()
def predict(image, models):
    base, joint, config, device = models
    tensor, box, valid = prepare_hybrid(image)
    tensor = tensor.to(device)
    logits = F.interpolate(base(tensor), (SIZE,SIZE), mode="bilinear", align_corners=False)[0]
    room_logits = logits[:12]
    wall_prob = F.softmax(room_logits, dim=0)[2].cpu().numpy()
    rooms = np.where(valid, room_logits.argmax(0).cpu().numpy().astype(np.uint8), 0)
    icons = np.where(valid, logits[12:].argmax(0).cpu().numpy().astype(np.uint8), 0)
    rooms = filter_isolated_walls(rooms, icons, wall_prob)
    rooms = close_wall_gaps(rooms, icons)
    heat = joint.endpoint(joint.features(tensor)).squeeze(1)[0].sigmoid().cpu().numpy()
    return rooms, icons, peaks(heat,valid,config["peak_threshold"]), box


def wall_tracks(rooms):
    wall = np.ascontiguousarray(rooms == 2, dtype=np.uint8)
    tracks = [cv2.morphologyEx(a, cv2.MORPH_OPEN, np.ones((1,5), np.uint8))
              for a in (wall, wall.T.copy())]
    return wall, tracks


def opening_candidates(rooms, icons, class_id, wall, tracks):
    events = []
    candidates, rejected = mask_doors(rooms, np.where(icons==class_id, 2, 0), trace=events)
    _, filtered = filter_doors(candidates, tracks)
    removed = {row["baseline_index"] for row in filtered}
    _, thick, _ = baseline_stage(dict(baseline=candidates, events=events,
        kept_indices=[i for i in range(len(candidates)) if i not in removed],
        predicted_walls=wall, wall_tracks=tracks))
    return thick, dict(rejected, weak_wall=len(filtered))


def rectangles(mask):
    """Lossless decomposition into disjoint, axis-aligned pixel rectangles."""
    active = {}
    result = []
    for y, row in enumerate(mask):
        edges = np.flatnonzero(np.diff(np.r_[False,row,False]))
        runs = set(zip(edges[::2],edges[1::2]))
        for pair in sorted(active.keys()-runs):
            start = active.pop(pair)
            result.append(shapely.box(pair[0]-.5,start-.5,pair[1]-.5,y-.5))
        for pair in runs:
            active.setdefault(pair,y)
    for pair,start in sorted(active.items()):
        result.append(shapely.box(pair[0]-.5,start-.5,pair[1]-.5,len(mask)-.5))
    return result


def mask_regions(mask, bounds):
    geometry = shapely.union_all(rectangles(mask)).intersection(bounds).simplify(0)
    return [p for p in shapely.get_parts(geometry) if p.geom_type=="Polygon" and p.area>=1]


@dataclass
class Geometry:
    rooms: np.ndarray
    icons: np.ndarray
    polygons: list
    types: list
    room_polygons: list
    room_types: list
    doors: list
    windows: list
    wall_polygons: list
    railing_polygons: list
    fixture_polygons: list
    stats: dict


def vectorize(rooms, icons, detected, box):
    x,y,w,h=box
    bounds=shapely.box(x,y,x+w,y+h)
    wall,tracks=wall_tracks(rooms)
    thick,rejected=opening_candidates(rooms,icons,2,wall,tracks)
    aligned,assigned=apply_endpoints(thick,detected)
    doors,counts=align_centers(aligned,detected,assigned,tracks,True)
    windows,window_rejected=opening_candidates(rooms,icons,1,wall,tracks)
    door_polygons=[p.intersection(bounds) for p,_ in doors]
    window_polygons=[p.intersection(bounds) for p,_ in windows]
    door_polygons=[p for p in door_polygons if p.geom_type=="Polygon" and p.area>0]
    window_polygons=[p for p in window_polygons if p.geom_type=="Polygon" and p.area>0]
    wall_polygons=mask_regions(rooms==2,bounds)
    railing_polygons=mask_regions(rooms==8,bounds)
    room_polygons,room_types=[],[]
    for class_id in (1,3,4,5,6,7,9,10,11):
        for polygon in mask_regions(rooms==class_id,bounds):
            room_polygons.append(polygon)
            room_types.append({"type":"room","class":class_id})
    fixture_polygons=[]
    for class_id in range(3,len(ICONS)):
        fixture_polygons.extend((class_id,p) for p in mask_regions(icons==class_id,bounds))
    # Keep the wall shell above openings even when the wall mask contains a gap.
    shell=shapely.union_all(wall_polygons+door_polygons+window_polygons).intersection(bounds)
    shell_polygons=[p for p in shapely.get_parts(shell) if p.geom_type=="Polygon" and p.area>0]
    polygons=shell_polygons+railing_polygons+window_polygons+door_polygons
    types=([{"type":"wall","class":2}]*len(shell_polygons)
           +[{"type":"wall","class":8}]*len(railing_polygons)
           +[{"type":"icon","class":1}]*len(window_polygons)
           +[{"type":"icon","class":2}]*len(door_polygons))
    # Show final accepted opening geometry in the icon layer.
    corrected_icons=icons.copy()
    corrected_icons[np.isin(corrected_icons,[1,2])]=0
    yy,xx=np.mgrid[:SIZE,:SIZE]
    for class_id,group in ((1,window_polygons),(2,door_polygons)):
        for polygon in group:
            corrected_icons[shapely.intersects_xy(polygon,xx,yy)]=class_id
    return Geometry(rooms,corrected_icons,polygons,types,room_polygons,room_types,
                    door_polygons,window_polygons,wall_polygons,railing_polygons,fixture_polygons,
                    dict(door_rejected=rejected,window_rejected=window_rejected,
                         center_alignment=dict(counts),assigned=len(assigned)))
