// How the figure moves: poses over time, legs by inverse kinematics, loose cloth by a small simulation.
import { clamp, mix, smooth, V, Q } from './sculpt.mjs';
import * as hero from './hero.mjs';
import { rig } from './figure.mjs';

const { J, body, leg, bake: bakeAll } = rig(hero), TAU = Math.PI * 2, sin = Math.sin, cos = Math.cos, wave = p => sin(p * TAU);

/** Foot over the cycle: on the floor for `stand` of it, then swung forward. z = ahead, pitch > 0 = heel up. */
export function step(phase, { stride, stand, lift, strike, push }) {
  const p = ((phase % 1) + 1) % 1;
  if (p < stand) { const t = p / stand; return { z: mix(stride, -stride, t), y: 0, pitch: strike * (1 - smooth(0, 0.22, t)) + push * smooth(0.55, 1, t) ** 1.5 }; }
  const t = (p - stand) / (1 - stand);
  return { z: mix(-stride, stride, smooth(0, 1, t) * 0.75 + 0.25 * t), y: lift * sin(Math.PI * t ** 0.85), pitch: mix(push, strike, smooth(0, 0.85, t)) + push * 0.35 * sin(Math.PI * clamp(t * 1.8)) };
}
export const still = (z = 0, x = 0, yaw = 0, pitch = 0) => ({ z, y: 0, pitch, x, yaw });

