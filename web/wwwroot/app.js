// Draws what the converter made of a shader, on the page and in a headset.
import { dotnet } from './_framework/dotnet.js';

const $ = (id) => document.getElementById(id), canvas = $('view');
const TABS = ['Image', 'Common', 'Buffer A', 'Buffer B', 'Buffer C', 'Buffer D'];
const READS = { '': 'Automatic', '2D': 'Texture', '3D': '3D texture', Cube: 'Cubemap', Black: 'Nothing, black', A: 'Buffer A', B: 'Buffer B', C: 'Buffer C', D: 'Buffer D' };
const empty = () => ({ common: '', code: ['', '', '', '', ''], reads: Array.from({ length: 5 }, () => ['', '', '', '']), values: {}, fixed: false });
let shader = empty(), tab = 0, convert, place, busy = 0;

// ---- small vector maths ----
const add = (a, b, k = 1) => a.map((x, i) => x + b[i] * k), mul = (a, k) => a.map((x) => x * k), dot = (a, b) => a.reduce((s, x, i) => s + x * b[i], 0);
const len = (a) => Math.hypot(...a), norm = (a) => mul(a, 1 / (len(a) || 1)), cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

// ---- WebGL ----
const g = canvas.getContext('webgl2', { antialias: false, alpha: false, powerPreference: 'high-performance' });
const floats = g?.getExtension('EXT_color_buffer_float'), smooth = g?.getExtension('OES_texture_float_linear'), later = g?.getExtension('KHR_parallel_shader_compile');
const BUFFER = [1024, 576], SAMPLER = { '3D': 'sampler3D', Cube: 'samplerCube' }, KINDS = g && { '2D': g.TEXTURE_2D, '3D': g.TEXTURE_3D, Cube: g.TEXTURE_CUBE_MAP }, SIZES = { '2D': [256, 256, 1], '3D': [32, 32, 32], Cube: [64, 64, 1] };

const head = (reads) => `#version 300 es
precision highp float; precision highp int; precision highp sampler2D; precision highp sampler3D; precision highp samplerCube;
uniform vec3 iResolution; uniform float iTime, iTimeDelta, iFrameRate, iSampleRate; uniform int iFrame; uniform vec4 iMouse, iDate; uniform float iChannelTime[4]; uniform vec3 iChannelResolution[4];
${reads.map((r, i) => `uniform ${SAMPLER[r] ?? 'sampler2D'} iChannel${i};`).join(' ')}
#define iGlobalTime iTime
#define HW_PERFORMANCE 1
layout(location=0) out vec4 wi_out;
`;
const bufferSource = (p) => head(p.reads) + p.code + '\nvoid main(){ vec4 c=vec4(0.,0.,0.,1.); mainImage(c,gl_FragCoord.xy); wi_out=c; }';
// uStep 1 records the camera of the shader in five pixels, 2 draws the view of an eye. Every pixel is told that it is the middle one, so that nothing hangs in front of the eyes.
const placeSource = (r) => head(r.place.reads) + `uniform int uStep, uLimit; uniform vec3 uEye; uniform mat3 uTurn; uniform vec4 uView, uLens; uniform float uLength;
${r.prelude}${r.place.code}
void main(){
  vec4 c=vec4(0.,0.,0.,1.); vec2 at=floor(iResolution.xy*.5)+.5; wi_mode=uStep; wi_limit=uLimit;
  if(uStep==1){ int i=int(gl_FragCoord.x); at=iResolution.xy*.5+(i==1?vec2(1,0):i==2?vec2(0,1):i==3?vec2(-1,0):i==4?vec2(0,-1):vec2(0))*iResolution.y*.25; }
  else { vec2 s=(gl_FragCoord.xy-uView.xy)/uView.zw*2.-1.; wi_rayO=uEye; wi_rayD=normalize(uTurn*vec3(s*uLens.xy+uLens.zw,1.))*uLength; }
  wi_coord=vec4(at,0.,1.); mainImage(c,at);
  wi_out=uStep==1?(gl_FragCoord.y<1.?vec4(wi_seenO,wi_gotO?1.:0.):vec4(wi_seenD,wi_gotD?1.:0.)):vec4(clamp(c.rgb,0.,1.),1.);
}`;

