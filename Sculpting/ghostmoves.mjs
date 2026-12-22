// How the ghost moves. Hands are given a place to be, elbows follow; the small pair (b) belongs over its eyes.
import { clamp, mix, smooth, V, Q, noise } from './sculpt.mjs';
import * as ghost from './ghost.mjs';
import { rig } from './figure.mjs';
import { step, still, blend } from './moves.mjs';

const { J, body, leg, bake: bakeAll } = rig(ghost), TAU = Math.PI * 2, sin = Math.sin, cos = Math.cos, wave = p => sin(p * TAU);

// A hand: in = what `at` is measured from (hang = shoulder, front = chest, both upright; chest; head), at = wrist, elbow = where the elbow points,
// point = fingers, palm = where the palm looks, curl, spread. Written for the left one, the right one is its mirror.
const cover = (open = 0) => ({ in: 'head', at: [0.085 + 0.1 * open, -0.015 - 0.1 * open, 0.17 + 0.06 * open], elbow: [0.8, -1, 0.1], point: [-0.42 + 0.7 * open, 1, -0.12 + 0.25 * open], palm: [-0.25, -0.1, -1], curl: 0.1 + 0.25 * open, spread: 0.12 });
const claws = { in: 'chest', at: [0.36, 0.14, 0.24], elbow: [0.8, -0.8, -0.3], point: [0.25, 0.75, 0.6], palm: [-0.2, -0.5, 1], curl: 0.55, spread: 0.3 };
const hang = (out = 0.16, ahead = 0.06, long = 0.84) => ({ in: 'hang', at: [out, -long, ahead], elbow: [0.7, 0, -1], point: [0.05, -1, 0.12], palm: [-1, 0, 0.25], curl: 0.35, spread: 0.08 });
const jitter = (t, time, pace, seed) => { const n = Math.round(time * pace), at = i => noise(((i % n) + n) % n * 1.37 + 0.5, seed, 0.5), x = t / time * n, i = Math.floor(x); return mix(at(i), at(i + 1), smooth(0, 1, x - i)); }; // loops

