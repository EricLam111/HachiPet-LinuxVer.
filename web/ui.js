// 米数牌、报信气泡
const $ = id => document.getElementById(id);
const tag = $('tag'), say = $('say');
let left = 0;
// 没变就不碰页面：每碰一次都要重排
const once = (el, k, v, f) => { if (el[k] !== v) { el[k] = v; f(v); } };
const put = (el, x, y, ax = 0, ay = 0) => once(el, '_at', `translate(${Math.round(x)}px,${Math.round(y)}px) translate(${ax}%,${ay}%)`, v => { el.style.transform = v; });
const show = (el, on) => once(el, '_on', on, v => el.classList.toggle('on', v));

export const ui = {
  get busy() { return left > 0; },
  bubble(big, small, secs) { say.children[0].textContent = big; say.children[1].textContent = small; left = secs; },
  hush() { left = 0; },
  // 气泡跟着她的头顶，不出屏幕
  step(dt, x, y, W) {
    left -= dt; const on = left > 0; show(say, on); if (!on) return;
    const w = say.offsetWidth / 2 + 8; put(say, Math.min(W - w, Math.max(w, x)), Math.max(say.offsetHeight + 12, y - 12), -50, -100);
  },
  tag(on, x, y, side, parts) {
    show(tag, on); if (!on) return;
    once(tag, '_txt', parts.join('|'), () => tag.replaceChildren(...parts.map(p => { if (typeof p === 'string') return p; const b = document.createElement('b'); b.textContent = p[0]; return b; })));
    put(tag, x, y, side < 0 ? -100 : 0);
  },
};