async function program(source, what) {
  const p = g.createProgram(), parts = [[g.VERTEX_SHADER, '#version 300 es\nvoid main(){ gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0.,1.); }'], [g.FRAGMENT_SHADER, source]].map(([t, s]) => { const h = g.createShader(t); g.shaderSource(h, s); g.compileShader(h); g.attachShader(p, h); return h; });
  g.linkProgram(p);
  while (later && !g.getProgramParameter(p, later.COMPLETION_STATUS_KHR) && !g.isContextLost()) await new Promise((r) => setTimeout(r, 30));
  if (!g.getProgramParameter(p, g.LINK_STATUS)) { const log = g.getShaderInfoLog(parts[1]) || g.getProgramInfoLog(p) || 'unknown reason'; g.deleteProgram(p); throw Error(`${what}: the browser cannot compile this. ${log.split('\n')[0]}`); }
  parts.forEach((h) => g.deleteShader(h));
  const found = {}; return { p, at: (n) => found[n] ?? (found[n] = g.getUniformLocation(p, n)) };
}
function target(w, h, format) {
  const t = g.createTexture(), f = g.createFramebuffer(); g.bindTexture(g.TEXTURE_2D, t); g.texStorage2D(g.TEXTURE_2D, 1, format, w, h);
  for (const [k, v] of [[g.TEXTURE_MIN_FILTER, g.LINEAR], [g.TEXTURE_MAG_FILTER, g.LINEAR], [g.TEXTURE_WRAP_S, g.CLAMP_TO_EDGE], [g.TEXTURE_WRAP_T, g.CLAMP_TO_EDGE]]) g.texParameteri(g.TEXTURE_2D, k, v);
  g.bindFramebuffer(g.FRAMEBUFFER, f); g.framebufferTexture2D(g.FRAMEBUFFER, g.COLOR_ATTACHMENT0, g.TEXTURE_2D, t, 0); g.clearBufferfv(g.COLOR, 0, [0, 0, 0, 0]); return { t, f };
}

// The textures of Shadertoy are not here. A channel gets noise, or a plain sky for a cubemap, as in the Unity package.
const noise = (x, y, z, c) => { let h = Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(z, 1274126177) + Math.imul(c, 974634777) | 0; h = Math.imul(h ^ h >>> 13, 1103515245); h = Math.imul(h ^ h >>> 16, 1911520717); return (h ^ h >>> 15) >>> 24; };
const made = {};
function texture(kind) {
  if (made[kind]) return made[kind];
  const t = made[kind] = g.createTexture(), type = KINDS[kind], [w, h, d] = SIZES[kind]; g.bindTexture(type, t);
  const fill = (f) => { const a = new Uint8Array(w * h * d * 4); let i = 0; for (let z = 0; z < d; z++) for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { a.set(f(x, y, z), i); i += 4; } return a; };
  // green is red moved by 37 and 17 pixels, and alpha is blue moved the same way: shaders use that to read two layers of noise at once
  if (kind === '2D') g.texImage2D(type, 0, g.RGBA8, w, h, 0, g.RGBA, g.UNSIGNED_BYTE, fill((x, y) => [noise(x + 37 & 255, y + 17 & 255, 0, 0), noise(x, y, 0, 0), noise(x + 37 & 255, y + 17 & 255, 0, 1), noise(x, y, 0, 1)]));
  else if (kind === '3D') g.texImage3D(type, 0, g.RGBA8, w, h, d, 0, g.RGBA, g.UNSIGNED_BYTE, fill((x, y, z) => [0, 1, 2, 3].map((c) => noise(x, y, z, c))));
  else for (let s = 0; s < 6; s++) g.texImage2D(g.TEXTURE_CUBE_MAP_POSITIVE_X + s, 0, g.RGBA8, w, h, 0, g.RGBA, g.UNSIGNED_BYTE, fill((x, y) => { const u = (x + .5) / w * 2 - 1, v = (y + .5) / h * 2 - 1, up = (s === 2 ? 1 : s === 3 ? -1 : -v) / Math.hypot(1, u, v), k = Math.max(up, 0); return up < 0 ? [70, 66, 62, 255] : [200 - 130 * k, 215 - 95 * k, 235 - 45 * k, 255]; }));
  g.generateMipmap(type); g.texParameteri(type, g.TEXTURE_MIN_FILTER, g.LINEAR_MIPMAP_LINEAR); g.texParameteri(type, g.TEXTURE_MAG_FILTER, g.LINEAR); return t;
}

