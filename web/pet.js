import { GL } from './gl.js';
import { Body } from './body.js';
import { Brain, METER, GROWS, clock } from './brain.js';
import { Toy } from './toy.js';
import { sound } from './sound.js';
import { ui } from './ui.js';
import { noodleMesh, sitRows, shadowRows, shadowCanvas, zCanvas, zRows } from './draw.js';
import { SKINS, loadSkin, dropSkin } from './skins.js';

const host = window.webkit?.messageHandlers?.pet ?? window.chrome?.webview;     // macOS / Windows 外壳，见 BRIDGE.md
const post = m => host?.postMessage(m);
if (!host) document.body.classList.add('preview');
const canvas = document.getElementById('c'), gl = new GL(canvas), shadow = gl.texture(shadowCanvas()), zed = gl.texture(zCanvas());

const store = { raw: k => { try { return localStorage.getItem(k); } catch { return null; } }, get: k => +store.raw(k) || 0, set: (k, v) => { try { localStorage.setItem(k, typeof v === 'string' ? v : +v); } catch { } } };
let cfg = await loadSkin(gl, store.raw('skin')).catch(() => loadSkin(gl, SKINS[0]));
let size = store.get('size') || 1, best = store.get('best'), sS, sN, body, toy, W, H;
let time = 0, happy = 0, blink = 3, tagT = 0, rec = 0, press = null, mouse = { x: -999, y: -999 }, see = false, touchT = 0, near = false;
const brain = new Brain({ say: (n, o) => sound.say(n, o), bubble: (...a) => ui.bubble(...a) });
sound.on = !store.get('muted'); brain.grow = GROWS.includes(store.raw('grow')) ? store.raw('grow') : store.get('alone') ? 'none' : 'little';     // alone 是 0.2 的"不跟着变长"

function build() {
  const old = body, on = toy?.on; W = innerWidth; H = innerHeight; const n = cfg.noodle, s = cfg.sit;
  sS = 150 * size / (s.foot - s.top); sN = sS * cfg.headRatio;                   // 两套图的头一样大
  body = new Body({ nat: (n.foot - n.pit) * sN, sitH: (s.foot - s.top) * sS, half: n.bodyW * sN / 2, head: n.pit * sN, side: n.headW * sN * .62 });
  if (old && Math.abs(old.F.x - old.wall()) > 24) body.F.x = old.F.x; else if (old) { body.w = W; body.F.x = body.wall(old.F.x / old.w * W); } body.setWorld(W, H - 6);   // 换分辨率后，靠墙的还靠墙
  toy = new Toy(cfg.toy, 118 * size / (cfg.toy.foot - cfg.toy.ring)); if (on) toy.show(mouse.x, mouse.y);
}
addEventListener('resize', build); build();
const paw = () => (cfg.reach.pit - cfg.reach.top) * sN;
const state = () => post({ type: 'state', muted: !sound.on, follow: brain.grow !== 'none', grow: brain.grow, toy: toy.on, asleep: brain.asleep, skin: cfg.skin, size });

