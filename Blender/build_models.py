"""
Crazy Takas - Blender model builder.
Run headless:  blender -b -P build_models.py
Creates every model the Unity game uses, saves a .blend per model in Blender/blend/
and exports FBX files to CrazyTakas/Assets/Models/.
Models face -Y in Blender (Blender "front"), which becomes +Z (forward) in Unity.
"""
import bpy, math, random, os
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT_FBX = os.path.join(ROOT, "Unity", "CrazyTakas", "Models")
OUT_BLEND = os.path.join(HERE, "blend")
OUT_PREVIEW = os.path.join(HERE, "previews")
OUT_TEX = os.path.join(ROOT, "Unity", "CrazyTakas", "Resources")
for d in (OUT_FBX, OUT_BLEND, OUT_PREVIEW, OUT_TEX):
    os.makedirs(d, exist_ok=True)

random.seed(7)
UV_CUBE = 2.0  # metres per texture tile (set per model)

# ---------------------------------------------------------------- helpers
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

_mats = {}
def mat(name, color, rough=0.6, metal=0.0, emit=None, emit_strength=0.0, alpha=1.0):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    m.diffuse_color = (color[0], color[1], color[2], alpha)
    nt = m.node_tree
    if nt:
        b = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if b:
            def setin(names, val):
                for nm in names:
                    if nm in b.inputs:
                        b.inputs[nm].default_value = val
                        return
            setin(["Base Color"], (color[0], color[1], color[2], 1.0))
            setin(["Roughness"], rough)
            setin(["Metallic"], metal)
            setin(["Alpha"], alpha)
            if emit:
                setin(["Emission Color", "Emission"], (emit[0], emit[1], emit[2], 1.0))
                setin(["Emission Strength"], emit_strength)
    return m

def assign(obj, m):
    obj.data.materials.clear()
    obj.data.materials.append(m)

def smooth(obj):
    for p in obj.data.polygons:
        p.use_smooth = True

def finish(obj, name, m, sm=True, loc=None):
    obj.name = name
    if m:
        assign(obj, m)
    if sm:
        smooth(obj)
    return obj

def sphere(name, loc, scale, m, seg=24, rings=16):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=1, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return finish(o, name, m)

def ico(name, loc, r, m, sub=2):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=r, location=loc)
    return finish(bpy.context.active_object, name, m)

def cyl(name, loc, r, depth, m, rot=(0, 0, 0), verts=16, sm=True):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=depth, location=loc, rotation=rot)
    return finish(bpy.context.active_object, name, m, sm)

def cone(name, loc, r1, r2, depth, m, rot=(0, 0, 0), verts=12, sm=True):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc, rotation=rot)
    return finish(bpy.context.active_object, name, m, sm)

def box(name, loc, size, m, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = size
    return finish(o, name, m, sm=False)

def torus(name, loc, R, r, m, rot=(0, 0, 0), maj=24, mn=8):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=maj, minor_segments=mn,
                                     location=loc, rotation=rot)
    return finish(bpy.context.active_object, name, m)

def limb(name, a, b, r, m, verts=14):
    """Cylinder between points a and b."""
    a, b = Vector(a), Vector(b)
    mid = (a + b) / 2
    d = b - a
    o = cyl(name, mid, r, d.length, m, verts=verts)
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("Z", "Y")
    return o

def apply_all(objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

def join(objs, name, pivot=(0, 0, 0)):
    objs = [o for o in objs if o]
    apply_all(objs)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    # world-scale box UVs so tiling PBR textures keep real-world size in Unity
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.cube_project(cube_size=UV_CUBE, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.context.scene.cursor.location = pivot
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.context.scene.cursor.location = (0, 0, 0)
    return o

def empty(name, loc=(0, 0, 0)):
    o = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(o)
    o.location = loc
    return o

def parent(child, par):
    mw = child.matrix_world.copy()
    child.parent = par
    child.matrix_world = mw

def jitter_mesh(obj, amount, seed=1):
    rnd = random.Random(seed)
    for v in obj.data.vertices:
        v.co += Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * amount

def export(name):
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_BLEND, name + ".blend"))
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT_FBX, name + ".fbx"),
        use_selection=False,
        object_types={"EMPTY", "MESH"},
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_mesh_modifiers=True,
        path_mode="AUTO",
    )
    print("EXPORTED", name)

def preview(name, target_h, dist_mul=2.2, elev=0.25, side=-0.45, res=640):
    """Quick Workbench render so we can check the model."""
    scn = bpy.context.scene
    try:
        scn.render.engine = "BLENDER_WORKBENCH"
    except TypeError:
        pass
    scn.display.shading.light = "STUDIO"
    scn.display.shading.color_type = "MATERIAL"
    scn.display.shading.show_shadows = True
    scn.render.resolution_x = res
    scn.render.resolution_y = res
    cam_d = bpy.data.cameras.new("PrevCam")
    cam = bpy.data.objects.new("PrevCam", cam_d)
    scn.collection.objects.link(cam)
    center = Vector((0, 0, target_h * 0.5))
    eye = center + Vector((side, -1, elev)).normalized() * target_h * dist_mul
    cam.location = eye
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = (center - eye).to_track_quat("-Z", "Y")
    scn.camera = cam
    scn.render.filepath = os.path.join(OUT_PREVIEW, name + ".png")
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


