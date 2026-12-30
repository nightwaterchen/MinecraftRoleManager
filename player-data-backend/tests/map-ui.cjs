// Live map reads are optional. All exports and role drafts go to an isolated directory.
const { chromium } = require('playwright-core');
const { send, output, connect, stop } = require('./ui-host.cjs');
const assert = require('node:assert/strict');
const path = require('node:path');
const { MC_LIVE_UI, MC_TEST } = process.env;
const worlds = ['java','source','cellar','java-items-full','java-1.21.1','full','wide','java-selection'].map(name=>({
  name,path:path.join(MC_TEST,'houses',name),edition:['source','full'].includes(name)?'bedrock':'java'
}));
if (MC_LIVE_UI) worlds.unshift({name:'实景',path:MC_LIVE_UI,edition:'java'});
let i = 0, exported, cut, cancelled = false, blockReads = 0;
async function bridge(req) {
  if (req.command === 'house-blocks') blockReads++;
  if (req.command === 'discover') return {ok:true,result:worlds};
  if (req.command === 'host-open-house') return {ok:true,result:{path:path.join(MC_TEST,'houses','java-vanilla.mchouse')}};
  if (req.command === 'host-copy-dialog') {
    assert.equal(req.target,path.join(MC_TEST,'houses','java-1.21.1'));
    return {ok:true,result:{path:path.join(output,'native-copy')}};
  }
  if (req.command === 'host-save-dialog') {
    const file = {path:path.join(output,++i+'-'+req.name)};
    return { ok:true, result:cancelled ? null : file };
  }
  const r = await send(req);
  if (!r.ok) console.log(req.command,r.error);
  if (req.command === 'house-export') exported = {req,...r.result};
  if (req.command==='house-blocks' && r.ok && r.result.cut) cut = r.result.cut;
  return r;
}
(async()=>{
  const browser = await chromium.launch({headless:true,args:process.env.MC_NO_GL ? ['--disable-webgl'] : [],
    executablePath:process.env.MC_EDGE || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
  const page = await browser.newPage({viewport:{width:1340,height:830}});
  const errors = [];
  page.on('pageerror',e=>{errors.push(e.message); console.error(e);});
  page.setDefaultTimeout(15000);
  const screenshot = name => page.screenshot({path:path.join(output,name+'.png')});
  const at = id => page.locator('#map-'+id);
  const frame = () => page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r()))));
  async function ready(expectError = false) {
    await page.locator('#overview[aria-busy]').waitFor({state:'detached',timeout:45000});
    await frame();
    if (!expectError) assert.equal(await at('state').evaluate(el=>el.classList.contains('error')),false,await at('state').innerText());
    assert.deepEqual(errors,[]);
  }
  async function loaded() {
    await frame();
    await page.waitForFunction(()=>document.getElementById('map-scene').dataset.pending==='0',null,{timeout:90000});
    await ready();
  }
  async function viewport() {
    await loaded();
    const points=await at('scene').evaluate(canvas=>{
      const tip=document.getElementById('map-tip'), b=canvas.getBoundingClientRect(), hits=[];
      for(let row=0;row<9;row++) for(let col=0;col<9;col++) {
        canvas.dispatchEvent(new PointerEvent('pointermove',{
          clientX:b.left+5+(b.width-10)*col/8,clientY:b.top+5+(b.height-10)*row/8
        }));
        hits.push(tip.hidden ? '' : tip.textContent);
      }
      return hits;
    });
    const occupied=points.filter(Boolean);
    assert.ok(occupied.length,'whole map was empty');
    for(const point of occupied) assert.ok(point.includes('　'),'only a height was drawn at '+point);
    // Independently read the exact cells under the four corners, edge midpoints
    // and centre. This catches a detailed-looking image with stale pick ids.
    let checked=0;
    for(const i of [0,4,8,36,40,44,72,76,80]) {
      if(!points[i]) continue;
      const [pos,name]=points[i].split('　'),[x,y,z]=pos.split(', ').map(Number);
      const cell={x,y,z}, r=await send({command:'house-blocks',world:MC_LIVE_UI,player:'local',
        selection:{mode:'box',bounds:{min:cell,max:cell}}});
      assert.ok(r.ok,r.error?.message);
      const id=Buffer.from(r.result.cells,'base64').readUInt16LE();
      assert.equal(r.result.palette[id]?.replace(/^minecraft:/,''),name,pos);
      checked++;
    }
    console.log('全视野方块',await percent(),occupied.length+'/81','独立回读',checked);
    await page.mouse.move(10,10);
  }
  const click = async (id,expectError) => { await at(id).click(); await ready(expectError); };
  async function open(label) {
    assert.equal(await page.locator('.mc-map-link').count(),0);
    await page.locator('.mc-row[aria-label$="· '+label+'"]').click();
    await page.locator('.mc-row[aria-label="本地玩家"]:visible,#role:visible').first().waitFor();
    if (!await page.locator('#role').isVisible()) await page.locator('.mc-row[aria-label="本地玩家"]').click();
    await page.locator('#houses').click();
    await page.locator('#overview').waitFor(); await ready(); await loaded();
    assert.ok(await at('save').isHidden() && await at('grips').isHidden());
  }
  async function select(bounds) {
    for (const edge of ['min','max']) for (const axis of ['x','y','z']) await at(edge+'-'+axis).fill(String(bounds[edge][axis]));
    await at('max-z').blur(); await ready(); assert.ok(await at('save').isEnabled(),await at('note').innerText());
  }
  async function checkControls() {
    const clipped = await page.locator('#overview .rm-panel,#overview .mc-foot').evaluateAll(els=>els.filter(
      e=>e.scrollHeight>e.clientHeight+2 && getComputedStyle(e).overflowY!=='auto').map(e=>[e.className,e.clientHeight,e.scrollHeight]));
    assert.deepEqual(clipped,[]);
  }
  async function drag(button,x,y,dx,dy) {
    await page.mouse.move(x,y);
    await page.mouse.down({button}); await page.mouse.move(x+dx,y+dy,{steps:7});
    await page.mouse.up({button}); await ready();
  }
  const signature = () => at('scene').evaluate(c=>{
    const rgba = c.getContext('2d').getImageData(0,0,c.width,c.height).data;
    let sum=0; for(let i=0;i<rgba.length;i+=12) sum=(sum*33+rgba[i])>>>0; return sum;
  });
  const coords = () => at('bounds').locator('input').evaluateAll(inputs=>inputs.map(f=>f.value));
  async function wheel(deltaY, count=1) {
    const x = await at('scene').evaluate((c,{deltaY,count})=>{
      const b = c.getBoundingClientRect(), clientX = Math.round(b.left+b.width*.43);
      for(let i=0;i<count;i++) c.dispatchEvent(new WheelEvent('wheel',
        {deltaY,clientX,clientY:b.top+b.height*.56,cancelable:true}));
      return clientX;
    },{deltaY,count});
    await page.waitForTimeout(200); await ready();
    return x;
  }
  const percent = () => at('scale').evaluate(el=>parseFloat(el.textContent));
  const slice = async y=>{
    await at('cut').evaluate((c,y)=> {c.value=String(y); c.dispatchEvent(new Event('input'));},y);
    await ready();
  };
  const mode = async name=>{await at('modes').locator('[data-mode='+name+']').click();await ready();};
  const reload = async()=>{await page.reload();await page.locator('.mc-row').first().waitFor();};
  const tip = (x,y) => at('scene').evaluate((c,{x,y})=>{
    c.dispatchEvent(new PointerEvent('pointermove',{clientX:x,clientY:y}));
    const t=document.getElementById('map-tip'); return t.hidden ? '' : t.textContent;
  },{x,y});
  // Search from the centre using the same picking buffer as a real click, including
  // at non-integral display scales. Do not bypass picking by injecting world positions.
  async function find(pattern,range=60,stride=3) {
    const result=await at('scene').evaluate((c,{pattern,range,stride})=>{
      const b=c.getBoundingClientRect(), match=new RegExp(pattern), t=document.getElementById('map-tip');
      for(let d=0;d<=range;d+=stride) for(let u=-d;u<=d;u+=stride) {
        for(const [dx,dy] of [[u,-d],[u,d],[d,u],[-d,u]]) {
          const x=Math.floor(b.left+b.width/2)+dx,y=Math.floor(b.top+b.height/2)+dy;
          if(document.elementFromPoint(x,y)!==c)continue;
          c.dispatchEvent(new PointerEvent('pointermove',{clientX:x,clientY:y}));
          if(!t.hidden && match.test(t.textContent))return {x,y,text:t.textContent};
        }
      }
    },{pattern,range,stride});
    assert.ok(result,'未找到可点的 '+pattern); return result;
  }
  async function hit(pattern,range,stride){
    const result=await find(pattern,range,stride);
    await page.mouse.click(result.x,result.y);await ready();return result;
  }
  async function navigation() {
    const base=await percent(), top=await at('cut').inputValue(), reads=blockReads;
    const point=await find('　');
    await drag('left',point.x,point.y,122,27);
    await loaded();
    // On a 1.5x canvas a 27px drag falls between two samples. Check the same
    // world cell at the endpoint, allowing one physical pixel of rasterization.
    const moved=await Promise.all([0,-1,1].map(offset=>tip(point.x+122,point.y+27+offset)));
    assert.ok(moved.includes(point.text),JSON.stringify({point,moved}));
    await drag('middle',point.x+122,point.y+27,-122,-27);
    await loaded();
    assert.equal(await tip(point.x,point.y),point.text);
    assert.equal(blockReads,reads);
    assert.ok(await at('selection').isHidden());
    await wheel(100,15); assert.ok(await percent()<base*.46); await loaded();
    await screenshot('wide'); await wheel(-100,15); await loaded();
    assert.equal(await percent(),base);
    await wheel(-100,6); assert.ok(Math.abs(await percent()/base-1.06**6)<.04);
    await wheel(100,6);
    assert.equal(await at('cut').inputValue(),top);
    await click('out'); await page.waitForTimeout(180);
    assert.ok(Math.abs(await percent()/base-.8)<.025);
    await click('in'); await page.waitForTimeout(180); await loaded();
    assert.equal(await percent(),base); assert.equal(await tip(point.x,point.y),point.text);
    console.log('平移松手不换地块、连续缩放往返通过',base,top);
  }
  async function faces() {
    const original=await coords();
    const rect=await at('scene').boundingBox();
    const handles=at('grips').locator('button');
    assert.equal(await handles.count(),6);
    for (const face of ['min-x','max-x','min-z','max-z','min-y','max-y']) {
      const b=await at('grips').locator('[data-face="'+face+'"]').boundingBox();
      const x=b.x+b.width/2, y=b.y+b.height/2;
      await drag('left',x,y,(x-rect.x-rect.width/2)*.14,(y-rect.y-rect.height/2)*.14);
      const values=await coords(), i=['min-x','max-x','min-z','max-z','min-y','max-y'].indexOf(face);
      assert.ok((+values[i]-original[i])*(i%2 ? 1:-1)>0,'外拖'+face+'未生效');
      assert.equal(values.filter((v,j)=>v!==original[j]).length,1);
      await click('undo'); assert.deepEqual(await coords(),original);
    }
  }
  try {
    await connect(page,bridge); await screenshot('picker');
    if(MC_LIVE_UI) {
      await open('实景'); await checkControls(); await screenshot('near');
      await wheel(-100,5); assert.equal(await percent(),47);
      await viewport(); await screenshot('viewport-47'); await wheel(100,5);
      await navigation(); const original=await signature();
      await drag('right',261,326,120,40); await viewport();
      assert.notEqual(await signature(),original); await screenshot('rotate');
      await drag('right',261,326,-120,-40);await loaded();
      const point=await hit('　');
      await checkControls(); await screenshot('section');
      assert.ok(cut.kept>=1); const auto=await coords();
      console.log('实景识别',point.text,auto,cut.kept,cut.rooms);
      if(cut.kept>500 && cut.rooms>0) {
        await faces();
        const originalCut = cut, h=await at('cut').inputValue();
        assert.ok(+h<=+auto[5]);
        await slice(auto[5]); await screenshot('roof');
        await slice(h); assert.deepEqual(await coords(),auto);
        await mode('remove'); const block=await hit('　');
        assert.equal(cut.kept,originalCut.kept-1);
        await mode('add'); await screenshot('add');
        await page.mouse.click(block.x,block.y); await ready();
        assert.equal(cut.kept,originalCut.kept);
        await mode('remove'); await wheel(-100,5);
        const a=await find('　');
        await drag('left',a.x,a.y,45,36);
        assert.ok(cut.kept<originalCut.kept-1);
        await click('undo'); assert.equal(cut.kept,originalCut.kept);
        await mode('pan'); await click('restore'); await click('undo'); assert.ok(!await at('restore').isChecked());
        await click('save'); await screenshot('feet'); const floor=await at('feet').innerText();
        await click('up'); await click('down'); assert.equal(await at('feet').innerText(),floor);
        await click('save'); await page.locator('#role:visible').waitFor();
        const saved=await send({command:'house-show',package:exported.output});
        assert.ok(saved.ok,saved.error?.message);
        assert.equal(exported.house.manifest.standingOffset,exported.req.standingY-auto[4]);
        assert.equal(exported.req.selection.mode,'building');
        await screenshot('live-return');
      }
      await reload();
    }
    await open('java-selection');
    const tool=async kind=>{
      await at('tools').click();
      await at('tool-list').locator('[data-tool='+kind+']').click();await ready();
    };
    await tool('export');
    const dialog=page.locator('#role-dialog');
    await dialog.locator('.rm-choice').filter({hasText:'selection_20261014120000_123456'}).click();
    await dialog.locator('#dialog-status').filter({hasText:'已存入房屋方块栏'}).waitFor();
    await dialog.getByRole('button',{name:'返回地图'}).click();
    await tool('selector');
    await tool('open'); await click('back');
    const bag=page.locator('#role-content');
    assert.equal(await bag.locator('[data-item="housebridge:selector"]').count(),1);
    assert.equal(await bag.locator('[data-item="housebridge:deployer"]').count(),1);
    await page.locator('#vault-homes button[title*="selection_20261014120000_123456"]').waitFor();
    await screenshot('tools-return');
    await reload();await open('wide');
    const tooWide=await find('stone_bricks',100,3);
    await page.mouse.click(tooWide.x,tooWide.y); await ready(true);
    assert.match(await at('state').innerText(),/257.*256.*未截断/);
    assert.ok(await at('grips').isHidden());
    assert.match(await at('save').innerText(),/手动/);
    await screenshot('too-wide');
    await click('save');
    assert.equal(cut.kept,1);
    await select({min:{x:46,y:64,z:10},max:{x:90,y:69,z:14}});
    assert.ok(cut.kept>100);
    await click('reset'); await loaded();
    await hit('oak_planks',100,3);
    assert.deepEqual(await coords(),['0','128','3','7','64','69']);
    assert.match(await at('note').innerText(),/0\.3\.0/);
    await screenshot('wide-selected'); await click('save'); await click('save');
    assert.equal(exported.house.manifest.bounds.max.x,128);
    await reload();
    await open('cellar'); await checkControls(); await navigation();
    await wheel(100,34);
    const far=await percent();
    await slice(-9); await loaded(); await wheel(-100);
    assert.ok(Math.abs(await percent()/far-1.06)<.04);
    await click('player'); await loaded();
    await slice(-7); await loaded(); await screenshot('cellar-surface');
    await hit('oak_planks'); await screenshot('cellar-cut');
    assert.deepEqual(await coords(),['-14','-3','-14','-3','-13','-7']);
    assert.equal(cut.rooms,474); assert.equal(cut.kept,534);
    await click('reset'); assert.equal(await at('cut').inputValue(),'-7');
    assert.ok(await at('grips').isHidden());
    await hit('oak_planks');
    const cellar=await coords();
    await page.setViewportSize({width:852,height:682}); await frame();
    await checkControls();await screenshot('cellar-narrow');
    const west=at('grips').locator('[data-face=min-x]');
    await west.press('ArrowRight'); await ready();
    assert.equal((await coords())[0],'-15');await click('undo');
    await page.setViewportSize({width:1472,height:860}); await frame();
    const handle=await west.boundingBox();
    await drag('left',handle.x+12,handle.y+12,-20,-9);
    assert.ok(+(await coords())[0]<-14); await click('undo');
    await at('min-x').fill('-258'); assert.ok(await at('save').isEnabled());
    await at('min-x').fill('-259'); assert.ok(await at('save').isDisabled());
    assert.match(await at('note').innerText(),/X 方向 257 格，超出 1 格.*256/);
    await at('min-x').press('Escape'); await ready();assert.deepEqual(await coords(),cellar);
    for (const [axis,length] of [['x',256],['z',256],['y',32]]) {
      const max=+(await at('max-'+axis).inputValue());
      await at('min-'+axis).fill(String(max-length+1));
    }
    assert.ok(await at('save').isEnabled());
    await at('min-y').fill(String(+(await at('max-y').inputValue())-32));
    assert.ok(await at('save').isDisabled());
    assert.match(await at('note').innerText(),/体积 2,162,688 格，最多 2,097,152 格/);
    await at('min-y').press('Escape'); await ready();assert.deepEqual(await coords(),cellar);
    await at('max-x').fill('16'); await at('max-x').blur(); await ready(true);
    assert.match(await at('state').innerText(),/未保存/);assert.deepEqual(await coords(),cellar);
    assert.ok(await at('state').isVisible());
    assert.ok(await at('state').evaluate(el=>!!el.closest('.rm-panel')));
    assert.ok(await at('note').isHidden());
    await select({min:{x:-16,y:-16,z:-16},max:{x:-1,y:-1,z:-1}});
    assert.ok(await at('note').isVisible());
    assert.equal(cut.removed,3088);
    await slice(-9); await mode('remove');
    const tile=await hit('oak_planks',200,6);
    assert.equal(cut.kept,533);
    await mode('add'); await page.mouse.click(tile.x,tile.y); await ready(); assert.equal(cut.kept,534);
    const block=await find('　(stone|iron_ore)$',260,8);
    await drag('left',block.x,block.y,58,48); assert.ok(cut.kept>535,JSON.stringify({block,kept:cut.kept}));
    await click('undo'); assert.equal(cut.kept,534);
    await mode('pan'); await click('save');
    await hit('oak_planks.*Y=-12',200,6); assert.match(await at('feet').innerText(),/-12/);
    const box=await coords();
    await click('back'); assert.deepEqual(await coords(),box);
    await click('save'); await screenshot('cellar-feet');
    const old=exported; cancelled=true; await click('save'); cancelled=false;
    assert.equal(exported,old); assert.ok(await at('foundation').isVisible());
    await click('save');
    assert.equal(exported.req.standingY,-12);
    assert.equal(exported.house.manifest.standingOffset,4);
    console.log('负高度房间、手动补剔、取消和地基通过',exported.output);
    await reload();
    for(const label of ['java','source','java-items-full','full','java-1.21.1']) {
      await open(label);
      const bedrock=['source','full'].includes(label), native=label==='java-1.21.1';
      await hit('chest',32,1);
      await at('min-z').fill('-500'); assert.ok(await at('save').isDisabled());
      assert.match(await at('note').innerText(),bedrock ? /64 × 256 × 64/ : /256 × 384 × 256/);
      await at('min-z').press('Escape');
      const bounds = bedrock ? {min:{x:-2,y:64,z:-2},max:{x:2,y:67,z:2}} : {min:{x:-16,y:64,z:-16},max:{x:-13,y:67,z:-13}};
      await select(bounds);
      assert.equal(await at('bag').isChecked(),!native);
      await click('save'); await checkControls(); await screenshot(label+'-foundation');
      await click('save'); await page.locator('#role:visible').waitFor();
      await page.locator('#role[aria-busy]').waitFor({state:'detached'});
      await screenshot(label+'-bag');
      assert.deepEqual(exported.req.selection.bounds,bounds);
      if(label.endsWith('full') || native) {
        const item=page.locator('#vault-homes button[aria-pressed=true]');
        await item.waitFor();assert.match(await item.getAttribute('title'),/格/);
        assert.match(await page.locator('#role-status').textContent(),native ? /房屋方块栏/ : /背包已满/);
        const file=await item.getAttribute('data-path');
        const home=await send({command:'house-show',package:file});
        assert.ok(home.ok,home.error?.message);
        assert.equal(home.result.manifest.id,exported.house.manifest.id);
        if(native) {
          await page.getByRole('button',{name:'导入世界副本'}).click();
          await dialog.getByRole('button',{name:'生成房屋副本'}).click();
          await dialog.locator('#dialog-title').filter({hasText:'新副本已生成'}).waitFor();
          assert.match(await dialog.innerText(),/place template/);
          await dialog.getByRole('button',{name:'返回角色'}).click();
        }
      } else assert.match(await page.locator('#role-detail').innerText(),/地基对齐脚底/);
      console.log(label,'房屋保存去向通过',exported.output);
      await reload();
    }
    assert.deepEqual(errors,[]);
  } catch(e) {
    await screenshot('error'); console.log((await page.locator('body').innerText()).slice(-640)); throw e;
  } finally { await browser.close(); }
})().catch(e=>{ console.error(e);process.exitCode=1; }).finally(stop);
