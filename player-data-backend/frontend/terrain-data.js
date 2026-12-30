// The standalone blueprint and the interactive map share palette, biome and voxel indexing.
const TerrainData = (() => {
  'use strict';
  // ---------- block classes ----------
  const K_AIR = 0, K_SOIL = 1, K_STONE = 2, K_LIGHT = 3, K_WOOD = 4, K_GLASS = 5, K_LEAVES = 6, K_PLANT = 7, K_WATER = 8, K_LAVA = 9, K_UNKNOWN = 255;
  const SOLID = new Uint8Array(256); SOLID[K_SOIL] = SOLID[K_STONE] = SOLID[K_LIGHT] = SOLID[K_WOOD] = 1;
  const OPAQUE = SOLID.slice(); OPAQUE[K_LEAVES] = 1;
  const AIR_NAMES = new Set(['air', 'cave_air', 'void_air', 'structure_void', 'light', 'light_block', 'barrier']);
  const has = (s, words) => words.some(w => s.includes(w));
  // the sketch's keyword lists, plus a few generic words so modded plants and small decorations stay dots
  const PLANT_WORDS = ['short_grass', 'tall_grass', 'fern', 'flower', 'tulip', 'poppy', 'dandelion', 'orchid', 'allium', 'bluet', 'daisy',
    'sapling', 'wheat', 'carrots', 'potatoes', 'beetroots', 'bush', 'vine', 'torch', 'seagrass', 'kelp', 'sugar_cane', 'mushroom', 'lily',
    'grass', 'sprout', 'shrub', 'cabbage', 'crop', 'berries', 'rose', 'lilac', 'peony', 'petals', 'blossom', 'fungus', 'roots', 'lichen',
    'dripleaf', 'pickle', 'propagule', 'azalea', 'carnation', 'lavender', 'iris', 'hibiscus', 'marigold', 'anemone', 'cattail', 'reed',
    'clover', 'weed', 'branch', 'pumpkin_stem', 'melon_stem', 'wild_', 'carpet', 'button', 'pressure_plate', 'rail', 'redstone_wire',
    'lever', 'tripwire', 'sign', 'banner', 'candle', 'cobweb', 'ladder', 'coral'];
  const PLANT_NOT = ['block', 'planks', 'slab', 'stairs', 'mosaic', 'log', 'fence', 'door', 'wood', 'path', 'mushroom_stem', 'mangrove_roots'];
  const WOOD_WORDS = ['log', 'planks', 'wood', 'fence', 'door', 'stairs_wood', 'barrel', 'chest', 'crafting', 'bookshelf', 'hay',
    'hyphae', 'crimson_stem', 'warped_stem', 'table', 'lectern', 'loom', 'composter', 'beehive', 'bee_nest', 'cabinet', 'crate', 'scaffolding', 'bamboo'];
  const WOOD_NOT = ['stone', 'brick', 'iron', 'copper', 'gold'];
  const STONE_WORDS = ['stone', 'ore', 'deepslate', 'cobble', 'andesite', 'diorite', 'granite', 'tuff', 'gravel', 'brick', 'calcite',
    'basalt', 'netherrack', 'nylium', 'obsidian', 'terracotta', 'concrete', 'prismarine', 'purpur', 'quartz', 'bedrock', 'magma',
    'amethyst', 'coral', 'furnace', 'smoker', 'anvil', 'cauldron', 'hopper', 'dispenser', 'dropper', 'observer', 'piston', 'iron',
    'gold_block', 'diamond', 'emerald', 'netherite', 'copper', 'lodestone', 'marble', 'rock'];
  const LIGHT_WORDS = ['sand', 'snow', 'ice', 'clay'];
  function kindOf(name) {
    const n = String(name || '').toLowerCase();
    const c = n.indexOf(':');
    const ns = c >= 0 ? n.slice(0, c) : 'minecraft', s = c >= 0 ? n.slice(c + 1) : n;
    if (!s || (ns === 'minecraft' && AIR_NAMES.has(s))) return K_AIR;
    if (s.includes('cauldron')) return K_STONE;
    if (s.includes('leaves')) return K_LEAVES;
    if (has(s, PLANT_WORDS) && !has(s, PLANT_NOT)) return K_PLANT;
    if (s.includes('water') || s.includes('bubble_column')) return K_WATER;
    if (s.includes('lava')) return K_LAVA;
    if (has(s, WOOD_WORDS) && !has(s, WOOD_NOT)) return K_WOOD;
    if (has(s, STONE_WORDS)) return K_STONE;
    if (has(s, LIGHT_WORDS)) return K_LIGHT;
    if (s.includes('glass')) return K_GLASS;
    return K_SOIL;
  }
  const CONTAINER_WORDS = ['chest', 'barrel', 'shulker', 'hopper', 'furnace', 'smoker', 'dispenser', 'dropper', 'brewing', 'crafter',
    'crate', 'cabinet', 'drawer', 'basket', 'bin', 'storage', 'backpack', 'safe', 'locker', 'pot', 'shelf', 'lectern', 'jukebox', 'campfire'];
  const isContainer = e => (Number(e.items) || 0) > 0 || has(String(e.id || '').toLowerCase(), CONTAINER_WORDS);

  // Representative colors for unlisted blocks, indexed by K_*.
  const FALLBACK = [0x9a9693, 0x936c4a, 0x808080, 0xdbcd9d, 0xa08052, 0xb6dce3, 0x538345, 0x81a347, 0x4983d6, 0xee7924];
  const DIMENSIONS = { overworld: '主世界', the_nether: '下界', nether: '下界', the_end: '末地', end: '末地' };
  function dimShort(id) {
    const s = String(id || ''); const k = s.startsWith('minecraft:') ? s.slice(10) : s;
    return DIMENSIONS[k] || s;
  }

  // ---------- data ----------
  function decodeCells(b64, count) {
    const bin = atob(b64);
    if (bin.length !== count * 2) throw new Error(`方块数据长度不符（应为 ${count * 2} 字节，实际 ${bin.length}）`);
    const out = new Uint16Array(count);
    for (let i = 0, j = 0; i < count; i++, j += 2) out[i] = bin.charCodeAt(j) | (bin.charCodeAt(j + 1) << 8);
    return out;
  }
  function parse(result) {
    const need = ['size', 'palette', 'cells', 'origin'];
    const miss = need.filter(k => result[k] == null);
    if (miss.length) throw new Error('数据缺少字段：' + miss.join('、'));
    const SX = result.size.x | 0, SY = result.size.y | 0, SZ = result.size.z | 0;
    if (SX <= 0 || SY <= 0 || SZ <= 0) throw new Error('选区尺寸不对');
    if (SX * SY * SZ > 64 * 64 * 4096) throw new Error('选区太大，无法显示');
    const count = SX * SY * SZ;
    const cells = decodeCells(String(result.cells), count);
    if (!Array.isArray(result.palette) || result.palette.length === 0) throw new Error('数据缺少方块调色板');
    const palKind = Uint8Array.from(result.palette, kindOf);
    palKind[0] = K_AIR;
    const kinds = new Uint8Array(count);
    let nonAir = 0, unknown = 0;
    for (let i = 0; i < count; i++) {
      const v = cells[i];
      const k = v === 65535 ? K_UNKNOWN : v < palKind.length ? palKind[v] : K_SOIL;
      kinds[i] = k;
      if (k === K_UNKNOWN) unknown++; else if (k !== K_AIR) nonAir++;
    }
    const materials = result.palette.map((id, i) => TerrainLight.material(id, FALLBACK[palKind[i]]));
    let biomes = null;
    if (result.biomes) {
      const { origin, size, palette, cells: packed } = result.biomes;
      biomes = { origin, size, palette, cells: decodeCells(packed, size.x * size.y * size.z) };
    }
    const entities = (Array.isArray(result.blockEntities) ? result.blockEntities : [])
      .filter(e => e && isContainer(e) && e.x >= 0 && e.y >= 0 && e.z >= 0 && e.x < SX && e.y < SY && e.z < SZ);
    const o = result.origin, c = result.center || { x: o.x + (SX >> 1), y: o.y, z: o.z + (SZ >> 1) };
    return {
      SX, SY, SZ, kinds, nonAir, unknown, cells, materials, biomes, entities,
      origin: { x: o.x | 0, y: o.y | 0, z: o.z | 0 }, size: { x: SX, y: SY, z: SZ }, center: { x: c.x | 0, y: c.y | 0, z: c.z | 0 },
      dimension: String(result.dimension || 'minecraft:overworld'), world: result.world || {},
      unsaved: Math.max(0, result.unsavedChunks | 0),
    };
  }

  function blockStyle(name) {
    const kind = kindOf(name);
    return { ...TerrainLight.material(name, FALLBACK[kind]), kind, opaque:OPAQUE[kind], plant:kind===K_PLANT,
      container:isContainer({id:name}), solid:SOLID[kind] };
  }
  return { parse, blockStyle, dimShort, SOLID, OPAQUE, K_AIR, K_UNKNOWN, K_PLANT, K_WATER, K_LAVA, K_LEAVES };
})();
