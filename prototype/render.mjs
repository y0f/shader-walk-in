// render.mjs <set> [id ...]: draws each shader before and after the swap and measures whether the swap is right.
// Runs on the processor (SwiftShader), so it does not disturb measurements on the graphics card.
import fs from 'node:fs'; import path from 'node:path'; import { chromium } from 'playwright-core'; import { PNG } from 'pngjs';
const [set, ...only] = process.argv.slice(2), root = path.resolve(import.meta.dirname, '..');
const dir = path.join(root, 'out', set), shots = path.join(dir, 'shots'); fs.mkdirSync(shots, { recursive: true });
const W = 192, H = 108, TIME = 4.0;
const pw = path.join(process.env.LOCALAPPDATA, 'ms-playwright/chromium_headless_shell-1255/chrome-headless-shell-win64/chrome-headless-shell.exe');
const head = `#version 300 es
precision highp float; precision highp int; precision highp sampler2D; precision highp sampler3D;
uniform vec3 iResolution; uniform float iTime, iTimeDelta, iFrameRate, iSampleRate; uniform int iFrame; uniform vec4 iMouse, iDate;
uniform float iChannelTime[4]; uniform vec3 iChannelResolution[4]; uniform sampler2D iChannel0, iChannel1, iChannel2, iChannel3;
#define iGlobalTime iTime
#define HW_PERFORMANCE 1
`;
const plain = (code) => head + `layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;\n${code}\nvoid main(){ vec4 c=vec4(0.,0.,0.,1.); mainImage(c,gl_FragCoord.xy); o0=vec4(c.rgb,1.); o1=vec4(0.); }`;
const walk = (prelude, code) => head + `layout(location=0) out vec4 o0; layout(location=1) out vec4 o1;
uniform int uMode; uniform vec3 uEye, uRight, uUp, uFwd; uniform vec2 uTan; uniform vec2 uAt[5]; uniform float uLen;
${prelude}${code}
void main(){
  vec4 c=vec4(0.,0.,0.,1.); wi_mode=uMode; vec2 f=gl_FragCoord.xy;
  if(uMode==1){ f=uAt[int(gl_FragCoord.x)]; }
  if(uMode==2){ vec2 s=(f/iResolution.xy*2.-1.)*uTan; wi_rayO=uEye; wi_rayD=normalize(uFwd+uRight*s.x+uUp*s.y)*uLen; }
  wi_coord=vec4(f,0.,1.); mainImage(c,f); o0=vec4(c.rgb,1.);
  o1=uMode==1?(gl_FragCoord.y<1.?vec4(wi_seenO,wi_gotO?1.:0.):vec4(wi_seenD,wi_gotD?1.:0.)):vec4(wi_t,0.,0.,1.);
}`;
const page = async ({ sources, W, H, TIME, draws, probe }) => {
  const g = window.g || (window.g = (() => { const c = document.createElement('canvas'); const g = c.getContext('webgl2'); g.getExtension('EXT_color_buffer_float');
    const tex = (i, f, t, p) => { const x = g.createTexture(); g.bindTexture(g.TEXTURE_2D, x); g.texImage2D(g.TEXTURE_2D, 0, f, W, H, 0, g.RGBA, t, null); g.texParameteri(g.TEXTURE_2D, g.TEXTURE_MIN_FILTER, g.NEAREST); g.framebufferTexture2D(g.FRAMEBUFFER, g.COLOR_ATTACHMENT0 + i, g.TEXTURE_2D, x, 0); };
    g.bindFramebuffer(g.FRAMEBUFFER, g.createFramebuffer()); tex(0, g.RGBA8, g.UNSIGNED_BYTE); tex(1, g.RGBA32F, g.FLOAT); g.drawBuffers([g.COLOR_ATTACHMENT0, g.COLOR_ATTACHMENT1]); g.bindTexture(g.TEXTURE_2D, null); return g; })());
  if (sources) {
    window.progs = sources.map((s) => { const p = g.createProgram(); for (const [t, x] of [[g.VERTEX_SHADER, '#version 300 es\nvoid main(){ gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0.,1.); }'], [g.FRAGMENT_SHADER, s]]) { const h = g.createShader(t); g.shaderSource(h, x); g.compileShader(h); g.attachShader(p, h); if (!g.getShaderParameter(h, g.COMPILE_STATUS)) p.err = g.getShaderInfoLog(h); } g.linkProgram(p); if (!p.err && !g.getProgramParameter(p, g.LINK_STATUS)) p.err = g.getProgramInfoLog(p) || 'link'; return p; });
    return window.progs.map((p) => p.err || null);
  }
  const out = [];
  for (const d of draws) {
    const p = window.progs[d.prog]; g.useProgram(p); const u = (n) => g.getUniformLocation(p, n);
    g.viewport(0, 0, d.probe ? 5 : W, d.probe ? 2 : H); g.clearBufferfv(g.COLOR, 0, [0, 0, 0, 1]); g.clearBufferfv(g.COLOR, 1, [0, 0, 0, 0]);
    g.uniform3f(u('iResolution'), W, H, 1); g.uniform1f(u('iTime'), TIME); g.uniform1f(u('iTimeDelta'), 1 / 60); g.uniform1f(u('iFrameRate'), 60); g.uniform1i(u('iFrame'), Math.round(TIME * 60)); g.uniform4f(u('iDate'), 2026, 11, 26, 43200);
    if (d.prog === 1) { g.uniform1i(u('uMode'), d.probe ? 1 : d.mode ?? 2); if (d.probe) g.uniform2fv(u('uAt'), d.probe.flat()); else if (d.cam) { for (const k of ['Eye', 'Right', 'Up', 'Fwd']) g.uniform3fv(u('u' + k), d.cam[k]); g.uniform2fv(u('uTan'), d.cam.Tan); g.uniform1f(u('uLen'), d.cam.Len); } }
    g.drawArrays(g.TRIANGLES, 0, 3); const w = d.probe ? 5 : W, h = d.probe ? 2 : H;
    const a = new Uint8Array(w * h * 4), b = new Float32Array(w * h * 4); g.readBuffer(g.COLOR_ATTACHMENT0); g.readPixels(0, 0, w, h, g.RGBA, g.UNSIGNED_BYTE, a); g.readBuffer(g.COLOR_ATTACHMENT1); g.readPixels(0, 0, w, h, g.RGBA, g.FLOAT, b);
    out.push({ c: Array.from(a), d: Array.from(b).map((x) => Number.isFinite(x) ? x : 1e30) });
  }
  return out;
};
// ---- small vector maths ----
const add = (a, b, k = 1) => a.map((x, i) => x + b[i] * k), mul = (a, k) => a.map((x) => x * k), dot = (a, b) => a.reduce((s, x, i) => s + x * b[i], 0), len = (a) => Math.sqrt(dot(a, a)), norm = (a) => mul(a, 1 / (len(a) || 1)), cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const E = W / 8; const at = [[W / 2, H / 2], [W / 2 + E, H / 2], [W / 2, H / 2 + E], [W / 2 - E, H / 2], [W / 2, H / 2 - E]];

