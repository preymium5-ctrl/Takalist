// Crazy Takas: senses, state machine, grid A* navigation and the procedural animator for the Blender rig.
import * as THREE from 'three';
import { Audio, Synth } from './audio.js';
import { G, Colliders, Noise, rand, clamp, lerp, moveTowards } from './world.js';
import { original, fit } from './assets.js';

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const deg = THREE.MathUtils.degToRad;

// ------------------------------------------------------------------ navigation grid
export class NavGrid {
  constructor(minX, minZ, maxX, maxZ, cell = 0.5, radius = 0.32) {
    this.minX = minX; this.minZ = minZ; this.cell = cell;
    this.w = Math.ceil((maxX - minX) / cell); this.h = Math.ceil((maxZ - minZ) / cell);
    this.block = new Uint8Array(this.w * this.h);
    for (const c of Colliders.list) {
      if (!c.solid || c.max.y < 0.35 || c.min.y > 1.6) continue;
      const x0 = Math.max(0, Math.floor((c.min.x - radius - minX) / cell)), x1 = Math.min(this.w - 1, Math.floor((c.max.x + radius - minX) / cell));
      const z0 = Math.max(0, Math.floor((c.min.z - radius - minZ) / cell)), z1 = Math.min(this.h - 1, Math.floor((c.max.z + radius - minZ) / cell));
      for (let z = z0; z <= z1; z++) for (let x = x0; x <= x1; x++) {
        const cx = minX + (x + 0.5) * cell, cz = minZ + (z + 0.5) * cell;
        if (cx > c.min.x - radius && cx < c.max.x + radius && cz > c.min.z - radius && cz < c.max.z + radius) this.block[z * this.w + x] = 1;
      }
    }
  }
  idx(p) {
    const x = Math.floor((p.x - this.minX) / this.cell), z = Math.floor((p.z - this.minZ) / this.cell);
    if (x < 0 || z < 0 || x >= this.w || z >= this.h) return -1;
    return z * this.w + x;
  }
  center(i) { return V(this.minX + ((i % this.w) + 0.5) * this.cell, 0, this.minZ + (Math.floor(i / this.w) + 0.5) * this.cell); }
  free(i) { return i >= 0 && !this.block[i]; }
  /** nearest free cell to p (spiral search) */
  nearestFree(p, maxR = 8) {
    const i0 = this.idx(p);
    if (this.free(i0)) return i0;
    const x0 = Math.floor((p.x - this.minX) / this.cell), z0 = Math.floor((p.z - this.minZ) / this.cell);
    for (let r = 1; r <= maxR; r++) {
      let best = -1, bd = Infinity;
      for (let dz = -r; dz <= r; dz++) for (let dx = -r; dx <= r; dx++) {
        if (Math.max(Math.abs(dx), Math.abs(dz)) !== r) continue;
        const x = x0 + dx, z = z0 + dz;
        if (x < 0 || z < 0 || x >= this.w || z >= this.h) continue;
        const i = z * this.w + x;
        if (!this.block[i] && dx * dx + dz * dz < bd) { bd = dx * dx + dz * dz; best = i; }
      }
      if (best >= 0) return best;
    }
    return -1;
  }
  /** straight walkable line between two world points (grid DDA, sampled) */
  clear(a, b) {
    const d = Math.hypot(b.x - a.x, b.z - a.z), n = Math.ceil(d / (this.cell * 0.4));
    for (let k = 0; k <= n; k++) {
      const t = k / Math.max(1, n);
      const i = this.idx({ x: a.x + (b.x - a.x) * t, z: a.z + (b.z - a.z) * t });
      if (!this.free(i)) return false;
    }
    return true;
  }
  /** A* -> list of world points (smoothed), or null */
  path(from, to) {
    const s = this.nearestFree(from), g = this.nearestFree(to);
    if (s < 0 || g < 0) return null;
    if (s === g) return [this.center(g)];
    const W = this.w, N = this.w * this.h;
    const gs = this.gScore ??= new Float32Array(N);
    const came = this.came ??= new Int32Array(N);
    const closed = this.closed ??= new Uint8Array(N);
    gs.fill(Infinity); closed.fill(0);
    const gx = g % W, gz = (g / W) | 0;
    const hfn = (i) => { const dx = Math.abs((i % W) - gx), dz = Math.abs(((i / W) | 0) - gz); return Math.max(dx, dz) + 0.414 * Math.min(dx, dz); };
    const heap = [];   // [f, i]
    const push = (f, i) => { heap.push([f, i]); let k = heap.length - 1; while (k > 0) { const p = (k - 1) >> 1; if (heap[p][0] <= heap[k][0]) break; [heap[p], heap[k]] = [heap[k], heap[p]]; k = p; } };
    const pop = () => { const top = heap[0], last = heap.pop(); if (heap.length) { heap[0] = last; let k = 0; for (;;) { const l = 2 * k + 1, r = l + 1; let m = k; if (l < heap.length && heap[l][0] < heap[m][0]) m = l; if (r < heap.length && heap[r][0] < heap[m][0]) m = r; if (m === k) break; [heap[m], heap[k]] = [heap[k], heap[m]]; k = m; } } return top; };
    gs[s] = 0; came[s] = -1; push(hfn(s), s);
    let found = false, iter = 0;
    while (heap.length && iter++ < 20000) {
      const [, cur] = pop();
      if (cur === g) { found = true; break; }
      if (closed[cur]) continue;
      closed[cur] = 1;
      const cx = cur % W, cz = (cur / W) | 0;
      for (let dz = -1; dz <= 1; dz++) for (let dx = -1; dx <= 1; dx++) {
        if (!dx && !dz) continue;
        const nx = cx + dx, nz = cz + dz;
        if (nx < 0 || nz < 0 || nx >= W || nz >= this.h) continue;
        const ni = nz * W + nx;
        if (this.block[ni] || closed[ni]) continue;
        if (dx && dz && (this.block[cz * W + nx] || this.block[nz * W + cx])) continue; // no corner cutting
        const ng = gs[cur] + (dx && dz ? 1.414 : 1);
        if (ng < gs[ni]) { gs[ni] = ng; came[ni] = cur; push(ng + hfn(ni), ni); }
      }
    }
    if (!found) return null;
    const cells = [];
    for (let i = g; i !== -1; i = came[i]) cells.push(i);
    cells.reverse();
    const pts = cells.map((i) => this.center(i));
    // string pulling
    const out = [];
    let a = V(from.x, 0, from.z), k = 0;
    while (k < pts.length - 1) {
      let j = pts.length - 1;
      while (j > k + 1 && !this.clear(a, pts[j])) j--;
      out.push(pts[j]); a = pts[j]; k = j;
    }
    if (!out.length) out.push(pts[pts.length - 1]);
    return out;
  }
  randomFreeNear(c, spread) {
    for (let i = 0; i < 20; i++) {
      const p = V(c.x + rand(-spread, spread), 0, c.z + rand(-spread, spread));
      const k = this.idx(p);
      if (this.free(k)) return this.center(k);
    }
    return null;
  }
}

