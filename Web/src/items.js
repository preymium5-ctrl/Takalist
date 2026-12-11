// Interactive props: gas cans, batteries, the main key, generators, hiding cabinets, the main exit door,
// the newspaper board / entrance door (intro), powered ceiling lamps and flickering candles.
import * as THREE from 'three';
import { Audio, Synth } from './audio.js';
import { HUD } from './hud.js';
import { G, Colliders, Interactables, Noise, rand, lerp, moveTowards, smoothstep } from './world.js';
import { spawn, mat, model, fit, worldBox } from './assets.js';

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const deg = THREE.MathUtils.degToRad;

// ------------------------------------------------------------------ simple pickups
export function makeGasCan(parent, pos, game) {
  const obj = spawn('metal_jerrycan', parent, pos, rand(0, 360), 0.48);
  const it = Interactables.add({
    obj,
    prompt: (p) => (p.gasCarried >= p.maxGas ? 'Your hands are full (2 cans). Pour them into a generator first.' : '[E] Take gasoline'),
    canInteract: (p) => p.gasCarried < p.maxGas,
    interact(p) {
      if (p.gasCarried >= p.maxGas) return;
      p.gasCarried++;
      Audio.play3D(Synth.pickup(), obj.position, { vol: 0.6, max: 12, pitch: 0.7 });
      Noise.emit(obj.position.clone(), 4);
      it.setActive(false);
      game?.onGasPicked();
    },
  });
  Interactables.refreshBox(it, 0.15);
  it.setActive = (a) => { it.active = a; obj.visible = a; };
  return it;
}

export function makeBattery(parent, pos) {
  const g = new THREE.Group();
  const cell = new THREE.Mesh(new THREE.CylinderGeometry(0.017, 0.017, 0.06, 16), mat('Battery'));
  cell.rotation.z = Math.PI / 2; cell.position.y = 0.017; cell.castShadow = true;
  const cap = new THREE.Mesh(new THREE.CylinderGeometry(0.008, 0.008, 0.008, 10), mat('Key_Brass'));
  cap.rotation.z = Math.PI / 2; cap.position.set(0.034, 0.017, 0);
  g.add(cell, cap);
  g.position.copy(pos); g.rotation.y = rand(0, Math.PI * 2);
  parent.add(g);
  const it = Interactables.add({
    obj: g,
    prompt: () => '[E] Take battery',
    interact(p) {
      p.flashlight.addBattery(0.5);
      Audio.play3D(Synth.pickup(), g.position, { vol: 0.5, max: 8, pitch: 1.4 });
      HUD.subtitle('A battery. The flashlight will last a bit longer.', 3);
      it.setActive(false);
    },
  });
  it.box = new THREE.Box3().setFromCenterAndSize(pos.clone().add(V(0, 0.08, 0)), V(0.3, 0.22, 0.3));
  it.setActive = (a) => { it.active = a; g.visible = a; };
  return it;
}

export function makeKey(parent, pos, roomName, game, lights) {
  const obj = spawn('MainKey', parent, pos.clone().add(V(0, 0.02, 0)), rand(0, 360), 0.12, false, 'Key_Brass');
  const glint = lights.add({ pos: pos.clone().add(V(0, 0.25, 0)), color: 0xffcc73, intensity: 0, distance: 1.6 });
  const base = obj.position.clone();
  let t = 0;
  const it = Interactables.add({
    obj, roomName,
    prompt: () => '[E] Take the MAIN KEY',
    interact(p) {
      p.hasKey = true;
      Audio.play3D(Synth.keyJingle(), obj.position, { vol: 0.8, max: 10 });
      it.setActive(false);
      game?.onKeyPicked();
    },
    update(dt) {
      if (!it.active) return;
      t += dt;
      obj.position.y = base.y + Math.sin(t * 2) * 0.015;
      obj.rotation.y += deg(25) * dt;
    },
  });
  Interactables.refreshBox(it, 0.2);
  it.setActive = (a) => { it.active = a; obj.visible = a; glint.intensity = a ? 0.35 : 0; };
  it.setActive(false);
  return it;
}

// ------------------------------------------------------------------ lamps
export class PoweredLight {
  constructor(lights, pos, intensity, distance, bulbMesh) {
    this.v = lights.add({ pos, color: 0xffb86b, intensity: 0, distance });
    this.max = intensity; this.k = 0; this.flick = 0; this.powered = false;
    this.bulb = bulbMesh;
    if (bulbMesh) { bulbMesh.material = mat('Bulb').clone(); }
  }
  setPowered(p) { this.powered = p; if (p) this.flick = rand(0.4, 1.4); }
  update(dt) {
    let target = this.powered ? 1 : 0;
    if (this.powered) {
      if (this.flick > 0) { this.flick -= dt; target = Math.random() < 0.5 ? 0.05 : 1; }
      else if (Math.random() < 0.02 * dt * 60) this.flick = rand(0.05, 0.25);
    }
    this.k = lerp(this.k, target, Math.min(1, dt * 20));
    this.v.intensity = this.max * this.k;
    if (this.bulb) this.bulb.material.emissiveIntensity = 40 * this.k;
  }
}

