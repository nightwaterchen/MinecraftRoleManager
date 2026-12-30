// Single map and camera for exploration. The editor retains the survey for returning to the same view.
const HouseMap = (() => {
  'use strict';
  const $ = id => document.getElementById('map-' + id);
  const clamp = (v,min,max) => Math.max(min,Math.min(max,v));
  const axes = ['x','z','y'];
  const boxOf = ({ origin, size }) => ({ min:{...origin}, max:{ x:origin.x+size.x-1, y:origin.y+size.y-1, z:origin.z+size.z-1 } });
  const mid = box => Object.fromEntries(axes.map(a => [a, (box.min[a]+box.max[a]+1)/2]));
  const size = box => axes.map(a => box.max[a]-box.min[a]+1);
  function around(p, radius, down, up) {
    const x = Math.floor(clamp(p.x,-30000000+radius,30000000-radius));
    const z = Math.floor(clamp(p.z,-30000000+radius,30000000-radius));
    const y = Math.floor(clamp(p.y,-2048,2047));
    return { min:{x:x-radius,y:Math.max(y-down,-2048),z:z-radius},
      max:{x:x+radius,y:Math.min(y+up,2047),z:z+radius} };
  }
  const turns = { yaw:Math.PI*.25, pitch:Math.PI/6 };
  function create({ call, packOf, back, store, tools }) {
    const page = document.getElementById('overview'), canvas = $('scene'), scene = HouseScene.create(canvas);
    let source, busy, player, home, playerDimension, view, survey, surface, textures, cacheMap;
    let drag, request, dirty, motion, hover, selection, seed, edits, history, feet, mode, pending, manualStart;
    const stage = () => feet !== null;
    const world = () => ({world:source.w.path, player:source.player.id, cacheMap});
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const supported = () => source.info.edition==='bedrock' || source.info.dataVersion===3465;
    const panoramic = () => !selection && view.cut===view.high;
    const editing = () => !!selection && !stage();
    function message(text = '', error = false) {
      // At high zoom a face handle can reach any edge of the canvas. Use
      // the existing note space while adjusting a selection, not the handles.
      const state=$('state'), inline=editing() && !!text;
      const host=inline ? $('note').parentElement : canvas.parentElement;
      if (state.parentElement!==host) host.append(state);
      $('note').hidden=inline;
      state.textContent=text; state.hidden=!text;
      state.classList.toggle('error',error);
    }
    async function send(command, args) {
      const r = await call({command,...args});
      if (!r.ok) throw Object.assign(new Error(r.error?.message || '读取地图失败'),{code:r.error?.code});
      return r.result;
    }
    async function run(text, fn) {
      if (busy) return;
      busy = true; page.setAttribute('aria-busy','true');
      $('tip').hidden = true; motion = hover = null;
      message(text);
      try { await fn(); }
      catch (e) { message(e.message, true); }
      finally { busy = false; page.removeAttribute('aria-busy'); if (!page.hidden) controls(); }
    }
    function flush(now=performance.now()) {
      if (request) cancelAnimationFrame(request);
      request = 0;
      if (!view) return;
      if (motion) stepZoom(now);
      if (dirty) {
        scene.paint(view.model,view.camera,panoramic() ? Infinity : view.cut,selection ? null : surface,view.low,view.high,textures);
        if (!selection) mapNote();
        if (hover && !motion && !drag && !busy) tooltip(hover);
      }
      dirty = false;
      scene.overlay(pending || selection, feet,
        !selection && playerDimension===view.data.dimension && player.y<=view.cut ? player : null, drag?.handle);
      if (editing()) positionHandles();
      if (motion) draw();
    }
    function draw(repaint=true) {
      dirty ||= repaint;
      if (!request) request = requestAnimationFrame(flush);
    }
    function resize() { scene.resize(); if (view) draw(); }

    function problem(bounds) {
      const {limit, maxVolume} = view.data;
      const lengths = size(bounds);
      for (const a of axes) {
        const lo=bounds.min[a], hi=bounds.max[a];
        if (!Number.isInteger(lo) || !Number.isInteger(hi)) return '请填写完整的整数坐标';
        if (lo>hi) return a.toUpperCase()+' 最小值不能大于最大值';
        if (lo < (a==='y' ? -2048 : -30000000) || hi > (a==='y' ? 2047 : 30000000)) return '坐标超出世界范围';
        if (hi-lo+1>limit[a]) {
          const edition=source.info.edition==='bedrock' ? '基岩版附加包' : 'Java';
          return a.toUpperCase()+' 方向 '+(hi-lo+1)+' 格，超出 '+(hi-lo+1-limit[a])+' 格。'+
            edition+' 单栋各边最多 '+[limit.x,limit.y,limit.z].join(' × ')+' 格。';
        }
      }
      const volume=lengths.reduce((p,n)=>p*n,1);
      if (volume>maxVolume)
        return '包围体积 '+volume.toLocaleString('zh-CN')+' 格，最多 '+maxVolume.toLocaleString('zh-CN')+' 格。';
      return '';
    }
    function populate(bounds) {
      for (const a of axes) for (const edge of ['min','max']) $(edge+'-'+a).value = bounds[edge][a];
    }
    function mapNote() {
      if (manualStart) {
        $('note').textContent='可从 '+[manualStart.x,manualStart.y,manualStart.z].join(', ')+' 这一格开始手动扩展，或改点另一座房屋。';
        return;
      }
      const left=Number(canvas.dataset.pending), loaded=Number(canvas.dataset.loaded);
      const label = left>0 ? '正在读取地图　'+Math.floor(100*loaded/(loaded+left))+'%' :
        '剖面只改变视图。选房后可单独调整六个方向。';
      if ($('note').textContent!==label) $('note').textContent=label;
    }
    function dimensions(box) {
      const [x,z,y] = size(box);
      $('size').textContent = [x,y,z].join(' × ')+' 格';
    }
    function controls() {
      const editingNow = editing();
      $('title').textContent = !selection ? '三维地图 · 打包房屋' : stage() ? '地图打包 · 选择地基' : '地图打包 · 调整选区';
      const label = packOf(source.w)+' · '+source.w.name+(view ? ' · '+TerrainData.dimShort(view.data.dimension) : '');
      $('world').textContent = label; $('world').title = label;
      $('back').textContent = stage() ? '调整选区' : '返回背包';
      $('navigation').hidden = !!selection; $('selection').hidden = !editingNow;
      $('grips').hidden = !editingNow; $('foundation').hidden = !stage(); $('summary').hidden = !selection;
      $('player').disabled = !player; $('spawn').disabled = !home;
      $('spawn').title = home ? (home.personal ? '玩家重生点' : '世界出生点')+' · '+[home.x,home.y,home.z].join(', ') : '存档中未记录重生点';
      $('out').disabled = $('in').disabled = $('cut').disabled = !view;
      zoomLabel();
      $('height').textContent = !view ? '' : panoramic() ? '全高' : 'Y'+view.cut;
      $('save').hidden = !selection && !manualStart;
      $('save').textContent = manualStart ? '从此格手动选取' : stage() ? '保存房屋包' : '选择地基　›';
      $('note').classList.remove('error');
      $('hint').textContent = '单击选房 · 左键平移 · 右键旋转 · 滚轮缩放';
      canvas.style.cursor = editingNow && mode!=='pan' || stage() ? 'crosshair' : 'grab';
      if (!selection) { $('save').disabled=!manualStart; mapNote(); return; }
      const box = pending || selection, invalid = problem(box);
      dimensions(box);
      const {removed,kept,rooms} = view.data.cut, restore=$('restore').checked;
      const count = kept+(restore ? removed : 0);
      $('save').disabled = !count || !!invalid;
      $('undo').disabled = history.length===0;
      for (const b of $('modes').children) b.setAttribute('aria-pressed',String(mode===b.dataset.mode));
      $('totals').textContent = '保留方块 '+count.toLocaleString('zh-CN')+' 格\n室内空气 '+rooms.toLocaleString('zh-CN')+' 格';
      $('restore').title = '恢复筛掉的 '+removed.toLocaleString('zh-CN')+' 格，手动剔除的方块仍会排除。';
      $('detail').textContent = stage() ? '只清空室内，保留屋外和剔除处的地形。' :
        mode==='add' ? '灰蓝色为未选方块，点击或拖框补选。' :
        mode==='remove' ? '单击或拖框剔除可见方块。' : '拖动六面标记调整范围，单击或框选可修改方块。';
      const wide = size(box).some((n,i)=>n>[64,64,256][i]);
      const note = invalid || (!count ? '没有保留的方块，请补选或恢复地形。' :
        !supported() ? '此版本使用原生结构，保存到房屋方块栏。' :
        ($('bag').checked ? '背包放不下时，存入房屋方块栏。' : '单独存入房屋方块栏。') +
        (wide && source.info.dataVersion===3465 ? '展开需 HouseBridge 0.3.1。' : ''));
      $('note').textContent = note; $('note').classList.toggle('error',!!invalid||!count);
      $('hint').textContent = mode==='pan' ? '拖动边缘调整六个面 · 右键旋转 · 滚轮缩放' : '单击一格 · 拖框多格 · 中键平移 · 滚轮缩放';
      if (stage()) {
        $('feet').textContent = 'Y '+feet;
        $('down').disabled = feet<=selection.min.y; $('up').disabled = feet>selection.max.y;
        const depth=feet-selection.min.y;
        $('hint').textContent = depth ? '地基下方 '+depth+' 层随房屋埋入地下' : '底面对齐玩家脚底';
      }
    }
    function modelFor(data) {
      return HouseScene.voxels(data,$('restore').checked,textures,editing() && mode==='add');
    }
    function show(next) {
      view=next; hover=motion=drag=pending=manualStart=null; $('tip').hidden=true;
      $('cut').min=view.low; $('cut').max=view.high; $('cut').value=view.cut;
      if (selection) {
        surface?.pause(); populate(selection);
        view.model=modelFor(view.data); loadTextures(view.model.materials,view.data.world,textures);
      } else if (surface?.dimension!==view.data.dimension) {
        surface?.close();
        const args = {...world(),dimension:view.data.dimension};
        const mapWorld = view.data.world, cache = textures;
        surface=MapTiles.create(canvas,(command,req)=>call({command,...args,...req}),
          ()=>draw(),ids=>loadTextures(ids,mapWorld,cache),error=>message(error,true));
        surface.dimension = args.dimension;
      }
      controls(); draw(); message(view.data.notice);
    }
    function close() {
      surface?.close();
      if (cacheMap) call({command:'world-map-close'});
      if (request) cancelAnimationFrame(request);
      view=survey=selection=seed=edits=history=drag=textures=surface=motion=hover=pending=null;
      request=0; cacheMap=false; feet=manualStart=null; scene.clear();
    }
    async function loadTextures(materials, mapWorld, cache) {
      const ids = materials.filter(id => !cache.has(id));
      cache.colors ??= new Map();
      if (!ids.length) return cache.colors;
      if (ids.length>256) await loadTextures(ids.splice(256),mapWorld,cache);
      if (cache!==textures) return;
      for (const id of ids) cache.set(id,null);
      const r = await call({command:'block-images',world:source.w.path,source:mapWorld,ids});
      if (!r.ok || cache !== textures) return;
      await Promise.all(Object.entries(r.result).map(async ([id,png]) => {
        cache.set(id,await HouseScene.texture(png,cache.colors,id));
      }));
      if (cache===textures && view && selection) draw();
      return cache.colors;
    }
    function local(data, center, scale) {
      const camera = { ...(view?.camera || turns), center, scale };
      const low = data.origin.y, high = boxOf(data).max.y;
      return { data, camera, low, high, cut:high, baseY:center.y };
    }
    const read = (bounds, dimension, refine = false) => send('house-blocks',
      { ...world(), selection:{ mode:'box', bounds }, dimension, refine });

    function nearby(data, at) {
      const center = { x:Math.floor(at.x)+.5, y:Math.round(at.y)+3, z:Math.floor(at.z)+.5 };
      const next = local(data,center,2.65);
      // A player on a roof or in flight can be many storeys above the ground.
      // Sample the first solid block below their feet over the entire footprint.
      const { SX,SY,SZ,origin,kinds } = TerrainData.parse(data), ground = [];
      for (let x = 0; x < SX; x+=2) for (let z = 0; z < SZ; z+=2) {
        for (let y = Math.min(SY-1, Math.floor(at.y)-origin.y); y >= 0; y--) {
          if (TerrainData.SOLID[kinds[(x*SY+y)*SZ+z]]) {
            ground.push(y+origin.y); break;
          }
        }
      }
      if (ground.length) {
        ground.sort((a,b)=>a-b);
        const floor = ground[ground.length >> 1];
        center.y = next.baseY = Math.min(center.y,Math.round((floor+at.y)/2)+5);
      }
      show(next);
    }
    function locate(at,dimension) {
      return run('正在读取附近方块…', async () => {
        const data = await read(around(at,31,64,44),dimension);
        nearby(data,at);
      });
    }
    function open(which) {
      if (busy) return;
      close(); resize(); source=which; player=home=null; textures=new Map(); mode='pan';
      $('brush').hidden=true;
      cacheMap = source.info.edition==='bedrock' || /\.(mcworld|zip)$/i.test(source.w.path);
      $('restore').checked=false;
      $('bag').checked=supported(); $('bag').disabled=!supported();
      $('tool-list').querySelector('[data-tool=selector]').hidden=!supported();
      $('tool-list').querySelector('[data-tool=open]').textContent=supported() ? '装入已有房屋包' : '导入原生结构到副本';
      controls();
      return run('正在读取三维地图…',async ()=>{
        const data=await send('house-blocks',{...world(),selection:{mode:'around-player',radius:31,up:44,down:64}});
        player=data.player || data.center; playerDimension=data.dimension; home=data.respawn;
        nearby(data,player);
        canvas.focus({preventScroll:true});
      });
    }
    function requestSelection(box,changes) {
      const selection=seed ? {mode:'building',seed,bounds:box} : {mode:'box',bounds:box};
      if (changes.size) {
        const add=[],remove=[], [width,depth,height]=size(box);
        for (const [key,include] of changes) {
          const [x,y,z]=key.split(',').map(Number);
          const a=x-box.min.x,b=y-box.min.y,c=z-box.min.z;
          if (a>=0 && b>=0 && c>=0 && a<width && b<height && c<depth)
            (include ? add : remove).push((a*height+b)*depth+c);
        }
        selection.edits={add,remove};
      }
      return selection;
    }
    function autoCut(data) {
      if (!data.cut.rooms) return data.origin.y+data.size.y-1;
      const m=atob(data.cut.mask),{y:h,z:d}=data.size;
      const floors=new Uint32Array(h);
      for (let i=0;i<m.length;i++) if (m.charCodeAt(i)===3) floors[Math.floor(i/d)%h]++;
      // Start in an occupied storey. The slider can reveal the full roof without
      // changing the stored bounds or removing the blocks above the slice.
      let left=Math.ceil(data.cut.rooms*.65);
      for (let i=0;i<h;i++) if ((left-=floors[i])<=0) return data.origin.y+i;
      return data.origin.y+h-1;
    }
    function identify(hit,manual=false) {
      if (!hit?.name) return message('请点已加载的建筑方块，远处可先用滚轮放大。');
      return run('正在查找相连的屋顶、墙体和室内空间…',async ()=>{
        manualStart=null;
        const at={x:hit.x,y:hit.y,z:hit.z};
        const request=manual ? {mode:'box',bounds:{min:at,max:at},edits:{add:[0]}} : {mode:'building',seed:at};
        let data;
        try { data=await send('house-blocks',{...world(),dimension:view.data.dimension,selection:request}); }
        catch (e) {
          if (!manual && ['selection_too_large','missing_chunk'].includes(e.code)) manualStart=hit;
          throw e;
        }
        const bounds=boxOf(data);
        const next=local(data,mid(bounds),scene.fit(bounds,view.camera));
        next.cut=autoCut(data);
        survey=view; seed=manual ? null : at; selection=bounds;
        edits=new Map(); history=[]; mode='pan'; $('restore').checked=false;
        if (manual) edits.set([at.x,at.y,at.z].join(','),true);
        show(next);
      });
    }
    function revise(bounds,changes=edits,undo=null) {
      const invalid=problem(bounds);
      if (invalid) { pending=null; populate(selection); controls(); message(invalid,true); return; }
      return run('正在更新截面…',async ()=>{
        let data;
        try {
          data=await send('house-blocks',{...world(),dimension:view.data.dimension,selection:requestSelection(bounds,changes)});
        } finally {
          pending=null; populate(selection);
        }
        if (undo) history.pop();
        else history.push({bounds:selection,edits,cut:view.cut});
        const next=local(data,view.camera.center,view.camera.scale);
        next.baseY=view.baseY;
        next.cut=clamp(undo ? undo.cut : view.cut===view.high ? next.high : view.cut,next.low,next.high);
        if (!undo) {
          if (bounds.max.y>selection.max.y) next.cut=next.high;
          else if (bounds.min.y<selection.min.y) next.cut=Math.min(next.cut,selection.min.y-1);
        }
        selection=bounds; edits=changes;
        show(next);
      });
    }
    function paintBlocks(ids,add) {
      const next=new Map(edits);
      const {origin,size:s}=view.data;
      let changed=false;
      for (const i of ids) {
        if (i<0 || i>=s.x*s.y*s.z) continue;
        const key=[origin.x+Math.floor(i/(s.y*s.z)),origin.y+Math.floor(i/s.z)%s.y,origin.z+i%s.z].join(',');
        if (next.get(key)!==add) { next.set(key,add); changed=true; }
      }
      if (!changed) { message('未选到可修改的方块。'); return; }
      return revise(selection,next);
    }
    function refreshCut() {
      view.model=modelFor(view.data); loadTextures(view.model.materials,view.data.world,textures);
      message(); controls(); draw();
    }
    for (const b of $('modes').children) b.onclick=()=>{
      if (!editing() || busy) return;
      const before=mode;
      mode=b.dataset.mode;
      if (mode==='add' || before==='add') refreshCut(); else { message(); controls(); }
    };
    $('undo').onclick=()=>{
      if (busy || !editing() || !history.length) return;
      const last=history.at(-1);
      if ('restore' in last) { $('restore').checked=history.pop().restore; refreshCut(); }
      else revise(last.bounds,last.edits,last);
    };
    $('reset').onclick=()=>{
      if (busy || !editing()) return;
      selection=seed=edits=history=null; mode='pan';
      show(survey); survey=null;
    };
    $('restore').onchange=()=>{
      if (!selection || busy) return;
      history.push({restore:!$('restore').checked}); refreshCut();
    };
    function setFeet(y) {
      feet=clamp(y,selection.min.y,selection.max.y+1);
      message(); controls(); draw(false);
    }
    $('down').onclick=()=>{ if (!busy) setFeet(feet-1); };
    $('up').onclick=()=>{ if (!busy) setFeet(feet+1); };
    $('player').onclick=()=>locate(player,playerDimension);
    $('spawn').onclick=()=>locate(home,home.dimension);
    $('back').onclick=()=>{
      if (busy) return;
      if (stage()) { feet=null; refreshCut(); }
      else { close(); back(); }
    };
    $('bag').onchange=controls;
    $('tools').addEventListener('click',()=>{
      const r=$('tools').getBoundingClientRect();
      const menu=$('tool-list');
      menu.style.bottom=(innerHeight-r.top+6)+'px';
      menu.style.right=(innerWidth-r.right)+'px';
    });
    for (const b of $('tool-list').children) b.onclick=()=>{
      $('tool-list').hidePopover();
      run('正在读取…',async ()=>message(await tools(b.dataset.tool)));
    };
    $('save').onclick=()=>{
      if (!busy && manualStart) return identify(manualStart,true);
      if (busy || !selection) return;
      if (pending) return revise(pending);
      if (!stage()) {
        feet=view.data.cut.standingY; mode='pan'; refreshCut(); return;
      }
      return run('',async ()=>{
        const name=(packOf(source.w)+'-'+source.w.name).replace(/[\\/:*?"<>|]+/g,'_');
        const file=await send('host-save-dialog',{name:name+'-'+selection.min.x+'_'+selection.min.z+'.mchouse'});
        if (!file) return;
        const title=file.path.split(/[\\/]/).at(-1).replace(/\.mchouse$/i,'');
        message('正在保存房屋包…');
        const result=await send('house-export',{...world(),dimension:view.data.dimension,
          selection:requestSelection(selection,edits),name:title,standingY:feet,keepTerrain:$('restore').checked,output:file.path});
        try {
          const status=await store(result.output,$('bag').checked);
          close(); back();
          const line=document.getElementById('role-status');
          line.textContent=status; line.hidden=false; line.title=status+'　'+result.output; line.classList.remove('error');
        } catch(e) { message('房屋包已导出到 '+result.output+'，加入背包或房屋栏失败。'+e.message,true); }
      });
    };
    for (const axis of axes) for (const edge of ['min','max']) {
      const field=$(edge+'-'+axis);
      field.oninput=()=>{
        if (!editing() || busy) return;
        pending ??= structuredClone(selection);
        pending[edge][axis]=field.valueAsNumber;
        message(); controls();
      };
      field.onkeydown=e=>{
        if (e.key==='Enter') { e.preventDefault(); field.blur(); }
        if (e.key==='Escape') { pending=null; populate(selection); controls(); field.blur(); }
      };
    }
    $('bounds').addEventListener('focusout',e=>{
      if (pending && !$('bounds').contains(e.relatedTarget)) revise(pending);
    });
    $('cut').oninput=()=>{
      if (busy || !view) return;
      motion=null; view.cut=$('cut').valueAsNumber;
      if (!selection) view.camera.center.y=Math.min(view.baseY,view.cut-2);
      controls(); draw();
    };
    $('cut').onchange=()=>{
      if (busy || !view || selection || view.cut!==view.low || view.cut<=-2048) return;
      view.low=Math.max(-2048,view.low-64);
      $('cut').min=view.low; draw();
    };
    // One continuous scale for the wheel, buttons and keyboard. There is no
    // navigation mode to enter, and no click or pointer-up that changes scale.
    function zoomLabel() {
      const value = view ? view.camera.scale*100/7.6 : 100;
      $('scale').textContent = (value<10 ? value.toFixed(1) : Math.round(value))+'%';
    }
    function stepZoom(now) {
      const camera = view.camera, { point, target, last, end } = motion;
      const remaining = now>=end ? 0 : Math.exp(-Math.max(1,now-last)/35);
      const before = scene.horizontal(point,camera.center.y,camera);
      camera.scale = target*(camera.scale/target)**remaining;
      const after = scene.horizontal(point,camera.center.y,camera);
      camera.center.x += before.x-after.x; camera.center.z += before.z-after.z;
      if (remaining) motion.last = now;
      else motion = null;
      zoomLabel();
    }
    function zoom(factor,point={x:canvas.width/2,y:canvas.height/2}) {
      if (busy || drag || !view) return;
      const scale = motion?.target ?? view.camera.scale;
      const target = clamp(scale*factor, selection ? .3 : .05, 56);
      if (scale===target) return;
      const now = performance.now();
      motion = {point,target,last:motion?.last ?? now,end:now+(reduced.matches ? 0 : 125)};
      draw();
    }
    $('out').onclick = () => zoom(1/1.25);
    $('in').onclick = () => zoom(1.25);
    canvas.onwheel = e => {
      e.preventDefault();
      const delta = e.deltaY * (e.deltaMode === 1 ? 100/3 : e.deltaMode === 2 ? 100 : 1);
      if (delta) {
        hover = scene.point(e);
        zoom(1.06 ** clamp(-delta/100,-2,2),hover);
      }
    };
    canvas.oncontextmenu = e => e.preventDefault();

    function tooltip(p) {
      const hit = scene.pick(p);
      $('tip').hidden = !hit;
      if (!hit) return;
      const name = hit.name ? '　' + hit.name.replace(/^minecraft:/,'') : '';
      $('tip').textContent = [hit.x,hit.y,hit.z].join(', ') + name +
        (stage() ? '　站立 Y=' + (hit.y+1) : '');
    }
    // Six independent controls follow the projected world axes. Their drag distance
    // is measured in world blocks, even after rotating, panning or changing DPI.
    const handles=[];
    for (const [axis,lo,hi] of [['y','下','上'],['x','西','东'],['z','北','南']]) for (const edge of ['min','max']) {
      const b=document.createElement('button'), name=edge==='min'?lo:hi;
      b.type='button'; b.dataset.face=edge+'-'+axis;
      b.title='拖动调整'+name+'面，方向键增减一格'; b.setAttribute('aria-label','调整'+name+'面');
      const handle={b,name,axis,edge,sign:edge==='min'?-1:1};
      handles.push(handle); $('grips').append(b);
      b.onpointerdown=e=>{
        if (busy || drag || e.button!==0 || !editing()) return;
        e.preventDefault(); motion=hover=null; message();
        drag={op:'face',id:e.pointerId,point:scene.point(e),handle,vector:handle.vector};
        b.setPointerCapture(e.pointerId); draw(false);
      };
      b.onpointermove=e=>{
        if (drag?.handle!==handle || drag.id!==e.pointerId) return;
        const p=scene.point(e), [dx,dy]=drag.vector;
        const delta=Math.round(((p.x-drag.point.x)*dx+(p.y-drag.point.y)*dy)/(dx*dx+dy*dy));
        pending=adjusted(handle,delta); populate(pending); controls(); draw(false);
      };
      b.onpointerup=e=>{
        if (drag?.handle!==handle || drag.id!==e.pointerId) return;
        drag=null; b.releasePointerCapture(e.pointerId); draw(false);
        if (pending && pending[edge][axis]!==selection[edge][axis]) revise(pending);
        else { pending=null; populate(selection); controls(); }
      };
      b.onlostpointercapture=()=>{
        if (drag?.handle===handle) { drag=pending=null; populate(selection); controls(); draw(false); }
      };
      b.onkeydown=e=>{
        if (busy || !editing()) return;
        const delta={ArrowRight:1,ArrowUp:1,ArrowLeft:-1,ArrowDown:-1}[e.key];
        if (delta) { e.preventDefault(); revise(adjusted(handle,delta*handle.sign)); }
      };
    }
    function adjusted({edge,axis},delta) {
      const box=structuredClone(selection);
      const n=box[edge][axis]+delta;
      box[edge][axis]=edge==='min' ? Math.min(box.max[axis],n) : Math.max(box.min[axis],n);
      return box;
    }
    function positionHandles() {
      const box=pending || selection;
      if (problem(box)) return;
      const topY=drag?.handle?.axis==='y' ? box.max.y : clamp(view.cut,box.min.y,box.max.y);
      const at=mid({min:box.min,max:{...box.max,y:topY}}), center=scene.project(at.x,at.y,at.z);
      const w=canvas.clientWidth,h=canvas.clientHeight,sx=w/canvas.width,sy=h/canvas.height;
      // Keep the controls outside the projected slice, including the near wall.
      const vectors={};
      let rx=34, ry=22;
      for (const axis of axes) {
        const q={...at}; q[axis]++;
        const step=scene.project(q.x,q.y,q.z);
        const dx=step.x-center.x, dy=step.y-center.y;
        vectors[axis]=[dx,dy];
        rx+=Math.abs(dx)*sx*(at[axis]-box.min[axis]);
        ry+=Math.abs(dy)*sy*(at[axis]-box.min[axis]);
      }
      const placed=[];
      for (const handle of handles) {
        const {axis,b,sign,name}=handle;
        const [dx,dy]=vectors[axis];
        const length=Math.max(.00001,Math.hypot(dx,dy));
        const gain=Math.max(1,2/(sx*length));
        handle.vector=[gain*dx,gain*dy];
        const ux=dx/length*sign, uy=dy/length*sign;
        const reach=Math.min(rx/Math.abs(ux),ry/Math.abs(uy));
        const x=clamp(center.x*sx+ux*reach,32,w-32);
        const y=clamp(center.y*sy+uy*reach,17,h-17);
        let left=x,top=y;
        for (const other of placed) {
          if (Math.abs(other.x-left)<64 && Math.abs(other.y-top)<35) {
            if (axis==='y') top=clamp(other.y+(y<h/2 ? 36:-36),17,h-17);
            else left=clamp(other.x+(x<w/2 ? 66:-66),32,w-32);
          }
        }
        placed.push({x:left,y:top});
        const arrow='→↘↓↙←↖↑↗'[(Math.round(Math.atan2(uy,ux)*4/Math.PI)+8)%8];
        const text=ux<-.1 ? arrow+' '+name : name+' '+arrow;
        if (b.textContent!==text) b.textContent=text;
        b.style.left=left+'px'; b.style.top=top+'px';
      }
    }
    canvas.onpointerdown=e=>{
      if (busy || drag || !view || e.button>2) return;
      e.preventDefault();
      if ($('bounds').contains(document.activeElement)) {
        document.activeElement.blur(); if (busy) return;
      }
      motion=hover=null; $('tip').hidden=true;
      if (request) flush();
      const point=scene.point(e);
      const op=e.button===2 ? 'rotate' : e.button===1 ? 'pan' : stage() ? 'floor' : !selection ? 'identify' : mode;
      drag={point,op,id:e.pointerId,moved:false,camera:structuredClone(view.camera)};
      canvas.setPointerCapture(e.pointerId);
      if (['identify','pan','floor'].includes(op)) canvas.style.cursor='grabbing';
    };
    canvas.onpointermove=e=>{
      if (!view || busy) return;
      const p=scene.point(e);
      if (!drag) { hover=p; if (!motion) tooltip(p); return; }
      if (drag.id!==e.pointerId || drag.op==='face') return;
      const {op,point,camera}=drag;
      const dx=p.x-point.x, dy=p.y-point.y;
      if (Math.hypot(dx,dy) < 3*canvas.width/canvas.getBoundingClientRect().width && !drag.moved) return;
      drag.moved=true;
      if (op==='rotate') {
        const unit=801/Math.min(canvas.width,canvas.height);
        view.camera.yaw=camera.yaw-dx*unit*.007;
        view.camera.pitch=clamp(camera.pitch-dy*unit*.004,.12,Math.PI*.49);
        draw();
      } else if (op==='add' || op==='remove') {
        const brush=$('brush'); brush.hidden=false; brush.classList.toggle('remove',op==='remove');
        brush.style.left=Math.min(point.x,p.x)/canvas.width*100+'%';
        brush.style.top=Math.min(point.y,p.y)/canvas.height*100+'%';
        brush.style.width=Math.abs(dx)/canvas.width*100+'%'; brush.style.height=Math.abs(dy)/canvas.height*100+'%';
      } else {
        const a=scene.horizontal(point,camera.center.y,camera), b=scene.horizontal(p,camera.center.y,camera);
        view.camera.center.x=camera.center.x+a.x-b.x; view.camera.center.z=camera.center.z+a.z-b.z;
        draw();
      }
    };
    canvas.onpointerup=e=>{
      if (!drag || drag.id!==e.pointerId) return;
      const {op,point,moved}=drag;
      drag=null; canvas.releasePointerCapture(e.pointerId);
      $('brush').hidden=true; controls();
      if (op==='add' || op==='remove') return paintBlocks(scene.pickArea(point,moved?scene.point(e):point),op==='add');
      if (moved) return;
      if (op==='identify') return identify(scene.pick(point));
      if (op==='floor') {
        const hit=scene.pick(point);
        if (hit) setFeet(hit.y+1);
      }
    };
    canvas.onlostpointercapture=()=>{ if (drag && drag.op!=='face') { drag=null; $('brush').hidden=true; controls(); } };
    canvas.onpointerleave=()=>{ hover=null; $('tip').hidden=true; };
    canvas.onkeydown = e => {
      if (!view || busy) return;
      if (stage() && ['+','=','-'].includes(e.key)) setFeet(feet + (e.key === '-' ? -1 : 1));
      else if (e.key === '+' || e.key === '=') zoom(1.25);
      else if (e.key === '-') zoom(1/1.25);
      else if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
        view.camera.yaw += e.key === 'ArrowLeft' ? -.15 : .15; draw();
      } else return;
      e.preventDefault();
    };
    return { open, resize };
  }
  return { create };
})();
