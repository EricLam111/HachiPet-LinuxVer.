// 只用合成状态测试行为。say 是记录调用的模拟函数，不播放声音。
import { load } from './load.mjs';
const { Brain } = await load('brain.js'), { Track } = await load('grow.js');
let bad = 0; const ok = (n, c, x = '') => { console.log(c ? '  过' : '✗ 没过', n, x); if (!c) bad++; };
const TR = new Track({ x: 1434, floor: 895, w: 1512, half: 32, head: 118, side: 78 }), NAT = 308;
class Fake {                                      // 只会坐和长的身子，瞬间到位
  constructor(x = 1434) { this.mode = 'sit'; this.F = { x, y: 895 }; this.H = { x, y: 0 }; this.w = 1512; this.floor = 895; this.dim = { nat: NAT, sitH: 150, side: 78 }; this.planted = true; this.grow = null; this.stands = 0; this.hops = 0; }
  wall() { return this.F.x > this.w / 2 ? this.w - 78 : 78; }
  hopTo(x, far = 46) { this.hops++; this.F.x += Math.max(-far, Math.min(far, x - this.F.x)); }
  startGrow() { if (this.mode !== 'sit') return false; this.mode = 'grow'; this.stands++; const g = { back: false, track: this.track ?? TR }; Object.defineProperty(g, 'L', { get: () => this.goal ?? NAT }); this.grow = g; return true; }
  stopGrow() { this.mode = 'sit'; this.grow = null; }
  letGo() { this.mode = 'sit'; }
}
const mk = (B = Brain, x) => { const log = [], b = new B({ say: n => { log.push(['说', [].concat(n)[0]]); return true; }, bubble: (...a) => log.push(['泡', a[0], a[1]]) }), f = new Fake(x), toy = { on: false, bob: [0, 0] }; b.wander = 1e9; return { b, f, log, toy }; };
// 时间线：runs = [[开始, 结束, id]]，跑 T 秒；每 2 秒推一次列表
const play = (S, runs, T, each, dt = .5, t0 = 1000) => { for (let t = 0; t < T; t += dt) { if (t % 2 < dt) S.b.agents(runs.filter(r => t >= r[0] && t < r[1] + 600).map(r => ({ id: r[2], who: r[3] ?? 'Codex', start: t0 + r[0], working: t < r[1] })), t0 + t); S.b.step(dt, S.f, S.toy, 100); each?.(t); } return S; };
const says = S => S.log.filter(l => l[0] === '说').length, pops = S => S.log.filter(l => l[0] === '泡').length;

let S = play(mk(), [[0, 30, 'a'], [60, 95, 'b'], [100, 140, 'c']], 300); ok('一问一答的碎活不起身、不出声', S.f.stands === 0 && !S.log.length);
S = play(mk(), [[0, 100, 'a']], 200); ok('一两分钟的活：站起来，收工只冒泡', S.f.stands === 1 && says(S) === 0 && pops(S) === 1, S.log.join(' '));
S = play(mk(), [[0, 400, 'a']], 500); ok('几分钟的活：收工开口', S.f.stands === 1 && says(S) === 1 && pops(S) === 1, S.log.join(' '));
S = play(mk(), [[0, 200, 'a'], [203, 400, 'b']], 500); ok('收工马上又开工：不坐下再站起', S.f.stands === 1, S.log.join(' '));
S = play(mk(), Array.from({ length: 6 }, (_, i) => [0, 300 + i * 5, 'k' + i]), 700); ok('几秒内接连收工：合起来报', pops(S) <= 3 && says(S) <= 1 && S.f.stands === 1, S.log.join(' '));
S = play(mk(), Array.from({ length: 10 }, (_, i) => [i * 130, i * 130 + 110, 'k' + i]), 1400); ok('连着十个两分钟的活：不开口', says(S) === 0, `站 ${S.f.stands} 泡 ${pops(S)}`);
S = play(mk(Brain, 700), [[0, 200, 'a']], 100); ok('先走到墙边再站', S.f.F.x < 100 && S.f.mode === 'grow', `x ${S.f.F.x} 蹦 ${S.f.hops}`);
S = mk(); play(S, [[0, 900, 'a']], 100); S.f.mode = 'held'; S.f.F.x = 600; S.b.step(.1, S.f, S.toy, 100); S.f.mode = 'sit'; S.f.grow = null; play(S, [[0, 900, 'a']], 20, null, .5, S.b.now - 100); ok('放在屏幕中间也会自己回墙边', S.f.F.x < 100 && S.f.mode === 'grow');
S = mk(); S.b.grow = 'none'; play(S, [[0, 400, 'a']], 500); ok('选"不变长"：不站起来，收工照样报', S.f.stands === 0 && pops(S) === 1, S.log.join(' '));
S = mk(); S.b.user(0, true); play(S, [[0, 400, 'a']], 500, () => S.b.user(999, true)); ok('在放视频：不长也不出声', says(S) === 0 && S.f.goal <= NAT * .85, S.log.join(' '));
S = mk(); S.b.agents([{ id: 'a', who: 'Codex', start: 0, working: true }], 500); S.b.step(.1, S.f, S.toy, 9); S.b.agents([{ id: 'a', who: 'Codex', start: 0, working: false }], 600); S.f.stopGrow = () => { S.f.mode = 'x'; }; for (let i = 0; i < 9; i++) S.b.step(1, S.f, S.toy, 9); S.b.agents([], 5000); S.f.mode = 'sit'; S.f.grow = null; S.b.step(.1, S.f, S.toy, 9); ok('合盖 / 躲起来期间的旧消息不补报', !S.b.news && !pops(S), S.log.join(' '));

