// The library ghost as a sculpture: what is left of an archivist, soaked in ink. Four arms: the small pair covers its eyes
// until it sees you. 2.3 m tall, looks along +z, its left is +x.
import { clamp, mix, smooth, smin, smax, noise, ball, cone, limb, box, V, frame, ringAt, loft } from './sculpt.mjs';
import { figure } from './figure.mjs';

export const bones = [], sides = ['L', 'R'];
const sided = new Set();
/** A joint on the middle line, or one on each side (parent "arm*" = the arm of the same side). */
const mid = (name, parent, at) => bones.push([name, parent, at]);
const pair = (name, parent, at) => { sided.add(name); for (const s of sides) bones.push([name + s, parent.replace('*', s), s === 'L' ? at : [-at[0], at[1], at[2]]]); };

const HIP = [0.085, 1.09, 0], KNEE = [0.095, 0.57, 0.022], ANKLE = [0.1, 0.1, -0.02], TOE = [0.112, 0.028, 0.12];
mid('hips', null, [0, 1.12, 0]); mid('spine', 'hips', [0, 1.28, -0.005]); mid('chest', 'spine', [0, 1.46, -0.01]); mid('neck', 'chest', [0, 1.79, -0.03]); mid('head', 'neck', [0, 1.96, -0.01]); mid('jaw', 'head', [0, 2.015, -0.012]);
pair('thigh', 'hips', HIP); pair('shin', 'thigh*', KNEE); pair('foot', 'shin*', ANKLE); pair('toe', 'foot*', TOE);
/** An arm: shoulder, elbow, wrist; `size` of the hand. hand(a, s, n) = a along the fingers, s towards the thumb, n out of the palm. */
function arm(prefix, S, E, W, size, spreadOf) {
  const along = V.norm(V.sub(W, E)), thumbSide = V.norm(V.add([0, 0, 1], along, -along[2])), palm = V.cross(along, thumbSide), hand = (a, s, n = 0) => V.add(V.add(V.add(W, along, a * size), thumbSide, s * size), palm, n * size);
  const fingers = [[0.034, 0.98], [0.012, 1.08], [-0.011, 1.02], [-0.033, 0.86]].map(([s, l], i) => { const out = s * spreadOf, p = [[0.098 - Math.abs(i - 1.3) * 0.005, s, 0]]; for (const [d, drop] of [[0.072, 0.006], [0.058, 0.014], [0.03, 0.013], [0.05, 0.03]]) { const q = p.at(-1); p.push([q[0] + d * l, q[1] + out * d * 4, q[2] + drop * l]); } return p.map(q => hand(...q)); });
  fingers.push([[0.03, 0.03, 0.008], [0.068, 0.062, 0.02], [0.105, 0.078, 0.034], [0.125, 0.082, 0.044], [0.158, 0.084, 0.066]].map(q => hand(...q)));
  pair(prefix + 'arm', 'chest', S); pair(prefix + 'fore', prefix + 'arm*', E); pair(prefix + 'hand', prefix + 'fore*', W);
  fingers.forEach((f, i) => { pair(`${prefix}f${i}a`, prefix + 'hand*', f[0]); pair(`${prefix}f${i}b`, `${prefix}f${i}a*`, f[1]); });
  return { prefix, S, E, W, size, along, thumbSide, palm, hand, fingers };
}
export const arms = [arm('', [0.185, 1.745, -0.025], [0.345, 1.32, -0.045], [0.47, 0.93, 0.0], 1.12, 0.9), arm('b', [0.125, 1.6, 0.035], [0.255, 1.36, 0.0], [0.33, 1.115, 0.05], 0.74, 1.4)];

