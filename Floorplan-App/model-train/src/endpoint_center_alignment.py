"""Diagnostic endpoint-center adjustment for the existing 512px geometry pipeline."""
from collections import Counter

import cv2
import numpy as np

from endpoint_geometry import Span, wall_support
import evaluate_endpoints as evaluator


def supported(span, tracks):
    left, right, inside, reach, length = wall_support(span, tracks)
    return (min(left, right) >= max(2, int(np.ceil(.4 * reach)))
            or (inside >= max(4, int(np.ceil(.6 * length))) and max(left, right) >= 3))


def align_centers(doors, detected, assigned, tracks, guarded):
    updated = doors.copy()
    counts = Counter()
    for index, pair in assigned.items():
        span = Span.from_door(doors[index])
        cross = 1 - span.axis
        center = float(np.mean(detected[pair, cross]))
        if abs(center - span.center) < 1e-6:
            counts['already_aligned'] += 1
            continue
        proposal = Span(span.axis, span.lo, span.hi, center, span.thickness)
        if guarded and not supported(proposal, tracks):
            counts['rejected_wall_support'] += 1
            continue
        updated[index] = proposal.door()
        counts['shifted'] += 1
    return updated, counts


def evaluate_center_mode(data, raw, manifest, labels, config, model, device, cohort, guarded):
    """Temporarily wrap the evaluator; preserve every other geometry operation."""
    original_geometry = evaluator.geometry
    original_apply = evaluator.apply_endpoints
    counts = Counter()

    def geometry_with_center(masks, meta, raw_path, detected):
        rooms = np.where(meta['valid'].numpy(), masks[0], 0)
        wall = np.ascontiguousarray(rooms == 2, dtype=np.uint8)
        tracks = [cv2.morphologyEx(a, cv2.MORPH_OPEN, np.ones((1, 5), np.uint8))
                  for a in (wall, wall.T.copy())]

        def apply(doors, points):
            candidates, assigned = original_apply(doors, points)
            aligned, stats = align_centers(candidates, points, assigned, tracks, guarded)
            counts.update(stats)
            return aligned, assigned

        evaluator.apply_endpoints = apply
        try:
            return original_geometry(masks, meta, raw_path, detected)
        finally:
            evaluator.apply_endpoints = original_apply

    evaluator.geometry = geometry_with_center
    try:
        result = evaluator.evaluate(data, raw, manifest, labels, config, model, device, cohort)
    finally:
        evaluator.geometry = original_geometry
        evaluator.apply_endpoints = original_apply
    result['center_alignment'] = dict(mode='guarded' if guarded else 'direct', counts=dict(counts))
    return result
