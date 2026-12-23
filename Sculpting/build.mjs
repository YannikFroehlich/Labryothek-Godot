// node build.mjs: sculpts the figures and bakes their moves (all for Labryothek/Figures), then writes the page Spielfigur.html. node build.mjs <name>: only that one; seite = the page from what is there
import fs from 'node:fs';
import os from 'node:os';
import zlib from 'node:zlib';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { Worker, isMainThread, parentPort, workerData } from 'node:worker_threads';
import { Glb, bumps, png, noise, clamp, V } from './sculpt.mjs';

const here = new URL('./', import.meta.url), games = new URL('../Labryothek/Figures/', here);
const files = { spielfigur: new URL('spielfigur.glb', games), fackel: new URL('fackel.glb', games), geist: new URL('geist.glb', games) };
const wanted = workerData ?? process.argv[2];
if (!wanted) { for (const n of [...Object.keys(files), 'seite']) if (spawnSync(process.execPath, [fileURLToPath(import.meta.url), n], { stdio: 'inherit' }).status) process.exit(1); process.exit(); }
if (wanted === 'seite') {
  const pack = n => zlib.gzipSync(fs.readFileSync(files[n]), { level: 9 }).toString('base64');
  fs.writeFileSync(new URL('Spielfigur.html', here), fs.readFileSync(new URL('page.html', here), 'utf8').replace('/*SPIELFIGUR*/', () => pack('spielfigur')).replace('/*GEIST*/', () => pack('geist')));
  process.exit();
}
const [figure, moves] = await Promise.all({ spielfigur: ['./hero.mjs', './moves.mjs'], geist: ['./ghost.mjs', './ghostmoves.mjs'], fackel: ['./torch.mjs'] }[wanted].map(f => import(f)));
const { measure, make, parts, sheets, bones, joints } = figure;
if (!isMainThread) { parentPort.on('message', ({ i, sizes }) => parentPort.postMessage(sizes ? make(i, sizes) : measure(i))); await new Promise(() => {}); }
const threads = Array.from({ length: Math.min(8, os.availableParallelism()) }, () => new Worker(new URL(import.meta.url), { workerData: wanted }));
/** Shares the numbers 0..count out to the threads. */
const share = async (count, sizes) => { const out = []; let next = 0; await Promise.all(threads.map(async w => { while (next < count) { const i = next++; out[i] = await new Promise((ok, no) => { w.once('message', ok); w.once('error', no); w.postMessage({ i, sizes }); }); w.removeAllListeners('error'); } })); return out; };
const glb = new Glb(), g = glb.json, start = Date.now();
const wrapNoise = (u, v, n, s, m = n) => { let a = 0; for (const [du, dv] of [[0, 0], [1, 0], [0, 1], [1, 1]]) a += (du ? u : 1 - u) * (dv ? v : 1 - v) * noise((u - du) * n, (v - dv) * m, s); return a; };
const cells = (u, v, n) => { let a = 9, b = 9; for (let i = -1; i < 2; i++) for (let j = -1; j < 2; j++) { const X = Math.floor(u * n) + i, Y = Math.floor(v * n) + j, w = k => ((k % n) + n) % n, r = s => (noise(w(X) * 1.0 + 0.5, w(Y) + 0.5, s) + 1) / 2, d = Math.hypot(X + r(3.5) - u * n, Y + r(7.5) - v * n); if (d < a) { b = a; a = d; } else if (d < b) b = d; } return b - a; };
const images = { weave: bumps(256, (u, v) => { const a = Math.sin(u * 64 * Math.PI * 2), b = Math.sin(v * 64 * Math.PI * 2); return 0.5 * Math.max(a * Math.sign(Math.sin((u * 32 + v * 32) * Math.PI * 2)), b * 0.9) + 0.6 * wrapNoise(u, v, 12, 2); }, 0.9), grain: bumps(256, (u, v) => clamp(cells(u, v, 26) * 1.6) * 0.8 + 0.8 * wrapNoise(u, v, 7, 4), 1.6),
  skin: bumps(256, (u, v) => { const fold = (n, s) => (1 - Math.abs(wrapNoise(u, v, n, s))) ** 3; return 0.7 * fold(9, 1) + 0.45 * fold(21, 5) + 0.25 * wrapNoise(u, v, 60, 9); }, 1.5) };