// ---- Colours ----
const hex = h => [1, 3, 5].map(i => { const v = parseInt(h.slice(i, i + 2), 16) / 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; });
const C = { skin: hex('#7b7c74'), skinDark: hex('#23211f'), sore: hex('#4d2620'), ink: hex('#050508'), inkShine: hex('#15151d'), tooth: hex('#b8a067'), toothDark: hex('#2e1a0c'), cloth: hex('#35332f'), dust: hex('#77716a'), iron: hex('#4a423b'), rust: hex('#7c4224'), paper: hex('#a39c8c'), paperDark: hex('#6f675a') };
const spots = (p, f) => noise(p[0] * f, p[1] * f, p[2] * f);
/** Dead skin; ink(p) 0..1 says where it is soaked. */
const skinPaint = ink => ({ p, wear, ao }) => {
  let c = V.mix(C.skinDark, C.skin, clamp(-0.1 + 0.85 * ao + 0.55 * wear + 0.32 * spots(p, 30) + 0.2 * spots(p, 8)));
  c = V.mix(c, C.sore, clamp(0.55 * spots(p, 9) + 0.25 * spots(p, 47) - 0.12));
  const vein = 1 - Math.abs(noise(p[0] * 26 + 2 * spots(p, 12), p[1] * 15, p[2] * 26)); c = V.mix(c, C.ink, 0.6 * smooth(0.9, 0.98, vein));
  const far = Math.hypot(p[0], p[1] - 1.55, p[2]) / 1.6; // from the heart: the glow in the veins runs outwards
  return [...V.mix(c, V.mix(C.ink, C.inkShine, clamp(wear)), ink(p)), clamp(far)];
};
const rag = ({ p, wear, ao }) => V.mix(C.cloth, C.dust, clamp(0.75 * wear + 0.3 * spots(p, 16) + 0.25 * spots(p, 60) * ao));
const bone = ({ p, ao }) => V.mix(C.toothDark, C.tooth, clamp(ao * 1.2 - 0.2 + 0.3 * spots(p, 70)));
const horn = ({ wear }) => V.mix(C.ink, C.inkShine, clamp(wear));
const iron = ({ p, wear }) => V.mix(C.iron, C.rust, clamp(0.4 + 0.8 * spots(p, 40) - wear));
const light = () => C.ink;

// ---- Parts ----
export const parts = [];
const put = (name, material, paint, res, shape, joints, error) => parts.push({ name, material, paint, res, shape, joints: [joints].flat(), error });
const both = (name, material, paint, res, shape, joints, error) => { for (const s of sides) put(name + s, material, paint, res, s === 'L' ? shape : (x, y, z) => shape(-x, y, z), [joints].flat().map(j => j.replace('*', s)), error); };
const least = list => (x, y, z) => { let d = 9; for (const f of list) d = Math.min(d, f(x, y, z)); return d; };
const mirrored = f => (x, y, z) => f(Math.abs(x), y, z);

// Trunk: starved, the chest broken open, something burns in there
const trunk = (() => {
  const core = loft([[1.0, 0.11, 0.078], [1.07, 0.13, 0.086], [1.15, 0.122, 0.08], [1.23, 0.09, 0.06, -0.006], [1.32, 0.079, 0.054, -0.014], [1.41, 0.106, 0.076, -0.01], [1.53, 0.14, 0.1, -0.006], [1.64, 0.146, 0.1, -0.012], [1.72, 0.125, 0.08, -0.024], [1.79, 0.07, 0.052, -0.032], [1.86, 0.041, 0.043, -0.03], [2.0, 0.036, 0.04, -0.014]]);
  const collar = cone([0.028, 1.762, 0.034], [0.178, 1.772, -0.008], 0.013, 0.011), shoulder = ball(...arms[0].S, 0.05), low = ball(...arms[1].S, 0.036), blade = ball(0.085, 1.65, -0.092, 0.045, 0.075, 0.026), crest = ball(0.098, 1.135, 0.04, 0.03, 0.042, 0.034), tendon = cone([0.042, 1.96, -0.03], [0.02, 1.775, 0.026], 0.009, 0.007);
  const vertebrae = Array.from({ length: 17 }, (_, i) => { const y = 1.14 + i * 0.047, z = -0.082 + 0.028 * Math.exp(-(((y - 1.3) / 0.1) ** 2)) - 0.026 * Math.exp(-(((y - 1.58) / 0.14) ** 2)) + 0.03 * smooth(1.72, 1.86, y); return cone([0, y, z + 0.012], [0, y - 0.012, z - 0.016], 0.015, 0.006); });
  const spineRow = least(vertebrae), hole = ball(0, 1.555, 0.098, 0.07, 0.115, 0.075);
  return (x, y, z) => {
    const a = Math.abs(x), ang = Math.atan2(a, z + 0.01), q = y + 0.06 * Math.cos(ang), ribs = smooth(1.36, 1.42, y) * smooth(1.74, 1.68, y);
    let d = core(x, y, z) - 0.0075 * ribs * Math.cos(q * Math.PI * 2 / 0.05) * smooth(2.9, 2.5, ang);
    d = smin(d, collar(a, y, z), 0.022); d = smin(d, shoulder(a, y, z), 0.05); d = smin(d, low(a, y, z), 0.04); d = smin(d, blade(a, y, z), 0.03); d = smin(d, crest(a, y, z), 0.03); d = smin(d, tendon(a, y, z), 0.014); d = smin(d, spineRow(x, y, z), 0.016);
    return smax(d, -(hole(x, y, z) - 0.008 * noise(x * 40, y * 40, 1)), 0.012);
  };
})();
put('trunk', 'skin', skinPaint(p => 0.95 * smooth(0.15, 0.06, Math.hypot(p[0], (p[1] - 1.555) * 0.62)) * smooth(0, 0.03, p[2])), 0.0045, trunk, ['hips', 'spine', 'chest', 'neck', 'head']);
put('ribs', 'skin', skinPaint(p => 0.35 * smooth(0.03, 0.0, Math.abs(p[0]))), 0.0026, mirrored(least([0, 1, 2, 3, 4].map(k => { const y = 1.632 - 0.042 * k, e = 0.012 + 0.008 * ((k * 7) % 3); return limb([[0.092, y + 0.022, 0.052, 0.0095], [0.062, y + 0.006, 0.088, 0.0085], [e + 0.012, y - 0.008, 0.103, 0.007], [e, y - 0.012 - 0.004 * (k % 2), 0.104, 0.003]], 0.006); }))), 'chest');
put('heart', 'glow', light, 0.003, (x, y, z) => ball(0.006, 1.555, 0.034, 0.036, 0.05, 0.028)(x, y, z) - 0.009 * noise(x * 55, y * 55, z * 55), 'chest');

