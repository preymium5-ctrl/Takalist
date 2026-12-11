// The mansion: rooms built from a 16 x 12 grid of 3 m cells, furniture, lamps, pickups,
// three generators, the main exit door, Crazy Takas, and the game rules (port of GameManager).
import * as THREE from 'three';
import { Audio, Synth, Music, Voice } from './audio.js';
import { HUD } from './hud.js';
import { G, Colliders, Interactables, Noise, wait, rand } from './world.js';
import { spawn, mat, MB, instanced, worldBox, quality } from './assets.js';
import { makeGasCan, makeBattery, makeKey, Generator, PoweredLight, FlickerLight, makeHidingSpot, ExitDoor } from './items.js';
import { Takas, NavGrid } from './takas.js';
import { Ambient } from './ambient.js';

const V = (x, y, z) => new THREE.Vector3(x, y, z);
const deg = THREE.MathUtils.degToRad;

const Layout = [
  'KKKKKPPLLLLLLBBB',
  'KKKKKPPLLLLLLBBB',
  'KKKKKPPLLLLLLBRR',
  'CCCCCCCCCCCCCCRR',
  'DDDDDCYYYYYCSSSS',
  'DDDDDCYYYYYCSSSS',
  'DDDDDCYYYYYCSSSS',
  'CCCCCCCCCCCCCCCC',
  'WWWWWGGGGGGAAAAA',
  'WWWWWGGGGGGAAAAA',
  'WWWWWGGGGGGAAAAA',
  'HHHHHHHFFHHHHHHH',
];
const GW = 16, GH = 12, CS = 3, WH = 3.2, WT = 0.16, DoorW = 1.2, DoorH = 2.2;
const Doors = [
  [7, 0, 'N'], [8, 0, 'N'], [6, 0, 'E'], [8, 0, 'E'], [2, 0, 'N'], [13, 0, 'N'], [7, 3, 'N'], [9, 3, 'N'], [4, 2, 'E'], [10, 2, 'E'],
  [1, 3, 'N'], [14, 3, 'N'], [2, 4, 'N'], [4, 6, 'E'], [5, 6, 'E'], [10, 5, 'E'], [11, 6, 'E'], [13, 4, 'N'], [13, 8, 'E'], [14, 9, 'N'],
  [13, 8, 'N'], [9, 8, 'N'], [12, 10, 'E'], [5, 8, 'N'], [6, 10, 'E'], [2, 8, 'N'], [4, 10, 'E'],
  // second ways in and out, so every room is a loop you can run through instead of a dead end
  [3, 7, 'N'], [8, 7, 'N'], [9, 4, 'N'], [13, 7, 'N'], [14, 7, 'N'], [11, 3, 'N'], [4, 8, 'N'], [12, 8, 'N'],
];
const doorSet = new Set(Doors.map(([x, z, d]) => `${x},${z},${d}`));
const Cell = (x, z) => (x < 0 || z < 0 || x >= GW || z >= GH ? '#' : Layout[GH - 1 - z][x]);
const RoomNames = { K: 'kitchen', P: 'pantry', L: 'laboratory', B: 'bedroom', R: 'bathroom', C: 'corridor', D: 'dining room', Y: 'library', S: 'study', W: 'lounge', G: 'grand hall', A: 'parlor', H: 'hallway', F: 'foyer' };
const FloorMat = (c) => ({ K: 'Int_Tiles', R: 'Int_Tiles', P: 'Int_Concrete', L: 'Int_Concrete', C: 'Int_Planks', H: 'Int_Planks', G: 'Int_Planks', F: 'Int_Stone' }[c] || 'Int_WoodFloor');
const WallMat = (c) => ({ K: 'Int_Tiles', R: 'Int_Tiles', L: 'Int_Tiles', P: 'Int_Plaster', C: 'Int_Plaster', H: 'Int_Plaster', G: 'Int_Stone', F: 'Int_Stone', '#': 'Man_Wall' }[c] || 'Int_Wallpaper');
function Zone(c, x, z) {
  switch (c) {
    case 'K': case 'P': case 'D': case 'W': return 0;
    case 'L': case 'B': case 'R': case 'Y': case 'S': return 1;
    case 'H': return x < 21 ? 0 : 2;
    case 'C': if (z > 24) return x < 21 ? 0 : 1; if (z < 15) return x < 15 ? 0 : 2; return x < 24 ? 0 : 1;
    default: return 2;
  }
}

