// 声音：台词是 HachiMic 配的（voice/*.m4a），啵、弹簧、小碎步是现场合成的
const LINES = ['done_a', 'done_b', 'long_a', 'hang_a', 'pop_a', 'pop_b', 'panic_a', 'hug_a', 'wake_a', 'poke_a'];
let ctx, out, on = true, bufs = {}, now = null, nextAt = 0, napT = 0; const said = {};
// 没声音时把音频引擎停掉：开着不出声也一直费电
const nap = () => { clearTimeout(napT); napT = setTimeout(() => { if (now) nap(); else ctx.suspend(); }, 3000); };

function ready() {
  if (!ctx) {
    ctx = new AudioContext(); out = ctx.createGain(); out.gain.value = .7; out.connect(ctx.destination);
    for (const n of LINES) fetch(`voice/${n}.m4a`).then(r => r.ok ? r.arrayBuffer() : Promise.reject(n)).then(b => ctx.decodeAudioData(b)).then(b => { bufs[n] = b; }).catch(() => console.warn('缺台词', n));
  }
  if (ctx.state === 'suspended') ctx.resume();
  nap(); return ctx;
}
export const sound = {
  init() { ready(); },
  set on(v) { on = v; if (!v && now) { now.stop(); now = null; } },
  get on() { return on; },
  get state() { return ctx?.state; },
  get loaded() { return Object.keys(bufs).length; },
  // 说一句；说完 gap 秒内不再开口。force 打断上一句；own 秒 = 这句自己单算冷却，不受别的台词拖累（但不插嘴）
  say(names, { gap = 6, force = false, own = 0 } = {}) {
    if (!on) return false; ready();
    const t = performance.now() / 1000; if (!force && (now || (own ? t < (said[names] ?? 0) : t < nextAt))) return false;
    const have = [].concat(names).filter(n => bufs[n]); if (!have.length) return false;
    if (now) now.stop();
    const s = ctx.createBufferSource(); s.buffer = bufs[have[Math.random() * have.length | 0]]; s.connect(out); s.start();
    s.onended = () => { if (now === s) now = null; }; now = s; nextAt = t + s.buffer.duration + gap; if (own) said[names] = t + own; return true;
  },
  // 音高从 f0 滑到 f1 的小音效
  blip(f0, f1, dur = .12, vol = .16, type = 'sine') {
    if (!on) return; ready();
    const t = ctx.currentTime, o = ctx.createOscillator(), g = ctx.createGain();
    o.type = type; o.frequency.setValueAtTime(f0, t); o.frequency.exponentialRampToValueAtTime(f1, t + dur);
    g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(vol, t + .008); g.gain.exponentialRampToValueAtTime(.001, t + dur);
    o.connect(g).connect(out); o.start(t); o.stop(t + dur + .02);
  },
  pop() { this.blip(260, 980, .11, .2); },
  hop() { this.blip(330, 470, .07, .05); },
  boing() { this.blip(720, 170, .28, .16, 'triangle'); setTimeout(() => this.blip(190, 330, .16, .1, 'triangle'), 150); },
  zip() { this.blip(300, 1500, .38, .1, 'triangle'); },
};
