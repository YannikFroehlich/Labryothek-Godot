// The player figure as a sculpture: shapes, colours, what moves with which bone. 1.8 m tall, looks along +z, its left is +x.
import { clamp, mix, smooth, smin, smax, noise, ball, cone, limb, box, V, frame, ringAt, loft, gradient } from './sculpt.mjs';
import { figure } from './figure.mjs';

const both = (name, parent, at) => [[name + 'L', parent, at], [name + 'R', parent, [-at[0], at[1], at[2]]]];
const S = [0.182, 1.425, -0.015], E = [0.35, 1.2, -0.022], W = [0.49, 0.997, 0.004], HIP = [0.092, 0.93, 0], KNEE = [0.1, 0.5, 0.012], ANKLE = [0.104, 0.09, -0.014], TOE = [0.115, 0.03, 0.105];
const along = V.norm(V.sub(W, E)), thumbSide = V.norm(V.add([0, 0, 1], along, -along[2])), palm = V.cross(along, thumbSide).map(v => v); // palm looks at the leg
const hand = (a, s, n = 0) => V.add(V.add(V.add(W, along, a), thumbSide, s), palm, n);

// ---- Bones: [name, parent, joint] ----
export const bones = [
  ['hips', null, [0, 0.97, 0]], ['spine', 'hips', [0, 1.08, 0]], ['chest', 'spine', [0, 1.24, -0.005]], ['neck', 'chest', [0, 1.48, -0.02]], ['head', 'neck', [0, 1.56, -0.005]],
  ...both('clav', 'chest', [0.03, 1.43, 0]), ...both('arm', 'clav', S), ...both('fore', 'arm', E), ...both('hand', 'fore', W),
  ...both('thigh', 'hips', HIP), ...both('shin', 'thigh', KNEE), ...both('foot', 'shin', ANKLE), ...both('toe', 'foot', TOE),
];
for (const b of bones) if (/^(arm|fore|hand|shin|foot|toe)R$/.test(b[0])) b[1] = b[1].endsWith('R') ? b[1] : b[1].replace(/$/, 'R');
for (const b of bones) if (/^(arm|fore|hand|shin|foot|toe)L$/.test(b[0])) b[1] = b[1].endsWith('L') ? b[1] : b[1] + 'L';
/** Joints of each finger, the little one last, then the thumb: [a, s, n] in the hand, with the radius there. */
const fingerJoints = [[0.031, 0.98], [0.0105, 1.06], [-0.0105, 1], [-0.0305, 0.84]].map(([s, l], i) => {
  let p = [0.085 - Math.abs(i - 1.2) * 0.003, s, 0], angle = 0.22 + i * 0.05; const list = [[...hand(...p), 0.0128]];
  for (const [part, r] of [[0.04, 0.0118], [0.027, 0.0108], [0.021, 0.0092]]) { p = [p[0] + Math.cos(angle) * part * l, p[1] + s * 0.04, p[2] + Math.sin(angle) * part * l]; list.push([...hand(...p), r]); angle += 0.38; }
  return list;
}).concat([[[...hand(0.02, 0.022, 0.004), 0.018], [...hand(0.05, 0.043, 0.014), 0.0135], [...hand(0.076, 0.05, 0.022), 0.0118], [...hand(0.097, 0.048, 0.031), 0.0095]]]);
const FINGERS = fingerJoints.flatMap((f, i) => { for (const s of ['L', 'R']) for (const [k, part] of ['a', 'b'].entries()) { const q = f[k].slice(0, 3); bones.push([`f${i}${part}${s}`, k ? `f${i}a${s}` : 'hand' + s, s === 'L' ? q : [-q[0], q[1], q[2]]]); } return [`f${i}aL`, `f${i}bL`]; });

// ---- Shapes the clothes are cut from ----
const torsoCore = loft([[0.86, 0.158, 0.112, -0.004], [0.93, 0.152, 0.108, -0.004], [1.0, 0.13, 0.094], [1.08, 0.12, 0.086, 0.002], [1.17, 0.134, 0.096, 0.002], [1.27, 0.155, 0.108, 0], [1.35, 0.158, 0.104, -0.006], [1.42, 0.125, 0.084, -0.014], [1.48, 0.07, 0.066, -0.02], [1.54, 0.055, 0.058, -0.02]]);
const shoulderL = cone([0.06, 1.405, -0.012], [0.175, 1.412, -0.015], 0.066, 0.06), chestL = ball(0.062, 1.3, 0.062, 0.075, 0.062, 0.045);
const torso = (x, y, z) => { x = Math.abs(x); return smin(smin(torsoCore(x, y, z), shoulderL(x, y, z), 0.06), chestL(x, y, z), 0.04); };
const armCore = limb([[...S, 0.058], [...V.mix(S, E, 0.35), 0.053], [...V.mix(S, E, 0.85), 0.042], [...E, 0.041], [...V.mix(E, W, 0.3), 0.043], [...W, 0.029]], 0.03);
const legCore = limb([[0.088, 0.9, 0, 0.092], [0.095, 0.78, 0.006, 0.087], [0.1, 0.6, 0.014, 0.064], [...KNEE, 0.058], [0.102, 0.4, -0.006, 0.058], [0.104, 0.25, -0.012, 0.045], [0.104, 0.12, -0.012, 0.041]], 0.035);
const alongLine = (a, b) => { const d = V.sub(b, a), l = V.dot(d, d); return (x, y, z) => ((x - a[0]) * d[0] + (y - a[1]) * d[1] + (z - a[2]) * d[2]) / l; };
const onUpper = alongLine(S, E), onFore = alongLine(E, W);
const folds = (x, y, z, f = 1) => { const w = noise(x * 7 * f, y * 6 * f, z * 7 * f); return Math.pow(1 - Math.abs(noise(x * 6 * f + w, y * 17 * f + w * 1.6, z * 6 * f)), 2); }; // sharp creases running round a limb
const slab = (n, c, half) => (x, y, z) => Math.abs(x * n[0] + y * n[1] + z * n[2] - c) - half;

