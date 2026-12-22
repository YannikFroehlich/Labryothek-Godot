// Small sculpting kit: shapes are distance functions f(x, y, z) in metres, negative inside. No dependencies.
import zlib from 'node:zlib';

export const clamp = (v, a = 0, b = 1) => v < a ? a : v > b ? b : v;
export const mix = (a, b, t) => a + (b - a) * t;
export const smooth = (a, b, v) => { const t = clamp((v - a) / (b - a)); return t * t * (3 - 2 * t); };
export const smin = (a, b, k) => { const h = Math.max(k - Math.abs(a - b), 0) / k; return Math.min(a, b) - h * h * k * 0.25; };
export const smax = (a, b, k) => -smin(-a, -b, k);

const hash = (x, y, z) => { let h = Math.imul(x, 374761393) ^ Math.imul(y, 668265263) ^ Math.imul(z, 1440662683); h = Math.imul(h ^ (h >>> 13), 1274126177); return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };
export function noise(x, y, z) { // -1..1
  const X = Math.floor(x), Y = Math.floor(y), Z = Math.floor(z);
  const f = t => t * t * (3 - 2 * t), u = f(x - X), v = f(y - Y), w = f(z - Z);
  const row = (j, k) => mix(hash(X, Y + j, Z + k), hash(X + 1, Y + j, Z + k), u);
  return 2 * mix(mix(row(0, 0), row(1, 0), v), mix(row(0, 1), row(1, 1), v), w) - 1;
}

export const ball = (cx, cy, cz, rx, ry = rx, rz = rx) => (x, y, z) => {
  const a = (x - cx) / rx, b = (y - cy) / ry, c = (z - cz) / rz;
  const k0 = Math.hypot(a, b, c), k1 = Math.hypot(a / rx, b / ry, c / rz);
  return k1 < 1e-9 ? -Math.min(rx, ry, rz) : k0 * (k0 - 1) / k1;
};
export function cone(a, b, r1, r2 = r1) {
  const bx = b[0] - a[0], by = b[1] - a[1], bz = b[2] - a[2], bb = bx * bx + by * by + bz * bz;
  return (x, y, z) => {
    const px = x - a[0], py = y - a[1], pz = z - a[2], h = clamp((px * bx + py * by + pz * bz) / bb);
    return Math.hypot(px - bx * h, py - by * h, pz - bz * h) - mix(r1, r2, h);
  };
}
/** Chain of cones through [x, y, z, r] points. */
export function limb(points, k = 0.02) {
  const cones = points.slice(1).map((p, i) => cone(points[i], p, points[i][3], p[3]));
  return (x, y, z) => { let d = 1e9; for (const c of cones) d = smin(d, c(x, y, z), k); return d; };
}
/** Box in its own frame: at = {o, x, y, z} with unit axes. */
export function box(at, hx, hy, hz, r = 0.003) {
  const { o, x: X, y: Y, z: Z } = at;
  return (x, y, z) => {
    const px = x - o[0], py = y - o[1], pz = z - o[2];
    const a = Math.abs(px * X[0] + py * X[1] + pz * X[2]) - hx + r, b = Math.abs(px * Y[0] + py * Y[1] + pz * Y[2]) - hy + r, c = Math.abs(px * Z[0] + py * Z[1] + pz * Z[2]) - hz + r;
    return Math.hypot(Math.max(a, 0), Math.max(b, 0), Math.max(c, 0)) + Math.min(Math.max(a, b, c), 0) - r;
  };
}
export const V = {
  add: (a, b, s = 1) => [a[0] + b[0] * s, a[1] + b[1] * s, a[2] + b[2] * s], sub: (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]],
  dot: (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], cross: (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]],
  len: a => Math.hypot(...a), norm: a => { const l = Math.hypot(...a) || 1; return [a[0] / l, a[1] / l, a[2] / l]; }, mix: (a, b, t) => a.map((v, i) => mix(v, b[i], t)),
};
/** Frame at o looking along z, with "up" as close to y as possible. */
export function frame(o, z, up = [0, 1, 0], roll = 0) {
  z = V.norm(z); let x = V.norm(V.cross(up, z)), y = V.cross(z, x);
  if (roll) { const c = Math.cos(roll), s = Math.sin(roll); [x, y] = [V.add(V.add([0, 0, 0], x, c), y, s), V.add(V.add([0, 0, 0], y, c), x, -s)]; }
  return { o, x, y, z };
}
export const ringAt = (at, R, r) => (x, y, z) => { // torus round the frame's z
  const p = [x - at.o[0], y - at.o[1], z - at.o[2]];
  return Math.hypot(Math.hypot(V.dot(p, at.x), V.dot(p, at.y)) - R, V.dot(p, at.z)) - r;
};
/** Body of elliptical cross sections [y, rx, rz, cz], a smooth curve through them. */
export function loft(rings) {
  const at = (i, c) => rings[clamp(i, 0, rings.length - 1)][c] ?? 0;
  return (x, y, z) => {
    let i = 0; while (i < rings.length - 2 && y > rings[i + 1][0]) i++;
    const t = clamp((y - rings[i][0]) / (rings[i + 1][0] - rings[i][0]));
    const curve = c => { const a = at(i - 1, c), b = at(i, c), d = at(i + 1, c), e = at(i + 2, c); return b + 0.5 * t * (d - a + t * (2 * a - 5 * b + 4 * d - e + t * (3 * (b - d) + e - a))); };
    const rx = curve(1), rz = curve(2), a = x / rx, b = (z - curve(3)) / rz, k0 = Math.hypot(a, b), k1 = Math.hypot(a / rx, b / rz);
    const side = k1 < 1e-9 ? -Math.min(rx, rz) : k0 * (k0 - 1) / k1;
    return Math.max(side, y - rings[rings.length - 1][0], rings[0][0] - y);
  };
}

