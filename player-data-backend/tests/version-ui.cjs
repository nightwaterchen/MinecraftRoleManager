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
    await page.locator('dialog select').selectOption('1.21.1');
    await button('创建并编辑');
  };
  try {
    await connect(page, req => req.command === 'discover' ? {ok:true,result:[]} : send(req));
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
    assert.deepEqual(errors,[]);
    console.log('新建前提示、取消、未保存物品退回、版本选择与转换、装备和数量校验通过');
  } catch(e) {
    await capture('error'); throw e;
  } finally { await browser.close(); }
})().catch(e => {console.error(e);process.exitCode=1;}).finally(stop);