# ================================================================ CRAZY TAKAS
def build_takas():
    reset()
    M = dict(
        skin=mat("Takas_Skin", (0.5, 0.42, 0.37), 0.55),
        flesh=mat("Takas_Flesh", (0.38, 0.06, 0.07), 0.35),
        vein=mat("Takas_Vein", (0.16, 0.05, 0.16), 0.4),
        shirt=mat("Takas_Shirt", (0.42, 0.40, 0.35), 0.9),
        pants=mat("Takas_Pants", (0.07, 0.08, 0.10), 0.9),
        blood=mat("Takas_Blood", (0.22, 0.0, 0.0), 0.2),
        hair=mat("Takas_Hair", (0.05, 0.03, 0.02), 0.8),
        frame=mat("Takas_PinkFrame", (1.0, 0.25, 0.6), 0.3),
        lens=mat("Takas_PinkLens", (1.0, 0.55, 0.8), 0.05, alpha=0.45),
        eye=mat("Takas_EyeGlow", (1.0, 0.95, 0.6), 0.2, emit=(1.0, 0.9, 0.4), emit_strength=3.0),
        pupil=mat("Takas_Pupil", (0.0, 0.0, 0.0), 0.1),
        mouth=mat("Takas_Mouth", (0.06, 0.0, 0.0), 0.3),
        teeth=mat("Takas_Teeth", (0.75, 0.68, 0.45), 0.4),
        metal=mat("Takas_Metal", (0.3, 0.3, 0.32), 0.35, metal=1.0),
        stitch=mat("Takas_Stitch", (0.02, 0.02, 0.02), 0.7),
        claw=mat("Takas_Claw", (0.15, 0.12, 0.08), 0.3),
        tumor=mat("Takas_Tumor", (0.45, 0.2, 0.22), 0.45),
        socket=mat("Takas_Socket", (0.03, 0.0, 0.0), 0.6),
    )

    # ---------------- body (torso, belly, growths, stitches, collar, implants)
    parts = []
    parts.append(sphere("torso", (0, 0.02, 1.18), (0.43, 0.36, 0.42), M["shirt"]))
    parts.append(sphere("chest", (0, 0.02, 1.44), (0.46, 0.31, 0.26), M["shirt"]))
    belly = sphere("belly", (0, -0.13, 1.02), (0.37, 0.31, 0.3), M["skin"])
    jitter_mesh(belly, 0.012, 3)
    parts.append(belly)
    parts.append(sphere("hips", (0, 0.02, 0.9), (0.38, 0.3, 0.18), M["pants"]))
    # hunch growth on back + tumours (mutation)
    parts.append(sphere("hunch", (0.12, 0.24, 1.55), (0.24, 0.2, 0.22), M["flesh"]))
    for i in range(9):
        a = random.uniform(-1.2, 1.4)
        parts.append(ico("tumor", (0.12 + math.sin(a) * 0.22, 0.32 + random.uniform(-0.05, 0.08),
                                   1.5 + math.cos(a) * 0.17), random.uniform(0.04, 0.09), M["flesh"]))
    for i in range(6):
        parts.append(limb("vein", (random.uniform(-0.05, 0.3), 0.36, random.uniform(1.35, 1.7)),
                          (random.uniform(-0.1, 0.35), 0.3, random.uniform(1.3, 1.75)), 0.012, M["vein"], 6))
    # surgical stitches across exposed belly
    for i in range(9):
        z = 0.86 + i * 0.04
        parts.append(box("stitchV", (0.0, -0.43, z), (0.006, 0.01, 0.03), M["stitch"]))
        parts.append(box("stitchH", (0.0, -0.435, z), (0.05, 0.008, 0.007), M["stitch"]))
    for i in range(7):  # second scar, diagonal
        x = -0.28 + i * 0.045
        parts.append(box("stitchD", (x, -0.36 + abs(x) * 0.1, 1.12 - i * 0.02), (0.045, 0.008, 0.007), M["stitch"],
                         rot=(0, 0.6, 0)))
    # blood on shirt
    for i in range(7):
        bx, bz = random.uniform(-0.3, 0.3), random.uniform(1.25, 1.55)
        by = 0.02 - 0.31 * math.sqrt(max(0.0, 1 - (bx / 0.46) ** 2 - ((bz - 1.44) / 0.26) ** 2)) if abs(bz - 1.44) < 0.26 else -0.3
        b = sphere("blood", (bx, by + 0.01, bz), (random.uniform(0.05, 0.11), 0.012, random.uniform(0.04, 0.12)), M["blood"], 10, 6)
        jitter_mesh(b, 0.01, i)
        parts.append(b)
    # experiment collar + tag
    parts.append(torus("collar", (0, 0, 1.69), 0.16, 0.035, M["metal"]))
    for a in range(6):
        ang = a / 6 * math.tau
        parts.append(cyl("bolt", (math.cos(ang) * 0.19, math.sin(ang) * 0.19, 1.69), 0.015, 0.04, M["metal"],
                         rot=(0, math.pi / 2, ang)))
    parts.append(box("tag", (0.0, -0.2, 1.62), (0.06, 0.01, 0.04), M["metal"]))
    # implants sticking out of back
    for i, (x, z) in enumerate([(-0.18, 1.4), (-0.05, 1.25), (0.22, 1.3)]):
        parts.append(limb("implant", (x, 0.3, z), (x * 1.4, 0.55, z + 0.12), 0.02, M["metal"], 8))
        parts.append(cyl("implantCap", (x * 1.4, 0.55, z + 0.12), 0.035, 0.03, M["metal"]))
    body = join(parts, "Body", (0, 0, 0.85))

    # ---------------- head (pivot at neck)
    hp = []
    head = sphere("skull", (0, -0.02, 1.93), (0.21, 0.22, 0.25), M["skin"])
    jitter_mesh(head, 0.006, 9)
    hp.append(head)
    hp.append(sphere("neck", (0, 0.0, 1.74), (0.17, 0.16, 0.1), M["skin"]))
    for sx in (-1, 1):  # chubby cheeks
        hp.append(sphere("cheek", (sx * 0.13, -0.12, 1.86), (0.09, 0.08, 0.08), M["skin"]))
    hp.append(sphere("chin", (0, -0.06, 1.74), (0.15, 0.13, 0.07), M["skin"]))
    # swollen mutation on right side of head with veins
    tum = sphere("headTumor", (0.16, 0.03, 2.0), (0.1, 0.11, 0.1), M["tumor"])
    jitter_mesh(tum, 0.012, 5)
    hp.append(tum)
    hp.append(ico("headTumor2", (0.2, -0.05, 2.07), 0.045, M["tumor"]))
    hp.append(ico("headTumor3", (0.12, -0.12, 2.1), 0.035, M["tumor"]))
    for i in range(5):
        hp.append(limb("hvein", (0.12, -0.05 + i * 0.03, 1.95 + i * 0.02),
                       (0.25, 0.02 + i * 0.02, 2.05 - i * 0.03), 0.008, M["vein"], 6))
    # too-wide mouth cavity + upper teeth
    hp.append(sphere("mouth", (0, -0.155, 1.83), (0.16, 0.07, 0.04), M["mouth"]))
    for sx in (-1, 1):  # mouth torn open into the cheeks
        hp.append(box("cheekCut", (sx * 0.17, -0.19, 1.845), (0.08, 0.02, 0.012), M["mouth"], rot=(0, sx * -0.35, sx * 0.5)))
        for i in range(3):
            hp.append(box("cutStitch", (sx * (0.15 + i * 0.03), -0.205 + i * 0.012, 1.845 + i * 0.01), (0.004, 0.012, 0.03), M["stitch"], rot=(0, 0, sx * 0.5)))
    for i in range(13):
        x = -0.13 + i * (0.26 / 12)
        y = -0.222 + (x / 0.14) ** 2 * 0.06
        ln = random.uniform(0.035, 0.06)
        hp.append(cone("tooth", (x, y, 1.86 - ln / 2 + 0.01), 0.013, 0.0, ln, M["teeth"], rot=(math.pi + random.uniform(-0.2, 0.2), random.uniform(-0.2, 0.2), 0), verts=5))
    # eyes (glowing, sickly) + pupils
    for sx in (-1, 1):
        hp.append(sphere("socket", (sx * 0.075, -0.222, 1.965), (0.05, 0.02, 0.04), M["socket"], 14, 8))
        hp.append(sphere("eye", (sx * 0.075, -0.232, 1.962), (0.024, 0.012, 0.022), M["eye"], 12, 8))
        hp.append(sphere("pupil", (sx * 0.072, -0.244, 1.962), (0.006, 0.003, 0.014), M["pupil"], 8, 6))
    for sx in (-1, 1):
        hp.append(sphere("brow", (sx * 0.08, -0.215, 2.02), (0.065, 0.025, 0.02), M["skin"], 12, 8))
    # PINK GLASSES (right lens shattered)
    gy = -0.262
    for sx in (-1, 1):
        hp.append(torus("frame", (sx * 0.078, gy, 1.965), 0.058, 0.008, M["frame"], rot=(math.pi / 2, 0, 0), maj=28))
        hp.append(limb("temple", (sx * 0.135, gy + 0.005, 1.975), (sx * 0.215, 0.0, 1.95), 0.007, M["frame"], 6))
    hp.append(limb("bridge", (-0.022, gy, 1.975), (0.022, gy, 1.975), 0.007, M["frame"], 6))
    hp.append(cyl("lensL", (-0.078, gy, 1.965), 0.055, 0.004, M["lens"], rot=(math.pi / 2, 0, 0), verts=24))
    shard = cyl("lensShard", (0.06, gy, 1.94), 0.03, 0.004, M["lens"], rot=(math.pi / 2, 0, 0.4), verts=3)
    hp.append(shard)
    # slightly curly hair: clumps of small curls over the top of the head
    for i in range(110):
        th = random.uniform(0, math.tau)
        ph = random.uniform(0.0, 1.15)
        x = math.sin(ph) * math.cos(th) * 0.215
        y = -0.02 + math.sin(ph) * math.sin(th) * 0.225
        z = 1.93 + math.cos(ph) * 0.255
        if y < -0.17 and z < 2.1:  # keep forehead clear
            continue
        if x > 0.1 and z < 2.12:  # tumour side is bald (shaved for surgery)
            continue
        if random.random() < 0.55:
            hp.append(torus("curl", (x, y, z), random.uniform(0.022, 0.032), 0.012, M["hair"],
                            rot=(random.uniform(0, 3), random.uniform(0, 3), random.uniform(0, 3)), maj=10, mn=5))
        else:
            hp.append(ico("curlb", (x, y, z), random.uniform(0.025, 0.04), M["hair"], 1))
    # surgery scar on scalp
    for i in range(6):
        hp.append(box("scalpStitch", (0.1 + i * 0.012, -0.05 + i * 0.03, 2.15 - i * 0.012), (0.03, 0.006, 0.006),
                      M["stitch"], rot=(0, 0.5, 0.9)))
    # blood dripping from mouth
    for i in range(5):
        dx = random.uniform(-0.1, 0.1)
        hp.append(limb("drip", (dx, -0.2, 1.8), (dx * 1.05, -0.19, 1.8 - random.uniform(0.04, 0.1)), 0.006, M["blood"], 6))
    headObj = join(hp, "Head", (0, 0, 1.72))

    # jaw (pivot at hinge)
    jp = [sphere("jaw", (0, -0.1, 1.78), (0.15, 0.11, 0.05), M["skin"])]
    jp.append(sphere("jawMouth", (0, -0.14, 1.8), (0.13, 0.06, 0.025), M["mouth"]))
    for i in range(11):
        x = -0.11 + i * 0.022
        jp.append(cone("ltooth", (x, -0.2 + abs(x) * 0.35, 1.81), 0.01, 0.0, 0.03, M["teeth"], verts=6))
    jaw = join(jp, "Jaw", (0, -0.02, 1.82))

    # ---------------- arms (pivot at shoulder). Left arm mutated: much longer, claws
    def arm(side, length_mul, name):
        sx = 1 if side == "L" else -1  # character's left is +X in Blender (facing -Y)
        sh = Vector((sx * 0.48, 0.02, 1.52))
        el = sh + Vector((sx * 0.08, 0.02, -0.42 * length_mul))
        wr = el + Vector((sx * 0.03, -0.06, -0.46 * length_mul))
        ap = [sphere("shoulder", sh, (0.125, 0.125, 0.13), M["shirt"])]
        ap.append(limb("upper", sh, el, 0.105, M["shirt"] if side == "R" else M["skin"]))
        ap.append(sphere("elbow", el, (0.09, 0.09, 0.09), M["skin"]))
        ap.append(limb("fore", el, wr, 0.085, M["skin"]))
        ap.append(sphere("hand", wr + Vector((0, 0, -0.04)), (0.075, 0.05, 0.09), M["skin"]))
        for f in range(4):
            fx = (f - 1.5) * 0.03
            base = wr + Vector((fx, -0.01, -0.1))
            tip = base + Vector((fx * 0.5, -0.04, -0.13 * length_mul))
            ap.append(limb("finger", base, tip, 0.014, M["skin"], 6))
            ap.append(cone("claw", tip + Vector((0, -0.005, -0.03)), 0.012, 0.0, 0.07 * length_mul, M["claw"],
                           rot=(math.pi + 0.3, 0, 0), verts=6))
        for i in range(2):  # blood on hands
            ap.append(sphere("hblood", wr + Vector((random.uniform(-0.06, 0.06), -0.05, random.uniform(-0.12, 0.05))),
                             (0.03, 0.015, 0.03), M["blood"], 8, 6))
        if side == "L":
            for i in range(4):
                p = sh.lerp(wr, random.uniform(0.2, 0.9))
                ap.append(ico("armTumor", p + Vector((sx * 0.07, 0.05, 0)), random.uniform(0.04, 0.07), M["flesh"]))
        return join(ap, name, sh)

    armL = arm("L", 1.6, "ArmL")
    armR = arm("R", 1.0, "ArmR")

    # ---------------- legs (pivot at hip)
    def leg(sx, name):
        hip = Vector((sx * 0.2, 0.02, 0.88))
        kn = Vector((sx * 0.22, -0.02, 0.47))
        an = Vector((sx * 0.22, 0.03, 0.09))
        lp = [sphere("thigh", hip.lerp(kn, 0.4), (0.17, 0.17, 0.27), M["pants"])]
        lp.append(limb("shin", kn, an, 0.12, M["pants"]))
        lp.append(sphere("knee", kn, (0.13, 0.13, 0.12), M["pants"]))
        lp.append(sphere("foot", (an.x, -0.06, 0.06), (0.1, 0.17, 0.07), M["skin"]))
        for t in range(4):  # bare, dirty toes
            lp.append(sphere("toe", (an.x + (t - 1.5) * 0.04, -0.21, 0.04), (0.022, 0.03, 0.02), M["skin"], 8, 6))
        for i in range(0):
            lp.append(sphere("lblood", (an.x + random.uniform(-0.1, 0.1), -0.12, random.uniform(0.3, 0.8)),
                             (0.05, 0.02, 0.06), M["blood"], 8, 6))
        return join(lp, name, hip)

    legL = leg(1, "LegL")
    legR = leg(-1, "LegR")

    root = empty("CrazyTakas")
    for o in (body, legL, legR):
        parent(o, root)
    parent(headObj, body)
    parent(jaw, headObj)
    parent(armL, body)
    parent(armR, body)
    # menacing default pose: slight hunch + head tilt
    body.rotation_euler = (math.radians(-8), 0, 0)
    headObj.rotation_euler = (math.radians(6), math.radians(-14), 0)
    jaw.rotation_euler = (math.radians(24), 0, 0)
    export("CrazyTakas")
    preview("CrazyTakas", 2.2)
    # close-up "newspaper photo" of the face (front, harsh light)
    scn = bpy.context.scene
    scn.display.shading.light = "STUDIO"
    cam_d = bpy.data.cameras.new("FaceCam")
    cam_d.lens = 85
    cam = bpy.data.objects.new("FaceCam", cam_d)
    scn.collection.objects.link(cam)
    target = Vector((0, -0.05, 1.95))
    eye = target + Vector((0.25, -1.6, 0.05))
    cam.location = eye
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = (target - eye).to_track_quat("-Z", "Y")
    scn.camera = cam
    scn.render.resolution_x = 512
    scn.render.resolution_y = 512
    scn.render.filepath = os.path.join(OUT_TEX, "TakasPhoto.png")
    bpy.ops.render.render(write_still=True)