// ------------------------------------------------------------------ the monster
const S = { Dormant: 'Dormant', Wander: 'Wander', Investigate: 'Investigate', Chase: 'Chase', Search: 'Search', DragOut: 'DragOut', Kill: 'Kill', Frozen: 'Frozen' };
export const TakasState = S;

export class Takas {
  constructor(scene, pos, yawDeg, nav, game) {
    this.nav = nav; this.game = game;
    this.dormantTime = 40; this.walkSpeed = 1.5; this.chaseSpeed = 5.4;   // the player sprints at 5: he wins a straight race, not a corner this.sightRange = 15; this.fov = 115;
    this.killDistance = 1.35; this.anger = 0;
    this.state = S.Dormant; this.stateTime = 0;
    this.canSeePlayer = false; this.distanceToPlayer = 999;
    this.lastSeen = -99; this.lastKnown = pos.clone(); this.sawHide = null;
    this.speed = 0; this.targetSpeed = 0; this.path = null; this.dest = null; this.repathT = 0; this.lostT = 0;
    this.screamT = -10; this.nextHowl = 0; this.nextFlicker = 0; this.stepDist = 0;
    this.time = 0;
    this.root = new THREE.Group();
    scene.add(this.root);
    // model: built at the origin (auto-face + fit), then the root is placed
    const m = original('CrazyTakas', 'Takas_Body');
    m.traverse((o) => { if (o.isMesh) { o.frustumCulled = false; o.castShadow = true; } });
    m.position.set(0, 0, 0); m.scale.setScalar(1);
    this.root.add(m);
    this.model = m;
    this.root.updateMatrixWorld(true);
    this.lastPos = V(0, 0, 0);
    this.anim = new TakasAnimator(this, m);
    fit(m, V(0, 0, 0), 1.98, true);
    this.root.position.copy(pos);
    this.root.rotation.y = deg(yawDeg);
    this.root.updateMatrixWorld(true);
    this.anim.lastPos = pos.clone();
    this.eyesH = 1.66;
    this.breath = null;
    this.unsub = Noise.on((p, r) => this.onNoise(p, r));
    this.nextHowl = 5;   // first howl soon after you get inside, then every few seconds
    this.lastPos = pos.clone();
  }
  get pos() { return this.root.position; }
  get forward() { return V(Math.sin(this.root.rotation.y), 0, Math.cos(this.root.rotation.y)); }
  get aggressive() { return this.state === S.Chase || this.state === S.DragOut || this.state === S.Kill; }
  get faceTarget() { return this.pos.clone().add(V(0, 1.6, 0)).addScaledVector(this.forward, 0.1); }
  get eyes() { return this.pos.clone().add(V(0, this.eyesH, 0)).addScaledVector(this.forward, 0.12); }

