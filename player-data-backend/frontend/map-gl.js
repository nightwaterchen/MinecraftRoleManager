// Same exposed faces, colours, block ids and projection as the software path.
// WebGL2 draws a four-vertex instance per face and keeps the pick id with its
// visible pixel. The overlay and all gestures use the original canvas.
const MapGL = (() => {
  'use strict';
  const vertex = `#version 300 es
    precision highp float;
    precision highp int;
    layout(location=0) in vec4 originFace;
    layout(location=1) in vec4 sizeIdStyle;
    layout(location=2) in vec4 c0;
    layout(location=3) in vec4 c1;
    layout(location=4) in vec4 c2;
    layout(location=5) in vec4 c3;
    layout(location=6) in uvec4 block;
    uniform bool landscape;
    uniform vec3 tileOrigin;
    uniform vec4 clipPlane;
    uniform int firstId;
    uniform mat3 projection;
    uniform vec2 viewport;
    out vec2 uv;
    flat out vec4 colors[4];
    flat out ivec3 style;
    vec4 bytes(uint t) {
      return vec4(uvec4(t,t>>8,t>>16,t>>24)&255u)/255.;
    }
    void main() {
      uv = vec2(gl_VertexID & 1, gl_VertexID >> 1);
      if (landscape) {
        uint word=block.x;
        int dir=int(word>>24)&7;
        int face=dir==0 || dir==5 ? 0 : (dir==1 || dir==3 ? 1 : 2);
        float y=float((word>>12)&4095u)-2048.;
        vec3 cell=tileOrigin+vec3(float(word&63u),y,float((word>>6)&63u));
        if (y>clipPlane.w || dot(cell.xz+vec2(.5),clipPlane.xy)>clipPlane.z) {
          gl_Position=vec4(2.,2.,2.,1.); return;
        }
        vec3 corner=dir==5 ? vec3(.3+.4*uv.x,.35,.3+.4*uv.y) :
                    face==0 ? vec3(uv.x,1.,uv.y) :
                    face==1 ? vec3(dir==1 ? 1. : 0.,uv) : vec3(uv,dir==2 ? 1. : 0.);
        vec3 p=projection*(cell+corner);
        gl_Position=vec4(p.xy*vec2(2.,-2.)/viewport,-p.z/65536.,1.);
        vec3 base=bytes(block.y).xyz;
        vec4 ambient=bytes(block.z);
        for (int i=0;i<4;i++) colors[i]=vec4(base*ambient[i],1.);
        style=ivec3(firstId+gl_InstanceID,face,(word&0x8000000u)!=0u ? 2048 : 0);
        return;
      }
      int face = int(originFace.w);
      vec2 ab = uv*sizeIdStyle.xy;
      vec3 v = originFace.xyz + (face==0 ? vec3(ab.x,0,ab.y) :
                face==1 ? vec3(0,ab) : vec3(ab,0));
      vec3 p = projection*v;
      gl_Position = vec4(p.xy*vec2(2.,-2.)/viewport,-p.z/65536.,1.);
      colors[0]=c0; colors[1]=c1; colors[2]=c2; colors[3]=c3;
      style=ivec3(int(sizeIdStyle.z),face,int(sizeIdStyle.w));
    }`;
  const fragment = `#version 300 es
    precision highp float;
    precision highp int;
    in vec2 uv;
    flat in vec4 colors[4];
    flat in ivec3 style;
    uniform float border;
    uniform int mip;
    uniform sampler2D atlas;
    layout(location=0) out vec4 color;
    layout(location=1) out vec4 pick;
    void main() {
      uint key = uint(style.x);
      pick=vec4(uvec4(key,key>>8,key>>16,key>>24) & 255u)/255.;
      int tile=(style.z & 2047)-1;
      if (style.z>=2048 && min(min(uv.x,uv.y),min(1.-uv.x,1.-uv.y))<border) {
        color=vec4(255,233,57,255)/255.;
      } else if (tile>=0) {
        int face=style.y;
        vec2 st = face==1 ? vec2(uv.y,1.-uv.x) : face==2 ? vec2(uv.x,1.-uv.y) : uv;
        int n=16 >> mip;
        ivec2 texel=ivec2(tile%32,tile/32)*n+clamp(ivec2(st*float(n)),ivec2(0),ivec2(n-1));
        color=texelFetch(atlas,texel,mip);
        color.rgb*=face==1 ? .82 : face==2 ? .96 : 1.;
      } else {
        color=mix(mix(colors[0],colors[1],uv.x),mix(colors[3],colors[2],uv.x),uv.y);
      }
    }`;

  function create() {
    const canvas = document.createElement('canvas');
    const gl = canvas.getContext('webgl2',{antialias:false,preserveDrawingBuffer:true,premultipliedAlpha:false});
    if (!gl) return null;
    const program = gl.createProgram();
    for (const [type,source] of [[gl.VERTEX_SHADER,vertex],[gl.FRAGMENT_SHADER,fragment]]) {
      const shader = gl.createShader(type);
      gl.shaderSource(shader,source); gl.compileShader(shader);
      gl.attachShader(program,shader);
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program,gl.LINK_STATUS)) {
      console.warn(gl.getProgramInfoLog(program)); return null;
    }
    gl.useProgram(program);
    const uniform = name=>gl.getUniformLocation(program,name);
    const projection = uniform('projection'), viewport = uniform('viewport');
    const border = uniform('border'), mip = uniform('mip');
    const landscape = uniform('landscape'), tileOrigin=uniform('tileOrigin');
    const firstId = uniform('firstId'), clipPlane=uniform('clipPlane');
    const target = gl.createFramebuffer(), depth = gl.createRenderbuffer();
    const attachments = [gl.COLOR_ATTACHMENT0,gl.COLOR_ATTACHMENT1];
    const images = attachments.map(()=>gl.createTexture());
    const atlas = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D,atlas);
    gl.texStorage2D(gl.TEXTURE_2D,3,gl.RGBA8,512,512);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST_MIPMAP_NEAREST);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
    gl.uniform1i(uniform('atlas'),0);
    gl.enable(gl.DEPTH_TEST); gl.disable(gl.DITHER);
    gl.vertexAttribI4ui(6,0,0,0,0);
    const buffer = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER,buffer);
    for (let i=0;i<6;i++) {
      gl.enableVertexAttribArray(i);
      gl.vertexAttribPointer(i,4,i<2 ? gl.FLOAT : gl.UNSIGNED_BYTE,i>=2,48,i<2 ? 16*i : 32+4*(i-2));
      gl.vertexAttribDivisor(i,1);
    }
    function resize(w,h) {
      canvas.width=w; canvas.height=h;
      gl.viewport(0,0,w,h);
      gl.bindFramebuffer(gl.FRAMEBUFFER,target);
      images.forEach((image,i)=>{
        gl.bindTexture(gl.TEXTURE_2D,image);
        gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA8,w,h,0,gl.RGBA,gl.UNSIGNED_BYTE,null);
        gl.framebufferTexture2D(gl.FRAMEBUFFER,attachments[i],gl.TEXTURE_2D,image,0);
      });
      gl.bindTexture(gl.TEXTURE_2D,atlas);
      gl.bindRenderbuffer(gl.RENDERBUFFER,depth);
      gl.renderbufferStorage(gl.RENDERBUFFER,gl.DEPTH_COMPONENT24,w,h);
      gl.framebufferRenderbuffer(gl.FRAMEBUFFER,gl.DEPTH_ATTACHMENT,gl.RENDERBUFFER,depth);
      gl.drawBuffers(attachments);
      return gl.checkFramebufferStatus(gl.FRAMEBUFFER)===gl.FRAMEBUFFER_COMPLETE;
    }
    let tiles=new Map();
    function tileIndex(tile) {
      let id = tiles.get(tile);
      if (id!==undefined) return id;
      if (tiles.size>=1024) { submit(); tiles.clear(); }
      id=tiles.size;
      tiles.set(tile,id);
      for (let level=0;level<3;level++) {
        const n=16>>level, data=new Uint8Array(tile[n].buffer);
        gl.texSubImage2D(gl.TEXTURE_2D,level,(id%32)*n,(id>>5)*n,n,n,gl.RGBA,gl.UNSIGNED_BYTE,data);
      }
      return id;
    }
    const instances = new Float32Array(12*65536), rgba = new Uint32Array(instances.buffer);
    let pos=0, center;
    function submit() {
      if (!pos) return;
      gl.bufferData(gl.ARRAY_BUFFER,instances.subarray(0,pos),gl.STREAM_DRAW);
      gl.drawArraysInstanced(gl.TRIANGLE_STRIP,0,4,pos/12);
      pos=0;
    }
    function quad(x,y,z,face,a,b,shades,id,mark=false,color=0,tile=null) {
      if (pos===instances.length) submit();
      const texture = tile ? tileIndex(tile)+1 : 0;
      instances[pos]=x-center.x; instances[pos+1]=y-center.y; instances[pos+2]=z-center.z;
      instances[pos+3]=face; instances[pos+4]=a; instances[pos+5]=b;
      instances[pos+6]=id;
      instances[pos+7]=(mark?2048:0)+texture;
      if (shades) {
        for (let i=0;i<4;i++) {
          const j=3*i;
          rgba[pos+i+8]=0xff000000|shades[j]|(shades[j+1]<<8)|(shades[j+2]<<16);
        }
      } else rgba[pos+8]=rgba[pos+9]=rgba[pos+10]=rgba[pos+11]=color;
      pos+=12;
    }
    // One static buffer per tile. A camera gesture only updates uniforms and
    // picks which of the precomputed face groups need to be submitted.
    const terrain=gl.createVertexArray();
    gl.bindVertexArray(terrain);
    gl.enableVertexAttribArray(6);
    gl.vertexAttribDivisor(6,1);
    gl.bindVertexArray(null);
    function beginTiles(plane,cut) {
      submit();
      gl.bindVertexArray(terrain);
      gl.uniform1i(landscape,1);
      gl.uniform4f(clipPlane,plane.x,plane.z,plane.limit,cut);
    }
    function tile(part,base,east,south) {
      if (!part.buffer) {
        const data=gl.createBuffer();
        part.buffer=data;
        part.release=()=>{gl.deleteBuffer(data); part.buffer=null;};
        gl.bindBuffer(gl.ARRAY_BUFFER,data);
        gl.bufferData(gl.ARRAY_BUFFER,part.faces,gl.STATIC_DRAW);
      } else gl.bindBuffer(gl.ARRAY_BUFFER,part.buffer);
      gl.uniform3f(tileOrigin,part.x-center.x,-center.y,part.z-center.z);
      const groups=part.groups;
      for (const dir of [0,east?1:3,south?2:4]) {
        const start=groups[dir], count=groups[dir+1]-start;
        if (!count) continue;
        gl.vertexAttribIPointer(6,4,gl.UNSIGNED_INT,16,start*16);
        gl.uniform1i(firstId,base+start);
        gl.drawArraysInstanced(gl.TRIANGLE_STRIP,0,4,count);
      }
    }
    function endTiles() {
      gl.bindVertexArray(null);
      gl.bindBuffer(gl.ARRAY_BUFFER,buffer);
      gl.uniform1i(landscape,0);
    }
    function begin(w,h,view,k) {
      if (gl.isContextLost()) return false;
      if ((canvas.width!==w || canvas.height!==h) && !resize(w,h)) return false;
      gl.bindFramebuffer(gl.FRAMEBUFFER,target);
      gl.clearBufferfv(gl.COLOR,0,[0,0,0,0]);
      gl.clearBufferfv(gl.COLOR,1,[1,1,1,1]);
      gl.clearBufferfv(gl.DEPTH,0,[1]);
      gl.uniformMatrix3fv(projection,false,[...view.X,...view.Y,...view.Z]);
      gl.uniform2f(viewport,w,h);
      gl.uniform1f(border,Math.min(.14,1.08/k));
      gl.uniform1i(mip,k>=15 ? 0 : k>=7 ? 1 : 2);
      center=view.center;
      return true;
    }
    function finish() {
      submit();
      const {width:w,height:h}=canvas;
      gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,null);
      gl.readBuffer(gl.COLOR_ATTACHMENT0);
      gl.blitFramebuffer(0,0,w,h,0,0,w,h,gl.COLOR_BUFFER_BIT,gl.NEAREST);
      gl.readBuffer(gl.COLOR_ATTACHMENT1);
    }
    const pixel=new Uint8Array(4), id=new Int32Array(pixel.buffer);
    function pick(p) {
      gl.readPixels(p.x|0,canvas.height-1-(p.y|0),1,1,gl.RGBA,gl.UNSIGNED_BYTE,pixel);
      return id[0];
    }
    // Read a rectangle once instead of synchronising the GPU for every pixel.
    function pickArea(x,y,width,height) {
      const rgba = new Uint8Array(width*height*4);
      gl.readPixels(x,canvas.height-y-height,width,height,gl.RGBA,gl.UNSIGNED_BYTE,rgba);
      return new Int32Array(rgba.buffer);
    }
    return {canvas,begin,quad,beginTiles,tile,endTiles,finish,pick,pickArea,clear:()=>{tiles.clear();}};
  }
  return {create};
})();
