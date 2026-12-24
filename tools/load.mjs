// 在 node 里加载 web/ 下的模块（把相对 import 换成 data: 地址）
import { readFileSync } from 'node:fs';
const url = n => 'data:text/javascript,' + encodeURIComponent(readFileSync(new URL('../web/' + n, import.meta.url), 'utf8').replace(/from '\.\/(.+?)'/g, (_, m) => `from '${url(m)}'`));
export const load = n => import(url(n));
