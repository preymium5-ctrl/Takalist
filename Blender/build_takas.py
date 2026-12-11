"""
Crazy Takas - realistic character built from Blender's CC0 Human Base Meshes (realistic male).
    blender -b -P build_takas.py
1. Load the realistic male base body (sculpted multires detail).
2. Reshape: chubby boy-turned-monster (belly, chest, jowls, thick limbs), mutations (back tumours,
   hunch, swollen right side of the skull, elongated left arm), torn ear-to-ear mouth.
3. Region masks -> procedural skin / undershirt / Poly Haven denim / raw flesh / blood shader.
4. Bake high-res -> game mesh (2K BaseColor, Normal, HDRP Mask).
5. Rig (named bones for Unity's procedural animator) + skin weights.
6. Pink round glasses, slightly curly hair, crooked teeth, glowing eyes, collar, implants, claws.
7. FBX export + preview renders + newspaper photo.
"""
import bpy, bmesh, math, random, os
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
BUNDLE = os.path.join(HERE, "basemesh_download", "extracted", "human-base-meshes-bundle-v1.4.1",
                      "human_base_meshes_bundle.blend")
OUT = os.path.join(ROOT, "Unity", "CrazyTakas", "Models")
TEX_OUT = os.path.join(OUT, "Textures")
PREV = os.path.join(HERE, "previews")
SRC_TEX = os.path.join(HERE, "textures")
for d in (OUT, TEX_OUT, PREV, os.path.join(HERE, "blend")):
    os.makedirs(d, exist_ok=True)
BAKE_RES = 4096
FINAL_SCALE = 1.07          # base body is 1.68 m -> ~1.8 m monster
DEBUG = os.environ.get("TAKAS_DEBUG") == "1"
random.seed(11)

bpy.ops.wm.open_mainfile(filepath=BUNDLE)
scn = bpy.context.scene
SRC = bpy.data.objects["GEO-body_male_realistic"]
EYES_SRC = [c for c in SRC.children if ".eye." in c.name]
keep = {SRC.name} | {e.name for e in EYES_SRC}
for o in list(bpy.data.objects):
    if o.name not in keep:
        bpy.data.objects.remove(o, do_unlink=True)
for c in list(bpy.data.collections):
    bpy.data.collections.remove(c)
for o in [SRC] + EYES_SRC:
    if o.name not in scn.collection.objects:
        scn.collection.objects.link(o)


def select_only(o):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


# move to origin, apply multires (level 2 keeps the sculpted face/body detail)
mw = SRC.matrix_world.copy()
for e in EYES_SRC:
    ew = e.matrix_world.copy()
    e.parent = None
    e.matrix_world = ew
    e.location.x -= mw.translation.x
SRC.location = (0, 0, 0)
select_only(SRC)
for m in SRC.modifiers:
    if m.type == "MULTIRES":
        m.levels = 2
        bpy.ops.object.modifier_apply(modifier=m.name)
    else:
        bpy.ops.object.modifier_remove(modifier=m.name)
body = SRC
body.name = "TakasHigh"
me = body.data
print("high verts", len(me.vertices))

# ------------------------------------------------------------------ landmarks (base mesh, metres)
SH = {1: Vector((0.17, -0.005, 1.37)), -1: Vector((-0.17, -0.005, 1.37))}
EL = {1: Vector((0.28, 0.0, 1.11)), -1: Vector((-0.28, 0.0, 1.11))}
WR = {1: Vector((0.375, -0.07, 0.875)), -1: Vector((-0.375, -0.07, 0.875))}
TIP = {1: Vector((0.43, -0.11, 0.72)), -1: Vector((-0.43, -0.11, 0.72))}
HIP = {1: Vector((0.09, 0.0, 0.9)), -1: Vector((-0.09, 0.0, 0.9))}
KNEE = {1: Vector((0.12, -0.01, 0.48)), -1: Vector((-0.12, -0.01, 0.48))}
ANK = {1: Vector((0.16, 0.04, 0.08)), -1: Vector((-0.16, 0.04, 0.08))}
MOUTH_Z = 1.518
EYE_Z = 1.574


def seg_t(p, a, b):
    ab = b - a
    return max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))


def seg_d(p, a, b):
    t = seg_t(p, a, b)
    return (a + (b - a) * t - p).length


def falloff(d, r):
    x = d / r
    return 0.0 if x >= 1 else (1 - x * x) ** 2


def on_arm(p, s):
    x = p.x * s
    return ((x > 0.19 and 0.95 < p.z < 1.33) or (x > 0.25 and 0.62 < p.z <= 0.95)
            or (seg_d(p, SH[s], EL[s]) < 0.06 and p.z > 0.95))


