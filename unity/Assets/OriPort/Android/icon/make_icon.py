# The app icon: a blue soul flame, drawn from scratch (no game artwork). GPL-3.0-or-later. Needs numpy, scipy, Pillow.
# Writes background.png and foreground.png (adaptive icon layers, 432 px) and icon.png (both, rounded, 512 px).
import numpy as np
from scipy.ndimage import gaussian_filter as blur
from PIL import Image, ImageDraw
N = 1024
y, x = np.mgrid[0:N, 0:N] / N * 2 - 1            # -1..1 over the whole layer; the safe zone is the middle two thirds

def bez(p, n=60):
    t = np.linspace(0, 1, n)[:, None]; p = np.array(p, float)
    return (1-t)**3*p[0] + 3*(1-t)**2*t*p[1] + 3*(1-t)*t**2*p[2] + t**3*p[3]
def shape(curves):
    pts = np.vstack([bez(c) for c in curves])
    im = Image.new('L', (N, N)); ImageDraw.Draw(im).polygon([((a+1)/2*N, (b+1)/2*N) for a, b in pts], fill=255)
    return np.asarray(im) / 255.0

# The flame: a body with a curling tip, and two licks at its sides.
body = shape([[(0, .44), (-.36, .44), (-.42, .08), (-.22, -.14)], [(-.22, -.14), (-.06, -.32), (-.10, -.44), (.06, -.60)],
              [(.06, -.60), (.04, -.40), (.36, -.22), (.34, .10)], [(.34, .10), (.33, .32), (.20, .44), (0, .44)]])
left = shape([[(-.02, .44), (-.44, .42), (-.54, .02), (-.42, -.22)], [(-.42, -.22), (-.44, 0), (-.30, .10), (-.02, .44)]])
right = shape([[(.02, .44), (.46, .42), (.52, .02), (.40, -.14)], [(.40, -.14), (.42, .04), (.30, .12), (.02, .44)]])
inner = shape([[(0, .40), (-.22, .40), (-.24, .16), (-.10, .02)], [(-.10, .02), (.0, -.10), (-.03, -.20), (.05, -.32)],
               [(.05, -.32), (.05, -.16), (.22, -.04), (.20, .16)], [(.20, .16), (.19, .32), (.12, .40), (0, .40)]])
core = shape([[(0, .37), (-.11, .37), (-.12, .22), (-.02, .10)], [(-.02, .10), (.0, .06), (.0, .04), (.02, -.02)],
              [(.02, -.02), (.04, .08), (.12, .14), (.10, .25)], [(.10, .25), (.09, .33), (.06, .37), (0, .37)]])
flame = np.maximum(body, np.maximum(left, right) * .85)
def soft(m, s): return blur(m, s)

f = soft(flame, 5); i = soft(inner, 16); c = soft(core, 14)
glow = soft(flame, 34) * .75 + soft(flame, 90) * .8
grad = np.clip((y + .6) / 1.05, 0, 1)                                     # tip to base
deep, mid, pale, white = [np.array(v) / 255 for v in ((20, 92, 235), (52, 190, 255), (166, 240, 255), (255, 255, 255))]
col = deep + (mid - deep) * grad[..., None]
edge = np.clip(f - soft(flame, 16), 0, 1)                                  # a brighter rim
rgb = col * f[..., None]
rgb += (pale - rgb) * (i * .9)[..., None]
rgb += (white - rgb) * c[..., None]
rgb += pale * (edge * .9)[..., None]
rgb += np.array([.10, .45, 1.0]) * (glow * (1 - f) * .95)[..., None]
alpha = np.clip(f + glow * .9, 0, 1)
# sparks
rng = np.random.default_rng(7)
for px, py, r in [(-.30, -.42, .016), (.30, -.40, .020), (-.14, -.56, .011), (.42, -.28, .010), (-.46, -.34, .009), (.20, -.58, .009)]:
    d = np.hypot(x - px, y - py); s = np.exp(-(d / r) ** 2) + .35 * np.exp(-(d / (r * 3)) ** 2)
    rgb += np.array([.75, .95, 1.0]) * s[..., None]; alpha = np.clip(alpha + s, 0, 1)
fg_pre = np.clip(rgb, 0, 1)                                                # light, laid over the background
un = np.where(alpha[..., None] > 1e-3, fg_pre / np.maximum(alpha, 1e-3)[..., None], 0)
fg = np.dstack([np.clip(un, 0, 1), alpha])

# Background: night forest blue, lighter behind the flame, with faint trunks.
d = np.hypot(x, y - .05)
bg = np.array([5, 9, 30]) / 255 + (np.array([26, 58, 138]) / 255) * np.exp(-(d / .62) ** 2)[..., None]
trunks = np.zeros((N, N))
for cx, w, lean in [(-.78, .10, .06), (-.52, .045, -.03), (.60, .06, .04), (.86, .12, -.05)]:
    trunks = np.maximum(trunks, (np.abs(x - cx - lean * y + .015 * np.sin(y * 9 + cx * 5)) < w * (1 + .25 * np.clip(y, 0, 1))).astype(float))
bg *= (1 - .45 * blur(trunks, 5))[..., None]

im = lambda a, s: Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype('uint8')).resize((s, s), Image.LANCZOS)
im(bg, 432).save('background.png'); im(fg, 432).save('foreground.png')
full = Image.alpha_composite(im(np.dstack([bg, np.ones((N, N))]), 768), im(fg, 768)).crop((128, 128, 640, 640))
mask = Image.new('L', (2048, 2048)); ImageDraw.Draw(mask).rounded_rectangle((0, 0, 2047, 2047), 470, fill=255)
full.putalpha(mask.resize((512, 512), Image.LANCZOS)); full.save('icon.png')