const LOW = [-0.75, -0.02, -0.5], HIGH = [0.75, 1.95, 0.4];
export function bounds(f, LO = LOW, HI = HIGH) {
  const s = 0.025, lo = [9, 9, 9], hi = [-9, -9, -9];
  for (let x = LO[0]; x <= HI[0]; x += s) for (let y = LO[1]; y <= HI[1]; y += s) for (let z = LO[2]; z <= HI[2]; z += s)
    if (f(x, y, z) < s * 1.1) { lo[0] = Math.min(lo[0], x); lo[1] = Math.min(lo[1], y); lo[2] = Math.min(lo[2], z); hi[0] = Math.max(hi[0], x); hi[1] = Math.max(hi[1], y); hi[2] = Math.max(hi[2], z); }
  if (lo[0] > hi[0]) throw new Error('empty shape');
  return [lo.map(v => v - s), hi.map(v => v + s)];
}
export function gradient(f, p, h = 0.0012) {
  const [x, y, z] = p;
  return V.norm([f(x + h, y, z) - f(x - h, y, z), f(x, y + h, z) - f(x, y - h, z), f(x, y, z + h) - f(x, y, z - h)]);
}
/** Surface nets: the skin of a shape as triangles, points pulled exactly onto it. */
export function skin(f, res, [lo, hi]) {
  const n = lo.map((v, i) => Math.ceil((hi[i] - v) / res) + 1), [nx, ny, nz] = n;
  const d = new Float32Array(nx * ny * nz), id = (i, j, k) => (i * ny + j) * nz + k;
  for (let i = 0; i < nx; i++) for (let j = 0; j < ny; j++) for (let k = 0; k < nz; k++) d[id(i, j, k)] = f(lo[0] + i * res, lo[1] + j * res, lo[2] + k * res);
  const cell = new Int32Array(d.length).fill(-1), points = [], tris = [];
  for (let i = 0; i < nx - 1; i++) for (let j = 0; j < ny - 1; j++) for (let k = 0; k < nz - 1; k++) {
    let count = 0, sx = 0, sy = 0, sz = 0;
    const edge = (a, b, ax, ay, az, dir) => { const p = d[a], q = d[b]; if ((p < 0) !== (q < 0)) { const t = p / (p - q); sx += ax + (dir === 0 ? t : 0); sy += ay + (dir === 1 ? t : 0); sz += az + (dir === 2 ? t : 0); count++; } };
    for (let a = 0; a < 2; a++) for (let b = 0; b < 2; b++) {
      edge(id(i, j + a, k + b), id(i + 1, j + a, k + b), 0, a, b, 0);
      edge(id(i + a, j, k + b), id(i + a, j + 1, k + b), a, 0, b, 1);
      edge(id(i + a, j + b, k), id(i + a, j + b, k + 1), a, b, 0, 2);
    }
    if (!count) continue;
    let p = [lo[0] + (i + sx / count) * res, lo[1] + (j + sy / count) * res, lo[2] + (k + sz / count) * res];
    for (let step = 0; step < 2; step++) p = V.add(p, gradient(f, p), -clamp(f(...p), -res * 0.5, res * 0.5) * 0.8);
    cell[id(i, j, k)] = points.length; points.push(p);
  }
  const quad = (a, b, c, e, flip) => { if (Math.min(a, b, c, e) < 0) return; flip ? tris.push(a, c, b, a, e, c) : tris.push(a, b, c, a, c, e); };
  for (let i = 1; i < nx - 1; i++) for (let j = 1; j < ny - 1; j++) for (let k = 1; k < nz - 1; k++) {
    const here = d[id(i, j, k)] < 0;
    if (here !== d[id(i + 1, j, k)] < 0) quad(cell[id(i, j - 1, k - 1)], cell[id(i, j, k - 1)], cell[id(i, j, k)], cell[id(i, j - 1, k)], !here);
    if (here !== d[id(i, j + 1, k)] < 0) quad(cell[id(i - 1, j, k - 1)], cell[id(i - 1, j, k)], cell[id(i, j, k)], cell[id(i, j, k - 1)], !here);
    if (here !== d[id(i, j, k + 1)] < 0) quad(cell[id(i - 1, j - 1, k)], cell[id(i, j - 1, k)], cell[id(i, j, k)], cell[id(i - 1, j, k)], !here);
  }
  return { points, normals: points.map(p => gradient(f, p)), tris };
}
/** Fewer triangles where the skin is flat: joins edges as long as it stays within `error` metres (quadric error metrics). */
export function simplify(f, { points, tris }, error) {
  const n = points.length, P = new Float64Array(n * 3), q = new Float64Array(n * 10), T = Int32Array.from(tris), alive = new Uint8Array(tris.length / 3).fill(1), at = Array.from({ length: n }, () => []), stamp = new Uint32Array(n);
  points.forEach((p, i) => P.set(p, i * 3));
  const normal = (a, b, c) => { const ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[c] - P[a], vy = P[c + 1] - P[a + 1], vz = P[c + 2] - P[a + 2]; return [uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx]; };
  for (let t = 0; t < alive.length; t++) {
    const v = [T[t * 3], T[t * 3 + 1], T[t * 3 + 2]], N = V.norm(normal(v[0] * 3, v[1] * 3, v[2] * 3)), d = -(N[0] * P[v[0] * 3] + N[1] * P[v[0] * 3 + 1] + N[2] * P[v[0] * 3 + 2]), k = [N[0] * N[0], N[0] * N[1], N[0] * N[2], N[0] * d, N[1] * N[1], N[1] * N[2], N[1] * d, N[2] * N[2], N[2] * d, d * d];
    for (const i of v) { at[i].push(t); for (let c = 0; c < 10; c++) q[i * 10 + c] += k[c]; }
  }
  const cost = (a, b, x, y, z) => { const k = c => q[a * 10 + c] + q[b * 10 + c]; return k(0) * x * x + 2 * k(1) * x * y + 2 * k(2) * x * z + 2 * k(3) * x + k(4) * y * y + 2 * k(5) * y * z + 2 * k(6) * y + k(7) * z * z + 2 * k(8) * z + k(9); };
  const heap = [], limit = error * error;
  const push = e => { let i = heap.length; heap.push(e); while (i) { const p = (i - 1) >> 1; if (heap[p][0] <= e[0]) break; heap[i] = heap[p]; i = p; } heap[i] = e; };
  const pop = () => { const top = heap[0], e = heap.pop(), m = heap.length; if (m) { let i = 0; for (;;) { let c = 2 * i + 1; if (c >= m) break; if (c + 1 < m && heap[c + 1][0] < heap[c][0]) c++; if (heap[c][0] >= e[0]) break; heap[i] = heap[c]; i = c; } heap[i] = e; } return top; };
  const offer = (a, b) => {
    const A = [P[a * 3], P[a * 3 + 1], P[a * 3 + 2]], B = [P[b * 3], P[b * 3 + 1], P[b * 3 + 2]], M = V.mix(A, B, 0.5), long = V.len(V.sub(A, B));
    let best = null; for (const p of [M, A, B]) { const c = cost(a, b, ...p) + long * long * 2e-4; if (!best || c < best[0]) best = [c, a, b, stamp[a], stamp[b], p]; }
    if (best[0] < limit) push(best);
  };
  for (let t = 0; t < alive.length; t++) for (let k = 0; k < 3; k++) { const a = T[t * 3 + k], b = T[t * 3 + (k + 1) % 3]; if (a < b) offer(a, b); }
  const around = i => { const s = new Set(); for (const t of at[i]) for (let k = 0; k < 3; k++) if (T[t * 3 + k] !== i) s.add(T[t * 3 + k]); return s; };
  while (heap.length) {
    const [, a, b, sa, sb, p] = pop(); if (stamp[a] !== sa || stamp[b] !== sb) continue;
    const na = around(a), nb = around(b); let common = 0; for (const i of na) if (nb.has(i)) common++; if (common !== 2) continue;
    const old = [...P.subarray(a * 3, a * 3 + 3), ...P.subarray(b * 3, b * 3 + 3)]; let ok = true;
    const moved = [...at[a], ...at[b]].filter(t => { const v = [T[t * 3], T[t * 3 + 1], T[t * 3 + 2]]; return !(v.includes(a) && v.includes(b)); }), before = moved.map(t => normal(T[t * 3] * 3, T[t * 3 + 1] * 3, T[t * 3 + 2] * 3));
    P.set(p, a * 3); P.set(p, b * 3);
    for (let i = 0; i < moved.length && ok; i++) { const t = moved[i], now = normal(T[t * 3] * 3, T[t * 3 + 1] * 3, T[t * 3 + 2] * 3); ok = V.dot(V.norm(now), V.norm(before[i])) > 0.6; }
    if (!ok) { P.set(old.slice(0, 3), a * 3); P.set(old.slice(3), b * 3); continue; }
    const keep = new Set(moved);
    for (const t of at[b]) if (!keep.has(t)) alive[t] = 0; else for (let k = 0; k < 3; k++) if (T[t * 3 + k] === b) T[t * 3 + k] = a;
    for (const i of around(a)) at[i] = at[i].filter(t => alive[t]);
    at[a] = moved; at[b] = []; for (let c = 0; c < 10; c++) q[a * 10 + c] += q[b * 10 + c];
    stamp[a]++; stamp[b]++; for (const i of around(a)) offer(a, i);
  }
  const id = new Int32Array(n).fill(-1), left = [], out = [];
  for (let t = 0; t < alive.length; t++) if (alive[t]) for (let k = 0; k < 3; k++) { const i = T[t * 3 + k]; if (id[i] < 0) { id[i] = left.length; left.push([P[i * 3], P[i * 3 + 1], P[i * 3 + 2]]); } out.push(id[i]); }
  return { points: left, normals: left.map(p => gradient(f, p)), tris: out };
}
/** Cloth: a grid of points at(u, t) with thickness; front = side its normal (du x dt) shows to. */
export function sheet(at, nu, nt, thick) {
  const points = [], normals = [], tris = [], uv = [], back = [], w = nu + 1, e = 1e-3;
  for (const side of [1, -1]) for (let j = 0; j <= nt; j++) for (let i = 0; i <= nu; i++) {
    const u = i / nu, t = j / nt, u0 = Math.max(0, u - e), u1 = Math.min(1, u + e), t0 = Math.max(0, t - e), t1 = Math.min(1, t + e);
    const n = V.norm(V.cross(V.sub(at(u1, t), at(u0, t)), V.sub(at(u, t1), at(u, t0)))).map(v => v * side);
    const edge = Math.min(1, Math.min(u, 1 - u) * nu, (1 - t) * nt); // thins out to a closed edge
    points.push(V.add(at(u, t), n, thick * edge * 0.5)); normals.push(n); uv.push([u, t]); back.push(side < 0);
    if (i < nu && j < nt) { const a = (side < 0 ? w * (nt + 1) : 0) + j * w + i; side > 0 ? tris.push(a, a + 1, a + w + 1, a, a + w + 1, a + w) : tris.push(a, a + w + 1, a + 1, a, a + w, a + w + 1); }
  }
  return { points, normals, tris, uv, back };
}

