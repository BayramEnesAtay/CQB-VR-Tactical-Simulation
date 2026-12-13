"""Two 23-channel models: room logits [0:12], icon logits [12:23]."""
import torch
from torch import nn
from torch.nn import functional as F
from transformers import SegformerConfig, SegformerModel, SegformerForSemanticSegmentation


class SCSE(nn.Module):
    def __init__(self, channels):
        super().__init__()
        self.channel = nn.Sequential(nn.AdaptiveAvgPool2d(1),
            nn.Conv2d(channels, max(channels // 16, 1), 1), nn.ReLU(),
            nn.Conv2d(max(channels // 16, 1), channels, 1), nn.Sigmoid())
        self.spatial = nn.Sequential(nn.Conv2d(channels, 1, 1), nn.Sigmoid())

    def forward(self, x):
        return x * self.channel(x) + x * self.spatial(x)


class DecoderBlock(nn.Module):
    def __init__(self, incoming, skip, outgoing):
        super().__init__()
        self.layers = nn.Sequential(nn.Conv2d(incoming + skip, outgoing, 3, padding=1),
            nn.GroupNorm(8, outgoing), nn.ReLU(),
            nn.Conv2d(outgoing, outgoing, 3, padding=1),
            nn.GroupNorm(8, outgoing), nn.ReLU(), SCSE(outgoing))

    def forward(self, x, skip):
        return self.layers(torch.cat((F.interpolate(x, size=skip.shape[-2:],
            mode='bilinear', align_corners=False), skip), dim=1))


class MiTUNet(nn.Module):
    """Project variant, not an exact reproduction of the published wall-only model."""
    def __init__(self, encoder):
        super().__init__()
        self.encoder = encoder
        a, b, c, d = encoder.config.hidden_sizes
        self.blocks = nn.ModuleList([DecoderBlock(d, c, 256),
            DecoderBlock(256, b, 128), DecoderBlock(128, a, 64)])
        self.head = nn.Conv2d(64, 23, 1)

    def decoder_features(self, pixel_values):
        features = self.encoder(pixel_values, output_hidden_states=True).hidden_states
        x = features[-1]
        for block, skip in zip(self.blocks, reversed(features[:-1])):
            x = block(x, skip)
        return x

    def forward(self, pixel_values):
        return self.head(self.decoder_features(pixel_values))


def build_model(config, pretrained=True, encoder_config=None):
    architecture = SegformerConfig(**encoder_config) if encoder_config else SegformerConfig(
        hidden_sizes=[64, 128, 320, 512], depths=[3, 4, 6, 3],
        num_attention_heads=[1, 2, 5, 8], decoder_hidden_size=768)
    architecture.num_labels = 23
    if config['model'] == 'segformer-b2':
        model = SegformerForSemanticSegmentation(architecture)
        if pretrained:
            model.segformer = SegformerModel.from_pretrained(config['encoder'])
        return model
    if config['model'] == 'mit-unet-b2':
        encoder = (SegformerModel.from_pretrained(config['encoder']) if pretrained
                   else SegformerModel(architecture))
        return MiTUNet(encoder)
    raise ValueError('Unknown model: ' + config['model'])


def logits(model, images):
    output = model(images)
    return output.logits if hasattr(output, 'logits') else output


def encoder_settings(model):
    return (model.segformer if hasattr(model, 'segformer') else model.encoder).config.to_dict()