# ================================================================ GENERATOR
def build_generator():
    reset()
    paint = mat("Gen_Paint", (0.75, 0.5, 0.02), 0.6)
    metal = mat("Gen_Metal", (0.25, 0.25, 0.27), 0.4, metal=1.0)
    rubber = mat("Gen_Rubber", (0.02, 0.02, 0.02), 0.9)
    rust = mat("Gen_Rust", (0.3, 0.12, 0.04), 0.9)
    p = []
    w, d, h = 0.9, 0.6, 0.7
    # tube frame
    for x in (-w / 2, w / 2):
        for y in (-d / 2, d / 2):
            p.append(cyl("post", (x, y, h / 2 + 0.05), 0.025, h, metal))
        p.append(limb("top", (x, -d / 2, h + 0.05), (x, d / 2, h + 0.05), 0.025, metal))
        p.append(limb("bot", (x, -d / 2, 0.08), (x, d / 2, 0.08), 0.025, metal))
    for y in (-d / 2, d / 2):
        p.append(limb("topx", (-w / 2, y, h + 0.05), (w / 2, y, h + 0.05), 0.025, metal))
    p.append(box("engine", (-0.1, 0, 0.32), (0.5, 0.42, 0.4), metal))
    p.append(box("alternator", (0.25, 0, 0.3), (0.28, 0.36, 0.34), paint))
    p.append(cyl("tank", (0, 0, 0.62), 0.22, 0.7, paint, rot=(0, math.pi / 2, 0), verts=24))
    p.append(cyl("cap", (0.1, 0, 0.85), 0.05, 0.05, rubber))
    p.append(cyl("muffler", (-0.3, -0.22, 0.35), 0.06, 0.25, rust, rot=(0, math.pi / 2, 0)))
    p.append(limb("exhaust", (-0.42, -0.22, 0.35), (-0.5, -0.32, 0.45), 0.02, rust, 8))
    p.append(box("panel", (0.25, -0.19, 0.32), (0.2, 0.02, 0.18), rubber))
    p.append(cyl("recoil", (-0.36, 0, 0.32), 0.12, 0.05, paint, rot=(0, math.pi / 2, 0)))
    p.append(box("handle", (-0.4, 0, 0.42), (0.02, 0.06, 0.02), rubber))
    for x in (-0.35, 0.35):
        p.append(cyl("wheel", (x, d / 2 + 0.03, 0.08), 0.08, 0.05, rubber, rot=(math.pi / 2, 0, 0)))
    for i in range(6):
        p.append(sphere("rustspot", (random.uniform(-0.3, 0.3), random.uniform(-0.08, 0.08), 0.835),
                        (0.04, 0.04, 0.006), rust, 8, 6))
    join(p, "Generator", (0, 0, 0))
    bulb = sphere("GenBulb", (0.25, -0.2, 0.45), (0.03, 0.03, 0.03),
                  mat("Gen_Bulb", (0.2, 0.05, 0.05), 0.3, emit=(1, 0.1, 0.05), emit_strength=0.0))
    export("Generator")
    preview("Generator", 0.9)


