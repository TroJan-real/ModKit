"""Rehber asistan (Kira) gorsellerini hazirlar: hepsini ayni olcege ve hizaya getirir (kaynaklar zaten saydam).

Kullanim: python3 tools/guide_images.py <kaynak_klasor> [cikti_klasoru]
Cikti: src/ModKit/Assets/guide/<duygu>.png (600x760, saydam). GuideAssistant.CanvasAspect bu boyuta gore.

Olcek: sacin tepesi ile sortun alt kenari arasi her gorselde ayni uzunluga getirilir;
yatayda sortun ortasi tuvalin ortasina gelir. Alt kenar yumusakca silinir (karakter koseden "boy gosterir").
"""
import os
import sys

import numpy as np
from PIL import Image

W, H = 600, 760
TOP, HEM = 92, 700          # sac tepesi ve sort alt kenari hedef satirlari
FADE = 70                   # alttaki yumusak silinme

# Kaynak dosya -> duygu adi (Pictures klasorundeki 15 Aralik seti)
MOODS = {
    '1797346238907.png': 'wave',
    '1797344864898.png': 'point',
    '1797346262540.png': 'smile',
    '1797346247776.png': 'happy',
    '1797346250491.png': 'think',
    '1797346259703.png': 'wink',
    '1797346253789.png': 'shy',
    '1797346246376.png': 'surprised',
    '1797346241224.png': 'pout',
    '1797346242587.png': 'sad',
    '1797346262574.png': 'sleepy',
}


def measure(a, alpha):
    fg = alpha > 0.5
    lum = a.mean(2)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    hair = fg & (r > g * 1.5) & (r > b * 1.4) & (r > 90)
    rows = np.nonzero(hair.sum(1) > 6)[0]
    top = rows[0]
    dark = fg & (lum < 70)
    h = a.shape[0]
    cnt = dark.sum(1)
    lower = np.arange(h) > top + (h - top) * 0.35
    body = np.nonzero(lower & (cnt > cnt[lower].max() * 0.35))[0]
    hem = body[-1]
    band = dark[max(hem - 40, 0):hem]
    xs = np.nonzero(band.any(0))[0]
    cx = (xs[0] + xs[-1]) / 2
    return top, hem, cx


def build(src, dst, name):
    rgba = np.asarray(Image.open(src).convert('RGBA')).astype(np.float32)
    a, alpha = rgba[..., :3], rgba[..., 3] / 255
    top, hem, cx = measure(a, alpha)
    s = (HEM - TOP) / (hem - top)
    im = Image.fromarray(np.dstack([a, alpha * 255]).clip(0, 255).astype(np.uint8), 'RGBA')
    im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    canvas = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ox, oy = round(W / 2 - cx * s), round(TOP - top * s)
    canvas.alpha_composite(im, (max(ox, 0), max(oy, 0)), (max(-ox, 0), max(-oy, 0)))
    arr = np.asarray(canvas).copy()
    ramp = np.ones(H, np.float32)
    ramp[H - FADE:] = np.linspace(1, 0, FADE) ** 1.4
    arr[..., 3] = (arr[..., 3] * ramp[:, None]).astype(np.uint8)
    Image.fromarray(arr, 'RGBA').save(os.path.join(dst, name + '.png'), optimize=True)
    return top, hem, cx, s, ox, oy, im.size


if __name__ == '__main__':
    src = sys.argv[1]
    dst = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(__file__), '..', 'src', 'ModKit', 'Assets', 'guide')
    os.makedirs(dst, exist_ok=True)
    for f, mood in MOODS.items():
        info = build(os.path.join(src, f), dst, mood)
        print(mood, f, 'top/hem/cx', info[:3], 'scale %.3f' % info[3], 'offset', info[4:6], 'size', info[6])
