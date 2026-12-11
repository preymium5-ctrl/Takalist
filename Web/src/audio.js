// Sound: recorded clips (made in ElevenLabs, see Tools/process_audio.py) loaded from assets/audio,
// with the old procedural synth kept as a fallback. Web Audio does the 3D panning, echo, reverb, music and voice.
const SR = 44100;
let ctx = null, master = null, reverbIn = null, echoIn = null, musicBus = null, voiceBus = null;
const cache = new Map();

function mulberry(seed) {
  return () => {
    seed |= 0; seed = (seed + 0x6D2B79F5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
let r01 = mulberry(1234);
const rnd = () => r01() * 2 - 1;
const coef = (hz) => 1 - Math.exp(-2 * Math.PI * hz / SR);
const LP = () => { let y = 0; return (x, a) => (y += a * (x - y)); };
const tanh = Math.tanh;
const clamp01 = (x) => Math.min(1, Math.max(0, x));
const smooth = (a, b, x) => { const t = clamp01(x); return a + (b - a) * t * t * (3 - 2 * t); };
const lerp = (a, b, t) => a + (b - a) * t;
const TAU = Math.PI * 2;

function norm(d, peak = 0.95) {
  let m = 0;
  for (let i = 0; i < d.length; i++) m = Math.max(m, Math.abs(d[i]));
  if (m > 1e-6) for (let i = 0; i < d.length; i++) d[i] *= peak / m;
  return d;
}
function trimmed(d, fade) {
  const n = d.length, o = new Float32Array(n - fade);
  for (let i = 0; i < o.length; i++) o[i] = d[i];
  for (let i = 0; i < fade; i++) { const t = i / fade; o[i] = d[i] * t + d[n - fade + i] * (1 - t); }
  return o;
}
function make(name, fn) {
  if (cache.has(name)) return cache.get(name);
  const data = norm(fn());
  const buf = ctx.createBuffer(1, data.length, SR);
  buf.copyToChannel(data, 0);
  cache.set(name, buf);
  return buf;
}

const Gen = {   // procedural fallbacks, used only if a recorded clip is missing
  howl: () => make('howl', () => {
    const dur = 5.2, n = dur * SR | 0, d = new Float32Array(n);
    let p1 = 0, p2 = 0, p3 = 0; const br = LP(), body = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR, u = t / dur;
      let f = lerp(170, 430, smooth(0, 1, u * 3));
      f = lerp(f, 300, smooth(0, 1, (u - 0.55) * 2.2));
      f *= 1 + 0.018 * Math.sin(TAU * 5.3 * t) + 0.01 * rnd();
      if (u > 0.4 && u < 0.46) f *= 1.25;
      p1 += f / SR; p2 += f * 2.01 / SR; p3 += f * 3.02 / SR;
      const tone = Math.sin(TAU * p1) + 0.45 * Math.sin(TAU * p2) + 0.2 * Math.sin(TAU * p3);
      const breath = br(rnd(), coef(1800)) * 0.9;
      const env = smooth(0, 1, u * 6) * Math.pow(1 - u, 0.7);
      d[i] = body(tanh((tone * 0.8 + breath * 0.5) * env * 1.6), coef(2600));
    }
    return d;
  }),
  breath: () => make('breath', () => {
    const dur = 3.4, n = dur * SR | 0, d = new Float32Array(n);
    const a = LP(), b = LP(), g = LP(); let gph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR, cyc = t / dur;
      const inhale = Math.sin(clamp01(cyc / 0.42) * Math.PI);
      const exhale = cyc > 0.48 ? Math.sin(clamp01((cyc - 0.48) / 0.5) * Math.PI) : 0;
      const nz = rnd();
      const hiss = a(nz, coef(1400)) - b(nz, coef(250));
      gph += (55 + 8 * Math.sin(t * 13)) / SR;
      const growl = Math.sign(Math.sin(TAU * gph)) * 0.25 * exhale;
      d[i] = tanh((hiss * (inhale * 0.7 + exhale) + g(growl * (0.6 + 0.4 * r01()), coef(500))) * 2.2);
    }
    return d;
  }),
  scream: () => make('scream', () => {
    const dur = 2.6, n = dur * SR | 0, d = new Float32Array(n);
    const ph = [0, 0, 0, 0, 0], det = [1, 1.013, 0.987, 2.02, 1.51]; const ns = LP(), out = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR, u = t / dur;
      const f = lerp(520, 980, smooth(0, 1, u * 2.5)) * (1 + 0.06 * Math.sin(TAU * 9 * t)) * (1 + 0.03 * rnd());
      let s = 0;
      for (let k = 0; k < 5; k++) { ph[k] += f * det[k] / SR; s += 2 * (ph[k] - Math.floor(ph[k] + 0.5)) * (k < 3 ? 0.35 : 0.18); }
      s += ns(rnd(), coef(4000)) * 0.8;
      const env = smooth(0, 1, u * 14) * Math.pow(1 - u, 0.5);
      d[i] = out(tanh(s * env * 3.5), coef(5200));
    }
    return d;
  }),
  heavyStep: () => make('hstep', () => {
    const n = 0.45 * SR | 0, d = new Float32Array(n); const l = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const thump = Math.sin(TAU * (70 - 30 * t) * t) * Math.exp(-t * 12);
      const creak = Math.sin(TAU * (300 + 80 * Math.sin(t * 30)) * t) * Math.exp(-t * 9) * 0.15;
      d[i] = thump + l(rnd(), coef(900)) * Math.exp(-t * 18) * 1.2 + creak;
    }
    return d;
  }),
  step: (v) => make('step' + v, () => {
    const r = mulberry(v * 77 + 3), n = 0.22 * SR | 0, d = new Float32Array(n); const l = LP(), h = LP();
    const cut = 1200 + v * 260;
    for (let i = 0; i < n; i++) {
      const t = i / SR, x = r() * 2 - 1;
      const env = Math.exp(-t * 35) + 0.3 * Math.exp(-Math.pow((t - 0.05) * 60, 2));
      d[i] = (l(x, coef(cut)) - h(x, coef(120)) * 0.5) * env + Math.sin(TAU * 90 * t) * Math.exp(-t * 40) * 0.4;
    }
    return d;
  }),
  snowStep: (v) => make('snow' + v, () => {
    const r = mulberry(v * 31 + 9), n = 0.3 * SR | 0, d = new Float32Array(n); const l = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const crunch = (r() < 0.08 ? 1 : 0.15) * (r() * 2 - 1);
      d[i] = l(crunch, coef(3500)) * Math.sin(clamp01(t / 0.25) * Math.PI);
    }
    return d;
  }),
  heartbeat: () => make('heart', () => {
    const n = 0.9 * SR | 0, d = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR, t2 = t - 0.28;
      const lub = Math.sin(TAU * 55 * t) * Math.exp(-t * 22);
      const dub = t2 > 0 ? Math.sin(TAU * 48 * t2) * Math.exp(-t2 * 26) * 0.75 : 0;
      d[i] = tanh((lub + dub) * 2);
    }
    return d;
  }),
  click: () => make('click', () => {
    const n = 0.06 * SR | 0, d = new Float32Array(n);
    for (let i = 0; i < n; i++) { const t = i / SR; d[i] = (rnd() * 0.6 + Math.sin(TAU * 2400 * t)) * Math.exp(-t * 120); }
    return d;
  }),
  pickup: () => make('pickup', () => {
    const n = 0.5 * SR | 0, d = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const clank = Math.sin(TAU * 410 * t) * 0.6 + Math.sin(TAU * 1130 * t) * 0.35 + Math.sin(TAU * 2210 * t) * 0.2;
      d[i] = clank * Math.exp(-t * 9) + rnd() * Math.exp(-t * 60) * 0.5;
    }
    return d;
  }),
  keyJingle: () => make('keys', () => {
    const n = 0.8 * SR | 0, d = new Float32Array(n);
    for (let k = 0; k < 6; k++) {
      const start = (0.04 + k * 0.09 + r01() * 0.04) * SR | 0, f = 2500 + r01() * 2500;
      for (let i = start; i < n; i++) { const t = (i - start) / SR; d[i] += Math.sin(TAU * f * t) * Math.exp(-t * 25) * 0.5; }
    }
    return d;
  }),
  pour: () => make('pour', () => {
    const dur = 2.6, n = dur * SR | 0, d = new Float32Array(n); const l = LP();
    for (let i = 0; i < n; i++) { const t = i / SR; d[i] = l(rnd(), coef(700)) * 0.5 * Math.sin(clamp01(t / dur) * Math.PI); }
    for (let k = 0; k < 22; k++) {
      const start = r01() * (n - SR * 0.2) | 0, f0 = 180 + r01() * 260;
      for (let i = 0; i < 0.12 * SR; i++) { const t = i / SR; d[start + i] += Math.sin(TAU * (f0 + 900 * t) * t) * Math.exp(-t * 30) * 0.6; }
    }
    return d;
  }),
  doorSlam: () => make('slam', () => {
    const n = 2 * SR, d = new Float32Array(n); const l = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const boom = Math.sin(TAU * (60 - 15 * t) * t) * Math.exp(-t * 4);
      const crack = l(rnd(), coef(1500)) * Math.exp(-t * 14);
      const rattle = rnd() * Math.exp(-Math.abs(t - 0.15) * 25) * 0.3;
      d[i] = tanh((boom * 1.5 + crack * 1.4 + rattle) * 1.5);
    }
    return d;
  }),
  unlock: () => make('unlock', () => {
    const n = 1.4 * SR | 0, d = new Float32Array(n);
    for (const h of [0.05, 0.32, 0.38, 0.85]) {
      const start = h * SR | 0;
      for (let i = start; i < n; i++) { const t = (i - start) / SR; d[i] += (Math.sin(TAU * 820 * t) * 0.5 + rnd() * 0.5) * Math.exp(-t * 45); }
    }
    return d;
  }),
  powerUp: () => make('powerup', () => {
    const n = 2.2 * SR | 0, d = new Float32Array(n); let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR, f = 50 + 70 * smooth(0, 1, t / 1.6);
      ph += f / SR;
      const hum = Math.sin(TAU * ph) + 0.4 * Math.sin(2 * TAU * ph) + 0.15 * rnd();
      const clunk = i < SR / 8 ? rnd() * Math.exp(-t * 40) * 2 : 0;
      d[i] = (hum * clamp01(t * 3) * (1 - smooth(0, 1, (t - 1.6) / 0.6)) + clunk) * 0.6;
    }
    return d;
  }),
  generatorLoop: () => make('genloop', () => {
    const n = 2 * SR, d = new Float32Array(n + 2205); const l = LP(), m = LP();
    for (let i = 0; i < d.length; i++) {
      const t = i / SR, cyc = t * 30, p = cyc - Math.floor(cyc);
      const pulse = Math.exp(-p * 9) * (0.8 + 0.2 * Math.sin(t * 3.1)), nz = rnd();
      const s = pulse * (0.7 + 0.6 * l(nz, coef(500))) + m(nz, coef(3000)) * 0.25 + Math.sin(TAU * 120 * t) * 0.18 + Math.sin(TAU * 240 * t) * 0.08;
      d[i] = tanh(s * 1.8);
    }
    return trimmed(d, 2205);
  }),
  generatorStart: () => make('genstart', () => {
    const dur = 3.2, n = dur * SR | 0, d = new Float32Array(n); const l = LP(); let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const cord = t < 0.5 ? l(rnd(), coef(600 + t * 6000)) * Math.sin(t / 0.5 * Math.PI) * 0.8 : 0;
      const f = t < 1.4 ? 8 + t * 6 : lerp(16, 30, clamp01((t - 1.4) / 1.2));
      ph += f / SR;
      const p = ph - Math.floor(ph), miss = t < 1.4 && Math.sin(t * 37) > 0.3;
      const pulse = t > 0.55 && !miss ? Math.exp(-p * 10) : 0;
      d[i] = tanh((cord + pulse * (0.8 + 0.4 * rnd())) * 1.8);
    }
    return d;
  }),
  carEngine: () => make('car', () => {
    const n = 2 * SR, d = new Float32Array(n + 2205); const l = LP(), r = LP();
    for (let i = 0; i < d.length; i++) {
      const t = i / SR;
      const s = Math.sin(TAU * 40 * t) * 0.6 + Math.sin(TAU * 80 * t) * 0.3 + l(rnd(), coef(220)) * 0.9 + r(rnd(), coef(1200)) * 0.12;
      d[i] = tanh(s * 1.3);
    }
    return trimmed(d, 2205);
  }),
  engineDie: () => make('cardie', () => {
    const dur = 2.6, n = dur * SR | 0, d = new Float32Array(n); let ph = 0; const l = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR, f = lerp(40, 6, t / dur);
      ph += f / SR;
      const p = ph - Math.floor(ph), pulse = Math.sin(t * 23) > 0.1 ? 0 : Math.exp(-p * 7);
      d[i] = tanh((pulse + l(rnd(), coef(300)) * 0.3) * (1 - t / dur) * 2);
    }
    return d;
  }),
  wind: () => make('wind', () => {
    const n = 8 * SR + SR, d = new Float32Array(n); const a = LP(), b = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR, gust = 0.55 + 0.45 * Math.sin(t * 0.7) * Math.sin(t * 0.23 + 1), x = rnd();
      const lo = a(x, coef(250 + 500 * gust)), whistle = b(x, coef(1800)) - lo;
      d[i] = lo * gust + whistle * 0.15 * gust * gust;
    }
    return trimmed(d, SR);
  }),
  drone: () => make('drone', () => {
    const n = 10 * SR + SR, d = new Float32Array(n); const l = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      d[i] = Math.sin(TAU * 41.2 * t) * 0.5 + Math.sin(TAU * 43.65 * t) * 0.4
        + Math.sin(TAU * 61.7 * t) * 0.25 * (0.5 + 0.5 * Math.sin(t * 0.4)) + l(rnd(), coef(120)) * 0.6;
    }
    return trimmed(d, SR);
  }),
  stinger: () => make('sting', () => {
    const dur = 2.5, n = dur * SR | 0, d = new Float32Array(n), fs = [311, 329.6, 466, 493.9, 622, 77.8];
    for (let i = 0; i < n; i++) {
      const t = i / SR; let s = 0;
      for (const f of fs) s += Math.sin(TAU * f * t * (1 + 0.002 * Math.sin(t * 40)));
      d[i] = tanh((s + rnd() * 0.8) * 0.6) * Math.exp(-t * 1.4);
    }
    return d;
  }),
  radioStatic: () => make('static', () => {
    const fade = SR / 2, n = 4 * SR + fade, d = new Float32Array(n); const l = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR, crackle = r01() < 0.002 ? rnd() * 4 : 0;
      d[i] = (l(rnd(), coef(4000)) * 0.5 + crackle) * (0.7 + 0.3 * Math.sin(t * 2.3));
    }
    return trimmed(d, fade);
  }),
  radioVoice: (seconds, seed) => make('voice' + seed + '_' + seconds.toFixed(1), () => {
    const r = mulberry(seed), n = seconds * SR | 0, d = new Float32Array(n);
    let ph = 0, syl = 0, sylLen = 0.18, f1 = 600, f2 = 1200; const a = LP(), b = LP(), hp = LP();
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      syl += 1 / SR;
      if (syl > sylLen) { syl = 0; sylLen = 0.1 + r() * 0.18; f1 = 350 + r() * 500; f2 = 900 + r() * 1400; }
      ph += (115 + 18 * Math.sin(t * 2.1) + 10 * Math.sin(t * 7.7)) / SR;
      const glottal = 2 * (ph - Math.floor(ph + 0.5));
      const env = Math.sin(clamp01(syl / sylLen) * Math.PI);
      const pause = Math.sin(t * 1.3 + seed) > 0.85 ? 0.1 : 1;
      let s = a(glottal, coef(f1)) * 0.8 + b(glottal, coef(f2)) * 0.4;
      s -= hp(s, coef(300));
      d[i] = tanh(s * env * pause * 3) * 0.8 + (r() * 2 - 1) * 0.04;
    }
    return d;
  }),
  creak: () => make('creak', () => {
    const dur = 1.6, n = dur * SR | 0, d = new Float32Array(n); let ph = 0;
    for (let i = 0; i < n; i++) {
      const t = i / SR, f = 180 + 120 * Math.sin(t * 2.5) + 40 * Math.sin(t * 17);
      ph += f / SR;
      d[i] = Math.sign(Math.sin(TAU * ph)) * 0.3 * (Math.sin(t * 90) > 0.6 ? 1 : 0.3) * Math.sin(t / dur * Math.PI);
    }
    return d;
  }),
};