# ================================================================ GAS CAN
def build_gascan():
    reset()
    red = mat("Gas_Red", (0.55, 0.03, 0.02), 0.45, metal=0.3)
    blk = mat("Gas_Black", (0.02, 0.02, 0.02), 0.6)
    yel = mat("Gas_Label", (0.9, 0.7, 0.05), 0.5)
    p = [box("body", (0, 0, 0.2), (0.32, 0.16, 0.38), red)]
    bpy.context.view_layer.objects.active = p[0]
    bev = p[0].modifiers.new("bev", "BEVEL")
    bev.width = 0.02
    bev.segments = 2
    p.append(box("ridge1", (0, -0.081, 0.2), (0.24, 0.01, 0.02), red, rot=(0, 0.7, 0)))
    p.append(box("ridge2", (0, -0.081, 0.2), (0.24, 0.01, 0.02), red, rot=(0, -0.7, 0)))
    p.append(box("label", (0, -0.085, 0.12), (0.12, 0.005, 0.06), yel))
    for x in (-0.08, 0.02, 0.1):
        p.append(limb("handle", (x - 0.03, 0, 0.39), (x + 0.03, 0, 0.39), 0.018, red, 8))
    p.append(box("handleTop", (0.01, 0, 0.44), (0.24, 0.035, 0.03), red))
    p.append(cyl("neck", (0.13, 0, 0.42), 0.03, 0.06, blk, rot=(0, 0.5, 0)))
    p.append(cyl("capg", (0.15, 0, 0.455), 0.034, 0.025, blk, rot=(0, 0.5, 0)))
    join(p, "GasCan", (0, 0, 0))
    export("GasCan")
    preview("GasCan", 0.45)