function inputs(q, reads, size, seconds, step) {
  const { at } = q, sizes = new Float32Array(12); g.useProgram(q.p);
  reads.forEach((r, i) => {
    g.activeTexture(g.TEXTURE0 + i); const b = r.length === 1 && place.buffers.find((x) => x.pass === 'ABCD'.indexOf(r) + 1);
    if (KINDS[r]) g.bindTexture(KINDS[r], texture(r)); else g.bindTexture(g.TEXTURE_2D, b ? b.front.t : place.black.t);
    g.uniform1i(at('iChannel' + i), i); sizes.set(SIZES[r] ?? (b ? [...BUFFER, 1] : [1, 1, 1]), i * 3);
  });
  g.uniform3f(at('iResolution'), size[0], size[1], 1); g.uniform1f(at('iTime'), seconds); g.uniform1f(at('iTimeDelta'), 1 / 60); g.uniform1f(at('iFrameRate'), 60); g.uniform1f(at('iSampleRate'), 44100); g.uniform1i(at('iFrame'), step);
  g.uniform4f(at('iMouse'), 0, 0, 0, 0); g.uniform4f(at('iDate'), 2026, 0, 1, seconds); g.uniform1fv(at('iChannelTime'), [seconds, seconds, seconds, seconds]); g.uniform3fv(at('iChannelResolution'), sizes);
  for (const s of place.settings) if (s.live) { const u = at(s.name), v = s.value; if (!u) continue; if (s.type === 'int' || s.type === 'bool') g.uniform1i(u, Math.round(v[0])); else g[`uniform${v.length}fv`](u, v); }
}
const triangle = () => g.drawArrays(g.TRIANGLES, 0, 3);
function stepBuffers() {
  place.step++; g.viewport(0, 0, ...BUFFER);
  for (const b of place.buffers) { inputs(b.program, b.reads, BUFFER, place.time, place.step - 1); g.bindFramebuffer(g.FRAMEBUFFER, b.back.f); triangle(); [b.front, b.back] = [b.back, b.front]; }
}
/** What the shader is told the size of the picture is. One that looks things up in a buffer counts in its pixels. */
const told = (w, h) => place.buffers.length ? BUFFER : [w, h];
const frame = () => place.buffers.length ? place.step - 1 : Math.floor(place.time * 60);

/** The shader's own camera, from the rays of five pixels, made level. The same as Builder.Look and Builder.Level in Unity. */
function findCamera() {
  const t = target(5, 2, g.RGBA32F), q = place.program; inputs(q, place.reads, told(1920, 1080), 0, frame()); g.uniform1i(q.at('uStep'), 1); g.uniform1i(q.at('uLimit'), 0);
  g.bindFramebuffer(g.FRAMEBUFFER, t.f); g.viewport(0, 0, 5, 2); triangle(); const a = new Float32Array(40); g.readPixels(0, 0, 5, 2, g.RGBA, g.FLOAT, a); g.deleteTexture(t.t); g.deleteFramebuffer(t.f);
  const px = (i) => [...a.slice(i * 4, i * 4 + 3)], O = [0, 1, 2, 3, 4].map(px), D = [5, 6, 7, 8, 9].map(px), n = D.map(norm);
  if ([5, 6, 7, 8, 9].some((i) => a[i * 4 + 3] < .5)) throw Error('The shader never reaches its camera ray.');
  let r = add(n[1], n[3], -1), u = add(n[2], n[4], -1), eye = O[0]; const f = n[0];
  if (!(len(r) > 1e-4 && len(u) > 1e-4) || !O[0].every(Number.isFinite)) throw Error('Every pixel looks in the same direction, so there is no 3D camera to replace.');
  if (len(add(O[1], O[0], -1)) > 1e-5) eye = add(O[1], n[1], -dot(add(O[1], O[3], -1), r) / dot(r, r)); // rays that start at the screen instead of the eye
  r = norm(add(r, f, -dot(r, f))); u = add(u, f, -dot(u, f)); u = norm(add(u, r, -dot(u, r)));
  const up = [[0, 1, 0], [0, 0, 1], [0, -1, 0], [0, 0, -1]].map((x) => [x, Math.round(dot(x, u) * 20)]).sort((x, y) => y[1] - x[1])[0][0], hand = Math.sign(dot(cross(u, f), r));
  let level = add(f, up, -dot(f, up)); if (len(level) < .05) level = mul(add(u, up, -dot(u, up)), -Math.sign(dot(f, up))); level = norm(level);
  place.camera = { eye, up, forward: level, right: mul(cross(up, level), hand), length: len(D[0]) };
}

