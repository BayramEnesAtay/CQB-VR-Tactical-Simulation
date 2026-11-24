"""Human review gate: inspect alignment before training."""
import argparse
import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw


def preview(root, output, count=4):
    root = Path(root)
    manifest = json.loads((root / 'manifest.json').read_text())
    records = manifest['splits']['train'][:count]
    colors = np.array([[245,245,245],[55,180,165],[225,95,45],[240,190,60],
        [80,180,100],[100,130,225],[165,105,200],[90,190,220],[150,145,125],
        [185,130,80],[150,180,75],[220,130,165]], dtype=np.uint8)
    sheet = Image.new('RGB', (960, 340 * len(records)), 'white')
    draw = ImageDraw.Draw(sheet)
    for row, record in enumerate(records):
        with Image.open(root / record['image']) as image:
            image = image.convert('RGB')
        for column, name in enumerate(('original', 'rooms', 'icons')):
            shown = image.copy()
            if name != 'original':
                with Image.open(root / record[name]) as mask:
                    labels = np.array(mask)
                painted = Image.fromarray(colors[labels])
                shown = Image.blend(shown, painted, .45)
            shown.thumbnail((320, 310))
            sheet.paste(shown, (column * 320, row * 340 + 25))
            draw.text((column*320+5, row*340+5), name + ': ' + record['id'], fill='black')
    sheet.save(output)


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('--data', required=True)
    p.add_argument('--output', required=True)
    a = p.parse_args()
    preview(a.data, a.output)
