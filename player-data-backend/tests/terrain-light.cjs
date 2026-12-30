// 运行 node tests/terrain-light.cjs，无需游戏、浏览器或额外依赖。
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = ['terrain-palette.js', 'terrain-light.js'].map(f => fs.readFileSync(path.join(__dirname, '..', 'frontend', f), 'utf8'));
const light = vm.runInNewContext(source.join('\n') + '\nTerrainLight');
const opaque = new Uint8Array(256);
opaque[1] = 1;
const idx = (x, y, z) => (x * 4 + y) * 7 + z;
const center = idx(3, 0, 3);
function scene(name, roof, rot = 0, biomes = null) {
  const vk = new Uint8Array(196);
  vk[center] = 1;
  if (roof) for (let x = 0; x < 7; x++) for (let z = 0; z < 7; z++) vk[idx(x, 2, z)] = 1;
  const data = { origin: { x: -7, y: 63, z: -7 }, materials: [light.material(name, 0x806040)], biomes };
  return light.forView({ VX: 7, SY: 4, VZ: 7, rot, data, vk, ids: new Uint16Array(vk.length) }, opaque);
}
const top = sample => Array.from(sample(3, 0, 3, center, 0));

// 同一顶面有无遮挡的 RGB，取自已确认的 C 方案独立实验。
for (const [block, lit, shaded] of [
  ['quark:shingles', [161, 87, 48], [44, 23, 17]],
  ['minecraft:stone_bricks', [129, 125, 124], [32, 37, 46]],
  ['minecraft:dark_oak_planks', [76, 42, 0], [16, 6, 1]],
]) {
  assert.deepEqual(top(scene(block, false)), Array(4).fill(lit).flat());
  assert.deepEqual(top(scene(block, true)), Array(4).fill(shaded).flat());
}
const side = (rot, face) => Array.from(scene('minecraft:stone_bricks', false, rot)(3, 0, 3, center, face));
assert.deepEqual(side(0, 1), side(1, 2));
assert.deepEqual(side(0, 2), side(3, 1));
assert.notDeepEqual(side(0, 1), side(0, 2));

const grid = { origin: { x: -2, y: 15, z: -2 }, size: { x: 3, y: 1, z: 3 },
  palette: ['', 'minecraft:plains', 'biomesoplenty:pasture'], cells: new Uint16Array(9) };
const grass = () => top(scene('minecraft:grass_block', false, 0, grid));
const fallback = top(scene('minecraft:grass_block', false));
assert.deepEqual(grass(), fallback);
grid.cells.fill(1);
assert.deepEqual(grass(), fallback);
grid.cells[4] = 2;
const blended = grass();
grid.cells.fill(2);
assert.ok(fallback[0] < blended[0] && blended[0] < grass()[0]);
assert.ok(top(scene('example:unknown', false)).every(v => v > 0));
console.log('通过：材质受光与遮挡、旋转光源、群系混色与缺省色');
