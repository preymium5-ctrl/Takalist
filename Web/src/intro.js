// The opening: a night drive through a snowstorm, the radio news, a howl, the car dies,
// you walk up to the mansion, read the newspaper by the door and go in.
import * as THREE from 'three';
import { Audio, Synth, Music, Voice } from './audio.js';
import { HUD } from './hud.js';
import { Input } from './input.js';
import { G, Colliders, Interactables, wait, rand, clamp, lerp, moveTowards } from './world.js';
import { model, spawn, fit, mat, MB, instanced, quality, original } from './assets.js';
import { clone as cloneSkinned } from 'three/examples/jsm/utils/SkeletonUtils.js';
import { FlickerLight } from './items.js';
import { Ambient, Snow } from './ambient.js';

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const deg = THREE.MathUtils.degToRad;
const RoadX = (z) => 9 * Math.sin(z * 0.022) * clamp((-z - 45) / 70, 0, 1);
const RoadStart = -600;
const DieDist = 28;       // the engine dies this far before the end of the drive and the car coasts to a stop   // long enough that the car is still driving when the radio story ends
const nearRoadOrYard = (x, z) =>
  (z < -28 && Math.abs(x - RoadX(z)) < 8.5) || Math.hypot(x, z + 4) < 27 || (Math.abs(x) < 9 && z > -42 && z < -8);

export class IntroLevel {
  constructor(lights, onEnterMansion) {
    this.lights = lights; this.onEnterMansion = onEnterMansion;
    this.group = new THREE.Group();
    this.updatables = [];
    this.skip = false; this.driving = false; this.paperRead = false; this.entering = false;
    this.speed = 8; this.pathIndex = 1; this.camYaw = 0; this.camPitch = 0; this.inCar = true;
  }