/** The shader's own camera, from the rays of five pixels. */
function camera(px) {
  const O = [], D = []; for (let i = 0; i < 5; i++) { O.push(px.d.slice(i * 4, i * 4 + 3)); D.push(px.d.slice(20 + i * 4, 23 + i * 4)); if (!px.d[23 + i * 4]) throw Error('the shader never reaches its camera ray'); }
  const n = D.map(norm), Fwd = n[0]; let Eye = O[0], flat = false;
  let r = add(n[1], n[3], -1), u = add(n[2], n[4], -1);
  if (len(r) < 1e-4 || len(u) < 1e-4) { flat = true; r = add(O[1], O[3], -1); u = add(O[2], O[4], -1); if (len(r) < 1e-6) throw Error('every pixel looks the same way from the same point'); }
  else if (len(add(O[1], O[0], -1)) > 1e-5) { // rays start on a screen in front of the eye: find where they meet
    const w = add(O[1], O[3], -1), k = dot(w, r) / dot(r, r); /* O1+D1 s = O3+D3 s */ const s = -k; Eye = add(O[1], n[1], s); }
  const Right = norm(add(r, Fwd, -dot(r, Fwd))); let Up = add(u, Fwd, -dot(u, Fwd)); Up = norm(add(Up, Right, -dot(Up, Right)));
  const tx = flat ? 1 : Math.abs(dot(n[1], Right) / dot(n[1], Fwd)) / (E / (W / 2)), ty = flat ? 1 * H / W : Math.abs(dot(n[2], Up) / dot(n[2], Fwd)) / (E / (H / 2));
  return { Eye, Right, Up, Fwd, Tan: [tx, ty], Len: len(D[0]), flat };
}
const move = (c, x, y, z) => ({ ...c, Eye: add(add(add(c.Eye, c.Right, x), c.Up, y), c.Fwd, z) });
const yaw = (c, a) => ({ ...c, Fwd: add(mul(c.Fwd, Math.cos(a)), c.Right, Math.sin(a)), Right: add(mul(c.Right, Math.cos(a)), c.Fwd, -Math.sin(a)) });
const ray = (c, x, y) => norm(add(add(c.Fwd, c.Right, ((x + .5) / W * 2 - 1) * c.Tan[0]), c.Up, ((y + .5) / H * 2 - 1) * c.Tan[1]));
const project = (c, p) => { const v = add(p, c.Eye, -1), z = dot(v, c.Fwd); if (z <= 0) return null; const x = Math.floor((dot(v, c.Right) / z / c.Tan[0] + 1) / 2 * W), y = Math.floor((dot(v, c.Up) / z / c.Tan[1] + 1) / 2 * H); return x < 1 || y < 1 || x >= W - 1 || y >= H - 1 ? null : y * W + x; };
const diff = (a, i, b, j) => (Math.abs(a.c[i * 4] - b.c[j * 4]) + Math.abs(a.c[i * 4 + 1] - b.c[j * 4 + 1]) + Math.abs(a.c[i * 4 + 2] - b.c[j * 4 + 2])) / 765;
const near = (a, i, b, j) => { let m = 1; for (const dy of [-W, 0, W]) for (const dx of [-1, 0, 1]) m = Math.min(m, diff(a, i, b, j + dy + dx)); return m; };
/** Share of the pixels of A whose point in the world looks the same / lies at the same distance in B. */
function agree(A, ca, B, cb, far, limit = 1e6) {
  let n = 0, colour = 0, m = 0, depth = 0;
  for (let y = 1; y < H - 1; y++) for (let x = 1; x < W - 1; x++) {
    const i = y * W + x, t = A.d[i * 4], solid = t > 0 && t < 1e6, d = ray(ca, x, y); if (!far && !solid) continue;
    const p = add(ca.Eye, d, far ? 1e4 : t), j = project(cb, p); if (j === null) continue;
    n++; if (near(A, i, B, j) < .06) colour++;
    if (!solid || t > limit) continue; const want = far ? t : len(add(p, cb.Eye, -1)); let ok = false; for (const dy of [-W, 0, W]) for (const dx of [-1, 0, 1]) { const h = B.d[(j + dy + dx) * 4]; if (h > 0 && h < want * 1.04 && (far ? h > want * .96 : true)) ok = true; } m++; if (ok) depth++;
  }
  return { colour: n ? colour / n : null, depth: m ? depth / m : null, n };
}
const variety = (A) => { let s = 0, q = 0; const n = W * H; for (let i = 0; i < n; i++) { const v = (A.c[i * 4] + A.c[i * 4 + 1] + A.c[i * 4 + 2]) / 765; s += v; q += v * v; } return Math.sqrt(Math.max(0, q / n - (s / n) ** 2)); };
const tile = (png, k, A, cols, depth) => { const ox = (k % cols) * W, oy = Math.floor(k / cols) * H; let lo = 1e30, hi = 0; if (depth) for (let i = 0; i < W * H; i++) { const t = A.d[i * 4]; if (t > 0 && t < 1e6) { lo = Math.min(lo, t); hi = Math.max(hi, t); } }
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) { const s = (y * W + x) * 4, e = ((oy + H - 1 - y) * png.width + ox + x) * 4; for (let q = 0; q < 3; q++) png.data[e + q] = depth ? (A.d[s] > 0 ? 255 * (1 - Math.log(A.d[s] / lo + 1e-9) / Math.log(hi / lo + 1e-3)) : 0) : A.c[s + q]; png.data[e + 3] = 255; } };

