// Model/texture loading, the PBR material library, auto-fitting of props, world-UV box meshes and instancing.
import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';

const BASE = 'assets/';
const gltfLoader = new GLTFLoader();
const texLoader = new THREE.TextureLoader();
const models = new Map();
const textures = new Map();
const mats = new Map();
let manifest = {};
let maxAniso = 4;
export let quality = 'medium';

export function setQuality(q, renderer) { quality = q; maxAniso = Math.min(renderer.capabilities.getMaxAnisotropy(), q === 'low' ? 2 : 8); }

export async function loadManifest() { manifest = await (await fetch(BASE + 'tex/manifest.json')).json(); }

export function loadModels(names, onProgress) {
  let done = 0;
  return Promise.all(names.map((n) => new Promise((res) => {
    gltfLoader.load(BASE + 'models/' + n + '.glb', (g) => {
      models.set(n, g.scene);
      g.scene.updateMatrixWorld(true);
      onProgress?.(++done / names.length);
      res();
    }, undefined, (e) => { console.warn('model failed', n, e); onProgress?.(++done / names.length); res(); });
  })));
}

export function tex(file, srgb = true) {
  const key = file + (srgb ? '' : '#lin');
  if (textures.has(key)) return textures.get(key);
  const t = texLoader.load(BASE + 'tex/' + file);
  t.flipY = false;                       // glTF UV convention (our generated meshes use it too)
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.colorSpace = srgb ? THREE.SRGBColorSpace : THREE.NoColorSpace;
  t.anisotropy = maxAniso;
  textures.set(key, t);
  return t;
}

// ------------------------------------------------------------------ material library
// set = texture set name (Poly Haven id). Values mirror the Unity HDRP materials.
const DEFS = {
  // mansion exterior (Blender)
  Man_Wall: { set: 'painted_plaster_wall', color: 0x8a8580, rough: 0.8 },
  Man_Trim: { set: 'dark_wooden_planks', color: 0x9a8f86 },
  Man_Roof: { set: 'roof_slates_02', color: 0xbfc0c8 },
  Man_Snow: { set: 'snow_02', color: 0xf2f5ff },
  Man_Stone: { set: 'rustic_stone_wall', color: 0xcfcfcf },
  Man_Door: { set: 'dark_wooden_planks', color: 0x80706a },
  Man_Iron: { set: 'rusty_metal_02', color: 0xb3a79c, metal: 1 },
  Man_WindowDark: { color: 0x050608, rough: 0.05 },
  Man_WindowLit: { color: 0xe69a4d, rough: 0.1, emissive: 0xff8c38, ei: 6 },
  // car
  Car_Paint: { color: 0x3a0707, rough: 0.28, metal: 0.55 },
  Car_Glass: { color: 0x0d1217, rough: 0.03, opacity: 0.3 },
  Car_Rubber: { color: 0x050505, rough: 0.8 },
  Car_Chrome: { color: 0xdadae0, rough: 0.1, metal: 1 },
  Car_Dash: { color: 0x08080a, rough: 0.5 },
  Car_Seat: { color: 0x1f1510, rough: 0.7 },
  Car_Headlamp: { color: 0xffffff, rough: 0.05, emissive: 0xfff2d8, ei: 10 },
  Car_Taillamp: { color: 0x990505, rough: 0.1, emissive: 0xff0503, ei: 2.5 },
  Car_Gauge: { color: 0x1a3333, rough: 0.2, emissive: 0x33e6cc, ei: 0.35 },
  // key, trees
  Key_Brass: { color: 0xc79a42, rough: 0.25, metal: 1 },
  Key_Tag: { color: 0x731410, rough: 0.7 },
  Tree_Bark: { set: 'knotted_pine_bark', color: 0xb3a699 },
  Tree_Needles: { color: 0x0a1a10, rough: 0.85, side: THREE.DoubleSide },
  Tree_Snow: { set: 'snow_02', color: 0xf2f5ff },
  // Crazy Takas
  Takas_Body: { file: 'takas', color: 0xffffff },
  Takas_PinkFrame: { color: 0xff6bad, rough: 0.25 },
  Takas_PinkLens: { color: 0xff8cbf, rough: 0.03, opacity: 0.32 },
  Takas_Eye: { color: 0xd9cc9e, rough: 0.05, emissive: 0xe6bf73, ei: 0.25 },
  Takas_Pupil: { color: 0x020202, rough: 0.05 },
  Takas_Teeth: { color: 0xb8a36b, rough: 0.45 },
  Takas_Hair: { color: 0x0d0906, rough: 0.6 },
  Takas_Metal: { color: 0x6b6666, rough: 0.45, metal: 0.9 },
  Takas_Claw: { color: 0x332b21, rough: 0.55 },
  Takas_Stitch: { color: 0x8c8c94, rough: 0.3, metal: 1 },
  // interior surfaces
  Int_Wallpaper: { set: 'decrepit_wallpaper', color: 0xd9ccbf },
  Int_Plaster: { set: 'damaged_plaster', color: 0xccc7bf },
  Int_Tiles: { set: 'dirty_tiles', color: 0xffffff },
  Int_WoodFloor: { set: 'wood_floor_worn', color: 0xffffff },
  Int_Planks: { set: 'dark_wooden_planks', color: 0xffffff },
  Int_Concrete: { set: 'concrete_floor_02', color: 0xffffff },
  Int_Ceiling: { set: 'painted_plaster_wall', color: 0xb3ada6 },
  Int_Metal: { set: 'metal_plate', color: 0xffffff, metal: 1 },
  Int_Stone: { set: 'rustic_stone_wall', color: 0xffffff },
  Int_Glass: { color: 0x141a24, rough: 0.05, opacity: 0.35 },
  Ground_Snow: { set: 'snow_02', color: 0xf2f5ff },
  Road_Snow: { set: 'asphalt_snow', color: 0xffffff },
  Bulb: { color: 0xffe6b3, rough: 0.1, emissive: 0xffb866, ei: 0 },
  Candle: { color: 0xe6d9b3, rough: 0.6, emissive: 0xff9940, ei: 3 },
  Battery: { color: 0x1f5926, rough: 0.4, metal: 0.4 },
  Blood: { color: 0x2e0101, rough: 0.15 },
  Lamp_Red: { color: 0x800505, rough: 0.1, emissive: 0xff0d05, ei: 6 },
  Newspaper: { map: 'newspaper.jpg', color: 0xffffff, rough: 0.9, side: THREE.DoubleSide, flipY: true },
};

