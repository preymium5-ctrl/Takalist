// Background dread (wind, music, heartbeat near Crazy Takas, creaks, stingers) and falling snow.
import * as THREE from 'three';
import { Audio, Synth, Music } from './audio.js';
import { G, clamp, lerp, moveTowards, rand } from './world.js';

export class Ambient {
  constructor(outdoors) {
    this.outdoors = outdoors;
    this.wind = this.drone = this.heart = null; this.chase = false;
    this.heartVol = 0; this.nextCreak = rand(8, 16); this.t = 0; this.lastStinger = -99;
  }
  start() {
    if (this.wind || !Audio.ready) return;
    this.wind = Audio.loop(Synth.wind(), { vol: this.outdoors ? 0.35 : 0.08, reverb: 0 });
    // the procedural drone is only a fallback for when the recorded music is missing
    if (!Synth.has('bgm', this.outdoors ? 'bgm_drive' : 'bgm_mansion')) this.drone = Audio.loop(Synth.drone(), { vol: this.outdoors ? 0.09 : 0.22, reverb: 0 });
    this.heart = Audio.loop(Synth.heartbeat(), { vol: 0, reverb: 0 });
  }
  stop() {
    for (const s of [this.wind, this.drone, this.heart]) s?.stop();
    this.wind = this.drone = this.heart = null;
    if (!this.outdoors) { Music.set('bgm_mansion', 0, 2); Music.set('bgm_chase', 0, 2); }
  }
  update(dt) {
    this.start();
    this.t += dt;
    const t = G.takas;
    let danger = 0;
    if (t && t.state !== 'Dormant') danger = clamp(1 - (t.distanceToPlayer - 3) / 15, 0, 1);
    if (t && t.aggressive) danger = Math.max(danger, 0.8);
    this.heartVol = moveTowards(this.heartVol, danger * 0.9, dt * 0.6);
    this.heart?.setVolume(this.heartVol, 0.2);
    this.heart?.setRate(lerp(0.9, 1.8, danger));
    this.drone?.setRate(lerp(1, 0.8, danger));
    if (!this.outdoors) {
      // mansion music, with the chase track taking over while Takas is hunting you
      const chase = !!(t && t.aggressive);
      if (chase !== this.chase || !this.musicOn) {
        this.chase = chase; this.musicOn = true;
        Music.set('bgm_mansion', chase ? 0.12 : 0.45, chase ? 0.8 : 4);
        Music.set('bgm_chase', chase ? 0.75 : 0, chase ? 0.6 : 5);
      }
    }
    if (!this.outdoors && this.t > this.nextCreak && G.camera) {
      this.nextCreak = this.t + rand(10, 25);
      const p = G.camera.getWorldPosition(new THREE.Vector3()).add(new THREE.Vector3().randomDirection().multiplyScalar(rand(4, 12)));
      Audio.play3D(Synth.creak(), p, { vol: rand(0.2, 0.45), min: 2, max: 25, pitch: rand(0.6, 1.2) });
    }
  }
  stinger() {
    if (this.t - this.lastStinger < 3) return;
    this.lastStinger = this.t;
    Audio.play2D(Synth.stinger(), 0.6);
  }
}

// ------------------------------------------------------------------ snow (a box of flakes that follows the camera)
export class Snow {
  constructor(scene, count = 4000, size = 50) {
    this.size = size;
    const pos = new Float32Array(count * 3), seed = new Float32Array(count);
    for (let i = 0; i < count; i++) {
      pos[i * 3] = Math.random() * size; pos[i * 3 + 1] = Math.random() * size * 0.5; pos[i * 3 + 2] = Math.random() * size;
      seed[i] = Math.random();
    }
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(pos, 3));
    g.setAttribute('seed', new THREE.BufferAttribute(seed, 1));
    this.mat = new THREE.ShaderMaterial({
      transparent: true, depthWrite: false,
      uniforms: { uTime: { value: 0 }, uCam: { value: new THREE.Vector3() }, uSize: { value: size }, uWind: { value: new THREE.Vector2(1.2, 0.4) }, uScale: { value: 1 } },
      vertexShader: `
        attribute float seed; uniform float uTime, uSize, uScale; uniform vec3 uCam; uniform vec2 uWind; varying float vA;
        void main(){
          vec3 p = position;
          float fall = 1.1 + seed * 0.9;
          p.y -= uTime * fall;
          p.x += uTime * uWind.x * (0.6 + seed) + sin(uTime * (0.7 + seed) + seed * 40.0) * 0.6;
          p.z += uTime * uWind.y * (0.6 + seed) + cos(uTime * (0.5 + seed) + seed * 17.0) * 0.6;
          vec3 h = vec3(uSize, uSize * 0.5, uSize);
          p = mod(p - (uCam - h * 0.5), h) + (uCam - h * 0.5);
          vec4 mv = modelViewMatrix * vec4(p, 1.0);
          gl_Position = projectionMatrix * mv;
          float d = -mv.z;
          gl_PointSize = uScale * (0.035 + seed * 0.03) * 900.0 / max(d, 0.1);
          vA = smoothstep(uSize * 0.5, uSize * 0.2, d) * smoothstep(0.2, 1.0, d);
        }`,
      fragmentShader: `
        varying float vA;
        void main(){ vec2 c = gl_PointCoord - 0.5; float a = smoothstep(0.5, 0.1, length(c)) * vA * 0.85; if (a < 0.01) discard; gl_FragColor = vec4(vec3(0.85, 0.88, 0.95), a); }`,
    });
    this.points = new THREE.Points(g, this.mat);
    this.points.frustumCulled = false;
    scene.add(this.points);
  }
  update(dt, cam) {
    this.mat.uniforms.uTime.value += dt;
    cam.getWorldPosition(this.mat.uniforms.uCam.value);
    this.mat.uniforms.uScale.value = G.renderer ? G.renderer.domElement.height / 1080 : 1;
  }
}
