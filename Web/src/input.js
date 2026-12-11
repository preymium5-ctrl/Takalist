// Keyboard + mouse (pointer lock) input, mirroring the Unity InputWrap.
const down = new Set();
const pressed = new Set();
let mouseDX = 0, mouseDY = 0;
let lmb = false, lmbPressed = false, rmbPressed = false;

export const Input = {
  sensitivity: parseFloat(localStorage.getItem('ct_sens') || '1'),
  canvas: null,

  init(canvas) {
    this.canvas = canvas;
    addEventListener('keydown', (e) => {
      if (!down.has(e.code)) pressed.add(e.code);
      down.add(e.code);
      if (['Space', 'Tab'].includes(e.code)) e.preventDefault();
    });
    addEventListener('keyup', (e) => down.delete(e.code));
    addEventListener('blur', () => down.clear());
    addEventListener('mousemove', (e) => {
      // without pointer lock (embedded previews refuse it) the mouse still looks around
      if (document.pointerLockElement === canvas || (this.noLock && e.target === canvas)) { mouseDX += e.movementX; mouseDY += e.movementY; }
    });
    addEventListener('mousedown', (e) => {
      if (e.button === 0) { lmb = true; lmbPressed = true; }
      if (e.button === 2) rmbPressed = true;
    });
    addEventListener('mouseup', (e) => { if (e.button === 0) lmb = false; });
    addEventListener('contextmenu', (e) => e.preventDefault());
  },

  get locked() { return document.pointerLockElement === this.canvas; },
  noLock: false,      // true only where pointer lock can never work (embedded previews)
  onLockFail: null,   // set by main.js: a refused lock during play opens the pause menu, whose click re-locks
  lock() {
    if (this.locked || this.noLock || !this.canvas.requestPointerLock) return;
    // Chrome refuses a lock without a fresh click, or within ~1 s of the player pressing ESC. That is temporary,
    // so keep real pointer lock and just ask for another click. Only a frame that can never lock falls back.
    const fail = (e) => {
      if (e && (e.name === 'WrongDocumentError' || e.name === 'NotSupportedError')) this.noLock = true;
      else setTimeout(() => { if (!this.noLock && !this.locked) this.onLockFail?.(); }, 0);
    };
    try {
      const r = this.canvas.requestPointerLock({ unadjustedMovement: true });
      if (r && r.catch) r.catch((e) => {
        // some systems don't support raw mouse input; retry with the normal lock
        if (e && e.name === 'NotSupportedError') {
          const r2 = this.canvas.requestPointerLock();
          if (r2 && r2.catch) r2.catch(fail);
        } else fail(e);
      });
    } catch (e) { fail(e); }
  },
  unlock() { if (this.locked) document.exitPointerLock(); },

  key: (c) => down.has(c),
  keyDown: (c) => pressed.has(c),

  move() {
    let x = 0, y = 0;
    if (down.has('KeyW') || down.has('ArrowUp')) y += 1;
    if (down.has('KeyS') || down.has('ArrowDown')) y -= 1;
    if (down.has('KeyD') || down.has('ArrowRight')) x += 1;
    if (down.has('KeyA') || down.has('ArrowLeft')) x -= 1;
    const m = Math.hypot(x, y);
    return m > 1 ? { x: x / m, y: y / m } : { x, y };
  },
  look() { const k = 0.12 * this.sensitivity; return { x: mouseDX * k, y: mouseDY * k }; },
  sprint: () => down.has('ShiftLeft') || down.has('ShiftRight'),
  crouch: () => down.has('KeyC'),
  interactHeld: () => down.has('KeyE') || lmb,
  interactDown: () => pressed.has('KeyE') || lmbPressed,
  flashlightDown: () => pressed.has('KeyF') || rmbPressed,
  pauseDown: () => pressed.has('Escape') || pressed.has('KeyP'),
  retryDown: () => pressed.has('KeyR'),
  skipDown: () => pressed.has('Space') || pressed.has('Enter'),

  /** call once at the end of every frame */
  endFrame() { pressed.clear(); mouseDX = mouseDY = 0; lmbPressed = rmbPressed = false; },
  setSensitivity(v) { this.sensitivity = v; localStorage.setItem('ct_sens', String(v)); },
};