export class MansionLevel {
  constructor(lights, onRetry) {
    this.lights = lights; this.onRetry = onRetry;
    this.group = new THREE.Group();
    this.mbs = new Map();
    this.updatables = [];
    this.gens = []; this.gasSpots = []; this.batterySpots = []; this.keySpots = []; this.hides = [];
    this.gasCollected = 0; this.gensRunning = 0; this.keySpawned = false; this.ended = false;
    this.currentHide = null; this.keyRoomHint = null; this.windowCount = 0;
    this.startTime = 0;
  }

  getMB(m) {
    if (!this.mbs.has(m)) this.mbs.set(m, new MB(m === 'Int_Tiles' ? 1.2 : m === 'Int_Stone' || m === 'Man_Wall' ? 2.5 : 2));
    return this.mbs.get(m);
  }

  build() {
    const g = this.group, scene = G.scene;
    scene.add(g);
    scene.fog = new THREE.FogExp2(0x020203, 0.045);
    scene.background = new THREE.Color(0x020203);
    scene.environmentIntensity = 0.015;
    g.add(new THREE.HemisphereLight(0x2a3450, 0x0a0806, 0.05));

    // floors + ceilings
    for (let z = 0; z < GH; z++) for (let x = 0; x < GW; x++) {
      this.getMB(FloorMat(Cell(x, z))).box(V(x * CS, -0.2, z * CS), V((x + 1) * CS, 0, (z + 1) * CS), true, false);
      this.getMB('Int_Ceiling').box(V(x * CS, WH, z * CS), V((x + 1) * CS, WH + 0.25, (z + 1) * CS), false, true);
    }
    // walls
    for (let z = 0; z <= GH; z++) for (let x = 0; x < GW; x++) {
      const s = Cell(x, z - 1), n = Cell(x, z);
      if (s === n) continue;
      if (z === 0 && (x === 7 || x === 8)) continue;
      const door = doorSet.has(`${x},${z - 1},N`);
      const ext = s === '#' || n === '#';
      const win = ext && !door && (x + z) % 3 === 1 && n !== 'F' && s !== 'F';
      this.edgeWall(true, z * CS, x * CS, (x + 1) * CS, s, n, door ? 1 : win ? 2 : 0, ext ? (n === '#' ? 1 : -1) : 0);
    }
    for (let x = 0; x <= GW; x++) for (let z = 0; z < GH; z++) {
      const w = Cell(x - 1, z), e = Cell(x, z);
      if (w === e) continue;
      const door = doorSet.has(`${x - 1},${z},E`);
      const ext = w === '#' || e === '#';
      const win = ext && !door && (x + z) % 3 === 1;
      this.edgeWall(false, x * CS, z * CS, (z + 1) * CS, w, e, door ? 1 : win ? 2 : 0, ext ? (e === '#' ? 1 : -1) : 0);
    }
    this.wallRects(true, 0, '#', 'F', 21, 27, [[21, 22.5, 0, WH], [25.5, 27, 0, WH], [22.5, 25.5, 2.9, WH]]);

    // outside: snow + trees seen through the windows
    this.getMB('Ground_Snow').box(V(-60, -0.3, -60), V(108, -0.05, 96), true, false);
    for (const [name, mb] of this.mbs) {
      const m = mb.mesh(name);
      if (name === 'Int_Glass' || name === 'Ground_Snow') m.castShadow = false;
      g.add(m);
    }
    const pines = [], dead = [];
    for (let i = 0, made = 0; i < 400 && made < 70; i++) {
      const x = rand(-40, 88), z = rand(-40, 76);
      if (x > -6 && x < 54 && z > -6 && z < 42) continue;
      (Math.random() < 0.25 ? dead : pines).push({ pos: V(x, -0.05, z), yaw: rand(0, 360), size: rand(9, 16) });
      made++;
    }
    g.add(instanced('PineTree', pines, 'Tree_Bark'), instanced('DeadTree', dead, 'Tree_Bark'));

    // generators
    this.gens.push(new Generator(g, 'Kitchen generator', V(18, 0, 34.6), 180, this.lights, this));
    this.gens.push(new Generator(g, 'Lab generator', V(37.6, 0, 34.6), 180, this.lights, this));
    this.gens.push(new Generator(g, 'Parlor generator', V(46.6, 0, 10.6), 270, this.lights, this));
    this.updatables.push(...this.gens);

    this.furnish();

    // ceiling lamps (dead until their generator runs)
    const lamps = [
      ['K', 5, 31.5, 0], ['K', 11, 31.5, 0], ['P', 18, 31.5, 0], ['L', 25, 31.5, 0], ['L', 31, 31.5, 0], ['L', 36, 31.5, 0],
      ['B', 43.5, 33, 0], ['R', 45, 27, 0], ['D', 7.5, 19.5, 1], ['Y', 21, 19.5, 0], ['Y', 28, 19.5, 0], ['S', 42, 19.5, 0],
      ['W', 7.5, 7.5, 0], ['G', 21, 7.5, 1], ['G', 27, 7.5, 1], ['A', 40.5, 7.5, 0], ['A', 45, 7.5, 0], ['F', 24, 1.5, 0],
      ['H', 6, 1.5, 0], ['H', 15, 1.5, 0], ['H', 33, 1.5, 0], ['H', 42, 1.5, 0],
      ['C', 4, 13.5, 0], ['C', 16.5, 13.5, 0], ['C', 31, 13.5, 0], ['C', 44, 13.5, 0], ['C', 5, 25.5, 0], ['C', 18, 25.5, 0], ['C', 31, 25.5, 0],
      ['C', 16.5, 19.5, 0], ['C', 34.5, 19.5, 0],
    ];
    for (const [room, x, z, ch] of lamps) this.ceilingLamp(room, x, z, !!ch);

    // always-on candles
    for (const [x, z] of [[7.1, 19.5], [26.2, 18.5], [47.2, 30.6], [24.2, 35.1], [22, 2.6]]) this.candle(x, z);
    this.bloodTrail();

    // pickups
    const gasPts = [[12, 29.5], [2, 33], [2.5, 16.5], [12, 22.5], [2, 4.5], [13, 5], [31.5, 4.5], [16.5, 11], [35, 4.5], [44, 10.6],
      [32, 23], [37, 16.5], [47, 35.2], [46.5, 25], [23, 29], [1.5, 25.5], [46, 1.8], [47, 13.5]];
    for (const [x, z] of gasPts) this.gasSpots.push(makeGasCan(g, V(x, 0, z), this));
    for (const [x, z] of [[3, 23], [26.5, 18.5], [47, 22], [7.5, 8.5], [19, 7.5], [44.5, 28], [24, 35.2], [2, 28]]) this.batterySpots.push(makeBattery(g, this.surface(x, z)));
    for (const [room, x, z] of [['K', 8, 35.3], ['D', 7.5, 19], ['Y', 26.8, 18.5], ['S', 42, 22.4], ['B', 47.3, 31.4], ['W', 7.5, 8.5], ['A', 40, 11.3], ['R', 46.5, 28.6], ['L', 32.4, 35.2]]) {
      const k = makeKey(g, this.surface(x, z), RoomNames[room], this, this.lights);
      this.keySpots.push(k); this.updatables.push(k);
    }
    activateRandom(this.gasSpots, 6);
    activateRandom(this.batterySpots, 4);

    this.exitDoor = new ExitDoor(g, this.lights, this);
    this.updatables.push(this.exitDoor);

    // navigation + monster
    this.nav = new NavGrid(-0.5, -0.5, 48.5, 36.5, 0.5, 0.32);
    G.takas = new Takas(scene, V(30, 0, 33.4), 180, this.nav, this);
    this.takas = G.takas;
    this.ambient = new Ambient(false);
    G.level = this;
  }