  build() {
    const g = this.group, scene = G.scene;
    scene.add(g);
    scene.fog = new THREE.FogExp2(0x0b0e14, 0.022);
    scene.background = new THREE.Color(0x0b0e14);
    scene.environmentIntensity = 0.05;

    // moonlight (shadows follow the player)
    const moon = new THREE.DirectionalLight(0x99adff, 0.4);
    moon.position.set(-20, 60, -30);
    moon.castShadow = true;   // the renderer's shadow switch (graphics setting) decides if it's drawn
    moon.shadow.mapSize.set(2048, 2048);
    const sc = moon.shadow.camera; sc.left = -45; sc.right = 45; sc.top = 45; sc.bottom = -45; sc.near = 1; sc.far = 160;
    moon.shadow.bias = -0.0005; moon.shadow.normalBias = 0.04;
    g.add(moon, moon.target);
    this.moon = moon;
    g.add(new THREE.HemisphereLight(0x3a4866, 0x0c0c10, 0.3));

    // ground + road
    const gr = new MB(3); gr.box(V(-280, -1, RoadStart - 80), V(280, 0, 220), true, false);
    const ground = gr.mesh('Ground_Snow'); ground.castShadow = false; g.add(ground);
    const road = new MB(5);
    const center = [];
    for (let z = RoadStart - 20; z <= -30; z += 4) center.push(V(RoadX(z), 0.03, z));
    const right = (i) => {
      const a = center[Math.max(0, i - 1)], b = center[Math.min(center.length - 1, i + 1)];
      const d = b.clone().sub(a).setY(0).normalize();
      return V(-d.z, 0, d.x).multiplyScalar(3.6);   // the vehicle's right in this right-handed world
    };
    for (let i = 0; i < center.length - 1; i++) {
      const r0 = right(i), r1 = right(i + 1);
      // winding chosen so the quad faces up
      road.quadUp(center[i].clone().add(r0), center[i + 1].clone().add(r1), center[i + 1].clone().sub(r1), center[i].clone().sub(r0));
    }
    const roadMesh = road.mesh('Road_Snow'); roadMesh.castShadow = false; g.add(roadMesh);
    roadMesh.material.side = THREE.DoubleSide;

    // mansion (front door faces the road at z = -6)
    const mansion = model('MansionExterior', 'Man_Wall');
    mansion.rotation.y = Math.PI;
    g.add(mansion);
    for (const [a, b] of [
      [[-11, 0, -6], [11, 10, 6]], [[10.5, 0, -3.5], [19.5, 7, 6.5]], [[-19.5, 0, -3.5], [-10.5, 7, 6.5]], [[-10, 0, -6], [-6, 16, -2]],
      [[-3.5, 0, -9], [3.5, 0.725, -6]],
    ]) Colliders.add(V(...a), V(...b));
    for (const x of [-3, -1.6, 1.6, 3]) Colliders.add(V(x - 0.25, 0, -8.85), V(x + 0.25, 5.8, -8.35));
    const steps = new MB(2);
    const tops = [0.55, 0.37, 0.18];
    for (let i = 0; i < 3; i++) {
      const a = V(-2.6, 0, -9.0 - 0.4 * (i + 1)), b = V(2.6, tops[i], -9.0 - 0.4 * i);
      steps.box(a, b); Colliders.add(a, b);
    }
    g.add(steps.mesh('Man_Stone'));

    // porch lamp + newspaper board
    const bulb = new THREE.Mesh(new THREE.SphereGeometry(0.06, 12, 8), mat('Candle'));
    bulb.position.set(0, 4.45, -7.6); g.add(bulb);
    this.updatables.push(new FlickerLight(this.lights, V(0, 4.3, -7.6), 0xffb366, 9, 9, 0.5));
    const board = new THREE.Mesh(new THREE.BoxGeometry(1.1, 1.4, 0.06), mat('Man_Trim'));
    board.position.set(2.45, 2.05, -6.07); board.castShadow = board.receiveShadow = true; g.add(board);
    const paper = new THREE.Mesh(new THREE.PlaneGeometry(0.66, 0.88), mat('Newspaper'));
    paper.position.set(2.45, 2.1, -6.11); paper.rotation.y = Math.PI; g.add(paper);
    const blood = new THREE.Mesh(new THREE.BoxGeometry(0.18, 0.45, 0.005), mat('Blood'));
    blood.position.set(2.6, 1.45, -6.105); blood.rotation.z = deg(-12); g.add(blood);
    const bl = this.lights.add({ type: 'spot', pos: V(2.45, 3.3, -6.8), dir: V(0, -1.2, 0.75).normalize(), color: 0xffbf80, intensity: 5, distance: 6, angle: deg(25), penumbra: 0.6 });
    this.updatables.push({ t: 0, update(dt) { this.t += dt; bl.intensity = 5 * (0.85 + Math.sin(this.t * 9) * 0.08 + Math.random() * 0.07); } });
    this.board = board;
    Interactables.refreshBox(Interactables.add({
      obj: board,
      prompt: () => '[E] Read the newspaper',
      interact: () => { HUD.showNewspaper(); this.onPaperRead(); },
    }), 0.1);
    // entrance door
    const doorIt = Interactables.add({
      obj: null,
      prompt: () => (this.entering ? null : !this.paperRead ? 'Something is pinned to the board next to the door...' : '[E] Enter the mansion'),
      canInteract: () => !this.entering && this.paperRead,
      interact: () => { if (this.paperRead) this.enter(); },
    });
    doorIt.box = new THREE.Box3().setFromCenterAndSize(V(0, 2.3, -6.3), V(2.6, 3.4, 0.35));

    // gate + covered car
    for (const x of [-4.6, 4.6]) {
      const p = new MB(2); const a = V(x - 0.45, 0, -33.45), b = V(x + 0.45, 2.8, -32.55);
      p.box(a, b); g.add(p.mesh('Man_Stone')); Colliders.add(a, b);
      const s = new THREE.Mesh(new THREE.BoxGeometry(1.0, 0.12, 1.0), mat('Man_Snow')); s.position.set(x, 2.86, -33); g.add(s);
    }
    Colliders.addObject(spawn('large_iron_gate', g, V(-6.8, 0, -30.5), 70, 2.7), null, 0.1);
    Colliders.addObject(spawn('covered_car', g, V(13, 0, -15), 28, 4.6, false), null, 0.2);

    // woods (instanced) + trunk colliders near the walkable area
    const pines = [], dead = [];
    for (let i = 0, n = 0; i < 1600 && n < 430; i++) {
      const x = rand(-140, 140), z = rand(-270, 100);
      if (nearRoadOrYard(x, z)) continue;
      const isDead = Math.random() < 0.22;
      (isDead ? dead : pines).push({ pos: V(x, 0, z), yaw: rand(0, 360), size: isDead ? rand(6, 11) : rand(9, 17) });
      n++;
      if (Math.abs(x) < 45 && z > -85 && z < 35) Colliders.add(V(x - 0.4, 0, z - 0.4), V(x + 0.4, 6, z + 0.4));
    }
    // the extra stretch of road the drive starts on: woods along both sides
    for (let i = 0, n = 0; i < 2000 && n < 320; i++) {
      const z = rand(RoadStart - 60, -270), side = Math.random() < 0.5 ? -1 : 1, x = RoadX(z) + side * rand(9, 75);
      const isDead = Math.random() < 0.22;
      (isDead ? dead : pines).push({ pos: V(x, 0, z), yaw: rand(0, 360), size: isDead ? rand(6, 11) : rand(9, 17) });
      n++;
    }
    g.add(instanced('PineTree', pines, 'Tree_Bark'), instanced('DeadTree', dead, 'Tree_Bark'));
    const scatter = (id, count, a, b, byHeight) => {
      for (let i = 0, made = 0; i < count * 6 && made < count; i++) {
        const x = rand(-60, 60), z = rand(-120, 60);
        if (nearRoadOrYard(x, z)) continue;
        Colliders.addObject(spawn(id, g, V(x, 0, z), rand(0, 360), rand(a, b), byHeight), null, 0.1);
        made++;
      }
    };
    scatter('boulder_01', 14, 0.7, 2, true); scatter('rock_moss_set_01', 10, 0.6, 1.2, true);
    scatter('dead_tree_trunk', 12, 3, 5, false); scatter('tree_stump_01', 14, 0.4, 0.8, true);
    // invisible fence
    Colliders.add(V(-36.5, 0, -80), V(-35.5, 6, 30)); Colliders.add(V(35.5, 0, -80), V(36.5, 6, 30));
    Colliders.add(V(-37, 0, -80.5), V(37, 6, -79.5)); Colliders.add(V(-37, 0, 29.5), V(37, 6, 30.5));

    // car + drive path (right-hand lane)
    this.path = [];
    for (let z = RoadStart; z <= -38; z += 12) {
      const p = V(RoadX(z), 0, z);
      const d = V(RoadX(z + 1) - RoadX(z), 0, 1).normalize();
      p.add(V(-d.z, 0, d.x).multiplyScalar(1.7));
      this.path.push(p);
    }
    const car = new THREE.Group();
    g.add(car);
    car.updateMatrixWorld(true);
    spawn('Car', car, V(0, 0, 0), 0, 4.6, false, 'Car_Paint');   // built at the origin, then the whole car moves
    car.position.copy(this.path[0]);
    this.car = car;
    this.carCol = Colliders.add(V(0, 0, 0), V(0, 0, 0), car);
    const d0 = this.path[1].clone().sub(this.path[0]);
    car.rotation.y = Math.atan2(d0.x, d0.z);
    // driver camera seat (steering wheel is on the car's right = local -X here)
    this.seat = new THREE.Object3D(); this.seat.position.set(-0.4, 1.36, -0.25); car.add(this.seat);
    this.heads = []; this.tails = [];
    for (const x of [-0.62, 0.62]) {
      const s = new THREE.SpotLight(0xffeed1, 160, 75, deg(28), 0.5, 2);
      s.position.set(x, 0.72, 2.3); s.target.position.set(x, 0.3, 12);
      s.castShadow = x > 0 && quality === 'high';
      s.shadow.mapSize.set(1024, 1024);
      car.add(s, s.target); this.heads.push(s);
    }
    for (const x of [-0.65, 0.65]) this.tails.push(this.lights.add({ pos: V(0, 0, 0), color: 0xff0d08, intensity: 0.3, distance: 3, follow: [car, V(x, 0.8, -2.4)] }));
    this.lights.add({ pos: V(0, 0, 0), color: 0x4de6d9, intensity: 0.012, distance: 1.4, follow: [car, V(-0.4, 1.05, 0.4)] });

    // his silhouette: a pitch-black Takas that stands in the headlights for a moment when the engine dies
    const sil = cloneSkinned(original('CrazyTakas', 'Takas_Body'));
    const black = new THREE.MeshBasicMaterial({ color: 0x000000 });
    sil.traverse((o) => { if (o.isMesh) { o.material = black; o.castShadow = false; o.frustumCulled = false; } });
    this.silhouette = new THREE.Group(); this.silhouette.add(sil);
    fit(sil, V(0, 0, 0), 2.05, true);
    this.silhouette.visible = false;
    g.add(this.silhouette);

    this.snow = new Snow(scene, quality === 'low' ? 2500 : 5000, 50);
    this.ambient = new Ambient(true);
    G.level = this;
  }