// Thorns of dried ink along the spine
put('thorns', 'horn', horn, 0.0028, least(Array.from({ length: 13 }, (_, i) => { const y = 1.2 + i * 0.047, r = noise(i * 2.7, 4, 4), s = i % 2 ? 1 : -1, z = -0.085 - 0.022 * Math.exp(-(((y - 1.58) / 0.14) ** 2)), l = (0.075 + 0.05 * r) * (0.6 + 0.9 * Math.exp(-(((y - 1.6) / 0.16) ** 2))); return limb([[0, y, z, 0.013], [0.02 * s, y + 0.25 * l, z - 0.55 * l, 0.0085], [0.045 * s + 0.02 * r, y + 0.85 * l, z - l, 0.0012]], 0.008); })), ['spine', 'chest'], 0.0008);

// Legs: skin and bone, long feet
const thigh = limb([[...HIP, 0.056], [0.09, 0.95, 0.004, 0.05], [0.094, 0.7, 0.012, 0.033], [...KNEE, 0.041], [0.098, 0.46, -0.004, 0.034], [0.1, 0.3, -0.014, 0.025], [...ANKLE, 0.024]], 0.03);
const foot = limb([[0.1, 0.05, -0.062, 0.024], [0.102, 0.062, 0.01, 0.023], [0.112, 0.034, 0.11, 0.022]], 0.03), toes = least([-0.024, -0.009, 0.006, 0.021].map((o, i) => limb([[0.112 + o * 0.8, 0.032, 0.105, 0.012], [0.114 + o * 1.4, 0.026, 0.15, 0.0095], [0.115 + o * 1.7, 0.013, 0.182 - 0.006 * i, 0.007]], 0.01)));
both('leg', 'skin', skinPaint(p => 0.95 * smooth(0.42, 0.08, p[1] + 0.09 * spots(p, 14))), 0.0045, (x, y, z) => smin(thigh(x, y, z) - 0.002 * noise(x * 60, y * 14, z * 60), smin(foot(x, y, z), toes(x, y, z), 0.012), 0.03), ['hips', 'thigh*', 'shin*', 'foot*', 'toe*']);
both('nails', 'horn', horn, 0.0022, least([-0.024, -0.009, 0.006, 0.021].map((o, i) => cone([0.115 + o * 1.7, 0.015, 0.182 - 0.006 * i], [0.116 + o * 1.9, 0.005, 0.212 - 0.007 * i], 0.0062, 0.0014))), 'toe*');