  // ------------------------------------------------------------------ geometry helpers
  edgeWall(alongX, edge, a0, a1, neg, pos, kind, outward) {
    const mid = (a0 + a1) / 2, rects = [];
    if (kind === 1) {
      rects.push([a0, mid - DoorW / 2, 0, WH], [mid + DoorW / 2, a1, 0, WH], [mid - DoorW / 2, mid + DoorW / 2, DoorH, WH]);
      const fr = this.getMB('Int_Planks'), d = WT / 2 + 0.03;
      this.frameBox(fr, alongX, edge, mid - DoorW / 2 - 0.08, mid - DoorW / 2, 0, DoorH + 0.08, d);
      this.frameBox(fr, alongX, edge, mid + DoorW / 2, mid + DoorW / 2 + 0.08, 0, DoorH + 0.08, d);
      this.frameBox(fr, alongX, edge, mid - DoorW / 2 - 0.08, mid + DoorW / 2 + 0.08, DoorH, DoorH + 0.1, d);
    } else if (kind === 2) {
      rects.push([a0, mid - 0.6, 0, WH], [mid + 0.6, a1, 0, WH], [mid - 0.6, mid + 0.6, 0, 1.0], [mid - 0.6, mid + 0.6, 2.3, WH]);
      this.makeWindow(alongX, edge, mid, outward);
    } else rects.push([a0, a1, 0, WH]);
    this.wallRects(alongX, edge, neg, pos, a0, a1, rects);
  }

