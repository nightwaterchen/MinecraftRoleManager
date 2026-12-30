// 地形图纸 C 方案。固定世界光源，图纸切层不改变原有遮挡。
const TerrainLight = (() => {
  'use strict';
  const { blocks, biomes } = TerrainPalette;
  const clamp = t => Math.min(1, Math.max(0, t));
  const linear = new Float32Array(256).map((_, i) => i <= 10 ? i / 3294.6 : ((i / 255 + .055) / 1.055) ** 2.4);
  const encoded = new Uint8Array(4096).map((_, i) => Math.round(255 * (i / 4095 <= .0031308 ?
    i / 4095 * 12.92 : 1.055 * (i / 4095) ** (1 / 2.4) - .055)));
  const gamma = x => encoded[Math.floor(clamp(x) * 4095)];
  const rgb = n => [n >> 16, (n >> 8) & 255, n & 255];
  const plains = biomes['minecraft:plains'];
  // Common Bedrock aliases and blocks without their own model texture.
  const aliases = new Map(Object.entries({
    grass: 'grass_block', tallgrass: 'short_grass', grass_path: 'dirt_path', planks: 'oak_planks',
    log: 'oak_log', log2: 'acacia_log', leaves: 'oak_leaves', leaves2: 'acacia_leaves',
    flowing_water: 'water', stonebrick: 'stone_bricks', wooden_slab: 'oak_slab', wool: 'white_wool',
  }));

  function material(id, fallback) {
    const key = String(id).toLowerCase(), name = key.slice(key.indexOf(':') + 1);
    const n = aliases.get(name) || name;
    const colors = blocks[key] ?? blocks['minecraft:' + n] ?? fallback;
    const [top, side] = Array.isArray(colors) ? colors : [colors, colors];
    let tint = -1;
    if (/^(grass_block|short_grass|tall_grass|fern|large_fern|sugar_cane)$/.test(n)) tint = 0;
    if (/^((oak|dark_oak|jungle|acacia|mangrove)_leaves|vine)$/.test(n)) tint = 1;
    if (/^(water|bubble_column)$/.test(n)) tint = 2;
    const fixed = n === 'spruce_leaves' ? 0x619961 : n === 'birch_leaves' ? 0x80a755 : 0;
    const glow = /^(wall_torch|torch|lantern|paper_lantern|glowstone|sea_lantern|shroomlight)$/.test(n);
    return { top: rgb(top), side: rgb(side), tint, fixed, glow };
  }

  // Blend a 9 × 9 footprint using the overlap of each 4 × 4 biome cell.
  function biomeColor(grid, x, y, z, tint) {
    if (!grid) return rgb(plains[tint]);
    const { origin, size, palette, cells } = grid;
    const j = (y >> 2) - origin.y;
    const sum = [0, 0, 0];
    let count = 0;
    for (let qx = (x - 4) >> 2; qx <= (x + 4) >> 2; qx++) {
      const wx = Math.min(qx * 4 + 4, x + 5) - Math.max(qx * 4, x - 4);
      for (let qz = (z - 4) >> 2; qz <= (z + 4) >> 2; qz++) {
        const weight = wx * (Math.min(qz * 4 + 4, z + 5) - Math.max(qz * 4, z - 4));
        const index = ((qx - origin.x) * size.y + j) * size.z + qz - origin.z;
        const biome = palette[cells[index]];
        if (!biome) continue;
        const color = (biomes[biome] || plains)[tint];
        sum[0] += weight * (color >> 16);
        sum[1] += weight * ((color >> 8) & 255);
        sum[2] += weight * (color & 255);
        count += weight;
      }
    }
    return count ? sum.map(c => Math.round(c / count)) : rgb(plains[tint]);
  }

  // Order must match quad()'s projected vertices: top, positive U, positive V.
  const corners = [
    [[-1, 0, -1], [1, 0, -1], [1, 0, 1], [-1, 0, 1]],
    [[0, -1, -1], [0, 1, -1], [0, 1, 1], [0, -1, 1]],
    [[-1, -1, 0], [1, -1, 0], [1, 1, 0], [-1, 1, 0]],
  ];
  // The free camera can see the west and north faces as well.
  corners.push(corners[1], corners[2]);
  const normals = [[0, 1, 0], [1, 0, 0], [0, 0, 1], [-1, 0, 0], [0, 0, -1]];
  const skyRays = [[0, 0], [.55, .55], [-.55, .55], [.55, -.55], [-.55, -.55], [1.35, 0], [-1.35, 0], [0, 1.35], [0, -1.35]];
  const ambient = [.74, .86, 1.18], sunlight = [1.14, 1, .8];

  function forView(V, opaque) {
    const { VX, VZ, SY, vk, ids, rot, data: D } = V;
    const [lx, lz] = [[-.51, .74], [-.74, -.51], [.51, -.74], [.74, .51]][rot];
    const scale = 1 / (Math.hypot(lx, lz) * Math.tan(38 * Math.PI / 180));
    const sx = lx * scale, sz = lz * scale;
    const solid = (x, y, z) => x >= 0 && y >= 0 && z >= 0 && x < VX && y < SY && z < VZ ?
      opaque[vk[(x * SY + y) * VZ + z]] : 0;

    // Walk the voxel boundaries of a ray in direction (dx, 1, dz).
    function occluded(x, y, z, dx, dz, limit) {
      let i = Math.floor(x), j = Math.floor(y), k = Math.floor(z);
      const ax = dx > 0 ? 1 : -1, az = dz > 0 ? 1 : -1;
      const strideX = 1 / Math.abs(dx), strideZ = 1 / Math.abs(dz);
      let tx = dx ? (i + (dx > 0 ? 1 : 0) - x) / dx : Infinity;
      let tz = dz ? (k + (dz > 0 ? 1 : 0) - z) / dz : Infinity, ty = j + 1 - y;
      while (i >= 0 && k >= 0 && i < VX && k < VZ && j < SY && j < limit) {
        if (opaque[vk[(i * SY + j) * VZ + k]]) return true;
        const next = Math.min(tx, ty, tz);
        if (tx <= next) { tx += strideX; i += ax; }
        if (tz <= next) { tz += strideZ; k += az; }
        if (ty <= next) { ty++; j++; }
      }
      return false;
    }

    // Cache lit faces for repeated slices and container toggles, only for this rotation.
    const cache = new Map();
    return (u, y, v, idx, face) => {
      const key = idx * 5 + face;
      const cached = cache.get(key);
      if (cached) return cached;
      const mat = D.materials[ids[idx]] || D.materials[0];
      const base = face ? mat.side : mat.top;
      let tint = mat.fixed ? rgb(mat.fixed) : null;
      if (mat.tint >= 0) {
        const x = [u, v, VX - 1 - u, VZ - 1 - v][rot] + D.origin.x;
        const z = [v, VX - 1 - u, VZ - 1 - v, u][rot] + D.origin.z;
        tint = biomeColor(D.biomes, x, y + D.origin.y, z, mat.tint);
      }
      const color = base.map((c, i) => tint ? linear[gamma(linear[c] * linear[tint[i]])] : linear[c]);
      const [nx, ny, nz] = normals[face];
      const ix = u+nx, iy = y+ny, iz = v+nz;
      const lamp = V.lamps && ix >= 0 && ix < VX && iy < SY && iz >= 0 && iz < VZ ?
        .8 * (V.lamps[(ix*SY+iy)*VZ+iz]/15) ** 2 : 0;
      const direct = Math.max(0, nx * sx + ny + nz * sz);
      const height = (y + D.origin.y + (face ? .5 : 1) - 64) / 64;
      const factor = (face ? .82 : 1) * (1 + .22 * Math.max(-1, Math.min(1, height)));
      const shades = new Uint8Array(12);
      for (let i = 0; i < 4; i++) {
        const [a, b, c] = corners[face][i];
        const x = u + nx, h = y + ny, z = v + nz;
        const left = nx ? solid(x, h + b, z) : solid(x + a, h, z);
        const right = nz ? solid(x, h + b, z) : solid(x, h, z + c);
        const diagonal = solid(x + a, h + b, z + c);
        const ao = left && right ? .6 : 1 - .13 * (left + right + diagonal);
        const X = u + .5 + nx * .502 + a * .35;
        const Y = y + .5 + ny * .502 + b * .35;
        const Z = v + .5 + nz * .502 + c * .35;
        let open = 0;
        for (const [dx, dz] of skyRays) if (!occluded(X, Y, Z, dx, dz, y + 9)) open++;
        const sky = open / skyRays.length;
        const aoLight = 1 - 1.5 * (1 - ao);
        const diffuse = .34 * aoLight * (1 - .85 * (1 - (.15 + .85 * sky)));
        const sun = direct && !occluded(X, Y, Z, sx, sz, SY) ? direct * .62 * aoLight : 0;
        const raw = color.map((q, k) => q * factor * Math.max(mat.glow ? 1.06 : 0,
          diffuse * ambient[k] + (sun + lamp*aoLight) * sunlight[k]));
        const luma = .2126 * raw[0] + .7152 * raw[1] + .0722 * raw[2];
        for (let k = 0; k < 3; k++) shades[3 * i + k] = gamma((luma + 1.35 * (raw[k] - luma)) * 1.16);
      }
      if (cache.size < 65536) cache.set(key, shades);
      return shades;
    };
  }
  return { material, forView };
})();
