// Entry point: renderer + post FX, loading screen, level switching, pause / retry and the frame loop.
import * as THREE from 'three';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/addons/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';
import { ShaderPass } from 'three/addons/postprocessing/ShaderPass.js';
import { HDRLoader } from 'three/addons/loaders/HDRLoader.js';
import { Input } from './input.js';
import { HUD } from './hud.js';
import { Audio, Synth, Music, Voice } from './audio.js';
import { G, Colliders, Interactables, Noise, LightPool, tickTimers } from './world.js';
import { loadManifest, loadModels, setQuality, quality } from './assets.js';
import { Player } from './player.js';
import { IntroLevel } from './intro.js';
import { MansionLevel } from './mansion.js';

const $ = (id) => document.getElementById(id);
const MODELS = ['CrazyTakas', 'Car', 'DeadTree', 'PineTree', 'MainKey', 'MansionExterior',
  ...['ArmChair_01', 'Chandelier_02', 'GothicBed_01', 'GothicCabinet_01', 'GothicCommode_01', 'Rockingchair_01', 'Sofa_01', 'Television_01',
    'boulder_01', 'caged_hanging_light', 'cardboard_box_01', 'chemistry_set', 'covered_car', 'dead_tree_trunk', 'dining_chair_02', 'dining_table',
    'drawer_cabinet', 'gothic_coffee_table', 'industrial_microscope', 'large_iron_gate', 'medical_box', 'metal_jerrycan',
    'metal_office_desk', 'metal_tool_chest', 'old_bed_frame', 'old_gas_mask', 'old_military_crate', 'ornate_mirror_01', 'portable_generator',
    'rock_moss_set_01', 'russian_food_cans_01', 'steel_frame_shelves_01', 'trashbag', 'tree_stump_01', 'vintage_flashlight',
    'vintage_grandfather_clock_01', 'wheelchair_01', 'wooden_bookshelf_worn', 'wooden_crate_01'].map((n) => 'ph_' + n)];

// ------------------------------------------------------------------ graphics quality
// Picked with the High / Medium / Low buttons on the start screen or in the pause menu, applied live and remembered.
const QNOTE = {
  high: 'Sharpest image, soft shadows, anti-aliasing and glow. Needs a strong graphics card.',
  medium: 'Shadows and glow. Good for most computers.',
  low: 'No shadows or glow, lower resolution. Fastest.',
};
let currentQ = localStorage.getItem('ct_quality') || 'medium';
if (!QNOTE[currentQ]) currentQ = 'medium';
const pixelRatio = (q) => (q === 'high' ? Math.min(devicePixelRatio, 1.5) : q === 'medium' ? 1 : 0.75);
function showQuality() {
  document.querySelectorAll('.qrow button').forEach((b) => b.classList.toggle('on', b.dataset.q === currentQ));
  document.querySelectorAll('.qnote').forEach((n) => { n.textContent = QNOTE[currentQ]; });
}
function applyQuality(q) {
  const shadowsChange = (q === 'low') !== (currentQ === 'low');
  currentQ = q;
  localStorage.setItem('ct_quality', q);
  showQuality();
  if (!renderer) return;
  setQuality(q, renderer);
  renderer.setPixelRatio(pixelRatio(q));
  renderer.setSize(innerWidth, innerHeight);
  composer.setPixelRatio(pixelRatio(q));
  composer.setSize(innerWidth, innerHeight);
  bloom.enabled = q !== 'low';
  const samples = q === 'high' ? 4 : 0;
  for (const rt of [composer.renderTarget1, composer.renderTarget2]) if (rt.samples !== samples) { rt.samples = samples; rt.dispose(); }
  renderer.shadowMap.enabled = q !== 'low';
  if (shadowsChange) G.scene.traverse((o) => { for (const m of [].concat(o.material || [])) m.needsUpdate = true; });
  G.flashlight?.applyQuality(q);
  if (Audio.ready) Audio.play2D(Synth.click(), 0.35);
}
document.querySelectorAll('.qrow button').forEach((b) => {
  b.addEventListener('click', (e) => { e.stopPropagation(); if (b.dataset.q !== currentQ) applyQuality(b.dataset.q); });
});
showQuality();