  wallRects(alongX, edge, neg, pos, a0, a1, rects) {
    for (const [r0, r1, y0, y1] of rects) {
      let s0 = r0, s1 = r1;
      if (alongX) { if (Math.abs(s0 - a0) < 1e-4) s0 -= WT / 2; if (Math.abs(s1 - a1) < 1e-4) s1 += WT / 2; }
      if (alongX) {
        this.getMB(WallMat(neg)).box(V(s0, y0, edge - WT / 2), V(s1, y1, edge));
        this.getMB(WallMat(pos)).box(V(s0, y0, edge), V(s1, y1, edge + WT / 2));
        Colliders.add(V(s0, y0, edge - WT / 2), V(s1, y1, edge + WT / 2));
      } else {
        this.getMB(WallMat(neg)).box(V(edge - WT / 2, y0, s0), V(edge, y1, s1));
        this.getMB(WallMat(pos)).box(V(edge, y0, s0), V(edge + WT / 2, y1, s1));
        Colliders.add(V(edge - WT / 2, y0, s0), V(edge + WT / 2, y1, s1));
      }
    }
  }

  frameBox(mb, alongX, edge, s0, s1, y0, y1, hd) {
    if (alongX) mb.box(V(s0, y0, edge - hd), V(s1, y1, edge + hd));
    else mb.box(V(edge - hd, y0, s0), V(edge + hd, y1, s1));
  }

  makeWindow(alongX, edge, mid, outward) {
    this.frameBox(this.getMB('Int_Glass'), alongX, edge, mid - 0.6, mid + 0.6, 1.0, 2.3, 0.01);
    if (alongX) Colliders.add(V(mid - 0.6, 1, edge - 0.05), V(mid + 0.6, 2.3, edge + 0.05), null, { blocksSight: false });
    else Colliders.add(V(edge - 0.05, 1, mid - 0.6), V(edge + 0.05, 2.3, mid + 0.6), null, { blocksSight: false });
    const planks = this.getMB('Int_Planks');
    const inner = -outward * (WT / 2 + 0.03);
    for (const y of [1.25, 1.65, 2.05]) {
      if (alongX) planks.box(V(mid - 0.75, y, edge + inner - 0.015), V(mid + 0.75, y + 0.16, edge + inner + 0.015));
      else planks.box(V(edge + inner - 0.015, y, mid - 0.75), V(edge + inner + 0.015, y + 0.16, mid + 0.75));
    }
    const n = alongX ? V(0, 0, outward) : V(outward, 0, 0);
    const c = alongX ? V(mid, 1.65, edge) : V(edge, 1.65, mid);
    const from = c.clone().addScaledVector(n, 2.2).add(V(0, 1.4, 0));
    this.lights.add({ type: 'spot', pos: from, dir: n.clone().negate().add(V(0, -0.55, 0)).normalize(), color: 0x8ca6ff, intensity: 7, distance: 11, angle: deg(24), penumbra: 0.7 });
    this.windowCount++;
  }

