// Requires MC_BIN, a fresh MC_UI_OUT and a completed --save-safety directory as MC_FIXTURE.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright-core');
const { MC_BIN, MC_EDGE, MC_FIXTURE, MC_UI_OUT } = process.env;

assert.ok(MC_BIN && MC_UI_OUT && MC_FIXTURE, '请设置 MC_BIN、MC_UI_OUT 和 MC_FIXTURE');
assert.ok(!fs.existsSync(MC_UI_OUT), 'MC_UI_OUT 必须是尚未创建的目录');
const fixtures = ['java-source', 'bedrock-source'].map((name, index) => ({
  name, edition: index ? 'bedrock' : 'java', path: path.join(fs.realpathSync(MC_FIXTURE), name)
}));
for (const world of fixtures) {
  assert.equal(fs.lstatSync(world.path).isSymbolicLink(), false);
  assert.ok(fs.existsSync(path.join(world.path, 'level.dat')));
}
const { send, output, connect, stop } = require('./ui-host.cjs');
async function call(command, args = {}) {
  const reply = await send({command, ...args});
  assert.ok(reply.ok, reply.error?.message);
  return reply.result;
}

(async () => {
  await call('role-new', {name:'跨版仓库夹具', version:'1.20.1'});
  for (const resourceId of ['minecraft:diamond', 'minecraft:bread', 'housebridge:selector']) {
    const draft = resourceId === 'housebridge:selector' ? await call('role-selector') :
      await call('role-edit', {op:'add', slot:0, resourceId, count:1});
    const item = draft.containers.find(c => c.name === 'Inventory').items.find(i => i.slot === 0);
    await call('vault-store', {path:item.path});
  }
  await call('role-close');

  const browser = await chromium.launch({headless:true, executablePath:MC_EDGE ||
    'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'});
  try {
    const page = await browser.newPage({viewport:{width:1270,height:748}});
    page.setDefaultTimeout(8000);
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    const idle = () => page.locator('#role[aria-busy], #role-dialog[aria-busy]').waitFor({state:'detached'});
    const button = (name) => page.getByRole('button',{name,exact:true});
    const click = async (name) => { await button(name).click(); await idle(); };
    const chooseTarget = async (world) => {
      await click('选择目标玩家　›');
      await page.locator('#dialog-body .rm-choice').filter({hasText:world.path}).click();
      await page.locator('#dialog-body .rm-choice').filter({hasText:'本地玩家'}).click();
      await idle();
    };
    const openSource = async (world) => {
      await page.locator('.mc-row').filter({has:page.locator('canvas')})
        .and(page.locator('[aria-label$="· '+world.name+'"]')).click();
      const local = page.locator('#picker .mc-row[aria-label="本地玩家"]');
      await local.or(page.locator('#role:visible')).first().waitFor();
      if (!await page.locator('#role').isVisible()) await local.click();
      await page.locator('#role').waitFor();
      await idle();
    };
    const stored = (id) => page.locator('#vault-items button').filter({has:page.locator('.rm-icon')})
      .and(page.locator('[title*="'+id+'"]'));
    const slot = (n) => page.locator('.rm-item[data-area="Inventory"][data-item-slot="'+n+'"]');
    const copy = path.join(output,'跨版迁移.mcworld');
    const sources = new Set(fixtures.map(w => w.path));
    const requests = [];
    await connect(page, req => {
      requests.push(req);
      if (req.command === 'discover') return {ok:true,result:fixtures};
      if (req.command === 'item-images') return {ok:true,result:{}};
      if (req.command.endsWith('-appearance')) return {ok:false,error:{message:'隔离测试未读取外观'}};
      if (req.command === 'host-copy-dialog') return {ok:true,result:{path:copy}};
      if (['inspect','role-open'].includes(req.command) && sources.has(req.world)) return send(req);
      if (['role-plan','role-import'].includes(req.command) && sources.has(req.target) &&
          (req.command === 'role-plan' || req.output === copy)) return send(req);
      if (['vault-take','vault-swap','vault-store','library-list','role-close'].includes(req.command)) return send(req);
      return {ok:false,error:{message:'隔离测试未授权的命令 '+req.command}};
    });

    await openSource(fixtures[0]);
    await chooseTarget(fixtures[0]);
    assert.equal(await page.getByLabel('装备与副手',{exact:true}).isChecked(),true);
    assert.equal(await page.getByLabel('经验',{exact:true}).count(),1);
    await click('关闭对话框');

    await stored('housebridge:selector').dragTo(slot(2));
    await idle();
    await chooseTarget(fixtures[1]);
    await click('检查兼容性和差异');
    assert.match(await page.locator('#dialog-body .rm-alert').first().innerText(),/housebridge:selector/);
    assert.equal(await button('生成新副本').isEnabled(),false);
    await click('关闭对话框');
    await slot(2).click({modifiers:['Shift']});
    await idle();

    await chooseTarget(fixtures[1]);
    assert.match(await page.locator('#dialog-body').innerText(),/自动转换/);
    assert.equal(await page.locator('#dialog-body .rm-checks input').count(),3);
    assert.equal(await page.getByLabel('背包与快捷栏',{exact:true}).isChecked(),true);
    assert.equal(await page.getByLabel('装备与副手',{exact:true}).isChecked(),false);
    assert.equal(await page.getByLabel('经验',{exact:true}).count(),0);
    await page.getByLabel('导入方式').selectOption('merge');
    assert.equal(await page.getByLabel('装备与副手',{exact:true}).isEnabled(),false);
    await click('检查兼容性和差异');
    assert.deepEqual(requests.filter(req => req.command === 'role-plan').at(-1).options.sections,['inventory']);
    assert.match(await page.locator('#dialog-body').innerText(),/自动转换/);
    assert.equal(await button('生成新副本').isEnabled(),true);
    await click('生成新副本');
    await page.getByText('新副本已生成',{exact:true}).waitFor();
    assert.ok(fs.existsSync(copy));
    await click('返回角色');
    await click('返回');
    await click('放弃草稿');
    if (await page.locator('#picker .mc-back').isVisible()) await page.locator('#picker .mc-back').click();

    await openSource(fixtures[1]);
    await stored('housebridge:selector').click();
    assert.equal(await page.locator('#vault-take').isEnabled(),false);
    assert.equal(await page.locator('#vault-label').evaluate(label => label.classList.contains('error')),true);
    const attempts = requests.filter(req => req.command === 'vault-take').length;
    await stored('housebridge:selector').click({modifiers:['Shift']});
    await idle();
    assert.equal(requests.filter(req => req.command === 'vault-take').length,attempts);
    await stored('minecraft:diamond').click();
    assert.match(await page.locator('#vault-label').innerText(),/取回时转换为 minecraft:diamond/);
    await page.locator('#vault-take').click();
    await idle();
    const draft = () => call('role-show');
    const bag = async () => (await draft()).containers.find(c => c.name === 'Inventory').items;
    assert.equal((await bag()).find(i => i.slot === 1).id,'minecraft:diamond');
    await stored('minecraft:bread').dragTo(slot(0));
    await idle();
    assert.equal((await bag()).find(i => i.slot === 0).id,'minecraft:bread');
    assert.equal((await draft()).containers.find(c => c.name === 'Mainhand').items[0].id,'minecraft:bread');
    assert.equal(requests.some(req => req.command === 'vault-swap'),true);
    assert.deepEqual(errors,[]);
    console.log('同版分组、跨版迁移副本、仓库错误、按钮取回和跨版拖放交换通过');
  } catch (error) {
    const page = browser.contexts()[0]?.pages()[0];
    if (page) await page.screenshot({path:path.join(output,'error.png')});
    throw error;
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; }).finally(stop);
