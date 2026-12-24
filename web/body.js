// 物理：坐着一小团（sit）→ 拎起来（held）→ 松手弹回去（free）→ 又坐下
// 另外两种自己站起来的样子：干活长高（grow，曲线在 grow.js）、够逗猫棒（reach）
// H = 腋下（手拎的点），F = 脚底；单位 pt / 秒
import { Track, Grow } from './grow.js';
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const G = 2600, GIVE = 420, K_FREE = 110;

export class Body {
  constructor(dim) {            // dim: { nat 腋下到脚的自然长度, sitH 坐高, half 身体半宽, head 腋下到头顶, side 贴边站时离屏幕边多远 }
    this.dim = dim; this.mode = 'sit';
    this.H = { x: 0, y: 0, vx: 0, vy: 0 }; this.F = { x: 0, y: 0, vx: 0, vy: 0 };
    this.q = 1; this.qv = 0; this.shear = 0; this.tilt = 0; this.jelly = 0; this.jt = 0;
    this.hold = 0; this.pull = null; this.aim = null; this.grow = null; this.events = [];
  }
  setWorld(w, floor) { this.w = w; this.floor = floor; this.F.x = clamp(this.F.x || this.wall(w), 80, w - 80); if (this.mode === 'sit') this.F.y = floor; }
  wall(x = this.F.x) { const s = this.dim.side ?? 80; return x > this.w / 2 ? this.w - s : s; }   // 离 x 近的那边屏幕边
  get len() { return Math.hypot(this.F.x - this.H.x, this.F.y - this.H.y); }
  get size() { return this.grow ? this.grow.L : this.len; }
  get planted() { return this.F.y >= this.floor - .5; }

  grab(x, y) {
    if (this.mode === 'sit') this.pull = { x0: x, y0: y, x, y };
    else { this.grow = this.aim = null; this.pull = { x0: x, y0: y, x, y }; this.mode = 'held'; }
  }
  drag(x, y) { if (this.pull) { this.pull.x = x; this.pull.y = y; } }
  release() {
    if (!this.pull) return;
    this.pull = null;
    if (this.mode === 'held') {
      this.mode = 'free'; this.rest = this.dim.nat;
      // 拉得很长又站在地上：先自己愣一下，再弹回去
      this.hold = this.planted ? clamp((this.len / this.dim.nat - 1.3) * .28, 0, .4) : 0;
      this.jelly = clamp(this.len * .02, 3, 14); this.jt = 0;
      this.events.push('release');
    }
  }
  poke() { this.qv -= 5; }

  // 往 x 跳一小步；在跳或被拎着就不理
  hopTo(x, far = 46) {
    if (this.mode !== 'sit' || this.pull || !this.planted) return;
    const d = clamp(x - this.F.x, -far, far); this.F.vy = far > 100 ? -520 : -430; this.F.vx = d * G / (-2 * this.F.vy); this.F.y -= 1; this.qv += 2.5;
    this.events.push('hop');
  }
  startGrow() {
    if (this.mode !== 'sit' || this.pull || !this.planted) return false;
    this.grow = new Grow(new Track({ x: this.F.x, floor: this.floor, w: this.w, half: this.dim.half, head: this.dim.head, side: this.dim.side }), this.dim.nat * .55);
    this.mode = 'grow'; this.jelly = 7; this.jt = 0; this.events.push('stand'); return true;
  }
  stopGrow() { if (this.grow && !this.grow.back) { this.grow.back = true; this.events.push('zip'); } }
  // 站起来去够 (x,y)；y 是腋下该到的高度
  reach(x, y) {
    if (this.mode === 'sit' && !this.pull && this.planted) {
      this.mode = 'reach'; this.H.x = this.F.x; this.H.y = this.floor - this.dim.nat * .6; this.H.vx = this.H.vy = 0; this.F.vx = this.F.vy = 0;
      this.jelly = 6; this.jt = 0; this.events.push('stand');
    }
    if (this.mode === 'reach') this.aim = { x, y };
  }
  letGo() { if (this.mode === 'reach') { this.aim = null; this.mode = 'free'; this.rest = this.dim.nat; this.hold = .08; } }
  sitDown(v = 4) { this.mode = 'sit'; this.grow = this.aim = null; this.F.y = this.floor; this.F.vx = this.F.vy = 0; this.q = .72; this.qv = -v; this.shear = 0; this.events.push('sit'); }

  step(dt) {
    const { H, F } = this;
    if (this.mode === 'sit') this.stepSit(dt);
    else if (this.mode === 'held') this.stepHeld(dt);
    else if (this.mode === 'reach') this.stepReach(dt);
    else if (this.mode === 'grow') this.stepGrow(dt);
    else this.stepFree(dt);
    this.jt += dt; this.jelly *= Math.exp(-3.2 * dt);
    const lean = this.mode === 'sit' || this.mode === 'grow' ? 0 : clamp(-H.vx * .00035, -.4, .4);
    this.tilt += (lean - this.tilt) * (1 - Math.exp(-10 * dt));
    F.x = clamp(F.x, 40, this.w - 40);
  }

