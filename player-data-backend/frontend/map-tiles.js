// View coverage is determined by the camera, including the elevation of the
// terrain. The yellow box is never an input to this module.
const MapTiles = (() => {
  'use strict';
  const SIDE=64, BASE=16777216, CUT=4194304;
  const clamp=(x,a,b)=>Math.max(a,Math.min(b,x));
  const key=(x,z)=>x+'/'+z;
  const frontPlane=(scale,hh,sp)=>scale<4.6 ? 1e8 : hh*(.58+Math.max(0,7-scale)*.53)/sp;

  function create(canvas,read,redraw,images,report) {
    const cache=new Map(), workers=[], jobs=[], pending=new Set();
    const url=URL.createObjectURL(new Blob(['(',TileMesher.toString(),')();'],{type:'text/javascript'}));
    const far=MapSurface.create(args=>read('world-map',args),()=>{status(); redraw();},fail);
    let visible=[], queued=[], serial=0, timer, reading=false, closed=false, range, farView=false;
    let shown=[], caps=[], previous='', problem='', lastCount=-1, lastPaint=0, bytes=0, overview;
    const busy=()=>visible.reduce((n,t)=>n+Number(!cache.has(t.key)),0);
    function status() {
      const count=farView ? Number(far.pending) : busy();
      if (count!==lastCount) {
        canvas.dataset.pending=count;
        canvas.dataset.loaded=farView ? 1-count : visible.length-count;
        lastCount=count;
      }
    }
    function fail(error) {
      if (closed || problem) return;
      problem=error;
      report(error);
    }
    function store(part) {
      if (closed || part.serial!==serial) return;
      pending.delete(part.key);
      part.bytes=part.height ? part.faces.byteLength*2+part.offsets.byteLength+part.runs.byteLength : 0;
      bytes+=part.bytes;
      cache.set(part.key,part);
      const old=lastCount;
      status();
      const now=performance.now();
      if (old!==lastCount && (!lastCount || now-lastPaint>=50)) {
        lastPaint=now;
        redraw();
      }
      if (!lastCount) trim();
    }
    function process() {
      if (closed) return;
      for (const worker of workers) {
        if (!jobs.length) break;
        if (worker.part) continue;
        const part=worker.part=jobs.shift();
        worker.postMessage({tile:part.tile,styles:part.styles,climate:part.climate});
      }
      if (!reading && !timer && jobs.length<12 && queued.length) pump();
    }
    const concurrency=clamp(Math.floor((navigator.hardwareConcurrency || 4)/2),2,4);
    for (let i=0;i<concurrency;i++) {
      const worker=new Worker(url);
      worker.onmessage=e=>{
        const part=worker.part;
        worker.part=null;
        delete part.tile; delete part.climate;
        Object.assign(part,e.data);
        store(part); process();
      };
      worker.onerror=e=>{
        const part=worker.part;
        worker.part=null;
        if (part) store({key:part.key,serial:part.serial,height:0});
        fail('生成三维地图失败，'+e.message);
        process();
      };
      workers.push(worker);
    }

    async function pump() {
      timer=null;
      if (closed || reading || !queued.length || jobs.length>=12) return;
      const stamp=serial, next=queued.splice(0,20);
      for (const t of next) pending.add(t.key);
      reading=true;
      const result=await read('world-tiles',{...range,tiles:next.map(({x,z})=>({x,z}))});
      if (closed) return;
      if (stamp!==serial) { reading=false; process(); return; }
      if (result.ok) {
        const {palette,biomes,tiles,skipped}=result.result;
        const styles=palette.map(TerrainData.blockStyle);
        const climate=biomes.map(b=>TerrainPalette.biomes[b] || TerrainPalette.biomes['minecraft:plains']);
        const colors=await images(palette.filter((id,i)=>styles[i].solid && styles[i].tint<0 ||
          !id.startsWith('minecraft:') && !TerrainPalette.blocks[id]));
        if (closed) return;
        if (stamp!==serial) { reading=false; process(); return; }
        for (let i=0;i<styles.length;i++) {
          const color=colors?.get(palette[i]);
          if (color && styles[i].tint<0 && !styles[i].fixed) styles[i].top=styles[i].side=color;
        }
        if (skipped) fail('有区块无法读取，已留空。');
        for (const tile of tiles) {
          const {x,z,low,height}=tile;
          const part={x,z,low,height,key:key(x,z),serial};
          if (!height) store(part);
          else jobs.push({...part,styles,climate,palette,tile});
        }
      } else {
        fail(result.error?.message || '地图区块读取失败');
        for (const part of next) store({...part,height:0,serial});
      }
      reading=false;
      process();
    }
    function trim() {
      // Account for the CPU and GPU copies of face data. Only old off-screen
      // tiles can be evicted; a wide view never loses a visible corner.
      const budget=448*1024*1024;
      if (bytes<=budget && cache.size<=1024) return;
      const keep=new Set(visible.map(p=>p.key));
      for (const [k,item] of cache) {
        if (keep.has(k)) continue;
        item.release?.(); bytes-=item.bytes; cache.delete(k);
        if (bytes<=budget && cache.size<=1024) break;
      }
    }
    function pause() {
      previous='';
      far.pause(); farView=false;
      visible=[]; queued=[];
      clearTimeout(timer); timer=null;
      lastCount=-1; status();
      trim();
    }
    function update(camera,cut,low,high,ratio) {
      const {center:c,yaw,pitch,scale}=camera;
      const width=canvas.width,height=canvas.height,k=ratio*scale;
      const stamp=[c.x,c.y,c.z,yaw,pitch,scale,cut,low,high,width,height].join('/');
      if (previous===stamp) return;
      previous=stamp;
      const sin=Math.sin(yaw),cos=Math.cos(yaw),sp=Math.sin(pitch),cp=Math.cos(pitch);
      const hw=width/(2*k),hh=height/(2*k);
      // Extending the slider alone must not discard everything on screen.
      // Move the data window only when the current slice needs a new layer.
      const ceiling=Number.isFinite(cut) ? cut : high;
      const floor=Math.max(low,Math.floor(c.y)-32);
      if (!range || floor<range.minY || ceiling>range.maxY) {
        const minY=clamp(Math.floor(Math.min(low,0)/64)*64,Math.max(-2048,Math.ceil((ceiling-511)/16)*16),1536);
        range={minY,maxY:Math.min(minY+511,Math.max(high,319))};
        serial++;
        for (const item of cache.values()) item.release?.();
        cache.clear(); bytes=0; pending.clear(); jobs.length=0;
      }
      // Project both ends of the height interval, then reject squares outside
      // either axis of the rotated viewport. The margin absorbs small pans.
      const z0=(-hh+cp*(range.minY-c.y))/sp;
      const z1=Math.min(frontPlane(scale,hh,sp),(hh+cp*(Math.min(cut,range.maxY)+1-c.y))/sp);
      // When a pixel covers multiple columns, average them at the same scale
      // across the entire image. High-DPI monitors can resolve more columns.
      farView=k*k*sp<1;
      if (farView) {
        const mid=(z0+z1)*.5, half=(z1-z0)*.5;
        far.update(c.x+mid*sin,c.z+mid*cos,Math.abs(hw*cos)+Math.abs(half*sin),
          Math.abs(hw*sin)+Math.abs(half*cos),cut);
        queued=[];
        lastCount=-1; status();
        return;
      }
      far.pause();
      const extent=32*(Math.abs(sin)+Math.abs(cos)), edge=hw+extent+6;
      const minD=z0-extent-6, maxD=z1+extent+6;
      const l=clamp(Math.floor((c.x-Math.abs(hw*cos)+Math.min(z0*sin,z1*sin)-6)/SIDE),-468750,468749);
      const r=clamp(Math.floor((c.x+Math.abs(hw*cos)+Math.max(z0*sin,z1*sin)+6)/SIDE),-468750,468749);
      const b=clamp(Math.floor((c.z-Math.abs(hw*sin)+Math.min(z0*cos,z1*cos)-6)/SIDE),-468750,468749);
      const t=clamp(Math.floor((c.z+Math.abs(hw*sin)+Math.max(z0*cos,z1*cos)+6)/SIDE),-468750,468749);
      visible=[];
      for(let i=l;i<=r;i++) for(let j=b;j<=t;j++) {
        const x=i*SIDE,z=j*SIDE,dx=x+32-c.x,dz=z+32-c.z;
        const u=dx*cos-dz*sin,v=dx*sin+dz*cos;
        if (Math.abs(u)>edge || v<minD || v>maxD) continue;
        const score=Math.max(Math.abs(u)/hw,Math.abs(v*sp)/hh);
        visible.push({x,z,key:key(x,z),score});
      }
      visible.sort((a,b)=>a.score-b.score);
      const groups=new Map();
      for (const p of visible) {
        const hit=cache.get(p.key);
        if (hit) {
          cache.delete(p.key);
          cache.set(p.key,hit);
        } else if (!pending.has(p.key)) {
          // Neighbours in the same read share their rim chunks. Visit the
          // groups in screen-priority order, then emit a contiguous batch.
          const group=key(p.x>>8,p.z>>8);
          if (!groups.has(group)) groups.set(group,[]);
          groups.get(group).push(p);
        }
      }
      queued=Array.from(groups.values()).flat();
      trim(); lastCount=-1; status();
      if (queued.length && !timer && !reading) timer=setTimeout(pump,cache.size ? 80 : 0);
    }
    function close() {
      closed=true; clearTimeout(timer);
      for (const worker of workers) worker.terminate();
      URL.revokeObjectURL(url);
      for (const part of cache.values()) part.release?.();
      cache.clear(); jobs.length=0; far.close();
      delete canvas.dataset.pending; delete canvas.dataset.loaded;
    }

    function pick(id) {
      if (id<0) return null;
      if (id<BASE) return caps[id-CUT];
      let a=0,b=shown.length;
      while (a+1<b) {
        const m=(a+b)>>1;
        if (shown[m].base<=id) a=m;
        else b=m;
      }
      const part=shown[a];
      if (!part) return null;
      const index=(id-part.base)*4, word=part.faces[index];
      return {x:part.x+(word&63),z:part.z+((word>>6)&63),y:((word>>12)&4095)-2048,
        name:part.palette[part.faces[index+3]]};
    }

    function draw(camera,cut,quad,gpu,width,height,k,textures) {
      const {center:c,yaw,pitch,scale}=camera;
      const sin=Math.sin(yaw),cos=Math.cos(yaw),sp=Math.sin(pitch),cp=Math.cos(pitch);
      const east=sin>0,south=cos>0;
      const hw=width/(2*k),hh=height/(2*k);
      const edge=32*(Math.abs(sin)+Math.abs(cos));
      // At inspection scale open the front of the terrain. This is one world
      // plane, not one wall around each tile or around the selected house.
      const limit=frontPlane(scale,hh,sp);
      const plane={x:sin,z:cos,limit};
      shown=[]; caps=[];
      overview=farView && far.active;
      if (overview) { MapSurface.draw(overview,camera,quad,width,height,k); return; }
      let base=BASE;
      gpu?.beginTiles(plane,Math.min(2047,cut));
      for(const p of visible) {
        const part=cache.get(p.key);
        if (!part?.height || part.low>cut) continue;
        const dx=p.x+32-c.x,dz=p.z+32-c.z,v=dx*sin+dz*cos;
        if (v-edge>limit || (v-edge)*sp-(Math.min(cut,part.top)+1-c.y)*cp>hh ||
            (v+edge)*sp-(part.low-c.y)*cp< -hh) continue;
        part.base=base;
        shown.push(part);
        if (gpu) gpu.tile(part,base,east,south);
        else software(part,quad,plane,c,cut,east,south);
        base+=part.faces.length/4;
      }
      gpu?.endTiles();
      if (cut===Infinity && limit===1e8) return;
      for (const part of shown) {
        const {x:X,z:Z,low,top,offsets,runs,palette,styles}=part;
        const near=(X+32-c.x)*sin+(Z+32-c.z)*cos;
        if ((cut<low || cut>=top) && near+edge+1<limit) continue;
        const high=Math.min(cut,top);
        const lower=Math.max(low,Math.floor(c.y+((near-edge)*sp-hh)/cp)-1);
        for (let z=0;z<SIDE;z++) for(let x=0;x<SIDE;x++) {
          const wx=X+x,wz=Z+z;
          const depth=(wx+.5-c.x)*sin+(wz+.5-c.z)*cos;
          if (depth>limit || Math.abs((wx-c.x)*cos-(wz-c.z)*sin)>hw+2) continue;
          const fx=depth+Math.abs(sin)>limit,fz=depth+Math.abs(cos)>limit;
          const begin=fx||fz ? lower : cut;
          if (begin>high) continue;
          const col=z*SIDE+x;
          let run=offsets[col];
          for(let y=begin;y<=high;y++) {
            while ((runs[run]>>>16)<=y-low) run++;
            const id=runs[run]&65535, style=styles[id];
            if (!id || !style.kind || style.plant) continue;
            const lid=y===cut && y<top && ((runs[run]>>>16)>y+1-low || (runs[run+1]&65535));
            if (!lid && !fx && !fz) continue;
            const name=palette[id], color=style.top;
            const rgb=0xff000000 | color[0] | color[1]<<8 | color[2]<<16;
            const texture=textures.get(name);
            const index=CUT+caps.length;
            caps.push({x:wx,y,z:wz,name});
            if (lid) quad(wx,y+1,wz,0,1,1,null,index,style.container,rgb,texture);
            if (fx) quad(wx+Number(east),y,wz,1,1,1,null,index,style.container,rgb,texture);
            if (fz) quad(wx,y,wz+Number(south),2,1,1,null,index,style.container,rgb,texture);
          }
        }
      }
    }
    return {update,draw,pick,pause,close,get overview(){return overview;}};
  }

  function software(part,quad,plane,c,cut,east,south) {
    const {faces,groups}=part, shades=new Uint8Array(12);
    for (const d of [0,east?1:3,south?2:4]) {
      for(let i=groups[d];i<groups[d+1];i++) {
        const k=i*4,word=faces[k],x=part.x+(word&63),z=part.z+((word>>6)&63),y=((word>>12)&4095)-2048;
        if (y>cut || (x+.5-c.x)*plane.x+(z+.5-c.z)*plane.z>plane.limit) continue;
        const kind=(word>>24)&7,base=faces[k+1],ambient=faces[k+2];
        for(let j=0;j<4;j++) {
          const a=((ambient>>>(8*j))&255)/255;
          shades[j*3]=(base&255)*a; shades[j*3+1]=((base>>8)&255)*a; shades[j*3+2]=(base>>16)*a;
        }
        const mark=!!(word&0x8000000);
        if(kind===5) quad(x+.3,y+.35,z+.3,0,.4,.4,shades,part.base+i);
        else quad(x+Number(d===1),y+Number(!d),z+Number(d===2),d===0 ? 0 : d%2 ? 1 : 2,1,1,shades,part.base+i,mark);
      }
    }
  }
  return {create,CUT};
})();
