// Shared game state, box colliders, ray tests, interactables, the noise bus and a light pool.
import * as THREE from 'three';

export const G = {
  renderer: null, scene: null, camera: null, composer: null,
  player: null, flashlight: null, takas: null, level: null,
  time: 0, dt: 0,
};

// ------------------------------------------------------------------ colliders (axis-aligned boxes)
export const Colliders = {
  list: [],
  clear() { this.list.length = 0; },
  add(min, max, owner = null, opts = {}) {
    const c = { min: min.clone(), max: max.clone(), owner, solid: opts.solid !== false, blocksSight: opts.blocksSight !== false };
    this.list.push(c);
    return c;
  },
  addBox3(b, owner = null, opts = {}) { return this.add(b.min, b.max, owner, opts); },
  addObject(obj, owner = null, shrink = 0, opts = {}) {
    obj.updateMatrixWorld(true);
    const b = new THREE.Box3().setFromObject(obj);
    if (shrink) b.expandByVector(new THREE.Vector3(-shrink, 0, -shrink));
    return this.addBox3(b, owner, opts);
  },
  remove(c) { const i = this.list.indexOf(c); if (i >= 0) this.list.splice(i, 1); },

  /** Nearest hit distance along a ray (slab test), or Infinity. */
  raycast(origin, dir, maxDist, { skip = null, sightOnly = false } = {}) {
    let best = maxDist;
    let hit = null;
    for (const c of this.list) {
      if (skip && (c === skip || (c.owner && c.owner === skip))) continue;
      if (sightOnly && !c.blocksSight) continue;
      const t = rayBox(origin, dir, c.min, c.max, best);
      if (t < best) { best = t; hit = c; }
    }
    return hit ? { dist: best, collider: hit } : null;
  },

  /** Highest floor surface under (x,z) that can be stepped onto from feetY. */
  groundHeight(x, z, feetY, radius = 0.25, step = 0.45) {
    let g = -Infinity;
    for (const c of this.list) {
      if (!c.solid) continue;
      if (x < c.min.x - radius * 0.5 || x > c.max.x + radius * 0.5 || z < c.min.z - radius * 0.5 || z > c.max.z + radius * 0.5) continue;
      if (c.max.y <= feetY + step && c.max.y > g) g = c.max.y;
    }
    return g === -Infinity ? 0 : Math.max(0, g);
  },

  /** Pushes a vertical capsule (circle in XZ) out of every box it overlaps. */
  resolve(pos, radius, feetY, height, step = 0.45) {
    for (let iter = 0; iter < 3; iter++) {
      let moved = false;
      for (const c of this.list) {
        if (!c.solid) continue;
        if (c.max.y <= feetY + step || c.min.y >= feetY + height) continue;
        const cx = Math.max(c.min.x, Math.min(pos.x, c.max.x));
        const cz = Math.max(c.min.z, Math.min(pos.z, c.max.z));
        let dx = pos.x - cx, dz = pos.z - cz;
        const d2 = dx * dx + dz * dz;
        if (d2 >= radius * radius) continue;
        if (d2 > 1e-8) {
          const d = Math.sqrt(d2), push = radius - d;
          pos.x += dx / d * push; pos.z += dz / d * push;
        } else {
          // centre inside the box: push out along the shallowest axis
          const l = pos.x - c.min.x, r = c.max.x - pos.x, b = pos.z - c.min.z, f = c.max.z - pos.z;
          const m = Math.min(l, r, b, f);
          if (m === l) pos.x = c.min.x - radius; else if (m === r) pos.x = c.max.x + radius;
          else if (m === b) pos.z = c.min.z - radius; else pos.z = c.max.z + radius;
        }
        moved = true;
      }
      if (!moved) break;
    }
  },
};

export function rayBox(o, d, min, max, maxT) {
  let tmin = 0, tmax = maxT;
  for (const a of ['x', 'y', 'z']) {
    if (Math.abs(d[a]) < 1e-9) {
      if (o[a] < min[a] || o[a] > max[a]) return Infinity;
    } else {
      const inv = 1 / d[a];
      let t1 = (min[a] - o[a]) * inv, t2 = (max[a] - o[a]) * inv;
      if (t1 > t2) { const t = t1; t1 = t2; t2 = t; }
      tmin = Math.max(tmin, t1); tmax = Math.min(tmax, t2);
      if (tmin > tmax) return Infinity;
    }
  }
  return tmin;
}

// ------------------------------------------------------------------ interactables
// { box: Box3, obj, prompt(p), canInteract(p), holdTime(p), interact(p), onHoldTick(p,t), onHoldCancel(p), active }
export const Interactables = {
  list: [],
  clear() { this.list.length = 0; },
  add(it) {
    it.active = it.active !== false;
    it.canInteract ??= () => true;
    it.holdTime ??= () => 0;
    this.list.push(it);
    return it;
  },
  refreshBox(it, grow = 0.05) {
    it.box = new THREE.Box3().setFromObject(it.obj).expandByScalar(grow);
  },
  pick(origin, dir, reach) {
    let best = null, bestT = reach;
    for (const it of this.list) {
      if (!it.active || !it.box) continue;
      const t = rayBox(origin, dir, it.box.min, it.box.max, bestT);
      if (t < bestT) { bestT = t; best = it; }
    }
    if (!best) return null;
    // blocked by a wall in front?
    const wall = Colliders.raycast(origin, dir, bestT, { skip: best });
    if (wall && wall.dist < bestT - 0.15) return null;
    return best;
  },
};

