// Five real package files, no sample skins. Run with a completed PlayerData.Tests
// fixture and optionally point MC_LIVE_UI / MC_LIVE_BAG at local modpacks.
const { chromium } = require('playwright-core');
const { send, output, connect, stop } = require('./ui-host.cjs');
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { MC_LIVE_UI, MC_LIVE_BAG, MC_TEST } = process.env;
const fixture = name=>path.join(MC_TEST,name);
async function call(command,options={}) {
  const r = await send({command,...options});
  if (!r.ok) throw new Error(command+': '+r.error.message);
  return r.result;
}
async function arrange() {
  const local = world=>call('role-open',{world,player:'local'});
  await local(fixture('java-source'));
  const packDir = path.join(output,'library','角色包');
  fs.mkdirSync(packDir,{recursive:true});
  await call('role-save',{output:path.join(packDir,'出发之前.mcplayer')});
  await call('role-import',{target:fixture('java-target'),player:'ffffffff-ffff-ffff-ffff-ffffffffffff',
    options:{mode:'replace',sections:['inventory'],backupTarget:true},output:path.join(output,'friend')});
  await call('role-open',{world:fixture('bedrock-source'),player:'~local_player'});
  await call('preset-save',{name:'基岩开局'});
  await local(MC_LIVE_UI || fixture('items-source'));
  await call('preset-save',{name:'冒险预设'});
  await local(MC_LIVE_BAG || fixture('items-modern'));
  await call('role-save',{output:path.join(packDir,'旅行者.mcplayer')});
  await call('role-close');
  const list = await call('library-list',{scope:'roles'});
  assert.deepEqual([list.presets.length,list.packages.length,list.backups.length],[2,2,1]);
}
(async()=>{
  await arrange();
  const browser = await chromium.launch({headless:true,executablePath:process.env.MC_EDGE || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
  const page = await browser.newPage({viewport:{width:874,height:748}});
  page.setDefaultTimeout(30000);
  const errors = [];
  page.on('pageerror',e=>{errors.push(e.message); console.error(e);});
  const screenshot = name=>page.screenshot({path:path.join(output,name+'.png')});
  const current = page.locator('.figure[data-pos="0"]');
  const name = ()=>page.locator('#gallery-name').innerText();
  // Allow the finite easing to settle, then compare the head and stationary lower body.
  const idle = ()=>page.evaluate(async()=>{ for(let i=0;i<23;i++) await new Promise(requestAnimationFrame); });
  const pixels = ()=>current.locator('canvas').evaluate(c=>{
    const ctx = c.getContext('2d');
    return [[0,Math.floor(c.height*.39)],[Math.floor(c.height*.55),Math.floor(c.height*.45)]].map(([y,h])=>{
      const rgba = ctx.getImageData(0,y,c.width,h).data;
      let sum=0;
      for(let i=0;i<rgba.length;i+=3) sum=(sum*31+rgba[i])>>>0;
      return sum;
    });
  });
  async function loaded() {
    await current.waitFor();
    await page.locator('.figure[aria-busy]').first().waitFor({state:'detached'});
    await idle();
    assert.deepEqual(errors,[]);
    assert.equal(await page.locator('.figure').count(),5);
  }
  try {
    await connect(page,req=>req.command==='discover'?{ok:true,result:[]}:send(req));
    await page.locator('#open-role').click(); await loaded();
    assert.equal(await name(),'旅行者');
    const visible = await page.locator('.figure canvas:visible').count();
    const background = await page.locator('#gallery').evaluate(g=>[getComputedStyle(g).backgroundColor,
      getComputedStyle(g).backgroundImage,getComputedStyle(g,'::before').backgroundImage]);
    assert.deepEqual(background,['rgb(85, 85, 85)','none','none']);
    console.log({visible,background});
    await screenshot('gallery');
    if (MC_LIVE_UI && MC_LIVE_BAG) {
      assert.ok(visible>=2);
      await page.mouse.move(65,112); await idle(); const a = await pixels();
      await screenshot('left');
      await page.mouse.move(815,560); await idle(); const b = await pixels();
      await screenshot('right');
      assert.notEqual(a[0],b[0]); assert.equal(a[1],b[1]);
      await idle(); assert.deepEqual(await pixels(),b);
      await page.emulateMedia({ reducedMotion:'reduce' }); await idle();
      const still = await pixels();
      await page.mouse.move(50,120); await idle(); assert.deepEqual(await pixels(),still);
      await page.emulateMedia({ reducedMotion:'no-preference' });
    }
    await page.locator('#gallery-next').click(); await idle();
    assert.equal(await name(),'冒险预设');
    await page.keyboard.press('ArrowLeft'); await idle();
    assert.equal(await name(),'旅行者');
    await current.click();
    await page.locator('#role').waitFor();
    await page.locator('#role[aria-busy]').waitFor({state:'detached'});
    if (MC_LIVE_BAG) await page.waitForFunction(()=>document.querySelectorAll('.rm-item .rm-icon img').length>5);
    await page.evaluate(()=>Promise.all([...document.images].map(i=>i.decode())));
    await idle(); await screenshot('bag');
    await page.locator('#leave-role').click(); await loaded();
    assert.equal(await name(),'旅行者');
    const backup = page.locator('.figure[title*="替换前备份"]');
    await backup.click();
    await page.locator('#role').waitFor();
    await page.locator('#role[aria-busy]').waitFor({state:'detached'});
    await idle(); await screenshot('backup');
    const role = await call('role-show');
    assert.equal(role.manifest.playerId,'ffffffff-ffff-ffff-ffff-ffffffffffff');
    await page.locator('#leave-role').click(); await loaded();
    assert.match(await page.locator('#gallery-source').innerText(),/替换前备份/);
    await screenshot('backup-stage');
    await page.setViewportSize({width:620,height:550}); await idle(); await screenshot('small');
    assert.deepEqual(errors,[]);
    console.log('PASS gallery character selection, inventory & target backup');
  } catch(e) {
    await screenshot('error'); console.error((await page.locator('body').innerText()).slice(-500)); throw e;
  } finally { await browser.close(); }
})().catch(e=>{console.error(e);process.exitCode=1;}).finally(stop);
