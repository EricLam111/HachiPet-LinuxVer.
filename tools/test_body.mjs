// 物理冒烟测试：node tools/test_body.mjs
import { load } from './load.mjs';
const { Body } = await load('body.js');
const mk = () => { const b = new Body({ nat: 240, sitH: 150, half: 32, head: 118 }); b.F.x = 700; b.setWorld(1400, 900); return b; };
const run = (b, s, f) => { let mx = 0, mn = 1e9; for (let i = 0; i < s * 240; i++) { f?.(i / 240); b.step(1 / 240); mx = Math.max(mx, b.len); mn = Math.min(mn, b.len); for (const v of [b.H.x, b.H.y, b.F.x, b.F.y, b.q]) if (!Number.isFinite(v)) throw new Error('NaN'); } return [mn, mx]; };
let bad = 0; const ok = (n, c, x = '') => { console.log(c ? '  过' : '✗ 没过', n, x); if (!c) bad++; };
const settle = (b, max = 4) => { let t = 0; while (b.mode !== 'sit' && t < max) { b.step(1 / 240); t += 1 / 240; } return t; };

let b = mk(); b.grab(700, 830); b.drag(702, 828); run(b, .3); b.release(); ok('轻点不变长', b.mode === 'sit');
b = mk(); b.grab(700, 830); run(b, .5, t => b.drag(700, 830 - t * 700)); ok('往上拎变长条', b.mode === 'held', b.events.join());
run(b, 1); ok('脚还踩着地', b.planted, 'len ' + b.len.toFixed(0));
run(b, 1.5, t => b.drag(700, Math.max(150, 480 - t * 600))); run(b, 2);
ok('拎到顶：拉得很长', b.len > 600, `len ${b.len.toFixed(0)} 脚离地 ${(b.floor - b.F.y).toFixed(0)}`);
b.release(); let t = settle(b); ok('松手能坐回去', b.mode === 'sit' && t < 2, t.toFixed(2) + 's');
const q = []; for (let i = 0; i < 480; i++) { b.step(1 / 240); q.push(b.q); } ok('坐下会 Q 弹再停', Math.min(...q) < .85 && Math.abs(q.at(-1) - 1) < .03, `最扁 ${Math.min(...q).toFixed(2)} 末 ${q.at(-1).toFixed(3)}`);
b = mk(); b.grab(700, 830); run(b, .4, t => b.drag(700, 830 - t * 900)); run(b, 1.2, t => b.drag(700 - t * 400, 470)); run(b, 1.5);
ok('横着拖会跟过来', Math.abs(b.F.x - b.H.x) < 90, `H ${b.H.x.toFixed(0)} F ${b.F.x.toFixed(0)}`);
run(b, 2, t => b.drag(300 + 500 * Math.sin(t * 14), 200 + 150 * Math.cos(t * 9))); const l = b.len; b.release(); t = settle(b);
ok('乱甩不会坏', l < 1500 && b.mode === 'sit', `len ${l.toFixed(0)} ${t.toFixed(2)}s`);
b = mk(); b.grab(700, 830); run(b, .3, t => b.drag(700, 830 - t * 350)); b.release(); t = settle(b); ok('刚拎起就松手也能坐下', b.mode === 'sit' && t < 1.2, t.toFixed(2) + 's');
b = mk(); b.hopTo(500); run(b, .6); ok('小跳一步', b.planted && b.F.x < 670 && b.F.x > 640, b.F.x.toFixed(0));
b = mk(); b.F.x = 1100; b.startGrow(); b.goal = 3000; run(b, 8); ok('长过屏幕顶、倒挂', b.grow.track.hanging(b.grow.L), 'L ' + b.grow.L.toFixed(0)); b.stopGrow(); t = settle(b); ok('收工卷回来坐好', b.mode === 'sit' && t < 1.2 && b.planted, t.toFixed(2) + 's');
b = mk(); b.reach(900, 300); run(b, 1.5, () => b.reach(900, 300)); ok('够得到逗猫棒', Math.hypot(b.H.x - 900, b.H.y - 300) < 30, `${b.H.x.toFixed(0)},${b.H.y.toFixed(0)}`); b.letGo(); t = settle(b); ok('不玩了坐下', b.mode === 'sit' && t < 1.2, t.toFixed(2) + 's');
process.exit(bad ? 1 : 0);