/** Draws one eye. at: metres from the start, right, up and forward. x, y, z: the axes of the eye in the same directions. lens: half the width and height of the view at one metre, and how far it is off centre. */
function drawEye(view, at, [x, y, z], lens) {
  const c = place.camera, q = place.program, k = place.units, world = (v) => [0, 1, 2].map((i) => c.right[i] * v[0] + c.up[i] * v[1] + c.forward[i] * v[2]);
  inputs(q, place.reads, told(view[2], view[3]), place.time, frame()); g.uniform1i(q.at('uStep'), 2); g.uniform1i(q.at('uLimit'), place.steps); g.uniform1f(q.at('uLength'), c.length);
  g.uniform3fv(q.at('uEye'), add(c.eye, world(at), k)); g.uniformMatrix3fv(q.at('uTurn'), false, [...world(x), ...world(y), ...world(z)]); g.uniform4fv(q.at('uView'), view); g.uniform4fv(q.at('uLens'), lens);
  g.viewport(...view); triangle();
}

// ---- walking ----
const body = { at: [0, 0, 0], yaw: 0, pitch: 0 }, held = new Set(), fingers = new Map(); let playing = true, untilStep = 0;
const flat = (yaw) => [[Math.cos(yaw), 0, -Math.sin(yaw)], [0, 1, 0], [Math.sin(yaw), 0, Math.cos(yaw)]];
const walk = (yaw, right, up, forward) => { const [r, , f] = flat(yaw); body.at = add(add(add(body.at, r, right), [0, 1, 0], up), f, forward); };
function back() { body.at = [0, 0, 0]; body.yaw = body.pitch = 0; if (place) { place.time = 0; clearBuffers(); } }
function clearBuffers() { place.step = 0; for (const b of place.buffers) for (const t of [b.front, b.back]) { g.bindFramebuffer(g.FRAMEBUFFER, t.f); g.clearBufferfv(g.COLOR, 0, [0, 0, 0, 0]); } if (place.buffers.length) stepBuffers(); }
canvas.addEventListener('pointerdown', (e) => { canvas.setPointerCapture(e.pointerId); fingers.set(e.pointerId, [e.clientX, e.clientY]); canvas.focus(); });
canvas.addEventListener('pointermove', (e) => {
  const was = fingers.get(e.pointerId); if (!was) return; const dx = e.clientX - was[0], dy = e.clientY - was[1]; fingers.set(e.pointerId, [e.clientX, e.clientY]);
  if (fingers.size > 1) walk(body.yaw, -dx * .005, 0, -dy * .01); else { body.yaw += dx * .004; body.pitch = Math.max(-1.5, Math.min(1.5, body.pitch - dy * .004)); }
});
for (const n of ['pointerup', 'pointercancel']) canvas.addEventListener(n, (e) => fingers.delete(e.pointerId));
canvas.addEventListener('keydown', (e) => { if (!e.ctrlKey && !e.metaKey && /^(Key[WASDQE]|Arrow\w+)$/.test(e.code)) { held.add(e.code); e.preventDefault(); } });
canvas.addEventListener('keyup', (e) => held.delete(e.code)); canvas.addEventListener('blur', () => held.clear());