const stand = (t, time) => {
  const b = wave(t / 3), look = smooth(1.2, 1.32, t) * (1 - smooth(3.6, 4.4, t));
  return { hips: { x: 0.02 * wave(t / 6), y: -0.05, z: -0.03, rot: [0.1, 0, 0.03 * wave(t / 6)] }, spine: [0.16 + 0.015 * b, 0, -0.03], chest: [0.24 - 0.03 * b, 0.04, 0.02], neck: [0.02, 0, 0.05 + 0.1 * look], head: [-0.38, 0.05, 0.1 + 0.38 * look], jaw: 0.1 + 0.05 * b + 0.22 * look,
    arms: [{ ...hang(), curl: 0.35 + 0.12 * wave(t / 2) }, { ...hang(0.17, 0.1), curl: 0.35 + 0.12 * wave(t / 2 + 0.4) }], small: [0, 0.3].map(o => ({ ...claws, at: [0.24, -0.02 + 0.012 * wave(t / 3 + o), 0.27], point: [-0.35, 0.9, 0.35], palm: [-0.5, -0.3, 0.6], curl: 0.55 + 0.2 * wave(t / 1.5 + o) })), feet: [still(0.05, 0.02, 0.2), still(-0.06, 0.02, 0.3)] };
};
export const clips = {
  Dastehen: { time: 6, speed: 0, pose: t => stand(t, 6) },
  Umherstreifen: { time: 2.4, speed: 0.6, pose(t) {
    const p = t / 2.4, s = wave(p + 0.25), g = { stride: 0.21, stand: 0.64, lift: 0.05, strike: 0.05, push: 0.55 }, twitch = smooth(1.5, 1.56, t) * (1 - smooth(1.8, 2.2, t));
    return { hips: { x: 0.035 * wave(p), y: -0.085 - 0.02 * cos(p * 2 * TAU), z: -0.04, rot: [0.14, -0.1 * s, 0.07 * wave(p)] }, spine: [0.2, 0.05 * s, -0.05 * wave(p)], chest: [0.3, 0.08 * s, -0.04 * wave(p)], neck: [0.05, 0, 0.08], head: [-0.2, -0.05 * s - 0.25 * twitch, 0.16 + 0.05 * wave(p) + 0.3 * twitch], jaw: 0.06 + 0.12 * twitch,
      arms: [1, -1].map(k => ({ ...hang(0.13, 0.08 - 0.16 * k * s, 0.85), curl: 0.3 + 0.1 * k * s })), small: [cover(), cover()], feet: [step(p, g), { ...step(p + 0.46, { ...g, lift: 0.02, stride: 0.17 }), yaw: 0.35 }] };
  } },
  // As fast as it goes in the game: long, falling steps
  Schreiten: { time: 1, speed: 1.72, pose(t) {
    const s = wave(t + 0.25), g = { stride: 0.5, stand: 0.58, lift: 0.1, strike: -0.15, push: 0.85 }, x = clips.Umherstreifen.pose(t * 2.4);
    return { ...x, hips: { x: 0.04 * wave(t), y: -0.17 - 0.035 * cos(t * 2 * TAU - 0.4), z: -0.02, rot: [0.24, -0.16 * s, 0.09 * wave(t)] }, neck: [0.02, 0, 0.08], head: [-0.26, -0.05 * s, 0.2 + 0.08 * wave(t)], jaw: 0.1 + 0.04 * wave(2 * t),
      arms: [1, -1].map(k => ({ ...hang(0.15, 0.1 - 0.26 * k * s, 0.83), curl: 0.35 + 0.15 * k * s })), feet: [step(t, g), { ...step(t + 0.48, g), yaw: 0.2 }] };
  } },
  Lauschen: { time: 5, speed: 0, pose(t) {
    // The head snaps round in jerks; then one hand lets an eye look out
    const snap = (at, back) => smooth(at, at + 0.07, t) * (1 - smooth(back, back + 0.07, t)), l = snap(0.6, 1.5), r = snap(1.5, 4.4), more = snap(2.0, 4.4), peek = smooth(2.5, 3.1, t) * (1 - smooth(4.0, 4.3, t)), b = wave(t / 2.5);
    return { hips: { x: 0, y: -0.09, z: -0.05, rot: [0.16, 0.1 * l - 0.12 * r, 0] }, spine: [0.2 + 0.01 * b, 0.05 * l - 0.08 * r, 0], chest: [0.28, 0.1 * l - 0.14 * r, 0.05 * r], neck: [0.02, 0.22 * l - 0.2 * r, 0.1 * l - 0.16 * more], head: [-0.24, 0.45 * l - 0.3 * r - 0.12 * more, 0.3 * l - 0.28 * r - 0.3 * more], jaw: 0.05 + 0.25 * peek,
      arms: [{ ...hang(0.2, 0.12, 0.78), curl: 0.6, spread: 0.2 }, { ...hang(0.2, 0.12, 0.78), curl: 0.6, spread: 0.2 }], small: [cover(peek), cover()], feet: [still(0.07, 0.02, 0.2), still(-0.08, 0.03, 0.35)] };
  } },
  Entdeckt: { time: 3.4, speed: 0, pose(t) {
    const tear = smooth(0.45, 0.62, t) * (1 - smooth(2.75, 3.25, t)), full = smooth(0.55, 0.85, t) * (1 - smooth(2.5, 2.95, t)), shake = k => 0.055 * full * jitter(t, 3.4, 16, k), base = clips.Umherstreifen.pose(0);
    base.feet = [still(0.1, 0.05, 0.25), still(-0.12, 0.05, 0.35)];
    const mad = { hips: { x: 0, y: -0.06, z: 0.02, rot: [-0.06, 0, 0] }, spine: [-0.1 + shake(1), shake(2), 0], chest: [-0.16 + shake(3), shake(4), shake(5)], neck: [0.12, shake(6), 0], head: [0.12 + 2 * shake(7), 3 * shake(8), 3 * shake(9)], jaw: 0.95 + 1.5 * shake(10),
      arms: [1, 2].map(k => ({ in: 'chest', at: [0.6 + shake(k), 0.5 + shake(k + 20), 0.24], elbow: [0.5, -1, -0.4], point: [0.35, 0.85, 0.45], palm: [-0.35, -0.3, 1], curl: 0.5 + 3 * shake(k + 30), spread: 0.34 })), small: [1, 2].map(k => ({ ...claws, at: [0.33 + shake(k + 40), 0.3, 0.27], curl: 0.6 + 3 * shake(k + 50) })), feet: base.feet };
    return between(base, mad, tear);
  } },
  Jagen: { time: 0.7, speed: 3.4, pose(t) {
    const p = t / 0.7, s = wave(p + 0.28), g = { stride: 0.44, stand: 0.38, lift: 0.3, strike: 0.1, push: 1.0 }, grab = k => { const q = 0.5 + 0.5 * wave(p + (k > 0 ? 0.05 : 0.55)); return { in: 'front', at: [0.2 - 0.03 * q, 0.02 + 0.34 * q, 0.62 + 0.3 * q], elbow: [1, -0.5, -0.2], point: [-0.1, 0.25 - 0.5 * q, 1], palm: [-0.2, -1, 0.1], curl: 0.25 + 0.75 * (1 - q), spread: 0.3 }; };
    return { hips: { x: 0.03 * wave(p), y: -0.17 - 0.045 * cos((p - 0.16) * 2 * TAU), z: -0.05, rot: [0.46, -0.2 * s, 0.09 * wave(p)] }, spine: [0.22, 0.12 * s, -0.05 * wave(p)], chest: [0.2, 0.2 * s, -0.04 * wave(p)], neck: [-0.34, -0.06 * s, 0], head: [-0.56, -0.06 * s, 0.12 + 0.14 * wave(p + 0.1)], jaw: 0.6 + 0.16 * wave(p * 2),
      arms: [grab(1), grab(-1)], small: [0, 0.5].map(o => ({ in: 'front', at: [0.15, 0.1 + 0.05 * wave(p * 2 + o), 0.5], elbow: [1, -0.8, 0], point: [-0.1, 0.2, 1], palm: [-0.3, -0.8, 0.4], curl: 0.5 + 0.35 * wave(p * 2 + o), spread: 0.25 })), feet: [step(p, g), step(p + 0.5, g)] };
  } },
  Suchen: { time: 5.2, speed: 0, pose(t) {
    // Close to the floor, feeling its way, the face sweeps to and fro
    const p = t / 5.2, sweep = wave(p), snap = jitter(t, 5.2, 1.6, 3), pat = k => { const q = wave(2 * p + (k > 0 ? 0 : 0.5)), up = Math.max(0, wave(2 * p + (k > 0 ? 0.25 : 0.75))); return { in: 'floor', at: [0.3 + 0.06 * q, 0.13 + 0.12 * up, 0.42 + 0.14 * q], elbow: [1, 0.7, -0.4], point: [0.1, -0.32 - 0.3 * up, 1], palm: [0, -1, -0.2], curl: 0.15 + 0.5 * up, spread: 0.34 }; };
    return { hips: { x: 0.05 * sweep, y: -0.5, z: -0.2, rot: [0.75, 0.12 * sweep, 0] }, spine: [0.3, 0.08 * sweep, 0], chest: [0.22, 0.14 * sweep, 0.06 * sweep], neck: [-0.45, 0.25 * sweep, 0], head: [-0.62 + 0.06 * snap, 0.42 * sweep, 0.35 * snap], jaw: 0.24 + 0.1 * wave(4 * p),
      arms: [pat(1), pat(-1)], small: [cover(0.25 + 0.25 * sweep), cover(0.25 - 0.25 * sweep)], feet: [still(0.12, 0.09, 0.45, 0.5), still(-0.14, 0.09, 0.5, 0.75)] };
  } },
  Packen: { time: 2.2, speed: 0, pose(t) {
    // Stands there far too calm, then everything is right in front of you
    const go = smooth(0.7, 0.84, t) * (1 - smooth(1.7, 2.15, t)), shut = smooth(0.84, 0.95, t), base = stand(0, 6), shake = k => 0.07 * go * jitter(t, 2.2, 18, k);
    const mad = { hips: { x: 0, y: -0.2, z: 0.3, rot: [0.5, 0, 0] }, spine: [0.2 + shake(1), 0, shake(2)], chest: [0.12, shake(3), shake(4)], neck: [-0.35, 0, 0], head: [-0.42 + 2 * shake(5), 2 * shake(6), 0.2 + 4 * shake(7)], jaw: 1.05 + 2 * shake(8),
      arms: [1, 2].map(k => ({ in: 'front', at: [0.27 - 0.1 * shut, 0.36 + shake(k + 10), 0.98], elbow: [1, -0.3, 0], point: [-0.35, 0.15, 1], palm: [-1, -0.15, -0.2], curl: 0.2 + 0.7 * shut, spread: 0.32 })), small: [1, 2].map(k => ({ in: 'front', at: [0.2 - 0.05 * shut, 0.1 + shake(k + 20), 0.6], elbow: [1, -0.6, 0], point: [-0.25, 0.35, 1], palm: [-1, 0, 0], curl: 0.2 + 0.7 * shut, spread: 0.3 })), feet: [still(0.42, 0.03, 0.1), still(-0.12, 0.05, 0.3, 0.7)] };
    return between(base, mad, go);
  } },
};
const between = (a, b, t) => { const { arms, small, ...x } = a, { arms: arms2, small: small2, ...y } = b; return { ...blend(x, y, t), arms: arms.map((h, i) => hand(h, arms2[i], t)), small: small.map((h, i) => hand(h, small2[i], t)) }; };
/** From one hand to another, also when they are measured from different things. */
function hand(a, b, t) { return t <= 0 ? a : t >= 1 ? b : { from: a, to: b, t }; }