// ---- 命中区：告诉外壳哪里能点，其余地方鼠标直接穿过去 ----
const headBox = () => { const hw = cfg.noodle.headW * sN, h = body.dim.head, up = body.grow?.track.hanging(body.grow.L); return [body.H.x - hw / 2, up ? body.H.y - h * .2 : body.H.y - h, hw, h * 1.2]; };
function rects() {
  if (body.mode === 'sit') { const c = brain.asleep ? cfg.sleep : cfg.sit, h = (c.foot - c.top) * sS * body.q, w = c.bodyW * sS; return [[body.F.x - w / 2, body.F.y - h, w, h]]; }
  if (body.grow) return [headBox()];                                            // 干活时只有头能抓，身子不挡鼠标
  const bw = cfg.noodle.bodyW * sN, r = [headBox()];
  for (let i = 0; i < 6; i++) { const t = (i + .5) / 6, x = body.H.x + (body.F.x - body.H.x) * t, y = body.H.y + (body.F.y - body.H.y) * t, h = body.len / 6; r.push([x - bw / 2, y - h / 2 - 2, bw, h + 4]); }
  return r;
}
const inside = (x, y, r) => x >= r[0] && x <= r[0] + r[2] && y >= r[1] && y <= r[1] + r[3];
const hit = (x, y) => rects().some(r => inside(x, y, r));
let last = '', lastWant = null;
function report() {
  const r = rects().map(a => a.map(v => Math.round(v / 2) * 2)), k = JSON.stringify(r); if (k !== last) { last = k; post({ type: 'hit', rects: r }); }
  const w = toy.on ? 16 : body.mode === 'grow' ? 100 : 0; if (w !== lastWant) { lastWant = w; post({ type: 'want', pointer: w > 0, every: w }); }
  // 干活时光标碰到长身子：变透明，不挡你看东西
  let s = false; if (body.grow && !press && !hit(mouse.x, mouse.y)) { const T = body.grow.track, R = body.dim.half + 26; for (let l = 0; l < body.grow.L && !s; l += 30) { const p = T.at(l, body.grow.t); s = Math.hypot(p[0] - mouse.x, p[1] - mouse.y) < R; } }
  if (s !== see) { see = s; document.body.classList.toggle('see', s); }
}

// ---- 鼠标 ----
addEventListener('mousedown', e => {
  if (e.button || !hit(e.clientX, e.clientY)) return;
  sound.init(); touchT = 4; press = { x: e.clientX, y: e.clientY, moved: false, slept: brain.asleep, tall: !!body.grow && !body.grow.back }; brain.wake(true);
  if (!press.tall) body.grab(e.clientX, e.clientY);                             // 长着的时候：点一下是收起来，按住拖才是拎
  document.body.classList.add('grabbing'); wake();
});
addEventListener('mousemove', e => {
  mouse = { x: e.clientX, y: e.clientY }; document.body.classList.toggle('hover', hit(mouse.x, mouse.y)); if (toy.on) wake();
  if (!press) return;
  if (!press.moved && Math.hypot(mouse.x - press.x, mouse.y - press.y) > 5) {
    press.moved = true;
    if (press.tall) body.grab(press.x, press.y);
  }
  body.drag(mouse.x, mouse.y); wake();
});
const up = e => {
  if (!press) return;
  if (!press.moved && body.mode === 'sit') { happy = 1.6; body.poke(); sound.hop(); if (!press.slept) sound.say('poke_a', { gap: 12 }); }
  // 按下时在工作才允许下拖收起。用松手时的总位移判断，上拎和横移仍是普通拖拽。
  if (press.tall) {
    const down = e.type === 'mouseup' && e.clientY - press.y > Math.max(5, Math.abs(e.clientX - press.x));
    if (!press.moved || down) brain.tuck();
  }
  press = null; body.release(); document.body.classList.remove('grabbing'); wake();
};
addEventListener('mouseup', up); addEventListener('blur', up);
addEventListener('contextmenu', e => { e.preventDefault(); if (hit(e.clientX, e.clientY)) { state(); post({ type: 'menu' }); } });