export function mat(name) {
  if (mats.has(name)) return mats.get(name);
  let d = DEFS[name];
  if (!d && name.startsWith('PH_')) d = { ph: 'ph_' + name.slice(3) };
  if (!d) d = { color: 0x777777 };
  const p = { color: new THREE.Color(d.color ?? 0xffffff), roughness: d.rough ?? 0.6, metalness: d.metal ?? 0 };
  let set = null, prefix = '';
  if (d.ph) { set = d.ph; }
  else if (d.set) { set = d.set; }
  else if (d.file) { set = d.file; }
  if (set) {
    const k = manifest[set] || (d.file ? { diff: 'jpg', nor: 'jpg', orm: 'jpg' } : null);
    if (k) {
      if (k.diff) p.map = tex(`${prefix}${set}_diff.${k.diff}`);
      if (k.nor) { p.normalMap = tex(`${set}_nor.jpg`, false); p.normalScale = new THREE.Vector2(1, -1); }
      if (k.orm) {
        const orm = tex(`${set}_orm.jpg`, false);
        p.aoMap = orm; p.roughnessMap = orm; p.metalnessMap = orm;
        p.roughness = 1; p.metalness = d.metal != null ? d.metal : 1;
        p.aoMapIntensity = 1;
      }
      if (k.emit) { p.emissiveMap = tex(`${set}_emit.jpg`); p.emissive = new THREE.Color(0x000000); }
      if (k.diff === 'png') { p.alphaTest = 0.4; p.side = THREE.DoubleSide; }
    } else console.warn('no textures for', set);
  }
  if (d.map) { const t = tex(d.map); if (d.flipY) t.flipY = true; p.map = t; }
  if (d.emissive != null) { p.emissive = new THREE.Color(d.emissive); p.emissiveIntensity = d.ei ?? 1; }
  if (d.opacity != null) { p.transparent = true; p.opacity = d.opacity; p.depthWrite = false; }
  if (d.side) p.side = d.side;
  const m = new THREE.MeshStandardMaterial(p);
  m.name = name;
  mats.set(name, m);
  return m;
}