  // ------------------------------------------------------------------ flow
  async start() {
    const p = G.player;
    p.setControl(false);
    p.root.visible = false;
    p.flashlight.setEnabled(false);
    G.camera.position.set(0, 0, 0); G.camera.rotation.set(0, 0, 0);
    this.seat.add(G.camera);
    G.camera.rotation.y = Math.PI;   // look down the car's +Z
    HUD.showVitals = false; HUD.objective = ''; HUD.setFade(1);
    this.engine = Audio.loop(Synth.carEngine(), { pos: this.car.position, vol: 0.45, min: 2, max: 40 });
    this.radio = Audio.loop(Synth.radioStatic(), { vol: 0.08, reverb: 0 });
    this.driving = true;

    const skip = () => this.skip;
    const say = (t, s) => { if (!this.skip) HUD.subtitle(t, s); };
    const radio = async (text, s, seed) => {
      if (this.skip) return;
      HUD.subtitle('RADIO:  ' + text, s);
      const v = Voice.forText('RADIO: ' + text);   // the newsreader (played by the subtitle)
      if (!v) Audio.play2D(Synth.radioVoice(s, seed), 0.55, 1, { reverb: 0 });
      await wait(radioWait(text, s), skip);
    };

    // how long the story in the car takes, so the drive can be paced to end with the engine dying
    const vdur = (text, s) => { const v = Voice.forText(text); return v ? Voice.duration(v.id) : 0; };
    const NARRATION = 'Every winter, someone disappears on this road. The police never find them. Tonight, the snow is falling... and something in the woods is awake.';
    const RADIO = [
      ['...police are still searching the forest after another disappearance this week...', 5, 1],
      ['...the suspect, known only as "Crazy Takas", was born in Cabanatuan City, in the Philippines...', 5.5, 2],
      ['...taken as a boy, reportedly for illegal human experiments in Russia. Doctors who examined the site...', 6, 3],
      ['...he is heavyset, wears pink glasses, and is extremely dangerous. Do not approach him...', 5.5, 4],
      ['...if you hear howling in the woods, leave the area immedi--', 3.5, 5],
    ];
    const radioWait = (text, s) => Math.max(s, vdur('RADIO: ' + text) ? vdur('RADIO: ' + text) + 0.2 : 0) + 0.4;
    this.scriptT = 0;
    this.dieAt = 1.5 + Math.max(4.5, vdur(NARRATION) ? vdur(NARRATION) + 0.8 : 0) + RADIO.reduce((a, [t, s]) => a + radioWait(t, s), 0) + 1.5 + 3.5 + 4;

    Music.set('bgm_drive', 0.55, 4);
    HUD.title('CRAZY TAKAS', 'a horror game');
    await wait(1.5, skip);
    HUD.fadeTo(0, 4);
    // the narrator opens the story over the title card
    if (!this.skip) HUD.subtitle(NARRATION, 9);
    const narr = Voice.forText(NARRATION);
    await wait(Math.max(4.5, narr ? Voice.duration(narr.id) + 0.8 : 0), skip);
    HUD.title(null);
    HUD.center('Press SPACE to skip', 3);
    for (const [text, s, seed] of RADIO) await radio(text, s, seed);
    if (!this.skip) this.radio?.setVolume(0.3);
    await wait(1.5, skip);
    say("...and the signal's gone. Perfect.", 3);
    await wait(3.5, skip);
    if (!this.skip) Audio.play3D(Synth.howl(), V(-170, 12, 40), { vol: 1, min: 40, max: 500, pitch: 0.95, echo: true, reverb: 0.6 });
    await wait(4, skip);
    // still driving: the engine dies while the car is rolling
    while (!this.skip && this.driving && this.remaining() > DieDist) await wait(0);
    this.dying = true;
    if (!this.skip) {
      Audio.play3D(Synth.engineDie(), this.car.position, { vol: 0.9, min: 2, max: 40, reverb: 0.3 });
      this.flickerHeadlights(true);
    }
    let slow = 0;
    while (!this.skip && this.driving && this.speed > 0.05) {
      await wait(0);
      slow += G.dt; this.speed = moveTowards(this.speed, 0, G.dt * 2.6);
      this.engine?.setVolume(lerp(0.45, 0, clamp(slow / 1.5, 0, 1)));
    }
    this.driving = false;
    this.engine?.stop(); this.radio?.stop();
    await wait(0.6, skip);
    say('What... was that?', 3);
    await wait(3.4, skip);
    say('No, no, no... come on!', 2.5);
    await wait(3, skip);
    say('Dead. In the middle of nowhere, in a blizzard.', 3.5);
    await wait(3.5, skip);
    say("There's a house up there. Maybe someone has a phone.", 4);
    await wait(2.5, skip);

    // ---------------- hand control to the player
    HUD.fadeTo(1, 0.8);
    await wait(0.9);
    if (this.skip) this.jumpToEnd();
    this.skip = false; this.driving = false; this.inCar = false;
    this.engine?.stop(); this.radio?.stop();
    for (const h of this.heads) h.intensity *= 0.15;
    for (const t of this.tails) t.intensity = 0.06;
    this.carCol.min.copy(this.car.position).add(V(-1.2, 0, -2.5)); this.carCol.max.copy(this.car.position).add(V(1.2, 1.5, 2.5));
    p.head.add(G.camera);
    G.camera.position.set(0, 0, 0); G.camera.rotation.set(0, 0, 0);
    p.root.visible = true;
    p.flashlight.setEnabled(true);
    p.outdoors = true;
    const sp = this.car.localToWorld(V(-1.9, 0.05, 0.2));
    const look = V(0, 0, -6.3).sub(sp);
    p.teleport(sp, THREE.MathUtils.radToDeg(Math.atan2(look.x, look.z)));
    p.setControl(true);
    Audio.play3D(Synth.carDoor(), this.car.position, { vol: 0.7, max: 20 });
    HUD.showVitals = true; HUD.objective = 'Walk up to the mansion.';
    Music.set('bgm_drive', 0.35, 3);
    HUD.fadeTo(0, 1.5);
    HUD.subtitle('F toggles the flashlight. Hold SHIFT to run. C to crouch.', 4);
    while (!this.disposed && p.pos.distanceTo(this.board.position) > 7) await wait(0.2);
    if (!this.paperRead && !this.disposed) {
      say("Something's pinned next to the door... a newspaper?", 3.5);
      HUD.objective = 'Read the newspaper pinned by the door.';
    }
  }