// ------------------------------------------------------------------ recorded clips
// assets/audio/manifest.json lists every clip: { sfx: {name: seconds}, bgm: {...}, vo: {...} }.
// Takes of the same sound are named base_1, base_2 ... and one is picked at random each time.
const files = new Map();      // 'sfx/howl' -> AudioBuffer
const takes = new Map();      // 'sfx/step_wood' -> ['sfx/step_wood_1', ...]
const pick = (kind, base) => {
  const list = takes.get(kind + '/' + base);
  return list?.length ? files.get(list[(Math.random() * list.length) | 0]) : null;
};
const nth = (kind, base, i) => {
  const list = takes.get(kind + '/' + base);
  return list?.length ? files.get(list[i % list.length]) : null;
};

// Every sound the game asks for. Recorded clip first, procedural fallback second.
export const Synth = {
  howl: () => pick('sfx', 'howl') || Gen.howl(),
  breath: () => pick('sfx', 'breath_loop') || Gen.breath(),
  panting: () => pick('sfx', 'panting_loop') || Gen.breath(),
  scream: () => pick('sfx', 'scream') || Gen.scream(),
  heavyStep: () => pick('sfx', 'heavy_step') || Gen.heavyStep(),
  step: (v) => nth('sfx', 'step_wood', v) || Gen.step(v % 4),
  snowStep: (v) => nth('sfx', 'snow_step', v) || Gen.snowStep(v % 4),
  heartbeat: () => pick('sfx', 'heartbeat_loop') || Gen.heartbeat(),
  click: () => pick('sfx', 'click') || Gen.click(),
  pickup: () => pick('sfx', 'pickup') || Gen.pickup(),
  keyJingle: () => pick('sfx', 'key_jingle') || Gen.keyJingle(),
  pour: () => pick('sfx', 'pour') || Gen.pour(),
  doorSlam: () => pick('sfx', 'door_slam') || Gen.doorSlam(),
  carDoor: () => pick('sfx', 'car_door') || Gen.doorSlam(),
  unlock: () => pick('sfx', 'unlock') || Gen.unlock(),
  powerUp: () => pick('sfx', 'power_up') || Gen.powerUp(),
  generatorLoop: () => pick('sfx', 'generator_loop') || Gen.generatorLoop(),
  generatorStart: () => pick('sfx', 'generator_start') || Gen.generatorStart(),
  hum: () => pick('sfx', 'hum_loop') || Gen.generatorLoop(),
  carEngine: () => pick('sfx', 'car_engine_loop') || Gen.carEngine(),
  engineDie: () => pick('sfx', 'engine_die') || Gen.engineDie(),
  wind: () => pick('sfx', 'wind_loop') || Gen.wind(),
  drone: () => Gen.drone(),
  stinger: () => pick('sfx', 'stinger') || Gen.stinger(),
  radioStatic: () => pick('sfx', 'radio_static_loop') || Gen.radioStatic(),
  radioVoice: (seconds, seed) => Gen.radioVoice(seconds, seed),
  creak: () => pick('sfx', 'creak') || Gen.creak(),
  /** true when a recorded take exists for kind/base (e.g. 'bgm', 'bgm_chase') */
  has: (kind, base) => !!takes.get(kind + '/' + base)?.length,
};

