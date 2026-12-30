// At continental scale a single pixel covers multiple block columns. Sample
// the entire viewport at one resolution. No height field is composited with
// the 3D blocks, and neither the cursor nor the export box affects the grid.
const MapSurface = (() => {
  'use strict';
  const missing=-32768;
  const bytes=s=>Uint8Array.fromBase64 ? Uint8Array.fromBase64(s) : Uint8Array.from(atob(s),c=>c.charCodeAt(0));
  const clamp=(v,lo,hi)=>Math.min(hi,Math.max(lo,v));

  function materialColor(id) {
    const mat=TerrainLight.material(id,0);
    const rgb=mat.top;
    if (mat.tint>=0) {
      const tint=TerrainPalette.biomes['minecraft:plains'][mat.tint];
      if (mat.tint===2) return 0x347eb7;
      return ((tint>>16)*.79<<16) | (((tint>>8)&255)*.89<<8) | ((tint&255)*.77|0);
    }
    return (rgb[0]<<16)|(rgb[1]<<8)|rgb[2];
  }

  function region(data,job) {
    const {minX,minZ,width,height,scale}=data;
    const land=new Int16Array(bytes(data.land).buffer), wet=bytes(data.water);
    const colors=new Uint32Array(land.length);
    if (data.surfaceIds) {
      const ids=new Uint16Array(bytes(data.surfaceIds).buffer);
      const palette=[0,...data.surfacePalette.map(materialColor)];
      for (let i=0;i<ids.length;i++) colors[i]=palette[ids[i]];
    }
    return {minX,minZ,maxX:minX+width*scale,maxZ:minZ+height*scale,land,wet,colors,width,height,scale,...job};
  }

  function create(read,ready,fail) {
    const cache=[];
    let active, latest, timer, reading=false, closed=false;
    function pause() {
      latest=null;
      clearTimeout(timer);
      timer=null;
    }
    function update(cx,cz,dx,dz,cut) {
      // Allow for a small pan. Snap to a common grid so a new read cannot
      // shift the samples or change the position of the camera.
      const extent=Math.max(dx,dz);
      const step=2**clamp(Math.ceil(Math.log2(extent/448)),0,6);
      const snap=step*32;
      const radius=(Math.ceil(extent/snap)+2)*snap;
      const x=clamp(Math.round(cx/snap)*snap,-30000000,30000000);
      const z=clamp(Math.round(cz/snap)*snap,-30000000,30000000);
      const key=[x,z,radius,cut].join('/');
      const hit=cache.find(r=>r.key===key || (r.cut===cut && r.scale<=step &&
        cx-dx>=r.minX && cx+dx<=r.maxX && cz-dz>=r.minZ && cz+dz<=r.maxZ));
      if (hit) { active=hit; pause(); return; }
      if (active?.cut!==cut) active=null;
      if (latest?.key===key) return;
      pause();
      latest={x,z,radius,key,cut};
      timer=setTimeout(fetchNext,140);
    }
    async function fetchNext() {
      timer=null;
      if (!latest || reading || closed) return;
      const job=latest;
      reading=true;
      const result=await read({center:{x:job.x,z:job.z},radius:job.radius,maxPixels:1024,surface:true,
        ...(Number.isFinite(job.cut) ? {sliceY:job.cut} : {})});
      reading=false;
      if (closed) return;
      if (result.ok) {
        cache.unshift(region(result.result,job));
        if (cache.length>4) cache.pop();
      }
      if (job.key===latest?.key) {
        latest=null;
        if (result.ok) active=cache[0];
        else fail(result.error?.message || '读取远景失败');
        ready();
      } else if (latest && !timer) fetchNext();
    }
    function close() { closed=true; pause(); cache.length=0; active=null; }
    return {update,pause,close,get active(){return active;},get pending(){return !!latest;}};
  }

  function draw(part,camera,quad,W,H,k) {
    const {center,yaw,pitch}=camera;
    const co=Math.cos(yaw),si=Math.sin(yaw),sp=Math.sin(pitch),cp=Math.cos(pitch);
    const east=si>0,south=co>0;
    const halfW=W/(2*k),halfH=H/(2*k);
    const {minX,minZ,width:w,height:h,land,wet,scale:s,colors}=part;
    const dx=east ? 1 : -1, dz=south ? 1 : -1;
    for (let row=0;row<h;row++) {
      const z=minZ+row*s,rz=z-center.z;
      for (let col=0;col<w;col++) {
        const i=row*w+col;
        if (land[i]===missing) continue;
        const x=minX+col*s,rx=x-center.x;
        if (Math.abs(co*rx-si*rz)>halfW+2*s) continue;
        const y=land[i]+1, screenY=sp*(si*rx+co*rz)-cp*(y-center.y);
        if (screenY>halfH+2*s) continue;
        const u=i+dx,v=i+dz*w;
        const lowX=col+dx<0 || col+dx>=w || land[u]===missing ? y-s : land[u]+1;
        const lowZ=row+dz<0 || row+dz>=h || land[v]===missing ? y-s : land[v]+1;
        if (screenY+(y-Math.min(y,lowX,lowZ))*cp < -halfH-2*s) continue;
        const height=clamp(y-65,-28,52),water=Math.min(wet[i],18);
        const l=clamp(3*((lowX-y)*dx+(y-lowZ)*dz)/s,-23,23);
        const color=colors[i];
        const r=water ? 57-water : color ? clamp((color>>16)+l,0,255) : 103+height*1.55+l;
        const g=water ? 139-2*water : color ? clamp(((color>>8)&255)+l,0,255) : 148+height*.72+l;
        const b=water ? 197-water : color ? clamp((color&255)+l,0,255) : 74+Math.max(0,height)*2.1+l;
        const rgb=light=>0xff000000 | ((b*light)<<16) | ((g*light)<<8) | (r*light);
        quad(x,y,z,0,s,s,null,-2-i,false,rgb(1));
        if (lowX<y) quad(x+(east?s:0),lowX,z,1,y-lowX,s,null,-2-i,false,rgb(.58));
        if (lowZ<y) quad(x,lowZ,z+(south?s:0),2,s,y-lowZ,null,-2-i,false,rgb(.78));
      }
    }
  }
  function pick(part,id,horizontal) {
    const i=-2-id, {minX,minZ,land,width,scale}=part;
    const x=minX+i%width*scale, z=minZ+Math.floor(i/width)*scale, y=land[i];
    const hit=horizontal(y+1);
    return {x:clamp(Math.floor(hit.x),x,x+scale-1),y,z:clamp(Math.floor(hit.z),z,z+scale-1),surface:true};
  }
  return {create,draw,pick};
})();