// ---- Colours ----
const hex = h => [1, 3, 5].map(i => { const v = parseInt(h.slice(i, i + 2), 16) / 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; });
const C = { coat: hex('#1d2a31'), coatDark: hex('#1c262e'), trousers: hex('#2b2624'), red: hex('#5a1417'), redDark: hex('#350b0e'), leather: hex('#472a19'), tan: hex('#8f6238'), dark: hex('#2b201a'), darkWorn: hex('#7a5a40'), brass: hex('#d9a84a'), brassDark: hex('#6b4a1c'), ivory: hex('#d9cdb4'), ivoryDark: hex('#4b3a26'), steel: hex('#34373b'), steelWorn: hex('#a9a79e'), steelRust: hex('#4a2f1f'), gold: hex('#b98a3c'), raven: hex('#0b0d13'), ravenShine: hex('#1c2436'), mud: hex('#3a2d20'), black: hex('#08080a'), glow: [1, 1, 1], paper: hex('#d8c69c'), paperDark: hex('#7d6236') };
/** Dust and mud from the floor of the library. */
const dirty = (c, p) => V.mix(c, C.mud, 0.75 * smooth(0.42, 0.02, p[1] + 0.12 * noise(p[0] * 17, p[1] * 17, p[2] * 17)));
const tone = (a, b, amount) => ({ wear, p }) => dirty(V.mix(a, b, clamp(amount * (wear + 0.35 * noise(p[0] * 38, p[1] * 38, p[2] * 38) * (0.3 + wear)) + 0.14 * noise(p[0] * 9, p[1] * 9, p[2] * 9))), p);
const paint = {
  coat: tone(C.coat, hex('#4a5d66'), 0.55), trousers: tone(C.trousers, hex('#5a5048'), 0.35), red: tone(C.red, hex('#8d3a30'), 0.35), steel: ({ wear, ao, p }) => V.mix(V.mix(C.steel, C.steelRust, clamp(0.9 * noise(p[0] * 26, p[1] * 26, p[2] * 26) + 0.6 * (0.75 - ao))), C.steelWorn, clamp(1.1 * wear + 0.15 * noise(p[0] * 90, p[1] * 90, p[2] * 90))), leather: tone(C.leather, C.tan, 0.95), dark: tone(C.dark, C.darkWorn, 0.95),
  brass: ({ wear, ao }) => V.mix(C.brassDark, C.brass, clamp(0.55 + wear + (ao - 0.6))), ivory: ({ ao, p }) => V.mix(C.ivoryDark, C.ivory, clamp(ao * 1.5 - 0.3 + 0.12 * noise(p[0] * 22, p[1] * 22, p[2] * 22) + 0.1 * noise(p[0] * 90, p[1] * 90, p[2] * 90))), black: () => C.black, glow: () => C.black,
  gold: ({ ao, p }) => V.mix(C.brassDark, C.gold, clamp(ao + 0.3 * noise(p[0] * 50, p[1] * 50, p[2] * 50))),
  paper: ({ p }) => V.mix(C.paperDark, C.paper, 0.6 + 0.4 * noise(p[0] * 20, p[1] * 500, p[2] * 20)),
};

// ---- Parts: name, material, colour, fineness, shape, bones ----
export const parts = [];
const put = (name, material, colour, res, shape, joints, error) => parts.push({ name, material, paint: paint[colour], res, shape, joints: [joints].flat(), error });
const pair = (name, material, colour, res, shape, joints) => {
  put(name + 'L', material, colour, res, shape, joints);
  put(name + 'R', material, colour, res, (x, y, z) => shape(-x, y, z), [joints].flat().map(j => j.replace(/L$/, 'R')));
};
const LEG = ['hips', 'thighL', 'shinL'], ARM = ['chest', 'armL', 'foreL'], BODY = ['hips', 'spine', 'chest'];

// Trousers and boots
pair('trousers', 'cloth', 'trousers', 0.0055, (x, y, z) => {
  const knee = Math.exp(-(((y - 0.47) / 0.1) ** 2)), top = Math.exp(-(((y - 0.84) / 0.09) ** 2));
  return Math.max(legCore(x, y, z) - 0.006 - (0.006 + 0.011 * knee + 0.008 * top) * folds(x, y, z), 0.41 - y, y - 0.985, -x - 0.004);
}, LEG);
const bootCore = (() => {
  const foot = limb([[0.104, 0.06, -0.05, 0.04], [0.107, 0.066, 0.01, 0.042], [0.112, 0.05, 0.075, 0.041], [0.117, 0.04, 0.125, 0.032]], 0.04);
  return (x, y, z) => smin(Math.max(legCore(x, y, z) - 0.009, y - 0.6), foot(x, y, z), 0.045);
})();
const boot = (x, y, z) => bootCore(x, y, z) - 0.0045 * folds(x + 3, y * 0.9, z) * smooth(0.36, 0.13, y) * smooth(0.05, 0.1, y);
pair('boot', 'leather', 'dark', 0.0042, (x, y, z) => {
  const seam = 0.0028 * Math.exp(-((Math.abs(z + 0.012 - 0.02 * Math.sin(y * 9)) / 0.0035) ** 2));
  return smax(smax(boot(x, y, z) + seam, y - 0.425 - 0.02 * smooth(-0.05, 0.05, z), 0.008), 0.018 - y, 0.006);
}, ['shinL', 'footL', 'toeL']);
pair('cuff', 'leather', 'leather', 0.0035, (x, y, z) => {
  const top = 0.44 + 0.022 * smooth(-0.05, 0.05, z), d = bootCore(x, y, z) - 0.011 - 0.1 * Math.max(0, y - top + 0.06);
  return smax(smax(d, -(d + 0.007), 0.004), Math.abs(y - top + 0.028) - 0.032, 0.005);
}, 'shinL');
pair('sole', 'leather', 'dark', 0.0032, (x, y, z) => smax(Math.max(y - 0.05, bootCore(x, Math.max(y, 0.045), z) - 0.007, -y + 0.001), Math.min(y - 0.02, Math.max(y - 0.034, z + 0.022)), 0.004), ['footL', 'toeL']);
const tip = (x, y, z) => Math.max(0.095 - z - 0.35 * (y - 0.05) + 6 * (x - 0.114) ** 2, y - 0.16);
pair('toecap', 'steel', 'steel', 0.003, (x, y, z) => smax(smax(bootCore(x, y, z) - 0.0045, tip(x, y, z), 0.004), 0.02 - y, 0.003), ['footL', 'toeL']);
pair('toerim', 'metal', 'brass', 0.0022, (x, y, z) => Math.max(Math.hypot(bootCore(x, y, z) - 0.005, tip(x, y, z)) - 0.0028, 0.022 - y), ['footL', 'toeL']);
const kneeUp = (x, y, z) => Math.max(0.045 - z, Math.abs(x - 0.1) - 0.044 + 0.5 * Math.max(0, y - 0.545), Math.abs(y - 0.56) - 0.046), kneeLow = (x, y, z) => Math.max(0.03 - z, Math.abs(x - 0.1) * 0.9 - 0.05 + 0.6 * Math.max(0, 0.5 - y), Math.abs(y - 0.488) - 0.064 + 0.55 * Math.abs(x - 0.1)); // cut to a point below
const bootStraps = [[0.325, 0.1], [0.225, -0.12], [0.108, 0.55]];
pair('bootstrap', 'leather', 'leather', 0.003, (x, y, z) => { let d = 1; for (const [h, tilt] of bootStraps) d = Math.min(d, smax(boot(x, y, z) - 0.0055, Math.abs(y - h - tilt * z) - 0.0105, 0.003)); return d; }, ['shinL', 'footL']);
pair('thighstraps', 'leather', 'leather', 0.003, (x, y, z) => smax(legCore(x, y, z) - 0.0165, Math.min(Math.abs(y - 0.72 - 0.25 * z), Math.abs(y - 0.665 + 0.18 * z)) - 0.0115, 0.003), 'thighL');
// Knee guards: two plates laid over each other, a ridge down the middle
pair('kneeplate', 'steel', 'steel', 0.003, (x, y, z) => {
  const d = legCore(x, y, z) - 0.009 * smooth(0.02, 0, Math.abs(x - 0.1)), up = smax(Math.abs(d - 0.019) - 0.0045, kneeUp(x, y, z), 0.004), low = smax(Math.abs(d - 0.027) - 0.0045, kneeLow(x, y, z), 0.004);
  return Math.min(up, low);
}, ['thighL', 'shinL']);
pair('kneerim', 'metal', 'brass', 0.0022, (x, y, z) => Math.hypot(legCore(x, y, z) - 0.009 * smooth(0.02, 0, Math.abs(x - 0.1)) - 0.029, kneeLow(x, y, z)) - 0.0026, ['thighL', 'shinL']);

