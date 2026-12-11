"""Exports the game's models to GLB for the Three.js web version.

blender -b -P export_web.py -- takas models ph
Materials keep their names (textures are applied in the browser), so no images are embedded.
"""
import bpy, os, sys, glob

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, "Web", "public", "assets", "models")
PH = os.path.join(ROOT, "Unity", "CrazyTakas", "PolyHaven", "Models")
os.makedirs(OUT, exist_ok=True)
jobs = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else ["takas", "models", "ph"]


def export(path, skins=False):
    kw = dict(filepath=path, export_format="GLB", use_selection=False, export_yup=True, export_apply=True,
              export_animations=False, export_skins=skins, export_cameras=False, export_lights=False)
    try:
        bpy.ops.export_scene.gltf(export_image_format="NONE", **kw)
    except TypeError:
        bpy.ops.export_scene.gltf(**kw)
    print("EXPORTED", os.path.basename(path), os.path.getsize(path) // 1024, "KB")


def strip_images():
    # make sure nothing heavy is embedded even if the NONE image option is unavailable
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        for n in list(m.node_tree.nodes):
            if n.type == "TEX_IMAGE":
                m.node_tree.nodes.remove(n)


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


if "takas" in jobs:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, "blend", "CrazyTakas.blend"))
    keep = {"CrazyTakas", "TakasBody", "HeadDetails", "BodyDetails", "ClawsL", "ClawsR"}
    for o in list(bpy.data.objects):
        if o.name not in keep:
            bpy.data.objects.remove(o, do_unlink=True)
    rig = bpy.data.objects["CrazyTakas"]
    rig.data.pose_position = "REST"
    strip_images()
    export(os.path.join(OUT, "CrazyTakas.glb"), skins=True)

if "models" in jobs:
    for name in ("Car", "DeadTree", "MainKey", "MansionExterior", "PineTree"):
        bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, "blend", name + ".blend"))
        for o in list(bpy.data.objects):
            if o.type in ("CAMERA", "LIGHT"):
                bpy.data.objects.remove(o, do_unlink=True)
        strip_images()
        export(os.path.join(OUT, name + ".glb"))

if "ph" in jobs:
    for d in sorted(glob.glob(os.path.join(PH, "*"))):
        pid = os.path.basename(d)
        fbx = os.path.join(d, pid + ".fbx")
        if not os.path.exists(fbx):
            continue
        clear()
        bpy.ops.import_scene.fbx(filepath=fbx)
        mat = bpy.data.materials.new("PH_" + pid)
        for o in bpy.data.objects:
            if o.type == "MESH":
                o.data.materials.clear()
                o.data.materials.append(mat)
            elif o.type in ("CAMERA", "LIGHT", "EMPTY") and not o.children:
                bpy.data.objects.remove(o, do_unlink=True)
        export(os.path.join(OUT, "ph_" + pid + ".glb"))

# night sky for the web: a smaller copy of the HDRI
if "sky" in jobs:
    clear()
    src = os.path.join(ROOT, "Unity", "CrazyTakas", "PolyHaven", "HDRI", "narrow_moonlit_road_4k.hdr")
    img = bpy.data.images.load(src)
    img.scale(2048, 1024)
    dst = os.path.join(ROOT, "Web", "public", "assets", "sky.hdr")
    img.filepath_raw = dst
    img.file_format = "HDR"
    img.save()
    print("EXPORTED sky.hdr", os.path.getsize(dst) // 1024, "KB")
print("ALL DONE")