const report = JSON.parse(fs.readFileSync(path.join(dir, 'report.json'))), prelude = fs.readFileSync(path.join(dir, 'prelude.glsl'), 'utf8');
const browser = await chromium.launch({ executablePath: pw, args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--disable-gpu-watchdog'] });
const results = [];
const work = report.filter((r) => !only.length || only.includes(r.id));
async function one(r) {
  const res = { id: r.id, how: r.how, error: r.error }; results.push(res); const p = await browser.newPage();
  const limit = (x) => Promise.race([x, new Promise((_, no) => setTimeout(() => no(Error('too slow for the test')), 240000))]);
  try {
    const original = fs.readFileSync(path.join(root, 'corpus', set, r.id + '.glsl'), 'utf8');
    const errs = await limit(p.evaluate(page, { sources: [plain(original), ...(r.ok ? [walk(prelude, fs.readFileSync(path.join(dir, r.id + '.glsl'), 'utf8'))] : [])], W, H }));
    if (errs[0]) { res.error = 'the original does not compile: ' + errs[0].slice(0, 200); return; }
    const draw = async (...draws) => limit(p.evaluate(page, { W, H, TIME, draws })); const [O] = await draw({ prog: 0 }); res.variety = variety(O);
    const png = new PNG({ width: W * 4, height: H * 2 }); png.data.fill(40); tile(png, 0, O, 4); const save = () => fs.writeFileSync(path.join(shots, r.id + '.png'), PNG.sync.write(png)); save();
    if (!r.ok) return; if (errs[1]) { res.error = 'after the swap it does not compile: ' + errs[1].slice(0, 300); return; }
    const [P] = await draw({ prog: 1, probe: at }); const c = camera(P); res.fov = 2 * Math.atan(c.Tan[1]) * 57.3; res.flat = c.flat;
    const [A] = await draw({ prog: 1, cam: c });
    const ts = []; for (let i = 0; i < W * H; i++) { const t = A.d[i * 4]; if (t > 0 && t < 1e6) ts.push(t); } ts.sort((a, b) => a - b); const mid = ts.length ? ts[Math.floor(ts.length * .05)] : 1; res.covered = ts.length / W / H; res.distance = mid;
    const side = move(c, mid * .12, 0, 0), step = move(c, 0, 0, mid * .3), turn = yaw(c, .45);
    const [S, F, T, B] = await draw({ prog: 1, cam: side }, { prog: 1, cam: step }, { prog: 1, cam: turn }, { prog: 1, cam: yaw(c, Math.PI) });
    let same = 0; for (let y = 1; y < H - 1; y++) for (let x = 1; x < W - 1; x++) if (near(O, y * W + x, A, y * W + x) < .06) same++; res.same = same / (W - 2) / (H - 2);
    res.turn = agree(A, { ...c }, T, turn, true); res.side = agree(A, c, S, side, false, mid * 4); res.step = agree(A, c, F, step, false, mid * 4);
    let moved = 0; for (let i = 0; i < W * H; i++) if (diff(A, i, S, i) > .02) moved++; res.moved = moved / W / H;
    [A, S, F, T, B].forEach((x, k) => tile(png, k + 1, x, 4)); tile(png, 6, A, 4, true); save();
  } catch (e) { res.error = String(e.message).split('\n')[0]; } finally { await Promise.race([p.close(), new Promise((z) => setTimeout(z, 3000))]).catch(() => {}); }
}
const queue = [...work]; await Promise.all(Array.from({ length: +process.env.JOBS || 6 }, async () => { while (queue.length) await one(queue.shift()); }));
await Promise.race([browser.close(), new Promise((z) => setTimeout(z, 5000))]);
results.sort((a, b) => a.id < b.id ? -1 : 1); if (!only.length) fs.writeFileSync(path.join(dir, 'results.json'), JSON.stringify(results, null, 1));
const f = (x) => x == null ? '  - ' : (x * 100).toFixed(0).padStart(3) + '%';
// The rules in RESULTS.md, fixed before the gate set was run.
for (const r of results) if (!r.error) {
  r.view = r.same >= .9 && r.turn.colour >= .85 && r.moved >= .02;
  r.solid = r.covered >= .1 && r.side.depth >= .8;
}
if (!only.length) fs.writeFileSync(path.join(dir, 'results.json'), JSON.stringify(results, null, 1));
console.log('id      same turn(colour depth) side(colour depth) step(colour depth) moved covered fov');
for (const r of results) console.log(r.id, r.error ? 'ERROR ' + r.error : [f(r.same), f(r.turn.colour), f(r.turn.depth), f(r.side.colour), f(r.side.depth), f(r.step.colour), f(r.step.depth), f(r.moved), f(r.covered), r.fov.toFixed(0) + (r.flat ? ' parallel rays' : ''), r.view ? r.solid ? 'WORKS' : 'WORKS, NO DEPTH' : 'NO'].join('  '));
console.log(results.filter((r) => r.view).length, 'of', results.length, 'camera works;', results.filter((r) => r.view && r.solid).length, 'also with depth');
process.exit(0);