// Arms and hands: everything too long, black up to the elbow
for (const A of arms) {
  const k = A.prefix ? 0.78 : 1, at = t => V.mix(A.S, A.E, t), on = t => V.mix(A.E, A.W, t), p = A.prefix;
  const flesh = limb([[...A.S, 0.04 * k], [...at(0.3), 0.033 * k], [...at(0.75), 0.022 * k], [...A.E, 0.029 * k], [...on(0.2), 0.027 * k], [...on(0.7), 0.0175 * k], [...A.W, 0.021 * k]], 0.02);
  const palm = limb([[...A.W, 0.018 * A.size], [...A.hand(0.05, 0.006), 0.021 * A.size], [...A.hand(0.09, 0.022), 0.0145 * A.size]], 0.02), palm2 = limb([[...A.hand(0.03, -0.006), 0.018 * A.size], [...A.hand(0.088, -0.022), 0.0135 * A.size]], 0.02);
  const bony = least(A.fingers.slice(0, 4).map(f => cone(A.hand(0.025, 0, -0.009), V.add(f[0], A.palm, -0.007 * A.size), 0.0035 * A.size, 0.0055 * A.size))); // tendons on the back of the hand
  const fingers = least(A.fingers.map((f, i) => { const r = A.size * (i === 4 ? 1.12 : 1), m = V.mix, list = [[...f[0], 0.0135 * r], [...m(f[0], f[1], 0.5), 0.0088 * r], [...f[1], 0.0122 * r], [...m(f[1], f[2], 0.5), 0.0078 * r], [...f[2], 0.0102 * r], [...f[3], 0.0076 * r]]; return limb(list, 0.006); }));
  const joints = [p + 'arm*', p + 'fore*', p + 'hand*', ...A.fingers.flatMap((_, i) => [`${p}f${i}a*`, `${p}f${i}b*`])], dir = V.sub(A.W, A.E), long = V.dot(dir, dir);
  both(p + 'arm', 'skin', skinPaint(q => { q = [Math.abs(q[0]), q[1], q[2]]; const t = V.dot(V.sub(q, A.E), dir) / long; return 0.97 * smooth(0.05, 0.75, t + 0.28 * noise(q[0] * 30, q[1] * 7, q[2] * 30)); }), p ? 0.0031 : 0.0036,
    (x, y, z) => { const skin = flesh(x, y, z) - 0.0016 * noise(x * 90, y * 16, z * 90), hand = smin(smin(palm(x, y, z), palm2(x, y, z), 0.02), bony(x, y, z), 0.006); return smin(smin(skin, hand, 0.018), fingers(x, y, z), 0.009); }, ['chest', ...joints]);
  both(p + 'claws', 'horn', horn, 0.0021, least(A.fingers.map(f => limb([[...V.mix(f[2], f[3], 0.75), 0.0078 * A.size], [...V.mix(f[3], f[4], 0.5), 0.0056 * A.size], [...V.add(f[4], A.palm, 0.012 * A.size), 0.0011]], 0.004))), A.fingers.map((_, i) => `${p}f${i}b*`));
}