// Torso: a fitted jerkin with a flap, seams and quilting at the flanks
const jerkin = (x, y, z) => {
  const front = smooth(0, 0.03, z), flap = 0.03 + 0.045 * smooth(1.1, 1.4, y), crease = (v, w = 0.003) => Math.exp(-((v / w) ** 2));
  const quilt = smooth(0.09, 0.1, Math.abs(x)) * (crease(((y + Math.abs(x) * 0.5) % 0.045) - 0.022, 0.004));
  return torso(x, y, z) - 0.01 - 0.004 * front * smooth(flap + 0.002, flap - 0.002, x) + 0.003 * front * crease(x - flap) + 0.0025 * crease(Math.abs(x) - 0.092 + 0.02 * Math.sin((y - 1) * 7)) + 0.003 * quilt - 0.004 * folds(x, y, z) * smooth(1.25, 1.05, y) - 0.0016 * folds(x * 2, y * 2, z * 2);
};
put('jerkin', 'leather', 'dark', 0.0045, (x, y, z) => Math.max(jerkin(x, y, z), 0.88 - y), [...BODY, 'clavL', 'clavR']);
put('buttons', 'metal', 'brass', 0.0018, (() => { const list = [1.06, 1.12, 1.18, 1.24, 1.3].map(y => { const x = 0.016 + 0.045 * smooth(1.1, 1.4, y); let z = 0.2; while (jerkin(x, y, z) > 0) z -= 0.001; return ball(x, y, z + 0.001, 0.0075, 0.0075, 0.005); }); return (x, y, z) => { let d = 1; for (const b of list) d = Math.min(d, b(x, y, z)); return d; }; })(), BODY);
const wrap = (n, c, half, out) => (x, y, z) => smax(torso(x, y, z) - out, slab(n, c, half)(x, y, z), 0.004);
const n1 = V.norm([0.66, 0.75, 0]);
put('belt', 'leather', 'leather', 0.003, (x, y, z) => Math.min(wrap([0, 1, 0], 1.0, 0.024, 0.021)(x, y, z), wrap(V.norm([0.3, 1, 0]), 0.935 * 0.958, 0.014, 0.025)(x, y, z)), BODY);
put('chest strap', 'leather', 'leather', 0.003, (x, y, z) => Math.max(wrap(n1, 1.235 * 0.75, 0.017, 0.021)(x, y, z), 0.98 - y), [...BODY]);
const surface = (f, o, dir, out = 0) => { dir = V.norm(dir); let t = 0; for (let i = 0; i < 80; i++) t += f(...V.add(o, dir, -t)) * 0.7; return V.add(V.add(o, dir, -t), dir, out); };
const buckle = (f, o, dir, size, roll = 0) => { const p = surface(f, o, dir), at = frame(p, gradient(f, p, 0.004), [0, 1, 0], roll), out = box(at, size * 1.15, size, 0.005, 0.003), hole = box(at, size * 0.75, size * 0.62, 0.02, 0.002), pin = box({ ...at, o: V.add(at.o, at.z, 0.004) }, size, 0.002, 0.002, 0.001); return (x, y, z) => Math.min(smax(out(x, y, z), -hole(x, y, z), 0.002), pin(x, y, z)); };
const torsoOut = d => (x, y, z) => torso(x, y, z) - d;
put('buckles', 'metal', 'brass', 0.002, (() => { const a = buckle(torsoOut(0.022), [0, 1.0, 0.3], [0, 0, 1], 0.026), b = buckle(torsoOut(0.022), [-0.045, 1.275, 0.3], [0, 0, 1], 0.019, 0.85); return (x, y, z) => Math.min(a(x, y, z), b(x, y, z)); })(), BODY);
pair('bootbuckles', 'metal', 'brass', 0.0019, (() => { const list = bootStraps.map(([h, tilt], i) => { const o = i === 2 ? [0.3, h, -0.01] : [0.26, h + tilt * 0.02, 0.1], c = i === 2 ? [1, 0, 0] : V.sub(o, [0.103, h, 0]); return buckle((x, y, z) => boot(x, y, z) - 0.006, o, c, 0.0125, 0); }); return (x, y, z) => Math.min(...list.map(b => b(x, y, z))); })(), ['shinL', 'footL']);