// ---- Quaternions [x, y, z, w] ----
export const Q = {
  id: [0, 0, 0, 1],
  mul: (a, b) => [a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1], a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0], a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3], a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]],
  inv: q => [-q[0], -q[1], -q[2], q[3]],
  axis: (a, t) => { const s = Math.sin(t / 2); return [a[0] * s, a[1] * s, a[2] * s, Math.cos(t / 2)]; },
  euler: (x, y = 0, z = 0) => Q.mul(Q.mul(Q.axis([0, 1, 0], y), Q.axis([1, 0, 0], x)), Q.axis([0, 0, 1], z)),
  rot: (q, v) => { const t = V.cross(q, v).map(c => 2 * c), u = V.cross(q, t); return [v[0] + q[3] * t[0] + u[0], v[1] + q[3] * t[1] + u[1], v[2] + q[3] * t[2] + u[2]]; },
  norm: q => { const l = Math.hypot(...q); return q.map(v => v / l); },
  /** Shortest turn from a to b. */
  arc: (a, b) => { a = V.norm(a); b = V.norm(b); const c = V.cross(a, b); return Q.norm([...c, 1 + V.dot(a, b) + 1e-9]); },
  /** Turns direction d0 (bending towards p0) into d1 (bending towards p1). */
  aim: (d0, p0, d1, p1) => {
    const first = Q.arc(d0, d1); d1 = V.norm(d1);
    const flat = v => V.norm(V.add(v, d1, -V.dot(v, d1))), a = flat(Q.rot(first, p0)), b = flat(p1);
    return Q.norm(Q.mul(Q.axis(d1, Math.atan2(V.dot(V.cross(a, b), d1), V.dot(a, b))), first));
  },
};

