// 大脑：什么时候站、什么时候长、什么时候说话；拿出逗猫棒就去够；没事就打盹、溜达
// 多个任务接力时，默认只在用户走开后长高。
//   有人在用电脑 → 只在墙边站着敲电脑；走开几分钟 → 才慢慢长高、倒挂；一碰键鼠 → 唰地缩回来
export const METER = .62;                        // 自然长度算 0.62 米
export const clock = s => { s = Math.max(0, Math.round(s)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, p = n => String(n).padStart(2, '0'); return h ? `${h}:${p(m)}:${p(s % 60)}` : `${m}:${p(s % 60)}`; };
export const spell = s => { s = Math.round(s); const m = Math.floor(s / 60); return m >= 60 ? `${Math.floor(m / 60)} 小时 ${m % 60} 分` : m ? `${m} 分 ${s % 60} 秒` : `${s} 秒`; };
const STAND = 45,                                // 干满 45 秒才站起来：一问一答的碎活不理
  LINGER = 6,                                    // 都干完了先等 6 秒：常常马上又接着干，省得坐下又站起来
  REST = 40,                                     // 刚坐下 40 秒内不再站起来
  AWAY = 180,                                    // 键鼠静了 3 分钟才算走开
  CAP = [.62, .85], CAP_T = 600,                 // 有人在时只在 0.62–0.85 个身长之间，10 分钟从矮到高；有人收工又矮回去
  CUT = .35, FAST = 6,                           // 有人收工，长度的钟打三五折（清零的话，接力干活时她永远长不起来）；没人在时钟走六倍快
  FOLD = 600,                                    // 点头收起来，至少 10 分钟、并且手上这几个活都干完之前不再站
  TELL = 180,                                    // 3 分钟以上的活才值得开口；更短的只冒个小气泡
  VOICE_GAP = 600, LONG = 600, LONG_GAP = 180,   // 10 分钟最多开口一次；干了 10 分钟以上的活放宽到 3 分钟
  PART_GAP = 20,                                 // 20 秒内接连收工的合成一条
  HANG_GAP = 4 * 3600,                           // "都倒过来了" 半天说一次就够
  STALE = 120,                                   // 躲起来 / 合盖期间的旧消息不补报
  NAP = 240;                                     // 闲 4 分钟就睡
const GRAB = 1.1;                                // 够逗猫棒时爪子对着鱼的脚，别把鱼糊在自己脸上
const DEMO = 14;                                 // 快进演示：14 秒看完一个半小时
export const GROWS = ['none', 'little', 'free']; // 长度：不变长 / 一点点（没人时才长）/ 随便长

export class Brain {
  // ui: { say(台词, 选项) → 真的出声了吗, bubble(大字, 小字, 秒) }
  constructor(ui) {
    this.ui = ui; this.runs = new Map(); this.grow = 'little'; this.demoT = -1; this.asleep = false; this.hug = 0; this.t = 0;
    this.idle = this.near = this.rest = this.hopT = this.peak = this.cool = this.walk = this.gone = 0; this.wander = 60; this.hung = false;
    this.batch = this.news = this.last = this.fold = null; this.voiceAt = this.partAt = this.hangAt = this.backAt = -1e9;
    this.still = 0; this.told = false; this.watching = false; this.grown = 0;       // 键鼠静了多久（外壳告诉的）；在放视频吗
  }

  agents(list, now) {
    const next = new Map();
    for (const a of list) {
      next.set(a.id, a); const o = this.runs.get(a.id);
      if (!o?.working || a.working) continue;
      const dur = now - o.start; if (dur < STAND) continue;
      this.grown = Math.max(STAND, this.grown * CUT);                 // 有人收工：缩一截
      const b = this.batch ??= { n: 0, dur: 0, who: a.who, from: now }; b.n++; b.at = now; if (dur > b.dur) { b.dur = dur; b.who = a.who; }
    }
    this.runs = next; this.now = now;
  }
  // 外壳说的：键鼠静了几秒，是不是在放视频 / 演示。没收到过（旧外壳）就当一直有人在
  user(still, watching = false) { const was = this.away; this.told = true; this.still = still; this.watching = watching; if (was && !this.away) this.caught_ = true; }
  get away() { return this.told && this.still > AWAY && !this.watching; }
  // 长度放得开吗：没人在、选了随便长、或者在看快进演示
  get loose() { return this.demoT >= 0 || (this.grow === 'free' && !this.watching) || (this.grow === 'little' && this.away); }
  working() { return [...this.runs.values()].filter(a => a.working); }
  // 有人在干活的话，干得最久的那个干了多少秒（牌子上写的）
  get live() { const w = this.working(); return w.length ? this.now - Math.min(...w.map(a => a.start)) : null; }
  get clock() { return this.demoT >= 0 ? this.secs : this.live ?? this.last ?? 0; }
  // 长度的钟：该站着就有数，null = 该坐着
  get secs() { return this.demoT >= 0 ? 45 + 5355 * Math.min(1, this.demoT / DEMO) ** 2.3 : this.last === null ? null : this.grown; }
  get who() { if (this.demoT >= 0) return '快进演示'; const w = this.working(); return w.length ? this.crew = w.length > 1 ? `${w.length} 个 Agent 在干活` : `${w[0].who} 在干活` : this.crew ?? ''; }
  demo() { this.demoT = 0; this.cool = 0; this.wake(); }
  wake(say) { if (this.asleep) { this.asleep = false; if (say) this.ui.say('wake_a', { force: true }); } this.idle = 0; }
  // 点头或下拖收起。快进时若有真任务在跑，也要记住这次收起。
  tuck() {
    if (this.demoT >= 0) {
      this.demoT = -1;
      if (this.live === null) return;
    }
    this.fold = { until: this.t + FOLD, ids: this.working().map(a => a.id + a.start) };
    this.last = null;
    this.ui.bubble('好嘛，坐下了', '这一轮不长了', 3);
  }
  get tucked() {
    if (!this.fold) return false;
    const now = new Set(this.working().map(a => a.id + a.start));
    if (this.t > this.fold.until && !this.fold.ids.some(i => now.has(i))) this.fold = null;
    return !!this.fold;
  }

  // 决定现在算不算"在干活"：开头等一等，结尾也等一等
  watch(dt) {
    const live = this.live, stand = this.grow !== 'none' && !this.tucked;
    if (live !== null && stand) { this.gone = 0; if (this.last === null && live >= STAND && this.cool <= 0) { this.last = live; this.grown = this.grow === 'free' ? live : STAND; } if (this.last !== null) { this.last = live; this.grown += dt * (this.away ? FAST : 1); if (!this.loose) this.grown = Math.min(this.grown, CAP_T); } }
    else if (this.last !== null && (!stand || (this.gone += dt) > LINGER)) this.last = null;
    const b = this.batch; if (!b) return;
    if (live === null) { if (this.last === null && this.now - b.at > LINGER) { this.news = b; this.batch = null; } }                       // 全干完了：坐稳了一起报
    else if (this.t - this.partAt > PART_GAP) { this.partAt = this.t; this.batch = null; this.tell(b, `还有 ${this.working().length} 个在忙`); }  // 还有人在忙：先报这一个
  }

  // toy: 逗猫棒；paw: 腋下到爪尖的高度
  step(dt, b, toy, paw) {
    if (this.now) this.now += dt; this.t += dt; this.still += dt;
    this.hug -= dt; this.rest -= dt; this.hopT -= dt; this.cool -= dt;
    if (this.demoT >= 0 && (this.demoT += dt) > DEMO + 2) { this.demoT = -1; this.news = { n: 1, who: 'Agent', dur: 5400, at: this.now, demo: true }; }
    this.watch(dt);
    const secs = this.secs, held = b.mode === 'held' || !!b.pull;
    if (held || secs !== null || toy.on) this.wake(held);

    if (secs !== null && !(toy.on && this.demoT < 0) && this.hug <= 0) this.work(dt, b, secs, held);
    else if (b.grow) b.stopGrow();
    if (toy.on && this.demoT < 0) this.play(dt, b, toy, paw); else if (b.mode === 'reach') b.letGo();
    if (b.mode === 'sit' && this.news && !held && b.planted) this.report(b);
    if (b.mode === 'sit' && !held && !toy.on && secs === null && this.hug <= 0) this.loaf(dt, b);
    this.caught_ = false;
  }

  // 该长到多长
  length(T, nat, secs) {
    if (this.demoT >= 0) return T.goal(secs, nat, true);
    const cap = nat * (CAP[0] + (CAP[1] - CAP[0]) * Math.min(1, secs / CAP_T));
    if (!this.loose) return cap;
    return Math.max(cap, T.goal(secs, nat, this.away));                  // 没人在：不挡谁，可以一直垂到底；随便长：垂到四成高为止
  }
  work(dt, b, secs, held) {
    if (b.mode === 'sit' && !held && b.planted) {
      const wall = b.wall();                                             // 不管你把她放哪儿，都先蹦到墙边再站：中间留给你
      if (Math.abs(b.F.x - wall) > 20 && this.walk < 12) { this.walk += dt; if (this.hopT < 0) { b.hopTo(wall, 130); this.hopT = .46; } return; }
      if (b.startGrow()) { this.hung = false; this.walk = 0; this.peak = 0; }
    }
    const g = b.grow; if (!g || g.back) return;
    const T = g.track, long = g.L; b.goal = this.length(T, b.dim.nat, secs);
    g.top = this.demoT >= 0 ? 700 : this.away ? 14 : 260; g.rush = b.goal < long - 30;                                         // 要缩就唰地缩：被你撞见、或者有人收工
    if (this.caught_ && T.hanging(long) && this.t - this.backAt > VOICE_GAP) this.greet = true;
    if (this.greet && !g.rush) { this.greet = false; this.backAt = this.t; this.ui.bubble('你回来啦！', '本喵没有偷偷变长', 3); }              // 缩稳了再嘴硬
    g.spare = this.loose ? T.spare(secs, this.demoT >= 0 || this.away) : 0; this.peak = Math.max(this.peak, long + g.spare);
    if (!this.hung && T.hanging(long)) { this.hung = true; if (this.demoT >= 0 || (!this.away && this.t - this.hangAt > HANG_GAP)) { if (this.demoT < 0) this.hangAt = this.t; this.ui.say('hang_a', { gap: 20 }); } }
  }

  // 坐稳了再报信
  report(b) {
    const n = this.news, m = this.peak / b.dim.nat * METER; this.news = null; this.peak = 0; this.cool = REST;
    this.tell(n, m > .6 ? `长到 ${m.toFixed(2)} 米` : '');
  }
  // 短活只冒气泡；够久、又有一阵没说话了，才开口；在放视频就不出声
  tell({ n, who, dur, at, demo }, tail) {
    if (!demo && this.now - at > STALE) return;
    this.ui.bubble(n > 1 ? `${n} 件活干完啦！` : `${who} 干完啦！`, `${n > 1 ? '最久 ' : ''}${spell(dur)}${tail ? ' · ' + tail : ''}`, dur < TELL ? 5 : 8); this.cheer = 2.4;
    if (!demo && this.told && this.still < 60 && dur < LONG) return;                // 你就坐在电脑前：十分钟以内的活看气泡就够
    if (!demo && (this.watching || dur < TELL || this.t - this.voiceAt < (dur >= LONG ? LONG_GAP : VOICE_GAP))) return;
    if (this.ui.say(dur >= 600 ? 'long_a' : ['done_a', 'done_b'], { force: true }) && !demo) this.voiceAt = this.t;
  }

  loaf(dt, b) {
    this.idle += dt; if (this.idle > NAP) this.asleep = true;
    if (this.asleep || (this.wander -= dt) >= 0) return;
    this.steps ??= 1 + Math.floor(Math.random() * 3); this.way ??= b.F.x > b.w * .85 ? -1 : b.F.x < b.w * .15 ? 1 : Math.random() < .5 ? -1 : 1;
    if (this.hopT < 0) { b.hopTo(b.F.x + this.way * 46); this.hopT = .55; if (--this.steps <= 0) { this.wander = 70 + Math.random() * 80; this.steps = this.way = null; } }
  }

  play(dt, b, toy, paw) {
    if (this.hug > 0 || this.rest > 0) { if (b.mode === 'reach') b.letGo(); return; }
    const [x, y] = toy.bob, up = b.floor - y, dx = x - b.F.x, low = up < b.dim.nat * .56 + paw * .8;
    if (b.mode === 'sit' && b.planted && !b.pull) {
      if (low && Math.abs(dx) < 62 && up < b.dim.sitH * 1.1) return this.near += dt, this.near > .25 && this.caught(b);
      if (low || Math.abs(dx) > 280) { if (this.hopT < 0) { b.hopTo(x, 70); this.hopT = .42; } } else b.reach(x, y + paw * GRAB);
    } else if (b.mode === 'reach') {
      if (low && up < b.dim.nat * .5) return b.letGo();
      b.reach(x, y + paw * GRAB);
      this.near = Math.hypot(b.H.x - x, b.H.y - paw * GRAB - y) < 34 ? this.near + dt : 0;
      if (this.near > .3) this.caught(b);
    }
  }
  caught(b) { this.near = 0; this.hug = 7; this.rest = 8.2; b.letGo(); this.ui.say('hug_a', { force: true }); this.ui.bubble('抓到大肥鱼了！', '', 3); }
}