// ------------------------------------------------------------------ playback
export const Audio = {
  get ready() { return !!ctx; },
  get ctx() { return ctx; },
  get master() { return master; },

  /** Make the (still suspended) context early so clips can be decoded during the loading screen. */
  create() {
    if (ctx) return;
    ctx = new (window.AudioContext || window.webkitAudioContext)();
    this._graph();
  },

  async loadFiles(onProgress) {
    this.create();
    let man;
    try { man = await (await fetch('assets/audio/manifest.json')).json(); } catch (e) { console.warn('no audio manifest, using synth', e); return; }
    const names = [];
    for (const kind of ['sfx', 'bgm', 'vo']) for (const n of Object.keys(man[kind] || {})) names.push(kind + '/' + n);
    let done = 0;
    await Promise.all(names.map(async (key) => {
      try {
        const data = await (await fetch(`assets/audio/${key}.mp3`)).arrayBuffer();
        files.set(key, await ctx.decodeAudioData(data));
        const base = key.replace(/_\d+$/, '');
        if (!takes.has(base)) takes.set(base, []);
        takes.get(base).push(key);
      } catch (e) { console.warn('audio failed', key, e); }
      onProgress?.(++done / names.length);
    }));
    for (const l of takes.values()) l.sort();
  },
  clip(key) { return files.get(key) || null; },

  /** Called from the first click: unlocks the context. */
  init() {
    this.create();
    ctx.resume();
    if (this._warm) return;
    this._warm = true;
    // build procedural fallbacks only for sounds that have no recording
    for (const k of Object.keys(Synth)) if (!['radioVoice', 'step', 'snowStep', 'has', 'drone'].includes(k)) Synth[k]();
    for (let v = 0; v < 4; v++) { Synth.step(v); Synth.snowStep(v); }
  },

  _graph() {
    master = ctx.createGain();
    master.gain.value = 0.9;
    const comp = ctx.createDynamicsCompressor();
    master.connect(comp).connect(ctx.destination);
    // shared big-space reverb
    const conv = ctx.createConvolver();
    const len = ctx.sampleRate * 3.2, ir = ctx.createBuffer(2, len, ctx.sampleRate);
    for (let c = 0; c < 2; c++) {
      const ch = ir.getChannelData(c);
      for (let i = 0; i < len; i++) ch[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, 3.2);
    }
    conv.buffer = ir;
    reverbIn = ctx.createGain(); reverbIn.gain.value = 0.5;
    reverbIn.connect(conv).connect(master);
    // shared long echo (the far-away howl)
    echoIn = ctx.createGain();
    const delay = ctx.createDelay(2), fb = ctx.createGain(), lp = ctx.createBiquadFilter();
    delay.delayTime.value = 0.42; fb.gain.value = 0.45; lp.type = 'lowpass'; lp.frequency.value = 2200;
    echoIn.connect(delay); delay.connect(lp).connect(fb).connect(delay); lp.connect(master); lp.connect(reverbIn);
    // music and voice buses
    musicBus = ctx.createGain(); musicBus.gain.value = 1; musicBus.connect(master);
    voiceBus = ctx.createGain(); voiceBus.gain.value = 1.15; voiceBus.connect(master);
  },

  setMasterVolume(v) { if (master) master.gain.value = v; },
  /** pull the music down for a moment (a howl) and bring it back */
  duckMusic(k, secs) {
    if (!ctx || !musicBus) return;
    const g = musicBus.gain, t = ctx.currentTime;
    g.cancelScheduledValues(t); g.setValueAtTime(g.value, t);
    g.linearRampToValueAtTime(k, t + 0.4);
    g.setValueAtTime(k, t + Math.max(0.5, secs * 0.7));
    g.linearRampToValueAtTime(1, t + Math.max(1.5, secs + 1.2));
  },

  updateListener(camera) {
    if (!ctx) return;
    const l = ctx.listener, p = camera.getWorldPosition(_v), t = ctx.currentTime;
    camera.getWorldDirection(_f);
    _u.set(0, 1, 0).applyQuaternion(camera.getWorldQuaternion(_q));
    if (l.positionX) {
      l.positionX.setTargetAtTime(p.x, t, 0.02); l.positionY.setTargetAtTime(p.y, t, 0.02); l.positionZ.setTargetAtTime(p.z, t, 0.02);
      l.forwardX.value = _f.x; l.forwardY.value = _f.y; l.forwardZ.value = _f.z;
      l.upX.value = _u.x; l.upY.value = _u.y; l.upZ.value = _u.z;
    } else {
      l.setPosition(p.x, p.y, p.z); l.setOrientation(_f.x, _f.y, _f.z, _u.x, _u.y, _u.z);
    }
  },

  _chain(buffer, { pos = null, vol = 1, min = 1, max = 25, pitch = 1, echo = false, reverb = 0.12, loop = false } = {}) {
    const src = ctx.createBufferSource();
    src.buffer = buffer; src.loop = loop; src.playbackRate.value = pitch;
    const gain = ctx.createGain(); gain.gain.value = vol;
    src.connect(gain);
    let panner = null, out = gain;
    if (pos) {
      panner = ctx.createPanner();
      panner.panningModel = 'HRTF'; panner.distanceModel = 'inverse';
      panner.refDistance = min; panner.maxDistance = max; panner.rolloffFactor = 1.2;
      setPannerPos(panner, pos);
      gain.connect(panner); out = panner;
    }
    out.connect(master);
    if (reverb > 0) { const s = ctx.createGain(); s.gain.value = reverb; out.connect(s).connect(reverbIn); }
    if (echo) { const s = ctx.createGain(); s.gain.value = 0.8; out.connect(s).connect(echoIn); }
    return { src, gain, panner };
  },

  play3D(buffer, pos, opts = {}) {
    if (!ctx || !buffer) return null;
    const h = this._chain(buffer, { ...opts, pos });
    h.src.start();
    return h;
  },
  play2D(buffer, vol = 1, pitch = 1, opts = {}) {
    if (!ctx || !buffer) return null;
    const h = this._chain(buffer, { ...opts, vol, pitch, pos: null });
    h.src.start();
    return h;
  },
  loop(buffer, { pos = null, vol = 1, min = 1, max = 25, pitch = 1, reverb = 0.1, randomStart = true } = {}) {
    if (!ctx || !buffer) return null;
    const h = this._chain(buffer, { pos, vol, min, max, pitch, reverb, loop: true });
    h.src.start(0, randomStart ? Math.random() * buffer.duration * 0.9 : 0);
    return {
      ...h,
      setPos(p) { if (h.panner) setPannerPos(h.panner, p); },
      setVolume(v, ramp = 0.08) { h.gain.gain.setTargetAtTime(Math.max(0, v), ctx.currentTime, ramp); },
      setRate(r) { h.src.playbackRate.setTargetAtTime(r, ctx.currentTime, 0.1); },
      stop() { try { h.src.stop(); } catch (e) { /* already stopped */ } },
    };
  },
};