  furn(room, id, x, z, yaw, size, collide = true, byHeight = true, y = 0) {
    const o = spawn(id, this.group, V(x, y, z), yaw, size, byHeight);
    if (collide) Colliders.addObject(o, null, 0.02);
    return o;
  }
  furnOn(room, id, x, z, yaw, size, byHeight = true) { return this.furn(room, id, x, z, yaw, size, false, byHeight, this.surface(x, z).y); }
  hide(room, x, z, yaw) { this.hides.push(makeHidingSpot(this.group, x, z, yaw, this)); }

  /** top of whatever stands at (x, z), or the floor */
  surface(x, z) {
    const hit = Colliders.raycast(V(x, 2.6, z), V(0, -1, 0), 3);
    return hit ? V(x, 2.6 - hit.dist + 0.005, z) : V(x, 0.005, z);
  }

  furnish() {
    const F = this.furn.bind(this), On = this.furnOn.bind(this), H = this.hide.bind(this);
    F('K', 'dining_table', 5, 31.5, 0, 0.78); On('K', 'russian_food_cans_01', 5, 31.5, 30, 0.15);
    F('K', 'steel_frame_shelves_01', 2, 35.3, 180, 1.9); F('K', 'drawer_cabinet', 8, 35.4, 180, 0.9);
    F('K', 'wooden_crate_01', 13.5, 34.6, 15, 0.6); F('K', 'trashbag', 1, 28, 0, 0.6, false); F('K', 'cardboard_box_01', 12.5, 28.2, 40, 0.45);
    H('K', 10.5, 35.3, 180);
    F('P', 'steel_frame_shelves_01', 20.4, 28.6, 270, 1.9); F('P', 'russian_food_cans_01', 15.8, 35.1, 0, 0.15, false); F('P', 'old_military_crate', 19.8, 35.2, 0, 0.5);
    F('L', 'metal_office_desk', 24, 35.2, 180, 0.78); On('L', 'chemistry_set', 24, 35.2, 180, 0.3);
    F('L', 'metal_office_desk', 33, 35.2, 180, 0.78); On('L', 'industrial_microscope', 33.6, 35.2, 180, 0.45); On('L', 'old_gas_mask', 32.6, 35.0, 160, 0.18, false);
    F('L', 'wheelchair_01', 27, 29, 45, 1.0); F('L', 'old_bed_frame', 30, 30.6, 90, 0.6); F('L', 'medical_box', 22, 28, 30, 0.3);
    F('L', 'steel_frame_shelves_01', 38.4, 29.4, 270, 1.9); F('L', 'metal_tool_chest', 22.2, 33, 90, 1.0);
    F('B', 'GothicBed_01', 45.4, 33.5, 270, 1.3); F('B', 'GothicCommode_01', 47.3, 31, 270, 0.9); F('B', 'ornate_mirror_01', 39.15, 34, 90, 1.1, false, true, 0.9);
    H('B', 41.2, 35.3, 180);
    F('R', 'ornate_mirror_01', 47.85, 27, 270, 0.9, false, true, 1.0); F('R', 'medical_box', 47.2, 24.6, 300, 0.3); F('R', 'trashbag', 43, 29.2, 0, 0.55, false);
    F('D', 'dining_table', 7.5, 19.5, 90, 0.78);
    for (const [x, z, yaw] of [[6.3, 18.6, 0], [8.7, 18.6, 0], [6.3, 20.4, 180], [8.7, 20.4, 180], [4.6, 19.5, 90]]) F('D', 'dining_chair_02', x, z, yaw, 0.95);
    F('D', 'vintage_grandfather_clock_01', 14.5, 16, 270, 2.1); F('D', 'GothicCommode_01', 3, 23.4, 180, 0.9);
    H('D', 0.6, 21, 90);
    for (const x of [20, 22.5, 28, 30.5]) F('Y', 'wooden_bookshelf_worn', x, 23.5, 180, 2.2);   // gap at 25.5 = the north door
    for (const x of [21, 24]) F('Y', 'wooden_bookshelf_worn', x, 15.5, 0, 2.2);
    F('Y', 'ArmChair_01', 28.2, 17.6, 200, 1.0); F('Y', 'gothic_coffee_table', 26.6, 18.5, 0, 0.47); F('Y', 'Rockingchair_01', 31, 21, 250, 1.05);
    H('Y', 32.4, 21.6, 270);
    F('S', 'metal_office_desk', 42, 22.6, 180, 0.78); F('S', 'drawer_cabinet', 47.4, 19, 270, 0.9); On('S', 'Television_01', 47.4, 19, 270, 0.5);
    F('S', 'ArmChair_01', 44, 18, 90, 1.0); F('S', 'wooden_bookshelf_worn', 38, 23.5, 180, 2.2); F('S', 'old_military_crate', 46, 16, 10, 0.5);
    H('S', 47.4, 23, 270);
    F('W', 'Sofa_01', 7.5, 10.9, 180, 0.9); F('W', 'gothic_coffee_table', 7.5, 8.5, 0, 0.47); F('W', 'ArmChair_01', 4, 7.5, 60, 1.0);
    F('W', 'drawer_cabinet', 0.6, 7.5, 90, 0.9); On('W', 'Television_01', 0.6, 7.5, 90, 0.5); F('W', 'Rockingchair_01', 12, 4.6, 300, 1.05);
    H('W', 14.4, 11, 270);
    F('G', 'vintage_grandfather_clock_01', 25.6, 11.6, 180, 2.1); F('G', 'Sofa_01', 16.6, 9, 90, 0.9); F('G', 'ArmChair_01', 16.8, 5.4, 90, 1.0);
    F('G', 'gothic_coffee_table', 19, 7.5, 0, 0.47); F('G', 'ornate_mirror_01', 32.85, 10.5, 270, 1.2, false, true, 0.9);
    F('A', 'GothicCommode_01', 40, 11.5, 180, 0.9); F('A', 'Sofa_01', 36.4, 10, 90, 0.9); F('A', 'ArmChair_01', 44, 6, 300, 1.0); F('A', 'Rockingchair_01', 38, 4.4, 20, 1.05);
    H('A', 47.4, 6.5, 270);
    F('H', 'wooden_crate_01', 3, 0.6, 10, 0.6); F('H', 'cardboard_box_01', 12, 0.6, 70, 0.45); F('H', 'trashbag', 35, 0.6, 0, 0.6, false); F('H', 'old_military_crate', 45, 0.6, 0, 0.5);
    H('H', 18, 0.55, 0);
    F('C', 'wheelchair_01', 11, 12.7, 90, 1.0); F('C', 'metal_tool_chest', 20, 26.5, 180, 1.0); F('C', 'cardboard_box_01', 38, 24.5, 20, 0.45); F('C', 'wooden_crate_01', 47.3, 14.4, 0, 0.6);
  }

