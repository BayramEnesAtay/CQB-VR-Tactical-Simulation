"""Utility to generate a sample 2D architectural floor plan for testing and demo purposes."""

from pathlib import Path
from PIL import Image, ImageDraw


def create_sample_floorplan(output_path: Path, width: int = 1200, height: int = 800) -> Path:
    """Creates a sample 2D floor-plan image with walls, rooms, and architectural markings."""
    output_path.parent.mkdir(parents=True, exist_ok=True)

    # Clean white background
    img = Image.new("RGB", (width, height), color=(255, 255, 255))
    draw = ImageDraw.Draw(img)

    # Outer border / margins
    pad = 60
    wall_thick = 8
    inner_wall = 4

    x0, y0 = pad, pad
    x1, y1 = width - pad, height - pad

    # Exterior thick walls
    draw.rectangle([x0, y0, x1, y1], outline=(30, 41, 59), width=wall_thick)

    # Interior dividing walls
    # Vertical wall dividing left (Living/Dining) and right (Bedrooms/Bath)
    mid_x = x0 + int((x1 - x0) * 0.55)
    draw.line([(mid_x, y0), (mid_x, y1)], fill=(30, 41, 59), width=inner_wall)

    # Horizontal wall in right wing dividing Master Bedroom & Guest Bedroom / Bath
    mid_y1 = y0 + int((y1 - y0) * 0.48)
    draw.line([(mid_x, mid_y1), (x1, mid_y1)], fill=(30, 41, 59), width=inner_wall)

    # Horizontal wall dividing Kitchen and Living Room
    mid_y2 = y0 + int((y1 - y0) * 0.40)
    draw.line([(x0, mid_y2), (mid_x, mid_y2)], fill=(30, 41, 59), width=inner_wall)

    # Bathroom dividing wall
    bath_x = mid_x + int((x1 - mid_x) * 0.45)
    draw.line([(bath_x, mid_y1), (bath_x, y1)], fill=(30, 41, 59), width=inner_wall)

    # Door openings (draw white breaks in walls)
    draw.line([(mid_x - 2, y0 + 120), (mid_x + 2, y0 + 180)], fill=(255, 255, 255), width=inner_wall + 4)
    draw.line([(x0 + 150, mid_y2 - 2), (x0 + 210, mid_y2 + 2)], fill=(255, 255, 255), width=inner_wall + 4)
    draw.line([(mid_x + 50, mid_y1 - 2), (mid_x + 110, mid_y1 + 2)], fill=(255, 255, 255), width=inner_wall + 4)

    # Door swing arcs (subtle architectural curve)
    draw.arc([mid_x - 30, y0 + 120, mid_x + 30, y0 + 180], start=0, end=90, fill=(148, 163, 184), width=2)
    draw.arc([x0 + 150, mid_y2 - 30, x0 + 210, mid_y2 + 30], start=90, end=180, fill=(148, 163, 184), width=2)

    # Room Labels (simple clean text)
    rooms = [
        ("KITCHEN & DINING\n4.80m x 3.50m", (x0 + 80, y0 + 110)),
        ("LIVING ROOM\n5.80m x 4.80m", (x0 + 120, mid_y2 + 140)),
        ("MASTER BEDROOM\n4.20m x 3.80m", (mid_x + 60, y0 + 130)),
        ("BATHROOM\n2.20m x 2.40m", (mid_x + 30, mid_y1 + 130)),
        ("GUEST BEDROOM\n3.40m x 3.60m", (bath_x + 40, mid_y1 + 130)),
    ]

    for label, pos in rooms:
        draw.text(pos, label, fill=(71, 85, 105))

    # Scale bar in bottom corner
    sb_x, sb_y = x0 + 20, y1 - 25
    draw.line([(sb_x, sb_y), (sb_x + 100, sb_y)], fill=(30, 41, 59), width=3)
    draw.line([(sb_x, sb_y - 5), (sb_x, sb_y + 5)], fill=(30, 41, 59), width=2)
    draw.line([(sb_x + 100, sb_y - 5), (sb_x + 100, sb_y + 5)], fill=(30, 41, 59), width=2)
    draw.text((sb_x + 25, sb_y - 18), "Scale: 5m", fill=(100, 116, 139))

    img.save(output_path, "PNG")
    return output_path


if __name__ == "__main__":
    out = Path(__file__).resolve().parent.parent.parent / "sample_data" / "sample_floorplan.png"
    create_sample_floorplan(out)
    print(f"Generated sample floorplan at: {out}")