# ------------------------------------------------------------------ 2. reshape
orig = [v.co.copy() for v in me.vertices]
nors = [v.normal.copy() for v in me.vertices]
LEFT_ARM_EXTRA = 0.33      # mutated left arm grows this much longer below the elbow
for i, v in enumerate(me.vertices):
    p, n = orig[i], nors[i]
    arm_s = 1 if on_arm(p, 1) else (-1 if on_arm(p, -1) else 0)
    leg = p.z < 0.88 and abs(p.x) < 0.26 and arm_s == 0
    torso = not arm_s and not leg and p.z < 1.43
    d = Vector()
    if torso:
        fat = 0.03 * falloff(abs(p.z - 1.12), 0.32)
        d += n * fat
        # big round belly + overhang
        wb = falloff((p - Vector((0, -0.12, 1.03))).length, 0.24)
        d += (n * 0.6 + Vector((0, -1, -0.15)) * 0.4) * 0.12 * wb
        d += Vector((0, -0.6, -1)).normalized() * 0.03 * falloff((p - Vector((0, -0.13, 0.94))).length, 0.1)
        for sx in (-1, 1):
            d += n * 0.035 * falloff((p - Vector((sx * 0.085, -0.1, 1.26))).length, 0.1)   # chest fat
            d += n * 0.045 * falloff((p - Vector((sx * 0.17, 0.0, 1.0))).length, 0.12)     # love handles
            d += n * 0.03 * falloff((p - Vector((sx * 0.08, 0.08, 0.86))).length, 0.1)     # butt
        d += n * 0.025 * falloff((p - Vector((0, 0.09, 1.2))).length, 0.16)               # back fat
        # hunch: upper back pushed back and up
        d += Vector((0, 1, 0.3)) * 0.045 * falloff((p - Vector((0, 0.08, 1.34))).length, 0.16)
    if p.z > 1.38 and not arm_s:
        d += n * 0.02 * falloff((p - Vector((0, -0.01, 1.43))).length, 0.08)               # thick neck
        d += n * 0.03 * falloff((p - Vector((0, -0.08, 1.44))).length, 0.055)              # double chin
        for sx in (-1, 1):
            d += n * 0.014 * falloff((p - Vector((sx * 0.052, -0.1, 1.5))).length, 0.04)   # chubby cheeks
            d += n * 0.012 * falloff((p - Vector((sx * 0.05, -0.08, 1.465))).length, 0.035)  # jowls
    if arm_s:
        s = arm_s
        # flabby upper arm, thick forearm (thinner on the mutated left arm)
        d += n * 0.022 * falloff(seg_d(p, SH[s], EL[s]), 0.09)
        d += n * (0.0 if s == 1 else 0.01) * falloff(seg_d(p, EL[s], WR[s]), 0.07)
        if s == 1:  # elongate + thin the left forearm and hand
            axis = (WR[s] - EL[s]).normalized()
            t = (p - EL[s]).dot(axis)
            if t > 0:
                along = min(t, (WR[s] - EL[s]).length)
                frac = along / (WR[s] - EL[s]).length
                d += axis * LEFT_ARM_EXTRA * frac
                if t > (WR[s] - EL[s]).length:  # hand rides along fully
                    d += axis * 0.0
                proj = EL[s] + axis * t
                d += (proj - p) * 0.15 * frac  # thinner
    if leg:
        s = 1 if p.x > 0 else -1
        d += n * 0.03 * falloff(seg_d(p, HIP[s], KNEE[s]), 0.12)
        d += n * 0.012 * falloff(seg_d(p, KNEE[s], ANK[s]), 0.08)
    # mutations: tumour cluster on right shoulder blade / back, swollen right side of the skull
    for c, r, a in ((Vector((-0.08, 0.1, 1.3)), 0.11, 0.05), (Vector((-0.12, 0.08, 1.36)), 0.06, 0.04),
                    (Vector((-0.03, 0.12, 1.24)), 0.05, 0.03), (Vector((-0.15, 0.05, 1.3)), 0.05, 0.035),
                    (Vector((-0.06, -0.0, 1.62)), 0.06, 0.03), (Vector((-0.075, -0.04, 1.6)), 0.03, 0.02),
                    (Vector((-0.05, -0.06, 1.66)), 0.025, 0.012)):
        w = falloff((p - c).length, r)
        if w > 0:
            d += n * a * w * (0.75 + 0.5 * (noise.noise(p * 40) * 0.5 + 0.5))
    v.co = p + d

# left hand: carry the hand with the elongated forearm
axisL = (WR[1] - EL[1]).normalized()
for i, v in enumerate(me.vertices):
    p = orig[i]
    if on_arm(p, 1) and (p - EL[1]).dot(axisL) > (WR[1] - EL[1]).length:
        pass  # already moved by full frac=1 above
WR_L_NEW = WR[1] + axisL * LEFT_ARM_EXTRA
TIP_L_NEW = TIP[1] + axisL * LEFT_ARM_EXTRA

# torn ear-to-ear mouth: open the jaw, push the gash inwards (texture paints it dark)
def gash_center_z(x):
    return MOUTH_Z + 260 * x * x * abs(x) / 0.07 * 0.07 if abs(x) > 0.02 else MOUTH_Z


GASH_HALF = 0.006
for i, v in enumerate(me.vertices):
    p = orig[i]
    if p.z < 1.45 or p.z > 1.58 or p.y > -0.08 or abs(p.x) > 0.085:
        continue
    zc = MOUTH_Z + 2.2 * (abs(p.x) ** 2) * (1 if abs(p.x) > 0.022 else 0)  # corners slash up to the cheeks
    dz = p.z - zc
    open_amt = 0.013 * falloff(abs(p.x), 0.06)
    if dz < 0 and p.z > 1.45 and p.y < -0.11:  # lower jaw drops open
        v.co.z -= open_amt * falloff(-dz, 0.05)
    band = GASH_HALF + open_amt * 0.5
    if abs(dz) < band and abs(p.x) < 0.075:
        v.co += -nors[i] * 0.012 * falloff(abs(dz), band) * (1.0 if abs(p.x) < 0.065 else 0.5)

me.update()
for p in me.polygons:
    p.use_smooth = True
# skin wrinkles / lumps
for i, v in enumerate(me.vertices):
    v.co += nors[i] * (noise.noise(v.co * 30) * 0.0015 + noise.noise(v.co * 8) * 0.002)
me.update()