function setPannerPos(p, v) {
  if (p.positionX) { p.positionX.value = v.x; p.positionY.value = v.y; p.positionZ.value = v.z; }
  else p.setPosition(v.x, v.y, v.z);
}

import { Vector3, Quaternion } from 'three';
const _v = new Vector3(), _f = new Vector3(), _u = new Vector3(), _q = new Quaternion();

// ------------------------------------------------------------------ music (looping beds that cross-fade)
export const Music = {
  tracks: new Map(),   // base name -> { src, gain, vol }
  /** Fade track `base` (bgm_drive / bgm_mansion / bgm_chase) to `vol` over about `fade` seconds. */
  set(base, vol, fade = 2) {
    if (!ctx || this.ended) return;
    let t = this.tracks.get(base);
    if (!t) {
      if (vol <= 0) return;
      const buf = pick('bgm', base);
      if (!buf) return;
      const src = ctx.createBufferSource(); src.buffer = buf; src.loop = true;
      const gain = ctx.createGain(); gain.gain.value = 0;
      src.connect(gain).connect(musicBus);
      src.start(0, Math.random() * buf.duration * 0.5);
      t = { src, gain, vol: 0 }; this.tracks.set(base, t);
    }
    if (Math.abs(t.vol - vol) < 0.004) return;
    t.vol = vol;
    t.gain.gain.cancelScheduledValues(ctx.currentTime);
    t.gain.gain.setTargetAtTime(vol, ctx.currentTime, Math.max(0.02, fade / 3));
  },
  /** Fade everything out for good (death / escape). Later set() calls are ignored until the page reloads. */
  stopAll(fade = 1.5) {
    if (!ctx) return;
    this.ended = true;
    for (const t of this.tracks.values()) {
      t.gain.gain.cancelScheduledValues(ctx.currentTime);
      t.gain.gain.setTargetAtTime(0, ctx.currentTime, Math.max(0.02, fade / 3));
      const s = t.src; setTimeout(() => { try { s.stop(); } catch (e) { /* done */ } }, fade * 1000 + 600);
    }
    this.tracks.clear();
  },
};

