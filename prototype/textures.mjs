// The textures of the test bench, the same for the original and the converted shader: noise in 2D and 3D, and a cubemap in which every side looks different.
// Every texture is a list of sizes from large to small. A size holds its pixels as RGBA, for a cubemap six sides after each other.
export const SIZE = { '2D': [256, 256, 1], '3D': [32, 32, 32], Cube: [64, 64, 1] };
const noise = (x, y, z, c) => { let h = Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(z, 1274126177) + Math.imul(c, 974634777) | 0; h = Math.imul(h ^ h >>> 13, 1103515245); h = Math.imul(h ^ h >>> 16, 1911520717); return (h ^ h >>> 15) >>> 24; };

function first(kind) {
  const [w, h, d] = SIZE[kind], sides = kind === 'Cube' ? 6 : 1, a = new Uint8Array(w * h * d * sides * 4); let i = 0;
  for (let s = 0; s < sides; s++) for (let z = 0; z < d; z++) for (let y = 0; y < h; y++) for (let x = 0; x < w; x++, i += 4) {
    // green is red moved by 37 and 17 pixels, and alpha is blue moved the same way: shaders use that to read two layers of noise at once
    if (kind === '2D') { a[i] = noise(x + 37 & 255, y + 17 & 255, 0, 0); a[i + 1] = noise(x, y, 0, 0); a[i + 2] = noise(x + 37 & 255, y + 17 & 255, 0, 1); a[i + 3] = noise(x, y, 0, 1); }
    else if (kind === '3D') for (let c = 0; c < 4; c++) a[i + c] = noise(x, y, z, c);
    else { a[i] = 40 * s + 20; a[i + 1] = x * 4; a[i + 2] = y * 4; a[i + 3] = 255; }
  }
  return a;
}

export function levels(kind) {
  let [w, h, d] = SIZE[kind], a = first(kind); const sides = kind === 'Cube' ? 6 : 1, all = [{ w, h, d, a }];
  while (w > 1 || h > 1 || d > 1) {
    const W = Math.max(1, w >> 1), H = Math.max(1, h >> 1), D = Math.max(1, d >> 1), b = new Uint8Array(W * H * D * sides * 4), fx = w / W, fy = h / H, fz = d / D;
    for (let s = 0, i = 0; s < sides; s++) for (let z = 0; z < D; z++) for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) for (let c = 0; c < 4; c++, i++) {
      let sum = 0; for (let k = 0; k < fz; k++) for (let j = 0; j < fy; j++) for (let q = 0; q < fx; q++) sum += a[(((s * d + z * fz + k) * h + y * fy + j) * w + x * fx + q) * 4 + c];
      b[i] = Math.round(sum / (fx * fy * fz));
    }
    [w, h, d, a] = [W, H, D, b]; all.push({ w, h, d, a });
  }
  return all;
}

/** Runs in the page: makes the textures and gives them to the shader. */
export const bind = (g, p, channels, sizes, data) => {
  const bytes = (s) => Uint8Array.from(atob(s), (c) => c.charCodeAt(0)), sizeOf = new Float32Array(12);
  for (const [i, kind] of Object.entries(channels)) {
    const target = { '2D': g.TEXTURE_2D, '3D': g.TEXTURE_3D, Cube: g.TEXTURE_CUBE_MAP }[kind]; g.activeTexture(g.TEXTURE0 + +i); g.bindTexture(target, g.createTexture());
    data[kind].forEach(({ w, h, d, a }, l) => {
      const all = bytes(a); if (kind === '2D') g.texImage2D(target, l, g.RGBA8, w, h, 0, g.RGBA, g.UNSIGNED_BYTE, all); else if (kind === '3D') g.texImage3D(target, l, g.RGBA8, w, h, d, 0, g.RGBA, g.UNSIGNED_BYTE, all);
      else for (let s = 0; s < 6; s++) g.texImage2D(g.TEXTURE_CUBE_MAP_POSITIVE_X + s, l, g.RGBA8, w, h, 0, g.RGBA, g.UNSIGNED_BYTE, all.subarray(s * w * h * 4, (s + 1) * w * h * 4));
    });
    g.texParameteri(target, g.TEXTURE_MIN_FILTER, g.LINEAR_MIPMAP_LINEAR); g.texParameteri(target, g.TEXTURE_MAG_FILTER, g.LINEAR); g.uniform1i(g.getUniformLocation(p, 'iChannel' + i), +i); sizeOf.set(sizes[kind], i * 3);
  }
  g.activeTexture(g.TEXTURE0); g.uniform3fv(g.getUniformLocation(p, 'iChannelResolution'), sizeOf);
};