export class FlickerLight {
  constructor(lights, pos, color, intensity, distance, amount = 0.3) {
    this.v = lights.add({ pos, color, intensity, distance });
    this.base = intensity; this.amount = amount; this.t = Math.random() * 100;
  }
  update(dt) {
    this.t += dt;
    const n = Math.sin(this.t * 13.1) * 0.5 + Math.sin(this.t * 7.3 + 1.7) * 0.3 + (Math.random() - 0.5) * 0.4;
    this.v.intensity = this.base * (1 - this.amount * 0.5 + n * this.amount * 0.5);
  }
}

// ------------------------------------------------------------------ generator
export class Generator {
  constructor(parent, label, pos, yaw, lights, game) {
    this.label = label; this.fuel = 0; this.fuelNeeded = 2; this.running = false; this.lights = [];
    this.game = game;
    this.obj = spawn('portable_generator', parent, pos, yaw, 0.7);
    this.col = Colliders.addObject(this.obj, this);
    const b = worldBox(this.obj);
    const c = b.getCenter(V(0, 0, 0));
    this.pos = c.clone();
    this.status = lights.add({ pos: V(c.x, b.max.y + 0.08, c.z), color: 0xff2610, intensity: 0.15, distance: 1.6 });
    this.lampMat = mat('Lamp_Red').clone();
    const lamp = new THREE.Mesh(new THREE.SphereGeometry(0.02, 12, 8), this.lampMat);
    lamp.position.set(c.x, b.max.y + 0.03, c.z);
    parent.add(lamp);
    this.loopSnd = null; this.pourSnd = null; this.rampT = -1;
    const self = this;
    this.it = Interactables.add({
      obj: this.obj,
      prompt(p) {
        if (self.running) return `${self.label} is running`;
        if (self.fuel >= self.fuelNeeded) return '[Hold E] Pull the starter cord';
        if (p.gasCarried > 0) return `[Hold E] Pour gasoline  (${self.fuel}/${self.fuelNeeded})`;
        return `${self.label}: needs gasoline (${self.fuel}/${self.fuelNeeded})`;
      },
      canInteract: (p) => !self.running && (self.fuel >= self.fuelNeeded || p.gasCarried > 0),
      holdTime: () => (self.fuel >= self.fuelNeeded ? 1.6 : 2.6),
      onHoldTick() {
        if (self.fuel < self.fuelNeeded && !self.pourSnd) {
          self.pourSnd = Audio.play3D(Synth.pour(), self.pos.clone().add(V(0, 0.4, 0)), { vol: 0.7, max: 10 });
          if (self.pourSnd) self.pourSnd.src.onended = () => { self.pourSnd = null; };
        }
      },
      onHoldCancel() { if (self.pourSnd) { try { self.pourSnd.src.stop(); } catch (e) { /* */ } self.pourSnd = null; } },
      interact(p) {
        if (self.running) return;
        if (self.fuel < self.fuelNeeded) {
          if (p.gasCarried <= 0) return;
          p.gasCarried--; self.fuel++;
          Noise.emit(self.pos.clone(), 6);
          self.game?.onGeneratorFueled(self);
          return;
        }
        self.start();
      },
    });
    Interactables.refreshBox(this.it, 0.1);
  }
  start() {
    this.running = true;
    Audio.play3D(Synth.generatorStart(), this.pos, { vol: 1, min: 3, max: 60 });
    this.loopSnd = Audio.loop(Synth.generatorLoop(), { pos: this.pos, vol: 0, min: 2.5, max: 45 });
    this.rampT = 0;
    for (const l of this.lights) l.setPowered(true);
    this.status.color.setRGB(0.3, 1, 0.3);
    this.lampMat.emissive.setRGB(0.3, 1, 0.3);
    this.game?.onGeneratorStarted(this);
  }
  update(dt) {
    if (!this.running) return;
    if (this.rampT >= 0) {
      this.rampT += dt;
      const v = smoothstep(1.3, 2.8, this.rampT) * 0.9;
      this.loopSnd?.setVolume(v);
      if (this.rampT > 3) this.rampT = -1;
    }
    if (Math.random() < dt * 0.25) Noise.emit(this.pos.clone(), 22); // keeps attracting him while it runs
  }
}