  stepGrow(dt) {
    const g = this.grow, T = g.track; this.F.x += (T.x - this.F.x) * (1 - Math.exp(-6 * dt));
    if (g.step(dt, this.goal ?? this.dim.nat, this.dim.nat * .55)) return this.sitDown(6);
    const p = T.at(g.L, g.t); this.H.x = p[0] + this.F.x - T.x; this.H.y = p[1]; this.H.vx = this.H.vy = 0;
  }
  stepReach(dt) {
    const { H, F, dim, aim } = this; if (!aim) return;
    const far = dim.nat + GIVE * .96, y = clamp(aim.y, this.floor - far, this.floor - dim.nat * .56);
    H.vx += ((aim.x - H.x) * 95 - H.vx * 12) * dt; H.vy += ((y - H.y) * 95 - H.vy * 12) * dt;
    H.x += H.vx * dt; H.y = Math.max(this.floor - far, H.y + H.vy * dt);
    const dx = H.x - F.x, max = Math.abs(H.y - F.y) * .5;
    F.x += dx * 1.8 * dt; if (Math.abs(dx) > max) F.x += (dx - Math.sign(dx) * max) * (1 - Math.exp(-10 * dt));
  }

  stepSit(dt) {
    const { F } = this;
    if (!this.planted) {                             // 小跳在空中
      F.vy += G * dt; F.x += F.vx * dt; F.y += F.vy * dt;
      if (F.y >= this.floor) { F.y = this.floor; F.vx = F.vy = 0; this.qv -= 5; this.events.push('step'); }
    }
    let target = 1, sh = 0;
    if (this.pull) {
      const dx = this.pull.x - this.pull.x0, dy = this.pull.y0 - this.pull.y;
      const p = Math.max(dy, Math.abs(dx) * .7) / this.dim.sitH;
      target = 1 + clamp(p, -.25, .42) * .8; sh = clamp(dx / this.dim.sitH, -.4, .4);
      if (p > .42) return this.pop();
    }
    const k = this.pull ? 900 : 480, c = this.pull ? 40 : 9;
    this.qv += (-(this.q - target) * k - this.qv * c) * dt;
    this.q = clamp(this.q + this.qv * dt, .5, 1.45);
    this.shear += (sh - this.shear) * (1 - Math.exp(-18 * dt));
  }

  pop() {                       // 啵的一声，从一团变成一条
    const { H, F, dim } = this;
    this.mode = 'held'; this.grow = null; F.y = this.floor; F.vx = F.vy = 0;
    H.x = F.x + (this.pull.x - F.x) * .5; H.y = this.floor - dim.nat * .6; H.vx = H.vy = 0;
    this.jelly = 9; this.jt = 0; this.q = 1; this.qv = 0; this.shear = 0;
    this.events.push('pop');
  }

  stepHeld(dt) {
    const { H, F, dim } = this, ox = H.x, oy = H.y, f = 1 - Math.exp(-26 * dt);
    H.x += (this.pull.x - H.x) * f;
    H.y += (Math.min(this.pull.y, this.floor - dim.nat * .55) - H.y) * f;
    H.vx += ((H.x - ox) / dt - H.vx) * .1; H.vy += ((H.y - oy) / dt - H.vy) * .1;
    // 脚：身子被自重拉长 GIVE 以后才离地
    const dx = H.x - F.x, dy = H.y - F.y, L = Math.hypot(dx, dy) || 1, ext = L - dim.nat;
    const a = ext > 0 ? G / GIVE * ext : 60 * ext;
    F.vy += (G + a * dy / L) * dt; F.vx += a * dx / L * dt;
    F.vy *= Math.exp(-2.2 * dt); F.vx *= Math.exp(-1.4 * dt);
    F.y += F.vy * dt;
    if (F.y >= this.floor) {
      if (F.vy > 500) this.events.push('land');
      F.y = this.floor; F.vy = 0; F.vx = 0;
      F.x += dx * 1.6 * dt;                         // 小碎步挪回正下方
      const max = Math.abs(dy) * .42;               // 歪太多就被拖着走
      if (Math.abs(dx) > max) F.x += (dx - Math.sign(dx) * max) * (1 - Math.exp(-14 * dt));
    } else F.x += F.vx * dt;
  }

  stepFree(dt) {
    const { H, F, dim } = this;
    if (this.hold > 0) { this.hold -= dt; F.x += (H.x - F.x) * 3 * dt; return; }
    const dx = F.x - H.x, dy = F.y - H.y, L = Math.hypot(dx, dy) || 1;
    this.rest *= Math.exp(-3.5 * dt);               // 身子自己往回缩，保证总能坐下
    if (!this.planted) this.rest = Math.max(this.rest, dim.nat * .62);
    const a = K_FREE * (L - this.rest), ux = dx / L, uy = dy / L, on = this.planted;
    H.vx += (a * ux - H.vx * 4) * dt; H.vy += (G + a * uy - H.vy * 2) * dt;
    if (!on) { F.vx -= (a * ux + F.vx * 4) * dt; F.vy += (G - a * uy - F.vy * 2) * dt; F.x += F.vx * dt; F.y += F.vy * dt; }
    H.x += H.vx * dt; H.y += H.vy * dt;
    if (F.y >= this.floor) { F.y = this.floor; F.vy = F.vx = 0; }
    if (this.len < dim.nat * .6) {
      if (this.planted) {                           // 落地，压扁，坐好
        this.mode = 'sit'; this.F.x += (H.x - F.x) * .5;
        this.q = .72; this.qv = -clamp(H.vy / 500, 1, 7); this.shear = 0;
        this.events.push('sit');
      } else { const s = dim.nat * .6; H.x = F.x - ux * s; H.y = F.y - uy * s; H.vx = F.vx = (H.vx + F.vx) / 2; H.vy = F.vy = (H.vy + F.vy) / 2; }
    }
  }
}