function advance(dt) {
  if (!playing) return; place.time += dt; untilStep -= dt;
  if (place.buffers.length && untilStep <= 0) { untilStep = Math.max(untilStep + 1 / 60, 0); stepBuffers(); }
}
let last = 0, slow = 0, shown = 0, frames = 0;
function onPage(now) {
  if (headset) return; requestAnimationFrame(onPage); const dt = Math.min((now - last) / 1000, .1); last = now; if (!place || busy || g.isContextLost() || !canvas.clientWidth) return;
  const on = (...k) => k.some((x) => held.has(x)) ? 1 : 0, v = dt * 2.5; walk(body.yaw, (on('KeyD', 'ArrowRight') - on('KeyA', 'ArrowLeft')) * v, (on('KeyE') - on('KeyQ')) * v, (on('KeyW', 'ArrowUp') - on('KeyS', 'ArrowDown')) * v);
  const k = +$('scale').value, w = Math.max(16, Math.round(canvas.clientWidth * k)), h = Math.max(16, Math.round(canvas.clientHeight * k)); if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  advance(dt); const [r, , f] = flat(body.yaw), c = Math.cos(body.pitch), s = Math.sin(body.pitch), up = Math.tan(.6);
  g.bindFramebuffer(g.FRAMEBUFFER, null); drawEye([0, 0, w, h], body.at, [r, add(mul([0, 1, 0], c), f, -s), add(mul(f, c), [0, 1, 0], s)], [up * w / h, up, 0, 0]);
  frames++; if (now - shown > 700) { const fps = frames * 1000 / (now - shown); $('fps').textContent = `${fps.toFixed(0)} fps, ${w} x ${h}`; frames = 0; shown = now; slow = fps < 25 && document.hasFocus() ? slow + 1 : 0; if (slow > 1 && k > .25) { $('scale').value = Math.max(.25, k * .7); slow = 0; } }
}

// ---- in a headset ----
let headset = null, turned = false;
async function enter() {
  if (headset) return headset.end();
  if (!place) return say('Walk into a shader first.', true);
  try {
    const session = await navigator.xr.requestSession('immersive-vr', { optionalFeatures: ['local-floor'] }); await g.makeXRCompatible();
    session.updateRenderState({ baseLayer: new XRWebGLLayer(session, g, { antialias: false, depth: false, framebufferScaleFactor: +$('scale').value }) });
    // the camera of the shader is 1.6 m above the floor, as in the world
    let space, floor = 1.6; try { space = await session.requestReferenceSpace('local-floor'); } catch { space = await session.requestReferenceSpace('local'); floor = 0; }
    headset = session; body.pitch = 0; $('vr').textContent = 'Leave VR'; let before = 0, start = 0, count = 0, longest = 0;
    session.addEventListener('end', () => { const layer = count / Math.max((before - start) / 1000, .001); headset = null; $('vr').textContent = 'Enter VR'; if (count > 30) say(`In VR: ${layer.toFixed(0)} frames a second on average, longest wait ${longest.toFixed(0)} ms, resolution ${Math.round($('scale').value * 100)}%.`); last = performance.now(); requestAnimationFrame(onPage); });
    session.requestAnimationFrame(function draw(now, xr) {
      session.requestAnimationFrame(draw); const dt = before ? Math.min((now - before) / 1000, .1) : 0; before = now; count++; if (count === 30) { start = now; count = 30; } if (count > 60) longest = Math.max(longest, dt * 1000);
      const pose = xr.getViewerPose(space); if (!pose || !place || busy) return; const m = pose.transform.matrix, gaze = body.yaw + Math.atan2(-m[8], m[10]);
      for (const i of session.inputSources) { const a = i.gamepad?.axes; if (!a || a.length < 4) continue; const x = Math.abs(a[2]) > .15 ? a[2] : 0, y = Math.abs(a[3]) > .15 ? a[3] : 0; if (i.handedness === 'right') { if (Math.abs(x) > .7 && !turned) { turnAround(pose, Math.sign(x) * Math.PI / 4); turned = true; } else if (Math.abs(x) < .3) turned = false; } else walk(gaze, x * dt * 2, 0, -y * dt * 2); }
      advance(dt); const layer = session.renderState.baseLayer; g.bindFramebuffer(g.FRAMEBUFFER, layer.framebuffer);
      for (const view of pose.views) {
        const p = view.projectionMatrix, e = view.transform.matrix, v = layer.getViewport(view), [r, , f] = flat(body.yaw), turn = (a) => add(add(mul(r, a[0]), [0, 1, 0], a[1]), f, -a[2]);
        drawEye([v.x, v.y, v.width, v.height], add(body.at, turn([e[12], e[13] - floor, e[14]])), [turn([e[0], e[1], e[2]]), turn([e[4], e[5], e[6]]), mul(turn([e[8], e[9], e[10]]), -1)], [1 / p[0], 1 / p[5], p[8] / p[0], p[9] / p[5]]);
      }
    });
  } catch (e) { say('VR did not start: ' + e.message, true); }
}
/** Turns around the head, not around the middle of the room. */
function turnAround(pose, angle) {
  const m = pose.transform.matrix, here = (yaw) => { const [r, , f] = flat(yaw); return add(mul(r, m[12]), f, -m[14]); }, was = here(body.yaw); body.yaw += angle; body.at = add(add(body.at, was), here(body.yaw), -1);
}

