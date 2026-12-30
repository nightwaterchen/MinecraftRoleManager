// Populate a private library through real backend commands. No installed item textures are bundled.
const { chromium } = require('playwright-core');
const { send, output, connect, stop } = require('./ui-host.cjs');
const assert = require('node:assert/strict');
const path = require('node:path');
const { MC_TEST, MC_FULL_WORLD } = process.env;
const fixture = name=>path.join(MC_TEST,'houses',name);
async function call(command,params={}) {
  const r=await send({command,...params});
  assert.ok(r.ok,r.error?.message); return r.result;
}
(async()=>{
  const items=['diamond','iron_pickaxe','apple','emerald','iron_ingot','bread','gold_ingot','ender_pearl','arrow','book','coal','redstone'];
  await call('role-open',{world:fixture('java'),player:'local'});
  for(let i=0;i<70;i++){
    const id=items[i%items.length];
    await call('role-edit',{op:'add',slot:0,resourceId:'minecraft:'+id,count:id==='iron_pickaxe'?1:1+i%16});
    await call('vault-store',{path:['Inventory','0']});
  }
  await call('role-close');
  for(const name of ['engine-Bedrock','engine-Java','home','cellar','cellar-edited','java-1.21.1','java','java-items','native-foundation','wide'])
    await call('vault-house',{package:fixture(name+'.mchouse')});
  const full={name:'满背包',edition:'java',path:MC_FULL_WORLD || fixture('java-items-full')};
  const browser=await chromium.launch({headless:true,executablePath:process.env.MC_EDGE || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
  const page=await browser.newPage({viewport:{width:1270,height:748}});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  const shot=name=>page.screenshot({path:path.join(output,name+'.png')});
  const grid=page.locator('#vault-items'), homes=page.locator('#vault-homes'), search=page.locator('#vault-search');
  const take=page.locator('#vault-take');
  const idle=async()=>page.locator('#role[aria-busy], #role-dialog[aria-busy]').waitFor({state:'detached'});
  try {
    await connect(page,req=>req.command==='discover'?{ok:true,result:[full]}:send(req));
    await page.locator('.mc-row').first().click();
    await page.locator('.mc-row[aria-label="本地玩家"]:visible,#role:visible').first().waitFor();
    if(!await page.locator('#role').isVisible())await page.locator('.mc-row[aria-label="本地玩家"]').click();
    await page.waitForFunction(()=>document.querySelectorAll('#vault-items button').length===70);
    assert.equal(await homes.locator('button').count(),10);
    assert.equal(await grid.locator('button b').count()>40,true);
    if(MC_FULL_WORLD)assert.ok(await grid.locator('img').count()>40);
    const rows=()=>homes.locator('button').evaluateAll(buttons=>new Set(buttons.map(b=>b.offsetTop)).size);
    assert.equal(await rows(),1);
    await shot('warehouse');
    await grid.hover();await page.mouse.wheel(0,380);
    await page.waitForFunction(()=>document.getElementById('vault-items').scrollTop>0);
    assert.equal(await homes.evaluate(e=>e.scrollLeft),0);
    await shot('warehouse-scroll');
    await page.mouse.wheel(0,-500);
    await page.waitForFunction(()=>document.getElementById('vault-items').scrollTop===0);
    await homes.hover();await page.mouse.wheel(0,160);
    await page.waitForFunction(()=>document.getElementById('vault-homes').scrollLeft>0);
    assert.equal(await grid.evaluate(e=>e.scrollTop),0);
    await search.fill('长廊');
    assert.equal(await grid.locator('button').count(),0);
    assert.equal(await homes.locator('button').count(),1);
    assert.match(await homes.locator('button').getAttribute('title'),/129 × 6 × 5/);
    assert.ok(await take.isDisabled());
    await page.locator('.rm-item[data-area="Inventory"][draggable="true"]').first().dragTo(page.locator('#vault-trash')); await idle();
    assert.ok(await take.isEnabled());
    await take.click();await idle();
    assert.match(await page.locator('#role-detail').innerText(),/长廊|房屋胶囊/);
    assert.equal(await take.textContent(),'已在背包');
    assert.ok(await take.isDisabled());
    await search.fill('minecraft:diamond');
    assert.ok(await grid.locator('button').count()>1);
    assert.equal(await homes.locator('button').count(),0);
    await search.clear();
    await page.setViewportSize({width:874,height:660});
    await shot('warehouse-small');assert.equal(await rows(),1);
    const list=await call('library-list',{scope:'vault'});
    assert.deepEqual([list.vault.length,list.homes.length],[70,10]);
    assert.deepEqual(errors,[]);
    console.log('70 组物品、10 栋房屋，双向滚动、搜索、末格取回与副本保留通过');
  } catch(e){await shot('error'); throw e;}
  finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;}).finally(stop);