function cleanName(n) { return (n || '').replace(/\.\d+$/, '').replace(/_\d+$/, (s) => (/^PH_/.test(n) ? s : s)); }

/** Replaces the placeholder glTF materials with library materials of the same name. */
export function applyMaterials(root, fallback = null) {
  root.traverse((o) => {
    if (!o.isMesh) return;
    const swap = (m) => {
      const n = cleanName(m?.name);
      if (DEFS[n] || n.startsWith('PH_')) return mat(n);
      return fallback ? mat(fallback) : m;
    };
    o.material = Array.isArray(o.material) ? o.material.map(swap) : swap(o.material);
    o.castShadow = true;   // costs nothing when shadows are off (Low)
    o.receiveShadow = true;
  });
  return root;
}

export function hasModel(name) { return models.has(name); }

/** A fresh copy of a loaded model with library materials. */
export function model(name, fallback = null) {
  const src = models.get(name);
  if (!src) {
    console.warn('missing model', name);
    const box = new THREE.Mesh(new THREE.BoxGeometry(1, 1, 1), mat(fallback || 'Int_Planks'));
    box.position.y = 0.5;
    const g = new THREE.Group(); g.add(box); return g;
  }
  const c = src.clone(true);
  return applyMaterials(c, fallback);
}

/** The original (not cloned) scene, e.g. for the skinned monster. */
export function original(name, fallback = null) { return applyMaterials(models.get(name), fallback); }

const _b = new THREE.Box3(), _v = new THREE.Vector3(), _s = new THREE.Vector3();

/** Scale `obj` so its height (or largest side) is `size` m, standing on `pos`, centred on it. */
export function fit(obj, pos, size = -1, byHeight = true) {
  obj.updateMatrixWorld(true);
  _b.setFromObject(obj);
  if (_b.isEmpty()) return obj;
  if (size > 0) {
    _b.getSize(_s);
    const cur = byHeight ? _s.y : Math.max(_s.x, _s.y, _s.z);
    if (cur > 1e-4) obj.scale.multiplyScalar(size / cur);
    obj.updateMatrixWorld(true);
    _b.setFromObject(obj);
  }
  _b.getCenter(_v);
  obj.position.x += pos.x - _v.x;
  obj.position.y += pos.y - _b.min.y;
  obj.position.z += pos.z - _v.z;
  obj.updateMatrixWorld(true);
  return obj;
}

/** Instantiate + place a model. PH ids are prefixed automatically. */
export function spawn(name, parent, pos, yawDeg = 0, size = -1, byHeight = true, fallback = null) {
  const file = models.has(name) ? name : 'ph_' + name;
  const o = model(file, fallback || (file.startsWith('ph_') ? 'PH_' + file.slice(3) : null));
  o.position.copy(pos);
  o.rotation.y = THREE.MathUtils.degToRad(yawDeg);
  parent?.add(o);
  fit(o, pos, size, byHeight);
  return o;
}

export function worldBox(obj, target = new THREE.Box3()) { obj.updateMatrixWorld(true); return target.setFromObject(obj); }