# ================================================================ MAIN KEY
def build_key():
    global UV_CUBE
    UV_CUBE = 0.1
    reset()
    brass = mat("Key_Brass", (0.8, 0.55, 0.15), 0.25, metal=1.0)
    red = mat("Key_Tag", (0.5, 0.02, 0.02), 0.6)
    p = [torus("bow", (0, 0, 0.0), 0.05, 0.012, brass, rot=(math.pi / 2, 0, 0))]
    p.append(torus("bowInner", (0, 0, 0.0), 0.025, 0.008, brass, rot=(math.pi / 2, 0, 0)))
    p.append(limb("shaft", (0.05, 0, 0), (0.24, 0, 0), 0.01, brass, 10))
    p.append(sphere("collarK", (0.07, 0, 0), (0.016, 0.016, 0.016), brass, 12, 8))
    for i, hh in enumerate([0.035, 0.022, 0.04]):
        p.append(box("bit", (0.2 + i * 0.016, 0, -hh / 2), (0.012, 0.008, hh), brass))
    p.append(limb("ring", (-0.05, 0, 0), (-0.08, 0, -0.03), 0.004, brass, 6))
    p.append(box("tag", (-0.1, 0, -0.07), (0.05, 0.005, 0.07), red))
    join(p, "MainKey", (0.08, 0, 0))
    export("MainKey")