  ceilingLamp(room, x, z, chandelier) {
    const h = chandelier ? 1.1 : 0.55;
    const m = spawn(chandelier ? 'Chandelier_02' : 'caged_hanging_light', this.group, V(x, WH - h, z), rand(0, 90), h);
    m.traverse((o) => { if (o.isMesh) o.castShadow = false; });
    const ly = WH - h + (chandelier ? 0.35 : 0.12);
    const bulb = new THREE.Mesh(new THREE.SphereGeometry(0.045, 12, 8), mat('Bulb'));
    bulb.position.set(x, ly, z); this.group.add(bulb);
    const pl = new PoweredLight(this.lights, V(x, ly - 0.08, z), chandelier ? 22 : 12, chandelier ? 12 : 9, bulb);
    this.updatables.push(pl);
    const zone = Zone(room, x, z);
    this.gens[zone]?.lights.push(pl);
  }

  candle(x, z) {
    const p = this.surface(x, z);
    const c = new THREE.Mesh(new THREE.CylinderGeometry(0.022, 0.022, 0.12, 12), mat('Candle'));
    c.position.copy(p).add(V(0, 0.06, 0)); this.group.add(c);
    this.updatables.push(new FlickerLight(this.lights, p.clone().add(V(0, 0.2, 0)), 0xff9947, 0.9, 4, 0.3));
  }