// ------------------------------------------------------------------ noise (Takas hears these)
const noiseListeners = new Set();
export const Noise = {
  on(fn) { noiseListeners.add(fn); return () => noiseListeners.delete(fn); },
  emit(pos, radius) { for (const fn of noiseListeners) fn(pos, radius); },
  clear() { noiseListeners.clear(); },
};

// ------------------------------------------------------------------ light pool
// Browsers can't afford dozens of real lights, so every lamp is a "virtual" light and only the most
// relevant ones near the camera get one of a fixed number of real Three.js lights each frame.
export class LightPool {
  constructor(scene, points = 6, spots = 4) {
    this.virtual = [];
    this.points = []; this.spots = [];
    for (let i = 0; i < points; i++) {
      const l = new THREE.PointLight(0xffffff, 0, 10, 2);
      scene.add(l); this.points.push(l);
    }
    for (let i = 0; i < spots; i++) {
      const l = new THREE.SpotLight(0xffffff, 0, 12, 0.5, 0.5, 2);
      scene.add(l); scene.add(l.target); this.spots.push(l);
    }
  }
  /** v: { pos, color, intensity, distance, type:'point'|'spot', dir, angle, penumbra } (intensity can change any time) */
  add(v) {
    v.type ??= 'point';
    v.color = new THREE.Color(v.color ?? 0xffffff);
    this.virtual.push(v);
    return v;
  }
  clear() { this.virtual.length = 0; }
  update(camPos, dt = 0.016) {
    for (const v of this.virtual) {
      if (v.follow) { v.follow[0].updateMatrixWorld(); v.pos.copy(v.follow[1]).applyMatrix4(v.follow[0].matrixWorld); }
      // point lamps behind walls fade out, so their light doesn't leak through into the room you're in
      if (v.type === 'point' && v.occlude !== false && v.intensity > 0.001 && v.pos.distanceToSquared(camPos) < (v.distance + 6) ** 2) {
        const d = _d.copy(v.pos).sub(camPos); const len = d.length();
        const blocked = len > 0.3 && Colliders.raycast(camPos, d.divideScalar(len), len - 0.25, { sightOnly: true });
        v.vis = (v.vis ?? 1) + ((blocked ? 0 : 1) - (v.vis ?? 1)) * Math.min(1, dt * 4);
      } else v.vis ??= 1;
    }
    for (const [pool, type] of [[this.points, 'point'], [this.spots, 'spot']]) {
      const cands = [];
      for (const v of this.virtual) {
        const eff = v.intensity * (v.type === 'point' ? (v.vis ?? 1) : 1);
        if (v.type !== type || eff <= 0.001) continue;
        const d2 = v.pos.distanceToSquared(camPos);
        if (d2 > (v.distance + 6) * (v.distance + 6)) continue;
        cands.push([eff / (1 + d2), v, eff]);
      }
      cands.sort((a, b) => b[0] - a[0]);
      pool.forEach((l, i) => {
        const v = cands[i]?.[1];
        if (!v) { l.intensity = 0; return; }
        l.position.copy(v.pos);
        l.color.copy(v.color);
        l.distance = v.distance;
        // fade in/out at the edge of the pool so lamps don't pop
        const fade = i === pool.length - 1 ? 0.6 : 1;
        l.intensity = cands[i][2] * fade;
        if (type === 'spot') {
          l.angle = v.angle ?? 0.6; l.penumbra = v.penumbra ?? 0.6;
          l.target.position.copy(v.pos).add(v.dir);
          l.target.updateMatrixWorld();
        }
      });
    }
  }
}

const _d = new THREE.Vector3();
export const rand = (a, b) => a + Math.random() * (b - a);
export const clamp = (x, a, b) => Math.min(b, Math.max(a, x));
export const lerp = (a, b, t) => a + (b - a) * t;
export const moveTowards = (a, b, d) => (Math.abs(b - a) <= d ? b : a + Math.sign(b - a) * d);
export const smoothstep = (a, b, t) => { const x = clamp((t - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); };

// game-time waits (they stop while paused); skipCheck() can end a wait early (cutscene skip)
const timers = [];
export const wait = (s, skipCheck = null) => new Promise((r) => timers.push({ t: s, r, skipCheck }));
export const nextFrame = () => wait(0);
export function tickTimers(dt) {
  for (let i = timers.length - 1; i >= 0; i--) {
    const x = timers[i];
    x.t -= dt;
    if (x.t <= 0 || (x.skipCheck && x.skipCheck())) { timers.splice(i, 1); x.r(); }
  }
}
