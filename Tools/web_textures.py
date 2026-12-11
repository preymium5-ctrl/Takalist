"""Converts the game's textures for the web version.

HDRP mask maps (R metal, G AO, A smoothness) become glTF-style ORM maps
(R AO, G roughness, B metal) that Three.js reads directly. Everything is resized and saved as JPG.
"""
import os, glob, shutil
from PIL import Image
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
U = os.path.join(ROOT, "Unity", "CrazyTakas")
OUT = os.path.join(ROOT, "Web", "public", "assets", "tex")
os.makedirs(OUT, exist_ok=True)


def fit(im, size):
    if max(im.size) > size:
        r = size / max(im.size)
        im = im.resize((max(1, int(im.width * r)), max(1, int(im.height * r))), Image.LANCZOS)
    return im


def save_jpg(src, dst, size, q=85):
    im = Image.open(src)
    has_alpha = im.mode in ("RGBA", "LA") and np.asarray(im.convert("RGBA"))[..., 3].min() < 250
    im = fit(im, size)
    if has_alpha:
        im.convert("RGBA").save(os.path.splitext(dst)[0] + ".png", optimize=True)
        return "png"
    im.convert("RGB").save(dst, quality=q)
    return "jpg"


def mask_to_orm(src, dst, size):
    im = fit(Image.open(src).convert("RGBA"), size)
    a = np.asarray(im).astype(np.float32)
    orm = np.stack([a[..., 1], 255 - a[..., 3], a[..., 0]], -1).clip(0, 255).astype(np.uint8)
    Image.fromarray(orm, "RGB").save(dst, quality=88)


def convert_set(folder, pid, size, prefix):
    base = os.path.join(folder, pid)
    kinds = {}
    for suf in ("_diffa.png", "_diff.jpg"):
        if os.path.exists(base + suf):
            kinds["diff"] = save_jpg(base + suf, os.path.join(OUT, prefix + pid + "_diff.jpg"), size)
            break
    if os.path.exists(base + "_nor.jpg"):
        save_jpg(base + "_nor.jpg", os.path.join(OUT, prefix + pid + "_nor.jpg"), size, 90)
        kinds["nor"] = "jpg"
    if os.path.exists(base + "_mask.png"):
        mask_to_orm(base + "_mask.png", os.path.join(OUT, prefix + pid + "_orm.jpg"), size)
        kinds["orm"] = "jpg"
    if os.path.exists(base + "_emit.jpg"):
        save_jpg(base + "_emit.jpg", os.path.join(OUT, prefix + pid + "_emit.jpg"), size)
        kinds["emit"] = "jpg"
    return kinds


manifest = {}
for d in sorted(glob.glob(os.path.join(U, "PolyHaven", "Models", "*"))):
    pid = os.path.basename(d)
    manifest["ph_" + pid] = convert_set(d, pid, 1024, "ph_")
for d in sorted(glob.glob(os.path.join(U, "PolyHaven", "Textures", "*"))):
    pid = os.path.basename(d)
    manifest[pid] = convert_set(d, pid, 1024, "")

T = os.path.join(U, "Models", "Textures")
save_jpg(os.path.join(T, "Takas_BaseColor.png"), os.path.join(OUT, "takas_diff.jpg"), 2048, 90)
save_jpg(os.path.join(T, "Takas_Normal.png"), os.path.join(OUT, "takas_nor.jpg"), 2048, 92)
mask_to_orm(os.path.join(T, "Takas_Mask.png"), os.path.join(OUT, "takas_orm.jpg"), 2048)
save_jpg(os.path.join(U, "Resources", "Newspaper.png"), os.path.join(OUT, "newspaper.jpg"), 1536, 88)

import json
with open(os.path.join(OUT, "manifest.json"), "w") as f:
    json.dump(manifest, f, indent=1)
total = sum(os.path.getsize(p) for p in glob.glob(os.path.join(OUT, "*")))
print("textures:", len(os.listdir(OUT)), "files,", total // (1024 * 1024), "MB")