// How bright (times the colour) and how rough it is from spot to spot: [bright, rough]
const grey = (size, f) => { const all = new Float32Array(size * size * 2); for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) all.set(f(x / size, y / size), (y * size + x) * 2); return [png(size, (x, y) => Array(3).fill(255 * all[(y * size + x) * 2])), png(size, (x, y) => [0, 255 * all[(y * size + x) * 2 + 1], 255])]; };
const thin = (u, v, n, s, m) => (1 - Math.abs(wrapNoise(u, v, n, s, m))) ** 14; // scratches and cracks
const spots = {
  weave: (u, v) => { const n = 0.5 * wrapNoise(u, v, 5, 1) + 0.3 * wrapNoise(u, v, 13, 2) + 0.35 * wrapNoise(u, v, 90, 3, 30), t = 0.5 * Math.sin(u * 64 * Math.PI * 2) * Math.sin(v * 64 * Math.PI * 2); return [0.78 + 0.22 * n + 0.12 * t, 0.95 - 0.1 * n]; },
  grain: (u, v) => { const n = 0.5 * wrapNoise(u, v, 4, 5) + 0.4 * wrapNoise(u, v, 11, 6), c = Math.min(1, cells(u, v, 26) * 2.2), s = thin(u, v, 5, 8, 17); return [clamp(0.72 + 0.3 * n + 0.06 * c + 0.28 * s), clamp(0.8 - 0.28 * n + 0.12 * (1 - c))]; },
  skin: (u, v) => { const n = 0.5 * wrapNoise(u, v, 5, 21) + 0.35 * wrapNoise(u, v, 17, 22) + 0.3 * wrapNoise(u, v, 70, 23); return [clamp(0.76 + 0.3 * n - 0.25 * thin(u, v, 11, 24)), clamp(0.75 + 0.3 * n)]; },
  steel: (u, v) => { const n = 0.6 * wrapNoise(u, v, 6, 9) + 0.4 * wrapNoise(u, v, 19, 10), s = Math.max(thin(u, v, 4, 11, 23), thin(u, v, 21, 12, 5), 0.7 * thin(u, v, 9, 13, 11)); return [clamp(0.68 + 0.22 * n + 0.35 * s), clamp(0.72 + 0.3 * n - 0.3 * s)]; },
};
images.veins = grey(512, (u, v) => { const w = 0.05 * wrapNoise(u, v, 7, 31), a = u + w, b = v + 0.05 * wrapNoise(u, v, 6, 32), wide = 0.55 + 0.45 * wrapNoise(u, v, 4, 33); return [clamp(0.9 * wide * (1 - Math.abs(wrapNoise(((a % 1) + 1) % 1, ((b % 1) + 1) % 1, 6, 34))) ** 16 + 0.55 * wide * (1 - Math.abs(wrapNoise(((a % 1) + 1) % 1, ((b % 1) + 1) % 1, 15, 35))) ** 12), 0]; })[0];
images.steel = bumps(256, (u, v) => 0.8 * wrapNoise(u, v, 9, 9) + 0.5 * wrapNoise(u, v, 22, 10) - 0.35 * Math.max(thin(u, v, 4, 11, 23), thin(u, v, 21, 12, 5)), 0.9);
g.images = []; g.textures = []; g.samplers = [{ magFilter: 9729, minFilter: 9987, wrapS: 10497, wrapT: 10497 }];
const texture = Object.fromEntries(Object.entries(images).filter(([n]) => n !== 'skin' && n !== 'veins' || wanted === 'geist').map(([n, data], i) => { g.images.push({ bufferView: glb.view(data), mimeType: 'image/png', name: n }); g.textures.push({ source: i, sampler: 0 }); return [n, i]; }));
const looks = figure.looks ?? { cloth: [0.95, 0, 'weave', 0.5, 7, 'weave'], leather: [0.75, 0, 'grain', 0.22, 8, 'grain'], metal: [0.42, 1, 'steel', 0.25, 9, 'steel'], steel: [0.72, 0.85, 'steel', 0.6, 7, 'steel'], thread: [0.5, 0.75], feather: [0.6, 0], ceramic: [0.36, 0], paper: [0.9, 0], black: [1, 0], glow: [1, 0] };
const shine = figure.shine ?? { glow: [[1, 0.28, 0.02], 1.1] };
const add = data => { g.images.push({ bufferView: glb.view(data), mimeType: 'image/png' }); return { index: g.textures.push({ source: g.images.length - 1, sampler: 0 }) - 1 }; };
const detail = Object.fromEntries([...new Set(Object.values(looks).map(l => l[5]).filter(Boolean))].map(n => { const [bright, rough] = grey(512, spots[n]); return [n, { baseColorTexture: add(bright), metallicRoughnessTexture: add(rough) }]; }));
g.materials = Object.entries(looks).map(([name, [roughnessFactor, metallicFactor, map, scale, , spot]]) => ({ name, pbrMetallicRoughness: { roughnessFactor, metallicFactor, ...detail[spot] }, ...(map && { normalTexture: { index: texture[map], scale } }), ...(name === 'skin' && { emissiveTexture: { index: texture.veins } }), ...(shine[name] && { emissiveFactor: shine[name][0], extensions: { KHR_materials_emissive_strength: { emissiveStrength: shine[name][1] } } }) }));
g.extensionsUsed = ['KHR_materials_emissive_strength'];