  dispose() { this.unsub?.(); this.breath?.stop(); }

  // -------------------------------------------------------------- hooks
  addAnger(a) { this.anger = clamp(this.anger + a, 0, 4); this.howl(true); }
  enrage() { this.anger = 4; this.howl(true); }
  hearLoudNoise(p) {
    if (this.state === S.Dormant) this.set(S.Wander);
    if (this.aggressive) return;
    this.lastKnown.copy(p);
    this.set(S.Investigate);
  }
  sawPlayerHide(spot) { this.sawHide = spot; }
  freeze() { this.set(S.Frozen); }

  onNoise(p, radius) {
    const st = this.state;
    if (st === S.Kill || st === S.Frozen || st === S.DragOut || st === S.Chase) return;
    const r = radius * (1 + 0.2 * this.anger);
    if (p.distanceTo(this.pos) > r) return;
    if (st === S.Dormant && radius < 20) return;
    this.lastKnown.copy(p);
    if (st !== S.Investigate) this.set(S.Investigate); else this.go(p);
  }

  look() {
    const pl = G.player;
    this.canSeePlayer = false;
    if (!pl) return;
    this.distanceToPlayer = Math.hypot(pl.pos.x - this.pos.x, pl.pos.z - this.pos.z);
    if (pl.hidden || !pl.controlEnabled && !this.aggressive) return;
    let range = this.sightRange + this.anger * 3;
    if (pl.flashlight.isOn) range *= 1.45;
    if (pl.crouching) range *= 0.7;
    if (this.distanceToPlayer > range) return;
    const from = this.eyes, to = pl.eyePos.sub(from);
    const close = this.distanceToPlayer < 2.2;
    const flat = V(to.x, 0, to.z).normalize();
    if (!close && flat.angleTo(this.forward) > deg(this.fov * 0.5)) return;
    const d = to.length();
    const hit = Colliders.raycast(from, to.clone().normalize(), d - 0.3, { sightOnly: true });
    if (hit) return;
    this.canSeePlayer = true;
  }

  // -------------------------------------------------------------- brain
  set(s) {
    const prev = this.state;
    this.state = s; this.stateTime = 0;
    switch (s) {
      case S.Wander: this.targetSpeed = this.walkSpeed + this.anger * 0.22; this.pickWander(); break;
      case S.Investigate: this.targetSpeed = this.walkSpeed * 1.5 + this.anger * 0.3; this.go(this.lastKnown); break;
      case S.Chase:
        this.targetSpeed = this.chaseSpeed + this.anger * 0.08;
        if (prev !== S.Chase && this.time - this.screamT > 4) { this.scream(); if (Math.random() < 0.6) this.taunt(['t_found'], 1.3); }
        this.game?.ambient?.stinger();
        break;
      case S.Search: this.targetSpeed = this.walkSpeed * 1.3 + this.anger * 0.25; this.go(this.lastKnown); this.lostT = 0; break;
      case S.DragOut: this.targetSpeed = 4.2; break;
      default: this.targetSpeed = 0; this.path = null;
    }
  }

