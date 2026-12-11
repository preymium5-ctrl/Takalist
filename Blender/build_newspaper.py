"""
Renders the in-game newspaper page (headline, photo of Crazy Takas, article) and ages it.
    blender -b -P build_newspaper.py
Output: Unity/CrazyTakas/Resources/Newspaper.png
"""
import bpy, os, math

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
RES = os.path.join(ROOT, "Unity", "CrazyTakas", "Resources")
PHOTO = os.path.join(RES, "TakasPhoto.png")
OUT = os.path.join(RES, "Newspaper_raw.png")
W, H = 15.0, 20.0  # page in scene units (3:4)

bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try:
        scn.render.engine = eng
        break
    except TypeError:
        pass
scn.view_settings.view_transform = "Standard"
scn.render.resolution_x, scn.render.resolution_y = 1536, 2048
scn.render.film_transparent = False


def emit_mat(name, color, image=None):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    if image:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(image)
        nt.links.new(tex.outputs["Color"], em.inputs["Color"])
    else:
        em.inputs["Color"].default_value = (*color, 1)
    return m


INK = emit_mat("Ink", (0.03, 0.03, 0.03))
RED = emit_mat("RedInk", (0.45, 0.02, 0.02))
PAPER = emit_mat("Paper", (0.86, 0.83, 0.74))

world = bpy.data.worlds.new("W")
scn.world = world

bpy.ops.mesh.primitive_plane_add(size=1, location=(W / 2, -H / 2, 0))
paper = bpy.context.active_object
paper.scale = (W, H, 1)
paper.data.materials.append(PAPER)


def text(body, x, y, size, mat=INK, width=None, align="LEFT", bold=False, spacing=1.0):
    cu = bpy.data.curves.new("t", "FONT")
    cu.body = body
    cu.size = size
    cu.align_x = align
    cu.space_line = spacing
    if width:
        cu.text_boxes[0].width = width
    o = bpy.data.objects.new("t", cu)
    scn.collection.objects.link(o)
    o.location = (x, y, 0.01)
    if bold:
        cu.offset = 0.0
        cu.extrude = 0.0
        o.scale = (1.0, 1.0, 1.0)
    o.data.materials.append(mat)
    return o


def rule(y, thick=0.05, x0=0.5, x1=W - 0.5):
    bpy.ops.mesh.primitive_plane_add(size=1, location=((x0 + x1) / 2, y, 0.01))
    r = bpy.context.active_object
    r.scale = (x1 - x0, thick, 1)
    r.data.materials.append(INK)


text("THE NORTHERN TIMES", W / 2, -1.55, 1.25, align="CENTER")
rule(-1.85, 0.06)
text("WINTER EDITION  -  NIGHT ISSUE  -  WEATHER: HEAVY SNOW, ROADS CLOSED", W / 2, -2.25, 0.28, align="CENTER")
rule(-2.45, 0.03)
text("CABANATUAN BOY \"TAKAS\"\nTIED TO MANSION KILLINGS", W / 2, -3.35, 0.82, RED, align="CENTER", spacing=0.95)
text("Abducted as a child and taken to a secret Russian laboratory,\nthe missing boy has come back - changed.",
     W / 2, -5.45, 0.36, align="CENTER", spacing=1.1)
rule(-6.35, 0.03)

# photo (left) with frame + caption
bpy.ops.mesh.primitive_plane_add(size=1, location=(4.1, -9.25, 0.01))
frame = bpy.context.active_object
frame.scale = (6.6, 5.5, 1)
frame.data.materials.append(INK)
bpy.ops.mesh.primitive_plane_add(size=1, location=(4.1, -9.25, 0.02))
ph = bpy.context.active_object
ph.scale = (6.3, 5.2, 1)
ph.data.materials.append(emit_mat("Photo", (1, 1, 1), PHOTO if os.path.exists(PHOTO) else None))
text("LAST KNOWN SIGHTING. Captured by a hunter's trail\ncamera near the abandoned Veselov estate, three\nnights before the latest disappearance.",
     0.85, -12.4, 0.23, spacing=1.15)

col_w = 6.6
p1 = ("Authorities have confirmed that the man locals call "
      "\"Crazy Takas\" is the boy reported missing from Cabanatuan City, "
      "Nueva Ecija, Philippines, more than a decade ago.\n\n"
      "Investigators believe he was abducted and smuggled abroad, where he "
      "became one of the test subjects of a covert Russian experiment program.\n\n"
      "Documents recovered from a burned facility describe injections, surgery "
      "and 'growth trials'. The few subjects who survived were left mutated "
      "and disfigured. Experts say the trauma turned the boy into a "
      "psychopathic serial killer.")
text(p1, 7.8, -6.95, 0.3, width=col_w, spacing=1.15)

p2 = ("Hikers report a long howl that echoes through the woods at night. "
      "Survivors describe heavy breathing in the dark, then a scream "
      "\"that did not sound human.\"\n\n"
      "He is heavyset, with slightly curly hair and cracked pink glasses, and "
      "wears a metal collar stamped with a subject number.")
text(p2, 0.85, -13.75, 0.3, width=col_w, spacing=1.15)
p3 = ("At least eleven people have vanished near the estate since his return. "
      "Power to the mansion was cut years ago; its doors are said to lock "
      "by themselves.\n\n"
      "POLICE WARNING: DO NOT ENTER THE MANSION. IF YOU HEAR THE HOWL, "
      "LEAVE IMMEDIATELY.")
text(p3, 7.8, -13.75, 0.3, width=col_w, spacing=1.15)
rule(-13.35, 0.02, 7.6, W - 0.5)
text("MISSING SINCE CHILDHOOD", 7.8, -12.85, 0.42, RED)
rule(-19.1, 0.03)
text("PAGE 1  -  CONTINUED ON PAGE 4: \"THE VESELOV FILES\"", W / 2, -19.55, 0.24, align="CENTER")

cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scn.collection.objects.link(cam)
cam.data.type = "ORTHO"
cam.data.ortho_scale = H
cam.location = (W / 2, -H / 2, 10)
scn.camera = cam
scn.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print("RENDERED", OUT)