const meshes = await share(parts.length + sheets.length, await share(parts.length)), primitives = { Koerper: [], Kopf: [] };
const headParts = new Set(figure.head);
let triangles = 0;
// Dark colours use the whole range of the numbers, Godot keeps only 8 bits of them; the material makes them dark again
const bright = Object.fromEntries(Object.keys(looks).map(n => [n, Math.max(0.01, meshes.filter(x => x.material === n).reduce((a, x) => x.colors.reduce((b, c) => Math.max(b, c[0], c[1], c[2]), a), 0))]));
g.materials.forEach(x => x.pbrMetallicRoughness.baseColorFactor = [bright[x.name], bright[x.name], bright[x.name], 1].map(v => Math.min(1, v)));
for (const part of ['Koerper', 'Kopf']) for (const [m, name] of Object.keys(looks).entries()) {
  const pos = [], nor = [], uv = [], col = [], jnt = [], wgt = [], idx = [], scale = looks[name][4] ?? 1, mine = meshes.filter(x => x.material === name && headParts.has(x.name) === (part === 'Kopf'));
  if (!mine.length) continue;
  for (const mesh of mine) {
    const seen = new Map();
    for (let t = 0; t < mesh.tris.length; t += 3) {
      const tri = [mesh.tris[t], mesh.tris[t + 1], mesh.tris[t + 2]], n = tri.map(i => mesh.normals[i]).reduce((a, b) => V.add(a, b)), face = V.cross(V.sub(mesh.points[tri[1]], mesh.points[tri[0]]), V.sub(mesh.points[tri[2]], mesh.points[tri[0]]));
      if (V.dot(face, n) < 0) tri.reverse();
      const abs = n.map(Math.abs), axis = !looks[name][2] ? 0 : abs[1] > abs[0] && abs[1] > abs[2] ? 1 : abs[0] > abs[2] ? 0 : 2; // texture from the side it faces
      for (const i of tri) {
        const key = i * 3 + axis; let at = seen.get(key);
        if (at === undefined) {
          seen.set(key, at = pos.length / 3); const p = mesh.points[i];
          pos.push(...p); nor.push(...mesh.normals[i]); uv.push(...(axis === 0 ? [p[2], p[1]] : axis === 1 ? [p[0], p[2]] : [p[0], p[1]]).map(v => v * scale));
          col.push(...mesh.colors[i].slice(0, 3).map(c => clamp(Math.round(c / bright[name] * 65535), 0, 65535)), Math.round(65535 * clamp(mesh.colors[i][3] ?? 1)));
          const w = mesh.skin[i], bytes = w.map(x => Math.round(x[1] * 255)); bytes[0] += 255 - bytes.reduce((a, b) => a + b);
          for (let k = 0; k < 4; k++) { jnt.push(w[k]?.[0] ?? 0); wgt.push(bytes[k] ?? 0); }
        }
        idx.push(at);
      }
    }
  }
  if (pos.some(v => !Number.isFinite(v)) || nor.some(v => !Number.isFinite(v))) throw new Error('broken numbers in ' + name);
  const min = [9, 9, 9], max = [-9, -9, -9]; pos.forEach((v, i) => { min[i % 3] = Math.min(min[i % 3], v); max[i % 3] = Math.max(max[i % 3], v); });
  const color = glb.view(new Uint16Array(col), 34962); g.accessors.push({ bufferView: color, componentType: 5123, normalized: true, count: col.length / 4, type: 'VEC4' });
  const COLOR_0 = g.accessors.length - 1, f = Float32Array;
  primitives[part].push({ material: m, attributes: { POSITION: glb.accessor(new f(pos), 'VEC3', 34962, { min: min.map(Math.fround), max: max.map(Math.fround) }), NORMAL: glb.accessor(new f(nor), 'VEC3', 34962), TEXCOORD_0: glb.accessor(new f(uv), 'VEC2', 34962), COLOR_0, JOINTS_0: glb.accessor(new Uint8Array(jnt), 'VEC4', 34962), WEIGHTS_0: glb.accessor(new Uint8Array(wgt), 'VEC4', 34962, { normalized: true }) }, indices: glb.accessor(new Uint32Array(idx), 'SCALAR', 34963) });
  triangles += idx.length / 3;
}
g.meshes = Object.entries(primitives).filter(([, p]) => p.length).map(([name, primitives]) => ({ name, primitives }));
g.nodes = bones.map(([name, parent, at]) => ({ name, translation: parent ? V.sub(at, joints.get(parent)) : at, children: bones.flatMap(([, p], i) => p === name ? [i] : []) })).map(n => (n.children.length || delete n.children, n));
const inverse = new Float32Array(bones.flatMap(([, , [x, y, z]]) => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -x, -y, -z, 1]));
g.skins = [{ joints: bones.map((_, i) => i), inverseBindMatrices: glb.accessor(inverse, 'MAT4') }];
const shown = g.meshes.map(({ name }, i) => g.nodes.push({ name, mesh: i, skin: 0 }) - 1), title = wanted[0].toUpperCase() + wanted.slice(1);
g.scenes = [{ nodes: [g.nodes.push({ name: title, children: [0, ...shown] }) - 1] }]; g.scene = 0;
if (moves) g.animations = moves.bake().map(({ name, times, hips, turns }) => {
  const input = glb.accessor(new Float32Array(times), 'SCALAR', undefined, { min: [0], max: [Math.fround(times.at(-1))] }), samplers = [], channels = [];
  const add = (node, path, data, type) => { samplers.push({ input, output: glb.accessor(new Float32Array(data), type) }); channels.push({ sampler: samplers.length - 1, target: { node, path } }); };
  add(0, 'translation', hips, 'VEC3'); bones.forEach(([n], i) => add(i, 'rotation', turns.get(n), 'VEC4'));
  return { name, samplers, channels };
});
const file = glb.build();
fs.writeFileSync(files[wanted], file);
const heavy = Object.entries(meshes.reduce((o, m) => (o[m.name] = m.tris.length / 3, o), {})).sort((a, b) => b[1] - a[1]).slice(0, 8).map(([n, c]) => `${n} ${(c / 1000).toFixed(0)}k`).join(', ');
console.log(heavy);
for (const w of threads) w.terminate();
console.log(`${wanted}: ${triangles} triangles, ${(file.length / 1e6).toFixed(1)} MB, ${((Date.now() - start) / 1000).toFixed(0)} s`);
