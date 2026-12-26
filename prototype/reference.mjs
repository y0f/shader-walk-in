// reference.mjs <set> [id ...]: draws the original shaders for src/Check, on two ways of drawing with the processor: SwiftShader and Direct3D 11 WARP.
// Two, because results like fract(sin(x)*43758.5) differ between them. The pictures are kept until the shader or the way it is drawn changes.
// A crash is not kept and is tried again in the next run; to retry one that was too slow, delete its file in out/<set>/hlsl/ref.
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { createHash } from 'node:crypto'; import { chromium } from 'playwright-core'; import { SIZE, bind, levels } from './textures.mjs';
const [set, ...only] = process.argv.slice(2), root = path.resolve(import.meta.dirname, '..'), corpus = path.join(root, 'corpus', set);
const dir = path.join(root, 'out', set, 'hlsl/ref'); fs.mkdirSync(dir, { recursive: true });
// Chromium, the inputs and their values are those of render.mjs.
const W = 192, H = 108, TIME = 4.0, LIMIT = 240;
const pw = path.join(process.env.LOCALAPPDATA, 'ms-playwright/chromium_headless_shell-1255/chrome-headless-shell-win64/chrome-headless-shell.exe');
const backends = { swiftshader: { args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'], renderer: /SwiftShader/ }, warp: { args: ['--use-angle=d3d11-warp'], renderer: /Microsoft Basic Render Driver/ } };
const wrap = (code) => `#version 300 es
precision highp float; precision highp int; precision highp sampler2D; precision highp sampler3D;
uniform vec3 iResolution; uniform float iTime, iTimeDelta, iFrameRate, iSampleRate; uniform int iFrame; uniform vec4 iMouse, iDate;
uniform float iChannelTime[4]; uniform vec3 iChannelResolution[4]; uniform sampler2D iChannel0, iChannel1, iChannel2, iChannel3;
#define iGlobalTime iTime
#define HW_PERFORMANCE 1
layout(location=0) out vec4 o0;
${code}
void main(){ vec4 c=vec4(0.,0.,0.,1.); mainImage(c,gl_FragCoord.xy); o0=vec4(c.rgb,1.); }`;
const page = ({ source, W, H, TIME }) => {
  const g = document.createElement('canvas').getContext('webgl2'); if (!g) throw Error('no WebGL 2');
  const x = g.createTexture(); g.bindTexture(g.TEXTURE_2D, x); g.texStorage2D(g.TEXTURE_2D, 1, g.RGBA8, W, H); g.bindFramebuffer(g.FRAMEBUFFER, g.createFramebuffer()); g.framebufferTexture2D(g.FRAMEBUFFER, g.COLOR_ATTACHMENT0, g.TEXTURE_2D, x, 0); g.bindTexture(g.TEXTURE_2D, null);
  const renderer = g.getParameter(g.getExtension('WEBGL_debug_renderer_info').UNMASKED_RENDERER_WEBGL), p = g.createProgram();
  for (const [t, s] of [[g.VERTEX_SHADER, '#version 300 es\nvoid main(){ gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0.,1.); }'], [g.FRAGMENT_SHADER, source]]) {
    const h = g.createShader(t); g.shaderSource(h, s); g.compileShader(h); g.attachShader(p, h); if (!g.getShaderParameter(h, g.COMPILE_STATUS) && !g.isContextLost()) return { renderer, error: 'does not compile: ' + g.getShaderInfoLog(h) };
  }
  g.linkProgram(p); if (!g.getProgramParameter(p, g.LINK_STATUS) && !g.isContextLost()) return { renderer, error: 'does not link: ' + g.getProgramInfoLog(p) };
  g.useProgram(p); const u = (n) => g.getUniformLocation(p, n); g.viewport(0, 0, W, H);
  g.uniform3f(u('iResolution'), W, H, 1); g.uniform1f(u('iTime'), TIME); g.uniform1f(u('iTimeDelta'), 1 / 60); g.uniform1f(u('iFrameRate'), 60); g.uniform1i(u('iFrame'), Math.round(TIME * 60)); g.uniform4f(u('iDate'), 2026, 11, 26, 43200);
  g.drawArrays(g.TRIANGLES, 0, 3); const a = new Uint8Array(W * H * 4); g.readPixels(0, 0, W, H, g.RGBA, g.UNSIGNED_BYTE, a);
  const e = g.getError(); if (e || g.isContextLost()) throw Error('drawing failed: ' + (e || 'context lost'));
  let s = ''; for (const b of a) s += String.fromCharCode(b); return { renderer, pixels: btoa(s) };
};

// corpus/<set>/channels.json says which textures a shader gets. Direct3D reads the same ones from out/<set>/hlsl/textures.
const listed = path.join(corpus, 'channels.json'), channels = fs.existsSync(listed) ? JSON.parse(fs.readFileSync(listed)) : {}, data = {}, sampler = { '2D': 'sampler2D', '3D': 'sampler3D', Cube: 'samplerCube' };
if (fs.existsSync(listed)) for (const kind in SIZE) {
  const all = levels(kind), to = path.join(root, 'out', set, 'hlsl/textures'); fs.mkdirSync(to, { recursive: true }); fs.writeFileSync(path.join(to, kind + '.raw'), Buffer.concat(all.map((l) => l.a)));
  data[kind] = all.map((l) => ({ ...l, a: Buffer.from(l.a).toString('base64') }));
}
const typed = (code, c) => Object.entries(c).reduce((s, [i, kind]) => s.replace(/uniform sampler2D iChannel0[^;]*;/, (m) => m.replace(new RegExp(`,? ?iChannel${i}`), '').replace('sampler2D,', 'sampler2D') + ` uniform highp ${sampler[kind]} iChannel${i};`), code).replace(/uniform sampler2D ?;/, '');
const textured = page.toString().replace('g.drawArrays(', '(' + bind.toString() + ')(g, p, channels, sizes, data); g.drawArrays(').replace('({ source, W, H, TIME })', '({ source, W, H, TIME, channels, sizes, data })');

const tests = path.join(root, 'prototype/tests', set + '.json');
if (fs.existsSync(tests)) { fs.mkdirSync(corpus, { recursive: true }); for (const t of JSON.parse(fs.readFileSync(tests))) fs.writeFileSync(path.join(corpus, t.name + '.glsl'), t.glsl); }
const ids = fs.readdirSync(corpus).filter((f) => f.endsWith('.glsl')).map((f) => f.slice(0, -5)).filter((id) => !only.length || only.includes(id));
const work = []; for (const backend in backends) for (const id of ids) {
  const c = channels[id], source = typed(wrap(fs.readFileSync(path.join(corpus, id + '.glsl'), 'utf8')), c ?? {}), file = path.join(dir, `${id}.${backend}`);
  const key = createHash('sha256').update(JSON.stringify([source, W, H, TIME, LIMIT, c ? [c, textured, levels.toString()] : page.toString(), pw, backends[backend].args])).digest('hex');
  if (!fs.existsSync(file + '.json') || JSON.parse(fs.readFileSync(file + '.json')).key !== key) work.push({ id, backend, source, file, key, channels: c });
}
// Every worker has a browser of its own: all pages of one browser draw in the same process, so one slow shader would hold up the others.
os.setPriority(os.constants.priority.PRIORITY_BELOW_NORMAL); let done = 0;
async function worker() {
  let server, browser, cdp, running; const stop = async () => { await server?.kill(); server = null; };
  while (work.length) {
    const w = work.shift(); let r, timer;
    for (let attempt = 1; attempt <= 2 && !r; attempt++) try {
      if (running !== w.backend) await stop();
      if (!server) { server = await chromium.launchServer({ executablePath: pw, args: [...backends[w.backend].args, '--disable-gpu-watchdog'] }); browser = await chromium.connect(server.wsEndpoint()); cdp = await browser.newBrowserCDPSession(); running = w.backend; }
      const p = await browser.newPage(); // Chromium raises the priority of the process that draws
      for (const q of (await cdp.send('SystemInfo.getProcessInfo')).processInfo) if (q.type === 'GPU') os.setPriority(q.id, os.constants.priority.PRIORITY_BELOW_NORMAL);
      const late = new Promise((z) => { timer = setTimeout(z, LIMIT * 1000, { error: `takes more than ${LIMIT} s` }); });
      r = await Promise.race([w.channels ? p.evaluate(`(${textured})(${JSON.stringify({ source: w.source, W, H, TIME, channels: w.channels, sizes: SIZE, data })})`) : p.evaluate(page, { source: w.source, W, H, TIME }), late]);
      if (r.renderer) await p.close(); else await stop();
    } catch (e) { await stop(); if (attempt === 2) r = { error: String(e.message).split('\n')[0], again: true }; } finally { clearTimeout(timer); }
    if (r.renderer && !backends[w.backend].renderer.test(r.renderer)) { console.error(`${w.backend} is not available here, Chromium draws with: ${r.renderer}`); process.exit(1); }
    if (r.pixels) fs.writeFileSync(w.file + '.raw', Buffer.from(r.pixels, 'base64'));
    fs.writeFileSync(w.file + '.json', JSON.stringify({ key: r.again ? null : w.key, renderer: r.renderer, error: r.error }));
    if (++done % 100 === 0) console.log(`${done} originals drawn, ${work.length} to go`);
  }
  await stop();
}
await Promise.all(Array.from({ length: Math.min(work.length, +process.env.JOBS || 8) }, worker)); process.exit(0);
