// HTML overlay: prompts + hold bar, objective, subtitles, vitals, fades, title cards,
// the newspaper, pause menu and the death / escape screens.
import { Input } from './input.js';
import { Audio, Synth, Voice } from './audio.js';

const $ = (id) => document.getElementById(id);

export const HUD = {
  objective: '',
  showVitals: true,
  readingPaper: false,
  paused: false,
  bigScreen: false,
  onRetry: null,
  onQuitToTitle: null,
  _subs: [], _sub: null, _subUntil: 0,
  _fade: 1, _fadeTarget: 1, _fadeSpeed: 1,
  _red: 0, _centerUntil: 0,

  init() {
    $('pause-resume').onclick = () => this.setPaused(false);
    $('pause-restart').onclick = () => { this.setPaused(false); this.onRetry?.(); };
    $('sens').value = Input.sensitivity;
    $('sens').oninput = (e) => { Input.setSensitivity(parseFloat(e.target.value)); $('sens-val').textContent = Input.sensitivity.toFixed(2); };
    $('sens-val').textContent = Input.sensitivity.toFixed(2);
    $('big-retry').onclick = () => this.onRetry?.();
  },

  get blockGameplay() { return this.readingPaper || this.paused || this.bigScreen; },

  prompt(text, progress = -1) {
    const el = $('prompt');
    if (!text) { el.style.display = 'none'; return; }
    el.style.display = 'block';
    $('prompt-text').textContent = text;
    const bar = $('prompt-bar');
    bar.style.display = progress >= 0 ? 'block' : 'none';
    $('prompt-fill').style.width = `${Math.min(100, progress * 100)}%`;
  },
  clearPrompt() { this.prompt(null); },

  subtitle(text, seconds = 4, queue = true) {
    if (!queue) { this._subs.length = 0; this._sub = null; }
    this._subs.push({ text, seconds });
  },
  clearSubtitles() { this._subs.length = 0; this._sub = null; Voice.stop(); },
  center(text, seconds = 3) { $('center').textContent = text; this._centerUntil = performance.now() / 1000 + seconds; },
  fadeTo(alpha, seconds, color = null) {
    this._fadeTarget = alpha;
    this._fadeSpeed = seconds <= 0 ? 999 : Math.abs(alpha - this._fade) / seconds + 0.0001;
    if (color) $('fade').style.background = color;
  },
  setFade(a, color = null) { this._fade = this._fadeTarget = a; if (color) $('fade').style.background = color; },
  redFlash(a = 1) { this._red = Math.max(this._red, a); },
  title(title, sub) {
    const el = $('title');
    if (!title) { el.classList.remove('show'); return; }
    $('title-main').textContent = title; $('title-sub').textContent = sub || '';
    el.classList.add('show');
  },
  showNewspaper() {
    this.readingPaper = true;
    this._paperT = performance.now();
    $('paper').classList.add('show');
    Input.unlock();
  },
  closeNewspaper() {
    this.readingPaper = false;
    $('paper').classList.remove('show');
    Audio.play2D(Synth.click(), 0.4, 0.6);
    Input.lock();
  },
  showBig(title, sub) {
    this.bigScreen = true;
    this._subs.length = 0; this._sub = null; Voice.stop();
    $('big-title').textContent = title;
    $('big-sub').innerText = sub;
    $('big').classList.add('show');
    Input.unlock();
  },
  hideBig() { this.bigScreen = false; $('big').classList.remove('show'); },
  setPaused(p) {
    if (this.bigScreen) return;
    this.paused = p;
    $('pause').classList.toggle('show', p);
    if (Audio.ctx) p ? Audio.ctx.suspend() : Audio.ctx.resume();
    if (p) Input.unlock(); else Input.lock();
  },

  update(dt, player, flashlight) {
    const now = performance.now() / 1000;
    // fade + red flash
    this._fade += Math.sign(this._fadeTarget - this._fade) * Math.min(Math.abs(this._fadeTarget - this._fade), dt * this._fadeSpeed);
    $('fade').style.opacity = this._fade;
    this._red = Math.max(0, this._red - dt * 0.8);
    $('red').style.opacity = this._red * 0.6;

    // subtitles
    if (this.paused && this._sub) this._subUntil += dt;   // the voice is frozen too while paused
    if (this._sub && now > this._subUntil) this._sub = null;
    if (!this._sub && this._subs.length) {
      this._sub = this._subs.shift();
      let secs = this._sub.seconds;
      const v = Voice.forText(this._sub.text);   // spoken line for this subtitle
      if (v) secs = Math.max(secs, Voice.play(v.id, { radio: v.radio }) + 0.35);
      this._subUntil = now + secs;
    }
    const sub = $('subtitle');
    sub.textContent = this._sub ? this._sub.text : '';
    sub.style.display = this._sub ? 'block' : 'none';
    $('center').style.opacity = now < this._centerUntil ? 1 : 0;

    // newspaper / pause / retry keys
    if (this.readingPaper && performance.now() - this._paperT > 400 && (Input.interactDown() || Input.pauseDown() || Input.skipDown())) this.closeNewspaper();
    else if (!this.bigScreen && !this.readingPaper && Input.pauseDown()) this.setPaused(!this.paused);
    if (this.bigScreen && Input.retryDown()) this.onRetry?.();

    const gameplay = !this.bigScreen && !this.readingPaper && !$('title').classList.contains('show');
    $('objective').style.display = gameplay && this.objective ? 'block' : 'none';
    $('objective').innerText = this.objective;
    $('crosshair').style.display = gameplay && !this.paused ? 'block' : 'none';

    const vit = $('vitals');
    if (gameplay && this.showVitals && player && player.controlEnabled) {
      vit.style.display = 'block';
      $('stamina-fill').style.width = `${player.stamina01 * 100}%`;
      $('battery-fill').style.width = `${(flashlight ? flashlight.battery01 : 0) * 100}%`;
      $('battery-fill').style.background = flashlight && flashlight.battery01 < 0.15 ? '#b33' : '#d8c27a';
    } else vit.style.display = 'none';
  },
};