# ------------------------------------------------------------------ 3. region masks (R shirt, G pants, B flesh, A blood/mouth)
col = me.color_attributes.new("Regions", "FLOAT_COLOR", "POINT")
mouthcol = me.color_attributes.new("Mouth", "FLOAT_COLOR", "POINT")
TUM = [(Vector((-0.08, 0.13, 1.3)), 0.13), (Vector((-0.06, -0.0, 1.62)), 0.07)]
for i, v in enumerate(me.vertices):
    p, q = orig[i], v.co
    nz = noise.noise(p * 7.0)
    arm_s = 1 if on_arm(p, 1) else (-1 if on_arm(p, -1) else 0)
    shirt = 1.0 if 0.86 + nz * 0.03 < p.z < 1.42 + nz * 0.015 else 0.0
    if arm_s == 1:
        shirt = 0.0                                    # left sleeve ripped off
    if arm_s == -1 and p.z < 1.23 + nz * 0.03:
        shirt = 0.0                                    # right sleeve ends above the elbow
    if p.z < 1.36 and p.y < -0.06 and q.y < -0.16 and p.z < 1.13 + nz * 0.05 and not arm_s:
        shirt = 0.0                                    # belly hangs out under the shirt
    if noise.noise(p * 5.0 + Vector((10, 0, 0))) > 0.45:
        shirt = 0.0                                    # rips
    for c, r in TUM[:1]:
        if (p - c).length < r * 0.9:
            shirt = 0.0                                # tumours burst through the back
    pants = 1.0 if 0.12 + nz * 0.04 < p.z < 0.9 + nz * 0.02 and not arm_s else 0.0
    if noise.noise(p * 6.0 + Vector((0, 7, 0))) > 0.48 and p.z < 0.6:
        pants = 0.0
    flesh = 0.0
    for c, r in TUM:
        flesh = max(flesh, min(1.0, max(0.0, (r - (p - c).length) / (r * 0.45))))
    flesh *= 0.55 + 0.45 * (noise.noise(p * 14) * 0.5 + 0.5)
    blood = 0.0
    if 1.4 < p.z < 1.535 and p.y < -0.06 and abs(p.x) < 0.075:      # blood soaked lips, drool down the chin
        lip = falloff(abs(p.z - MOUTH_Z), 0.03)
        blood = max(blood, lip * 0.9, (noise.noise(Vector((p.x * 60, 0, p.z * 8))) * 0.5 + 0.5) ** 1.5 * 1.3)
    sp = noise.noise(p * 11.0 + Vector((5, 5, 5)))
    if p.y < 0 and 1.0 < p.z < 1.4 and sp > 0.32:
        blood = max(blood, min(1.0, (sp - 0.32) * 5))
    for s in (1, -1):
        tip = TIP_L_NEW if s == 1 else TIP[s]
        wr = WR_L_NEW if s == 1 else WR[s]
        dd = seg_d(p if s == -1 else q, wr, tip)
        if dd < 0.14:
            blood = max(blood, min(1.0, (0.14 - dd) * 9) * (0.6 + 0.4 * noise.noise(p * 25)))
    if p.z < 0.1:
        blood = max(blood, 0.45 * (noise.noise(p * 15) * 0.5 + 0.5))
    col.data[i].color = (shirt, pants, flesh, min(1.0, blood))
    # mouth gash mask (dark interior) incl. the slashed corners
    m = 0.0
    if 1.47 < p.z < 1.58 and p.y < -0.08 and abs(p.x) < 0.08:
        zc = MOUTH_Z + 2.2 * (abs(p.x) ** 2) * (1 if abs(p.x) > 0.022 else 0)
        band = GASH_HALF + 0.013 * falloff(abs(p.x), 0.06) * 0.5
        m = falloff(abs(p.z - zc), band * 0.9) if abs(p.x) < 0.072 else 0.0
    hm = 0.0
    hd = p - Vector((0, -0.01, 1.58))
    if hd.length < 0.16 and p.z > 1.5:
        dn = hd.normalized()
        ok = (dn.z > 0.55) if dn.y < -0.45 else ((dn.z > -0.55) if dn.y > 0.3 else dn.z > 0.02)
        if dn.x < -0.4 and dn.z < 0.7:
            ok = False
        hm = 1.0 if ok else 0.0
    ec = 0.0
    for sx in (-1, 1):
        dd = (p - Vector((sx * 0.033, -0.115, 1.568))).length
        ec = max(ec, falloff(dd, 0.032))
    mouthcol.data[i].color = (m, hm, ec, 1)

# ------------------------------------------------------------------ 4. procedural material (bake source)
def sock(node, name, kind=None, out=False):
    for s in (node.outputs if out else node.inputs):
        if s.name == name and (kind is None or s.type == kind):
            return s
    raise KeyError(f"{node.bl_idname}.{name}")


mat = bpy.data.materials.new("Takas_Body_Src")
try:
    mat.use_nodes = True
except Exception:
    pass
nt = mat.node_tree
N, L = nt.nodes, nt.links
bsdf = next(n for n in N if n.type == "BSDF_PRINCIPLED")


def node(kind, **props):
    n = N.new(kind)
    for k, v in props.items():
        setattr(n, k, v)
    return n


def _set(s, val):
    if isinstance(val, (float, int)):
        s.default_value = float(val)
    elif isinstance(val, tuple):
        s.default_value = (*val, 1) if len(val) == 3 else val
    else:
        L.new(val, s)


def mixc(fac, a, b):
    m = node("ShaderNodeMix", data_type="RGBA")
    _set(sock(m, "Factor", "VALUE"), fac)
    _set(sock(m, "A", "RGBA"), a)
    _set(sock(m, "B", "RGBA"), b)
    return sock(m, "Result", "RGBA", out=True)


def mixf(fac, a, b):
    m = node("ShaderNodeMix", data_type="FLOAT")
    _set(sock(m, "Factor", "VALUE"), fac)
    _set(sock(m, "A", "VALUE"), a)
    _set(sock(m, "B", "VALUE"), b)
    return sock(m, "Result", "VALUE", out=True)


def mth(op, a, b=None, clamp=True):
    m = node("ShaderNodeMath", operation=op, use_clamp=clamp)
    _set(m.inputs[0], a)
    if b is not None:
        _set(m.inputs[1], b)
    return m.outputs[0]


