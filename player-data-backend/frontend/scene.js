// Orthographic voxel map. The colour, depth and picking buffers are rendered together
// so a click still refers to the actual exposed block after rotation, a cut or a zoom.
const HouseScene = (() => {
  'use strict';
  const { K_AIR, K_UNKNOWN, K_PLANT, OPAQUE } = TerrainData;
  const bytes = s => Uint8Array.from(atob(s), c => c.charCodeAt(0));

  // A cut should not bring sunlight into a basement. Approximate light from the
  // actual lamps in the survey once, with solid walls blocking its propagation.
  function lampLight({SX,SY,SZ,cells,kinds,materials}) {
    if (!materials.some(m => m.glow)) return null;
    const level = new Uint8Array(cells.length), queue = new Int32Array(cells.length);
    const dx = SY*SZ;
    let head = 0, tail = 0;
    for (let i=0; i<cells.length; i++) {
      if (!materials[cells[i]]?.glow) continue;
      level[i] = 15; queue[tail++] = i;
    }
    function step(i,n) {
      if (level[i] || OPAQUE[kinds[i]] || kinds[i] === K_UNKNOWN) return;
      level[i] = n; queue[tail++] = i;
    }
    while (head < tail) {
      const i = queue[head++], n = level[i]-1;
      if (!n) continue;
      const y = ((i/SZ)|0)%SY, z = i%SZ;
      if (i >= dx) step(i-dx,n);
      if (i+dx < level.length) step(i+dx,n);
      if (y) step(i-SZ,n);
      if (y+1 < SY) step(i+SZ,n);
      if (z) step(i-1,n);
      if (z+1 < SZ) step(i+1,n);
    }
    return level;
  }

  // Use smaller filtered copies at a distance, so sub-pixel details in stone and
  // ores don't flicker when orbiting. Never use a transparent item sprite as rock.
  async function texture(png,colors,id) {
    const image = new Image();
    image.src = 'data:image/png;base64,' + png;
    await image.decode().catch(() => {});
    if (!image.naturalWidth || image.naturalWidth !== image.naturalHeight) return null;
    const surface = document.createElement('canvas'), levels = {};
    const context = surface.getContext('2d', {willReadFrequently:true});
    for (const n of [16,8,4]) {
      surface.width = surface.height = n;
      context.imageSmoothingQuality = 'high';
      context.drawImage(image,0,0,n,n);
      const pixels = new Uint32Array(context.getImageData(0,0,n,n).data.buffer);
      if (n===16 && !TerrainPalette.blocks[id]) {
        let r=0,g=0,b=0,count=0;
        for (const pixel of pixels) {
          const a=pixel>>>24;
          r+=a*(pixel&255); g+=a*((pixel>>8)&255); b+=a*((pixel>>16)&255); count+=a;
        }
        if (count) colors.set(id,[Math.round(r/count),Math.round(g/count),Math.round(b/count)]);
      }
      if (pixels.some(v => v >>> 24 !== 255)) return null;
      levels[n] = pixels;
    }
    return levels;
  }

  function voxels(result, restore = false, textures = new Map(), adding = false) {
    const data = TerrainData.parse(result);
    const { SX, SY, SZ, cells, kinds, origin } = data;
    const mask = result.cut && bytes(result.cut.mask);
    const omitted = i => mask && (mask[i] === 0 || (!restore && mask[i] === 2));
    if (mask && !adding)
      for (let i = 0; i < kinds.length; i++) if (omitted(i)) kinds[i] = K_AIR;
    const light = TerrainLight.forView({ VX:SX, VZ:SZ, SY, vk:kinds, ids:cells, rot:0, data, lamps:lampLight(data) }, OPAQUE);
    const markers = new Set(data.entities.map(e => (e.x * SY + e.y) * SZ + e.z));
    // A freshly cut surface has no sky access in the source data. Use the actual
    // material there, keeping the original occlusion and lamps inside cavities.
    const section = data.materials.map(m => {
      const [r,g,b] = m.top;
      return 0xff000000 | (b<<16) | (g<<8) | r;
    });
    const dx = SY * SZ;
    // Cache only exposed voxels. All five face directions use the same fixed sunlight.
    // The top face of a slice is the only exposure that changes with the cut.
    const surface = [], sides = new Uint8Array(kinds.length);
    const solid = new Uint8Array(result.palette.length);
    const open = i => !kinds[i] || kinds[i] === K_UNKNOWN || kinds[i] === K_PLANT;
    for (let i = 0; i < kinds.length; i++) {
      if (open(i) && kinds[i] !== K_PLANT) continue;
      if (TerrainData.SOLID[kinds[i]]) solid[cells[i]] = 1;
      const x = (i / dx) | 0, y = ((i / SZ) | 0) % SY, z = i % SZ;
      let faces = y === SY - 1 || open(i + SZ) ? 1 : 0;
      if (x === SX - 1 || open(i + dx)) faces |= 2;
      if (z === SZ - 1 || open(i + 1)) faces |= 4;
      if (x === 0 || open(i - dx)) faces |= 8;
      if (z === 0 || open(i - 1)) faces |= 16;
      sides[i] = faces;
      if (faces) surface.push(i);
    }
    const block = i => ({
      x: origin.x + ((i / dx) | 0), y: origin.y + (((i / SZ) | 0) % SY),
      z: origin.z + i % SZ, name: result.palette[cells[i]]
    });
    function draw(quad, cut, east, south) {
      if (adding) {
        const face = quad;
        quad = (x,y,z,dir,a,b,lit,id,mark,tint,tile) => {
          if (omitted(id)) face(x,y,z,dir,a,b,null,id,false,[0xff968675,0xff786b60,0xff685e55][dir]);
          else face(x,y,z,dir,a,b,lit,id,mark,tint,tile);
        };
      }
      const fx = east ? 1 : 3, fz = south ? 2 : 4, flags = 1 | (1 << fx) | (1 << fz);
      const limit = cut - origin.y;
      for (let j = 0; j < surface.length; j++) {
        const i = surface[j], faces = sides[i] & flags;
        if (!faces) continue;
        const y = ((i / SZ) | 0) % SY;
        if (y > limit) continue;
        const x = (i / dx) | 0, z = i % SZ;
        const a = origin.x + x, b = origin.y + y, c = origin.z + z;
        if (kinds[i] === K_PLANT) {
          quad(a+.3, b+.35, c+.3, 0, .4, .4, light(x,y,z,i,0), i);
          continue;
        }
        const mark = markers.has(i);
        if (faces & 1) quad(a,b+1,c, 0,1,1, light(x,y,z,i,0), i, mark);
        // Texture only the exposed cut. Keep the sunlit exterior, glass and
        // actual cave walls in the same lighting model as the rest of the map.
        const side = !(faces&1) && textures.get(result.palette[cells[i]]);
        if (faces & (1 << fx)) {
          const tile = (east ? x === SX-1 : x === 0) && side;
          quad(a+Number(east),b,c, 1,1,1, tile ? null : light(x,y,z,i,fx), i,mark,0,tile);
        }
        if (faces & (1 << fz)) {
          const tile = (south ? z === SZ-1 : z === 0) && side;
          quad(a,b,c+Number(south), 2,1,1, tile ? null : light(x,y,z,i,fz), i,mark,0,tile);
        }
      }
      if (limit >= 0 && limit < SY - 1) {
        for (let x = 0; x < SX; x++) for (let z = 0; z < SZ; z++) {
          const i = x * dx + limit * SZ + z;
          if (!open(i) && !(sides[i]&1))
            quad(origin.x+x,cut+1,origin.z+z, 0,1,1, null, i, markers.has(i), section[cells[i]],textures.get(result.palette[cells[i]]));
        }
      }
    }
    const materials = result.palette.filter((_,i) => solid[i] && data.materials[i].tint < 0);
    return { draw, block, empty: !surface.length, data, materials };
  }

  function create(canvas) {
    const ctx = canvas.getContext('2d');
    let W, H, ratio, pixelRatio, frame, pixels, depth, pickIds;
    let model, view, horizon, gpu;
    function resize() {
      const w = canvas.clientWidth, h = canvas.clientHeight;
      if (!w || !h) return;
      // Bound memory and CPU at 4K. Keep the same world scale across aspect ratios
      // and all three buffers at the same resolution for pixel-accurate picking.
      if (gpu===undefined) gpu=MapGL.create();
      pixelRatio = gpu ? Math.min(Math.max(1.5,devicePixelRatio), Math.sqrt(6000000/(w*h))) :
        Math.min(1.5, Math.sqrt(1800000/(w*h)));
      const width = Math.round(w*pixelRatio), height = Math.round(h*pixelRatio);
      if (width === W && height === H) return;
      W = canvas.width = width; H = canvas.height = height;
      ratio = Math.min(W,H)/534;
      frame = pixels = depth = pickIds = null;
      view = model = null;
    }
    function fit(box, {yaw, pitch}) {
      const { min, max } = box;
      const x = max.x-min.x+1, y = max.y-min.y+1, z = max.z-min.z+1;
      const c = Math.abs(Math.cos(yaw)), s = Math.abs(Math.sin(yaw));
      return Math.min(32, .90*W/ratio/(x*c+z*s), .90*H/ratio/((x*s+z*c)*Math.sin(pitch)+y*Math.cos(pitch)));
    }
    function point(e) {
      const r = canvas.getBoundingClientRect();
      return { x:(e.clientX-r.left)*W/r.width, y:(e.clientY-r.top)*H/r.height };
    }
    function pick(p) {
      if (!view || p.x < 0 || p.y < 0 || p.x >= W || p.y >= H) return null;
      const i = gpu ? gpu.pick(p) : pickIds[(p.y|0)*W + (p.x|0)];
      if (i===-1) return null;
      if (i<0) return MapSurface.pick(horizon.overview,i,y=>horizontal(p,y,view.camera));
      if (i>=MapTiles.CUT) return horizon.pick(i);
      return model.block(i);
    }
    function pickArea(a,b) {
      const x = Math.max(0,Math.floor(Math.min(a.x,b.x))), y = Math.max(0,Math.floor(Math.min(a.y,b.y)));
      const w = Math.min(W,Math.floor(Math.max(a.x,b.x))+1)-x;
      const h = Math.min(H,Math.floor(Math.max(a.y,b.y))+1)-y;
      const ids = new Set();
      if (!model || w<=0 || h<=0) return ids;
      if (gpu) {
        for (const i of gpu.pickArea(x,y,w,h)) if (i>=0) ids.add(i);
      } else {
        for (let row=y; row<y+h; row++) for (let k=row*W+x; k<row*W+x+w; k++)
          if (pickIds[k]>=0) ids.add(pickIds[k]);
      }
      return ids;
    }
    function horizontal(p, y, camera) {
      const { yaw, pitch, scale, center } = camera;
      const a = (p.x - W/2)/(scale*ratio);
      const b = ((p.y - H/2)/(scale*ratio) + (y-center.y)*Math.cos(pitch))/Math.sin(pitch);
      return { x:center.x + a*Math.cos(yaw) + b*Math.sin(yaw), y,
        z:center.z - a*Math.sin(yaw) + b*Math.cos(yaw) };
    }
    function paint(scene, camera, cut, surface, low, high, textures) {
      model = scene;
      horizon = surface;
      const { center, yaw, pitch, scale } = camera;
      const k = ratio*scale, co = Math.cos(yaw), si = Math.sin(yaw);
      const sp = Math.sin(pitch), cp = Math.cos(pitch);
      const X = [co*k, si*sp*k, si*cp], Y = [0, -cp*k, sp], Z = [-si*k, co*sp*k, co*cp];
      const axes = [[X,Z],[Y,Z],[X,Y]];
      view = { center, X, Y, Z, camera };
      if (gpu && !gpu.begin(W,H,view,k)) gpu = null;
      if (!gpu) {
        if (!frame) {
          frame = ctx.createImageData(W,H); pixels = new Uint32Array(frame.data.buffer);
          depth = new Float32Array(pixels.length); pickIds = new Int32Array(pixels.length);
        }
        pixels.fill(0); depth.fill(-Infinity); pickIds.fill(-1);
      }
      // Invert each projected parallelogram in screen space. Depth is interpolated
      // in camera space instead of relying on a particular voxel traversal order.
      const samples = k >= 15 ? 16 : k >= 7 ? 8 : 4;
      function quad(x,y,z,face,da,db,shades,id,mark=false,sectionColor=0,tile=null) {
        const a = axes[face][0], b = axes[face][1];
        const ax = da*a[0], ay = da*a[1], bx = db*b[0], by = db*b[1];
        const det = ax*by - ay*bx;
        if (Math.abs(det) < .00001) return;
        x -= center.x; y -= center.y; z -= center.z;
        const px = W/2 + x*X[0] + z*Z[0], py = H/2 + x*X[1] + y*Y[1] + z*Z[1];
        const x0 = Math.max(0,Math.floor(px + Math.min(0,ax) + Math.min(0,bx)));
        const x1 = Math.min(W,Math.ceil(px + Math.max(0,ax) + Math.max(0,bx)));
        const y0 = Math.max(0,Math.floor(py + Math.min(0,ay) + Math.min(0,by)));
        const y1 = Math.min(H,Math.ceil(py + Math.max(0,ay) + Math.max(0,by)));
        if (x1 <= x0 || y1 <= y0) return;
        const pz = x*X[2] + y*Y[2] + z*Z[2], az = da*a[2], bz = db*b[2];
        const du = by/det, dv = -ay/det, border = Math.min(.14,1.08/k);
        const texture = tile && tile[samples], light = face === 1 ? .82 : face === 2 ? .96 : 1;
        for (let sy = y0; sy < y1; sy++) {
          let u = (x0+.5-px)*du - (sy+.5-py)*bx/det, v = (x0+.5-px)*dv + (sy+.5-py)*ax/det;
          let j = sy*W + x0;
          for (let sx = x0; sx < x1; sx++, j++, u+=du, v+=dv) {
            if (u < -.00001 || v < -.00001 || u > 1.00001 || v > 1.00001) continue;
            const d = pz + u*az + v*bz;
            if (depth[j] >= d) continue;
            depth[j] = d; pickIds[j] = id;
            if (mark && Math.min(u,1-u,v,1-v) < border) {
              pixels[j] = 0xff39e9ff;
            } else if (texture) {
              const tx = Math.min(samples-1, (face === 1 ? v : u)*samples|0);
              const ty = Math.min(samples-1, (face === 1 ? 1-u : face === 2 ? 1-v : v)*samples|0);
              const color = texture[ty*samples+tx];
              pixels[j] = 0xff000000 | (((color>>>16)&255)*light<<16) | (((color>>>8)&255)*light<<8) | ((color&255)*light);
            } else if (!shades) {
              pixels[j] = sectionColor;
            } else {
              const i0 = (1-u)*(1-v), i1 = u*(1-v), i2 = u*v, i3 = (1-u)*v;
              const r = i0*shades[0]+i1*shades[3]+i2*shades[6]+i3*shades[9];
              const g = i0*shades[1]+i1*shades[4]+i2*shades[7]+i3*shades[10];
              const b0 = i0*shades[2]+i1*shades[5]+i2*shades[8]+i3*shades[11];
              pixels[j] = 0xff000000 | (b0<<16) | (g<<8) | r;
            }
          }
        }
      }
      if (surface) {
        surface.update(camera,cut,low,high,ratio);
        surface.draw(camera,cut,gpu?.quad ?? quad,gpu,W,H,k,textures);
      } else scene.draw(gpu?.quad ?? quad,cut,si>0,co>0);
      gpu?.finish();
    }
    function project(x,y,z) {
      const { X, Y, Z, center } = view;
      x -= center.x; y -= center.y; z -= center.z;
      return { x:W/2 + x*X[0] + z*Z[0], y:H/2 + x*X[1] + y*Y[1] + z*Z[1], depth:x*X[2] + y*Y[2] + z*Z[2] };
    }
    function overlay(box, feet, player, face) {
      if (gpu) {
        ctx.clearRect(0,0,W,H);
        ctx.drawImage(gpu.canvas,0,0);
      } else ctx.putImageData(frame,0,0);
      if (!view) return;
      if (player) {
        const p = project(player.x+.5,player.y+1,player.z+.5);
        ctx.beginPath(); ctx.arc(p.x,p.y,5*pixelRatio,0,Math.PI*2);
        ctx.strokeStyle = '#172943'; ctx.lineWidth = 3*pixelRatio; ctx.stroke();
        ctx.fillStyle = '#baffff'; ctx.fill();
      }
      if (!box || (feet === null && !face)) return;
      const {min,max} = box;
      // While dragging, show just the moving cross-section. At the foundation
      // step the same projection shows the chosen standing plane.
      const axis = face?.axis || 'y', [a,b] = ['x','y','z'].filter(k=>k!==axis);
      const coord = feet ?? (face.edge==='max' ? max[axis]+1 : min[axis]);
      ctx.beginPath();
      for (const [i,j] of [[0,0],[1,0],[1,1],[0,1]]) {
        const corner = {[axis]:coord,[a]:i ? max[a]+1 : min[a],[b]:j ? max[b]+1 : min[b]};
        const p = project(corner.x,corner.y,corner.z);
        ctx.lineTo(p.x,p.y);
      }
      ctx.closePath();
      ctx.fillStyle = '#72edff38'; ctx.fill();
      ctx.lineWidth = 2*pixelRatio; ctx.strokeStyle = '#9ceaff'; ctx.stroke();
    }
    function clear() {
      gpu?.clear(); model = horizon = view = null; ctx.clearRect(0,0,W,H);
    }
    return { point, paint, overlay, pick, pickArea, project, horizontal, clear, resize, fit };
  }
  return { voxels, create, texture };
})();