  remaining() { return this.car.position.distanceTo(this.path[this.path.length - 1]); }
  jumpToEnd() {
    const n = this.path.length;
    this.car.position.copy(this.path[n - 1]);
    const d = this.path[n - 1].clone().sub(this.path[n - 2]);
    this.car.rotation.y = Math.atan2(d.x, d.z);
    this.pathIndex = n;
  }
  async flickerHeadlights(withSilhouette = false) {
    const base = this.heads.map((h) => h.intensity);
    const set = (m) => this.heads.forEach((h, i) => { h.intensity = base[i] * m; });
    for (let k = 0; k < 6; k++) { set(Math.random() < 0.5 ? 0.05 : 1); await wait(rand(0.04, 0.16)); }
    if (withSilhouette && !this.skip) {
      // lights cut out... and come back with him standing on the road ahead, black against the snow
      set(0.03); await wait(0.35);
      this.showSilhouette();
      set(1); Audio.play2D(Synth.stinger(), 0.6);
      await wait(1.1);
      for (let k = 0; k < 4; k++) { set(Math.random() < 0.5 ? 0.05 : 1); await wait(rand(0.05, 0.14)); }
      // dark again for a heartbeat, and when the light returns he's gone
      set(0.03); await wait(0.45);
      this.silhouette.visible = false;
    }
    for (let k = 0; k < 4; k++) { set(Math.random() < 0.5 ? 0.05 : 1); await wait(rand(0.04, 0.18)); }
    set(0.3);
  }
  showSilhouette() {
    const car = this.car;
    const fwd = V(Math.sin(car.rotation.y), 0, Math.cos(car.rotation.y));
    const right = V(-fwd.z, 0, fwd.x);   // toward the shoulder of our lane
    const at = car.position.clone().addScaledVector(fwd, 17).addScaledVector(right, 1.6).setY(0);
    this.silhouette.position.copy(at);
    this.silhouette.rotation.y = Math.atan2(-fwd.x, -fwd.z);   // facing the car
    this.silhouette.visible = true;
  }

