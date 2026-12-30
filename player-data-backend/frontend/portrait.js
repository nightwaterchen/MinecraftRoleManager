// Local resource preview. Use the game's UV regions directly, never synthesize item art.
const RolePortrait = (() => {
  'use strict';
  const $ = id => document.getElementById(id);

  async function decode({textures, ...appearance}) {
    const images = {};
    await Promise.all(Object.entries(textures).map(async ([key,png]) => {
      const img = new Image();
      img.src = 'data:image/png;base64,' + png;
      try { await img.decode(); } catch { return; }
      if (img.naturalWidth <= 2048 && img.naturalHeight <= 2048) images[key] = img;
    }));
    return {...appearance, images};
  }

  function vitals(status, images = {}) {
    for (const [field, name, label] of [['health','heart','生命'],['food','food','饥饿']]) {
      const node = $('player-' + field), value = status[field];
      const icons = images.icons, empty = images[name+'Empty'], full = images[name+'Full'], half = images[name+'Half'];
      node.title = label + ' ' + (value ?? '未知');
      // Modded health can reach the hundreds. Ten hearts would conceal the actual value.
      if (!Number.isFinite(value) || value > 20 || value < 0 || !icons && !(empty && full && half)) {
        node.textContent = value ?? '未知';
        continue;
      }
      const line = document.createElement('canvas');
      line.width = 180; line.height = 18; line.setAttribute('role','img'); line.setAttribute('aria-label', node.title);
      const ctx = line.getContext('2d'); ctx.imageSmoothingEnabled = false;
      for (let i = 0; i < 10; i++) {
        const remaining = Math.ceil(value) - i*2;
        const frame = (sprite, x) => {
          if (icons) {
            const k = icons.naturalWidth / 256;
            ctx.drawImage(icons,x*k, name === 'heart' ? 0 : 27*k,9*k,9*k,i*18,0,18,18);
          } else ctx.drawImage(sprite,i*18,0,18,18);
        };
        frame(empty,16);
        if (remaining > 0) frame(remaining === 1 ? half : full,remaining === 1 ? 61 : 52);
      }
      node.replaceChildren(line);
    }
  }

  // Dimensions and UV origins are in skin pixels. X points right, Y up, Z toward the back.
  function playerBoxes({images, slim, armor, geometry}) {
    const boxes = [];
    const modern = images.skin.naturalHeight === images.skin.naturalWidth;
    const arm = slim ? 3 : 4;
    const head = [-4,24,-4,8,8,8], body = [-4,12,-2,8,12,4];
    const legs = [[-4,0,-2,4,12,4],[0,0,-2,4,12,4]];
    const arms = w => [[-4-w,12,-2,w,12,4],[4,12,-2,w,12,4]];
    function add(box,uv,inflate = 0,mirror = false,key = 'skin') {
      boxes.push({box,uv,inflate,mirror,key,head:box === head});
    }
    add(head,[0,0]); add(body,[16,16]);
    legs.forEach((part,i) => add(part,i && modern ? [16,48] : [0,16],0,!!i && !modern));
    arms(arm).forEach((part,i) => add(part,i && modern ? [32,48] : [40,16],0,!!i && !modern));
    add(head,[32,0],0.5);
    if (modern) {
      add(body,[16,32],0.25);
      legs.forEach((part,i) => add(part,i ? [0,48] : [0,32],0.25));
      arms(arm).forEach((part,i) => add(part,i ? [48,48] : [40,32],0.25));
    }
    const parts = [['armorHead'], ['armorBody','armorLeftArm','armorRightArm'],
      ['armorLeggingTorsoLayer','armorLeftLeg','armorRightLeg'], ['armorLeftBoot','armorRightBoot']];
    const missing = [];
    armor.forEach((key,slot) => {
      if (!key || !images[key]) return;
      const model = geometry[key];
      if (!model) {
        if (slot === 0) add(head,[0,0],1,false,key);
        if (slot === 1 || slot === 2) add(body,[16,16],slot === 1 ? 1 : 0.5,false,key);
        if (slot === 1) arms(4).forEach((part,i) => add(part,[40,16],1,!!i,key));
        if (slot >= 2) legs.forEach((part,i) => add(part,[0,16],slot === 2 ? 0.5 : 1,!!i,key));
        return;
      }
      // Read static, part-named armor meshes only. Mod code and animations are never run.
      const bones = new Map(model.bones?.map(b => [b.name,b]));
      const before = boxes.length;
      for (const bone of bones.values()) {
        if (!Array.isArray(bone.cubes)) continue;
        const chain = [];
        for (let b = bone; b && !chain.includes(b); b = bones.get(b.parent)) chain.push(b);
        if (!chain.some(b => parts[slot].includes(b.name))) continue;
        for (const cube of bone.cubes) {
          if (!cube.uv || !Array.isArray(cube.origin) || !Array.isArray(cube.size)) continue;
          boxes.push({box:[...cube.origin,...cube.size], uv:cube.uv, key, inflate:cube.inflate || 0,
            mirror:cube.mirror ?? bone.mirror, transforms:[cube,...chain].filter(b => b.rotation && b.pivot),
            units:model.description?.texture_width || 64,head:slot === 0});
        }
      }
      if (boxes.length === before) missing.push(slot);
    });
    return {boxes,missing};
  }

  const rad = Math.PI / 180;
  function rotate([x,y,z], {pivot:[a,b,c],rotation:[rx,ry,rz]}) {
    x -= a; y -= b; z -= c;
    for (const [i,angle] of [rx,ry,rz].entries()) {
      if (!angle) continue;
      const s = Math.sin(angle*rad), t = Math.cos(angle*rad);
      if (i === 0) [y,z] = [t*y+s*z,t*z-s*y];
      if (i === 1) [x,z] = [t*x-s*z,t*z+s*x];
      if (i === 2) [x,y] = [t*x+s*y,t*y-s*x];
    }
    return [x+a,y+b,z+c];
  }

  // Each projected face is a parallelogram. A depth buffer keeps shoulders, a helmet and
  // overlapping mod geometry in the correct order, including on machines without WebGL.
  function paint(canvas, boxes, images) {
    const faces = [], maps = new Map();
    const yaw = 14*rad, pitch = 7*rad;
    const project = ([x,y,z]) => {
      const away = z*Math.cos(yaw)+x*Math.sin(yaw);
      return [x*Math.cos(yaw)-z*Math.sin(yaw), -y*Math.cos(pitch)-away*Math.sin(pitch),
        y*Math.sin(pitch)-away*Math.cos(pitch)];
    };
    for (const {key,box:[x,y,z,w,h,d],uv,inflate:k,mirror,transforms=[],units=64,head} of boxes) {
      if (!maps.has(key)) {
        const img = images[key], layer = document.createElement('canvas');
        layer.width = img.naturalWidth; layer.height = img.naturalHeight;
        const ctx = layer.getContext('2d'); ctx.drawImage(img,0,0);
        maps.set(key,ctx.getImageData(0,0,layer.width,layer.height));
      }
      const tex = maps.get(key);
      const corner = index => transforms.reduce(rotate,[index&1 ? x+w+k : x-k,index&2 ? y+h+k : y-k,index&4 ? z+d+k : z-k]);
      function face(name, a,b,c,du,dv,tw,th,light) {
        let u,v;
        if (Array.isArray(uv)) {
          u = uv[0]+du; v = uv[1]+dv;
          if (mirror) { u += tw; tw = -tw; }
        } else {
          const region = uv[name];
          if (!region?.uv || !region.uv_size) return;
          [u,v] = region.uv; [tw,th] = region.uv_size;
        }
        if (!tw || !th) return;
        const unit = tex.width/units;
        const points = [corner(a),corner(b),corner(c)];
        const [p,q,r] = points.map(project);
        faces.push({p,q,r,points,head,u:u*unit,v:v*unit,tw:tw*unit,th:th*unit,tex,light});
      }
      face('north',2,3,0,d,d,w,h,1);
      face('west',6,2,4,mirror ? d+w : 0,d,d,h,0.73);
      face('up',6,7,2,d,0,w,d,1);
      if (head || transforms.length || !Array.isArray(uv)) {
        face('east',3,7,1,mirror ? 0 : d+w,d,d,h,0.78);
        face('south',7,6,5,2*d+w,d,w,h,0.82);
        face('down',0,1,4,d+w,0,w,d,0.62);
      }
    }
    const {width,height} = canvas, ctx = canvas.getContext('2d');
    const buffer = ctx.createImageData(width,height);
    const depth = new Float32Array(width*height).fill(-Infinity);
    const xs = [], ys = [];
    for (const {p,q,r} of faces) {
      xs.push(p[0],q[0],r[0],q[0]+r[0]-p[0]);
      ys.push(p[1],q[1],r[1],q[1]+r[1]-p[1]);
    }
    const left = Math.min(...xs), top = Math.min(...ys);
    const w = Math.max(...xs)-left, h = Math.max(...ys)-top;
    const scale = Math.min((width-12)/w,(height-22)/(h+1));
    const dx = (width-w*scale)/2-left*scale, dy = (height-h*scale)/2-top*scale;
    function raster({p,q,r,tex,u,v,tw,th,light}) {
      const x = dx+p[0]*scale, y = dy+p[1]*scale;
      const ax = (q[0]-p[0])*scale, ay = (q[1]-p[1])*scale;
      const bx = (r[0]-p[0])*scale, by = (r[1]-p[1])*scale;
      const det = ax*by-ay*bx;
      if (Math.abs(det) < 0.001) return;
      const x0 = Math.max(0,Math.floor(x+Math.min(0,ax)+Math.min(0,bx)));
      const x1 = Math.min(width,x+Math.max(0,ax)+Math.max(0,bx));
      const y0 = Math.max(0,Math.floor(y+Math.min(0,ay)+Math.min(0,by)));
      const y1 = Math.min(height,y+Math.max(0,ay)+Math.max(0,by));
      for (let j=y0;j<y1;j++) for (let i=x0;i<x1;i++) {
        const a = ((i+0.5-x)*by-(j+0.5-y)*bx)/det, b = ((j+0.5-y)*ax-(i+0.5-x)*ay)/det;
        if (a<0 || a>=1 || b<0 || b>=1) continue;
        const z = p[2]+a*(q[2]-p[2])+b*(r[2]-p[2]), index = j*width+i;
        if (z < depth[index]) continue;
        const tx = Math.floor(u+a*tw), ty = Math.floor(v+b*th);
        if (tx<0 || ty<0 || tx>=tex.width || ty>=tex.height) continue;
        const sample = (ty*tex.width+tx)*4;
        if (!tex.data[sample+3]) continue;
        depth[index] = z;
        for (let c=0;c<3;c++) buffer.data[4*index+c] = tex.data[sample+c]*light;
        buffer.data[4*index+3] = 255;
      }
    }
    // Cache the standing pose and its depth. Only attached head geometry moves around the neck.
    const head = faces.filter(face => face.head);
    for (const face of faces) if (!face.head) raster(face);
    const body = buffer.data.slice(), bodyDepth = depth.slice();
    const neck = [0,24,0], center = project([0,28,0]);
    function look(horizontal, vertical) {
      const turn = {pivot:neck,rotation:[vertical,horizontal,0]};
      buffer.data.set(body); depth.set(bodyDepth);
      for (const face of head) {
        [face.p,face.q,face.r] = face.points.map(point => project(rotate(point,turn)));
        raster(face);
      }
      ctx.putImageData(buffer,0,0);
    }
    look(0,0);
    return {look,x:(dx+center[0]*scale)/width,y:(dy+center[1]*scale)/height};
  }

  // One coalesced frame for all visible figures. No timers, disk reads or redraws while idle.
  function follow(area) {
    const models = new Map(), reduced = matchMedia('(prefers-reduced-motion: reduce)');
    let pointer = null, frame = 0, measure = true;
    function tick() {
      frame = 0;
      if (area.hidden || document.hidden) return;
      if (measure && pointer) {
        for (const [canvas, m] of models) {
          const box = canvas.getBoundingClientRect();
          m.cx = box.left + box.width*m.x; m.cy = box.top + box.height*m.y;
        }
        measure = false;
      }
      let moving = false;
      for (const m of models.values()) {
        const yaw = pointer ? 36*Math.tanh((pointer.x-m.cx)/170)-14 : 0;
        const pitch = pointer ? 20*Math.tanh((pointer.y-m.cy)/155)-6 : 0;
        if (m.yaw === yaw && m.pitch === pitch) continue;
        const near = Math.abs(yaw-m.yaw)+Math.abs(pitch-m.pitch) < .45;
        m.yaw = near ? yaw : m.yaw+(yaw-m.yaw)*.32;
        m.pitch = near ? pitch : m.pitch+(pitch-m.pitch)*.32;
        m.look(m.yaw,m.pitch);
        if (!near) moving = true;
      }
      if (moving) frame = requestAnimationFrame(tick);
    }
    function schedule() {
      if (!frame && models.size && !area.hidden) frame = requestAnimationFrame(tick);
    }
    function reset() { pointer = null; schedule(); }
    function resize() { measure = true; schedule(); }
    window.addEventListener('resize',resize);
    area.addEventListener('transitionend',resize);
    area.addEventListener('pointerenter',resize);
    area.addEventListener('pointermove',e => {
      if (e.pointerType === 'touch' || reduced.matches) return;
      pointer = {x:e.clientX,y:e.clientY}; schedule();
    });
    area.addEventListener('pointerleave',reset);
    window.addEventListener('blur',reset);
    reduced.addEventListener('change',reset);
    return {
      add(canvas, model) { models.set(canvas,{...model,yaw:0,pitch:0}); resize(); },
      remove(canvas) { models.delete(canvas); },
      clear() {
        models.clear(); cancelAnimationFrame(frame); frame = 0; pointer = null;
      }
    };
  }

  function draw(canvas, data) {
    try {
      const model = playerBoxes(data);
      return {...paint(canvas,model.boxes,data.images),missing:model.missing};
    } catch {
      // A mod mesh with an unfamiliar format must not hide the skin or block item editing.
      return {...paint(canvas,playerBoxes({...data,armor:[]}).boxes,data.images),missing:[0,1,2,3]};
    }
  }

  let inventory;
  function show(data) {
    const canvas = $('role-portrait'), error = $('skin-status');
    inventory ??= follow($('role'));
    inventory.clear();
    canvas.hidden = true; error.hidden = false;
    if (!data.images.skin) { error.textContent = '未找到本机皮肤'; return; }
    const model = draw(canvas,data), missing = model.missing;
    const partial = [...$('role-armor').children].some((b,i) =>
      b.querySelector('.rm-icon') && (!data.images[data.armor[i]] || missing.includes(i)));
    const description = (data.custom ? '本机缓存皮肤' : '默认皮肤') + (partial ? '，部分护甲仅在装备格显示' : '');
    canvas.title = description; canvas.setAttribute('aria-label',description);
    canvas.hidden = false; error.hidden = true;
    inventory.add(canvas,model);
  }
  return {decode,vitals,show,draw,follow};
})();