// Things on the belt: pouches, a small book, keys
const pouch = (o, dir, s) => { const p = surface(torsoOut(0.022), o, dir), at = frame(V.add(p, V.norm(dir), 0.018 * s), dir), body = box(at, 0.034 * s, 0.036 * s, 0.018 * s, 0.013 * s), lid = box({ ...at, o: V.add(V.add(at.o, at.y, 0.019 * s), at.z, 0.002) }, 0.037 * s, 0.021 * s, 0.021 * s, 0.01 * s); return [body, lid, ball(...V.add(V.add(at.o, at.y, 0.004 * s), at.z, 0.023 * s), 0.0055)]; };
const pouches = [pouch([0.2, 0.955, 0.16], [0.75, 0, 0.62], 1), pouch([-0.3, 0.95, 0.02], [-1, 0, 0.12], 1.15)];
put('pouches', 'leather', 'dark', 0.0028, (x, y, z) => Math.min(pouches[0][0](x, y, z), pouches[1][0](x, y, z)), 'hips');
put('lids', 'leather', 'leather', 0.0028, (x, y, z) => Math.min(pouches[0][1](x, y, z), pouches[1][1](x, y, z)), 'hips');
put('studs', 'metal', 'brass', 0.0017, (x, y, z) => Math.min(pouches[0][2](x, y, z), pouches[1][2](x, y, z)), 'hips');
const ringPlace = surface(torsoOut(0.05), [-0.24, 0.945, 0.2], [-0.9, 0, 1]);
put('keys', 'metal', 'brass', 0.0018, (() => {
  const at = frame(V.add(ringPlace, [0, -0.028, 0.004]), [-0.9, 0, 1]), list = [ringAt(at, 0.021, 0.0026)];
  for (const [i, a] of [-0.35, 0.02, 0.38].entries()) {
    const f = frame(V.add(at.o, at.z, (i - 1) * 0.006), at.z, [0, 1, 0], a), q = (u, v) => V.add(V.add(f.o, f.x, u), f.y, v), long = 0.085 - 0.008 * i;
    list.push(ringAt({ ...f, o: q(0, -0.03) }, 0.009, 0.0024), cone(q(0, -0.038), q(0, -long), 0.0026), box({ ...f, o: q(0.007, -long + 0.004) }, 0.007, 0.0035, 0.0018, 0.0008), box({ ...f, o: q(0.006, -long + 0.015) }, 0.006, 0.0028, 0.0018, 0.0008));
  }
  return (x, y, z) => { let d = 1; for (const k of list) d = Math.min(d, k(x, y, z)); return d; };
})(), 'hips');

// Arms: sleeves, bracers, gloves
const sleeve = (x, y, z) => { const bend = Math.exp(-(((onUpper(x, y, z) - 1) / 0.3) ** 2)); return armCore(x, y, z) - 0.005 - (0.007 + 0.011 * bend) * folds(x, y, z, 1.15); };
pair('sleeve', 'cloth', 'coat', 0.0045, (x, y, z) => Math.max(sleeve(x, y, z), onFore(x, y, z) - 0.6), ARM.concat('clavL'));
pair('bracer', 'leather', 'dark', 0.0032, (x, y, z) => { const t = onFore(x, y, z), d = armCore(x, y, z); return smax(d - 0.0125 - 0.006 * smooth(0.45, 0.25, t) + 0.002 * Math.exp(-(((((t * 5) % 1) - 0.5) / 0.09) ** 2)), Math.max(0.24 - t - 0.35 * (z + 0.02), t - 0.93) * 0.25, 0.004); }, ['armL', 'foreL', 'handL']);
pair('bracerrim', 'metal', 'brass', 0.0024, (x, y, z) => { const t = onFore(x, y, z), d = armCore(x, y, z); return Math.min(Math.hypot(d - 0.018, (0.24 - t - 0.35 * (z + 0.02)) * 0.25), Math.hypot(d - 0.0125, (t - 0.93) * 0.25)) - 0.0036; }, ['armL', 'foreL', 'handL']);
pair('bracerplate', 'steel', 'steel', 0.0028, (x, y, z) => { const t = onFore(x, y, z), d = armCore(x, y, z), out = V.dot(V.sub([x, y, z], V.mix(E, W, t)), palm); return smax(Math.abs(d - 0.0205 - 0.004 * smooth(0.012, 0, Math.abs(V.dot(V.sub([x, y, z], V.mix(E, W, t)), thumbSide)))) - 0.003, Math.max(out + 0.012, Math.abs(t - 0.6) * 0.25 - 0.062 + 0.4 * Math.max(0, -0.03 - out)), 0.004); }, ['foreL', 'handL']);
pair('bracerstraps', 'leather', 'leather', 0.0028, (x, y, z) => { const t = onFore(x, y, z), d = armCore(x, y, z); return smax(d - 0.0175, Math.min(Math.abs(t - 0.5), Math.abs(t - 0.75)) * 0.25 - 0.0075, 0.003); }, ['foreL', 'handL']);
const fingers = fingerJoints.slice(0, 4).map(list => limb(list, 0.006)), thumb = limb(fingerJoints[4], 0.01);
const palmBox = box({ o: hand(0.047, 0), x: along, y: thumbSide, z: palm }, 0.05, 0.043, 0.0165, 0.0155);
const glove = (x, y, z) => { let d = smin(palmBox(x, y, z), cone(hand(-0.03, 0), hand(0.02, 0), 0.031, 0.03)(x, y, z), 0.02), f = 1; for (const g of fingers) f = Math.min(f, g(x, y, z)); return smin(smin(d, f, 0.012), thumb(x, y, z), 0.014); };
pair('glove', 'leather', 'dark', 0.0026, (x, y, z) => glove(x, y, z) - 0.0012 * folds(x * 2.5, y * 1.6, z * 2.5), ['foreL', 'handL', ...FINGERS]);
pair('handplate', 'steel', 'steel', 0.0022, (x, y, z) => smax(Math.abs(palmBox(x, y, z) - 0.0065) - 0.002, box({ o: hand(0.045, 0.002, -0.02), x: along, y: thumbSide, z: palm }, 0.029, 0.031, 0.012, 0.008)(x, y, z), 0.003), 'handL');
pair('knuckles', 'metal', 'brass', 0.0018, (() => { const list = [0.031, 0.0105, -0.0105, -0.0305].map(s => ball(...hand(0.083, s, -0.0145), 0.0075, 0.0075, 0.0075)); return (x, y, z) => Math.min(...list.map(b => b(x, y, z))); })(), 'handL');