def ntex(scale, detail=4.0, rough=0.55, distortion=0.0, coord=None):
    n = node("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail
    n.inputs["Roughness"].default_value = rough
    if "Distortion" in n.inputs:
        n.inputs["Distortion"].default_value = distortion
    if coord is not None:
        L.new(coord, n.inputs["Vector"])
    return n


def ramp(inp, stops):
    r = node("ShaderNodeValToRGB")
    els = r.color_ramp.elements
    els[0].position, els[0].color = stops[0][0], (*stops[0][1], 1)
    els[1].position, els[1].color = stops[-1][0], (*stops[-1][1], 1)
    for pos, c in stops[1:-1]:
        els.new(pos).color = (*c, 1)
    L.new(inp, r.inputs["Fac"])
    return r.outputs["Color"]


co = node("ShaderNodeTexCoord").outputs["Object"]
vc = node("ShaderNodeVertexColor")
vc.layer_name = "Regions"
sep = node("ShaderNodeSeparateColor")
L.new(vc.outputs["Color"], sep.inputs["Color"])
m_shirt, m_pants, m_flesh, m_blood = sep.outputs[0], sep.outputs[1], sep.outputs[2], vc.outputs["Alpha"]
vm = node("ShaderNodeVertexColor")
vm.layer_name = "Mouth"
sepm = node("ShaderNodeSeparateColor")
L.new(vm.outputs["Color"], sepm.inputs["Color"])
m_mouth = sepm.outputs[0]
m_hair = sepm.outputs[1]
m_eyes = sepm.outputs[2]

# skin: pale, grey-yellow sickly tan (Filipino skin drained by the experiments), mottled, bruised, veiny
skin = ramp(ntex(5.0, 6, 0.6, coord=co).outputs["Fac"],
            [(0.3, (0.15, 0.115, 0.095)), (0.55, (0.23, 0.185, 0.155)), (0.8, (0.21, 0.19, 0.17))])
mott = ntex(40.0, 3, 0.5, coord=co)
skin = mixc(mth("MULTIPLY", mth("SUBTRACT", mott.outputs["Fac"], 0.5), 0.8), skin, (0.35, 0.16, 0.13))
bru = ntex(2.5, 3, 0.5, coord=co)
skin = mixc(mth("MULTIPLY", mth("SUBTRACT", bru.outputs["Fac"], 0.56), 3.5), skin, (0.14, 0.06, 0.1))
veinn = ntex(7.0, 8, 0.6, distortion=2.5, coord=co)
veinr = ramp(veinn.outputs["Fac"], [(0.485, (0, 0, 0)), (0.5, (1, 1, 1)), (0.515, (0, 0, 0))])
vein_f = mth("MULTIPLY", veinr, 0.8)
skin = mixc(vein_f, skin, (0.06, 0.03, 0.08))
grime = ntex(2.0, 5, 0.7, coord=co)
skin = mixc(mth("MULTIPLY", mth("SUBTRACT", grime.outputs["Fac"], 0.45), 1.6), skin, (0.06, 0.045, 0.03))

# undershirt: dirty off-white, yellow sweat stains, fine weave
weave = node("ShaderNodeTexWave")
weave.inputs["Scale"].default_value = 300.0
L.new(co, weave.inputs["Vector"])
shirt = ramp(ntex(3.0, 6, 0.65, coord=co).outputs["Fac"],
             [(0.25, (0.12, 0.1, 0.07)), (0.5, (0.32, 0.29, 0.23)), (0.8, (0.4, 0.37, 0.31))])
stain = ntex(1.5, 3, 0.5, coord=co)
shirt = mixc(mth("MULTIPLY", mth("SUBTRACT", stain.outputs["Fac"], 0.5), 3.0), shirt, (0.22, 0.15, 0.05))
shirt = mixc(mth("MULTIPLY", weave.outputs["Fac"], 0.1), shirt, (0.05, 0.05, 0.05))

den_path = os.path.join(SRC_TEX, "denim_fabric_diff.jpg")
if os.path.exists(den_path):
    den = node("ShaderNodeTexImage", projection="BOX", projection_blend=0.3)
    den.image = bpy.data.images.load(den_path)
    mp = node("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (3.5, 3.5, 3.5)
    L.new(co, mp.inputs["Vector"])
    L.new(mp.outputs["Vector"], den.inputs["Vector"])
    pants = mixc(0.55, den.outputs["Color"], (0.025, 0.025, 0.03))
else:
    pants = mixc(0.0, (0.03, 0.035, 0.05), (0.03, 0.035, 0.05))
pants = mixc(mth("MULTIPLY", mth("SUBTRACT", grime.outputs["Fac"], 0.4), 2.0), pants, (0.06, 0.045, 0.025))

fleshn = ntex(16.0, 6, 0.6, coord=co)
flesh = ramp(fleshn.outputs["Fac"], [(0.3, (0.07, 0.005, 0.01)), (0.55, (0.3, 0.04, 0.045)), (0.78, (0.42, 0.15, 0.13))])
blood = ramp(ntex(22.0, 3, 0.5, coord=co).outputs["Fac"], [(0.3, (0.04, 0.0, 0.0)), (0.7, (0.14, 0.005, 0.005))])

base = skin
base = mixc(m_flesh, base, flesh)
base = mixc(m_pants, base, pants)
base = mixc(m_shirt, base, shirt)
base = mixc(m_blood, base, blood)
base = mixc(mth("MULTIPLY", m_eyes, 0.85), base, (0.05, 0.02, 0.03))
base = mixc(m_hair, base, (0.02, 0.014, 0.01))
base = mixc(m_mouth, base, (0.012, 0.0, 0.002))
L.new(base, bsdf.inputs["Base Color"])
r = mixf(m_flesh, 0.5, 0.22)
r = mixf(m_pants, r, 0.85)
r = mixf(m_shirt, r, 0.92)
r = mixf(m_blood, r, 0.15)
r = mixf(m_mouth, r, 0.2)
L.new(r, bsdf.inputs["Roughness"])
pores = ntex(220.0, 2, 0.5, coord=co)
h = mth("MULTIPLY", pores.outputs["Fac"], 0.25, clamp=False)
h = mth("ADD", h, mth("MULTIPLY", weave.outputs["Fac"], m_shirt, clamp=False), clamp=False)
h = mth("ADD", h, mth("MULTIPLY", fleshn.outputs["Fac"], mth("MULTIPLY", m_flesh, 2.5, clamp=False), clamp=False), clamp=False)
h = mth("ADD", h, mth("MULTIPLY", vein_f, 1.0, clamp=False), clamp=False)
bump = node("ShaderNodeBump")
bump.inputs["Strength"].default_value = 0.4
bump.inputs["Distance"].default_value = 0.003
L.new(h, bump.inputs["Height"])
L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
me.materials.clear()
me.materials.append(mat)

# ------------------------------------------------------------------ 5. game mesh (decimated copy) + bake
low = body.copy()
low.data = body.data.copy()
low.name = "TakasBody"
low.data.name = "TakasBody"
scn.collection.objects.link(low)
select_only(low)
dec = low.modifiers.new("Dec", "DECIMATE")
dec.ratio = 0.3
bpy.ops.object.modifier_apply(modifier=dec.name)
for p in low.data.polygons:
    p.use_smooth = True
print("game mesh verts", len(low.data.vertices))
bm = bmesh.new()
bm.from_mesh(low.data)
uvl = bm.loops.layers.uv.active
for f in bm.faces:
    c = f.calc_center_median()
    if c.z > 1.4 and abs(c.x) < 0.14:
        for lp in f.loops:
            lp[uvl].uv *= 1.0  # marker pass (scaled after island detection below)
bm.to_mesh(low.data)
bm.free()
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.select_all(action="SELECT")
try:
    bpy.ops.uv.average_islands_scale()
except Exception as e:
    print("avg scale skipped", e)
bpy.ops.object.mode_set(mode="OBJECT")
# enlarge head islands
bm = bmesh.new()
bm.from_mesh(low.data)
uvl = bm.loops.layers.uv.active
for f in bm.faces:
    if f.calc_center_median().z > 1.4 and abs(f.calc_center_median().x) < 0.14:
        for lp in f.loops:
            lp[uvl].uv *= 1.8
bm.to_mesh(low.data)
bm.free()
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.select_all(action="SELECT")
try:
    bpy.ops.uv.pack_islands(margin=0.003, rotate=True, scale=True)
except TypeError:
    bpy.ops.uv.pack_islands(margin=0.003)
bpy.ops.object.mode_set(mode="OBJECT")
_uv = np.empty(len(low.data.loops) * 2, dtype=np.float32)
low.data.uv_layers.active.data.foreach_get("uv", _uv)
print("UV bounds", _uv[0::2].min(), _uv[0::2].max(), _uv[1::2].min(), _uv[1::2].max())
if _uv.min() < -0.01 or _uv.max() > 1.01:
    print("pack failed -> smart project")
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.002)
    bpy.ops.object.mode_set(mode="OBJECT")
lmat = bpy.data.materials.new("Takas_Body")
try:
    lmat.use_nodes = True
except Exception:
    pass
low.data.materials.clear()
low.data.materials.append(lmat)
LN = lmat.node_tree.nodes
lbsdf = next(n for n in LN if n.type == "BSDF_PRINCIPLED")

try:
    scn.render.engine = "CYCLES"
except TypeError:
    pass
scn.cycles.samples = 8
try:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for t in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = t
            prefs.get_devices()
            if any(d.type == t for d in prefs.devices):
                for d in prefs.devices:
                    d.use = True
                scn.cycles.device = "GPU"
                print("bake device", t)
                break
        except Exception:
            continue
except Exception as e:
    print("gpu setup skipped", e)


def bake(kind, fname, colorspace="sRGB", **kw):
    img = bpy.data.images.new(fname, BAKE_RES, BAKE_RES, alpha=False)
    img.colorspace_settings.name = colorspace
    tn = LN.new("ShaderNodeTexImage")
    tn.image = img
    for n in LN:
        n.select = False
    tn.select = True
    LN.active = tn
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    low.select_set(True)
    bpy.context.view_layer.objects.active = low
    bpy.ops.object.bake(type=kind, margin=12, use_clear=True, use_selected_to_active=True,
                        cage_extrusion=0.012, max_ray_distance=0.03, **kw)
    img.filepath_raw = os.path.join(TEX_OUT, fname + ".png")
    img.file_format = "PNG"
    img.save()
    LN.remove(tn)
    print("baked", fname)
    return img


img_col = bake("DIFFUSE", "Takas_BaseColor", pass_filter={"COLOR"})
img_nor = bake("NORMAL", "Takas_Normal", "Non-Color", normal_space="TANGENT")
img_rough = bake("ROUGHNESS", "Takas_Rough", "Non-Color")
scn.cycles.samples = 32
img_ao = bake("AO", "Takas_AO", "Non-Color")
px = BAKE_RES * BAKE_RES
rough = np.empty(px * 4, dtype=np.float32)
img_rough.pixels.foreach_get(rough)
ao = np.empty(px * 4, dtype=np.float32)
img_ao.pixels.foreach_get(ao)
mask = np.zeros(px * 4, dtype=np.float32)
mask[1::4] = ao[0::4]
mask[3::4] = 1.0 - rough[0::4]
mimg = bpy.data.images.new("Takas_Mask", BAKE_RES, BAKE_RES, alpha=True)
mimg.colorspace_settings.name = "Non-Color"
mimg.pixels.foreach_set(mask)
mimg.filepath_raw = os.path.join(TEX_OUT, "Takas_Mask.png")
mimg.file_format = "PNG"
mimg.save()
for f in ("Takas_Rough.png", "Takas_AO.png"):
    try:
        os.remove(os.path.join(TEX_OUT, f))
    except OSError:
        pass
# show baked textures on the game mesh (for previews; Unity builds its own HDRP material)
tc = LN.new("ShaderNodeTexImage")
tc.image = img_col
lmat.node_tree.links.new(tc.outputs["Color"], lbsdf.inputs["Base Color"])
tnn = LN.new("ShaderNodeTexImage")
tnn.image = img_nor
nmap = LN.new("ShaderNodeNormalMap")
lmat.node_tree.links.new(tnn.outputs["Color"], nmap.inputs["Color"])
lmat.node_tree.links.new(nmap.outputs["Normal"], lbsdf.inputs["Normal"])
lbsdf.inputs["Roughness"].default_value = 0.55
for a in list(low.data.color_attributes):
    low.data.color_attributes.remove(a)

# ray helper against the high mesh (exact surface)
bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())


