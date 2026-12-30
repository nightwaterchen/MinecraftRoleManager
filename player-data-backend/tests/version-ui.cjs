// Use the real stdio backend in a new MC_UI_OUT. No game or user library is opened.
const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require('playwright-core');
const { send, output, connect, stop } = require('./ui-host.cjs');

(async () => {
  async function call(command, args = {}) {
    const r = await send({command, ...args});
    assert.ok(r.ok, r.error?.message);
    return r.result;
  }
  await call('role-new', {name:'仓库测试',version:'1.21.1'});
  await call('role-edit', {op:'add',slot:0,resourceId:'minecraft:diamond',count:3});
  await call('vault-store', {path:['Inventory','0']});
  await call('role-close');

  const browser = await chromium.launch({headless:true, executablePath:process.env.MC_EDGE ||
    'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
  const page = await browser.newPage({viewport:{width:1270,height:748}});
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  const capture = name => page.screenshot({path:path.join(output,name+'.png')});
  const idle = () => page.locator('#role[aria-busy], #gallery[aria-busy], #role-dialog[aria-busy]').waitFor({state:'detached'});
  const click = async selector => {await page.locator(selector).click(); await idle();};
  const button = async name => {await page.getByRole('button',{name,exact:true}).click(); await idle();};
  const slot = n => click('.rm-item[data-area="Inventory"][data-item-slot="'+n+'"]');
  const create = async name => {
    await page.getByLabel('角色名称').fill(name);
    await page.getByLabel('游戏版本').selectOption('1.21.1');
    await button('创建并编辑');
  };
  try {
    await connect(page, req => {
      if (req.command === 'discover') return {ok:true,result:[
        {path:'F:/fixture/world',name:'基岩测试',edition:'bedrock',version:'1.26.71.1.0'},
        {path:'F:/fixture/old',name:'未知版本',edition:'bedrock',version:'unknown'}
      ]};
      if (req.command === 'item-images') return {ok:true,result:{}};
      if (req.command.endsWith('-appearance')) return {ok:false,error:{message:'不读取本机皮肤'}};
      return send(req);
    });
    await click('#open-role'); await click('#gallery-new'); await create('甲');
    await click('#vault-items button[title*="minecraft:diamond"]'); await click('#vault-take');
    assert.equal((await call('library-list')).vault.length,0);
    await click('#presets'); await click('#gallery-new');
    assert.match(await page.locator('dialog[open]').innerText(), /未保存.*|退回仓库/);
    await capture('confirm'); await button('继续编辑');
    assert.equal((await call('role-show')).containers[0].items[0].count,3);
    await click('#gallery-new'); await button('放弃草稿'); await create('乙');
    const vault = (await call('library-list')).vault;
    assert.deepEqual(vault.map(e=>e.manifest.storedItem),[{id:'minecraft:diamond',count:3}]);
    await page.locator('#vault-items button[title*="minecraft:diamond"]').waitFor();
    await capture('returned');
    await slot(0); await button('选择原版物品');
    const search = page.getByLabel('搜索原版物品');
    await search.fill('minecraft:log');
    assert.equal(await page.locator('.rm-vanilla-list button').count(),0);
    await search.fill('minecraft:oak_log');
    await click('.rm-vanilla-list button'); await button('添加物品');
    await click('#role-version'); await page.locator('dialog select').selectOption('1.12.2');
    await button('转换并保留草稿');
    assert.equal((await call('role-show')).containers[0].items[0].id,'minecraft:log');
    await slot(103); await page.getByLabel('物品编号').fill('minecraft:bread'); await button('添加物品');
    assert.match(await page.locator('#role-status').innerText(),/不能装备/);
    await capture('gear');
    await slot(1); await page.getByLabel('物品编号').fill('minecraft:diamond_sword');
    await page.getByLabel('数量',{exact:true}).fill('64'); await button('添加物品');
    assert.match(await page.locator('#role-status').innerText(),/堆叠上限/);
    assert.equal((await call('role-show')).containers[0].items.length,1);
    await click('#presets'); await click('#gallery-new'); await button('放弃草稿');
    const edition = page.getByLabel('游戏类型'), version = page.getByLabel('游戏版本');
    await page.getByLabel('角色名称').fill('山地探险');
    await page.keyboard.press('Tab'); await page.keyboard.press('ArrowDown');
    assert.equal(await edition.inputValue(),'bedrock');
    assert.equal(await version.inputValue(),'1.26.71.1.0');
    assert.match(await page.locator('#new-role-version-hint').innerText(),/基岩测试/);
    assert.doesNotMatch(await version.innerText(),/unknown/);
    await version.selectOption('custom');
    const manual = page.getByLabel('完整版本号',{exact:true});
    await manual.fill('1.21.120'); await button('创建并编辑');
    assert.equal(await manual.getAttribute('aria-invalid'),'true');
    assert.equal(await manual.evaluate(e => document.activeElement === e),true);
    await manual.fill('1.21.120.0.0');
    await capture('bedrock-version');
    await button('创建并编辑');
    assert.equal(await page.locator('#role-version').isVisible(),false);
    assert.equal(await page.locator('#role-armor button:enabled').count(),4);
    await slot(0); await button('选择原版物品');
    await search.fill('空地图');
    assert.match(await page.locator('.rm-vanilla-list').innerText(),/minecraft:empty_map/);
    await click('.rm-vanilla-list button'); await button('添加物品');
    await click('#role-offhand button'); await button('选择原版物品');
    await search.fill('盾牌'); await click('.rm-vanilla-list button'); await button('添加物品');
    await click('#presets'); await page.getByLabel('预设名称').fill('基岩开局');
    await button('另存为预设'); await click('#gallery-bag');
    const saved = await call('role-show');
    assert.equal(saved.preset,'基岩开局');
    assert.equal(saved.manifest.source.version,'1.21.120.0.0');
    assert.equal(await page.locator('#player-name').textContent(),'山地探险');
    assert.equal(saved.containers.find(c=>c.name==='Inventory').items[0].id,'minecraft:empty_map');
    assert.equal(saved.containers.find(c=>c.name==='Offhand').items[0].id,'minecraft:shield');
    await capture('bedrock-reopened');
    await click('#presets'); await click('#gallery-new'); await edition.selectOption('bedrock');
    await capture('bedrock-detected');
    await button('创建并编辑');
    assert.equal((await call('role-show')).manifest.source.version,'1.26.71.1.0');
    await click('#presets'); await click('#gallery-new'); await create('丙');
    assert.equal(await page.locator('#role-version').isVisible(),true);
    await slot(0); await button('选择原版物品'); await search.fill('minecraft:empty_map');
    assert.equal(await page.locator('.rm-vanilla-list button').count(),0);
    assert.deepEqual(errors,[]);
    console.log('未保存草稿和仓库退回、Java 转换、基岩版版本选择和校验、空地图和盾牌、保存重开、两版物品隔离通过');
  } catch(e) {
    await capture('error'); throw e;
  } finally { await browser.close(); }
})().catch(e => {console.error(e);process.exitCode=1;}).finally(stop);