// Mantle: hangs from the shoulders in folds, its hem cut into points
const drape = (x, y, z) => { const a = Math.abs(x); return smin(smin(torso(x, y, z), armCore(a, y, z), 0.09), cone([0.05, 1.4, -0.05], [-0.05, 1.4, -0.05], 0.1)(x, y, z), 0.08); };
const angleOf = (x, z) => Math.atan2(x, z + 0.01);
const hem = (x, y, z) => { const a = angleOf(x, z), saw = Math.abs(((a * 11 / Math.PI + 40) % 2) - 1); return 1.262 + 0.055 * Math.cos(a) * (Math.cos(a) > 0 ? 0.2 : -0.75) + 0.045 * saw + 0.012 * noise(a * 7, 3, 1); };
const mantle = (x, y, z) => { const a = angleOf(x, z), low = smooth(1.47, 1.28, y); return drape(x, y, z) - 0.031 - 0.02 * low - low * (0.017 * Math.sin(a * 11 + 1.9 * noise(a * 2, y * 4, 2)) + 0.012 * noise(a * 6, y * 6, 5)) - 0.005 * folds(x, y * 0.8, z) * smooth(1.5, 1.42, y); };
put('mantle', 'cloth', 'coat', 0.0042, (x, y, z) => { const d = mantle(x, y, z); const h = hem(x, y, z); return smax(smax(d, -(d + 0.0085 + 0.2 * smooth(0.02, 0.1, y - h)), 0.004), Math.max(h - y, y - 1.5), 0.004); }, ['chest', 'neck', 'clavL', 'clavR', 'armL', 'armR']);
put('mantle braid', 'thread', 'gold', 0.0021, (x, y, z) => { const v = y - hem(x, y, z) - 0.034, a = angleOf(x, z) * 34, d = mantle(x, y, z) - 0.0015; return Math.min(Math.hypot(d, v - 0.006 * Math.sin(a)), Math.hypot(d, v + 0.006 * Math.sin(a)), Math.hypot(d, v - 0.013), Math.hypot(d, v + 0.013)) - 0.002; }, ['chest', 'neck', 'clavL', 'clavR', 'armL', 'armR'], 0.0024);
put('mantle hem', 'cloth', 'red', 0.0025, (x, y, z) => { const d = mantle(x, y, z) - 0.0012, h = hem(x, y, z); return smax(smax(d, -(d + 0.0055), 0.002), Math.max(h - 0.0015 - y, y - h - 0.014), 0.002); }, ['chest', 'neck', 'clavL', 'clavR', 'armL', 'armR']);

// Pauldron on the left: three plates like roof tiles laid over the mantle, brass round the edges
const lapTop = [0.165, 1.44, -0.015], lapWay = V.norm([0.5, -0.86, 0]), lapOut = V.norm([0.86, 0.5, 0]);
const lap = [[-0.075, 0.045, 0.03, 0.088], [0.0, 0.092, 0.0195, 0.08], [0.05, 0.138, 0.01, 0.07]].map(([up, down, off, wide]) => {
  const cut = (x, y, z) => { const p = V.sub([x, y, z], lapTop), s = V.dot(p, lapWay), w = p[2]; return Math.max(s - down + 5 * w * w, up - s + 3 * w * w, (Math.abs(w) - wide) * 0.9, -0.01 - V.dot(p, lapOut)); };
  return [(x, y, z) => x < 0.05 ? 1 : smax(Math.abs(mantle(x, y, z) - off) - 0.0048, cut(x, y, z), 0.005), (x, y, z) => x < 0.05 ? 1 : Math.hypot(mantle(x, y, z) - off - 0.002, cut(x, y, z)) - 0.004];
});
const lapStuds = lap.flatMap(([plate], i) => [-1, 1].map(side => ball(...surface(plate, V.add(V.add(V.add(lapTop, lapWay, [0.012, 0.062, 0.108][i]), lapOut, 0.3), [0, 0, 1], side * [0.066, 0.058, 0.048][i]), lapOut), 0.0062)));
put('pauldron', 'steel', 'steel', 0.0032, (x, y, z) => Math.min(...lap.map(l => l[0](x, y, z))) , ['clavL', 'armL']);
put('pauldronrim', 'metal', 'brass', 0.0025, (x, y, z) => Math.min(...lap.map(l => l[1](x, y, z)), ...lapStuds.map(l => l(x, y, z))), ['clavL', 'armL']);

// The great book on its back
const tomeAt = frame([0.0, 1.17, -0.166], [0, 0.05, -1], [0, 1, 0], 0.2), tome = (u, v, w) => V.add(V.add(V.add(tomeAt.o, tomeAt.x, u), tomeAt.y, v), tomeAt.z, w);
const cover = (() => { const all = [box({ ...tomeAt, o: tome(0, 0, 0.031) }, 0.1, 0.132, 0.0055, 0.003), box({ ...tomeAt, o: tome(0, 0, -0.031) }, 0.1, 0.132, 0.0055, 0.003), box({ ...tomeAt, o: tome(-0.098, 0, 0) }, 0.008, 0.132, 0.034, 0.006)], ribs = [-0.08, -0.03, 0.03, 0.08].map(v => box({ ...tomeAt, o: tome(-0.103, v, 0) }, 0.006, 0.006, 0.03, 0.004)); return (x, y, z) => Math.min(...all.map(b => b(x, y, z)), ...ribs.map(b => b(x, y, z))); })();
put('tome', 'leather', 'red', 0.003, cover, 'chest');
put('tome pages', 'paper', 'paper', 0.004, box({ ...tomeAt, o: tome(-0.002, 0, 0) }, 0.094, 0.124, 0.028, 0.002), 'chest');
put('tome brass', 'metal', 'brass', 0.0024, (() => {
  const list = []; for (const u of [-1, 1]) for (const v of [-1, 1]) list.push(box({ ...tomeAt, o: tome(u * 0.084, v * 0.116, 0.033) }, 0.02, 0.02, 0.0065, 0.003));
  const eye = frame(tome(0, 0, 0.0365), tomeAt.z, tomeAt.y); list.push(ringAt(eye, 0.036, 0.0036), ringAt(eye, 0.028, 0.0018), ball(...tome(0, 0.008, 0.0375), 0.0095, 0.0095, 0.004), box({ ...tomeAt, o: tome(0, -0.009, 0.0375) }, 0.0042, 0.012, 0.003, 0.0015));
  for (const v of [-0.055, 0.055]) list.push(box({ ...tomeAt, o: tome(0.098, v, 0) }, 0.006, 0.011, 0.036, 0.002));
  return (x, y, z) => { let d = 1; for (const k of list) d = Math.min(d, k(x, y, z)); return d; };
})(), 'chest');