def surf(origin, direction):
    loc, nor, idx, dist = bvh.ray_cast(Vector(origin), Vector(direction).normalized())
    return (loc, nor) if loc is not None else (None, None)


# ------------------------------------------------------------------ 6. accessories
def simple_mat(name, color, rough=0.5, metal=0.0, emit=None, es=0.0, alpha=1.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    m.diffuse_color = (*color, alpha)
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Alpha"].default_value = alpha
    if emit:
        for nm in ("Emission Color", "Emission"):
            if nm in b.inputs:
                b.inputs[nm].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = es
    return m


M = dict(
    frame=simple_mat("Takas_PinkFrame", (0.9, 0.25, 0.5), 0.3, 0.7),
    lens=simple_mat("Takas_PinkLens", (1.0, 0.6, 0.8), 0.05, alpha=0.3),
    eye=simple_mat("Takas_Eye", (0.55, 0.42, 0.2), 0.08, emit=(1.0, 0.7, 0.2), es=0.35),
    pupil=simple_mat("Takas_Pupil", (0.01, 0.0, 0.0), 0.1),
    teeth=simple_mat("Takas_Teeth", (0.32, 0.24, 0.12), 0.35),
    hair=simple_mat("Takas_Hair", (0.018, 0.012, 0.008), 0.5),
    metal=simple_mat("Takas_Metal", (0.3, 0.28, 0.26), 0.45, 1.0),
    claw=simple_mat("Takas_Claw", (0.13, 0.1, 0.06), 0.3),
    stitch=simple_mat("Takas_Stitch", (0.02, 0.015, 0.012), 0.6),
)


def prim(op, m, **kw):
    getattr(bpy.ops.mesh, op)(**kw)
    o = bpy.context.active_object
    o.data.materials.append(m)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def rod(a, b, r, m, verts=8):
    a, b = Vector(a), Vector(b)
    o = prim("primitive_cylinder_add", m, vertices=verts, radius=r, depth=(b - a).length, location=(a + b) / 2)
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = (b - a).to_track_quat("Z", "Y")
    return o


def join(objs, name):
    objs = [o for o in objs if o]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if len(objs) > 1:
        bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    return o


head_parts = []
# eyes: reuse the realistic eyeballs, re-materialised (sickly glow) + slit pupils
for e in EYES_SRC:
    e.data.materials.clear()
    e.data.materials.append(M["eye"])
    c = e.matrix_world.translation
    pu = prim("primitive_uv_sphere_add", M["pupil"], radius=1, segments=12, ring_count=8,
              location=c + Vector((0, -0.0118, 0)))
    pu.scale = (0.0025, 0.0012, 0.0055)
    head_parts += [e, pu]
eye_c = {1: EYES_SRC[0].matrix_world.translation.copy(), -1: EYES_SRC[1].matrix_world.translation.copy()}
if eye_c[1].x < 0:
    eye_c[1], eye_c[-1] = eye_c[-1], eye_c[1]
# crooked teeth along the gash
for flip, zoff in ((True, GASH_HALF + 0.004), (False, -GASH_HALF - 0.01)):
    for k in range(16):
        x = -0.058 + k * (0.116 / 15) + random.uniform(-0.002, 0.002)
        zc = MOUTH_Z + 2.2 * (abs(x) ** 2) * (1 if abs(x) > 0.022 else 0) + zoff
        loc, nor = surf((x, -0.5, zc), (0, 1, 0))
        if loc is None:
            continue
        ln = random.uniform(0.005, 0.0095) * (1.25 if abs(x) < 0.025 else 1.0)
        t = prim("primitive_cone_add", M["teeth"], vertices=6, radius1=random.uniform(0.0022, 0.0034),
                 radius2=0.0009, depth=ln, location=loc + Vector((0, 0.004, (-ln / 2) if flip else (ln / 2))))
        t.rotation_euler = ((math.pi if flip else 0) + random.uniform(-0.3, 0.3), random.uniform(-0.3, 0.3), 0)
        head_parts.append(t)
# pink round glasses resting on the nose
bridge, _ = surf((0, -0.5, EYE_Z + 0.002), (0, 1, 0))
gy = (bridge.y if bridge is not None else -0.15) - 0.006
LR = 0.022
for s in (1, -1):
    cx = eye_c[s].x
    fr = prim("primitive_torus_add", M["frame"], major_radius=LR, minor_radius=0.0018, major_segments=40,
              minor_segments=8, location=(cx, gy, EYE_Z), rotation=(math.pi / 2, 0, 0))
    head_parts.append(fr)
    ear, _ = surf((s * 0.5, -0.04, EYE_Z), (-s, 0, 0))
    ex = ear.x if ear is not None else s * 0.075
    head_parts.append(rod((cx + s * LR, gy, EYE_Z + 0.004), (cx + s * LR + s * 0.004, gy + 0.01, EYE_Z + 0.004), 0.0016, M["frame"], 6))
    head_parts.append(rod((cx + s * (LR + 0.004), gy + 0.01, EYE_Z + 0.004), (ex + s * 0.004, -0.03, EYE_Z - 0.004), 0.0016, M["frame"], 6))
    if s == 1:
        head_parts.append(prim("primitive_cylinder_add", M["lens"], vertices=32, radius=LR - 0.001, depth=0.0012,
                               location=(cx, gy, EYE_Z), rotation=(math.pi / 2, 0, 0)))
    else:  # right lens shattered: one shard left
        head_parts.append(prim("primitive_cylinder_add", M["lens"], vertices=3, radius=0.013, depth=0.0012,
                               location=(cx + 0.006, gy, EYE_Z - 0.006), rotation=(math.pi / 2, 0, 0.6)))
head_parts.append(rod((eye_c[1].x - LR, gy, EYE_Z + 0.006), (eye_c[-1].x + LR, gy, EYE_Z + 0.006), 0.0018, M["frame"], 6))
# slightly curly hair: dense small curls hugging the scalp, the swollen right side shaved
hc = Vector((0, -0.01, 1.58))
curls = 0
for k in range(12000):
    th = random.uniform(0, math.tau)
    ph = math.acos(random.uniform(-0.55, 1.0))
    d = Vector((math.sin(ph) * math.cos(th), math.sin(ph) * math.sin(th) * 1.05, math.cos(ph)))
    ok = (d.z > 0.55) if d.y < -0.45 else ((d.z > -0.5) if d.y > 0.3 else d.z > 0.05)
    if d.x < -0.4 and d.z < 0.7:
        ok = False                                # shaved tumour side (character's right)
    if not ok:
        continue
    loc, nor = surf(hc + d * 0.4, -d)
    if loc is None:
        continue
    rr = random.uniform(0.0038, 0.006)
    t = prim("primitive_torus_add", M["hair"], major_radius=rr, minor_radius=rr * 0.5, major_segments=6,
             minor_segments=4, location=loc + nor * rr * 0.8,
             rotation=(random.uniform(0, 6.3), random.uniform(0, 6.3), random.uniform(0, 6.3)))
    head_parts.append(t)
    curls += 1
    if curls >= 2300:
        break
print("curls", curls)
# surgery staples across the shaved swollen side
for k in range(8):
    loc, nor = surf(hc + Vector((-0.4, -0.12 + k * 0.03, 0.08 + k * 0.012)), Vector((1, 0.3 - k * 0.07, -0.15)))
    if loc is not None:
        st = prim("primitive_cube_add", M["metal"], size=1, location=loc + nor * 0.001)
        st.scale = (0.0015, 0.012, 0.0015)
        st.rotation_euler = (0, 0, 0.5)
        head_parts.append(st)
head_acc = join(head_parts, "HeadDetails")

# experiment collar + implants
body_parts = []
nk, _ = surf((0, -0.5, 1.43), (0, 1, 0))
body_parts.append(prim("primitive_torus_add", M["metal"], major_radius=0.075, minor_radius=0.012,
                       major_segments=32, location=(0, -0.01, 1.42), rotation=(0.12, 0, 0)))
for a in range(6):
    ang = a / 6 * math.tau
    body_parts.append(prim("primitive_cylinder_add", M["metal"], vertices=8, radius=0.006, depth=0.02,
                           location=(math.cos(ang) * 0.087, -0.01 + math.sin(ang) * 0.087, 1.42),
                           rotation=(0, math.pi / 2, ang)))
body_parts.append(prim("primitive_cube_add", M["metal"], size=1, location=(0, -0.095, 1.39)))
body_parts[-1].scale = (0.03, 0.004, 0.02)
for x, z in ((0.06, 1.2), (0.1, 1.3), (-0.01, 1.12), (0.03, 1.36)):
    loc, nor = surf((x, 0.6, z), (0, -1, 0))
    if loc is None:
        continue
    tip = loc + nor * 0.09 + Vector((0, 0, 0.03))
    body_parts.append(rod(loc - nor * 0.01, tip, 0.007, M["metal"]))
    body_parts.append(prim("primitive_cylinder_add", M["metal"], vertices=10, radius=0.013, depth=0.012, location=tip))
body_acc = join(body_parts, "BodyDetails")


# claws on fingertips (found as lowest clusters of each hand)
def fingertips(s):
    wr = WR_L_NEW if s == 1 else WR[s]
    tipc = TIP_L_NEW if s == 1 else TIP[s]
    axis = (tipc - wr).normalized()
    pts = [v.co.copy() for v in low.data.vertices if (v.co - wr).length < 0.28 and v.co.x * s > 0.2 and v.co.z < wr.z]
    if not pts:
        return []
    tmax = max((p - wr).dot(axis) for p in pts)
    cand = sorted((p for p in pts if (p - wr).dot(axis) > tmax * 0.72), key=lambda p: -(p - wr).dot(axis))
    tips = []
    for p in cand:
        if all((p - t).length > 0.014 for t in tips):
            tips.append(p)
        if len(tips) >= 5:
            break
    return tips


def claws(s, name):
    out = []
    wr = WR_L_NEW if s == 1 else WR[s]
    for t in fingertips(s):
        dirn = (t - wr).normalized()
        out.append(rod(t - dirn * 0.004, t + dirn * (0.03 if s == -1 else 0.045), 0.0035, M["claw"], 6))
        c = prim("primitive_cone_add", M["claw"], vertices=6, radius1=0.0035, radius2=0.0, depth=0.012,
                 location=t + dirn * ((0.03 if s == -1 else 0.045) + 0.006))
        c.rotation_mode = "QUATERNION"
        c.rotation_quaternion = dirn.to_track_quat("Z", "Y")
        out.append(c)
    return join(out, name) if out else None


claw_l = claws(1, "ClawsL")
claw_r = claws(-1, "ClawsR")

# ------------------------------------------------------------------ 7. rig + weights
bpy.data.objects.remove(body, do_unlink=True)   # high mesh no longer needed
from mathutils import Matrix
S = FINAL_SCALE
_scaled = [o for o in (low, head_acc, body_acc, claw_l, claw_r) if o]
for o in _scaled:
    o.matrix_world = Matrix.Scale(S, 4) @ o.matrix_world
bpy.ops.object.select_all(action="DESELECT")
for o in _scaled:
    o.select_set(True)
bpy.context.view_layer.objects.active = _scaled[0]
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
arm_data = bpy.data.armatures.new("TakasRig")
rig = bpy.data.objects.new("CrazyTakas", arm_data)
scn.collection.objects.link(rig)
select_only(rig)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm_data.edit_bones
BONES = {}


def bone(name, h, t, parent=None):
    b = eb.new(name)
    h, t = Vector(h) * S, Vector(t) * S
    b.head, b.tail = h, t
    if parent:
        b.parent = eb[parent]
    BONES[name] = (Vector(h), Vector(t))


bone("Hips", (0, 0.0, 0.92), (0, 0.0, 1.05))
bone("Spine", (0, 0.0, 1.05), (0, 0.01, 1.2), "Hips")
bone("Chest", (0, 0.01, 1.2), (0, 0.0, 1.38), "Spine")
bone("Neck", (0, -0.005, 1.39), (0, -0.015, 1.47), "Chest")
bone("Head", (0, -0.015, 1.47), (0, -0.02, 1.68), "Neck")
for side, s in (("L", 1), ("R", -1)):
    wr = WR_L_NEW if s == 1 else WR[s]
    tip = TIP_L_NEW if s == 1 else TIP[s]
    bone(f"Shoulder.{side}", (s * 0.03, 0.0, 1.36), SH[s], "Chest")
    bone(f"UpperArm.{side}", SH[s], EL[s], f"Shoulder.{side}")
    bone(f"ForeArm.{side}", EL[s], wr, f"UpperArm.{side}")
    bone(f"Hand.{side}", wr, tip, f"ForeArm.{side}")
    bone(f"Thigh.{side}", HIP[s], KNEE[s], "Hips")
    bone(f"Shin.{side}", KNEE[s], ANK[s], f"Thigh.{side}")
    bone(f"Foot.{side}", ANK[s], (ANK[s].x, -0.12, 0.02), f"Shin.{side}")
bpy.ops.object.mode_set(mode="OBJECT")


def allowed(p, name):
    left = p.x > 0
    if any(name.startswith(k) for k in ("UpperArm", "ForeArm", "Hand")):
        s = 1 if name.endswith(".L") else -1
        if not (on_arm(p, s) or (p.x * s > 0.15 and p.z < 1.4)):
            return False
    if name.startswith("Shoulder"):
        s = 1 if name.endswith(".L") else -1
        if p.x * s < 0.03 or p.z < 1.2:
            return False
    if any(name.startswith(k) for k in ("Thigh", "Shin", "Foot")):
        s = 1 if name.endswith(".L") else -1
        if p.z > 0.97 or (p.x * s < -0.03) or abs(p.x) > 0.3:
            return False
    if name in ("Head", "Neck") and (p.z < 1.33 or abs(p.x) > 0.16):
        return False
    return True


gm = low.data
groups = {n: low.vertex_groups.new(name=n) for n in BONES}
for v in gm.vertices:
    p = (low.matrix_world @ v.co) / S
    ds = sorted((seg_d(p, a / S, b / S), n) for n, (a, b) in BONES.items() if allowed(p, n))[:3]
    if not ds:
        ds = [(0.1, "Spine")]
    ws = [(1.0 / max(d, 0.008) ** 4, n) for d, n in ds]
    tot = sum(w for w, _ in ws)
    for w, n in ws:
        if w / tot > 0.03:
            groups[n].add([v.index], w / tot, "REPLACE")
names = list(BONES)
nv = len(gm.vertices)
W = np.zeros((nv, len(names)), dtype=np.float32)
for v in gm.vertices:
    for g in v.groups:
        W[v.index, g.group] = g.weight
ed = np.empty(len(gm.edges) * 2, dtype=np.int32)
gm.edges.foreach_get("vertices", ed)
ed = ed.reshape(-1, 2)
deg = np.bincount(ed.ravel(), minlength=nv).astype(np.float32)[:, None]
for it in range(6):
    acc = np.zeros_like(W)
    np.add.at(acc, ed[:, 0], W[ed[:, 1]])
    np.add.at(acc, ed[:, 1], W[ed[:, 0]])
    W = 0.5 * W + 0.5 * acc / np.maximum(deg, 1)
for v in gm.vertices:
    row = W[v.index]
    top = np.argsort(row)[-4:]
    tot = row[top].sum()
    for gi in range(len(names)):
        groups[names[gi]].remove([v.index])
    for gi in top:
        if row[gi] / tot > 0.02:
            groups[names[gi]].add([v.index], float(row[gi] / tot), "REPLACE")
print("weights smoothed")
low.modifiers.new("Armature", "ARMATURE").object = rig
low.parent = rig


def parent_to_bone(o, bname):
    if o is None:
        return
    w = o.matrix_world.copy()
    o.parent = rig
    o.parent_type = "BONE"
    o.parent_bone = bname
    o.matrix_world = w


parent_to_bone(head_acc, "Head")
parent_to_bone(body_acc, "Chest")
parent_to_bone(claw_l, "Hand.L")
parent_to_bone(claw_r, "Hand.R")
print("rigged at scale", S)

# ------------------------------------------------------------------ 8. export
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "blend", "CrazyTakas.blend"))
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT, "CrazyTakas.fbx"), use_selection=False,
    object_types={"ARMATURE", "MESH", "EMPTY"}, apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z", axis_up="Y", add_leaf_bones=False, bake_anim=False,
    mesh_smooth_type="FACE", use_armature_deform_only=True, path_mode="STRIP",
)
print("EXPORTED CrazyTakas")