// Head: a skull with skin dried onto it, a mouth torn up to the ears
const skull = (() => {
  const dome = ball(0, 2.115, -0.022, 0.079, 0.1, 0.106), face = ball(0, 2.035, 0.024, 0.056, 0.08, 0.066), brow = cone([0.01, 2.1, 0.082], [0.05, 2.108, 0.056], 0.0125, 0.009), cheek = cone([0.046, 2.046, 0.062], [0.069, 2.056, 0.005], 0.0105, 0.007), temple = ball(0.092, 2.1, 0.035, 0.022, 0.035, 0.035);
  const socket = ball(0.034, 2.073, 0.094, 0.0245, 0.0225, 0.048), hollow = ball(0.066, 2.008, 0.05, 0.022, 0.034, 0.036), nose = cone([0, 2.05, 0.104], [0.0085, 2.022, 0.1], 0.0045, 0.0075), bridge = cone([0, 2.085, 0.085], [0, 2.058, 0.096], 0.009, 0.006), gums = limb([[0.045, 1.998, 0.03, 0.011], [0.03, 1.996, 0.078, 0.011], [0, 1.995, 0.092, 0.011]], 0.02);
  return (x, y, z) => {
    x = Math.abs(x); let d = smin(dome(x, y, z), face(x, y, z), 0.05); d = smin(d, brow(x, y, z), 0.02); d = smin(d, cheek(x, y, z), 0.016); d = smin(d, bridge(x, y, z), 0.014); d = smin(d, gums(x, y, z), 0.016); d = smax(d, -temple(x, y, z), 0.025); d = smax(d, -socket(x, y, z), 0.009); d = smax(d, -hollow(x, y, z), 0.022); d = smax(d, -nose(x, y, z), 0.004);
    d -= 0.0016 * Math.pow(1 - Math.abs(noise(x * 34, y * 60, z * 30)), 3); // wrinkles
    return smax(d, 1.99 + 0.28 * smooth(0.03, -0.03, z) * 0.06 - y, 0.006);
  };
})();
/** Ink runs out of the eyes and the mouth. */
const faceInk = p => {
  const x = Math.abs(p[0]), run = (at, wide, from, to) => smooth(wide, wide * 0.45, Math.abs(p[0] - at - 0.004 * noise(p[1] * 45, at * 90, 0))) * smooth(to - 0.012, to + 0.01, p[1]) * smooth(from + 0.01, from, p[1]);
  let d = smooth(1.25, 0.95, Math.hypot(x - 0.034, p[1] - 2.073) / 0.027); if (p[2] < 0.03) d = 0;
  else d = Math.max(d, run(0.03, 0.008, 2.07, 1.995), run(0.044, 0.005, 2.07, 1.955), run(-0.036, 0.0085, 2.07, 1.94), run(-0.024, 0.0045, 2.07, 2.02), run(0.008, 0.007, 1.96, 1.85), run(-0.017, 0.005, 1.96, 1.88));
  return 0.96 * Math.max(d, 0.85 * smooth(0.016, 0.004, Math.abs(p[1] - 1.978)) * smooth(-0.02, 0.02, p[2]));
};
put('skull', 'skin', skinPaint(faceInk), 0.0024, skull, 'head', 0.0007);
put('jaw', 'skin', skinPaint(faceInk), 0.0024, mirrored((() => { const bow = limb([[0.0575, 2.02, -0.014, 0.0115], [0.054, 1.965, 0.004, 0.0125], [0.036, 1.94, 0.058, 0.0115], [0.013, 1.926, 0.087, 0.0135], [0, 1.923, 0.09, 0.0135]], 0.012), floor = ball(0, 1.945, 0.036, 0.042, 0.0075, 0.05); return (x, y, z) => smin(bow(x, y, z), floor(x, y, z), 0.012) - 0.0012 * noise(x * 60, y * 60, z * 60); })()), 'jaw', 0.0007);
// What it wrote with grew into it: antlers of dried ink, one of them broken off
const branch = list => { const f = least(list.map(l => limb(l, 0.008))); return (x, y, z) => f(x, y, z) - 0.0024 * noise(x * 70, y * 45, z * 70) - 0.0014 * noise(x * 160, y * 90, z * 160); };
put('antlers', 'horn', ({ p, wear }) => V.mix(C.ink, V.mix(C.inkShine, C.skinDark, smooth(2.3, 2.15, p[1])), clamp(wear + 0.3)), 0.0026, branch([
  [[0.04, 2.15, -0.03, 0.017], [0.078, 2.235, -0.075, 0.0135], [0.145, 2.315, -0.085, 0.0115], [0.185, 2.42, -0.045, 0.0085], [0.17, 2.52, 0.005, 0.0014]], [[0.078, 2.235, -0.075, 0.009], [0.06, 2.33, -0.125, 0.0065], [0.075, 2.4, -0.15, 0.0012]], [[0.145, 2.315, -0.085, 0.0085], [0.215, 2.345, -0.09, 0.006], [0.27, 2.41, -0.065, 0.0012]],
  [[0.185, 2.42, -0.045, 0.0065], [0.235, 2.475, -0.055, 0.0012]], [[0.06, 2.195, -0.05, 0.008], [0.085, 2.235, 0.005, 0.006], [0.075, 2.29, 0.04, 0.0012]],
  [[-0.04, 2.15, -0.03, 0.017], [-0.085, 2.23, -0.07, 0.0135], [-0.15, 2.285, -0.095, 0.0115], [-0.168, 2.315, -0.095, 0.0095]], [[-0.085, 2.23, -0.07, 0.009], [-0.07, 2.32, -0.105, 0.006], [-0.1, 2.41, -0.115, 0.0012]], [[-0.12, 2.26, -0.085, 0.0075], [-0.185, 2.27, -0.05, 0.005], [-0.225, 2.32, -0.02, 0.0012]]]), 'head', 0.0008);