  go(p) {
    const path = this.nav.path(this.pos, p);
    if (path && path.length) { this.path = path; this.dest = path[path.length - 1].clone(); }
  }
  arrived() { return !this.path || this.path.length === 0; }

  pickWander() {
    const pl = G.player;
    let c = V(24, 0, 18), spread = 23;
    if (pl && this.anger > 0) {
      c = c.lerp(V(pl.pos.x, 0, pl.pos.z), 0.35 + this.anger * 0.15);
      spread = lerp(spread, 6, this.anger / 4);
    }
    const p = this.nav.randomFreeNear(c, spread);
    if (p) this.go(p);
  }

  update(dt) {
    this.time += dt; this.stateTime += dt;
    const pl = G.player;
    this.look();
    if (this.canSeePlayer) { this.lastSeen = this.time; this.lastKnown.copy(pl.pos); }

    switch (this.state) {
      case S.Dormant:
        if (this.stateTime > this.dormantTime) { this.howl(true); this.set(S.Wander); }
        break;
      case S.Wander:
        if (this.canSeePlayer) { this.set(S.Chase); break; }
        if (this.arrived() || this.stateTime > 25) { this.stateTime = 0; this.pickWander(); }
        break;
      case S.Investigate:
        if (this.canSeePlayer) { this.set(S.Chase); break; }
        if (this.arrived()) { this.idleT = (this.idleT || 0) + dt; if (this.idleT > 2.5) { this.idleT = 0; this.set(S.Search); } }
        else if (this.stateTime > 30) this.set(S.Wander);
        break;
      case S.Chase: this.updateChase(dt); break;
      case S.Search:
        if (this.canSeePlayer) { this.set(S.Chase); break; }
        this.lostT += dt;
        if (this.arrived()) {
          const p = this.nav.randomFreeNear(this.lastKnown, 7);
          if (p) this.go(p);
        }
        if (this.lostT > 14 + this.anger * 3) this.set(S.Wander);
        break;
      case S.DragOut: {
        const cur = this.game?.currentHide;
        if (!this.sawHide || cur !== this.sawHide || !pl.hidden) { this.sawHide = null; this.set(S.Search); break; }
        this.repathT -= dt;
        if (this.repathT <= 0) { this.repathT = 0.5; this.go(this.sawHide.exitPoint); }
        if (this.pos.distanceTo(this.sawHide.exitPoint) < 1.3) this.kill();
        break;
      }
      default: break;
    }

    this.move(dt);
    this.sounds(dt);
    this.anim.update(dt);
  }

  updateChase(dt) {
    const pl = G.player;
    if (pl.hidden) {
      if (this.sawHide && this.game?.currentHide === this.sawHide) { this.set(S.DragOut); return; }
      this.set(S.Search); return;
    }
    this.repathT -= dt;
    if (this.repathT <= 0) {
      this.repathT = 0.25;
      const target = this.canSeePlayer ? pl.pos : this.lastKnown;
      if (this.canSeePlayer && this.nav.clear(this.pos, target)) { this.path = [V(target.x, 0, target.z)]; }
      else this.go(target);
    }
    if (this.canSeePlayer && this.distanceToPlayer < this.killDistance) { this.kill(); return; }
    if (this.time - this.lastSeen > 4 + this.anger) this.set(S.Search);
  }

  kill() {
    if (this.state === S.Kill) return;
    this.set(S.Kill);
    this.speed = 0;
    this.faceTowards(G.player.pos, 1);
    this.screamT = this.time;
    this.game?.playerCaught(this);
  }