// ---- 一帧 ----
const ratio = () => body.size / body.dim.nat;
function sim(dt) {
  brain.step(dt, body, toy, paw()); if (brain.cheer) { happy = brain.cheer; brain.cheer = 0; }
  if (toy.on) { toy.step(dt, mouse.x, mouse.y); if (toy.still > 180) window.PET.toy(false); }     // 拿出来忘了收：三分钟没动就自己收起，免得一直满帧跑
  const n = Math.max(1, Math.round(dt * 240)); for (let i = 0; i < n; i++) body.step(dt / n);
  time += dt; touchT = press || toy.on || brain.demoT >= 0 ? 4 : touchT - dt; happy -= dt; blink -= dt; tagT -= dt; rec -= dt;
  if (blink < -.17) blink = 2.4 + Math.random() * 3.6;
  const loud = touchT > 0;                                                      // 你在逗她才有音效；她自己起身、坐下、溜达都不出声
  for (const e of body.events.splice(0)) {
    if (e === 'sit') happy = Math.max(happy, .5);
    if (!loud) continue;
    if (e === 'sit') sound.boing(); else if (e === 'pop') { sound.pop(); sound.say(['pop_a', 'pop_b'], { gap: 9 }); }
    else if (e === 'stand') sound.pop(); else if (e === 'zip') sound.zip(); else if (e === 'hop') sound.hop();
  }
}
function look() {
  if (body.mode === 'sit') return brain.hug > 0 ? 'sit_hug' : brain.asleep ? 'sit_sleep' : body.pull || happy > 0 ? 'sit_happy' : blink < 0 && cfg.tex.sit_blink ? 'sit_blink' : 'sit';     // 糖猫不眨眼：两条横线就是她的眼睛
  if (body.grow) return body.grow.back ? 'noodle_free' : body.grow.track.hanging(body.grow.L) ? 'hang' : 'noodle_work';
  if (body.mode === 'reach') return 'noodle_reach';
  if (body.mode === 'free') return 'noodle_free';
  return ratio() > 2 ? 'noodle_panic' : 'noodle_held';
}
const boxOf = (...m) => { let a = 1e9, b = -1e9; for (const g of m) for (const r of g) for (const p of [r[0], r[r.length - 1]]) { a = Math.min(a, p[0]); b = Math.max(b, p[0]); } return [Math.max(0, Math.floor(a / 64) * 64), Math.min(W, Math.ceil(b / 64) * 64)]; };
function draw() {
  const l = look(), c = l === 'sit_sleep' ? cfg.sleep : cfg.sit, dolls = toy.on && brain.hug <= 0 ? [toy.rows()] : [];
  const sit = body.mode === 'sit', wide = sit ? c.bodyW * sS * 1.05 : cfg.noodle.bodyW * sN * 2;
  const mesh = sit ? [sitRows(body, c, sS, time)] : noodleMesh(body, l === 'hang' ? cfg.hang : l === 'noodle_reach' ? cfg.reach : cfg.noodle, sN, cfg.fur), sh = shadowRows(body, wide);
  const zs = l === 'sit_sleep' ? zRows(body.F.x + cfg.sit.bodyW * sS * .3, body.F.y - (cfg.sleep.foot - cfg.sleep.top) * sS + 2, time) : [];
  const [x0, x1] = boxOf(sh, ...mesh, ...dolls, ...zs.map(z => z[0])), tall = sit && !dolls.length ? Math.min(H, Math.ceil(cfg.sit.h * sS * 1.6)) : H;   // 画布只盖住用得到的地方，省电
  gl.begin(x0, H - tall, Math.max(64, x1 - x0), tall, devicePixelRatio || 1);
  gl.mesh(shadow, sh); for (const m of mesh) gl.mesh(cfg.tex[l], m); for (const d of dolls) gl.mesh(cfg.tex.toy_fish, d); for (const [q, a] of zs) gl.mesh(zed, q, a);
}
let lastCrew = '', crewT = 0;
function label(dt) {
  const G = body.grow, held = body.mode === 'held', m = (ratio() + (G?.spare ?? 0) / body.dim.nat) * METER;
  if (held) {
    if (m > best + .005) { best = m; store.set('best', best); rec = 1.2; } tagT = 1.1;
    if (ratio() > 2.05) sound.say('panic_a', { own: 14 });
  }
  const hang = G?.track.hanging(G.L), side = hang ? G.track.dir : body.H.x > W - 330 ? -1 : 1, x = body.H.x + side * cfg.noodle.headW * sN * .72;
  const y = Math.min(H - 60, Math.max(8, hang ? body.H.y + body.dim.head * .4 : body.H.y - body.dim.head * .75));
  // 干活时牌子平时收着：刚站起来、人数变了、光标凑到头边才亮
  const crew = brain.who; if (crew !== lastCrew) { lastCrew = crew; crewT = 6; } crewT -= dt;
  near = !!G && Math.hypot(body.H.x - mouse.x, body.H.y - mouse.y) < cfg.noodle.headW * sN * 1.1;
  if (G && !G.back) ui.tag(brain.demoT >= 0 || near || crewT > 0, x, y, side, [`${crew}  `, [clock(brain.clock)], ` · ${m.toFixed(2)} 米${near && brain.demoT < 0 ? ' · 点我收起' : ''}`]);
  else ui.tag(!body.grow && body.mode !== 'sit' && body.mode !== 'reach' && tagT > 0, x, y, side, ['本喵 ', [m.toFixed(2)], ` 米${rec > 0 && m > .9 ? ' · 新纪录！' : ''}`]);
  if (body.mode === 'reach' || body.mode === 'held') ui.hush();                 // 玩起来就收掉旧气泡
  const top = body.mode === 'sit' ? body.F.y - body.dim.sitH * body.q : body.H.y - body.dim.head;
  ui.step(dt, body.mode === 'sit' ? body.F.x : body.H.x, top, W);
}
let slept = false;
function frame(dt) { sim(dt); draw(); label(dt); report(); if (slept !== brain.asleep) { slept = brain.asleep; state(); } }

