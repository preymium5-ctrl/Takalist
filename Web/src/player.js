// First-person player (walk / sprint / crouch / stamina / hiding), flashlight and interaction.
import * as THREE from 'three';
import { Input } from './input.js';
import { HUD } from './hud.js';
import { Audio, Synth } from './audio.js';
import { G, Colliders, Interactables, Noise, clamp, lerp, rand } from './world.js';
import { spawn, quality } from './assets.js';

const UP = new THREE.Vector3(0, 1, 0);

export class Player {
  constructor(scene, camera) {
    this.walkSpeed = 2.6; this.sprintSpeed = 5; this.crouchSpeed = 1.3;
    this.standHeight = 1.75; this.crouchHeight = 1.05; this.eye = 0.12; this.radius = 0.3;
    this.maxStamina = 6; this.stamina = 6; this.exhausted = 0;
    this.outdoors = false;
    this.controlEnabled = true;
    this.hidden = false; this.crouching = false; this.sprinting = false;
    this.yaw = 0; this.pitch = 0; this.vy = 0; this.height = this.standHeight;
    this.bobT = 0; this.stepDist = 0; this.stepVar = 0; this.shakeAmt = 0; this.shakeT = 0;
    this.speed = 0; this.lookTarget = null;
    this.gasCarried = 0; this.maxGas = 2; this.hasKey = false;
    this.root = new THREE.Object3D();
    this.head = new THREE.Object3D();
    this.root.add(this.head);
    this.head.add(camera);
    camera.position.set(0, 0, 0);
    camera.rotation.set(0, 0, 0);
    scene.add(this.root);
    this.camera = camera;
    this.current = null; this.hold = 0;
    this.breath = null;
    this.flashlight = new Flashlight(this, camera);
  }

  get pos() { return this.root.position; }
  get stamina01() { return this.stamina / this.maxStamina; }
  get speed01() { return this.speed / this.sprintSpeed; }
  get eyePos() { return this.camera.getWorldPosition(new THREE.Vector3()); }

  setControl(on) { this.controlEnabled = on; }
  lookAt(target) { this.lookTarget = target; }   // Object3D or Vector3, or null
  shake(a, t) { this.shakeAmt = Math.max(this.shakeAmt, a); this.shakeT = Math.max(this.shakeT, t); }

  teleport(pos, yawDeg) {
    this.root.position.copy(pos);
    this.yaw = THREE.MathUtils.degToRad(yawDeg); this.pitch = 0; this.vy = 0;
  }
  hide(viewPos, yawDeg) {
    this.hiddenReturn = this.root.position.clone();
    this.hidden = true;
    this.root.position.set(viewPos.x, viewPos.y - (this.standHeight - this.eye), viewPos.z);
    this.yaw = THREE.MathUtils.degToRad(yawDeg); this.pitch = 0;
  }
  unhide(exitPos) {
    this.root.position.copy(exitPos);
    this.hidden = false;
  }