let renderer, composer, bloom, grain, lights, level = null, playing = false;
const startAt = sessionStorage.getItem('ct_start') || 'intro';
sessionStorage.removeItem('ct_start');

function setupRenderer(q) {
  renderer = new THREE.WebGLRenderer({ antialias: false, powerPreference: 'high-performance' });
  setQuality(q, renderer);
  renderer.setPixelRatio(pixelRatio(q));
  renderer.setSize(innerWidth, innerHeight);
  renderer.shadowMap.enabled = q !== 'low';
  renderer.shadowMap.type = THREE.PCFShadowMap;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.0;
  document.body.prepend(renderer.domElement);
  G.renderer = renderer;

  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(68, innerWidth / innerHeight, 0.03, 600);
  scene.add(camera);
  G.scene = scene; G.camera = camera;

  const rt = new THREE.WebGLRenderTarget(innerWidth, innerHeight, { type: THREE.HalfFloatType, samples: q === 'high' ? 4 : 0 });
  composer = new EffectComposer(renderer, rt);
  composer.addPass(new RenderPass(scene, camera));
  bloom = new UnrealBloomPass(new THREE.Vector2(innerWidth, innerHeight), 0.55, 0.6, 0.9);
  bloom.enabled = q !== 'low';
  composer.setPixelRatio(pixelRatio(q));
  composer.addPass(bloom);
  composer.addPass(new OutputPass());
  grain = new ShaderPass({
    uniforms: { tDiffuse: { value: null }, uTime: { value: 0 }, uGrain: { value: 0.06 }, uVig: { value: 0.9 } },
    vertexShader: 'varying vec2 vUv; void main(){ vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
    fragmentShader: `uniform sampler2D tDiffuse; uniform float uTime, uGrain, uVig; varying vec2 vUv;
      float h(vec2 p){ return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
      void main(){
        vec4 c = texture2D(tDiffuse, vUv);
        vec2 d = vUv - 0.5; float v = smoothstep(0.85, 0.2, length(d) * uVig);
        c.rgb *= mix(0.35, 1.0, v);
        c.rgb += (h(vUv * 1000.0 + uTime * 61.0) - 0.5) * uGrain;
        gl_FragColor = c;
      }`,
  });
  composer.addPass(grain);

  lights = new LightPool(scene, 8, 4);

  addEventListener('resize', () => {
    camera.aspect = innerWidth / innerHeight; camera.updateProjectionMatrix();
    renderer.setSize(innerWidth, innerHeight); composer.setSize(innerWidth, innerHeight);
  });
}

async function loadSky() {
  const tex = await new HDRLoader().loadAsync('assets/sky.hdr');
  tex.mapping = THREE.EquirectangularReflectionMapping;
  const pm = new THREE.PMREMGenerator(renderer);
  G.scene.environment = pm.fromEquirectangular(tex).texture;
  tex.dispose(); pm.dispose();
}

// ------------------------------------------------------------------ levels
function clearWorld() {
  if (level) level.dispose();
  level = null;
  Colliders.clear(); Interactables.clear(); Noise.clear(); lights.clear();
  HUD.clearSubtitles(); HUD.objective = '';
  G.takas = null;
}

// shaders for everything are compiled up front (in parallel where supported), so the game doesn't stutter later
async function precompile() {
  HUD.setFade(1);
  const hidden = [];
  G.scene.traverse((o) => { if (!o.visible && !o.isLight) { hidden.push(o); o.visible = true; } });   // hidden pickups too
  try { await renderer.compileAsync(G.scene, G.camera); } catch (e) { renderer.compile(G.scene, G.camera); }
  for (const o of hidden) o.visible = false;
}

async function startIntro() {
  clearWorld();
  const l = new IntroLevel(lights, () => startMansion());
  l.build();
  await precompile();
  level = l;
  l.start();
}

async function startMansion() {
  clearWorld();
  const l = new MansionLevel(lights);
  l.build();
  await precompile();
  level = l;
  l.start();
}