// Hood, darkness in it, and the mask
const hoodOut = (() => {
  const skull = ball(0, 1.665, -0.018, 0.112, 0.138, 0.134), brim = ball(0, 1.712, 0.078, 0.092, 0.092, 0.112), tail = cone([0, 1.745, -0.08], [0.012, 1.655, -0.215], 0.064, 0.014), neck = cone([0, 1.57, -0.03], [0, 1.45, -0.03], 0.09, 0.118);
  return (x, y, z) => { const a = Math.atan2(x, z); return smin(smin(smin(skull(x, y, z), brim(x, y, z), 0.05), tail(x, y, z), 0.07), neck(x, y, z), 0.06) - 0.009 * Math.sin(a * 6 + y * 26 + 2.4 * noise(x * 8, y * 8, z * 8)) * smooth(1.76, 1.56, y) - 0.011 * folds(x * 0.7, y * 0.7 + z, z * 0.7) * smooth(0.12, -0.06, z) - 0.0025 * folds(x * 2, y * 2 + z, z * 2); };
})();
const opening = (x, y, z) => { const v = (y - 1.638) / 0.122, rx = 0.08 * (1 - 0.34 * smooth(0, 1.1, v)); return Math.max((Math.hypot(x / rx, v) - 1) * 0.075, 0.0 - z); };
put('hood', 'cloth', 'coat', 0.0038, (x, y, z) => { const d = hoodOut(x, y, z); return smax(Math.max(smax(d, -(d + 0.011 + 0.05 * smooth(0.02, -0.06, z)), 0.004), 1.45 - y), -opening(x, y, z), 0.006); }, ['chest', 'neck', 'head']);
put('hood rim', 'cloth', 'red', 0.003, (x, y, z) => Math.max(Math.hypot(hoodOut(x, y, z) + 0.004, opening(x, y, z)) - 0.0068, 1.5 - y, -z), ['neck', 'head']);
put('shadow', 'black', 'black', 0.007, ball(0, 1.645, -0.028, 0.092, 0.125, 0.1), 'head');
const mask = (() => {
  const base = ball(0, 1.645, 0.01, 0.077, 0.116, 0.088), brow = cone([0.006, 1.664, 0.092], [0.05, 1.69, 0.072], 0.0105, 0.005), nose = limb([[0, 1.676, 0.09, 0.005], [0, 1.622, 0.107, 0.008], [0, 1.614, 0.098, 0.006]], 0.01), cheek = ball(0.04, 1.622, 0.066, 0.02, 0.012, 0.018), hollow = ball(0.056, 1.583, 0.094, 0.02, 0.03, 0.024), lips = ball(0, 1.583, 0.081, 0.017, 0.007, 0.011), chin = ball(0, 1.55, 0.058, 0.017, 0.013, 0.02);
  const c = Math.cos(0.3), s = Math.sin(0.3), eye = (x, y, z) => { const a = x - 0.034, b = y - 1.65; return Math.max(ball(0, 0, 0, 0.0225, 0.0078, 1)(a * c + b * s, b * c - a * s, 0), 0.05 - z); };
  return (x, y, z) => {
    x = Math.abs(x); const narrow = x / (1 - 0.3 * smooth(1.65, 1.53, y));
    let d = smin(base(narrow, y, z) * 0.85, brow(x, y, z), 0.022); d = smin(d, cheek(x, y, z), 0.03); d = smin(d, nose(x, y, z), 0.014); d = smax(d, -hollow(x, y, z), 0.03); d = smin(smin(d, lips(x, y, z), 0.012), chin(x, y, z), 0.025);
    d += 0.0022 * Math.exp(-(((y - 1.583 - 0.06 * x) / 0.0018) ** 2)) * smooth(0.024, 0.016, x); // closed lips
    return smax(smax(d, -eye(x, y, z), 0.004), 0.0 - z, 0.004);
  };
})();
put('mask', 'ceramic', 'ivory', 0.0019, mask, 'head');
put('sockets', 'black', 'black', 0.003, (x, y, z) => ball(0.034, 1.65, 0.052, 0.03, 0.018, 0.013)(Math.abs(x), y, z), 'head');
put('eyes', 'glow', 'glow', 0.0014, (x, y, z) => ball(0.0325, 1.6505, 0.0655, 0.0066, 0.0058, 0.004)(Math.abs(x), y, z), 'head'); // embers in the dark behind it
const cracks = [[[0.05, 1.735], [0.036, 1.712], [0.043, 1.694], [0.03, 1.676], [0.034, 1.66]], [[0.036, 1.712], [0.018, 1.722], [0.008, 1.742]], [[0.03, 1.64], [0.024, 1.624], [0.036, 1.606], [0.027, 1.588], [0.031, 1.57], [0.02, 1.552]], [[0.036, 1.606], [0.052, 1.598], [0.06, 1.608]], [[-0.02, 1.553], [-0.028, 1.572], [-0.022, 1.586]], [[-0.06, 1.7], [-0.046, 1.709], [-0.04, 1.726]]]
  .flatMap(line => line.slice(1).map((b, i) => [...line[i], ...b]));