// Ink drips from the jaw
put('drips', 'horn', horn, 0.0017, least([[-0.03, 0.055], [-0.012, 0.11], [0.006, 0.07], [0.021, 0.14], [0.038, 0.05]].map(([x, l]) => { const z = 0.093 * Math.sqrt(1 - (x / 0.062) ** 2) - 0.004; return limb([[x, 1.922, z, 0.0055], [x, 1.922 - l * 0.55, z + 0.001, 0.0018], [x, 1.922 - l, z, 0.0032]], 0.004); })), 'jaw', 0.0005);
put('throat', 'black', light, 0.005, ball(0, 2.0, 0.012, 0.045, 0.028, 0.052), 'head');
put('eyes', 'eye', light, 0.0016, mirrored(ball(0.034, 2.073, 0.066, 0.0046)), 'head');
const teeth = (count, x0, z0, rx, rz, y, dir, long) => least(Array.from({ length: count }, (_, i) => { const a = mix(-1.35, 1.35, i / (count - 1)), r = noise(i * 3.7, dir * 5.1, 2.2), l = long * (1 + 0.45 * r) * (0.65 + 0.35 * Math.cos(a)), p = [x0 + rx * Math.sin(a), y, z0 + rz * Math.cos(a)]; return cone(p, [p[0] * (1 + 0.05 * r) + 0.003 * r, y + dir * l, p[2] + 0.004 + 0.004 * r], 0.0042, 0.0007); }));
put('teeth above', 'tooth', bone, 0.0014, teeth(17, 0, 0.026, 0.043, 0.066, 1.994, -1, 0.034), 'head', 0.0005);
put('teeth below', 'tooth', bone, 0.0014, teeth(15, 0, 0.026, 0.038, 0.06, 1.938, 1, 0.029), 'jaw', 0.0005);
// Its mouth was sewn shut once; the threads still hang between the jaws
put('threads', 'horn', horn, 0.0016, least([-0.043, -0.031, -0.018, 0.012, 0.026, 0.04].map((x, i) => { const z = 0.03 + 0.069 * Math.sqrt(Math.max(0, 1 - (x / 0.052) ** 2)); return limb([[x, 2.006, z + 0.002, 0.0017], [x + 0.004 * ((i % 3) - 1), 1.975, z + 0.009, 0.0014], [x * 0.95 + 0.004, 1.928, z + 0.003, 0.0017]], 0.002); })), ['head', 'jaw'], 0.0004);

// An iron collar with a lock nobody has the key for
const ringOf = (o, dir, R, r) => ringAt(frame(o, dir, [0, 0, 1]), R, r);
put('collar', 'iron', iron, 0.003, (() => { const band = (x, y, z) => { const d = Math.hypot(x, z + 0.028) - 0.062; return smax(Math.abs(d) - 0.0045, Math.abs(y - 1.835 - 0.22 * (z + 0.03) * -1) - 0.0145, 0.004); }, lockAt = { ...frame([0, 1.787, 0.052], [0, 0.12, 1]) }, lock = box(lockAt, 0.017, 0.02, 0.008, 0.004), bow = ringAt({ ...lockAt, o: [0, 1.808, 0.05] }, 0.012, 0.003); return (x, y, z) => Math.min(band(x, y, z), lock(x, y, z), bow(x, y, z)); })(), 'neck');
both('shackle', 'iron', iron, 0.0028, (() => { const A = arms[0], o = V.mix(A.E, A.W, 0.9), at = frame(o, A.along, [0, 0, 1]), links = [0, 1, 2, 3].map(i => { const q = V.add(o, [0.034, -0.012 - 0.03 * i, 0.012]), f = frame(q, i % 2 ? [1, 0, 0.2] : [0.1, 0, 1]); return ringAt(f, 0.0125, 0.0033); }); const ring = (x, y, z) => { const p = V.sub([x, y, z], at.o), h = V.dot(p, at.z), r = Math.hypot(V.dot(p, at.x), V.dot(p, at.y)) - 0.031; return smax(Math.abs(r) - 0.004, Math.abs(h) - 0.016, 0.003); }; return (x, y, z) => { let d = ring(x, y, z); for (const l of links) d = Math.min(d, l(x, y, z)); return d; }; })(), 'fore*');

// What is left of its robe: a cowl full of holes, a wrap round the hips
const tatter = (x, y, z, f = 1) => 0.6 * noise(x * 17 * f, y * 11 * f, z * 17 * f) + 0.4 * noise(x * 41 * f, y * 27 * f, z * 41 * f);
const upper = limb([[...arms[0].S, 0.042], [...V.mix(arms[0].S, arms[0].E, 0.6), 0.03]], 0.02);
const cowl = (x, y, z) => { const a = Math.atan2(x, z + 0.02), low = smooth(1.8, 1.5, y); return smin(trunk(x, y, z), upper(Math.abs(x), y, z), 0.07) - 0.011 - 0.014 * low - 0.012 * low * (Math.sin(a * 9 + 3 * noise(a * 2, y * 5, 3)) + 0.7 * noise(a * 8, y * 9, 8)); };
put('cowl', 'cloth', rag, 0.0048, (x, y, z) => {
  const d = cowl(x, y, z), a = Math.atan2(x, z + 0.02), hem = 1.5 - 0.16 * smooth(1.2, 2.6, Math.abs(a)) + 0.08 * noise(a * 5, 4, 1) + 0.05 * noise(a * 17, 1, 7), open = (0.055 + 0.32 * (1.8 - y)) * smooth(0.0, 0.03, z) + 0.02 * noise(y * 22, x > 0 ? 3 : 9, 1);
  return smax(smax(smax(smax(d, -(d + 0.0085), 0.004), Math.max(hem - y, y - 1.835 - 0.02 * noise(a * 6, 2, 2)), 0.004), z > 0 ? open - Math.abs(x) : -1, 0.005), (tatter(x, y, z) - 0.13 - 0.35 * smooth(1.62, 1.8, y)) * 0.04, 0.004);
}, ['chest', 'neck', 'arm*'.replace('*', 'L'), 'armR']);
put('wrap', 'cloth', rag, 0.0048, (x, y, z) => { const a = Math.atan2(x, z), d = trunk(x, y, z) - 0.012 - 0.005 * Math.sin((y + 0.03 * Math.sin(a * 2)) * 190 + noise(a * 3, y * 9, 1) * 2) - 0.004 * noise(a * 7, y * 20, 2); return smax(Math.max(smax(d, -(d + 0.012), 0.004), y - 1.17 - 0.03 * noise(a * 4, 1, 5), 1.0 - y), (tatter(x, y, z, 1.4) - 0.5) * 0.03, 0.004); }, ['hips', 'spine', 'thighL', 'thighR']);