# ------------------------------------------------------------------ 9. previews
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try:
        scn.render.engine = eng
        break
    except TypeError:
        continue
world = bpy.data.worlds.new("W")
scn.world = world
try:
    world.use_nodes = True
except Exception:
    pass
bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
bg.inputs["Color"].default_value = (0.015, 0.015, 0.02, 1)


def area(name, loc, energy, color=(1, 1, 1), size=1.2, target=(0, 0, 1.2)):
    l = bpy.data.objects.new(name, bpy.data.lights.new(name, "AREA"))
    scn.collection.objects.link(l)
    l.data.energy, l.data.color, l.data.size = energy, color, size
    l.location = loc
    l.rotation_mode = "QUATERNION"
    l.rotation_quaternion = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y")
    return l


area("Key", (-1.4, -2.2, 2.4), 250)
area("Rim", (1.6, 1.8, 2.3), 220, (0.6, 0.7, 1.0))
area("Fill", (2.0, -1.5, 1.0), 40, (1.0, 0.8, 0.7))
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scn.collection.objects.link(cam)
scn.camera = cam
def shot(path, target, eye, lens=50, res=(720, 900)):
    cam.data.lens = lens
    cam.location = Vector(eye)
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y")
    scn.render.resolution_x, scn.render.resolution_y = res
    scn.render.filepath = path
    bpy.ops.render.render(write_still=True)


shot(os.path.join(PREV, "Takas_full.png"), (0, 0, 0.95 * S), (-1.3, -3.6, 1.4 * S), 50)
shot(os.path.join(PREV, "Takas_back.png"), (0, 0, 1.0 * S), (1.4, 3.0, 1.5 * S), 50)
shot(os.path.join(PREV, "Takas_face.png"), (0, -0.05, 1.55 * S), (0.18, -0.8, 1.6 * S), 85, (720, 720))
shot(os.path.join(ROOT, "Unity", "CrazyTakas", "Resources", "TakasPhoto.png"), (0, -0.05, 1.52 * S),
     (0.3, -1.1, 1.58 * S), 70, (512, 512))
print("ALL DONE")