  bloodTrail() {
    const pts = [[29, 30], [28.6, 28.2], [28.4, 26.2], [27, 25.4], [24.5, 25.6], [21, 25.4], [16.8, 24.6], [16.4, 22], [45.5, 33.6], [8, 20.5]];
    for (const [x, z] of pts) {
      const b = new THREE.Mesh(new THREE.BoxGeometry(rand(0.3, 0.9), 0.006, rand(0.2, 0.6)), mat('Blood'));
      b.position.set(x, 0.004, z); b.rotation.y = rand(0, Math.PI); b.receiveShadow = true; this.group.add(b);
    }
    const s1 = new THREE.Mesh(new THREE.BoxGeometry(0.9, 0.7, 0.01), mat('Blood')); s1.position.set(30, 1.3, 35.91); s1.rotation.z = deg(-20); this.group.add(s1);
    const s2 = new THREE.Mesh(new THREE.BoxGeometry(0.01, 0.5, 1.2), mat('Blood')); s2.position.set(21.09, 1.1, 34); s2.rotation.x = deg(15); this.group.add(s2);
  }

  // ------------------------------------------------------------------ game flow
  async start() {
    const p = G.player;
    p.outdoors = false;
    p.teleport(V(24, 0.02, 1.3), -28);   // facing the left doorway into the grand hall
    p.gasCarried = 0; p.hasKey = false;
    HUD.setFade(1); HUD.showVitals = true; HUD.objective = '';
    p.setControl(false);
    this.startTime = G.time;
    await wait(0.6);
    Audio.play2D(Synth.doorSlam(), 1);
    p.shake(0.25, 0.5);
    await wait(0.8);
    HUD.fadeTo(0, 2.5);
    HUD.subtitle('The door slammed shut behind me...', 3.5);
    await wait(1.2);
    p.setControl(true);
    HUD.subtitle('Locked. And the lock panel is dead - no power at all.', 4);
    HUD.subtitle("Three generators keep this place running. I'll need gasoline. Lots of it.", 5);
    this.updateObjective();
  }

  onGasPicked() {
    this.gasCollected++;
    if (this.gasCollected === 1) HUD.subtitle('Gasoline. Two of these should run one generator.', 4);
    this.updateObjective();
  }
  onGeneratorFueled(gen) {
    if (gen.fuel >= gen.fuelNeeded) HUD.subtitle("It's full. Now pull the cord... it's going to be loud.", 4);
    this.updateObjective();
  }
  onGeneratorStarted(gen) {
    this.gensRunning++;
    Noise.emit(gen.pos.clone(), 80);
    this.takas?.addAnger(1);
    this.takas?.hearLoudNoise(gen.pos);
    this.ambient.stinger();
    if (this.gensRunning === 1) HUD.subtitle('That noise... he definitely heard that.', 4);
    else if (this.gensRunning === 2) HUD.subtitle('Two down. He sounds angrier every time.', 4);
    if (this.gensRunning >= this.gens.length) this.allPowered();
    this.updateObjective();
  }
  async allPowered() {
    await wait(2.5);
    if (this.ended) return;
    this.exitDoor.setPowered(true);
    this.spawnKey();
    HUD.subtitle("Power's back - the main door lock just came on.", 4);
    HUD.subtitle('Now I need the main key. It has to be in one of the rooms.', 4.5);
    this.takas?.enrage();
    this.updateObjective();
  }
  spawnKey() {
    if (this.keySpawned) return;
    this.keySpawned = true;
    const pool = this.keySpots;
    let pick = pool[(Math.random() * pool.length) | 0];
    for (let i = 0; i < 6; i++) {
      const c = pool[(Math.random() * pool.length) | 0];
      if (c.obj.position.distanceTo(G.player.pos) > 12) { pick = c; break; }
    }
    pick.setActive(true);
    this.keyRoomHint = pick.roomName;
    Audio.play3D(Synth.keyJingle(), pick.obj.position, { vol: 0.5, min: 2, max: 30, pitch: 0.8, echo: true });
  }
  onKeyPicked() {
    HUD.subtitle('The main key! Now get to the front door. Run.', 4);
    this.takas?.hearLoudNoise(G.player.pos);
    this.updateObjective();
  }
  updateObjective() {
    const p = G.player, total = this.gens.length;
    if (this.gensRunning < total) {
      HUD.objective = `Find gasoline cans  (${this.gasCollected}/6 found, carrying ${p.gasCarried})\nFuel and start the generators  (${this.gensRunning}/${total} running)`;
    } else if (!p.hasKey) {
      HUD.objective = 'All generators are running.\nFind the MAIN KEY' + (this.keyRoomHint ? `  (you heard something in the ${this.keyRoomHint})` : '');
    } else HUD.objective = 'Escape through the MAIN DOOR in the foyer!';
  }

