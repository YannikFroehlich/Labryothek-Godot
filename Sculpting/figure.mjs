// What every figure shares: bones that carry the parts, loose cloth and hair, baking the moves.
import { clamp, mix, V, Q, cone, bounds, skin, simplify, sheet } from './sculpt.mjs';

const DETAIL = +(process.env.DETAIL ?? 1); // larger = coarser and quicker

/** bones [name, parent, joint], parts {name, material, paint, res, shape, joints}, chains and sheets of cloth, next = where a bone points to. */
export function figure({ bones, parts, chains, sheets, next, room }) {
  const joints = new Map(bones.map(([n, , at]) => [n, at]));
  for (const c of chains) c.points.slice(0, -1).forEach((p, i) => { bones.push([c.name + '_' + i, i ? c.name + '_' + (i - 1) : c.anchor, p]); joints.set(c.name + '_' + i, p); });
  const reach = new Map(bones.filter(b => next[b[0].replace(/[LR]$/, '')] || next[b[0]]).map(([n]) => { const s = /[LR]$/.test(n) ? n.slice(-1) : '', e = next[s ? n.slice(0, -1) : n]; return [n, cone(joints.get(n), typeof e === 'string' ? joints.get(e + s) ?? joints.get(e) : s === 'R' ? [-e[0], e[1], e[2]] : e, 0)]; }));
  const index = new Map(bones.map(([n], i) => [n, i]));
  function weights(list) { list = list.filter(w => w[1] > 0.01).sort((a, b) => b[1] - a[1]).slice(0, 4); const sum = list.reduce((s, w) => s + w[1], 0); return list.map(([n, w]) => [index.get(n), w / sum]); }

  const skinAt = (p, list) => list.length === 1 ? [[index.get(list[0]), 1]] : weights(list.map(j => [j, 1 / (1e-6 + Math.max(0, reach.get(j)(...p)) ** 5)]).map(([j, w], _, all) => [j, w / Math.max(...all.map(a => a[1]))]));

  /** Work for one thread: first the size of a part, then its skin. */
  const measure = i => bounds(parts[i].shape, ...(room ?? []));
  let sized = false;
  const near = (x, y, z) => { let d = 0.3; for (const p of parts) { const [lo, hi] = p.bounds; if (x > lo[0] && y > lo[1] && z > lo[2] && x < hi[0] && y < hi[1] && z < hi[2]) d = Math.min(d, p.shape(x, y, z)); } return d; };
  const shade = (p, n) => { let ao = 0; for (const h of [0.006, 0.014, 0.03, 0.055]) { const q = V.add(p, n, h); ao += clamp(near(...q) / h); } return ao / 4; };
  function make(i, sizes) {
    if (!sized) { parts.forEach((p, k) => p.bounds = sizes[k]); sized = true; }
    if (i < parts.length) {
      const part = parts[i], f = part.shape, h = 0.005, m = simplify(f, skin(f, part.res * DETAIL, part.bounds), part.error ?? 0.0011);
      m.material = part.material; m.name = part.name;
      m.colors = m.points.map((p, i) => {
        const [x, y, z] = p, wear = clamp((f(x + h, y, z) + f(x - h, y, z) + f(x, y + h, z) + f(x, y - h, z) + f(x, y, z + h) + f(x, y, z - h)) / h * 0.45 - 0.12);
        const ao = shade(p, m.normals[i]), dark = part.material === 'glow' ? 1 : mix(0.16, 1, ao);
        return part.paint({ p, wear, ao }).map((c, k) => k < 3 ? c * dark : c); // a fourth number is passed on as it is
      });
      m.skin = m.points.map(p => skinAt(p, part.joints));
      return m;
    }
    const s = sheets[i - parts.length], m = sheet(s.at, s.nu, s.nt, s.thick); m.material = s.material ?? 'cloth'; m.name = s.name ?? s.wind[0];
    m.colors = m.points.map((p, i) => { const ao = shade(p, m.normals[i]), [u, t] = m.uv[i], c = m.back[i] ? s.lining : t > 0.955 && s.hem ? s.hem : s.out({ p, u, t, wear: 0.25 * t + 0.5 * clampSmooth(Math.min(u, 1 - u)), ao }); return c.map(v => v * mix(0.3, 1, ao)); });
    if (s.joints) { const w = skinAt(s.root, s.joints); m.skin = m.points.map(() => w); return m; } // stiff, goes along with what it sits on
    m.skin = m.uv.map(([u, t]) => {
      const a = clamp(s.across(u), 0, s.wind.length - 1), i = Math.min(Math.floor(a), Math.max(0, s.wind.length - 2)), out = [], along = t * s.segments - 0.5;
      const k = clamp(Math.floor(along), 0, s.segments - 1), f = clamp(along - k), k2 = Math.min(k + 1, s.segments - 1);
      for (const [n, w] of s.wind.length > 1 ? [[s.wind[i], 1 - (a - i)], [s.wind[i + 1], a - i]] : [[s.wind[0], 1]]) out.push([`${n}_${k}`, w * (1 - f)], [`${n}_${k2}`, w * f]);
      return weights(out);
    });
    return m;
  }
  return { joints, measure, make };
}
const clampSmooth = v => { const t = clamp((v - 0.04) / (0 - 0.04)); return t * t * (3 - 2 * t); };