  update(dt) {
    const block = HUD.blockGameplay;
    if (this.lookTarget) {
      const tp = this.lookTarget.isObject3D ? this.lookTarget.getWorldPosition(new THREE.Vector3()) : this.lookTarget;
      const d = tp.clone().sub(this.head.getWorldPosition(new THREE.Vector3()));
      const ty = Math.atan2(d.x, d.z), tpitch = Math.atan2(d.y, Math.hypot(d.x, d.z));
      let dy = ty - this.yaw; dy = Math.atan2(Math.sin(dy), Math.cos(dy));
      this.yaw += dy * Math.min(1, dt * 10);
      this.pitch = lerp(this.pitch, tpitch, Math.min(1, dt * 10));
    } else if (this.controlEnabled && !block) {
      const l = Input.look();
      this.yaw -= THREE.MathUtils.degToRad(l.x);
      this.pitch = clamp(this.pitch - THREE.MathUtils.degToRad(l.y), -1.43, 1.43);
    }
    this.root.rotation.set(0, this.yaw + Math.PI, 0);   // yaw 0 = facing +Z (same as Unity)

    // ---------------- movement
    let mv = { x: 0, y: 0 };
    if (!this.hidden) {
      mv = this.controlEnabled && !block ? Input.move() : { x: 0, y: 0 };
      this.crouching = this.controlEnabled && !block && Input.crouch();
      const wantSprint = this.controlEnabled && !block && Input.sprint() && mv.y > 0.1 && !this.crouching && this.exhausted <= 0;
      this.sprinting = wantSprint && this.stamina > 0;
      if (this.sprinting) { this.stamina -= dt; if (this.stamina <= 0) { this.stamina = 0; this.exhausted = 2.5; } }
      else { this.exhausted -= dt; this.stamina = Math.min(this.maxStamina, this.stamina + 0.9 * dt * (Math.hypot(mv.x, mv.y) < 0.1 ? 1.6 : 1)); }

      const spd = this.crouching ? this.crouchSpeed : this.sprinting ? this.sprintSpeed : this.walkSpeed;
      const fwd = new THREE.Vector3(Math.sin(this.yaw), 0, Math.cos(this.yaw));
      const right = new THREE.Vector3(-Math.cos(this.yaw), 0, Math.sin(this.yaw));
      const move = fwd.multiplyScalar(mv.y * spd).addScaledVector(right, mv.x * spd);
      const before = this.root.position.clone();
      const p = this.root.position;
      p.x += move.x * dt; p.z += move.z * dt;
      Colliders.resolve(p, this.radius, p.y, this.height);
      // ground + gravity
      const g = Colliders.groundHeight(p.x, p.z, p.y, this.radius);
      if (p.y > g + 0.02) { this.vy -= 18 * dt; p.y = Math.max(g, p.y + this.vy * dt); }
      else { this.vy = 0; p.y = lerp(p.y, g, Math.min(1, dt * 18)); }
      const moved = Math.hypot(p.x - before.x, p.z - before.z);
      this.speed = moved / Math.max(dt, 1e-4);

      // crouch height (can't stand up under a table)
      let target = this.crouching ? this.crouchHeight : this.standHeight;
      if (!this.crouching && this.height < this.standHeight - 0.05) {
        const hit = Colliders.raycast(new THREE.Vector3(p.x, p.y + this.height, p.z), UP, this.standHeight - this.height + 0.05);
        if (hit) target = this.height;
      }
      this.height = lerp(this.height, target, Math.min(1, dt * 8));

      // head bob + footsteps
      // the bob is driven by distance walked, so every dip of the head lands on a footstep
      if (this.speed > 0.2) {
        const stride = this.sprinting ? 0.95 : this.crouching ? 0.55 : 0.7;
        const step0 = Math.floor(this.bobT / Math.PI);
        this.bobT += (moved / stride) * Math.PI;
        if (Math.floor(this.bobT / Math.PI) !== step0) this.footstep();
      } else this.bobT = lerp(this.bobT, Math.round(this.bobT / Math.PI) * Math.PI, dt * 5);
    }

    // camera pose
    // walking bob: the head dips on every step, sways side to side and rolls a little; stronger when running
    this.bobK = lerp(this.bobK || 0, this.hidden ? 0 : clamp(this.speed / this.walkSpeed, 0, 1.4), Math.min(1, dt * 8));
    const bobAmt = 0.035 * this.bobK * (this.crouching ? 0.6 : 1);
    const bobS = Math.sin(this.bobT), bobC = Math.sin(this.bobT * 0.5);
    let sx = 0, sy = 0;
    if (this.shakeT > 0) {
      this.shakeT -= dt;
      sx = (Math.random() - 0.5) * this.shakeAmt * 0.1; sy = (Math.random() - 0.5) * this.shakeAmt * 0.1;
      if (this.shakeT <= 0) this.shakeAmt = 0;
    }
    const eyeH = (this.hidden ? this.standHeight : this.height) - this.eye;
    this.head.position.set(bobC * bobAmt * 0.5 + sx, eyeH + (Math.abs(bobS) - 0.5) * bobAmt + sy, 0);
    this.head.rotation.set(this.pitch + sy * 0.5 - (1 - Math.abs(bobS)) * bobAmt * 0.08, 0, sx * 0.3 + bobC * bobAmt * 0.12, 'YXZ');

    // panting when out of breath
    const pant = this.hidden ? 0.1 : (1 - this.stamina01) * 0.5 + (this.exhausted > 0 ? 0.25 : 0);
    if (!this.breath && Audio.ready) this.breath = Audio.loop(Synth.panting(), { vol: 0, reverb: 0 });
    this.breath?.setVolume(pant, 0.4);

    this.flashlight.update(dt);
    this.updateInteraction(dt);
  }

