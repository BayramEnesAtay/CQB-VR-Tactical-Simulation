"""Frozen MiT-U-Net-B2 endpoint pilot with a separate head checkpoint."""
import hashlib
import io
import json
from pathlib import Path
import zipfile

import numpy as np
import torch
from torch import nn
from torch.nn import functional as F

from models import build_model


def load_base(archive_path, expected):
    with zipfile.ZipFile(archive_path) as archive:
        pointers = [name for name in archive.namelist() if name.endswith('/checkpoints.json') or name=='checkpoints.json']
        if len(pointers)!=1:
            raise ValueError('Expected one run in the MiT checkpoint archive')
        pointer = pointers[0]
        root = pointer.removesuffix('checkpoints.json')
        best = json.loads(archive.read(pointer))['best']
        name = best['file']
        if Path(name).name != name or best['sha256']!=expected:
            raise ValueError('Unexpected MiT checkpoint pointer')
        payload = archive.read(root+name)
    if hashlib.sha256(payload).hexdigest()!=expected:
        raise ValueError('MiT checkpoint SHA-256 mismatch')
    # This checkpoint contains NumPy optimizer/evaluation metadata.
    core = np._core if hasattr(np,'_core') else np.core
    allowed = [core.multiarray._reconstruct,core.multiarray.scalar,np.ndarray,np.dtype,
               *(type(np.dtype(k)) for k in ('float32','float64','int32','int64','uint8','uint32','uint64','bool'))]
    with torch.serialization.safe_globals(allowed):
        state = torch.load(io.BytesIO(payload),weights_only=True,map_location='cpu')
    recipe = state['config']
    if (recipe['model'],state['next_epoch'],state['sample_limit'])!=('mit-unet-b2',50,0):
        raise ValueError('Expected the full epoch 50 MiT-U-Net-B2 checkpoint')
    base = build_model(recipe,pretrained=False,encoder_config=state['encoder_config'])
    base.load_state_dict(state['model'],strict=True)
    return base, recipe, state['manifest_sha256']


def model_digest(module):
    result = hashlib.sha256()
    for key,tensor in module.state_dict().items():
        result.update(key.encode())
        result.update(tensor.detach().cpu().contiguous().numpy().tobytes())
    return result.hexdigest()


class EndpointMiT(nn.Module):
    def __init__(self,base):
        super().__init__()
        self.base=base.requires_grad_(False).eval()
        self.endpoint=nn.Sequential(nn.Conv2d(64,32,3,padding=1,bias=False),
                                    nn.GroupNorm(8,32),nn.ReLU(),nn.Conv2d(32,16,1),
                                    nn.PixelShuffle(4))
        nn.init.normal_(self.endpoint[3].weight,std=.01)
        nn.init.constant_(self.endpoint[3].bias,-4.595)
        self.joint=False

    def train(self,mode=True):
        super().train(mode)
        self.base.eval()
        if self.joint:
            self.base.blocks[-1].train(mode)
        return self

    def enable_joint_decoder(self):
        """Reserved for a separate, explicitly enabled experiment."""
        self.joint=True
        self.base.blocks[-1].requires_grad_(True)

    def features(self,images):
        if self.joint:
            return self.base.decoder_features(images)
        with torch.no_grad():
            return self.base.decoder_features(images)

    def forward(self,images):
        features=self.features(images)
        return self.base.head(features),self.endpoint(features).squeeze(1)


def gaussian_focal(logits,target,valid,alpha=2,beta=4):
    logits=logits.float()
    target=target.float()
    prob=logits.sigmoid()
    positive=target.eq(1)&valid
    negative=~positive&valid
    pos=-F.logsigmoid(logits)*(1-prob).pow(alpha)
    neg=-F.logsigmoid(-logits)*prob.pow(alpha)*(1-target).pow(beta)
    return (pos[positive].sum()+neg[negative].sum())/positive.sum().clamp_min(1)


def joint_loss(seg_logits,seg_targets,endpoint_logits,heat,valid,weights,endpoint_weight):
    from train import loss_for
    return loss_for(seg_logits,seg_targets,weights)+endpoint_weight*gaussian_focal(endpoint_logits,heat,valid)