// How loose things hang: wind from the side and above, headwind, air standing still, how much speed they keep, pull back to rest, flutter, stiffness at the root
const KINDS = {
  skirt: { side: 0.3, up: 0.35, back: 1.5, still: 0, keep: 0.95, stiff: 0.02, flutter: 0, root: 0 },
  scarf: { side: 1, up: 1.1, back: 5.2, still: 0.3, keep: 0.975, stiff: 0.004, flutter: 0.9, root: 0.35 },
  rag: { side: 1.2, up: 0.8, back: 2.6, still: 0, keep: 0.965, stiff: 0.008, flutter: 0.5, root: 0 },
  hair: { side: 0.5, up: 0.6, back: 2.4, still: 0, keep: 0.96, stiff: 0.012, flutter: 0.35, root: 0.25 },
  page: { side: 2.5, up: 10, back: 2, still: 0, keep: 0.93, stiff: 0.05, flutter: 0.7, root: 0.5 }, // hardly weighs anything
};

export function rig({ bones, joints, chains }) {
  const J = n => joints.get(n), parentOf = new Map(bones.map(([n, p]) => [n, p]));
  /** An empty body with its hips in place; place(bone, world turn) puts a bone onto its parent. */
  function body(hips) {
    const R = new Map([['hips', Q.euler(...hips.rot)]]), P = new Map([['hips', V.add(J('hips'), [hips.x, hips.y, hips.z])]]);
    return { R, P, place(n, world) { const p = parentOf.get(n); R.set(n, world); P.set(n, V.add(P.get(p), Q.rot(R.get(p), V.sub(J(n), J(p))))); }, bend(n, ...euler) { this.place(n, Q.mul(R.get(parentOf.get(n)), Q.euler(...euler))); } };
  }
  /** Leg: the foot is where it has to be, the knee follows. */
  function leg({ R, P, place }, s, foot) {
    const side = s === 'L' ? 1 : -1, hip = V.add(P.get('hips'), Q.rot(R.get('hips'), V.sub(J('thigh' + s), J('hips')))), turn = Q.axis([0, 1, 0], side * (foot.yaw ?? 0.1)), rock = Q.mul(turn, Q.axis([1, 0, 0], foot.pitch));
    const rest = J('foot' + s), pivot = foot.pitch > 0 ? [J('toe' + s)[0], 0.0, J('toe' + s)[2]] : [rest[0], 0, -0.075];
    let goal = V.add(V.add([side * (foot.x ?? 0), foot.y, foot.z], pivot), Q.rot(rock, V.sub(rest, pivot)));
    goal = V.add(goal, V.add(Q.rot(turn, V.sub(pivot, rest)), V.sub(pivot, rest), -1)); // turned about the ankle
    const A = V.len(V.sub(J('shin' + s), J('thigh' + s))), B = V.len(V.sub(rest, J('shin' + s))), to = V.sub(goal, hip), D = clamp(V.len(to), 0.15, A + B - 0.0015), dir = V.norm(to);
    const pole = Q.rot(Q.mul(turn, Q.axis([0, 1, 0], side * 0.1)), [0, 0, 1]), out = V.norm(V.add(pole, dir, -V.dot(pole, dir))), c = clamp((A * A + D * D - B * B) / (2 * A * D), -1, 1), thigh = V.add(V.add([0, 0, 0], dir, c), out, Math.sqrt(1 - c * c));
    const knee = V.add(hip, thigh, A), ankle = V.add(hip, dir, D), shin = V.norm(V.sub(ankle, knee));
    place('thigh' + s, Q.aim(V.sub(J('shin' + s), J('thigh' + s)), [0, 0, 1], thigh, out)); place('shin' + s, Q.aim(V.sub(rest, J('shin' + s)), [0, 0, 1], shin, out));
    place('foot' + s, rock); place('toe' + s, Q.mul(turn, Q.axis([1, 0, 0], foot.pitch > 0 ? foot.pitch * (foot.y > 0.02 ? 0.75 : 0.12) : foot.pitch)));
  }
  /** Loose chains as weights on strings: gravity, headwind; walls = {kind: [[from, to, radius, radius]]} push them away. */
  function cloth(state, { R, P }, walls, dt, speed, time) {
    for (const c of chains) {
      const rot = R.get(c.anchor), rest = c.points.map(p => V.add(P.get(c.anchor), Q.rot(rot, V.sub(p, J(c.anchor))))), k = KINDS[c.kind];
      let s = state.get(c.name); if (!s) state.set(c.name, s = { now: rest.map(p => [...p]), old: rest.map(p => [...p]) });
      const wind = [0.25 * Math.sin(time * 2.1 + c.points[0][0] * 9) * k.side, speed * k.up, -speed * k.back - k.still];
      if (c.kind === 'page') wind[1] = 9.8; // floats
      for (let i = 1; i < s.now.length; i++) {
        const p = s.now[i], v = V.sub(p, s.old[i]); s.old[i] = [...p];
        const flutter = k.flutter * speed * Math.sin(time * 9.52 * 2 - i * 1.3 + c.points[0][0] * 20);
        s.now[i] = V.add(V.add(V.add(p, v, k.keep), [wind[0] + flutter, -9.8 + wind[1], wind[2]], dt * dt), V.sub(rest[i], p), k.stiff);
      }
      s.now[0] = rest[0]; if (k.root) s.now[1] = V.mix(s.now[1], rest[1], k.root);
      for (let n = 0; n < 6; n++) for (let i = 1; i < s.now.length; i++) {
        for (const [a, b, r1, r2] of walls[c.kind] ?? []) {
          const d = V.sub(b, a), h = clamp(V.dot(V.sub(s.now[i], a), d) / V.dot(d, d)), q = V.add(a, d, h), off = V.sub(s.now[i], q), l = V.len(off), r = mix(r1, r2, h);
          if (l < r) s.now[i] = V.add(q, V.norm(off), r);
        }
        s.now[i][1] = Math.max(s.now[i][1], 0.025);
        const d = V.sub(s.now[i], s.now[i - 1]), l = V.len(V.sub(c.points[i], c.points[i - 1]));
        s.now[i] = V.add(s.now[i - 1], V.norm(d), l);
      }
      for (let i = 0; i < s.now.length - 1; i++) R.set(c.name + '_' + i, Q.norm(Q.mul(Q.arc(Q.rot(rot, V.sub(c.points[i + 1], c.points[i])), V.sub(s.now[i + 1], s.now[i])), rot)));
    }
  }
  /** All clips {time, speed, pose(t)} as local turns per bone, 30 pictures a second. */
  function bake(clips, solve, walls) {
    return Object.entries(clips).map(([name, clip]) => {
      const frames = Math.round(clip.time * 30), sub = 6, state = new Map(), rounds = Math.max(2, Math.ceil(5 / clip.time)), times = [], hips = [], turns = new Map(bones.map(([n]) => [n, []]));
      let low = 9;
      for (let round = 0; round < rounds; round++) for (let f = 0; f < frames; f++) {
        let body; for (let k = sub - 1; k >= 0; k--) { const t = (((f - k / sub) / frames + 1) % 1) * clip.time; body = solve(clip.pose(t)); cloth(state, body, walls(body), clip.time / frames / sub, clip.speed, t + round * clip.time); }
        if (round < rounds - 1) continue;
        times.push(f * clip.time / frames); hips.push(...body.P.get('hips'));
        for (const [n, p] of bones) turns.get(n).push(...(p ? Q.mul(Q.inv(body.R.get(p)), body.R.get(n)) : body.R.get(n)));
        for (const s of ['L', 'R']) low = Math.min(low, V.add(body.P.get('foot' + s), Q.rot(body.R.get('foot' + s), V.sub([J('toe' + s)[0], 0, J('toe' + s)[2]], J('foot' + s))))[1]);
      }
      times.push(clip.time); hips.push(...hips.slice(0, 3)); // closes the loop
      let jump = 0, what = '';
      for (const [n, q] of turns) { const a = q.slice(-4), b = q.slice(0, 4); const by = 2 * Math.acos(Math.min(1, Math.abs(a.reduce((s, v, i) => s + v * b[i], 0)))); if (by > jump) [jump, what] = [by, n]; q.push(...b); for (let i = 4; i < q.length; i += 4) if (q[i] * q[i - 4] + q[i + 1] * q[i - 3] + q[i + 2] * q[i - 2] + q[i + 3] * q[i - 1] < 0) for (let c = 0; c < 4; c++) q[i + c] *= -1; }
      console.log(`${name}: ${clip.time} s, lowest toe ${low.toFixed(3)} m, largest turn over the loop ${(jump * 57.3).toFixed(0)} deg (${what})`);
      return { name, times, hips, turns };
    });
  }
  return { J, body, leg, bake };
}