// ---- Loose things: strips of the robe, hair, pages that grow out of its back ----
export const chains = [], sheets = [];
const curveAt = path => t => { const n = path.length - 1, s = clamp(t * n, 0, n - 1e-4), k = Math.floor(s), f = s - k, p = j => path[clamp(j, 0, n)]; return [0, 1, 2].map(c => { const [a, b, d, e] = [p(k - 1)[c], p(k)[c], p(k + 1)[c], p(k + 2)[c]]; return b + 0.5 * f * (d - a + f * (2 * a - 5 * b + 4 * d - e + f * (3 * (b - d) + e - a))); }); };
/** A torn strip along `path`, `across` its direction in width. */
function strip(name, anchor, kind, path, across, wide, { out = rag, lining = C.cloth, material, nu = 6, nt = 26, thick = 0.006, tear = 0.5, seed = 0, curl = 0.2, own = true } = {}) {
  const at = curveAt(path), side = V.norm(across), face = V.norm(V.cross(side, V.sub(path.at(-1), path[0])));
  if (own) chains.push({ name, anchor, points: path, kind }); // or goes along with the first one of that name
  const edge = (t, s) => 1 - tear * smooth(0.1, 1, t) * (0.5 + 0.5 * noise(t * 13 + seed * 7, s * 5 + seed, 1)) - 0.3 * tear * noise(t * 31, s * 3 + seed, 4) * smooth(0, 0.2, t);
  sheets.push({ nu, nt, thick, out, lining, material, wind: [name], across: () => 0, segments: path.length - 1, at: (u, t) => { const v = u * 2 - 1, end = 1 - 0.13 * tear * (1 + noise(u * 5, seed, 2)), c = at(t * end), w = 0.5 * wide * edge(t, Math.sign(v)) * v; return V.add(V.add(c, side, w), face, wide * curl * (v * v - 0.4) + 0.12 * wide * Math.sin(t * 9 + seed)); } });
}
for (let i = 0; i < 15; i++) {
  const a = (i + 0.5) / 15 * Math.PI * 2, r = noise(i * 2.3, 1, 1), long = 0.62 + 0.2 * r - 0.16 * smooth(0.75, 1, Math.cos(a)), d = [Math.sin(a), 0, Math.cos(a)], q = (R, y) => [d[0] * (0.115 + R), y, d[2] * (0.08 + R)];
  strip('strip' + i, 'hips', 'skirt', [q(0.022, 1.13), q(0.05, 1.13 - long * 0.33), q(0.07, 1.13 - long * 0.67), q(0.085, 1.13 - long)], [d[2], 0, -d[0]], 0.088 + 0.02 * r, { seed: i, tear: 0.75, nt: 30, curl: 0.12 });
}
for (const [i, s] of sides.entries()) for (const [k, t] of [0.12, 0.45].entries()) {
  const A = arms[0], m = i ? -1 : 1, o = V.mix(A.E, A.W, t), p = [m * o[0], o[1], o[2] - 0.02], long = 0.3 - 0.09 * k;
  strip(`sleeve${s}${k}`, 'fore' + s, 'rag', [p, [p[0], p[1] - long * 0.35, p[2] - 0.03], [p[0], p[1] - long * 0.7, p[2] - 0.035], [p[0], p[1] - long, p[2] - 0.035]], [0.35 * m, 0, 1], 0.075, { seed: 30 + i * 3 + k, tear: 0.8 });
}
const HAIR = Array.from({ length: 18 }, (_, i) => [0.62 + i * (2 * Math.PI - 1.45) / 17, 0.6 + 0.24 * noise(i * 1.9, 2, 8)]);
for (const [i, [a, long]] of HAIR.entries()) {
  const d = [Math.sin(a), 0, Math.cos(a)], q = (R, y) => [d[0] * (0.082 + R), y, -0.02 + d[2] * (0.102 + R)];
  for (let k = 0; k < 4; k++) { const e = (k - 1.5) * 0.105 + 0.04 * noise(i, k, 6), da = [Math.sin(a + e), 0, Math.cos(a + e)], l = long * (1 - 0.22 * k * (0.5 + 0.5 * noise(i * 3, k, 2))), q = (R, y) => [da[0] * (0.082 + R + 0.003 * k), y, -0.02 + da[2] * (0.102 + R + 0.003 * k)];
  strip('hair' + i, 'head', 'hair', [[da[0] * 0.008, 2.219, -0.02 + da[2] * 0.02], q(0.003, 2.15), q(0.012, 2.15 - l * 0.33), q(0.02, 2.15 - l * 0.68), q(0.02 + 0.012 * noise(i, k, 9), 2.15 - l)], [da[2], 0, -da[0]], k ? 0.021 : 0.03, { out: ({ p, wear }) => V.mix(C.ink, C.inkShine, clamp(0.6 * noise(p[0] * 220, p[1] * 5, p[2] * 220))), lining: C.ink, material: 'hair', nt: 22, nu: 3, thick: 0.0026, tear: 0.95, seed: 50 + i + 31 * k, curl: 0.18, own: !k }); }
}
for (let i = 0; i < 9; i++) {
  const y = 1.25 + i * 0.062, m = i % 2 ? 1 : -1, long = 0.13 + 0.05 * noise(i * 1.7, 3, 3), z = -0.095 - 0.02 * Math.sin((y - 1.2) * 5), up = 0.35 + 0.4 * noise(i * 2.9, 7, 1);
  strip('page' + i, i < 3 ? 'spine' : 'chest', 'page', [[m * 0.02, y, z], [m * (0.02 + long * 0.35), y + long * 0.3 * up, z - long * 0.45], [m * (0.02 + long * 0.8), y + long * 0.75 * up, z - long * 0.8]], [0.12 * m, 1, 0.25], 0.115 + 0.02 * up, { out: ({ p, wear }) => V.mix(V.mix(C.paper, C.paperDark, clamp(0.3 + 0.6 * wear + 0.4 * spots(p, 25))), C.ink, 0.75 * smooth(0.1, 0.35, Math.sin(p[1] * 720)) * smooth(-0.2, 0.1, noise(p[0] * 130, Math.floor(p[1] * 115), p[2] * 130))), lining: C.paperDark, material: 'paper', nu: 26, nt: 12, thick: 0.003, tear: 0.35, seed: 70 + i, curl: 0.12 });
}