# ================================================================ PINE / DEAD TREES
def build_trees():
    global UV_CUBE
    UV_CUBE = 1.5
    reset()
    bark = mat("Tree_Bark", (0.07, 0.04, 0.025), 0.95)
    needles = mat("Tree_Needles", (0.02, 0.06, 0.03), 0.9)
    snow = mat("Tree_Snow", (0.85, 0.88, 0.95), 0.7)
    p = [cyl("trunk", (0, 0, 1.5), 0.18, 3.0, bark, verts=8)]
    for i in range(5):
        z = 1.6 + i * 1.35
        r = 2.0 - i * 0.35
        c = cone("tier", (0, 0, z), r, 0.05, 2.2, needles, verts=9)
        jitter_mesh(c, 0.08, i)
        p.append(c)
        s = cone("snow", (0, 0, z + 0.35), r * 0.72, 0.03, 1.4, snow, verts=9)
        jitter_mesh(s, 0.05, i + 10)
        p.append(s)
    join(p, "PineTree", (0, 0, 0))
    export("PineTree")
    reset()
    bark = mat("Tree_Bark", (0.07, 0.04, 0.025), 0.95)
    snow = mat("Tree_Snow", (0.85, 0.88, 0.95), 0.7)
    p = [cone("trunk", (0, 0, 3), 0.25, 0.06, 6, bark, verts=8)]
    for i in range(10):
        z = random.uniform(2, 5.5)
        ang = random.uniform(0, math.tau)
        ln = random.uniform(1.0, 2.2)
        a = Vector((0, 0, z))
        b = a + Vector((math.cos(ang) * ln, math.sin(ang) * ln, random.uniform(0.4, 1.2)))
        p.append(limb("branch", a, b, 0.05, bark, 6))
        c = b + Vector((math.cos(ang + 0.6) * 0.6, math.sin(ang + 0.6) * 0.6, 0.5))
        p.append(limb("twig", b, c, 0.025, bark, 5))
        p.append(sphere("snowb", a.lerp(b, 0.6) + Vector((0, 0, 0.05)), (0.25, 0.25, 0.04), snow, 8, 4))
    join(p, "DeadTree", (0, 0, 0))
    export("DeadTree")