put('gold', 'metal', 'brass', 0.0013, (x, y, z) => {
  let c = 1; for (const [ax, ay, bx, by] of cracks) { const dx = bx - ax, dy = by - ay, h = clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)); c = Math.min(c, Math.hypot(x - ax - dx * h, y - ay - dy * h)); }
  const key = Math.min(Math.hypot(x, y - 1.717) - 0.0085, Math.max(Math.abs(x) - 0.0035 - 0.22 * (1.712 - y), 1.692 - y, y - 1.714)); // a keyhole on the forehead
  return Math.max(mask(x, y, z) - 0.0012, Math.min(c - 0.0016 - 0.0007 * noise(x * 300, y * 300, 0), key), 0.04 - z);
}, 'head');

// Scarf: wound round the neck, two ends hang down behind
put('scarf', 'cloth', 'red', 0.0036, (() => {
  const turns = [[1.505, 0.104, 0.034, 0.12, 0], [1.478, 0.122, 0.036, -0.1, 0.9], [1.525, 0.094, 0.026, -0.05, 2]];
  return (x, y, z) => { const a = Math.atan2(x, z + 0.015); let d = 1; for (const [h, R, r, tilt, ph] of turns) { const u = Math.hypot(x * 0.96, z + 0.015) - R - 0.004 * Math.sin(a * 3 + ph), v = y - h - tilt * z + 0.012 * Math.cos(a) - 0.005 * Math.sin(a * 2 + ph); d = smin(d, Math.hypot(u * 1.25, v) * 0.85 - r * 0.8 - 0.0045 * Math.sin(Math.atan2(v, u) * 5 + a * 4 + ph) - 0.004 * folds(x, y, z), 0.007); } return d; };
})(), ['chest', 'neck']);

// Vials with something that glows on the chest strap
const vials = [0.012, 0.05, 0.088].map(x => { const at = surface(torsoOut(0.022), [x, (1.235 * 0.75 - 0.66 * x) / 0.75, 0.3], [0.1, 0, 1], 0.012); return { at, way: V.norm([0.3, 1, 0.05]) }; }), least = list => (x, y, z) => { let d = 1; for (const f of list) d = Math.min(d, f(x, y, z)); return d; };
put('vials', 'glow', 'glow', 0.0021, least(vials.map(({ at, way }) => cone(V.add(at, way, -0.021), V.add(at, way, 0.008), 0.0095))), 'chest');
put('stoppers', 'metal', 'brass', 0.0019, least(vials.flatMap(({ at, way }) => [cone(V.add(at, way, 0.016), V.add(at, way, 0.026), 0.0062, 0.0074), ringAt(frame(V.add(at, way, 0.004), way, [0, 0, 1]), 0.0105, 0.002), ringAt(frame(V.add(at, way, -0.02), way, [0, 0, 1]), 0.0105, 0.002)])), 'chest');