function retry() {
  const won = document.getElementById('big').classList.contains('win');
  sessionStorage.setItem('ct_start', won ? 'intro' : 'mansion');
  location.reload();
}

// ------------------------------------------------------------------ boot
async function boot() {
  const q = currentQ;
  setupRenderer(q);
  Input.init(renderer.domElement);
  HUD.init();
  HUD.onRetry = retry;
  const set = (f, text) => { $('loadfill').style.width = `${Math.round(f * 100)}%`; $('loadtext').textContent = text; };
  set(0.02, 'Loading textures...');
  await loadManifest();
  await loadModels(MODELS, (f) => set(0.05 + f * 0.7, `Loading models... ${Math.round(f * 100)}%`));
  set(0.75, 'Loading sounds and voices...');
  await Audio.loadFiles((f) => set(0.75 + f * 0.17, `Loading sounds and voices... ${Math.round(f * 100)}%`));
  set(0.93, 'Loading sky...');
  try { await loadSky(); } catch (e) { console.warn('sky failed', e); }
  G.player = new Player(G.scene, G.camera);
  G.flashlight = G.player.flashlight;
  set(1, startAt === 'mansion' ? 'Ready. Back into the mansion...' : 'Ready.');
  $('play').style.display = 'inline-block';
  $('play').textContent = startAt === 'mansion' ? 'CLICK TO TRY AGAIN' : 'CLICK TO PLAY';
  $('play').onclick = () => {
    Audio.init();
    $('start').classList.remove('show');
    Input.lock();
    playing = true;
    if (startAt === 'mansion') startMansion(); else startIntro();
  };
  // re-lock the mouse when the canvas is clicked during play
  renderer.domElement.addEventListener('click', () => { if (playing && !HUD.blockGameplay) Input.lock(); });
  // losing pointer lock (ESC) during play opens the pause menu
  document.addEventListener('pointerlockchange', () => {
    if (!Input.locked && playing && !HUD.paused && !HUD.readingPaper && !HUD.bigScreen) HUD.setPaused(true);
  });
  // the browser refused to lock the mouse (needs a fresh click): pause, and the Resume click locks it for real,
  // so the mouse can turn you all the way around instead of stopping at the screen edge
  Input.onLockFail = () => {
    if (playing && !HUD.paused && !HUD.readingPaper && !HUD.bigScreen) HUD.setPaused(true);
  };
  document.addEventListener('pointerlockerror', () => setTimeout(() => { if (!Input.noLock && !Input.locked) Input.onLockFail(); }, 50));
  requestAnimationFrame(frame);
}

// ------------------------------------------------------------------ frame loop
let last = performance.now(), fpsT = 0, fpsN = 0;
function frame(now) {
  requestAnimationFrame(frame);
  const dt = Math.min(0.05, (now - last) / 1000);
  last = now;
  G.dt = dt;
  if (playing && !HUD.paused) {
    G.time += dt;
    tickTimers(dt);
    level?.update(dt);
    const camPos = G.camera.getWorldPosition(new THREE.Vector3());
    lights.update(camPos, dt);
  }
  if (playing) HUD.update(dt, G.player, G.flashlight);
  // hide the mouse cursor while actually playing (menus, the newspaper and end screens show it again)
  document.body.classList.toggle('hide-cursor', playing && !HUD.paused && !HUD.readingPaper && !HUD.bigScreen);
  if (G.camera) Audio.updateListener(G.camera);
  grain.uniforms.uTime.value = now / 1000;
  composer.render();
  Input.endFrame();
  fpsT += dt; fpsN++;
  if (fpsT > 1) { $('perf').textContent = `${Math.round(fpsN / fpsT)} fps  ${quality}`; fpsT = 0; fpsN = 0; }
}

window.CT = { G, Colliders, Interactables, Audio, Music, Voice, startMansion: () => startMansion() };   // handy in the browser console
boot().catch((e) => { console.error(e); $('loadtext').textContent = 'Failed to load: ' + e.message; });