// ---- Files ----
export function png(size, pixel) {
  const raw = Buffer.alloc((size * 3 + 1) * size);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) pixel(x, y).forEach((v, c) => raw[y * (size * 3 + 1) + 1 + x * 3 + c] = clamp(Math.round(v), 0, 255));
  const chunk = (type, data) => { const body = Buffer.concat([Buffer.from(type), data]), out = Buffer.alloc(body.length + 8); out.writeUInt32BE(data.length); body.copy(out, 4); out.writeUInt32BE(zlib.crc32(body), body.length + 4); return out; };
  const head = Buffer.alloc(13); head.writeUInt32BE(size); head.writeUInt32BE(size, 4); head[8] = 8; head[9] = 2;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', zlib.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]);
}
/** Normal map of a repeating height(x, y), 0..1. */
export const bumps = (size, height, strength) => {
  const h = new Float32Array(size * size); for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) h[y * size + x] = height(x / size, y / size);
  const at = (x, y) => h[((y + size) % size) * size + (x + size) % size];
  return png(size, (x, y) => V.norm([(at(x - 1, y) - at(x + 1, y)) * strength, (at(x, y + 1) - at(x, y - 1)) * strength, 1]).map(v => v * 127.5 + 127.5));
};
export class Glb {
  constructor() { this.json = { asset: { version: '2.0', generator: 'Labryothek sculpt' }, buffers: [], bufferViews: [], accessors: [] }; this.parts = []; this.size = 0; }
  view(data, target) {
    const buf = Buffer.from(data.buffer ?? data, data.byteOffset ?? 0, data.byteLength), pad = (4 - buf.length % 4) % 4;
    this.json.bufferViews.push({ buffer: 0, byteOffset: this.size, byteLength: buf.length, ...(target && { target }) });
    this.parts.push(buf, Buffer.alloc(pad)); this.size += buf.length + pad;
    return this.json.bufferViews.length - 1;
  }
  accessor(data, type, target, extra = {}) {
    const comp = { Float32Array: 5126, Uint32Array: 5125, Uint8Array: 5121 }[data.constructor.name], width = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT4: 16 }[type];
    this.json.accessors.push({ bufferView: this.view(data, target), componentType: comp, count: data.length / width, type, ...extra });
    return this.json.accessors.length - 1;
  }
  build() {
    this.json.buffers = [{ byteLength: this.size }];
    let text = Buffer.from(JSON.stringify(this.json)); text = Buffer.concat([text, Buffer.alloc((4 - text.length % 4) % 4, 32)]);
    const bin = Buffer.concat(this.parts), head = Buffer.alloc(20), mid = Buffer.alloc(8);
    head.writeUInt32LE(0x46546c67); head.writeUInt32LE(2, 4); head.writeUInt32LE(28 + text.length + bin.length, 8); head.writeUInt32LE(text.length, 12); head.writeUInt32LE(0x4e4f534a, 16);
    mid.writeUInt32LE(bin.length); mid.writeUInt32LE(0x004e4942, 4);
    return Buffer.concat([head, text, mid, bin]);
  }
}