// Every pose: hips {x, y, z, rot}, spine/chest/neck/head turns, arms [swing, out, elbow, inwards], feet, fist
const relaxed = (t, s) => ({ swing: 0.04 + 0.02 * wave(t / 3), out: 0.17, elbow: 0.3 + 0.02 * wave(t / 3 + 0.2), inward: 0.25, fist: 0.25 });
export const clips = {
  Stehen: { time: 6, speed: 0, pose(t) {
    const b = wave(t / 3), look = smooth(0.8, 1.6, t) * (1 - smooth(2.6, 3.4, t)) - smooth(3.4, 4.1, t) * (1 - smooth(5, 5.8, t)), w = wave(t / 6);
    return { hips: { x: 0.018 * w, y: -0.012 + 0.002 * b, z: 0, rot: [0, 0.05 * look, -0.025 * w] }, spine: [0.015 - 0.01 * b, 0.06 * look, 0.03 * w], chest: [0.02 - 0.022 * b, 0.1 * look, 0.01 * w], neck: [0.02, 0.15 * look, 0], head: [0.04 + 0.01 * b, 0.36 * look, 0.05 * look], arms: [relaxed(t), relaxed(t + 0.4)], feet: [still(0.03, 0.02, 0.2), still(-0.03, 0.02, 0.24)] };
  } },
  Gehen: { time: 1.08, speed: 1.35, pose(t) {
    const p = t / 1.08, g = { stride: 0.3, stand: 0.6, lift: 0.06, strike: -0.38, push: 0.62 }, s = wave(p + 0.25), arm = k => ({ swing: 0.03 - 0.42 * k, out: 0.15, elbow: 0.34 - 0.2 * k, inward: 0.25, fist: 0.35 });
    return { hips: { x: 0.02 * wave(p - 0.02), y: -0.028 - 0.018 * cos(p * 2 * TAU - 0.4), z: 0, rot: [0.03, -0.11 * s, 0.045 * wave(p)] }, spine: [0.04, 0.07 * s, -0.03 * wave(p)], chest: [0.03, 0.16 * s, -0.02 * wave(p)], neck: [-0.02, -0.06 * s, 0], head: [0.01 + 0.012 * cos(p * 2 * TAU), -0.06 * s, 0], arms: [arm(s), arm(-s)], feet: [step(p, g), step(p + 0.5, g)] };
  } },
  Rennen: { time: 0.66, speed: 3.6, pose(t) {
    const p = t / 0.66, g = { stride: 0.36, stand: 0.36, lift: 0.27, strike: -0.12, push: 1.0 }, s = wave(p + 0.3), arm = k => ({ swing: 0.0 - 0.85 * k, out: 0.2, elbow: 1.55 - 0.3 * k, inward: 0.42, fist: 1 });
    return { hips: { x: 0.012 * wave(p), y: -0.055 - 0.035 * cos((p - 0.17) * 2 * TAU), z: 0, rot: [0.17, -0.16 * s, 0.05 * wave(p)] }, spine: [0.1, 0.12 * s, -0.03 * wave(p)], chest: [0.08, 0.24 * s, -0.02 * wave(p)], neck: [-0.12, -0.1 * s, 0], head: [-0.14, -0.1 * s, 0], arms: [arm(s), arm(-s)], feet: [step(p, g), step(p + 0.5, g)] };
  } },
  Ducken: { time: 4.4, speed: 0, pose(t) {
    const c = smooth(0.4, 1.05, t) * (1 - smooth(3.1, 3.9, t)), look = smooth(1.3, 1.8, t) * (1 - smooth(1.9, 2.4, t)) - smooth(2.2, 2.6, t) * (1 - smooth(2.8, 3.2, t));
    return blend(clips.Stehen.pose(0), crouched(t, look), c);
  } },
  Schleichen: { time: 1.7, speed: 0.65, pose(t) {
    const p = t / 1.7, g = { stride: 0.2, stand: 0.62, lift: 0.1, strike: 0.12, push: 0.6 }, s = wave(p + 0.25), base = crouched(0, 0);
    base.hips = { x: 0.03 * wave(p), y: -0.33 - 0.014 * cos(p * 2 * TAU), z: -0.07, rot: [0.28, -0.13 * s, 0.05 * wave(p)] };
    base.spine = [0.2, 0.06 * s, -0.03 * wave(p)]; base.chest = [0.17, 0.14 * s, -0.03 * wave(p)]; base.neck = [-0.2, -0.04 * s, 0]; base.head = [-0.28, -0.04 * s + 0.16 * wave(p), 0];
    base.arms = [1, -1].map(k => ({ swing: 0.6 - 0.22 * k * s, out: 0.32, elbow: 1.15 - 0.12 * k * s, inward: 0.35, fist: 0.15 }));
    base.feet = [step(p, g), step(p + 0.5, g)].map(f => ({ ...f, x: 0.03, yaw: 0.12 }));
    return base;
  } },
  Lehnen: { time: 5, speed: 0, pose(t) {
    const l = smooth(0.3, 1, t) * (1 - smooth(1.7, 2.4, t)) - smooth(2.7, 3.4, t) * (1 - smooth(4.1, 4.8, t)), a = Math.abs(l), base = clips.Stehen.pose(0);
    base.hips = { x: 0.1 * l, y: -0.03 - 0.045 * a, z: 0, rot: [0.02, 0, -0.1 * l] };
    base.spine = [0.05 * a, 0.03 * l, -0.24 * l]; base.chest = [0.04 * a, 0.05 * l, -0.24 * l]; base.neck = [0, 0.05 * l, 0.1 * l]; base.head = [0.03, 0.12 * l, 0.22 * l];
    base.arms = [1, -1].map(k => ({ ...relaxed(0), out: 0.17 + 0.32 * Math.max(0, -l * k) + 0.14 * a, elbow: 0.3 + 0.55 * a, swing: 0.04 + 0.22 * a }));
    base.feet = [still(0.03, 0.06, 0.2), still(-0.03, 0.06, 0.24)];
    return base;
  } },
};
function crouched(t, look) {
  const b = wave(t / 2.2);
  return { hips: { x: 0, y: -0.41 + 0.003 * b, z: -0.1, rot: [0.3, 0.1 * look, 0] }, spine: [0.22, 0.08 * look, 0], chest: [0.2 - 0.015 * b, 0.12 * look, 0], neck: [-0.22, 0.1 * look, 0], head: [-0.32, 0.38 * look, 0],
    arms: [{ swing: 0.72, out: 0.3, elbow: 1.2, inward: 0.5, fist: 0.2 }, { swing: 0.5, out: 0.34, elbow: 0.95, inward: 0.35, fist: 0.2 }], feet: [still(0.13, 0.035, 0.16), still(-0.17, 0.035, 0.22, 0.6)] };
}
export function blend(a, b, t) { if (typeof a === 'number') return mix(a, b ?? a, t); if (Array.isArray(a)) return a.map((v, i) => blend(v, b[i], t)); return Object.fromEntries(Object.keys({ ...a, ...b }).map(k => [k, blend(a[k] ?? 0, b[k] ?? 0, t)])); }