// ---- the page ----
function say(text, bad) { $('message').textContent = text; $('message').className = bad ? 'bad' : ''; }
const pass = () => tab === 0 ? 0 : tab - 1, text = () => tab === 1 ? shader.common : shader.code[pass()];
function showTabs() {
  $('tabs').replaceChildren(...TABS.map((n, i) => { const b = document.createElement('button'); b.type = 'button'; b.textContent = n.replace('Buffer ', ''); b.title = b.ariaLabel = n; b.role = 'tab'; b.ariaSelected = String(i === tab); if (i === 1 ? shader.common : shader.code[i ? i - 1 : 0]) b.className = 'full'; b.onclick = () => { tab = i; showTabs(); }; return b; }));
  if ($('code').value !== text()) $('code').value = text(); $('code').setAttribute('aria-label', 'GLSL of ' + TABS[tab]); showChannels();
}
function showChannels() {
  const p = pass(), used = tab === 1 ? [] : [0, 1, 2, 3].filter((i) => new RegExp(`\\biChannel${i}\\b`).test(text()));
  $('channels').replaceChildren(...used.map((i) => { const s = document.createElement('select'); for (const [v, n] of Object.entries(READS)) s.add(new Option(v === '' && shader.code[i + 1] ? `Automatic: ${READS['ABCD'[i]]}` : n, v)); s.value = shader.reads[p][i]; s.onchange = () => { shader.reads[p][i] = s.value; walkIn(); }; return field('Channel ' + i, '', s); }));
}
function field(name, note, ...parts) { const d = document.createElement('label'); d.className = 'field' + (parts.length < 2 ? ' two' : ''); d.title = note; const n = document.createElement('span'); n.textContent = name; d.append(n, ...parts); return d; }
const input = (type, more) => Object.assign(document.createElement('input'), { type }, more);
function number(name, note, value, min, max, step, set) {
  const r = input('range', { min: Math.min(min, value), max: Math.max(max, value), step }), n = input('number', { step: 'any' }); r.value = n.value = value; n.ariaLabel = name;
  r.oninput = () => { n.value = r.value; set(+r.value); }; n.onchange = () => { if (n.value === '') return; r.value = n.value; set(+n.value); }; return field(name, note, r, n);
}
let soon;
function showSettings() {
  const all = [], title = (t) => { const h = document.createElement('h2'); h.textContent = t; all.push(h); }, hex = (v) => '#' + v.slice(0, 3).map((x) => Math.round(Math.max(0, Math.min(1, x)) * 255).toString(16).padStart(2, '0')).join('');
  if (place.settings.length) title('From the shader itself');
  for (const s of place.settings) {
    const done = () => { shader.values[s.name] = [...s.value]; if (!s.live) { clearTimeout(soon); soon = setTimeout(() => walkIn(true), 350); } };
    if (s.type === 'bool') { const c = input('checkbox', { checked: s.value[0] !== 0 }); c.onchange = () => { s.value = [c.checked ? 1 : 0]; done(); }; all.push(field(s.label, s.note, c)); }
    else if (!s.live && !shader.fixed) { if (s.value.length > 1) continue; const n = input('number', { value: s.value[0], step: s.type === 'int' ? 1 : 'any' }); n.onchange = () => { if (n.value !== '') { s.value = [+n.value]; done(); } }; all.push(field(s.label, s.note, n)); }
    else if (s.color) { const c = input('color', { value: hex(s.value) }); c.oninput = () => { s.value = [...[1, 3, 5].map((i) => parseInt(c.value.slice(i, i + 2), 16) / 255), ...s.value.slice(3)]; done(); }; all.push(field(s.label, s.note, c)); }
    else s.value.forEach((v, i) => all.push(number(s.label + (s.value.length > 1 ? ' ' + 'xyzw'[i] : ''), s.note, v, s.min, s.max, s.type === 'int' ? 1 : 'any', (x) => { s.value[i] = x; done(); })));
  }
  title('Place'); all.push(number('Units per metre', 'How big the world is around you.', place.units, .1, 10, .1, (x) => { place.units = Math.max(x, .001); }));
  if (place.loop) all.push(number('Most steps', 'Lower is faster. 0 leaves it to the shader.', place.steps, 0, 256, 1, (x) => { place.steps = Math.round(x); }));
  $('settings').replaceChildren(...all);
}
function drop(p) { if (!p) return; g.deleteProgram(p.program?.p); for (const b of p.buffers) { g.deleteProgram(b.program?.p); for (const t of [b.front, b.back]) if (t) { g.deleteTexture(t.t); g.deleteFramebuffer(t.f); } } if (p.black) { g.deleteTexture(p.black.t); g.deleteFramebuffer(p.black.f); } }