// ---- Loose cloth: hangs on chains of bones that swing ----
export const chains = [], sheets = [];
/** Raven feathers in rows over the shoulders, like tiles. */
for (const [row, [y, long, count, ring]] of [[1.335, 0.115, 76], [1.365, 0.11, 72], [1.395, 0.105, 66], [1.42, 0.1, 58], [1.442, 0.09, 50], [0, 0.095, 50, [0.215, 0.11]], [0, 0.09, 46, [0.185, 0.105]], [0, 0.085, 40, [0.155, 0.1]], [0, 0.08, 34, [0.125, 0.095]]].entries()) for (let i = 0; i < count; i++) {
  const r = noise(i * 3.1, row * 5.3, 1), a = (i + 0.5 * (row % 2) + 0.3 * r) / count * Math.PI * 2, d = [Math.sin(a), 0, Math.cos(a)];
  if (Math.cos(a) > 0.93 - 0.03 * Math.min(row, 5) || a > 1 && a < 2.05 && row < 3) continue; // open at the throat, the pauldron on the left
  const over = (x, y, z) => mantle(x, y, z) - 0.001 - 0.0022 * row, root = ring ? surface(over, [ring[0] * d[0], 1.65, ring[1] * d[2] - 0.01], [0, 1, 0]) : surface(over, [0, y + 0.012 * r, -0.01].map((v, k) => v + d[k] * 0.55), d), n = gradient(mantle, root, 0.01), fall = V.add([0.12 * r * d[2], -1, -0.12 * r * d[0]], d, ring ? 1.2 : 0), down = V.norm(V.add(fall, n, -V.dot(fall, n))), side = V.cross(down, n), l = long * (1 + 0.22 * r), wide = 0.03 + 0.005 * r;
  sheets.push({ name: 'feathers', material: 'feather', nu: 4, nt: 7, thick: 0.0018, root, joints: ['chest', 'neck', 'clavL', 'clavR', 'armL', 'armR'], lining: C.raven,
    out: ({ u, t }) => V.mix(C.raven, C.ravenShine, clamp(0.3 + 0.45 * r + 0.9 * (Math.abs(u - 0.5) - 0.2) + 0.25 * noise(i * 7 + t * 9, row, u * 5))),
    at: (u, t) => { const v = u * 2 - 1, w = wide * 0.5 * Math.sqrt(clamp(t * 7 + 0.12)) * Math.sqrt(clamp((1.0 - t) * 2.6 + 0.02)) * (1 - 0.12 * smooth(0.35, 0.5, t) * Math.max(0, noise(t * 21, i, v > 0 ? 1 : 5))); return V.add(V.add(V.add(root, down, l * (t - 0.12 * v * v * t)), side, w * v), n, 0.003 + (0.012 + 0.012 * r) * t * t + 0.03 * t * (1 - t) - 0.006 * v * v); } });
}
const threads = k => V.mix(C.gold, C.brassDark, clamp(0.4 + 0.5 * noise(k.p[0] * 40, k.p[1] * 40, k.p[2] * 40))), line = (d, half) => smooth(half + 0.0025, half - 0.0025, d);
/** The coat with a braid of gold along its edges. */
const stitched = side => k => { const edge = Math.min((side > 0 ? 1 - k.u : k.u) * 0.42, (0.955 - k.t) * 0.5), v = edge - 0.028, w = 0.0085 * Math.sin((k.t * 0.5 + k.u * 0.42) * 190); return V.mix(paint.coat(k), threads(k), line(Math.min(Math.abs(v - w), Math.abs(v + w), Math.abs(Math.abs(v) - 0.0165)), 0.0028)); };
const skirt = (side, u, t) => {
  const a = mix(0.98, Math.PI - 0.02 - 0.16 * t, u), open = smooth(0, 0.22, t), hang = 0.53 + 0.05 * Math.sin(u * 3) + 0.022 * noise(u * 9, side * 7, 1) + 0.03 * Math.abs(((u * 7) % 2) - 1);
  const wave = 0.017 * smooth(0, 0.6, t) * Math.sin(u * 21 + 1.4 * Math.sin(t * 3) + side), r = 0.017 + 0.05 * open + 0.075 * t + wave;
  return [side * Math.sin(a) * (0.13 + r), 1.005 - hang * t, Math.cos(a) * (0.094 + r) - 0.004 - 0.02 * t];
};
for (const side of [1, -1]) {
  const names = [0.08, 0.5, 0.92].map((u, i) => { const name = `skirt${side > 0 ? 'L' : 'R'}${i}`; chains.push({ name, anchor: 'hips', points: [0, 0.34, 0.67, 1].map(t => skirt(side, u, t)), kind: 'skirt' }); return name; });
  sheets.push({ at: side > 0 ? (u, t) => skirt(1, 1 - u, t) : (u, t) => skirt(-1, u, t), nu: 90, nt: 66, thick: 0.007, out: stitched(side), lining: C.redDark, wind: names, across: u => ((side > 0 ? 1 - u : u) - 0.08) / 0.42, segments: 3, anchor: 'hips', hem: C.red });
}
// A long red panel in front, a keyhole of gold on it
const panel = (u, t) => { const v = u * 2 - 1, wide = mix(0.085, 0.115, t), a = v * wide / 0.13; return [Math.sin(a) * 0.15 + 0.006 * Math.sin(t * 7), 0.99 - (0.5 + 0.055 * (1 - Math.abs(v))) * t, 0.122 * Math.cos(a) + 0.012 + 0.055 * smooth(0, 0.5, t) + 0.01 * Math.sin(v * 5 + t * 4) * t]; };
const keyhole = (u, t) => { const x = Math.abs(u - 0.5) * 0.21, y = (t - 0.6) * 0.54; return Math.min(Math.hypot(x, y + 0.02) - 0.024, Math.max(x - 0.008 - 0.22 * (y + 0.01), y - 0.062, -y - 0.01)); };
for (const [i, u] of [0.12, 0.88].entries()) chains.push({ name: 'panel' + i, anchor: 'hips', points: [0, 0.34, 0.67, 1].map(t => panel(u, t)), kind: 'skirt' });
sheets.push({ at: (u, t) => panel(1 - u, t), nu: 64, nt: 120, thick: 0.006, lining: C.redDark, wind: ['panel0', 'panel1'], across: u => (1 - u - 0.12) / 0.76, segments: 3, anchor: 'hips',
  out: k => { const h = keyhole(k.u, k.t), x = Math.abs(k.u - 0.5) * 0.21, rim = 0.105 - x, ray = Math.abs(((Math.atan2(k.u - 0.5, (k.t - 0.565) * 2.5) / Math.PI * 9 + 40) % 1) - 0.5); return V.mix(paint.red(k), threads(k), Math.max(line(h, 0), line(Math.abs(h - 0.009), 0.0014), line(Math.abs(rim - 0.018), 0.0026), line(Math.abs(rim - 0.028), 0.001), smooth(0.17, 0.08, ray) * line(Math.abs(h - 0.027), 0.009), line(Math.abs((0.93 - k.t) * 0.54 - 0.01), 0.0018), line(Math.abs((0.93 - k.t) * 0.54), 0.001))); } });
const ends = [[0.062, 0.02, 0.078, 1], [-0.07, -0.01, 0.066, 0.75]];
for (const [i, [x0, lift, wide, long]] of ends.entries()) {
  const path = [[x0, 1.5 + lift, -0.105], [x0 * 1.5, 1.44 + lift, -0.205], [x0 * 1.9, 1.3, -0.258], [x0 * 2.1, 1.14, -0.268], [x0 * 2.2, 0.98, -0.272], [x0 * 2.3, 1.14 - 0.42 * long, -0.276]];
  const at = t => { const s = clamp(t * 5, 0, 4.9999), k = Math.floor(s), f = s - k, p = j => path[clamp(j, 0, 5)]; return [0, 1, 2].map(c => { const [a, b, d, e] = [p(k - 1)[c], p(k)[c], p(k + 1)[c], p(k + 2)[c]]; return b + 0.5 * f * (d - a + f * (2 * a - 5 * b + 4 * d - e + f * (3 * (b - d) + e - a))); }); };
  chains.push({ name: 'scarf' + i, anchor: 'chest', points: path, kind: 'scarf' });
  sheets.push({ nu: 16, nt: 50, thick: 0.008, out: paint.red, lining: C.redDark, wind: ['scarf' + i], across: () => 0, segments: 5, anchor: 'chest',
    at: (u, t) => { const c = at(t * (1 - 0.05 * Math.abs(((u * 6) % 2) - 1) * smooth(0.9, 1, t))), w = wide * mix(0.55, 1, smooth(0, 0.4, t)) * (u - 0.5); return [c[0] + w, c[1] + 0.0, c[2] + 0.007 * Math.sin(u * 6 + t * 6 + i) + 0.004 * Math.sin(u * 15 - t * 9) + 0.35 * Math.abs(w) * smooth(0.5, 0, t)]; } });
}

// ---- All together ----
const next = { hips: [0, 1.0, 0], spine: 'chest', chest: [0, 1.42, -0.01], neck: 'head', head: [0, 1.75, 0], clav: 'arm', arm: 'fore', fore: 'hand', hand: hand(0.08, 0), ...Object.fromEntries(fingerJoints.flatMap((f, i) => [[`f${i}a`, `f${i}b`], [`f${i}b`, f[3].slice(0, 3)]])), thigh: 'shin', shin: 'foot', foot: 'toe', toe: [0.12, 0.03, 0.17] };
export const name = 'spielfigur', head = ['hood', 'hood rim', 'shadow', 'mask', 'sockets', 'eyes', 'gold', 'scarf', 'feathers']; // head: hidden when looking through its eyes
export const { joints, measure, make } = figure({ bones, parts, chains, sheets, next });
