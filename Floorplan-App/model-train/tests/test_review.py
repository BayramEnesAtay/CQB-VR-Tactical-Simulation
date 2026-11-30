"""Synthetic checks of comparison logic; these are not model quality measurements."""
import copy
import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import numpy as np
import torch
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
import review_predictions as review
from metrics import Scores
from models import build_model, encoder_settings
from train import save_checkpoint


def synthetic_results():
    result = {}
    truth = np.zeros((1, 64, 64), dtype=np.int64)
    truth[:, 12:48, 12:48] = 2
    truth[:, :5] = 255
    for head, count in (('rooms', 12), ('icons', 11)):
        scores = Scores(count)
        scores.update(truth, truth)
        result[head] = scores.result()
    result['loss'] = .1
    return result


class ReviewTests(unittest.TestCase):
    def test_selection_independent_of_manifest_order_and_performance(self):
        records = [dict(id=str(i)) for i in range(30)]
        a = review.selection(dict(splits=dict(test=records)), 10, 42)
        b = review.selection(dict(splits=dict(test=list(reversed(records)))), 10, 42)
        self.assertEqual(a, b)
        self.assertEqual(len(set(a)), 10)
        with self.assertRaises(ValueError):
            review.selection(dict(splits=dict(test=records)), 31, 42)

    def test_class_mapping_and_missing_classes_and_corruption(self):
        results = {model: synthetic_results() for model in review.MODELS}
        rows = review.metric_rows(results)
        self.assertEqual(len(rows), 46)
        wall = next(r for r in rows if r['model'] == review.MODELS[0]
                    and r['head'] == 'rooms' and r['class_name'] == 'Wall')
        self.assertEqual(wall['class_id'], 2)
        self.assertEqual(wall['f1'], 1.)
        self.assertTrue(any(r['f1'] is None for r in rows))
        broken = copy.deepcopy(results)
        broken[review.MODELS[0]]['rooms']['f1'][2] = .5
        with self.assertRaises(ValueError):
            review.metric_rows(broken)
        # Correctly recomputed metrics but a different GT pixel population must fail too.
        different = np.zeros((1, 32, 32), dtype=np.int64)
        scores = Scores(12); scores.update(different, different)
        broken = copy.deepcopy(results)
        broken[review.MODELS[1]]['rooms'] = scores.result()
        with self.assertRaisesRegex(ValueError, 'different target pixels'):
            review.metric_rows(broken)

    def test_overlay_preserves_empty_and_ignored_pixels(self):
        image = np.full((8, 8, 3), 120, dtype=np.uint8)
        labels = np.zeros((8, 8), dtype=np.uint8)
        labels[2:4] = 2
        labels[0] = 255
        painted = np.array(review.overlay(image, labels, labels != 255, review.ROOM_COLORS))
        np.testing.assert_array_equal(painted[0], image[0])
        np.testing.assert_array_equal(painted[7], image[7])
        self.assertFalse(np.array_equal(painted[2], image[2]))

    def test_tiny_real_checkpoint_review_and_source_preservation(self):
        torch.set_num_threads(2)
        tiny = dict(hidden_sizes=[8, 16, 40, 64], depths=[1, 1, 1, 1],
                    num_attention_heads=[1, 2, 5, 8], sr_ratios=[8, 4, 2, 1], decoder_hidden_size=32)
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            data, runs, output = root / 'data', root / 'runs', root / 'review'
            data.mkdir()
            Image.new('RGB', (64, 32), 'white').save(data / 'image.png')
            for head in ('rooms', 'icons'):
                mask = np.zeros((32, 64), dtype=np.uint8)
                mask[4:28, 12:48] = 2
                Image.fromarray(mask).save(data / (head + '.png'))
            manifest = dict(smoke_subset=False, splits=dict(test=[
                dict(id=f'synthetic/{i:03}', image='image.png', rooms='rooms.png', icons='icons.png')
                for i in range(400)]))
            (data / 'manifest.json').write_text(json.dumps(manifest))
            identity = hashlib.sha256((data / 'manifest.json').read_bytes()).hexdigest()
            for model in review.MODELS:
                run = runs / model / 'test-run'; run.mkdir(parents=True)
                config = dict(model=model, size=64, boundary_tolerance=2)
                network = build_model(config, pretrained=False, encoder_config=tiny)
                metrics = synthetic_results()
                (run / 'config.json').write_text(json.dumps(config))
                (run / 'test-metrics.json').write_text(json.dumps(metrics))
                history = dict(metrics, epoch=1)
                (run / 'metrics.jsonl').write_text(json.dumps(history) + '\n')
                save_checkpoint(run, dict(model=network.state_dict(), config=config,
                    encoder_config=encoder_settings(network), manifest_sha256=identity,
                    sample_limit=0, next_epoch=1, best=1.), best=True)
            source_files = [p for p in runs.rglob('*') if p.is_file()]
            before = {p: hashlib.sha256(p.read_bytes()).hexdigest() for p in source_files}
            # A network/Hub call during review must never happen.
            with patch('transformers.SegformerModel.from_pretrained', side_effect=AssertionError('download')):
                review.review(data, runs, 'test-run', output, count=2, device_name='cpu')
            self.assertEqual(before, {p: hashlib.sha256(p.read_bytes()).hexdigest() for p in source_files})
            self.assertEqual(len(list(output.glob('plan-*.png'))), 2)
            with Image.open(output / 'plan-01.png') as rendered:
                self.assertEqual(rendered.size, (1536, 1238))
            self.assertTrue((output / 'class-metrics.csv').is_file())
            self.assertIn('Window', (output / 'comparison.md').read_text())
            provenance = json.loads((output / 'provenance.json').read_text())
            self.assertEqual(provenance['runs'][review.MODELS[0]]['best_epoch'], 1)
            # Integrate a baseline's full-test metrics and cached selected masks.
            import evaluate_studio as baseline
            studio = root / 'studio'; (studio / 'predictions').mkdir(parents=True)
            contract = dict(model=baseline.MODEL, checkpoint_sha256=baseline.CHECKPOINT_SHA256,
                            manifest_sha256=identity, test_ids=[r['id'] for r in manifest['splits']['test']],
                            size=64, boundary_tolerance=2, classes=dict(rooms=review.ROOMS, icons=review.ICONS))
            contract_sha = hashlib.sha256(json.dumps(contract, sort_keys=True).encode()).hexdigest()
            (studio / 'contract.json').write_text(json.dumps(contract))
            (studio / 'test-metrics.json').write_text(json.dumps(synthetic_results()))
            (studio / 'provenance.json').write_text(json.dumps(dict(test_count=400,
                model=baseline.MODEL, checkpoint=dict(sha256=baseline.CHECKPOINT_SHA256),
                contract_sha256=contract_sha,
                test_metrics_sha256=hashlib.sha256((studio / 'test-metrics.json').read_bytes()).hexdigest())))
            selected = json.loads((output / 'selection.json').read_text())['ids']
            for sample_id in selected:
                np.savez_compressed(baseline.cache_path(studio, sample_id), id=sample_id,
                    identity=contract_sha, masks=np.zeros((2, 64, 64), dtype=np.uint8), inference_seconds=.1)
            combined = root / 'combined'
            with patch.object(baseline, 'SIZE', 64):
                review.review(data, runs, 'test-run', combined, count=2, device_name='cpu', studio_result=studio)
            with Image.open(combined / 'plan-01.png') as rendered:
                self.assertEqual(rendered.size, (1920, 1238))
            self.assertIn('studio-hourglass-tta4', (combined / 'comparison.md').read_text())
            self.assertEqual(before, {p: hashlib.sha256(p.read_bytes()).hexdigest() for p in source_files})
            with self.assertRaisesRegex(ValueError, 'Output already exists'):
                review.review(data, runs, 'test-run', output, count=2)
            wrong = output / 'wrong-selection.json'
            wrong.write_text(json.dumps(dict(manifest_sha256='wrong', split='test', ids=['synthetic/000'])))
            with self.assertRaisesRegex(ValueError, 'different data'):
                review.review(data, runs, 'test-run', root / 'other', selection_path=wrong)

    def test_notebook_embeds_current_review_source(self):
        folder = Path(__file__).resolve().parents[1]
        notebook = json.loads((folder / 'notebooks/review_models_colab.ipynb').read_text())
        source = next(''.join(cell['source']) for cell in notebook['cells']
                      if cell['cell_type'] == 'code' and 'REVIEW_SOURCE =' in ''.join(cell['source']))
        import ast
        tree = ast.parse(source)
        assignment = next(node for node in tree.body if isinstance(node, ast.Assign)
                          and any(isinstance(t, ast.Name) and t.id == 'REVIEW_SOURCE' for t in node.targets))
        self.assertEqual(ast.literal_eval(assignment.value),
                         (folder / 'src/review_predictions.py').read_text(encoding='utf-8'))
        studio = json.loads((folder / 'notebooks/evaluate_studio_colab.ipynb').read_text())
        source = next(''.join(cell['source']) for cell in studio['cells']
                      if cell['cell_type'] == 'code' and 'TOOLS =' in ''.join(cell['source']))
        tree = ast.parse(source)
        tools = ast.literal_eval(next(n.value for n in tree.body if isinstance(n, ast.Assign)
            and any(isinstance(t, ast.Name) and t.id == 'TOOLS' for t in n.targets)))
        for name, content in tools.items():
            self.assertEqual(content, (folder / 'src' / name).read_text(encoding='utf-8'))
        for notebook in (notebook, studio):
            for cell in notebook['cells']:
                if cell['cell_type'] == 'code':
                    ast.parse(''.join(cell['source']))


if __name__ == '__main__':
    unittest.main()