  faceTowards(p, k) {
    const d = V(p.x - this.pos.x, 0, p.z - this.pos.z);
    if (d.lengthSq() < 0.01) return;
    const want = Math.atan2(d.x, d.z);
    let diff = want - this.root.rotation.y; diff = Math.atan2(Math.sin(diff), Math.cos(diff));
    this.root.rotation.y += diff * clamp(k, 0, 1);
  }

  move(dt) {
    const stopped = this.state === S.Dormant || this.state === S.Frozen || this.state === S.Kill;
    let want = stopped || this.arrived() ? 0 : this.targetSpeed;
    const yaw0 = this.root.rotation.y;
    if (this.path && this.path.length) {
      const tgt = this.path[0];
      const d = V(tgt.x - this.pos.x, 0, tgt.z - this.pos.z);
      const dist = d.length();
      if (dist < 0.35) { this.path.shift(); if (!this.path.length) this.path = null; }
      else {
        this.faceTowards(tgt, dt * (this.state === S.Chase ? 4.5 : 7));
        // slow down for sharp turns
        const ang = d.normalize().angleTo(this.forward);
        want *= clamp(1.2 - ang / 1.4, 0.2, 1);
        if (this.path.length === 1 && dist < 1) want *= Math.max(0.3, dist);
      }
    }
    if (this.state === S.Chase && G.player && this.canSeePlayer) this.faceTowards(G.player.pos, dt * 5);
    // he's heavy: any steering left or right bleeds his speed, and he takes a while to build it back up
    const dYaw = Math.atan2(Math.sin(this.root.rotation.y - yaw0), Math.cos(this.root.rotation.y - yaw0));
    this.turnRate = lerp(this.turnRate || 0, Math.abs(dYaw) / Math.max(dt, 1e-4), Math.min(1, dt * 10));
    if (want > this.walkSpeed * 1.6) want *= clamp(1.08 - this.turnRate * 0.4, 0.45, 1);
    this.speed = moveTowards(this.speed, want, dt * (want < this.speed ? 8 : this.state === S.Chase ? 2.2 : 4));
    const p = this.pos;
    p.addScaledVector(this.forward, this.speed * dt);
    Colliders.resolve(p, 0.3, 0, 1.9);
    p.y = 0;
  }

  // -------------------------------------------------------------- audio
  scream() {
    this.screamT = this.time;
    Audio.play3D(Synth.scream(), this.faceTarget, { vol: 1, min: 2.5, max: 45, pitch: rand(0.92, 1.05) });
    Audio.play2D(Synth.stinger(), 0.5);
    G.player?.shake(0.15, 0.4);
  }
  howl(forced) {
    this.nextHowl = this.time + rand(9, 15) / (1 + this.anger * 0.2);
    const buf = Synth.howl();
    if (!buf) return;
    const pitch = rand(0.9, 1.05);
    // the real howl comes from him, so you can tell which way he is...
    Audio.play3D(buf, this.faceTarget, { vol: 1.6, min: 14, max: 260, pitch, echo: true, reverb: 0.5 });
    // ...and the whole house carries it, so walls and distance never swallow it
    const layer = clamp(0.75 - this.distanceToPlayer / 70, 0.35, 0.6);
    setTimeout(() => { if (this.state !== S.Frozen) Audio.play2D(buf, layer, pitch, { echo: true, reverb: 0.7 }); }, 70);
    Audio.duckMusic(0.4, buf.duration / pitch);
    if (forced) G.player?.shake(0.05, 1.5);
  }
  // his voice: whispered taunts while he hunts for you
  taunt(ids, delay = 0) {
    const clip = Audio.clip('vo/' + ids[(Math.random() * ids.length) | 0]);
    if (!clip) return;
    this.nextTaunt = this.time + rand(10, 18);
    setTimeout(() => { if (this.state !== S.Frozen) Audio.play3D(clip, this.faceTarget, { vol: 1, min: 2, max: 28, reverb: 0.25 }); }, delay * 1000);
  }
  sounds(dt) {
    const st = this.state;
    if ((st === S.Search || st === S.Investigate) && this.distanceToPlayer < 22 && this.time > (this.nextTaunt || 0)) this.taunt(['t_hear', 't_where', 't_comeout']);
    if (st !== S.Frozen && st !== S.Kill && this.time > this.nextHowl && this.time - this.screamT > 3) this.howl(false);
    if (!this.breath && Audio.ready) this.breath = Audio.loop(Synth.breath(), { pos: this.faceTarget, vol: 0.5, min: 1.2, max: 11 });
    if (this.breath) {
      this.breath.setPos(this.faceTarget);
      this.breath.setVolume(st === S.Dormant ? 0.35 : this.aggressive ? 1 : 0.75, 0.5);
      this.breath.setRate(this.aggressive ? 1.12 : 0.95);
    }
    const p = this.pos;
    this.stepDist += Math.hypot(p.x - this.lastPos.x, p.z - this.lastPos.z);
    this.lastPos.copy(p);
    const stride = this.aggressive ? 1.15 : 0.75;
    if (this.stepDist > stride) {
      this.stepDist = 0;
      Audio.play3D(Synth.heavyStep(), p, { vol: this.aggressive ? 1 : 0.75, min: 2, max: 28, pitch: rand(0.85, 1.05) });
      if (this.distanceToPlayer < 8) G.player?.shake(0.02 * (8 - this.distanceToPlayer) / 8, 0.15);
    }
    if (this.distanceToPlayer < 7 && this.time > this.nextFlicker) {
      this.nextFlicker = this.time + rand(1.5, 4) * (this.distanceToPlayer / 7 + 0.3);
      G.player?.flashlight.doFlicker(rand(0.15, 0.5));
    }
  }
}

