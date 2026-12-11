"""Ages the rendered newspaper: sepia photo, grain, water stains, folds, blood smear, torn corner."""
import os, random
from PIL import Image, ImageFilter, ImageDraw, ImageOps
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RES = os.path.join(ROOT, "Unity", "CrazyTakas", "Resources")
random.seed(5)
raw = os.path.join(RES, "Newspaper_raw.png")
if not os.path.exists(raw):
    raw = os.path.join(ROOT, "Blender", "previews", "Newspaper_raw.png")
src = Image.open(raw).convert("RGB")
W, H = src.size
rng = np.random.default_rng(3)
a = np.asarray(src).astype(np.float32) / 255.0

# desaturate + sepia (keeps the red headline a little)
grey = a @ np.array([0.3, 0.59, 0.11], dtype=np.float32)
red_mask = np.clip((a[..., 0] - a[..., 1]) * 4, 0, 1)[..., None]
sepia = np.stack([grey * 1.0, grey * 0.93, grey * 0.78], -1)
a = sepia * (1 - red_mask * 0.7) + a * red_mask * 0.7

# low-frequency stains
def blob_noise(scale):
    n = rng.random((H // scale + 2, W // scale + 2)).astype(np.float32)
    im = Image.fromarray((n * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC)
    return np.asarray(im).astype(np.float32) / 255.0

stain = blob_noise(160) * 0.6 + blob_noise(40) * 0.4
a *= (0.82 + 0.25 * stain)[..., None]
a[..., 2] *= 0.95
# grain
a += rng.normal(0, 0.035, (H, W, 1)).astype(np.float32)
# water rings
img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
d = ImageDraw.Draw(img, "RGBA")
for _ in range(3):
    cx, cy, r = random.randint(0, W), random.randint(0, H), random.randint(120, 260)
    for k in range(6):
        d.ellipse([cx - r - k, cy - r - k, cx + r + k, cy + r + k], outline=(90, 70, 40, 40))
# folds
for y in (H // 2,):
    d.line([(0, y), (W, y)], fill=(60, 50, 35, 90), width=3)
    d.line([(0, y + 4), (W, y + 4)], fill=(255, 250, 230, 50), width=2)
d.line([(W // 2, 0), (W // 2, H)], fill=(60, 50, 35, 60), width=2)
# bloody hand smear near the bottom right
for i in range(40):
    x = int(W * 0.78 + random.gauss(0, 50))
    y = int(H * 0.86 + random.gauss(0, 70))
    rr = random.randint(8, 30)
    d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=(90, 5, 5, 70))
for i in range(4):  # dragged finger streaks, wobbly and fading
    x, y = W * 0.7 + i * 34 + random.uniform(-10, 10), H * 0.8 + random.uniform(-30, 30)
    wdt = random.uniform(10, 16)
    for k in range(40):
        nx, ny = x + random.uniform(-3, 6), y + random.uniform(4, 9)
        d.line([(x, y), (nx, ny)], fill=(80, 4, 4, int(140 * (1 - k / 40))), width=max(2, int(wdt * (1 - k / 55))))
        x, y = nx, ny
img = img.filter(ImageFilter.GaussianBlur(0.6))
# torn top-right corner (alpha)
mask = Image.new("L", (W, H), 255)
md = ImageDraw.Draw(mask)
pts = [(W, 0), (W - 260, 0)]
x, y = W - 260, 0
while x < W:
    x += random.randint(10, 30)
    y += random.randint(8, 26)
    pts.append((min(x, W), y))
pts.append((W, 0))
md.polygon(pts, fill=0)
img.putalpha(mask)
img.save(os.path.join(RES, "Newspaper.png"))
# keep Newspaper_raw.png out of Unity's Resources
if raw.startswith(RES):
    os.replace(raw, os.path.join(ROOT, "Blender", "previews", "Newspaper_raw.png"))
print("saved Newspaper.png", img.size)
