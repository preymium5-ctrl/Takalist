"""
Downloads the free CC0 assets the game uses from Poly Haven (https://polyhaven.com)
into Unity/CrazyTakas/PolyHaven, and builds HDRP mask maps
(R = metallic, G = ambient occlusion, B = detail mask, A = smoothness).

    python Tools/fetch_polyhaven.py

Re-running skips files that already exist.
"""
import json, os, sys, urllib.request
from concurrent.futures import ThreadPoolExecutor
from PIL import Image
import numpy as np

UA = {"User-Agent": "game-asset-fetch/1.0"}
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Unity", "CrazyTakas", "PolyHaven")
BLENDER_TEX = os.path.join(ROOT, "Blender", "textures")

# model id -> resolution
MODELS = {
    "portable_generator": "2k", "metal_jerrycan": "2k", "vintage_flashlight": "2k",
    "large_iron_gate": "2k", "large_castle_door": "2k",
    "GothicBed_01": "1k", "GothicCabinet_01": "1k", "GothicCommode_01": "1k", "gothic_coffee_table": "1k",
    "ArmChair_01": "1k", "Sofa_01": "1k", "Rockingchair_01": "1k", "dining_table": "1k",
    "dining_chair_02": "1k", "wooden_bookshelf_worn": "1k", "vintage_grandfather_clock_01": "1k",
    "ornate_mirror_01": "1k", "Chandelier_02": "1k", "old_bed_frame": "1k", "wheelchair_01": "1k",
    "metal_office_desk": "1k", "steel_frame_shelves_01": "1k", "chemistry_set": "1k",
    "industrial_microscope": "1k", "medical_box": "1k", "old_gas_mask": "1k", "russian_food_cans_01": "1k",
    "wooden_crate_01": "1k", "cardboard_box_01": "1k", "trashbag": "1k", "caged_hanging_light": "1k",
    "Television_01": "1k", "drawer_cabinet": "1k", "old_military_crate": "1k", "metal_tool_chest": "1k",
    "dead_tree_trunk": "1k", "tree_stump_01": "1k", "boulder_01": "1k", "rock_moss_set_01": "1k",
    "covered_car": "1k",
}
# surface textures (tiling) -> resolution
TEXTURES = {
    "wood_floor_worn": "2k", "decrepit_wallpaper": "2k", "damaged_plaster": "2k", "dirty_tiles": "2k",
    "concrete_floor_02": "2k", "rusty_metal_02": "2k", "dark_wooden_planks": "2k", "snow_02": "2k",
    "asphalt_snow": "2k", "rustic_stone_wall": "2k", "roof_slates_02": "2k", "knotted_pine_bark": "1k",
    "denim_fabric": "1k", "painted_plaster_wall": "2k", "metal_plate": "1k",
}
HDRIS = {"narrow_moonlit_road": "4k"}


def get_json(url):
    return json.load(urllib.request.urlopen(urllib.request.Request(url, headers=UA)))


def download(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 0:
        return path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".part"
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA)) as r, open(tmp, "wb") as f:
        while True:
            b = r.read(1 << 20)
            if not b:
                break
            f.write(b)
    os.replace(tmp, path)
    print("  got", os.path.relpath(path, ROOT))
    return path


def pick(files, key, res, fmts=("jpg", "png")):
    m = files.get(key, {}).get(res)
    if not m:
        return None
    for f in fmts:
        if f in m:
            return m[f]["url"]
    return None


def make_mask(arm_path, mask_path):
    if os.path.exists(mask_path):
        return
    arm = np.asarray(Image.open(arm_path).convert("RGB")).astype(np.uint8)
    ao, rough, metal = arm[..., 0], arm[..., 1], arm[..., 2]
    mask = np.stack([metal, ao, np.zeros_like(ao), 255 - rough], axis=-1)
    Image.fromarray(mask, "RGBA").save(mask_path)


def merge_alpha(diff_path, alpha_path, out_path):
    if os.path.exists(out_path):
        return
    d = Image.open(diff_path).convert("RGB")
    a = Image.open(alpha_path).convert("L").resize(d.size)
    d.putalpha(a)
    d.save(out_path)


def fetch_set(asset_id, res, folder, model=False):
    files = get_json(f"https://api.polyhaven.com/files/{asset_id}")
    d = os.path.join(OUT, folder, asset_id)
    got = {}
    for key, short in (("Diffuse", "diff"), ("nor_gl", "nor"), ("arm", "arm"), ("Alpha", "alpha"),
                       ("emissive", "emit")):
        url = pick(files, key, res)
        if url:
            ext = url.rsplit(".", 1)[-1]
            got[short] = download(url, os.path.join(d, f"{asset_id}_{short}.{ext}"))
    if model:
        fbx = files["fbx"][res]["fbx"]["url"]
        got["fbx"] = download(fbx, os.path.join(d, f"{asset_id}.fbx"))
    if "arm" in got:
        make_mask(got["arm"], os.path.join(d, f"{asset_id}_mask.png"))
        os.remove(got["arm"])  # mask replaces it in Unity
    if "alpha" in got and "diff" in got:
        merge_alpha(got["diff"], got["alpha"], os.path.join(d, f"{asset_id}_diffa.png"))
        os.remove(got["diff"])
        os.remove(got["alpha"])
    return asset_id


def main():
    os.makedirs(OUT, exist_ok=True)
    jobs = []
    with ThreadPoolExecutor(6) as ex:
        for k, r in MODELS.items():
            jobs.append(ex.submit(fetch_set, k, r, "Models", True))
        for k, r in TEXTURES.items():
            jobs.append(ex.submit(fetch_set, k, r, "Textures", False))
        for k, r in HDRIS.items():
            def h(k=k, r=r):
                files = get_json(f"https://api.polyhaven.com/files/{k}")
                download(files["hdri"][r]["hdr"]["url"], os.path.join(OUT, "HDRI", f"{k}_{r}.hdr"))
                return k
            jobs.append(ex.submit(h))
        for j in jobs:
            try:
                print("done", j.result())
            except Exception as e:
                print("FAILED", e)
    # Blender needs a couple of textures (with the arm map) to bake Takas' clothes
    os.makedirs(BLENDER_TEX, exist_ok=True)
    for tid in ("denim_fabric",):
        files = get_json(f"https://api.polyhaven.com/files/{tid}")
        for key, short in (("Diffuse", "diff"), ("nor_gl", "nor")):
            download(pick(files, key, "1k"), os.path.join(BLENDER_TEX, f"{tid}_{short}.jpg"))


if __name__ == "__main__":
    main()