  footstep() {
    this.stepVar = (this.stepVar + 1) % 4;
    const clip = this.outdoors ? Synth.snowStep(this.stepVar) : Synth.step(this.stepVar);
    const vol = this.crouching ? 0.12 : this.sprinting ? 0.55 : 0.3;
    Audio.play3D(clip, this.pos, { vol, min: 1, max: 15, pitch: rand(0.9, 1.1), reverb: this.outdoors ? 0.02 : 0.15 });
    Noise.emit(this.pos.clone(), this.crouching ? 1.5 : this.sprinting ? 13 : 5);
  }

  // ---------------------------------------------------------------- interaction (hold-to-use etc.)
  updateInteraction(dt) {
    if (HUD.blockGameplay || !this.controlEnabled) { HUD.clearPrompt(); this.cancelHold(); return; }
    let target = null;
    if (this.hidden) target = this.hidingSpot;
    else {
      const o = this.eyePos, d = new THREE.Vector3();
      this.camera.getWorldDirection(d);
      target = Interactables.pick(o, d, 2.4);
    }
    if (target !== this.current) { this.cancelHold(); this.current = target; }
    const c = this.current;
    if (!c || !c.active) { HUD.clearPrompt(); return; }
    const text = c.prompt(this);
    if (!text) { HUD.clearPrompt(); return; }
    const can = c.canInteract(this);
    const need = can ? c.holdTime(this) : 0;
    if (!can || need <= 0) {
      HUD.prompt(text);
      if (Input.interactDown()) c.interact(this);
      return;
    }
    if (Input.interactHeld()) {
      this.hold += dt;
      c.onHoldTick?.(this, this.hold / need);
      HUD.prompt(text, this.hold / need);
      if (this.hold >= need) { this.hold = 0; c.interact(this); }
    } else {
      if (this.hold > 0) c.onHoldCancel?.(this);
      this.hold = 0;
      HUD.prompt(text);
    }
  }
  cancelHold() { if (this.current && this.hold > 0) this.current.onHoldCancel?.(this); this.hold = 0; }
}

