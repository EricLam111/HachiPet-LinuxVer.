// 生长曲线测试：node tools/test_grow.mjs
import { load } from './load.mjs';
const { Track, Grow } = await load('grow.js');
let bad = 0; const ok = (n, c, x = '') => { console.log(c ? '  过' : '✗ 没过', n, x); if (!c) bad++; };
for (const [w, floor, x] of [[1512, 895, 1130], [1512, 895, 200], [2560, 1400, 2500], [1280, 640, 960]]) {
  const T = new Track({ x, floor, w, half: 32, head: 118, side: 78 }), nat = 308, tag = `${w}×${floor} x=${x}`;
  let jump = 0, turn = 0, minX = 1e9, maxX = 0, minY = 1e9, p = T.at(0);
  for (let l = 1; l <= T.max; l++) {
    const q = T.at(l), d = Math.hypot(q[0] - p[0], q[1] - p[1]); jump = Math.max(jump, Math.abs(d - 1));
    turn = Math.max(turn, Math.abs(q[2] - p[2]) + Math.abs(q[3] - p[3])); p = q;
    minX = Math.min(minX, q[0]); maxX = Math.max(maxX, q[0]); minY = Math.min(minY, q[1]);
  }
  ok(tag + ' 曲线连续', jump < .1 && turn < .05, `${jump.toFixed(3)} ${turn.toFixed(3)}`);
  ok(tag + ' 不出屏幕', minX > 40 && maxX < w - 40 && minY > 32 && T.at(T.max)[1] + 118 < floor, `x ${minX | 0}–${maxX | 0} 头底 ${(T.at(T.max)[1] + 118) | 0}`);
  let last = 0, mono = true; for (let t = 0; t < 6000; t += 5) { const g = T.goal(t, nat, true); if (g < last - .01) mono = false; last = g; } ok(tag + ' 只长不缩', mono && Math.abs(last - T.max) < 1);
  const y = T.at(T.goal(9000, nat))[1] + 118; ok(tag + ' 平常最多垂到四成高', y < floor * .49, `${(y / floor * 100) | 0}%`);
}
const T = new Track({ x: 1130, floor: 895, w: 1512, half: 32, head: 118 }), g = new Grow(T, 260);
let t = 0; while (g.L < T.max - 20 && t < 30) { g.step(1 / 60, T.max, 180); t += 1 / 60; } ok('放下后很快补长', t < 6, t.toFixed(1) + 's');
g.back = true; t = 0; while (!g.step(1 / 60, 0, 180) && t < 5) t += 1 / 60; ok('收工唰地收回', t > .25 && t < 1.1, t.toFixed(2) + 's');
process.exit(bad ? 1 : 0);
