export const SKINS = ['anime', 'tang'];           // 原版 / 糖猫
const image = (skin, n) => new Promise((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => no(new Error(`缺图 ${skin}/${n}`)); i.src = `art/${skin}/${n}.png`; });

// 全部加载好再一起换上，中途不会露出半套；cfg.tex 是贴图表
export async function loadSkin(gl, skin) {
  if (!SKINS.includes(skin)) skin = SKINS[0];
  const cfg = await (await fetch(`art/${skin}/art.json`)).json(), imgs = await Promise.all(cfg.images.map(n => image(skin, n)));
  return { ...cfg, skin, tex: Object.fromEntries(cfg.images.map((n, i) => [n, gl.texture(imgs[i])])) };
}
export function dropSkin(gl, cfg) { for (const t of Object.values(cfg.tex)) gl.g.deleteTexture(t); }
