import json
import sys
import tempfile
import unittest
from unittest.mock import patch
from argparse import Namespace
from pathlib import Path
import numpy as np
import torch
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'src'))
from data import letterbox
from models import build_model, logits, encoder_settings
from metrics import Scores
from train import loss_for, save_checkpoint, load_checkpoint, loss_weights
from recipe import class_weights, create_recipes, preflight
import train
from prepare import prepare, exclude_verified_duplicates
from floortrans.loaders.svg_utils import get_icon
from xml.dom import minidom
from bundle import pack, restore
from floortrans.loaders.house import House
from types import SimpleNamespace
import hashlib


class TrainingTests(unittest.TestCase):
    def test_bounded_class_weights_and_weighted_loss(self):
        counts = [1000000]+[1]*10
        weights = class_weights(counts)
        self.assertTrue(all(.25<=w<=5 for w in weights))
        self.assertLess(weights[0],weights[1])
        with self.assertRaises(ValueError): class_weights([100,0])
        config = dict(class_weights=dict(rooms=[1.]*12,icons=weights))
        tensors = loss_weights(config,'cpu')
        output = torch.randn(2,23,8,8,requires_grad=True)
        target = torch.zeros(2,2,8,8,dtype=torch.long)
        target[:,1,2:4]=1
        loss=loss_for(output,target,tensors)
        loss.backward()
        self.assertTrue(torch.isfinite(loss))
        self.assertTrue(torch.isfinite(output.grad).all())

    def test_recipe_creation_is_shared_bound_and_immutable(self):
        from prepare import digest
        from data import ROOMS, ICONS
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            (root/'manifest.json').write_text('{}')
            identity=digest(root/'manifest.json')
            # Synthetic audit input tests recipe logic, not the full dataset audit.
            report=dict(manifest_sha256=identity,size=512,
                splits=dict(train=4195,val=400,test=400),
                classes=dict(rooms=ROOMS,icons=ICONS),
                train_pixels=dict(rooms=[100]*12,icons=[10000]+[1]*10))
            (root/'audit.json').write_text(json.dumps(report))
            with patch('recipe.VERIFIED_MANIFEST',identity):
                create_recipes(root,root/'recipes')
                a=json.loads((root/'recipes/segformer-b2.json').read_text())
                b=json.loads((root/'recipes/mit-unet-b2.json').read_text())
                self.assertEqual(a['class_weights'],b['class_weights'])
                self.assertEqual(a['expected_manifest_sha256'],identity)
                create_recipes(root,root/'recipes')
                a['lr']=999
                (root/'recipes/segformer-b2.json').write_text(json.dumps(a))
                with self.assertRaises(ValueError): create_recipes(root,root/'recipes')

    def test_duplicate_exclusion_requires_matching_bytes(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for name in ('a','b'):
                (root/name).mkdir()
                (root/name/'F1_scaled.png').write_bytes(b'identical-image')
                (root/name/'model.svg').write_text('<svg/>')
            original = dict(train=['a'],val=['b'],test=[])
            adjusted = dict(original)
            excluded = exclude_verified_duplicates(root,adjusted,[('a','val','b')])
            self.assertEqual(adjusted['train'],[])
            self.assertEqual(adjusted['val'],['b'])
            self.assertEqual(original['train'],['a'])
            self.assertEqual(excluded[0]['id'],'a')
            (root/'b/F1_scaled.png').write_bytes(b'different')
            with self.assertRaises(ValueError):
                exclude_verified_duplicates(root,dict(original),[('a','val','b')])

    def test_wall_ids_above_255(self):
        with tempfile.TemporaryDirectory() as temp:
            svg = Path(temp)/'many.svg'
            svg.write_text('<svg>'+'<g id="Wall"/>'*257+'</svg>')
            instance = House.__new__(House)
            def wall(element, number, shape):
                if number == 257:
                    raise RuntimeError('stop after assignment of wall 256')
                return SimpleNamespace(rr=np.array([1]),cc=np.array([1]),end_points=[])
            with patch('floortrans.loaders.house.PolygonWall',side_effect=wall):
                with self.assertRaisesRegex(RuntimeError,'stop after'):
                    instance.__init__(str(svg),4,4)
            self.assertEqual(instance.wall_ids[1,1],256)
            self.assertEqual(instance.walls[1,1],2)

    def test_icon_affine_transforms_return_scalar_coordinates(self):
        for parent in (False, True):
            with self.subTest(parent=parent):
                wrapper = ('class="FixedFurnitureSet" transform="matrix(2,0,0,2,10,20)"'
                           if parent else '')
                doc = minidom.parseString('<svg><g '+wrapper+'>'
                    '<g id="fixture" transform="matrix(1,0,0,1,3,4)">'
                    '<g class="BoundaryPolygon"><polygon points="1,1 5,1 5,5 1,5 "/></g>'
                    '</g></g></svg>')
                icon = next(e for e in doc.getElementsByTagName('g') if e.getAttribute('id') == 'fixture')
                rr, cc, x, y = get_icon(icon)
                expected_x = np.array([4,8,8,4])
                expected_y = np.array([5,5,9,9])
                if parent:
                    expected_x = expected_x*2+10
                    expected_y = expected_y*2+20
                np.testing.assert_array_equal(x, expected_x)
                np.testing.assert_array_equal(y, expected_y)
                self.assertGreater(len(rr),0)
                self.assertEqual(len(rr),len(cc))

    def test_svg_preparation_and_training_resume(self):
        tiny = dict(hidden_sizes=[8,16,40,64], depths=[1,1,1,1],
            num_attention_heads=[1,2,5,8], sr_ratios=[8,4,2,1], decoder_hidden_size=32)
        torch.set_num_threads(2)
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source, prepared = root/'raw', root/'prepared'
            source.mkdir()
            for index, split in enumerate(('train','val','test')):
                (source/(split+'.txt')).write_text('/'+split+'/\n')
                folder = source/split; folder.mkdir()
                Image.new('RGB',(64,64),(250,index,250)).save(folder/'F1_scaled.png')
                (folder/'model.svg').write_text('<svg xmlns="http://www.w3.org/2000/svg">'
                    '<g id="Wall"><polygon points="1,1 62,1 62,6 1,6 "/></g>'
                    '<g id="Wall"><polygon points="1,57 62,57 62,62 1,62 "/></g>'
                    '<g class="Space Kitchen"><polygon points="8,8 55,8 55,55 8,55 "/></g></svg>')
            prepare(source, prepared)
            # Model an interrupted cache made before the exact uint8 repair.
            progress = prepared/'preparation.json'
            signature = json.loads(progress.read_text())
            house_source = Path(sys.modules[House.__module__].__file__).read_text(encoding='utf-8')
            signature['parser']['house.py'] = hashlib.sha256(house_source.replace(
                'self.wall_ids = np.empty((height, width), dtype=np.int32)',
                'self.wall_ids = np.empty((height, width), dtype=np.uint8)').encode()).hexdigest()
            progress.write_text(json.dumps(signature))
            (prepared/'manifest.json').unlink()
            with patch('prepare.House.get_segmentation_tensor', side_effect=AssertionError('Cached SVG was reparsed')):
                prepare(source, prepared, resume=True)
            (prepared/'manifest.json').unlink()
            with patch('prepare.exclude_verified_duplicates', return_value=[]), patch(
                'prepare.House.get_segmentation_tensor', side_effect=AssertionError('Cache lost during split update')):
                prepare(source, prepared, resume=True, deduplicate=True)
            archive = root/'persistent/prepared-v1.zip'
            pack(prepared, archive, require_full=False)
            restored_data = root/'restored'
            restore(archive,restored_data)
            self.assertEqual((prepared/'manifest.json').read_bytes(),
                             (restored_data/'manifest.json').read_bytes())
            audit = json.loads((restored_data/'audit.json').read_text())
            self.assertEqual(sum(audit['train_pixels']['rooms']),512*512)
            self.assertEqual(audit['splits'],dict(train=1,val=1,test=1))
            # Recipe guards must reject smoke/small data, even if its hash is trusted.
            with self.assertRaises(ValueError): create_recipes(restored_data,root/'recipes')
            with self.assertRaises(ValueError): pack(prepared,root/'full.zip')
            with open(archive,'ab') as stream: stream.write(b'corrupt')
            with self.assertRaises(IOError): restore(archive,root/'corrupt')
            with Image.open(prepared/'train/train/rooms.png') as mask:
                self.assertEqual(np.array(mask)[30,30],3)
            config = dict(model='mit-unet-b2', encoder='unused', size=64,
                batch_size=1, accumulation=2, epochs=2, lr=.001, weight_decay=.01,
                seed=42, amp=False, checkpoint_minutes=10, boundary_tolerance=2, workers=0,
                class_weights=dict(rooms=[1.]*12,icons=[.25]+[1.]*10))
            path = root/'config.json'; path.write_text(json.dumps(config))
            args = Namespace(config=str(path), data=str(prepared), run=str(root/'run'),
                epochs=None, size=None, limit=0, resume=False, evaluate=False)
            def tiny_model(*a, **kw):
                return build_model(config, pretrained=False, encoder_config=tiny)
            def interrupt_after_save(*a, **kw):
                save_checkpoint(*a, **kw)
                raise KeyboardInterrupt()
            with patch.object(train,'build_model',side_effect=tiny_model):
                with patch.object(train,'save_checkpoint',side_effect=interrupt_after_save):
                    with self.assertRaises(KeyboardInterrupt): train.main(args)
                self.assertEqual(load_checkpoint(root/'run')['next_epoch'],1)
                args.resume = True
                train.main(args)
                self.assertEqual(load_checkpoint(root/'run')['next_epoch'],2)
                args.evaluate = True
                train.main(args)
                self.assertTrue((root/'run/test-metrics.json').exists())

    def test_padding_and_ids(self):
        image = Image.new('RGB', (8, 4), 'white')
        x, labels = letterbox(image, [Image.new('L', image.size, 2), Image.new('L', image.size, 1)], 16)
        self.assertEqual(x.shape, (16,16,3))
        self.assertTrue((labels[:, :4] == 255).all())
        self.assertTrue((labels[0,4:12] == 2).all())
        self.assertTrue((labels[1,4:12] == 1).all())

    def test_metrics_and_ignore(self):
        truth = np.zeros((1,16,16), dtype=np.int64)
        truth[:,4:12,4:12] = 2
        truth[:,0] = 255
        pred = truth.copy(); pred[:,0] = 1
        score = Scores(3); score.update(pred, truth)
        self.assertEqual(score.result()['miou'], 1.)
        self.assertEqual(score.result()['boundary_f1'], 1.)
        wrong = Scores(3); wrong.update(np.zeros_like(pred), truth)
        self.assertLess(wrong.result()['miou'], 1.)

    def test_both_models_backward_and_restore(self):
        tiny = dict(hidden_sizes=[8,16,40,64], depths=[1,1,1,1],
            num_attention_heads=[1,2,5,8], sr_ratios=[8,4,2,1], decoder_hidden_size=32)
        torch.set_num_threads(2)
        for name in ('segformer-b2', 'mit-unet-b2'):
            with self.subTest(name=name):
                config = {'model': name}
                model = build_model(config, pretrained=False, encoder_config=tiny)
                optimizer = torch.optim.AdamW(model.parameters(), lr=.001)
                x = torch.randn(2,3,64,64)
                target = torch.zeros(2,2,64,64, dtype=torch.long)
                target[:,0,20:40] = 2; target[:,1,25:28] = 1
                loss = loss_for(logits(model,x),target)
                loss.backward(); optimizer.step()
                self.assertTrue(torch.isfinite(loss))
                model.eval()
                with torch.no_grad(): expected = logits(model,x)
                with tempfile.TemporaryDirectory() as temp:
                    state = {'model': model.state_dict(), 'optimizer': optimizer.state_dict()}
                    save_checkpoint(temp, state, best=True)
                    save_checkpoint(temp, state)
                    restored = load_checkpoint(temp)
                    clone = build_model(config, pretrained=False, encoder_config=encoder_settings(model))
                    clone.load_state_dict(restored['model']); clone.eval()
                    with torch.no_grad(): torch.testing.assert_close(expected, logits(clone,x))
                    replacement = torch.optim.AdamW(clone.parameters(), lr=.001)
                    replacement.load_state_dict(restored['optimizer'])
                    loss_for(logits(clone,x), target).backward(); replacement.step()
                    save_checkpoint(temp, state)
                    self.assertLessEqual(len(list(Path(temp).glob('checkpoint-*.pt'))),3)
                    entry = json.loads((Path(temp)/'checkpoints.json').read_text())['latest']
                    with open(Path(temp)/entry['file'], 'ab') as stream: stream.write(b'corrupt')
                    with self.assertRaises(IOError): load_checkpoint(temp)


if __name__ == '__main__':
    unittest.main()