  async onPaperRead() {
    if (this.paperRead) return;
    this.paperRead = true;
    while (HUD.readingPaper) await wait(0.1);
    await wait(0.5);
    if (this.disposed) return;
    HUD.subtitle("Cabanatuan... Russia... experiments. That's the guy from the radio.", 4.5);
    HUD.subtitle('And this is the house in the photo. I should NOT be here.', 4);
    HUD.subtitle("But the car is dead and I'll freeze out here. I need a phone.", 4.5);
    HUD.objective = 'Enter the mansion.';
  }

  async enter() {
    if (this.entering) return;
    this.entering = true;
    G.player.setControl(false);
    Audio.play3D(Synth.creak(), V(0, 2.3, -6.1), { vol: 0.8, max: 15, pitch: 0.7 });
    HUD.fadeTo(1, 1.6);
    await wait(2);
    this.onEnterMansion();
  }

  // ------------------------------------------------------------------ per frame
  update(dt) {
    if (this.inCar) {
      if (Input.skipDown()) { this.skip = true; HUD.clearSubtitles(); }
      if (!HUD.blockGameplay) {
        const l = Input.look();
        this.camYaw = clamp(this.camYaw - l.x, -75, 75);
        this.camPitch = clamp(this.camPitch - l.y, -25, 30);
      }
      G.camera.rotation.set(deg(this.camPitch), Math.PI + deg(this.camYaw), 0, 'YXZ');
      this.drive(dt);
    } else {
      G.player.update(dt);
    }
    for (const u of this.updatables) u.update(dt);
    const focus = this.inCar ? this.car.position : G.player.pos;
    this.moon.position.set(focus.x - 20, 60, focus.z - 30);
    this.moon.target.position.set(focus.x, 0, focus.z);
    this.engine?.setPos(this.car.position);
    this.snow.update(dt, G.camera);
    this.ambient.update(dt);
  }