// ---- All together ----
const next = { hips: [0, 1.2, -0.005], spine: 'chest', chest: [0, 1.74, -0.02], neck: 'head', head: [0, 2.18, 0], jaw: [0, 1.925, 0.09], thigh: 'shin', shin: 'foot', foot: 'toe', toe: [0.115, 0.02, 0.19] };
for (const A of arms) { Object.assign(next, { [A.prefix + 'arm']: A.prefix + 'fore', [A.prefix + 'fore']: A.prefix + 'hand', [A.prefix + 'hand']: A.hand(0.085, 0) }); A.fingers.forEach((f, i) => Object.assign(next, { [`${A.prefix}f${i}a`]: `${A.prefix}f${i}b`, [`${A.prefix}f${i}b`]: f[4] })); }
export const name = 'geist', head = [];
export const looks = { skin: [0.6, 0, 'skin', 1, 4, 'skin'], cloth: [0.95, 0, 'weave', 0.6, 7, 'weave'], hair: [0.6, 0], horn: [0.22, 0], tooth: [0.35, 0], iron: [0.7, 0.8, 'steel', 0.6, 8, 'steel'], paper: [0.92, 0], black: [1, 0], glow: [1, 0], eye: [1, 0] };
export const shine = { glow: [[1, 0.2, 0.02], 2.2], eye: [[0.75, 0.92, 1], 5] };
export const { joints, measure, make } = figure({ bones, parts, chains, sheets, next, room: [[-0.8, -0.02, -0.45], [0.8, 2.58, 0.35]] });