// ------------------------------------------------------------------ procedural animation
// Rig frame in three.js: x = character's LEFT, y = up, z = forward (right-handed).
// E() takes angles in the Unity convention (x pitch-forward, y = turn to the character's right, z = roll)
// so the numbers match the Unity TakasAnimator; y and z are mirrored for the right-handed frame.
const _e = new THREE.Euler(), _q = new THREE.Quaternion();
function E(x, y, z) { return new THREE.Quaternion().setFromEuler(_e.set(deg(x), deg(-y), deg(-z), 'YXZ')); }

export class TakasAnimator {
  constructor(ai, model) {
    this.ai = ai; this.model = model;
    this.bones = {};
    const names = ['Hips', 'Spine', 'Chest', 'Neck', 'Head', 'Shoulder.L', 'UpperArm.L', 'ForeArm.L', 'Hand.L', 'Thigh.L', 'Shin.L', 'Foot.L',
      'Shoulder.R', 'UpperArm.R', 'ForeArm.R', 'Hand.R', 'Thigh.R', 'Shin.R', 'Foot.R'];
    const all = [];
    model.traverse((o) => { if (o.isBone || o.type === 'Bone' || o.type === 'Object3D') all.push(o); });
    for (const n of names) {
      const alts = [n, n.replace('.', '_'), n.replace('.', '')];
      const b = all.find((o) => alts.includes(o.name)) || all.find((o) => o.isBone && alts.some((a) => o.name.endsWith(a)));
      if (b) this.bones[n] = { t: b };
    }
    this.ok = ['Hips', 'Head', 'UpperArm.L', 'UpperArm.R'].every((n) => this.bones[n]);
    if (!this.ok) { console.warn('TakasAnimator: rig bones not found', Object.keys(this.bones)); return; }

    model.updateMatrixWorld(true);
    const P = (n) => model.worldToLocal(this.bones[n].t.getWorldPosition(V(0, 0, 0)));
    const up = P('Head').sub(P('Hips')).normalize();
    let left = P('UpperArm.L').sub(P('UpperArm.R'));
    left.addScaledVector(up, -left.dot(up)).normalize();
    const fwd = V(0, 0, 0).crossVectors(left, up);
    // auto-face: make the model look down the parent's +Z
    const fwdParent = fwd.clone().applyQuaternion(model.quaternion); fwdParent.y = 0;
    if (fwdParent.lengthSq() > 1e-3) {
      const q = new THREE.Quaternion().setFromUnitVectors(fwdParent.normalize(), V(0, 0, 1));
      model.quaternion.premultiply(q);
      model.updateMatrixWorld(true);
    }
    this.rig = new THREE.Quaternion().setFromRotationMatrix(new THREE.Matrix4().makeBasis(left, up, fwd));
    this.rigInv = this.rig.clone().invert();
    const modelWQ = model.getWorldQuaternion(new THREE.Quaternion()), modelInv = modelWQ.clone().invert();
    for (const b of Object.values(this.bones)) {
      b.restLocal = b.t.quaternion.clone();
      b.restRel = modelInv.clone().multiply(b.t.getWorldQuaternion(new THREE.Quaternion()));
      b.restRelInv = b.restRel.clone().invert();
      b.restLocalPos = b.t.position.clone();
    }
    this.hipsRestModel = P('Hips');
    this.up = up;
    this.hangL = this.armHang('UpperArm.L', 'ForeArm.L', up);
    this.hangR = this.armHang('UpperArm.R', 'ForeArm.R', up);
    this.phase = 0; this.run = 0; this.twitchT = 0; this.aggro = 0; this.screamBlend = 0; this.breathT = 0;
    this.twitch = new THREE.Quaternion(); this.twitchTarget = new THREE.Quaternion();
    this.lastPos = ai.pos.clone(); this.speedS = 0;
  }