// ------------------------------------------------------------------ flashlight
export class Flashlight {
  /** shadow on/off and resolution follow the graphics setting (also called live from the menus) */
  applyQuality(q) {
    const b = this.beam, size = q === 'high' ? 2048 : 1024;
    b.castShadow = q !== 'low';
    if (b.shadow.mapSize.x !== size) {
      b.shadow.mapSize.set(size, size);
      if (b.shadow.map) { b.shadow.map.dispose(); b.shadow.map = null; }
    }
  }
  constructor(player, camera) {
    this.player = player;
    this.maxBattery = 420; this.battery = 420; this.on = true; this.flicker = 0;
    this.intensity = 28;
    const beam = new THREE.SpotLight(0xfff0d6, this.intensity, 30, THREE.MathUtils.degToRad(29), 0.45, 2);
    beam.position.set(0.2, -0.2, -0.52);   // at the lens, in front of the held model
    beam.target.position.set(0.06, -0.14, -10);
    beam.shadow.camera.near = 0.15; beam.shadow.camera.far = 30;
    beam.shadow.bias = -0.0004; beam.shadow.normalBias = 0.02;
    beam.shadow.radius = 3;
    camera.add(beam); camera.add(beam.target);
    this.beam = beam;
    this.applyQuality(quality);
    // faint fill so a wall right in your face isn't pitch black
    this.bounce = new THREE.PointLight(0xfff0d6, 0.35, 4, 2);
    this.bounce.position.set(0, 0, -1.3);
    camera.add(this.bounce);
    // fake volumetric beam (dust in the air)
    const coneGeo = new THREE.ConeGeometry(Math.tan(THREE.MathUtils.degToRad(24)) * 9, 9, 24, 1, true);
    coneGeo.translate(0, -4.5, 0); coneGeo.rotateX(-Math.PI / 2);
    const coneMat = new THREE.ShaderMaterial({
      transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide,
      uniforms: { uI: { value: 1 } },
      vertexShader: 'varying float vZ; varying vec3 vN; varying vec3 vV; void main(){ vZ = -position.z/9.0; vec4 mv = modelViewMatrix*vec4(position,1.0); vN = normalize(normalMatrix*normal); vV = normalize(-mv.xyz); gl_Position = projectionMatrix*mv; }',
      fragmentShader: 'uniform float uI; varying float vZ; varying vec3 vN; varying vec3 vV; void main(){ float edge = pow(abs(dot(vN, vV)), 2.0); float a = (1.0-vZ)*(1.0-vZ)*edge*0.035*uI; gl_FragColor = vec4(vec3(1.0,0.95,0.85)*a, 1.0); }',
    });
    this.cone = new THREE.Mesh(coneGeo, coneMat);
    this.cone.position.set(0.2, -0.2, -0.55);
    this.cone.rotation.set(THREE.MathUtils.degToRad(0.7), 0, 0);
    camera.add(this.cone);
    // the flashlight you hold
    this.vm = new THREE.Object3D();
    camera.add(this.vm);
    const m = spawn('vintage_flashlight', null, new THREE.Vector3(), 0, 0.24, false);
    const b = new THREE.Box3().setFromObject(m), s = b.getSize(new THREE.Vector3());
    if (s.x >= s.y && s.x >= s.z) m.rotation.y += Math.PI / 2;
    else if (s.y >= s.x && s.y >= s.z) m.rotation.x += Math.PI / 2;
    m.updateMatrixWorld(true);
    const c = new THREE.Box3().setFromObject(m).getCenter(new THREE.Vector3());
    m.position.sub(c);
    m.traverse((o) => { if (o.isMesh) { o.castShadow = false; o.frustumCulled = false; } });
    this.vm.add(m);
    this.vmBase = new THREE.Vector3(0.2, -0.24, -0.34);
    this.vm.position.copy(this.vmBase);
    this.sx = 0; this.sy = 0;
  }
  // lights stay in the scene (toggling their visibility would recompile every shader); only intensity changes
  setEnabled(e) {
    this.enabled = e; this.cone.visible = e; this.vm.visible = e;
    if (!e) { this.beam.intensity = 0; this.bounce.intensity = 0; }
  }
  get battery01() { return this.battery / this.maxBattery; }
  get isOn() { return this.on && this.battery > 0; }
  addBattery(f) { this.battery = Math.min(this.maxBattery, this.battery + this.maxBattery * f); }
  forceOff() { this.on = false; }
  doFlicker(s) { this.flicker = Math.max(this.flicker, s); }

  update(dt) {
    const p = this.player;
    if (this.enabled === false) return;
    if (!HUD.blockGameplay && p.controlEnabled && !p.hidden && Input.flashlightDown()) {
      this.on = !this.on;
      Audio.play2D(Synth.click(), 0.5);
    }
    if (this.on) this.battery = Math.max(0, this.battery - dt);
    let k = this.isOn ? 1 : 0;
    const low = this.battery01 < 0.15 ? (0.15 - this.battery01) / 0.15 : 0;
    if (this.isOn && (this.flicker > 0 || Math.random() < low * 0.04)) {
      this.flicker -= dt;
      k *= Math.random() < 0.35 ? Math.random() * 0.15 : 0.6 + Math.random() * 0.4;
    }
    k *= lerp(0.45, 1, clamp(this.battery01 * 4, 0, 1));
    this.beam.intensity = this.intensity * k;
    this.bounce.intensity = 0.35 * k;
    this.cone.material.uniforms.uI.value = k;
    this.cone.visible = k > 0.01 && quality !== 'low';
    // sway + bob
    const blocked = HUD.blockGameplay || !p.controlEnabled;
    const l = blocked ? { x: 0, y: 0 } : Input.look();
    this.sx = lerp(this.sx, -l.x * 0.004, Math.min(1, dt * 6));
    this.sy = lerp(this.sy, l.y * 0.004, Math.min(1, dt * 6));
    const bob = (Math.abs(Math.sin(p.bobT)) - 0.5) * 0.008 * (p.bobK || 0);
    this.vm.position.set(this.vmBase.x + this.sx, this.vmBase.y + this.sy + bob, this.vmBase.z);
    this.vm.visible = !p.hidden;
  }
}
