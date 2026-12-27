// passes.mjs <set>: draws the originals of shaders with several passes, all of them for 30 steps, and keeps the pass that the converter took as the place.
// Needs out/<set>/passes-report.json of "walkin passes". Buffers hold floats of 32 bits, as on Shadertoy. The picture goes to out/<set>/ref/<id>.<backend>.raw.
import fs from 'node:fs'; import path from 'node:path'; import { chromium } from 'playwright-core'; import { SIZE, levels } from './textures.mjs';
const set = process.argv[2], root = path.resolve(import.meta.dirname, '..'), corpus = path.join(root, 'corpus', set), out = path.join(root, 'out', set); fs.mkdirSync(path.join(out, 'ref'), { recursive: true });
const pw = path.join(process.env.LOCALAPPDATA, 'ms-playwright/chromium_headless_shell-1255/chrome-headless-shell-win64/chrome-headless-shell.exe'), backends = { swiftshader: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'], warp: ['--use-angle=d3d11-warp'] };
const names = ['image', 'buffer_a', 'buffer_b', 'buffer_c', 'buffer_d'], listed = JSON.parse(fs.readFileSync(path.join(corpus, 'passes.json'))), report = JSON.parse(fs.readFileSync(path.join(out, 'passes-report.json')));
const sampler = { '3D': 'sampler3D', Cube: 'samplerCube' }, data = Object.fromEntries(Object.keys(SIZE).map((k) => [k, levels(k).map((l) => ({ ...l, a: Buffer.from(l.a).toString('base64') }))]));
const wrap = (code, reads) => `#version 300 es
precision highp float; precision highp int; precision highp sampler2D; precision highp sampler3D;
uniform vec3 iResolution; uniform float iTime, iTimeDelta, iFrameRate, iSampleRate; uniform int iFrame; uniform vec4 iMouse, iDate; uniform float iChannelTime[4]; uniform vec3 iChannelResolution[4];
${[0, 1, 2, 3].map((i) => `uniform highp ${sampler[reads[i]] ?? 'sampler2D'} iChannel${i};`).join(' ')}
#define HW_PERFORMANCE 1
layout(location=0) out vec4 o0;
${code}
void main(){ vec4 c=vec4(0.,0.,0.,1.); mainImage(c,gl_FragCoord.xy); o0=c; }`;
const page = ({ passes, main, data, STEPS, W, H }) => {
  const g = document.createElement('canvas').getContext('webgl2'); if (!g.getExtension('EXT_color_buffer_float') || !g.getExtension('OES_texture_float_linear')) return { error: 'no float textures' };
  const bytes = (s) => Uint8Array.from(atob(s), (c) => c.charCodeAt(0)), kinds = { '2D': g.TEXTURE_2D, '3D': g.TEXTURE_3D, Cube: g.TEXTURE_CUBE_MAP }, made = {}, size = { Black: [W, H, 1], '2D': [256, 256, 1], '3D': [32, 32, 32], Cube: [64, 64, 1] };
  for (const kind in kinds) { const t = kinds[kind]; made[kind] = g.createTexture(); g.bindTexture(t, made[kind]);
    data[kind].forEach(({ w, h, d, a }, l) => { const all = bytes(a); if (kind === '2D') g.texImage2D(t, l, g.RGBA8, w, h, 0, g.RGBA, g.UNSIGNED_BYTE, all); else if (kind === '3D') g.texImage3D(t, l, g.RGBA8, w, h, d, 0, g.RGBA, g.UNSIGNED_BYTE, all); else for (let s = 0; s < 6; s++) g.texImage2D(g.TEXTURE_CUBE_MAP_POSITIVE_X + s, l, g.RGBA8, w, h, 0, g.RGBA, g.UNSIGNED_BYTE, all.subarray(s * w * h * 4, (s + 1) * w * h * 4)); });
    g.texParameteri(t, g.TEXTURE_MIN_FILTER, g.LINEAR_MIPMAP_LINEAR); g.texParameteri(t, g.TEXTURE_MAG_FILTER, g.LINEAR); }
  const target = () => { const t = g.createTexture(); g.bindTexture(g.TEXTURE_2D, t); g.texStorage2D(g.TEXTURE_2D, 1, g.RGBA32F, W, H); for (const [k, v] of [[g.TEXTURE_MIN_FILTER, g.LINEAR], [g.TEXTURE_MAG_FILTER, g.LINEAR], [g.TEXTURE_WRAP_S, g.CLAMP_TO_EDGE], [g.TEXTURE_WRAP_T, g.CLAMP_TO_EDGE]]) g.texParameteri(g.TEXTURE_2D, k, v); const f = g.createFramebuffer(); g.bindFramebuffer(g.FRAMEBUFFER, f); g.framebufferTexture2D(g.FRAMEBUFFER, g.COLOR_ATTACHMENT0, g.TEXTURE_2D, t, 0); return { t, f }; };
  const black = target().t;
  for (const p of passes) { p.front = target(); p.back = target(); p.program = g.createProgram();
    for (const [t, s] of [[g.VERTEX_SHADER, '#version 300 es\nvoid main(){ gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0.,1.); }'], [g.FRAGMENT_SHADER, p.source]]) { const h = g.createShader(t); g.shaderSource(h, s); g.compileShader(h); g.attachShader(p.program, h); if (!g.getShaderParameter(h, g.COMPILE_STATUS)) return { error: p.name + ' does not compile: ' + g.getShaderInfoLog(h) }; }
    g.linkProgram(p.program); if (!g.getProgramParameter(p.program, g.LINK_STATUS)) return { error: 'does not link: ' + g.getProgramInfoLog(p.program) }; }
  g.viewport(0, 0, W, H); const order = passes.filter((p) => p.index > 0).concat(passes.filter((p) => p.index === 0)), of = (c) => passes.find((p) => p.index === 'ABCD'.indexOf(c) + 1);
  for (let step = 0; step < STEPS; step++) for (const p of order) { const u = (n) => g.getUniformLocation(p.program, n), sizes = new Float32Array(12); g.useProgram(p.program);
    p.reads.forEach((r, i) => { const b = r.length === 1 ? of(r) : null; g.activeTexture(g.TEXTURE0 + i); g.bindTexture(kinds[r] ?? g.TEXTURE_2D, b ? b.front.t : made[r] ?? black); g.uniform1i(u('iChannel' + i), i); sizes.set(b ? [W, H, 1] : size[r] ?? [W, H, 1], i * 3); });
    g.uniform3f(u('iResolution'), W, H, 1); g.uniform1f(u('iTime'), step / 60); g.uniform1f(u('iTimeDelta'), 1 / 60); g.uniform1f(u('iFrameRate'), 60); g.uniform1i(u('iFrame'), step); g.uniform4f(u('iDate'), 2026, 0, 1, step / 60); g.uniform3fv(u('iChannelResolution'), sizes);
    g.bindFramebuffer(g.FRAMEBUFFER, p.back.f); g.drawArrays(g.TRIANGLES, 0, 3); [p.front, p.back] = [p.back, p.front]; }
  const f = new Float32Array(W * H * 4); g.bindFramebuffer(g.FRAMEBUFFER, passes.find((p) => p.index === main).front.f); g.readPixels(0, 0, W, H, g.RGBA, g.FLOAT, f); const e = g.getError(); if (e) return { error: 'drawing failed ' + e };
  let s = ''; f.forEach((x, i) => { s += String.fromCharCode(i % 4 === 3 ? 255 : Math.round(Math.min(Math.max(x || 0, 0), 1) * 255)); }); return { pixels: btoa(s) };
};
for (const b in backends) for (const r of report) {
  if (r.main < 0) continue; const file = path.join(out, 'ref', r.id + '.' + b); if (fs.existsSync(file + '.json')) continue;
  const common = fs.readFileSync(path.join(corpus, r.id + '.common.txt'), 'utf8'), passes = Object.entries(listed[r.id]).map(([name, inputs]) => { const reads = ['Black', 'Black', 'Black', 'Black']; for (const [c, k] of inputs) reads[c] = k === 'key' ? 'Black' : k; return { name, index: names.indexOf(name), reads, source: wrap(common + '\n' + fs.readFileSync(path.join(corpus, `${r.id}.${name}.txt`), 'utf8'), reads) }; });
  const browser = await chromium.launch({ executablePath: pw, args: [...backends[b], '--disable-gpu-watchdog'] }); let x;
  try { const p = await browser.newPage(); x = await Promise.race([p.evaluate(page, { passes, main: r.main, data, STEPS: 30, W: 192, H: 108 }), new Promise((z) => setTimeout(z, 240000, { error: 'takes more than 240 s' }))]); } catch (e) { x = { error: String(e.message).split('\n')[0] }; }
  await browser.close().catch(() => {}); if (x.pixels) fs.writeFileSync(file + '.raw', Buffer.from(x.pixels, 'base64')); fs.writeFileSync(file + '.json', JSON.stringify({ error: x.error })); console.log(b, r.id, x.error?.slice(0, 200) ?? 'drawn');
}
process.exit(0);