# ================================================================ CAR (intro)
def build_car():
    global UV_CUBE
    UV_CUBE = 1.0
    reset()
    paint = mat("Car_Paint", (0.05, 0.08, 0.12), 0.3, metal=0.6)
    glass = mat("Car_Glass", (0.05, 0.07, 0.1), 0.05, alpha=0.25)
    rubber = mat("Car_Rubber", (0.02, 0.02, 0.02), 0.9)
    chrome = mat("Car_Chrome", (0.7, 0.7, 0.7), 0.15, metal=1.0)
    dash = mat("Car_Dash", (0.03, 0.03, 0.035), 0.8)
    seat = mat("Car_Seat", (0.12, 0.08, 0.06), 0.9)
    lamp = mat("Car_Headlamp", (1, 0.95, 0.8), 0.1, emit=(1, 0.95, 0.8), emit_strength=5)
    tail = mat("Car_Taillamp", (0.6, 0.0, 0.0), 0.2, emit=(1, 0, 0), emit_strength=3)
    gauge = mat("Car_Gauge", (0.1, 0.6, 0.9), 0.3, emit=(0.1, 0.6, 1.0), emit_strength=2)
    p = []
    # lower body (car length along -Y = forward)
    p.append(box("lower", (0, 0, 0.6), (1.8, 4.5, 0.55), paint))
    p.append(box("hood", (0, -1.55, 0.92), (1.75, 1.35, 0.12), paint))
    p.append(box("trunk", (0, 1.75, 0.92), (1.75, 1.0, 0.12), paint))
    # cabin pillars + roof (hollow so we can see out)
    p.append(box("roof", (0, 0.25, 1.62), (1.6, 1.9, 0.06), paint))
    for x in (-0.78, 0.78):
        p.append(limb("pillarA", (x, -0.85, 0.95), (x, -0.55, 1.6), 0.04, paint, 8))
        p.append(limb("pillarB", (x, 0.2, 0.95), (x, 0.2, 1.6), 0.05, paint, 8))
        p.append(limb("pillarC", (x, 1.25, 0.95), (x, 1.05, 1.6), 0.05, paint, 8))
        p.append(box("door", (x * 1.13, 0.2, 0.75), (0.04, 2.1, 0.45), paint))
    p.append(box("windshield", (0, -0.7, 1.28), (1.5, 0.02, 0.72), glass, rot=(-0.6, 0, 0)))
    p.append(box("rearglass", (0, 1.15, 1.28), (1.5, 0.02, 0.65), glass, rot=(0.6, 0, 0)))
    for x in (-0.8, 0.8):
        p.append(box("sideglass", (x, 0.25, 1.28), (0.02, 1.8, 0.6), glass))
    # interior
    p.append(box("dashboard", (0, -0.72, 0.98), (1.6, 0.4, 0.22), dash))
    p.append(box("gauges", (-0.4, -0.52, 1.07), (0.35, 0.02, 0.1), gauge, rot=(-0.3, 0, 0)))
    p.append(torus("wheelSteer", (-0.4, -0.38, 1.12), 0.17, 0.02, dash, rot=(1.2, 0, 0)))
    p.append(limb("column", (-0.4, -0.38, 1.12), (-0.4, -0.65, 0.98), 0.025, dash, 8))
    for x in (-0.4, 0.4):
        p.append(box("seat", (x, 0.15, 0.85), (0.5, 0.5, 0.15), seat))
        p.append(box("seatback", (x, 0.42, 1.15), (0.5, 0.1, 0.6), seat, rot=(0.15, 0, 0)))
    p.append(box("rearseat", (0, 0.9, 0.85), (1.4, 0.45, 0.15), seat))
    for x in (-0.95, 0.95):
        for y in (-1.4, 1.35):
            p.append(cyl("tire", (x, y, 0.36), 0.36, 0.25, rubber, rot=(0, math.pi / 2, 0), verts=20))
            p.append(cyl("rim", (x * 1.06, y, 0.36), 0.2, 0.05, chrome, rot=(0, math.pi / 2, 0), verts=16))
    for x in (-0.65, 0.65):
        p.append(box("headlamp", (x, -2.26, 0.75), (0.3, 0.04, 0.14), lamp))
        p.append(box("taillamp", (x, 2.26, 0.78), (0.3, 0.04, 0.1), tail))
    p.append(box("bumperF", (0, -2.28, 0.5), (1.8, 0.1, 0.12), chrome))
    p.append(box("bumperR", (0, 2.28, 0.5), (1.8, 0.1, 0.12), chrome))
    join(p, "Car", (0, 0, 0))
    export("Car")
    preview("Car", 2.0, dist_mul=3.0)