  drive(dt) {
    if (!this.driving) return;
    if (this.skip) { this.jumpToEnd(); this.driving = false; return; }
    const car = this.car;
    if (!this.dying && this.dieAt) {
      // pace the drive so the car reaches the spot where it dies right as the story in the car ends
      this.scriptT += dt;
      const left = Math.max(0.5, this.dieAt - this.scriptT);
      this.speed = moveTowards(this.speed, clamp((this.remaining() - DieDist) / left, 5, 13), dt * 1.5);
    }
    while (this.pathIndex < this.path.length) {
      const to = this.path[this.pathIndex].clone().sub(car.position).setY(0);
      if (to.length() < 1.5) { this.pathIndex++; continue; }
      const want = Math.atan2(to.x, to.z);
      let d = want - car.rotation.y; d = Math.atan2(Math.sin(d), Math.cos(d));
      car.rotation.y += d * Math.min(1, dt * 1.6);
      car.position.x += Math.sin(car.rotation.y) * this.speed * dt;
      car.position.z += Math.cos(car.rotation.y) * this.speed * dt;
      this.seat.position.y = 1.36 + (Math.sin(G.time * 23) * 0.5 + Math.sin(G.time * 37) * 0.5) * 0.008 * this.speed / 8;
      return;
    }
    this.driving = false;
  }

  dispose() {
    this.disposed = true;
    this.engine?.stop(); this.radio?.stop(); this.ambient.stop();
    Music.set('bgm_drive', 0, 2.5);
    this.group.remove(this.silhouette);   // shares geometry with the real Takas: don't dispose it
    G.scene.remove(this.group);
    G.scene.remove(this.snow.points);
    this.group.traverse((o) => { if (o.isMesh && o.geometry) o.geometry.dispose(); });
  }
}