// 省电：画面动多快就画多快。坐着喘气、站着慢慢长一秒最多挪 3 个点，8 帧就看不出断，睡着 6 帧；被逗、在跳、在收回去时满帧
let prev = performance.now(), raf = 0, timer = 0, manual = false;
const calm = () => (body.mode === 'sit' && !body.pull && body.planted && Math.abs(body.qv) < .05 || body.grow && !body.grow.back && Math.abs(body.grow.v) < 16 && body.jelly < .3) && !toy.on && happy <= 0 && brain.demoT < 0;
function tick(now) {
  raf = 0; if (manual || document.hidden) return;                                // 熄屏、锁屏、躲起来：一笔都不画
  frame(Math.min(.25, Math.max(.001, (now - prev) / 1000))); prev = now;
  if (calm()) timer = setTimeout(() => tick(performance.now()), brain.asleep ? 160 : 120); else raf = requestAnimationFrame(tick);   // 慢的时候不用 rAF：它会让屏幕时钟按 120 赫兹一直走
}
addEventListener('visibilitychange', () => { if (!document.hidden) { prev = performance.now(); wake(); } });
function wake() { if (manual || raf || document.hidden) return; clearTimeout(timer); raf = requestAnimationFrame(tick); }
raf = requestAnimationFrame(tick);
let swap = 0;
async function skin(v) {
  const n = ++swap, c = await loadSkin(gl, v); if (n !== swap) return dropSkin(gl, c);       // 连点两下只认最后一次
  const old = cfg; cfg = c; store.set('skin', c.skin); build(); state(); wake(); dropSkin(gl, old);
}

window.PET = {
  get body() { return body; }, get toyNow() { return toy; }, get cfg() { return cfg; }, brain, sound,
  stopAgents() {
    brain.runs.clear();
    brain.fold = brain.last = brain.batch = brain.news = null;
    brain.crew = '';
    brain.grown = brain.peak = 0;
    brain.greet = false;
    ui.hush();
    wake();
  },
  agents(l) { brain.agents(l, Date.now() / 1000); }, pointer(x, y) { mouse = { x, y }; if (toy.on || (body.grow && see)) wake(); },
  setSize(v) { size = v; store.set('size', v); build(); state(); wake(); }, home() { if (body.mode === 'sit') { body.F.x = body.wall(W); body.F.y = H - 6; } wake(); }, skin,
  toy(v) { if (v) { sound.init(); toy.show(mouse.x < 0 ? W / 2 : mouse.x, mouse.y < 0 ? H / 2 : mouse.y); brain.rest = 0; } else toy.on = false; state(); wake(); },
  mute(v) { sound.on = !v; store.set('muted', v); state(); }, 
  grow(v) { if (GROWS.includes(v)) { brain.grow = v; brain.fold = null; store.set('grow', v); state(); wake(); } }, follow(v) { this.grow(v ? 'little' : 'none'); },
  user(still, watching) { const was = brain.away; brain.user(still, watching); if (was !== brain.away) wake(); },       // 键鼠静了几秒；在放视频 / 演示吗
  demo() { brain.demo(); wake(); },
  manual(v) { manual = v; if (!v) { prev = performance.now(); wake(); } }, frame, look, ratio,
};
sound.init(); state(); post({ type: 'ready' });
