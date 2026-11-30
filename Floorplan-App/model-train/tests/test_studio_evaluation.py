"""Baseline protocol equivalence and interruption/recovery, using synthetic inputs."""
import ast
import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import cv2
import numpy as np
import torch
from PIL import Image
from torch.nn import functional as F

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'src'))
import evaluate_studio as baseline
from data import letterbox, ROOMS, ICONS
from floortrans.loaders.augmentations import RotateNTurns


class StudioEvaluationTests(unittest.TestCase):
    def test_preprocessing_exactly_matches_studio(self):
        tree = ast.parse((ROOT.parent / 'runtime/run_inference.py').read_text(encoding='utf-8'))
        definition = next(n for n in tree.body if isinstance(n, ast.FunctionDef) and n.name == 'prepare_input')
        namespace = dict(MODEL_SIZE=512, np=np, cv2=cv2, torch=torch)
        exec(compile(ast.Module(body=[definition], type_ignores=[]), '<Studio prepare_input>', 'exec'), namespace)
        rng = np.random.default_rng(42)
        for shape in ((93, 301, 3), (401, 87, 3), (512, 512, 3), (1, 4096, 3)):
            image = rng.integers(0, 256, shape, dtype=np.uint8)
            expected, box = namespace['prepare_input'](image)
            actual, actual_box = baseline.prepare_input(image)
            torch.testing.assert_close(actual, expected, rtol=0, atol=0)
            self.assertEqual(box, actual_box)

    def test_tta_and_channel_slices_match_studio_loop(self):
        torch.set_num_threads(2)
        tree = ast.parse((ROOT.parent / 'runtime/run_inference.py').read_text(encoding='utf-8'))
        main = next(n for n in tree.body if isinstance(n, ast.FunctionDef) and n.name == 'main')
        def assignment(node, name):
            return isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == name for t in node.targets)
        start = next(i for i, node in enumerate(main.body) if assignment(node, 'rot'))
        end = next(i for i, node in enumerate(main.body) if assignment(node, 'prediction'))
        reference = ast.Module(body=main.body[start:end+1], type_ignores=[])
        torch.manual_seed(42)
        network = torch.nn.Conv2d(3, 44, kernel_size=3, stride=2, padding=1).eval()
        tensor = torch.randn(1, 3, 32, 32)
        namespace = dict(RotateNTurns=RotateNTurns, torch=torch, F=F, tensor=tensor,
                         model=network, grid=(32, 32))
        exec(compile(reference, '<Studio TTA>', 'exec'), namespace)
        prediction = namespace['prediction']
        expected = np.stack([prediction[0, 21:33].argmax(0).numpy(),
                             prediction[0, 33:44].argmax(0).numpy()]).astype(np.uint8)
        with patch.object(baseline, 'SIZE', 32):
            actual = baseline.predict(network, tensor)
        np.testing.assert_array_equal(expected, actual)

    def test_wrong_checkpoint_rejected_before_unpickling(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / 'wrong.pkl'; path.write_bytes(b'not-a-checkpoint')
            with patch.object(torch, 'load', side_effect=AssertionError('must not unpickle')):
                with self.assertRaisesRegex(ValueError, 'verified Studio checkpoint'):
                    baseline.load_network(path, torch.device('cpu'))

    def test_full_evaluation_resume_and_common_gt(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp); data = root / 'data'; data.mkdir()
            image = np.full((24, 48, 3), 245, dtype=np.uint8)
            Image.fromarray(image).save(data / 'image.png')
            masks = []
            for head in ('rooms', 'icons'):
                mask = np.zeros((24, 48), dtype=np.uint8); mask[4:20, 8:40] = 2
                Image.fromarray(mask).save(data / (head + '.png'))
                masks.append(Image.fromarray(mask))
            records = [dict(id=f'fixture/{i}', image='image.png', rooms='rooms.png', icons='icons.png',
                            image_sha256=baseline.sha(data / 'image.png')) for i in range(3)]
            manifest = dict(smoke_subset=False, splits=dict(test=records))
            (data / 'manifest.json').write_text(json.dumps(manifest))
            manifest_sha = baseline.sha(data / 'manifest.json')
            audit = dict(manifest_sha256=manifest_sha, size=32, classes=dict(rooms=ROOMS, icons=ICONS))
            (data / 'audit.json').write_text(json.dumps(audit))
            checkpoint = root / 'checkpoint.pkl'; checkpoint.write_bytes(b'trusted-fixture')
            output = root / 'results'
            _, truth = letterbox(Image.fromarray(image), masks, 32)
            prediction = truth.copy().astype(np.uint8); prediction[prediction == 255] = 0
            with patch.object(baseline, 'SIZE', 32), patch.object(baseline, 'EXPECTED_COUNT', 3), \
                 patch.object(baseline, 'VERIFIED_MANIFEST', manifest_sha), \
                 patch.object(baseline, 'CHECKPOINT_SHA256', baseline.sha(checkpoint)), \
                 patch.object(baseline, 'load_network', return_value=(torch.nn.Identity(), 8)):
                _, loaded_labels, box = baseline.sample(data, records[0])
                np.testing.assert_array_equal(loaded_labels, truth)
                self.assertEqual(box, (0, 8, 32, 16))
                with patch.object(baseline, 'predict', side_effect=[prediction, KeyboardInterrupt()]):
                    with self.assertRaises(KeyboardInterrupt):
                        baseline.evaluate(data, checkpoint, output, 'cpu')
                self.assertEqual(len(list((output / 'predictions').glob('*.npz'))), 1)
                with patch.object(baseline, 'predict', return_value=prediction) as infer:
                    result = baseline.evaluate(data, checkpoint, output, 'cpu', resume=True)
                    self.assertEqual(infer.call_count, 2)
                self.assertEqual(result['rooms']['miou'], 1.)
                self.assertEqual(result['icons']['boundary_f1'], 1.)
                metadata = json.loads((output / 'provenance.json').read_text())
                self.assertEqual(metadata['current_session']['reused'], 1)
                self.assertEqual(metadata['checkpoint_epoch'], 8)
                self.assertEqual(metadata['test_metrics_sha256'], baseline.sha(output / 'test-metrics.json'))
                with patch.object(baseline, 'predict', side_effect=AssertionError('cache should be reused')):
                    again = baseline.evaluate(data, checkpoint, output, 'cpu', resume=True)
                self.assertEqual(again, result)
                path = baseline.cache_path(output, records[0]['id'])
                with self.assertRaisesRegex(ValueError, 'identity mismatch'):
                    baseline.load_cached(path, 'another-sample', metadata['contract_sha256'])
                with patch.object(baseline, 'TOLERANCE', 3):
                    with self.assertRaisesRegex(ValueError, 'contract differs'):
                        baseline.evaluate(data, checkpoint, output, 'cpu', resume=True)


if __name__ == '__main__':
    unittest.main()