/** Whether almost nothing of the old text is left at the start and the end. */
function another(old, now) { const most = Math.min(old.length, now.length); let a = 0, b = 0; if (old.trim().length < 40 || now.trim().length < 40) return false; while (a < most && old[a] === now[a]) a++; while (b < most - a && old[old.length - 1 - b] === now[now.length - 1 - b]) b++; return a + b < old.length * .3; }

/** Converts what is in the tabs and walks into it. keep: only a value changed, so you stay where you are. */
async function walkIn(keep) {
  if (!convert) return; const id = ++busy; say('Converting and compiling. A large shader takes a while.'); $('go').disabled = true; await new Promise((r) => setTimeout(r, 20));
  const old = place; let next;
  try {
    if (!keep) shader.fixed = false;
    let r = JSON.parse(convert(JSON.stringify(shader))); if (r.error) throw Error(r.error);
    next = { settings: r.settings, loop: r.loop, reads: r.place.reads, buffers: r.buffers, units: old && keep ? old.units : 1, steps: old && keep ? old.steps : 0, time: old && keep ? old.time : 0, step: 0 };
    try { next.program = await program(placeSource(r), r.name); } catch (e) {
      // WebGL does not allow a number that can change inside a const. Then every number is built in, and changing one converts the shader again.
      if (shader.fixed || !r.settings.some((s) => s.live)) throw e; shader.fixed = true; r = JSON.parse(convert(JSON.stringify(shader))); if (r.error) throw Error(r.error); Object.assign(next, { settings: r.settings, reads: r.place.reads, buffers: r.buffers }); next.program = await program(placeSource(r), r.name);
    }
    for (const b of next.buffers) b.program = await program(bufferSource(b), TABS[b.pass + 1]);
    if (id !== busy) return drop(next);
    next.black = target(1, 1, g.RGBA8); for (const b of next.buffers) { b.front = target(...BUFFER, smooth ? g.RGBA32F : g.RGBA16F); b.back = target(...BUFFER, smooth ? g.RGBA32F : g.RGBA16F); }
    place = next; if (next.buffers.length) for (let i = 0; i < 4; i++) stepBuffers(); findCamera(); drop(old); if (!keep) back(); showSettings();
    say(r.itself ? `${r.name} mixes with its own last picture. That picture cannot follow a head, so it is black here and the shader can look wrong.` : r.name === 'Image' ? '' : `You are in ${r.name}, the pass that has the camera.`);
  } catch (e) { if (next && next !== old) { place = old; drop(next); } say(e.message, true); } finally { if (id === busy) { busy = 0; $('go').disabled = false; } }
}
async function example(name) {
  const get = async (n) => { const r = await fetch(`examples/${encodeURIComponent(n)}.glsl`); return r.ok ? r.text() : ''; }; shader = empty(); shader.code[0] = await get(name); if (name === 'Rain') { shader.common = await get('Rain common'); shader.code[1] = await get('Rain buffer A'); } tab = 0; showTabs(); await walkIn();
}
// a link holds the whole shader behind the #, which a browser does not send to a server
const pipe = async (data, by) => new Uint8Array(await new Response(new Blob([data]).stream().pipeThrough(by)).arrayBuffer());
const pack = async (o) => { const a = await pipe(JSON.stringify(o), new CompressionStream('deflate-raw')); let s = ''; for (const b of a) s += String.fromCharCode(b); return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, ''); };
const unpack = async (s) => { const o = JSON.parse(new TextDecoder().decode(await pipe(Uint8Array.from(atob(s.replace(/-/g, '+').replace(/_/g, '/')), (c) => c.charCodeAt(0)), new DecompressionStream('deflate-raw')))), e = empty(), t = (x) => typeof x === 'string' ? x : ''; e.common = t(o.common); e.code = e.code.map((_, i) => t(o.code?.[i])); e.reads = e.reads.map((r, i) => r.map((_, c) => t(o.reads?.[i]?.[c]) in READS ? t(o.reads?.[i]?.[c]) : '')); for (const [k, v] of Object.entries(o.values ?? {})) if (Array.isArray(v) && v.every(Number.isFinite)) e.values[k] = v; return e; };