// 真身子：五个 Agent 接力不断，一直有人在干活
{
  const { Body } = await load('body.js'), body = new Body({ nat: NAT, sitH: 150, half: 32, head: 118, side: 78 }); body.setWorld(1512, 895);
  const S = mk(), B = S.b, T0 = 1000, runs = Array.from({ length: 60 }, (_, i) => [i * 97 - 400, i * 97 + 85, 'r' + i]); let t = 0, still = 0;     // 每 97 秒有一个收工，任何时候都有四五个在忙
  const go = (secs, idle, f) => { for (const end = t + secs; t < end; t += .05) { if (Math.round(t / .05) % 40 === 0) B.agents(runs.filter(r => t >= r[0] && t < r[1] + 60).map(r => ({ id: r[2], who: 'Codex', start: T0 + r[0], working: t < r[1] })), T0 + t); still = idle ? still + .05 : 0; if (!idle || Math.round(t) % 20 === 0) B.user(still); B.step(.05, body, S.toy, 100); for (let i = 0; i < 12; i++) body.step(.05 / 12); f?.(); } };
  const L = () => body.grow?.L ?? 0, cap = NAT * .85 + 6; let mx = 0, mn = 9e9;
  go(1500, false, () => { mx = Math.max(mx, L()); mn = Math.min(mn, B.working().length); }); ok('5 个接力不断、有人在用电脑：一直不超过封顶', mx > NAT * .55 && mx <= cap && mn >= 4, `最长 ${mx.toFixed(0)}，封顶 ${cap.toFixed(0)}，最少 ${mn} 个在忙`);
  mx = 0; go(178, true, () => { mx = Math.max(mx, L()); }); ok('才走开不到 3 分钟：还不长', mx <= cap, mx.toFixed(0));
  mx = 0; let cut = 0, prev = 0; go(420, true, () => { mx = Math.max(mx, L()); if (L() < prev - .5) cut++; prev = L(); }); ok('人走开了：慢慢长起来', mx > NAT * 1.6, `最长 ${mx.toFixed(0)}`); ok('有人收工就缩一截', cut > 0 && pops(S) > 10, `泡 ${pops(S)} 说 ${says(S)}`);
  // 没人收工的话能一直长到倒挂
  runs.length = 0; runs.push([t - 50, 1e9, 'long']); go(700, true); const far = L(), hang = body.grow.track.hanging(far); still = 0; B.user(0); let back = 0; go(4, false, () => { if (L() > cap) back += .05; });
  ok('长到倒挂', hang, far.toFixed(0)); ok('一动键鼠：2 秒内收回', back > 0 && back < 2 && body.mode === 'grow', back.toFixed(2) + ' 秒');
  B.tuck(); go(1.5, false); ok('点一下头：收起来坐下', body.mode === 'sit'); mx = 0; go(1200, true, () => { mx = Math.max(mx, L()); }); ok('这一轮不再长', mx === 0);
  runs[0][1] = t; runs.push([t, 1e9, 'next']); go(200, false); ok('那几个活干完了，下一轮照常站', body.mode === 'grow');
  B.grow = 'free'; go(700, false); ok('选"随便长"：有人在也长', L() > NAT * 2, L().toFixed(0));
}
S = mk(); S.b.demo(); for (let i = 0; i < 180; i++) S.b.step(.1, S.f, S.toy, 9); ok('快进演示走得完、会报信', S.f.stands === 1 && S.f.mode === 'sit' && S.log.at(-1)?.[0] === '说', S.log.join(' '));

process.exit(bad ? 1 : 0);