const shoulder = (s, p) => J(p + 'arm' + s);
function solve(pose) {
  const b = body(pose.hips), { R, P } = b, place = (n, w) => b.place(n, w);
  for (const n of ['spine', 'chest', 'neck', 'head']) b.bend(n, ...pose[n]);
  b.bend('jaw', pose.jaw);
  for (const [i, s] of ['L', 'R'].entries()) {
    const m = i ? -1 : 1, flip = v => [m * v[0], v[1], v[2]];
    for (const [A, h] of [[ghost.arms[0], pose.arms[i]], [ghost.arms[1], pose.small[i]]]) {
      const p = A.prefix, from = V.add(P.get('chest'), Q.rot(R.get('chest'), V.sub(shoulder(s, p), J('chest'))));
      const world = h => { // everything in the room
        if (h.from) { const x = world(h.from), y = world(h.to); return Object.fromEntries(Object.keys(x).map(k => [k, Array.isArray(x[k]) ? V.mix(x[k], y[k], h.t) : mix(x[k], y[k], h.t)])); }
        const turn = h.in === 'chest' || h.in === 'head' ? R.get(h.in) : Q.id, o = h.in === 'hang' ? from : h.in === 'floor' ? [0, 0, 0] : P.get(h.in === 'front' ? 'chest' : h.in), r = v => Q.rot(turn, flip(v));
        return { at: V.add(o, r(h.at)), elbow: r(h.elbow), point: V.norm(r(h.point)), palm: V.norm(r(h.palm)), curl: h.curl, spread: h.spread };
      };
      const w = world(h), S = shoulder(s, p), E = J(p + 'fore' + s), W = J(p + 'hand' + s), a = V.len(V.sub(E, S)), c = V.len(V.sub(W, E)), to = V.sub(w.at, from), D = clamp(V.len(to), 0.12, a + c - 0.002), dir = V.norm(to), out = V.norm(V.add(w.elbow, dir, -V.dot(w.elbow, dir)));
      const k = clamp((a * a + D * D - c * c) / (2 * a * D), -1, 1), up = V.add(V.add([0, 0, 0], dir, k), out, Math.sqrt(1 - k * k)), elbow = V.add(from, up, a), low = V.norm(V.sub(V.add(from, dir, D), elbow));
      place(p + 'arm' + s, Q.aim(V.sub(E, S), [0, 0, -1], up, out)); place(p + 'fore' + s, Q.aim(V.sub(W, E), [0, 0, -1], low, out));
      const along = flip(A.along), palm = flip(A.palm), bend = V.cross(along, palm), wrist = Q.aim(along, palm, w.point, w.palm); place(p + 'hand' + s, wrist);
      for (let f = 0; f < 5; f++) {
        const thumb = f === 4, apart = Q.axis(palm, m * (thumb ? 0.5 : 1.5 - f) * w.spread * (thumb ? 1 : 0.55)), curl = w.curl * (thumb ? 0.5 : 1 + 0.08 * f), first = Q.mul(wrist, Q.mul(apart, Q.axis(bend, curl * 0.85)));
        place(`${p}f${f}a${s}`, first); place(`${p}f${f}b${s}`, Q.mul(first, Q.axis(bend, curl * 1.15)));
      }
    }
    leg(b, s, pose.feet[i]);
  }
  return b;
}
function walls({ R, P }) {
  const legs = [], arms = [], trunk = [[P.get('hips'), P.get('spine'), 0.14, 0.11], [P.get('spine'), P.get('chest'), 0.11, 0.15], [P.get('chest'), P.get('neck'), 0.185, 0.12]], at = (n, v) => V.add(P.get(n), Q.rot(R.get(n), v));
  for (const s of ['L', 'R']) { legs.push([P.get('thigh' + s), P.get('shin' + s), 0.085, 0.062], [P.get('shin' + s), P.get('foot' + s), 0.06, 0.05]); arms.push([P.get('arm' + s), P.get('fore' + s), 0.07, 0.05]); }
  const skull = [at('head', [0, 0.155, -0.02]), at('head', [0, 0.1, 0.0]), 0.1, 0.09];
  return { skirt: [...legs, trunk[0]], hair: [skull, ...trunk, ...arms] };
}
export const bake = () => bakeAll(clips, solve, walls);