  async playerCaught(takas) {
    if (this.ended) return;
    this.ended = true;
    const p = G.player;
    p.setControl(false);
    if (p.hidden) {
      const out = this.currentHide ? this.currentHide.exitPoint : takas.pos.clone().addScaledVector(takas.forward, 1);
      p.unhide(out);
    }
    // face him
    const toT = takas.pos.clone().sub(p.pos);
    if (toT.length() > 1.1) p.root.position.copy(takas.pos).addScaledVector(toT.normalize(), -1.0).setY(0);
    p.lookAt(takas.faceTarget);
    p.flashlight.on = true; p.flashlight.doFlicker(2);
    Audio.play3D(Synth.scream(), takas.faceTarget, { vol: 1, min: 2, max: 40, pitch: 0.95 });
    Music.stopAll(0.4);
    p.shake(0.5, 1.6);
    HUD.redFlash(1);
    await wait(1.1);
    Audio.play2D(Synth.stinger(), 1, 0.7);
    HUD.fadeTo(1, 0.12, 'rgb(20,0,0)');
    await wait(1.6);
    Audio.setMasterVolume(0.55);
    HUD.showBig('YOU DIED', `Crazy Takas found you.\n\nGenerators running: ${this.gensRunning}/${this.gens.length}\n\nPress R to try again`);
    document.getElementById('big').classList.remove('win');
    document.getElementById('big-retry').textContent = 'Try again (R)';
    await wait(0.6);
    Voice.play('n_died', { vol: 1.7 });   // the narrator (master volume is lowered here)
  }

  async onEscape() {
    if (this.ended) return;
    this.ended = true;
    const p = G.player;
    p.setControl(false);
    this.takas?.freeze();
    p.lookAt(V(24, 1.5, -2));
    Music.stopAll(3);
    await wait(2.5);
    Audio.play2D(Synth.wind(), 0.9);
    HUD.fadeTo(1, 2.5, '#fff');
    await wait(2.6);
    HUD.setFade(1, '#000');
    await wait(1.5);
    const t = G.time - this.startTime;
    document.getElementById('big').classList.add('win');
    document.getElementById('big-retry').textContent = 'Play again (R)';
    HUD.showBig('YOU ESCAPED', `...but somewhere deep in the woods, a howl answers.\n\nTime: ${(t / 60) | 0}:${String((t % 60) | 0).padStart(2, '0')}\n\nPress R to play again`);
    const said = Voice.play('n_escaped');   // the narrator, then the howl he talks about
    await wait(Math.max(0.5, said - 1.2));
    Audio.play2D(Synth.howl(), 0.55, 0.92, { echo: true, reverb: 0.6 });
  }

  // ------------------------------------------------------------------ per frame
  update(dt) {
    G.player.update(dt);
    // the player can't walk through him
    const t = this.takas;
    if (t && !G.player.hidden) {
      const d = V(G.player.pos.x - t.pos.x, 0, G.player.pos.z - t.pos.z), l = d.length();
      if (l < 0.6 && l > 1e-4) G.player.pos.addScaledVector(d.normalize(), 0.6 - l);
    }
    t?.update(dt);
    for (const u of this.updatables) u.update?.(dt);
    this.ambient.update(dt);
    if (!this.ended && ((G.time * 4) | 0) !== ((G.time - dt) * 4 | 0)) this.updateObjective();
  }

  dispose() {
    this.ambient.stop(); this.takas?.dispose();
    G.scene.remove(this.group);
  }
}

function activateRandom(list, count) {
  const pool = [...list];
  for (const x of list) x.setActive(false);
  for (let i = 0; i < count && pool.length; i++) pool.splice((Math.random() * pool.length) | 0, 1)[0].setActive(true);
}