// ------------------------------------------------------------------ voice acting
// Subtitle text -> recorded line (assets/audio/vo/<id>.mp3). Radio lines are played through a tinny radio filter.
const LINES = {
  "...police are still searching the forest after another disappearance this week...": 'radio_1',
  '...the suspect, known only as "Crazy Takas", was born in Cabanatuan City, in the Philippines...': 'radio_2',
  '...taken as a boy, reportedly for illegal human experiments in Russia. Doctors who examined the site...': 'radio_3',
  '...he is heavyset, wears pink glasses, and is extremely dangerous. Do not approach him...': 'radio_4',
  '...if you hear howling in the woods, leave the area immedi--': 'radio_5',
  "...and the signal's gone. Perfect.": 'p_signal',
  'What... was that?': 'p_what',
  'No, no, no... come on!': 'p_nonono',
  'Dead. In the middle of nowhere, in a blizzard.': 'p_dead',
  "There's a house up there. Maybe someone has a phone.": 'p_house',
  "Something's pinned next to the door... a newspaper?": 'p_paper',
  "Cabanatuan... Russia... experiments. That's the guy from the radio.": 'p_cabanatuan',
  'And this is the house in the photo. I should NOT be here.': 'p_photo',
  "But the car is dead and I'll freeze out here. I need a phone.": 'p_freeze',
  'The door slammed shut behind me...': 'p_slammed',
  'Locked. And the lock panel is dead - no power at all.': 'p_locked',
  "Three generators keep this place running. I'll need gasoline. Lots of it.": 'p_three',
  'Gasoline. Two of these should run one generator.': 'p_gas',
  "It's full. Now pull the cord... it's going to be loud.": 'p_full',
  'That noise... he definitely heard that.': 'p_heard',
  'Two down. He sounds angrier every time.': 'p_twodown',
  "Power's back - the main door lock just came on.": 'p_power',
  'Now I need the main key. It has to be in one of the rooms.': 'p_keyneed',
  'The main key! Now get to the front door. Run.': 'p_keygot',
  'A battery. The flashlight will last a bit longer.': 'p_battery',
  'Every winter, someone disappears on this road. The police never find them. Tonight, the snow is falling... and something in the woods is awake.': 'n_intro',
};

