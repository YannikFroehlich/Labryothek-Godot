// The torch in the player's hand. Its grip is at the origin's height 0.16, it burns at 0.56; put next to the figure by the game.
import { clamp, mix, smooth, smax, noise, V } from './sculpt.mjs';
import { figure } from './figure.mjs';

export const bones = [['stick', null, [0, 0, 0]]], parts = [], chains = [], sheets = [];
const hex = h => [1, 3, 5].map(i => { const v = parseInt(h.slice(i, i + 2), 16) / 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; });
const put = (name, material, res, shape, paint) => parts.push({ name, material, res, shape, paint, joints: ['stick'], error: 0.0006 });
const burnt = y => smooth(0.38, 0.55, y), wood = hex('#5a3a20'), pale = hex('#8f6a42'), cloth = hex('#6d5a3f'), coal = hex('#0b0806'), iron = hex('#4b4643'), worn = hex('#8c8178'), cord = hex('#a08258');
const radius = (x, y, z) => { const a = Math.atan2(x, z); return Math.hypot(x, z) - 0.0165 - 0.004 * smooth(0.1, 0.5, y) - 0.0022 * noise(3 * Math.sin(a), y * 9, 3 * Math.cos(a)) + 0.0014 * smooth(0.6, 0.95, 1 - Math.abs(noise(9 * Math.sin(a), y * 7, 9 * Math.cos(a)))); };
put('stick', 'wood', 0.0024, (x, y, z) => smax(radius(x, y, z), Math.abs(y - 0.23) - 0.25, 0.006), ({ p, wear, ao }) => V.mix(V.mix(wood, pale, clamp(0.4 * wear + 0.35 * noise(p[0] * 150, p[1] * 9, p[2] * 150) + 0.2)), coal, burnt(p[1])));
// Rags soaked in pitch, wound round and round
const wound = (x, y, z) => { const a = Math.atan2(x, z) / (Math.PI * 2), turn = ((y / 0.021 + a) % 1 + 1) % 1, v = (y - 0.475) / 0.08; return Math.hypot(x, z) - 0.03 - 0.012 * Math.sqrt(Math.max(0, 1 - v * v)) - 0.0045 * Math.sin(Math.PI * turn) - 0.003 * noise(x * 90, y * 90, z * 90); };
put('rags', 'cloth', 0.0024, (x, y, z) => smax(wound(x, y, z), Math.abs(y - 0.475) - 0.078, 0.016), ({ p, wear }) => V.mix(V.mix(cloth, pale, 0.5 * clamp(wear)), coal, clamp(burnt(p[1]) + 0.3 * noise(p[0] * 60, p[1] * 60, p[2] * 60))));
put('iron', 'metal', 0.002, (x, y, z) => { const band = h => smax(Math.abs(radius(x, y, z) - 0.0035) - 0.0028, Math.abs(y - h) - 0.009, 0.002), a = ((Math.atan2(x, z) / (Math.PI / 2) % 1) + 1.5) % 1 - 0.5, cage = Math.hypot(a * 0.045, Math.hypot(x, z) - 0.048 + 0.022 * smooth(0.42, 0.38, y)) - 0.0034; return Math.min(band(0.375), band(0.018), Math.max(cage, 0.37 - y, y - 0.56)); }, ({ p, wear }) => V.mix(V.mix(iron, worn, clamp(wear)), coal, 0.7 * burnt(p[1])));
put('cord', 'cloth', 0.002, (x, y, z) => { const a = Math.atan2(x, z) / (Math.PI * 2), turn = ((y / 0.0085 + a) % 1 + 1) % 1; return smax(radius(x, y, z) - 0.0045 * Math.sqrt(Math.max(0, 1 - (2 * turn - 1) ** 2)), Math.abs(y - 0.165) - 0.062, 0.002); }, ({ ao, wear }) => V.mix(cord.map(v => v * 0.45), cord, clamp(0.4 * ao + wear)));
export const name = 'fackel', head = [], looks = { wood: [0.8, 0], cloth: [0.95, 0, 'weave', 0.5, 14], metal: [0.5, 0.7] };
export const { joints, measure, make } = figure({ bones, parts, chains, sheets, next: {}, room: [[-0.08, -0.05, -0.08], [0.08, 0.6, 0.08]] });