// ------------------------------------------------------------------ box mesh builder with world-space UVs
export class MB {
  constructor(metresPerTile = 2) { this.s = 1 / metresPerTile; this.p = []; this.n = []; this.uv = []; this.i = []; }
  face(c, n, up, hu, hv) {
    const u = new THREE.Vector3().crossVectors(n, up);
    const base = this.p.length / 3;
    const pts = [
      c.clone().addScaledVector(u, -hu).addScaledVector(up, -hv),
      c.clone().addScaledVector(u, -hu).addScaledVector(up, hv),
      c.clone().addScaledVector(u, hu).addScaledVector(up, hv),
      c.clone().addScaledVector(u, hu).addScaledVector(up, -hv),
    ];
    for (const q of pts) {
      this.p.push(q.x, q.y, q.z); this.n.push(n.x, n.y, n.z);
      this.uv.push(q.dot(u) * this.s, q.dot(up) * this.s);
    }
    this.i.push(base, base + 1, base + 2, base, base + 2, base + 3);
  }
  box(min, max, top = true, bottom = true) {
    const c = new THREE.Vector3().addVectors(min, max).multiplyScalar(0.5);
    const h = new THREE.Vector3().subVectors(max, min).multiplyScalar(0.5);
    if (h.x <= 0.0005 || h.y <= 0.0005 || h.z <= 0.0005) return;
    const X = new THREE.Vector3(1, 0, 0), Y = new THREE.Vector3(0, 1, 0), Z = new THREE.Vector3(0, 0, 1);
    this.face(c.clone().addScaledVector(X, h.x), X, Y, h.z, h.y);
    this.face(c.clone().addScaledVector(X, -h.x), X.clone().negate(), Y, h.z, h.y);
    this.face(c.clone().addScaledVector(Z, h.z), Z, Y, h.x, h.y);
    this.face(c.clone().addScaledVector(Z, -h.z), Z.clone().negate(), Y, h.x, h.y);
    if (top) this.face(c.clone().addScaledVector(Y, h.y), Y, Z, h.x, h.z);
    if (bottom) this.face(c.clone().addScaledVector(Y, -h.y), Y.clone().negate(), Z, h.x, h.z);
  }
  quadUp(a, b, c, d) {
    const base = this.p.length / 3;
    for (const q of [a, b, c, d]) { this.p.push(q.x, q.y, q.z); this.n.push(0, 1, 0); this.uv.push(q.x * this.s, q.z * this.s); }
    this.i.push(base, base + 1, base + 2, base, base + 2, base + 3);
  }
  get empty() { return this.p.length === 0; }
  geometry() {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(this.p, 3));
    g.setAttribute('normal', new THREE.Float32BufferAttribute(this.n, 3));
    g.setAttribute('uv', new THREE.Float32BufferAttribute(this.uv, 2));
    g.setIndex(this.i);
    g.computeBoundingSphere();
    return g;
  }
  mesh(materialName) {
    const m = new THREE.Mesh(this.geometry(), mat(materialName));
    m.castShadow = true; m.receiveShadow = true;
    m.name = materialName;
    return m;
  }
}

// ------------------------------------------------------------------ instancing (forests)
/** One InstancedMesh per sub-mesh of the model; `items` = [{pos, yaw, size}] fitted by height. */
export function instanced(name, items, fallback) {
  const src = model(name, fallback);
  src.updateMatrixWorld(true);
  _b.setFromObject(src);
  const h = _b.max.y - _b.min.y || 1;
  const cx = (_b.min.x + _b.max.x) / 2, cz = (_b.min.z + _b.max.z) / 2, minY = _b.min.y;
  const group = new THREE.Group();
  const inst = new THREE.Matrix4(), tmp = new THREE.Matrix4(), q = new THREE.Quaternion(), sc = new THREE.Vector3(), off = new THREE.Matrix4();
  off.makeTranslation(-cx, -minY, -cz);
  src.traverse((o) => {
    if (!o.isMesh) return;
    const im = new THREE.InstancedMesh(o.geometry, o.material, items.length);
    im.castShadow = false; im.receiveShadow = true;
    items.forEach((it, k) => {
      const s = it.size / h;
      q.setFromAxisAngle(new THREE.Vector3(0, 1, 0), THREE.MathUtils.degToRad(it.yaw));
      inst.compose(it.pos, q, sc.set(s, s, s));
      tmp.multiplyMatrices(inst, off).multiply(o.matrixWorld);
      im.setMatrixAt(k, tmp);
    });
    im.instanceMatrix.needsUpdate = true;
    im.computeBoundingSphere();
    group.add(im);
  });
  return group;
}