$('code').oninput = () => { if (tab === 0 && another(shader.code[0], $('code').value)) { const now = $('code').value; shader = empty(); shader.code[0] = now; showTabs(); } if (tab === 1) shader.common = $('code').value; else shader.code[pass()] = $('code').value; const b = $('tabs').children[tab]; b.className = $('code').value ? 'full' : ''; showChannels(); };
$('go').onclick = () => walkIn(); $('back').onclick = back; $('play').onclick = () => { playing = !playing; $('play').textContent = playing ? 'Pause' : 'Play'; }; $('vr').onclick = enter;
$('example').onchange = (e) => { if (e.target.value) example(e.target.value); e.target.value = ''; };
$('link').onclick = async () => { const url = location.href.split('#')[0] + '#' + await pack(shader); try { await navigator.clipboard.writeText(url); say(url.length > 8000 ? `Link copied. It is ${Math.round(url.length / 1000)} thousand characters long, which some chats cut off.` : 'Link copied.'); } catch { history.replaceState(null, '', url); say('The link is in the address bar.'); } };
async function open() { if (location.hash.length > 20) try { shader = await unpack(location.hash.slice(1)); tab = 0; showTabs(); return await walkIn(); } catch { say('This link is damaged.', true); return; } await example('Hall'); }
addEventListener('hashchange', open);
canvas.addEventListener('webglcontextlost', () => say('The graphics card stopped drawing, often because the shader is too heavy. Reload the page.', true));

if (/OculusBrowser/.test(navigator.userAgent)) $('scale').value = .6; // a standalone headset, where full resolution is too much for most shaders
showTabs();
if (!g || !floats) say('This browser has no WebGL 2 with floating point textures.', true);
else {
  try {
    const { getAssemblyExports, getConfig } = await dotnet.create(); convert = (await getAssemblyExports(getConfig().mainAssemblyName)).Web.Convert;
    navigator.xr?.isSessionSupported('immersive-vr').then((yes) => { $('vr').hidden = !yes; }).catch(() => {}); requestAnimationFrame(onPage); await open();
  } catch (e) { say('The converter did not load: ' + e.message, true); }
}
