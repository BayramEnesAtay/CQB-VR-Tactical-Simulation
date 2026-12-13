import sys
from pathlib import Path
import unittest

import numpy as np
from shapely.geometry import Polygon
import torch
from torch import nn

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'src'))

from endpoint_data import rasterize, rotate_pairs
from endpoint_geometry import Span, score_doors
from endpoint_metrics import bucket,paired_bootstrap,peak_matches,peaks
from endpoint_model import EndpointMiT,gaussian_focal,model_digest
from evaluate_endpoints import apply_endpoints


class StubBase(nn.Module):
    def __init__(self):
        super().__init__()
        self.encoder=nn.Sequential(nn.Conv2d(3,64,4,stride=4),nn.Dropout())
        self.head=nn.Conv2d(64,23,1)

    def decoder_features(self,x):
        return self.encoder(x)

    def forward(self,x):
        return self.head(self.decoder_features(x))


class EndpointTests(unittest.TestCase):
    def test_rotation_padding_and_gaussian(self):
        points=np.array([[[40,100],[42,100]],[[0,0],[80,99]]],dtype=np.float32)
        rotated=rotate_pairs(points,1)
        np.testing.assert_equal(rotated[0],[[100,471],[100,469]])
        np.testing.assert_equal(rotate_pairs(points,4),points)
        valid=np.ones((512,512),bool)
        valid[:10]=False
        heat,stats=rasterize(points,valid)
        self.assertEqual(stats,{'outside':1,'collisions':0})
        self.assertEqual(int((heat==1).sum()),3)
        self.assertFalse(heat[:10].any())
        self.assertEqual(len(peaks(heat,valid,.25)),3)

    def test_endpoint_matches_do_not_reuse_peaks(self):
        pairs=np.array([[[0.,0.],[3.,0.]],[[40.,0.],[46.,0.]]])
        pred=np.array([[1.,0.,.9],[45.,0.,.8]])
        result=peak_matches(pairs,pred,4)
        self.assertEqual(result['tp'],2)
        self.assertEqual(result['per_door'],[1,1])
        self.assertEqual([bucket(x) for x in (7.9,8,16,32)],['<8','8-<16','16-<32','>=32'])

    def test_frozen_head_and_padding_gradient(self):
        model=EndpointMiT(StubBase())
        model.train()
        self.assertFalse(any(m.training for m in model.base.modules()))
        original=model_digest(model.base)
        x=torch.rand(1,3,32,32)
        logits,out=model(x)
        self.assertEqual(tuple(out.shape),(1,32,32))
        self.assertTrue(torch.equal(logits,model.base(x)))
        valid=torch.ones_like(out,dtype=torch.bool); valid[:,:4]=False
        target=torch.zeros_like(out); target[:,8,8]=1
        out.retain_grad()
        loss=gaussian_focal(out,target,valid)
        loss.backward()
        self.assertTrue(torch.equal(out.grad[:,:4],torch.zeros_like(out.grad[:,:4])))
        self.assertTrue(all(p.grad is None for p in model.base.parameters()))
        self.assertTrue(any(p.grad is not None for p in model.endpoint.parameters()))
        self.assertEqual(model_digest(model.base),original)

    def test_endpoint_pair_reuse_and_wall_preserved(self):
        door=[Span(0,10,30,20,4).door(),Span(0,11,31,20,4).door()]
        points=np.array([[9.,20.,.97],[28.,20.,.98],[10.,28.,.99],[30.,28.,.99]])
        updated,assigned=apply_endpoints(door,points)
        self.assertEqual(len(assigned),1)
        self.assertEqual(len(updated),len(door))
        self.assertTrue(all(Span.from_door(p).center==20 and Span.from_door(p).thickness==4 for p in updated))

    def test_unchanged_summary_bootstrap_and_object_match(self):
        self.assertEqual(paired_bootstrap([[1,0,1],[2,1,0]],[[1,0,1],[2,1,0]],100,42),[0.,0.])
        door=Span(0,10,20,20,4).door()
        result=score_doors([door,door],[door],{},np.ones(2),np.zeros(2),.5)
        self.assertEqual(result['found'],1)
        self.assertEqual(result['missed'],1)


if __name__=='__main__':
    unittest.main()
