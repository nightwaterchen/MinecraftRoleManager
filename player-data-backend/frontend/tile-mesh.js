// Each worker receives whole 64 x 64 tiles with four neighbouring blocks on
// every side. Build all five exposed directions once, in world space. Orbiting
// or panning only changes the projection and never rebuilds the block faces.
function TileMesher() {
  'use strict';
  const W=72, S=W*W, Q=W/4;
  const linear = new Float32Array(256).map((_,i)=>i<=10 ? i/3294.6 : ((i/255+.055)/1.055)**2.4);
  const encoded = new Uint8Array(4096).map((_,i)=>Math.round(255*(i/4095<=.0031308 ?
    i/4095*12.92 : 1.055*(i/4095)**(1/2.4)-.055)));
  const gamma = x => encoded[Math.floor(Math.min(1,Math.max(0,x))*4095)];
  const normals=[S,1,W,-1,-W], sun=[1,0,1.055,.727,0];
  const directions=[0,W+1,-W-1,W-1,1-W,3,-3,W*3,-W*3];
  const ao = (a,b,c) => a&&b ? 168 : 255-25*(a+b+c);
  const fields = Array.from({length:5},()=>new Uint32Array(4*8192));
  const sizes = new Uint32Array(5);
  let buffer=new Uint32Array(0);

  // Blend the four-block Java biome samples over a nine-block footprint.
  function tint(grid,climate,x,y,z,channel) {
    let r=0,g=0,b=0;
    for (let qz=(z-4)>>2;qz<=(z+4)>>2;qz++) {
      const wz=Math.min(qz*4+4,z+5)-Math.max(qz*4,z-4);
      for (let qx=(x-4)>>2;qx<=(x+4)>>2;qx++) {
        const weight=wz*(Math.min(qx*4+4,x+5)-Math.max(qx*4,x-4));
        const color=climate[grid[((y>>2)*Q+qz)*Q+qx]][channel];
        r+=weight*(color>>16); g+=weight*((color>>8)&255); b+=weight*(color&255);
      }
    }
    return Math.round(r/81)<<16 | Math.round(g/81)<<8 | Math.round(b/81);
  }

  // Prefix each instance with its actual block coordinate and face direction.
  // Light is world-relative, so a new neighbour or camera angle cannot alter it.
  function mesh(tile,styles,climate,cells) {
    const {height:H,low}=tile, n=H*S;
    const grid=cells.subarray(n);
    const types=Uint8Array.from(styles,m=>!m.kind ? 0 : m.plant ? 1 : m.opaque ? 3 : 2);
    const occupied=new Uint8Array(n+S), roof=new Int16Array(S).fill(-1);
    let lamps=null;
    for (let y=0,i=0;y<H;y++) for (let j=0;j<S;j++,i++) {
      const id=cells[i];
      if (!id) continue;
      const type=types[id];
      occupied[i]=type;
      if (type===3) roof[j]=y;
      if (styles[id].glow) {
        lamps??=new Uint8Array(n+S);
        lamps[i]=15;
      }
    }
    if (lamps) {
      const queue=new Int32Array(n);
      let head=0,tail=0;
      for(let i=0;i<n;i++) if(lamps[i]) queue[tail++]=i;
      while(head<tail) {
        const i=queue[head++], level=lamps[i]-1;
        if (!level) continue;
        const j=i%S;
        for(const d of [S,1,W,-1,-W,-S]) {
          const v=i+d;
          if (v<0 || v>=n || lamps[v] || occupied[v]===3 || (d===1 && j%W===W-1) ||
              (d===-1 && j%W===0) || (d===W && j>=S-W) || (d===-W && j<W)) continue;
          lamps[v]=level; queue[tail++]=v;
        }
      }
    }
    const solid = i=>+(occupied[i]===3);
    sizes.fill(0);
    let highest=-1;
    for (let y=0;y<H;y++) for (let z=4;z<W-4;z++) for(let x=4;x<W-4;x++) {
      const j=z*W+x, i=y*S+j, type=occupied[i];
      if (!type) continue;
      if (y>highest) highest=y;
      if (type!==1 && occupied[i+S]>=2 && occupied[i+1]>=2 && occupied[i-1]>=2 &&
          occupied[i+W]>=2 && occupied[i-W]>=2) continue;
      const id=cells[i], m=styles[id];
      const hue=m.tint<0 ? m.fixed : tint(grid,climate,x,y,z,m.tint);
      const pos=(x-4)|((z-4)<<6)|((y+low+2048)<<12);
      const factor=1+.22*Math.min(1,Math.max(-1,(y+low+1-64)/64));
      for(let face=0;face<(type===1 ? 1 : 5);face++) {
        const a=i+normals[face];
        if (type!==1 && occupied[a]>=2) continue;
        const h=face ? y : y+1, col=face ? j+normals[face] : j;
        const base=face ? m.side : m.top;
        let open=0;
        for(let k=0;k<9;k++) if(roof[col+directions[k]]<h+(k<5 ? 1 : 3)) open++;
        const sky=.34*(.2775+.7225*open/9);
        const shaded=roof[col]>=h || roof[col-1+W]>=h+1 ||
          roof[col-2+W*2]>=h+2 || roof[col-2+W*3]>=h+3;
        const light=(shaded ? 0 : sun[face]*.62)+(lamps ? .8*(lamps[a]/15)**2 : 0);
        const f=(face ? .82 : 1)*factor;
        const r=linear[base[0]]*(hue ? linear[hue>>16] : 1)*f*Math.max(m.glow?1.06:0,sky*.74+light*1.14);
        const g=linear[base[1]]*(hue ? linear[(hue>>8)&255] : 1)*f*Math.max(m.glow?1.06:0,sky*.86+light);
        const b=linear[base[2]]*(hue ? linear[hue&255] : 1)*f*Math.max(m.glow?1.06:0,sky*1.18+light*.8);
        const l=.2126*r+.7152*g+.0722*b;
        const color=gamma((l+1.35*(r-l))*1.16) | gamma((l+1.35*(g-l))*1.16)<<8 | gamma((l+1.35*(b-l))*1.16)<<16;
        const du=face===1 || face===3 ? S : 1, dv=face===2 || face===4 ? S : W;
        const u=solid(a-du),v=solid(a-dv),U=solid(a+du),V=solid(a+dv);
        const ambient=ao(u,v,solid(a-du-dv)) | ao(U,v,solid(a+du-dv))<<8 |
                      ao(U,V,solid(a+du+dv))<<16 | ao(u,V,solid(a-du+dv))<<24;
        const offset=sizes[face];
        if(offset===fields[face].length) {
          const larger=new Uint32Array(offset*2);
          larger.set(fields[face]); fields[face]=larger;
        }
        const buffer=fields[face];
        buffer[offset]=pos | ((type===1?5:face)<<24) | (m.container?1<<27:0);
        buffer[offset+1]=color;
        buffer[offset+2]=ambient;
        buffer[offset+3]=id;
        sizes[face]+=4;
      }
    }
    const faces=new Uint32Array(sizes.reduce((a,b)=>a+b,0));
    const groups=[0];
    let k=0;
    for(let j=0;j<5;j++) {
      faces.set(fields[j].subarray(0,sizes[j]),k);
      k+=sizes[j]; groups.push(k/4);
    }
    return {faces,groups,top:low+highest};
  }

  // Only the vertical and horizontal cut planes need buried blocks. Save runs
  // of identical blocks, including air, rather than retaining the entire 3D
  // array and its neighbour rim. Each run stores the exclusive end and id.
  function columns(cells,height) {
    const offsets=new Uint32Array(64*64+1);
    if (buffer.length<64*64*height) buffer=new Uint32Array(64*64*height);
    let count=0, col=0;
    for (let z=4;z<W-4;z++) for (let x=4;x<W-4;x++) {
      offsets[col++]=count;
      const i=z*W+x;
      let id=cells[i];
      for (let y=1;y<height;y++) {
        const next=cells[i+y*S];
        if (id===next) continue;
        buffer[count++]=(y<<16)|id;
        id=next;
      }
      buffer[count++]=(height<<16)|id;
    }
    offsets[col]=count;
    return {offsets,runs:buffer.slice(0,count)};
  }

  self.onmessage=async ({data:{tile,styles,climate}})=>{
    const input=Uint8Array.fromBase64 ? Uint8Array.fromBase64(tile.cells) : Uint8Array.from(atob(tile.cells),c=>c.charCodeAt(0));
    const stream=new Blob([input]).stream().pipeThrough(new DecompressionStream('deflate'));
    const cells=new Uint16Array(await new Response(stream).arrayBuffer());
    const result=mesh(tile,styles,climate,cells);
    const {offsets,runs}=columns(cells,tile.height);
    self.postMessage({...result,offsets,runs},[result.faces.buffer,offsets.buffer,runs.buffer]);
  };
}