// ------------------------------------------------------------------ hiding cabinet
export function makeHidingSpot(parent, x, z, yaw, game) {
  const obj = spawn('GothicCabinet_01', parent, V(x, 0, z), yaw, 1.95);
  Colliders.addObject(obj, null);
  const f = V(Math.sin(deg(yaw)), 0, Math.cos(deg(yaw)));
  const spot = {
    viewPoint: V(x, 1.58, z).addScaledVector(f, 0.05),
    exitPoint: V(x, 0.05, z).addScaledVector(f, 0.95),
    yaw, obj,
  };
  spot.it = Interactables.add({
    obj,
    prompt: (p) => (p.hidden ? '[E] Leave hiding spot' : '[E] Hide'),
    interact(p) {
      if (p.hidden) {
        p.unhide(spot.exitPoint);
        p.hidingSpot = null; game.currentHide = null;
        Audio.play3D(Synth.creak(), obj.position, { vol: 0.4, max: 10, pitch: 1.3 });
        Noise.emit(obj.position.clone(), 4);
        return;
      }
      const t = G.takas;
      if (t && t.canSeePlayer && t.distanceToPlayer < 14) t.sawPlayerHide(spot);
      game.currentHide = spot; p.hidingSpot = spot.it;
      p.flashlight.forceOff();
      p.hide(spot.viewPoint, yaw);
      Audio.play3D(Synth.creak(), obj.position, { vol: 0.4, max: 10, pitch: 1.1 });
    },
  });
  Interactables.refreshBox(spot.it, 0.05);
  return spot;
}

// ------------------------------------------------------------------ main exit door (mansion)
export class ExitDoor {
  constructor(parent, lights, game) {
    this.game = game; this.powered = false; this.opening = false; this.openT = 0;
    const root = new THREE.Group(); parent.add(root);
    this.left = new THREE.Group(); this.left.position.set(22.5, 0, 0);
    this.right = new THREE.Group(); this.right.position.set(25.5, 0, 0);
    root.add(this.left, this.right);
    const leaf = (grp, cx) => {
      const m = new THREE.Mesh(new THREE.BoxGeometry(1.48, 2.88, 0.1), mat('Man_Door'));
      m.position.set(cx - grp.position.x, 1.45, 0); m.castShadow = m.receiveShadow = true; grp.add(m);
      for (const y of [0.5, 1.45, 2.4]) {
        const b = new THREE.Mesh(new THREE.BoxGeometry(1.4, 0.08, 0.02), mat('Man_Iron'));
        b.position.set(cx - grp.position.x, y, 0.06); grp.add(b);
      }
    };
    leaf(this.left, 23.25); leaf(this.right, 24.75);
    const panel = new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.2, 0.08), mat('Int_Metal'));
    panel.position.set(24, 3.02, 0.12); root.add(panel);
    this.lampMat = mat('Lamp_Red').clone();
    const lamp = new THREE.Mesh(new THREE.SphereGeometry(0.03, 12, 8), this.lampMat);
    lamp.position.set(24, 3.02, 0.17); root.add(lamp);
    this.indicator = lights.add({ pos: V(24, 3.0, 0.35), color: 0x400505, intensity: 0.05, distance: 3 });
    this.col = Colliders.add(V(22.5, 0, -0.15), V(25.5, 2.9, 0.15), this);
    this.hum = null;
    const self = this;
    this.it = Interactables.add({
      obj: root,
      prompt(p) {
        if (self.opening) return null;
        if (!self.powered) return 'MAIN DOOR - sealed. The lock panel has no power.';
        if (!p.hasKey) return 'MAIN DOOR - locked. You need the main key.';
        return '[Hold E] Unlock the main door and ESCAPE';
      },
      canInteract: (p) => self.powered && p.hasKey && !self.opening,
      holdTime: () => 2.2,
      interact(p) {
        if (!(self.powered && p.hasKey && !self.opening)) {
          Audio.play3D(Synth.unlock(), V(24, 1.4, 0.2), { vol: 0.3, max: 6, pitch: 0.6 });
          return;
        }
        self.opening = true;
        Audio.play3D(Synth.unlock(), V(24, 1.4, 0.2), { vol: 1, max: 15 });
        self.indicator.color.setRGB(0.3, 1, 0.3); self.lampMat.emissive.setRGB(0.3, 1, 0.3);
        self.hum?.stop();
        Colliders.remove(self.col);
        self.game?.onEscape();
      },
    });
    this.it.box = new THREE.Box3(V(22.5, 0, -0.3), V(25.5, 2.9, 0.4));
    this.pos = V(24, 1.5, 0);
  }
  setPowered(p) {
    this.powered = p;
    if (p) {
      Audio.play3D(Synth.powerUp(), this.pos, { vol: 0.9, min: 2, max: 30 });
      this.hum = Audio.loop(Synth.hum(), { pos: this.pos, vol: 0.3, min: 1, max: 8 });
      this.indicator.color.setRGB(1, 0.55, 0.1); this.indicator.intensity = 1.2;
      this.lampMat.emissive.setRGB(1, 0.55, 0.1);
    }
  }
  update(dt) {
    if (!this.opening) return;
    this.openT = moveTowards(this.openT, 1, dt * 0.35);
    const a = smoothstep(0, 1, this.openT) * deg(95);
    // leaves swing outward (toward -z)
    this.left.rotation.y = a; this.right.rotation.y = -a;
  }
}

export { V, deg, model, fit };