export const Voice = {
  current: null,
  /** recorded line for a subtitle, or null */
  forText(text) {
    const radio = text.startsWith('RADIO:');
    const id = LINES[radio ? text.slice(6).trim() : text.trim()];
    return id && files.has('vo/' + id) ? { id, radio } : null;
  },
  duration(id) { return files.get('vo/' + id)?.duration || 0; },
  /** Play a line on the voice bus (one at a time). Returns its length in seconds (0 if missing). */
  play(id, { radio = false, vol = 1 } = {}) {
    const buf = files.get('vo/' + id);
    if (!ctx || !buf) return 0;
    this.stop();
    const src = ctx.createBufferSource(); src.buffer = buf;
    const gain = ctx.createGain(); gain.gain.value = vol;
    let node = src;
    if (radio) {
      const hp = ctx.createBiquadFilter(); hp.type = 'highpass'; hp.frequency.value = 480;
      const lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = 3200;
      const sh = ctx.createWaveShaper(), curve = new Float32Array(1024);
      for (let i = 0; i < 1024; i++) { const x = i / 511.5 - 1; curve[i] = Math.tanh(x * 2.2) / Math.tanh(2.2); }
      sh.curve = curve;
      node.connect(hp); hp.connect(lp); lp.connect(sh); node = sh;
      gain.gain.value = vol * 0.8;
    }
    node.connect(gain).connect(voiceBus);
    src.start();
    this.current = src;
    src.onended = () => { if (this.current === src) this.current = null; };
    return buf.duration;
  },
  stop() { try { this.current?.stop(); } catch (e) { /* done */ } this.current = null; },
};