/** Pose to world rotations and positions of all bones (cloth: stiff on its anchor). */
function solve(pose) {
  const b = body(pose.hips), { R } = b, place = (n, world) => b.place(n, world);
  for (const n of ['spine', 'chest', 'neck', 'head']) b.bend(n, ...pose[n]);
  for (const [i, s] of ['L', 'R'].entries()) {
    const side = i ? -1 : 1, a = pose.arms[i], chest = R.get('chest');
    place('clav' + s, Q.mul(chest, Q.euler(0, side * 0.12 * -a.swing * 0.5, side * 0.04)));
    const forward = Q.axis([1, 0, 0], -a.swing), d0 = V.norm(V.sub(J('fore' + s), J('arm' + s))), e0 = V.norm(V.sub(J('hand' + s), J('fore' + s)));
    const u = Q.rot(forward, [side * sin(a.out), -cos(a.out), 0]); let f = Q.rot(forward, [-side * sin(a.inward), 0, cos(a.inward)]); f = V.norm(V.add(f, u, -V.dot(f, u)));
    const v = V.add(V.add([0, 0, 0], u, cos(a.elbow)), f, sin(a.elbow)), g = V.add(V.add([0, 0, 0], f, cos(a.elbow)), u, -sin(a.elbow));
    place('arm' + s, Q.mul(chest, Q.aim(d0, [0, 0, 1], u, f))); place('fore' + s, Q.mul(chest, Q.aim(e0, [0, 0, 1], v, g)));
    place('hand' + s, Q.mul(R.get('fore' + s), Q.axis([0, 0, 1], side * -0.08)));
    const across = V.norm(V.add([0, 0, 1], e0, -e0[2])), palm = V.cross(e0, across).map(v => v * side), thumb = V.norm(V.sub(J('f4b' + s), J('f4a' + s))), fold = V.norm(V.cross(thumb, V.add(palm, across, -0.7)));
    for (let f = 0; f < 5; f++) for (const [k, n] of ['a', 'b'].entries()) b.place(`f${f}${n}${s}`, Q.mul(R.get(k ? `f${f}a${s}` : 'hand' + s), f === 4 ? Q.axis(fold, a.fist * 0.45) : Q.axis(across, -side * a.fist * (k ? 1.1 : 0.8) * (1 + 0.07 * f))));
    leg(b, s, pose.feet[i]);
  }
  return b;
}
/** What pushes the cloth away: the legs and the back. */
function walls({ R, P }) {
  const limbs = [];
  for (const s of ['L', 'R']) limbs.push([P.get('thigh' + s), P.get('shin' + s), 0.112, 0.085], [P.get('shin' + s), P.get('foot' + s), 0.085, 0.07]);
  limbs.push([P.get('hips'), V.add(P.get('hips'), Q.rot(R.get('hips'), [0, -0.05, 0])), 0.135, 0.135]);
  return { skirt: limbs, scarf: [[P.get('spine'), P.get('chest'), 0.21, 0.235], [P.get('chest'), P.get('neck'), 0.235, 0.14], [P.get('hips'), P.get('spine'), 0.2, 0.21]] };
}
export const bake = () => bakeAll(clips, solve, walls);