  armHang(upper, fore, up) {
    if (!this.bones[fore]) return new THREE.Quaternion();
    const m = this.model;
    const d = m.worldToLocal(this.bones[fore].t.getWorldPosition(V(0, 0, 0))).sub(m.worldToLocal(this.bones[upper].t.getWorldPosition(V(0, 0, 0)))).normalize();
    const full = new THREE.Quaternion().setFromUnitVectors(d, up.clone().negate());
    const hang = new THREE.Quaternion().slerp(full, 0.72);
    return this.rigInv.clone().multiply(hang).multiply(this.rig);
  }

  rot(n, rRig) {
    const b = this.bones[n];
    if (!b) return;
    const rModel = this.rig.clone().multiply(rRig).multiply(this.rigInv);
    b.t.quaternion.copy(b.restLocal).multiply(b.restRelInv.clone().multiply(rModel).multiply(b.restRel));
  }

  update(dt) {
    if (!this.ok) return;
    dt = Math.max(dt, 1e-4);
    const ai = this.ai;
    const v = Math.hypot(ai.pos.x - this.lastPos.x, ai.pos.z - this.lastPos.z) / dt;
    this.lastPos.copy(ai.pos);
    this.speedS = lerp(this.speedS, v, Math.min(1, dt * 6));
    const speed = this.speedS;
    const aggressive = ai.aggressive, dormant = ai.state === S.Dormant;
    this.aggro = moveTowards(this.aggro, aggressive ? 1 : 0, dt * 2.5);
    const screamAge = ai.time - ai.screamT;
    const st = screamAge < 1.4 ? 1 : 0;
    this.screamBlend = moveTowards(this.screamBlend, st, dt * (st > 0 ? 7 : 2));
    const move = clamp(speed / 1.2, 0, 1);
    this.run = moveTowards(this.run, clamp((speed - 1.8) / 1.8, 0, 1), dt * 2);
    this.phase += speed / 1.25 * dt * Math.PI * 2;
    this.breathT += dt * lerp(1.4, 3.2, Math.max(this.aggro, this.run));
    const s = Math.sin(this.phase), c = Math.cos(this.phase);
    const breath = Math.sin(this.breathT * Math.PI);
    const sb = this.screamBlend, run = this.run, aggro = this.aggro;

    // head twitches
    this.twitchT -= dt;
    if (this.twitchT <= 0) {
      this.twitchT = rand(0.25, dormant ? 3 : 1.6);
      const big = Math.random() < 0.3;
      this.twitchTarget = E(rand(-10, 15), rand(-25, 25), rand(-18, 18) * (big ? 2 : 0.6));
    }
    this.twitch.slerp(this.twitchTarget, Math.min(1, dt * 18));

    this.ai.root.updateMatrixWorld(true);
    const m = this.model;
    // hips
    const hips = this.bones.Hips;
    {
      const bob = (-Math.abs(s) * 0.045 + 0.02) * move * (1 + run * 0.6);
      const drop = dormant ? -0.25 : -0.03 * aggro;
      const offRig = V(-s * 0.03 * move, bob + drop, 0);   // x = left in this frame
      const tModel = this.hipsRestModel.clone().add(offRig.applyQuaternion(this.rig));
      const world = m.localToWorld(tModel);
      hips.t.parent.updateMatrixWorld(true);
      hips.t.position.copy(hips.t.parent.worldToLocal(world));
      this.rot('Hips', E(0, s * 9 * move, -s * 6 * move));
    }
    const hunch = dormant ? 45 : lerp(14, 28, Math.max(run, aggro));
    const spineScream = -18 * sb;
    this.rot('Spine', E(hunch * 0.45 + spineScream * 0.4 + breath * 1.5, -s * 6 * move, s * 3 * move));
    this.rot('Chest', E(hunch * 0.4 + spineScream * 0.6 + breath * 2.5, -s * 7 * move, 0));
    this.rot('Neck', E(-hunch * 0.45 + 6 * sb, 0, 0));

    // head: look at the camera when close
    let headLook = new THREE.Quaternion();
    if (ai.distanceToPlayer < 12 && G.camera) {
      const cam = G.camera.getWorldPosition(V(0, 0, 0));
      const head = this.bones.Head.t.getWorldPosition(V(0, 0, 0));
      const toCam = m.worldToLocal(cam).sub(m.worldToLocal(head));
      const r = toCam.applyQuaternion(this.rigInv);
      const yawU = clamp(THREE.MathUtils.radToDeg(Math.atan2(-r.x, r.z)), -60, 60);
      const pitch = clamp(-THREE.MathUtils.radToDeg(Math.atan2(r.y, Math.hypot(r.x, r.z))), -30, 30);
      if (r.z > -0.2) headLook = E(pitch, yawU, 0);
    }
    const headTwitch = this.twitch.clone().slerp(new THREE.Quaternion(), sb * 0.8);
    this.rot('Head', headLook.multiply(headTwitch).multiply(E(-hunch * 0.35 - 25 * sb, 0, 0)));

    // arms
    const reach = Math.max(aggro * lerp(0.6, 1, run), sb);
    const swingR = s * lerp(22, 35, run) * move, swingL = -s * 10 * move;
    this.rot('Shoulder.R', E(0, 0, breath * 2 + 8 * sb));
    this.rot('Shoulder.L', E(0, 0, -(breath * 2 + 8 * sb)));
    this.rot('UpperArm.R', E(swingR, 0, 0).slerp(E(-75 * reach, 0, 0), reach).multiply(this.hangR));
    this.rot('UpperArm.L', E(swingL, 0, 4).slerp(E(-55 * reach, 0, 0), reach * 0.8).multiply(this.hangL));
    const elbowR = -lerp(15, 55, run) - 10 * Math.max(0, -s) * move;
    this.rot('ForeArm.R', E(elbowR * (1 - reach * 0.6), 0, 0));
    this.rot('ForeArm.L', E(-6 - 4 * c * move, 0, 0));
    const claw = 15 + 25 * Math.max(reach, sb) + Math.sin(ai.time * 7) * 4 * aggro;
    this.rot('Hand.R', E(-claw * 0.5, 0, 0));
    this.rot('Hand.L', E(-claw * 0.3 + 10 * s * move, 0, 0));

    // legs (left one limps)
    const thighAmp = lerp(24, 38, run) * move, kneeAmp = lerp(35, 65, run) * move;
    const crouch = dormant ? 1 : 0.15 * aggro;
    this.leg('L', s, c, thighAmp * 0.85, kneeAmp, crouch);
    this.leg('R', -s, -c, thighAmp, kneeAmp, crouch);
  }

  leg(side, s, c, thighAmp, kneeAmp, crouch) {
    const thigh = -s * thighAmp - crouch * 55 - 6;
    const knee = Math.max(0, c) * kneeAmp + crouch * 95 + 8;
    this.rot('Thigh.' + side, E(thigh, 0, 0));
    this.rot('Shin.' + side, E(knee, 0, 0));
    this.rot('Foot.' + side, E(-knee * 0.35 - thigh * 0.25, 0, 0));
  }
}