# ================================================================ MANSION EXTERIOR (intro)
def build_mansion():
    global UV_CUBE
    UV_CUBE = 3.0
    reset()
    wall = mat("Man_Wall", (0.16, 0.14, 0.13), 0.95)
    trim = mat("Man_Trim", (0.3, 0.28, 0.26), 0.9)
    roof = mat("Man_Roof", (0.04, 0.045, 0.05), 0.8)
    snow = mat("Man_Snow", (0.8, 0.83, 0.9), 0.7)
    win = mat("Man_WindowDark", (0.01, 0.012, 0.015), 0.1)
    lit = mat("Man_WindowLit", (0.6, 0.25, 0.05), 0.3, emit=(1.0, 0.35, 0.05), emit_strength=2.5)
    door = mat("Man_Door", (0.09, 0.04, 0.02), 0.7)
    stone = mat("Man_Stone", (0.22, 0.22, 0.23), 0.95)
    p = []

    def gable(name, cx, cy, w, d, z, rh, m):
        hw, hd = w / 2, d / 2
        vs = [(cx - hw, cy - hd, z), (cx + hw, cy - hd, z), (cx + hw, cy + hd, z), (cx - hw, cy + hd, z),
              (cx - hw, cy, z + rh), (cx + hw, cy, z + rh)]
        fs = [(0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5), (0, 3, 2, 1)]
        me = bpy.data.meshes.new(name)
        me.from_pydata(vs, [], fs)
        me.update()
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        assign(o, m)
        return o

    def block(cx, cy, w, d, h, roof_h):
        p.append(box("wall", (cx, cy, h / 2), (w, d, h), wall))
        p.append(box("cornice", (cx, cy, h), (w + 0.3, d + 0.3, 0.25), trim))
        p.append(gable("roof", cx, cy, w + 0.8, d + 1.2, h + 0.1, roof_h, roof))
        p.append(gable("roofsnow", cx, cy, w + 0.4, d + 0.9, h + 0.25, roof_h - 0.05, snow))
        # gable end walls (fill the triangle above the walls)
        p.append(gable("gableWall", cx, cy, w, d, h, roof_h - 0.2, wall))

    # main block + wings (front face at -Y)
    block(0, 0, 22, 12, 10, 6)
    block(-15, 1.5, 9, 10, 7, 5)
    block(15, 1.5, 9, 10, 7, 5)
    # tower
    p.append(box("tower", (8, -4, 8), (4, 4, 16), wall))
    p.append(cone("spire", (8, -4, 18.5), 3.2, 0.05, 5, roof, verts=4, sm=False))
    p[-1].rotation_euler = (0, 0, math.pi / 4)
    # chimneys
    for x in (-6, 5):
        p.append(box("chimney", (x, 2, 14), (1.2, 1.2, 5), stone))
    # windows: front face y = -6 (main), wings y = -3.5
    lit_idx = {7, 18}
    k = 0
    for floor_z in (3.2, 7.2):
        for x in (-9, -6, -3, 3, 6, 9):
            if abs(x) < 2:
                continue
            m = lit if k in lit_idx else win
            p.append(box("win", (x, -6.02, floor_z), (1.2, 0.1, 2.0), m))
            p.append(box("winframe", (x, -6.05, floor_z), (1.45, 0.06, 0.15), trim))
            p.append(box("sill", (x, -6.12, floor_z - 1.05), (1.5, 0.25, 0.1), trim))
            k += 1
    for wx in (-15, 15):
        for x in (-2.5, 2.5):
            p.append(box("winw", (wx + x, -3.52, 3.5), (1.1, 0.1, 1.9), win))
            k += 1
    p.append(box("towerwin", (8, -6.02, 12), (1.0, 0.1, 1.8), lit))
    # boarded windows on wings
    for wx in (-15, 15):
        for i in range(3):
            p.append(box("board", (wx - 2.5, -3.6, 3.0 + i * 0.5), (1.4, 0.06, 0.18), door, rot=(0, random.uniform(-0.3, 0.3), 0)))
    # porch: steps, columns, pediment
    for i in range(4):
        p.append(box("step", (0, -7.6 - i * 0.4 + 1.2, 0.15 + i * 0.0), (6 - i * 0.0, 0.4, 0.3 + (3 - i) * 0.3), stone))
    p.append(box("porchfloor", (0, -7.5, 0.6), (7, 3, 0.25), stone))
    for x in (-3, -1.6, 1.6, 3):
        p.append(cyl("column", (x, -8.6, 3.2), 0.25, 5.2, trim, verts=12))
    p.append(box("porchroof", (0, -7.5, 5.9), (7.6, 3.4, 0.4), trim))
    p.append(box("porchsnow", (0, -7.5, 6.15), (7.4, 3.2, 0.12), snow))
    p.append(box("doorframe", (0, -6.05, 2.4), (3.0, 0.2, 4.0), trim))
    p.append(box("doorL", (-0.65, -6.12, 2.3), (1.25, 0.1, 3.5), door))
    p.append(box("doorR", (0.65, -6.12, 2.3), (1.25, 0.1, 3.5), door))
    for x in (-0.2, 0.2):
        p.append(torus("knocker", (x, -6.2, 2.4), 0.1, 0.015, mat("Man_Iron", (0.1, 0.1, 0.1), 0.4, metal=1.0),
                       rot=(math.pi / 2, 0, 0)))
    # snow drifts at base
    for i in range(14):
        p.append(sphere("drift", (random.uniform(-19, 19), random.uniform(-6.5, -4.5), 0),
                        (random.uniform(1, 3), random.uniform(0.6, 1.2), random.uniform(0.3, 0.6)), snow, 12, 8))
    join(p, "MansionExterior", (0, 0, 0))
    export("MansionExterior")
    preview("MansionExterior", 20, dist_mul=1.6, elev=0.15, side=-0.3)


if __name__ == "__main__":
    import sys
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    # Crazy Takas now comes from build_takas.py; the generator and gas can are Poly Haven models.
    jobs = [("key", build_key), ("trees", build_trees), ("car", build_car), ("mansion", build_mansion)]
    for n, f in jobs:
        if not only or n in only:
            f()
    print("ALL DONE")
