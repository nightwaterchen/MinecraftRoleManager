/* 地形图纸 — draws the `house-blocks` result as a Create-style isometric blueprint.
   Natural material lighting on the original blueprint frame. No libraries, no build step.
   API: window.TerrainView = { load(result), message(text), status(text, ms), onConfirm, onBack }. Dev: ?data=<url of {ok,result}>. */
(() => {
  'use strict';

  // ---------- window geometry, in GUI pixels (drawn at 1x, shown at 3x) ----------
  const S = 3, GW = 270, GH = 236, TITLE = 14, FOOT = 26, FY = GH - FOOT, CW = GW + 8;
  const WIN_W = CW * S, WIN_H = GH * S;                 // 834 × 708 CSS px
  const AREA = { x: 78, y: 50, w: 660, h: 576 };        // terrain viewport (CSS px, window coords)
  const TRACK = { x0: GW - 18, x1: GW - 10, y0: TITLE + 10, y1: GH - FOOT - 12 };
  const HANDLE_H = 8, HANDLE_MIN = TRACK.y0 - 1, HANDLE_MAX = TRACK.y1 - HANDLE_H + 2;
  const SLIDER_TOP = HANDLE_MIN;                        // GUI y of the slider hit area's top edge
  const BTN = { rotate: [6, TITLE + 8], slice: [6, TITLE + 28], mark: [6, TITLE + 48], back: [6, TITLE + 68], confirm: [GW - 26, FY + 5] };

  // 16×16 button glyphs (pixel lists from the sketch)
  const range = (a, b) => { const r = []; for (let i = a; i <= b; i++) r.push(i); return r; };
  const GLYPH = {
    rotate: [[5, 4], [6, 4], [7, 4], [8, 4], [9, 4], [4, 5], [10, 5], [4, 6], [4, 7], [4, 8], [10, 8], [10, 9], [5, 10], [6, 10], [7, 10], [8, 10], [9, 10], [9, 3], [9, 6], [10, 4], [11, 4]],
    slice: [4, 7, 10].flatMap(y => range(4, 11).map(x => [x, y])),
    mark: [[7, 3], [8, 3], [6, 4], [9, 4], [5, 5], [10, 5], [4, 6], [11, 6]]
      .concat(range(4, 11).map(x => [x, 6]), range(7, 11).map(y => [5, y]), range(7, 11).map(y => [10, y]),
        range(5, 10).map(x => [x, 11]), [[7, 9], [8, 9], [7, 10], [8, 10]]),
    confirm: [[4, 8], [5, 9], [6, 10], [7, 9], [8, 8], [9, 7], [10, 6], [11, 5], [5, 8], [6, 9], [7, 8], [8, 7], [9, 6], [10, 5]],
    back: [[6, 4], [5, 5], [4, 6], [5, 7], [6, 8]].concat(range(5, 11).map(x => [x, 6]), range(7, 10).map(y => [11, y]), range(8, 11).map(x => [x, 10])),
  };

  const { parse, dimShort, SOLID, OPAQUE, K_AIR, K_UNKNOWN, K_PLANT, K_WATER, K_LAVA, K_LEAVES } = TerrainData;
  const CUT = [[100, 120, 172], [65, 82, 133], [81, 101, 152]];
  const HATCH = [208, 216, 245, 150], STEP_LINE = [240, 244, 255], YELLOW = [255, 230, 52];

  // ---------- DOM ----------
  const win = document.getElementById('terrain-view');
  const chromeCv = win.querySelector('.tv-chrome'), terrCv = win.querySelector('.tv-terrain'), textCv = win.querySelector('.tv-text');
  const chromeCtx = chromeCv.getContext('2d'), terrCtx = terrCv.getContext('2d'), textCtx = textCv.getContext('2d');
  const slider = win.querySelector('.tv-slider'), live = win.querySelector('.tv-sr');
  const buttons = {}; win.querySelectorAll('.tv-btn').forEach(b => { buttons[b.dataset.act] = b; });

  const state = {
    data: null, message: '未载入地形', rot: 0, sliceOn: false, slice: 0, sliceSaved: -1, mark: true,
    status: '', statusTimer: 0, hover: '', pressed: '', dragging: false, confirming: false,
  };
  let view = null;                       // per-rotation copy of the grid
  let overlay = { labels: null, north: false }; // where terrain-dependent text goes, set by drawTerrain
  let dpr = 1;

  // view space: u/v are the rotated x/z; the camera always looks at the +u, +y, +v faces
  function buildView(D, rot) {
    const { SX, SY, SZ, kinds } = D;
    const VX = rot & 1 ? SZ : SX, VZ = rot & 1 ? SX : SZ;
    const vk = new Uint8Array(VX * SY * VZ), unk = new Uint8Array(VX * VZ);
    const ids = new Uint16Array(vk.length);
    let unkCols = 0;
    for (let u = 0; u < VX; u++) for (let v = 0; v < VZ; v++) {
      let x, z;
      if (rot === 0) { x = u; z = v; } else if (rot === 1) { x = v; z = VX - 1 - u; } else if (rot === 2) { x = VX - 1 - u; z = VZ - 1 - v; } else { x = VZ - 1 - v; z = u; }
      const wb = x * SY * SZ + z, vb = u * SY * VZ + v;
      for (let y = 0; y < SY; y++) {
        vk[vb + y * VZ] = kinds[wb + y * SZ];
        ids[vb + y * VZ] = D.cells[wb + y * SZ];
      }
      if (vk[vb] === K_UNKNOWN) { unk[u * VZ + v] = 1; unkCols++; }
    }
    const ents = new Set();
    for (const e of D.entities) {
      let u, v;
      if (rot === 0) { u = e.x; v = e.z; } else if (rot === 1) { v = e.x; u = VX - 1 - e.z; } else if (rot === 2) { u = VX - 1 - e.x; v = VZ - 1 - e.z; } else { v = VZ - 1 - e.x; u = e.z; }
      ents.add((u * SY + e.y) * VZ + v);
    }
    const V = { rot, VX, VZ, SY, vk, ids, unk, unkCols, ents, data: D };
    V.light = TerrainLight.forView(V, OPAQUE);
    return V;
  }

  // ---------- software rasteriser (aliased like the PIL sketch; straight-alpha RGBA) ----------
  let RW = 0, RH = 0, R8 = null, R32 = null, terrImg = null, HS = 5;
  const pack = (r, g, b, a = 255) => ((a << 24) | (b << 16) | (g << 8) | r) >>> 0;
  function blend(i, r, g, b, a) {
    const o = i << 2, da = R8[o + 3];
    if (da === 0 || a === 255) { R8[o] = r; R8[o + 1] = g; R8[o + 2] = b; R8[o + 3] = a; return; }
    const sa = a / 255, k = (da / 255) * (1 - sa), oa = sa + k;
    R8[o] = (r * sa + R8[o] * k) / oa; R8[o + 1] = (g * sa + R8[o + 1] * k) / oa; R8[o + 2] = (b * sa + R8[o + 2] * k) / oa; R8[o + 3] = oa * 255;
  }
  function plot(x, y, r, g, b, a) {
    if (x < 0 || y < 0 || x >= RW || y >= RH) return;
    if (a === 255) R32[y * RW + x] = pack(r, g, b); else blend(y * RW + x, r, g, b, a);
  }
  // convex quad, pixel-centre sampling with a half-open rule so neighbouring faces never overlap or gap
  function quad(x0, y0, x1, y1, x2, y2, x3, y3, color, a, hatch) {
    const [r, g, b] = color;
    const ex = x1 - x0, ey = y1 - y0, fx = x3 - x0, fy = y3 - y0;
    const inv = 1 / (ex * fy - ey * fx);
    let ymin = y0, ymax = y0;
    if (y1 < ymin) ymin = y1; if (y1 > ymax) ymax = y1; if (y2 < ymin) ymin = y2; if (y2 > ymax) ymax = y2; if (y3 < ymin) ymin = y3; if (y3 > ymax) ymax = y3;
    let py = Math.ceil(ymin - 0.5); if (py < 0) py = 0;
    let pyEnd = Math.ceil(ymax - 0.5) - 1; if (pyEnd >= RH) pyEnd = RH - 1;
    const c32 = pack(r, g, b, a);
    let hr = 0, hg = 0, hb = 0, h32 = 0;
    if (hatch) {
      const ha = HATCH[3] / 255;
      hr = Math.round(r + (HATCH[0] - r) * ha); hg = Math.round(g + (HATCH[1] - g) * ha); hb = Math.round(b + (HATCH[2] - b) * ha); h32 = pack(hr, hg, hb, a);
    }
    for (; py <= pyEnd; py++) {
      const yc = py + 0.5;
      let xl = 1e9, xr = -1e9, x;
      if ((y0 <= yc) !== (y1 <= yc)) { x = x0 + (yc - y0) * (x1 - x0) / (y1 - y0); if (x < xl) xl = x; if (x > xr) xr = x; }
      if ((y1 <= yc) !== (y2 <= yc)) { x = x1 + (yc - y1) * (x2 - x1) / (y2 - y1); if (x < xl) xl = x; if (x > xr) xr = x; }
      if ((y2 <= yc) !== (y3 <= yc)) { x = x2 + (yc - y2) * (x3 - x2) / (y3 - y2); if (x < xl) xl = x; if (x > xr) xr = x; }
      if ((y3 <= yc) !== (y0 <= yc)) { x = x3 + (yc - y3) * (x0 - x3) / (y0 - y3); if (x < xl) xl = x; if (x > xr) xr = x; }
      if (xl >= xr) continue;
      let px = Math.ceil(xl - 0.5); if (px < 0) px = 0;
      let pxEnd = Math.ceil(xr - 0.5) - 1; if (pxEnd >= RW) pxEnd = RW - 1;
      let i = py * RW + px;
      if (color.length === 12) {
        // Match the four light samples, inset 15% from the block edges.
        for (; px <= pxEnd; px++, i++) {
          const x = px + .5 - x0, y = yc - y0;
          const u = Math.min(1, Math.max(0, ((x * fy - y * fx) * inv - .15) / .7));
          const v = Math.min(1, Math.max(0, ((y * ex - x * ey) * inv - .15) / .7));
          const wa = (1 - v) * (1 - u), wb = (1 - v) * u, wc = v * u, wd = v * (1 - u);
          const red = Math.round(wa * r + wb * color[3] + wc * color[6] + wd * color[9]);
          const green = Math.round(wa * g + wb * color[4] + wc * color[7] + wd * color[10]);
          const blue = Math.round(wa * b + wb * color[5] + wc * color[8] + wd * color[11]);
          if (a === 255) R32[i] = pack(red, green, blue); else blend(i, red, green, blue, a);
        }
      } else if (a === 255) {
        if (hatch) { for (; px <= pxEnd; px++, i++) R32[i] = (px + py) % HS === 0 ? h32 : c32; }
        else { for (; px <= pxEnd; px++, i++) R32[i] = c32; }
      } else {
        for (; px <= pxEnd; px++, i++) { if (hatch && (px + py) % HS === 0) blend(i, hr, hg, hb, a); else blend(i, r, g, b, a); }
      }
    }
  }
  function line(xa, ya, xb, yb, r, g, b, a, w, dash) {
    let x0 = Math.floor(xa), y0 = Math.floor(ya);
    const x1 = Math.floor(xb), y1 = Math.floor(yb);
    const dx = Math.abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Math.abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
    const steep = -dy > dx;
    let err = dx + dy, n = 0;
    for (;;) {
      if (!dash || (n % (dash * 2)) < dash) {
        plot(x0, y0, r, g, b, a);
        for (let k = 1; k < w; k++) { if (steep) plot(x0 + k, y0, r, g, b, a); else plot(x0, y0 + k, r, g, b, a); }
      }
      n++;
      if (x0 === x1 && y0 === y1) break;
      const e2 = 2 * err;
      if (e2 >= dy) { err += dy; x0 += sx; }
      if (e2 <= dx) { err += dx; y0 += sy; }
    }
  }

  // ---------- terrain ----------
  function drawTerrain() {
    const W = terrCv.width, H = terrCv.height;
    if (!terrImg || terrImg.width !== W || terrImg.height !== H) {
      terrImg = terrCtx.createImageData(W, H); R8 = terrImg.data; R32 = new Uint32Array(R8.buffer); RW = W; RH = H;
    } else R32.fill(0);
    overlay = { labels: null, north: false };
    const D = state.data;
    if (D && (D.nonAir > 0 || D.unknown > 0)) {
      if (!view || view.data !== D || view.rot !== state.rot) view = buildView(D, state.rot);
      rasterise(view, W, H);
    }
    terrCtx.putImageData(terrImg, 0, 0);
  }

  function rasterise(V, W, H) {
    const { VX, VZ, SY, vk, unk, ents, light } = V;
    const ymax = state.sliceOn ? state.slice : SY - 1;
    // scale: fit the whole box (plus dimension lines) in the viewport; integer half-width when possible
    const mx = 16 * dpr, mt = 6 * dpr, mb = 30 * dpr;
    const Afit = Math.min((W - 2 * mx) / (VX + VZ), (H - mt - mb) / ((VX + VZ) / 2 + SY));
    let A = Math.min(Afit, 14 * dpr);
    if (A >= 6) A = Math.floor(A / 2) * 2; else if (A >= 2) A = Math.floor(A);
    const A2 = A / 2;
    HS = Math.max(3, Math.round(A * 5 / 7));
    const TW = (VX + VZ) * A, TH = (VX + VZ) * A2 + SY * A;
    const offX = Math.round((W - TW) / 2), offY = Math.round(mt + (H - mt - mb - TH) / 2);
    const bx = offX + VZ * A, by = offY + SY * A;           // P(u,y,v) = (bx + (u-v)A, by + (u+v)A/2 - yA)
    const P = (u, y, v) => [bx + (u - v) * A, by + (u + v) * A2 - y * A];
    const stepA = A >= 6 ? 58 : 38;
    const sideLines = A >= 3, lw = A >= 12 ? 2 : 1, ow = Math.max(2, Math.round(A / 3.5));
    const dotR = A >= 10 ? 2 : A >= 5 ? 1 : 0;
    const SU = SY * VZ;
    const mark = state.mark && ents.size > 0;

    // unsaved columns: faint dashed footprint on the floor, drawn first so terrain in front covers it
    if (V.unkCols) {
      const dash = Math.max(2, Math.round(A / 2));
      for (let u = 0; u < VX; u++) for (let v = 0; v < VZ; v++) {
        if (!unk[u * VZ + v]) continue;
        const open = (uu, vv) => uu < 0 || vv < 0 || uu >= VX || vv >= VZ || !unk[uu * VZ + vv];
        const e = (a0, a1) => line(a0[0], a0[1], a1[0], a1[1], 240, 244, 255, 110, 1, dash);
        if (open(u - 1, v)) e(P(u, 0, v), P(u, 0, v + 1));
        if (open(u + 1, v)) e(P(u + 1, 0, v), P(u + 1, 0, v + 1));
        if (open(u, v - 1)) e(P(u, 0, v), P(u + 1, 0, v));
        if (open(u, v + 1)) e(P(u, 0, v + 1), P(u + 1, 0, v + 1));
      }
    }

    // back-to-front: diagonal planes u+y+v ascending, then y ascending (the sketch's sort key)
    const maxSum = (VX - 1) + ymax + (VZ - 1);
    for (let s = 0; s <= maxSum; s++) {
      const yFrom = Math.max(0, s - (VX - 1) - (VZ - 1)), yTo = Math.min(ymax, s);
      for (let y = yFrom; y <= yTo; y++) {
        const rem = s - y, u0 = Math.max(0, rem - (VZ - 1)), u1 = Math.min(VX - 1, rem);
        for (let u = u0; u <= u1; u++) {
          const v = rem - u, idx = (u * SY + y) * VZ + v, k = vk[idx];
          if (k === K_AIR || k === K_UNKNOWN) continue;
          const sx = bx + (u - v) * A, sy = by + (u + v) * A2 - y * A;
          if (k === K_PLANT) {
            const cx = Math.floor(sx), cy = Math.floor(sy + A2 - 0.15 * A);
            const [r, g, b] = light(u, y, v, idx, 0);
            for (let dy = -dotR; dy <= dotR; dy++) for (let dx = -dotR; dx <= dotR; dx++) if (Math.abs(dx) + Math.abs(dy) <= dotR) plot(cx + dx, cy + dy, r, g, b, 238);
          } else if (k === K_WATER || k === K_LAVA) {
            if (!(y < ymax && vk[idx + VZ] === k)) {
              const h = 0.88 * A;
              const xs = [sx, sx + A, sx, sx - A], ys = [sy - h, sy + A2 - h, sy + A - h, sy + A2 - h];
              if (k === K_WATER) quad(xs[0], ys[0], xs[1], ys[1], xs[2], ys[2], xs[3], ys[3], light(u, y, v, idx, 0), 198, false);
              else quad(xs[0], ys[0], xs[1], ys[1], xs[2], ys[2], xs[3], ys[3], [255, 150, 60], 190, false);
              for (let e = 0; e < 4; e++) line(xs[e], ys[e], xs[(e + 1) & 3], ys[(e + 1) & 3], 220, 245, 255, 70, 1, 0);
            }
          } else {
            const alpha = k === K_LEAVES ? 170 : 255;
            const aboveOrig = y + 1 < SY && SOLID[vk[idx + VZ]] === 1;
            const aboveVis = aboveOrig && y < ymax;
            const topOpen = !aboveVis;
            if (topOpen) {
              const cut = aboveOrig;           // only reachable through the slice: a section face
              const top = cut ? CUT[0] : light(u, y, v, idx, 0);
              quad(sx, sy - A, sx + A, sy - A2, sx, sy, sx - A, sy - A2, top, alpha, cut);
            }
            const nR = u + 1 < VX && SOLID[vk[idx + SU]] === 1;
            const buriedR = !nR && u === VX - 1 && aboveOrig;
            if (!nR) {
              const c = buriedR ? CUT[1] : light(u, y, v, idx, 1);
              quad(sx + A, sy + A2, sx + A, sy - A2, sx, sy, sx, sy + A, c, alpha, buriedR);
            }
            const nL = v + 1 < VZ && SOLID[vk[idx + 1]] === 1;
            const buriedL = !nL && v === VZ - 1 && aboveOrig;
            if (!nL) {
              const c = buriedL ? CUT[2] : light(u, y, v, idx, 2);
              quad(sx - A, sy + A2, sx, sy + A, sx, sy, sx - A, sy - A2, c, alpha, buriedL);
            }
            if (topOpen) {
              // bright line only where the neighbour's height differs
              const step = (du, dv) => {
                const nu = u + du, nv = v + dv;
                if (nu < 0 || nv < 0 || nu >= VX || nv >= VZ) return true;
                const ni = idx + du * SU + dv;
                return !SOLID[vk[ni]] || (y < ymax && SOLID[vk[ni + VZ]] === 1);
              };
              const [lr, lg, lb] = STEP_LINE;
              if (step(1, 0)) line(sx + A, sy - A2, sx, sy, lr, lg, lb, stepA, lw, 0);
              if (step(-1, 0)) line(sx, sy - A, sx - A, sy - A2, lr, lg, lb, stepA, lw, 0);
              if (step(0, 1)) line(sx, sy, sx - A, sy - A2, lr, lg, lb, stepA, lw, 0);
              if (step(0, -1)) line(sx, sy - A, sx + A, sy - A2, lr, lg, lb, stepA, lw, 0);
            }
            if (sideLines) {
              if (!nR && !buriedR) line(sx + A - 0.5, sy + A2, sx + A - 0.5, sy - A2, 221, 235, 255, 20, 1, 0);
              if (!nL && !buriedL) line(sx - A, sy + A2, sx - A, sy - A2, 221, 235, 255, 20, 1, 0);
            }
          }
          if (mark && ents.has(idx)) {
            const hx = [sx, sx + A, sx + A, sx, sx - A, sx - A], hy = [sy - A, sy - A2, sy + A2, sy + A, sy + A2, sy - A2];
            for (let e = 0; e < 6; e++) line(hx[e], hy[e], hx[(e + 1) % 6], hy[(e + 1) % 6], YELLOW[0], YELLOW[1], YELLOW[2], 255, ow, 0);
          }
        }
      }
    }

    // dimension lines along the two front-bottom edges
    const d = Math.max(Math.round(10 * A / 7), Math.round(8 * dpr));
    const dim = (p0, p1, ox, oy) => {
      const a0 = [p0[0] + ox, p0[1] + oy], a1 = [p1[0] + ox, p1[1] + oy];
      line(p0[0], p0[1], a0[0], a0[1], 255, 255, 255, 160, 1, 0);
      line(p1[0], p1[1], a1[0], a1[1], 255, 255, 255, 160, 1, 0);
      line(a0[0], a0[1], a1[0], a1[1], 255, 255, 255, 220, 1, 0);
      return [(a0[0] + a1[0]) / 2 / dpr + AREA.x, (a0[1] + a1[1]) / 2 / dpr + AREA.y];
    };
    const odd = state.rot & 1;
    const left = dim(P(0, 0, VZ), P(VX, 0, VZ), -d, d), right = dim(P(VX, 0, 0), P(VX, 0, VZ), d, d);
    overlay = {
      north: true,
      labels: [
        { text: `${odd ? 'Z' : 'X'} ${VX}`, at: left, n: [-1, 2] },
        { text: `${odd ? 'X' : 'Z'} ${VZ}`, at: right, n: [1, 2] },
      ],
    };
  }

  // ---------- chrome (pixel art at GUI scale) ----------
  const chromeImg = new ImageData(CW, GH), C32 = new Uint32Array(chromeImg.data.buffer);
  const BLACK = pack(0, 0, 0), WHITE = pack(255, 255, 255), GRAY = pack(198, 198, 198), DARK = pack(85, 85, 85);
  function cRect(x0, y0, x1, y1, c) {
    for (let y = Math.max(0, y0); y <= Math.min(GH - 1, y1); y++) for (let x = Math.max(0, x0); x <= Math.min(CW - 1, x1); x++) C32[y * CW + x] = c;
  }
  function cPoly(pts, c) {                 // inclusive fill like PIL's polygon
    const xs = pts.map(p => p[0]), ys = pts.map(p => p[1]);
    for (let y = Math.min(...ys); y <= Math.max(...ys); y++) for (let x = Math.min(...xs); x <= Math.max(...xs); x++) {
      let pos = 0, neg = 0;
      for (let i = 0; i < pts.length; i++) {
        const [ax, ay] = pts[i], [bx, by] = pts[(i + 1) % pts.length];
        const cr = (bx - ax) * (y - ay) - (by - ay) * (x - ax);
        if (cr > 0) pos++; else if (cr < 0) neg++;
      }
      if ((!pos || !neg) && x >= 0 && y >= 0 && x < CW && y < GH) C32[y * CW + x] = c;
    }
  }
  function bevel(x0, y0, x1, y1, fill) {
    cRect(x0, y0, x1, y1, BLACK); cRect(x0 + 1, y0 + 1, x1 - 1, y1 - 1, fill);
    cRect(x0 + 1, y0 + 1, x1 - 1, y0 + 1, WHITE); cRect(x0 + 1, y0 + 1, x0 + 1, y1 - 1, WHITE);
    cRect(x0 + 2, y1 - 1, x1 - 1, y1 - 1, DARK); cRect(x1 - 1, y0 + 2, x1 - 1, y1 - 1, DARK);
  }
  function sunken(x0, y0, x1, y1, fill = pack(139, 139, 139)) {
    const shade = pack(55, 55, 55);
    cRect(x0, y0, x1, y1, fill);
    cRect(x0, y0, x1, y0, shade); cRect(x0, y0, x0, y1, shade);
    cRect(x0 + 1, y1, x1, y1, WHITE); cRect(x1, y0 + 1, x1, y1, WHITE);
    const m = (y0 + y1) >> 1;
    cPoly([[x0 - 3, m], [x0, m - 3], [x0, m + 3]], fill);       // Create's notch on the left
  }
  function iconButton(act) {
    const [x, y] = BTN[act];
    const disabled = act === 'confirm' && !canConfirm();
    const on = (act === 'slice' && state.sliceOn) || (act === 'mark' && state.mark);
    const down = state.pressed === act && !disabled, hover = state.hover === act && !disabled;
    const face = down || on ? pack(92, 92, 92) : hover ? pack(132, 132, 132) : pack(116, 116, 116);
    const edge = down || on ? pack(64, 64, 64) : pack(170, 170, 170);
    const ink = disabled ? pack(150, 150, 150) : on ? pack(YELLOW[0], YELLOW[1], YELLOW[2]) : pack(226, 226, 226);
    cRect(x, y, x + 15, y + 15, BLACK); cRect(x + 1, y + 1, x + 14, y + 14, face);
    cRect(x + 1, y + 1, x + 14, y + 1, edge); cRect(x + 1, y + 1, x + 1, y + 14, edge);
    const shift = down ? 1 : 0;
    for (const [px, py] of GLYPH[act]) C32[(y + py + shift) * CW + x + px + shift] = ink;
  }
  function handleTop() {
    const D = state.data;
    if (!D || !state.sliceOn || D.SY <= 1) return HANDLE_MIN;
    return HANDLE_MIN + Math.round((1 - state.slice / (D.SY - 1)) * (HANDLE_MAX - HANDLE_MIN));
  }
  function footerLayout() {
    const D = state.data;
    const lay = { s2x1: 206, notice: '' };
    if (D && D.unsaved > 0) {
      lay.s2x1 = Math.min(206, 126 + Math.ceil((textWidth(sizeText(D), 2) + 10) / S));
      lay.notice = `含未保存区块 ${D.unsaved} 个`;
    }
    return lay;
  }
  function drawChrome() {
    C32.fill(0);
    bevel(0, 0, GW - 1, TITLE, GRAY);
    cRect(0, TITLE, GW - 1, FY, BLACK);
    const ca = pack(100, 117, 173), cb = pack(130, 143, 188);
    for (let y = TITLE + 1; y < FY; y++) for (let x = 1; x < GW - 1; x++) C32[y * CW + x] = (x + y) & 1 ? ca : cb;
    iconButton('rotate'); iconButton('slice'); iconButton('mark');
    // the desktop shell sets onBack; the standalone page has no back button
    const hasBack = !!buttons.back && typeof TerrainView.onBack === 'function';
    if (buttons.back) buttons.back.hidden = !hasBack;
    if (hasBack) iconButton('back');
    // Y slider
    sunken(TRACK.x0, TRACK.y0, TRACK.x1, TRACK.y1);
    const hy = handleTop(), active = state.sliceOn && !!state.data;
    cRect(GW - 20, hy, GW - 8, hy + HANDLE_H - 1, BLACK);
    cRect(GW - 19, hy + 1, GW - 9, hy + HANDLE_H - 2, active ? GRAY : pack(168, 168, 168));
    cRect(GW - 19, hy + 1, GW - 9, hy + 1, active ? WHITE : pack(190, 190, 190));
    if (state.dragging) cRect(GW - 16, hy + 3, GW - 12, hy + 4, DARK);
    // footer with the arrow tab
    bevel(0, FY, GW - 1, GH - 1, GRAY);
    cPoly([[GW - 1, FY + 6], [GW + 6, FY + (FOOT >> 1)], [GW - 1, GH - 7]], BLACK);
    cPoly([[GW - 2, FY + 8], [GW + 4, FY + (FOOT >> 1)], [GW - 2, GH - 9]], GRAY);
    const lay = footerLayout();
    sunken(10, FY + 6, 118, FY + 19); sunken(126, FY + 6, lay.s2x1, FY + 19);
    cRect(GW - 34, FY + 3, GW - 34, GH - 4, DARK); cRect(GW - 33, FY + 3, GW - 33, GH - 4, WHITE);
    iconButton('confirm');
    chromeCtx.putImageData(chromeImg, 0, 0);
  }

  // ---------- pixel text (12px SimSun, 1-bit, shown at 2x like the sketch) ----------
  const FONT = '12px SimSun, "宋体", NSimSun, "Microsoft YaHei", monospace';
  const textCache = new Map();
  const measureCtx = document.createElement('canvas').getContext('2d');
  function textBitmap(str, rgb) {
    const key = str + '\u0000' + rgb.join(',');
    let bm = textCache.get(key);
    if (bm) return bm;
    measureCtx.font = FONT;
    const w = Math.max(1, Math.ceil(measureCtx.measureText(str).width) + 2);
    bm = document.createElement('canvas'); bm.width = w; bm.height = 14;
    const g = bm.getContext('2d', { willReadFrequently: true });
    g.font = FONT; g.textBaseline = 'top'; g.fillStyle = '#fff'; g.fillText(str, 1, 0);
    const id = g.getImageData(0, 0, w, 14), p = id.data;
    for (let o = 0; o < p.length; o += 4) {
      const on = p[o + 3] >= 110;
      p[o] = rgb[0]; p[o + 1] = rgb[1]; p[o + 2] = rgb[2]; p[o + 3] = on ? 255 : 0;
    }
    g.putImageData(id, 0, 0);
    if (textCache.size > 400) textCache.clear();
    textCache.set(key, bm);
    return bm;
  }
  const textWidth = (str, scale) => textBitmap(str, [0, 0, 0]).width * scale;
  function text(str, x, y, rgb, scale = 2) {
    const bm = textBitmap(str, rgb), k = scale * dpr;
    textCtx.drawImage(bm, Math.round(x * dpr), Math.round(y * dpr), Math.round(bm.width * k), Math.round(bm.height * k));
    return bm.width * scale;
  }
  function fit(str, maxW, scale = 2) {
    if (str.length > 200) str = str.slice(0, 200);         // nothing longer than this fits the window anyway
    if (textWidth(str, scale) <= maxW) return str;
    let lo = 1, hi = str.length - 1;                       // longest prefix that fits with an ellipsis
    while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (textWidth(str.slice(0, mid) + '…', scale) <= maxW) lo = mid; else hi = mid - 1; }
    return str.slice(0, lo) + '…';
  }
  function wrap(str, maxW, maxLines) {
    const lines = []; let cur = '';
    for (const ch of str) {
      if (cur && textWidth(cur + ch, 2) > maxW) { lines.push(cur); cur = ch.trim(); } else cur += ch;
    }
    if (cur) lines.push(cur);
    if (lines.length > maxLines) { lines.length = maxLines; lines[maxLines - 1] = fit(lines[maxLines - 1] + '…', maxW); }
    return lines;
  }
  const sizeText = D => `${D.SX}×${D.SY}×${D.SZ}`;

  function drawText() {
    textCtx.setTransform(1, 0, 0, 1, 0, 0);
    textCtx.clearRect(0, 0, textCv.width, textCv.height);
    textCtx.imageSmoothingEnabled = false;
    const D = state.data;
    const tw = text('地形图纸', 15, 9, [64, 64, 64]);
    if (D) {
      const right = fit(`${D.world.name || '未命名存档'} · ${dimShort(D.dimension)}`, (GW - 6) * S - 15 - tw - 24);
      text(right, (GW - 6) * S - textWidth(right, 2), 9, [96, 96, 96]);
      const c = D.center;
      const slot1 = state.status || `${dimShort(D.dimension)} ${c.x}, ${c.y}, ${c.z}`;
      text(fit(slot1, (118 - 13) * S), 13 * S, (FY + 7) * S, [240, 240, 240]);
      const lay = footerLayout();
      text(fit(sizeText(D), (lay.s2x1 - 129) * S), 129 * S, (FY + 7) * S, [240, 240, 240]);
      if (lay.notice) {
        const nx = (lay.s2x1 + 5) * S, room = (GW - 37) * S - nx;
        // stay at the footer's text size; fall back to a shorter wording rather than tiny type
        const short = `未存区块 ${D.unsaved}`;
        text(fit(textWidth(lay.notice, 2) <= room ? lay.notice : short, room), nx, (FY + 7) * S, [64, 64, 64]);
      }
    }
    const active = state.sliceOn && !!D;
    text('Y', (GW - 15) * S, (TITLE + 3) * S, active ? [240, 244, 255] : [196, 204, 232]);
    if (active) {
      const label = `Y ${D.origin.y + state.slice}`, cy = (handleTop() + HANDLE_H / 2) * S;
      text(label, (GW - 22) * S - textWidth(label, 2), cy - 14, [240, 244, 255]);
    }
    if (overlay.labels) {
      for (const l of overlay.labels) {
        const w = textWidth(l.text, 2), hh = 12, len = Math.hypot(l.n[0], l.n[1]), nx = l.n[0] / len, ny = l.n[1] / len;
        const dist = (w / 2) * Math.abs(nx) + hh * Math.abs(ny) + 2;
        text(l.text, l.at[0] + nx * dist - w / 2, l.at[1] + ny * dist - 14, [240, 244, 255]);
      }
    }
    if (overlay.north) {
      // north is world -Z; each rotation moves it to the next corner, clockwise
      const spots = [[(GW - 44) * S, (TITLE + 10) * S], [(GW - 44) * S, FY * S - 42], [30 * S, FY * S - 42], [30 * S, (TITLE + 10) * S]];
      const [nx, ny] = spots[state.rot];
      text('N', nx, ny, [240, 244, 255]);
    }
    let msg = '';
    if (!D) msg = state.message;
    else if (D.nonAir === 0) msg = D.unknown === D.SX * D.SY * D.SZ ? '选区内的区块都没有保存过' : '选区内没有方块';
    if (msg) {
      const lines = wrap(msg, AREA.w - 40, 4), lh = 30, y0 = AREA.y + AREA.h / 2 - (lines.length * lh) / 2;
      lines.forEach((ln, i) => text(ln, AREA.x + (AREA.w - textWidth(ln, 2)) / 2, y0 + i * lh, [240, 244, 255]));
    }
  }

  // ---------- scheduling: render only on change, at most once per frame ----------
  const F_CHROME = 1, F_TERRAIN = 2, F_TEXT = 4, F_ALL = 7;
  let dirty = 0, raf = 0;
  function invalidate(flags) {
    dirty |= flags;
    if (!raf) raf = requestAnimationFrame(frame);
  }
  function frame() {
    raf = 0;
    const f = dirty; dirty = 0;
    if (f & F_CHROME) drawChrome();
    if (f & F_TERRAIN) drawTerrain();
    if (f & (F_TEXT | F_TERRAIN)) drawText();
  }
  function setupCanvases() {
    dpr = window.devicePixelRatio || 1;
    terrCv.width = Math.round(AREA.w * dpr); terrCv.height = Math.round(AREA.h * dpr);
    textCv.width = Math.round(WIN_W * dpr); textCv.height = Math.round(WIN_H * dpr);
    terrImg = null;
  }
  let dprQuery = null;
  function watchDpr() {
    if (dprQuery) dprQuery.removeEventListener('change', onDprChange);
    dprQuery = matchMedia(`(resolution: ${window.devicePixelRatio || 1}dppx)`);
    dprQuery.addEventListener('change', onDprChange);
  }
  function onDprChange() { setupCanvases(); watchDpr(); invalidate(F_ALL); }
  window.addEventListener('resize', () => { if ((window.devicePixelRatio || 1) !== dpr) onDprChange(); });

  // ---------- state changes ----------
  function syncControls() {
    const D = state.data;
    buttons.slice.setAttribute('aria-pressed', String(state.sliceOn));
    buttons.mark.setAttribute('aria-pressed', String(state.mark));
    buttons.confirm.setAttribute('aria-disabled', String(!canConfirm()));
    if (D) {
      slider.setAttribute('aria-valuemin', String(D.origin.y));
      slider.setAttribute('aria-valuemax', String(D.origin.y + D.SY - 1));
      slider.setAttribute('aria-valuenow', String(D.origin.y + (state.sliceOn ? state.slice : D.SY - 1)));
    }
    slider.setAttribute('aria-valuetext', D && state.sliceOn ? `Y ${D.origin.y + state.slice}` : '未切层');
  }
  function setSlice(value, activate = true) {
    const D = state.data;
    if (!D) return;
    const v = Math.max(0, Math.min(D.SY - 1, Math.round(value)));
    const turnOn = activate && !state.sliceOn;
    if (v === state.slice && !turnOn) return;
    state.slice = v;
    if (turnOn) state.sliceOn = true;
    syncControls();
    invalidate(F_ALL);
  }
  function toggleSlice() {
    const D = state.data;
    if (state.sliceOn) { state.sliceSaved = state.slice; state.sliceOn = false; }
    else if (D) {
      state.sliceOn = true;
      state.slice = state.sliceSaved >= 0 ? state.sliceSaved : Math.max(0, Math.min(D.SY - 1, D.center.y - D.origin.y + 1));
    } else state.sliceOn = !state.sliceOn;
    syncControls();
    invalidate(F_ALL);
  }
  function showStatus(msg, ms = 1600) {
    state.status = msg;
    clearTimeout(state.statusTimer);
    if (ms > 0) state.statusTimer = setTimeout(() => { state.status = ''; invalidate(F_TEXT); }, ms);
    live.textContent = msg;
    invalidate(F_TEXT);
  }
  // Nothing to export from an empty or never-saved region; while the host is still handling one confirm, ignore repeats.
  function canConfirm() { const D = state.data; return !!D && D.nonAir > 0 && !state.confirming; }
  function confirm() {
    if (!canConfirm()) return;
    const D = state.data;
    const payload = { origin: { ...D.origin }, size: { ...D.size }, dimension: D.dimension };
    if (typeof TerrainView.onConfirm !== 'function') { showStatus('已选定范围'); return; }
    const pending = TerrainView.onConfirm(payload);
    if (pending && typeof pending.then === 'function') {
      state.confirming = true; syncControls(); invalidate(F_CHROME);
      const done = () => { state.confirming = false; syncControls(); invalidate(F_CHROME); };
      pending.then(done, done);
    }
  }
  function setData(D, message) {
    state.data = D; state.message = message || '未载入地形';
    state.sliceOn = false; state.slice = D ? D.SY - 1 : 0; state.sliceSaved = -1; state.status = '';
    state.dragging = false; clearTimeout(state.statusTimer);
    view = null;
    syncControls();
    live.textContent = D ? `${D.world.name || ''} ${dimShort(D.dimension)}，${sizeText(D)}` : state.message;
    invalidate(F_ALL);
  }

  const TerrainView = {
    load(result) {
      try {
        if (result == null) { setData(null, '未载入地形'); return; }
        if (typeof result === 'object' && 'ok' in result && !('cells' in result)) {   // a full {ok, result|error} response
          if (!result.ok) { setData(null, errorText(result.error)); return; }
          result = result.result;
        }
        setData(parse(result));
      } catch (err) {
        setData(null, '载入失败：' + (err && err.message ? err.message : String(err)));
      }
    },
    onConfirm: null,
    onBack: null,
    message(text) { setData(null, text); },              // e.g. "正在读取地形…" while the host works
    status(text, ms = 1600) { showStatus(text, ms); },   // footer slot 1; ms 0 keeps it until the next status or load
  };
  const errorText = e => (e && (e.message || e.code)) ? String(e.message || e.code) : '载入失败';
  window.TerrainView = TerrainView;

  // ---------- input ----------
  for (const [act, b] of Object.entries(buttons)) {
    b.addEventListener('pointerenter', () => { state.hover = act; invalidate(F_CHROME); });
    b.addEventListener('pointerleave', () => { state.hover = ''; state.pressed = ''; invalidate(F_CHROME); });
    b.addEventListener('pointerdown', e => { if (e.button === 0) { state.pressed = act; invalidate(F_CHROME); } });
    b.addEventListener('pointerup', () => { state.pressed = ''; invalidate(F_CHROME); });
  }
  buttons.rotate.addEventListener('click', () => { state.rot = (state.rot + 1) & 3; invalidate(F_TERRAIN | F_TEXT); });
  buttons.slice.addEventListener('click', toggleSlice);
  buttons.mark.addEventListener('click', () => { state.mark = !state.mark; syncControls(); invalidate(F_ALL); });
  buttons.confirm.addEventListener('click', confirm);
  if (buttons.back) buttons.back.addEventListener('click', () => { if (typeof TerrainView.onBack === 'function') TerrainView.onBack(); });

  function sliceFromPointer(clientY) {
    const D = state.data;
    if (!D) return;
    const r = slider.getBoundingClientRect();
    const zoom = win.getBoundingClientRect().height / WIN_H || 1;   // the desktop shell may CSS-zoom the page to fit
    const gy = (clientY - r.top) / zoom / S + SLIDER_TOP - HANDLE_H / 2;
    const t = 1 - (gy - HANDLE_MIN) / (HANDLE_MAX - HANDLE_MIN);
    setSlice(t * (D.SY - 1));
  }
  slider.addEventListener('pointerdown', e => {
    if (e.button !== 0 || !state.data) return;
    slider.setPointerCapture(e.pointerId);
    state.dragging = true;
    sliceFromPointer(e.clientY);
    invalidate(F_CHROME);
  });
  slider.addEventListener('pointermove', e => { if (state.dragging) sliceFromPointer(e.clientY); });
  const endDrag = () => { if (state.dragging) { state.dragging = false; invalidate(F_CHROME); } };
  slider.addEventListener('pointerup', endDrag);
  slider.addEventListener('pointercancel', endDrag);
  slider.addEventListener('lostpointercapture', endDrag);
  slider.addEventListener('keydown', e => {
    const D = state.data;
    if (!D) return;
    const cur = state.sliceOn ? state.slice : D.SY - 1;
    const map = { ArrowUp: cur + 1, ArrowRight: cur + 1, ArrowDown: cur - 1, ArrowLeft: cur - 1, PageUp: cur + 10, PageDown: cur - 10, Home: D.SY - 1, End: 0 };
    if (!(e.key in map)) return;
    e.preventDefault();
    setSlice(map[e.key]);
  });
  slider.addEventListener('wheel', e => {
    const D = state.data;
    if (!D || !e.deltaY) return;
    e.preventDefault();
    setSlice((state.sliceOn ? state.slice : D.SY - 1) + (e.deltaY < 0 ? 1 : -1));
  }, { passive: false });

  // ---------- start ----------
  setupCanvases();
  watchDpr();
  syncControls();
  invalidate(F_ALL);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(() => { textCache.clear(); invalidate(F_ALL); });

  const src = new URLSearchParams(location.search).get('data');
  if (src) {
    state.message = '正在载入…';
    fetch(src, { cache: 'no-store' })
      .then(r => {
        if (!r.ok) throw new Error(r.status === 404 ? '找不到数据文件（HTTP 404）' : `HTTP ${r.status}`);
        return r.json().catch(() => { throw new Error('数据文件不是有效的 JSON'); });
      })
      .then(json => {
        if (!json || typeof json !== 'object') throw new Error('数据文件格式不对');
        if (json.ok === false) { setData(null, errorText(json.error)); return; }
        TerrainView.load(json.ok === true ? json.result : json);
      })
      .catch(err => setData(null, '载入失败：' + (err && err.message ? err.message : String(err))));
  }
})();
