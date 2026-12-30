// Only included in the isolated copy produced by tools/test-desktop-package.ps1.
// Drive the actual WebView2 host without OS input or a file picker.
(async () => {
  const { java, bedrock, modern, target, output } = window.fixture;
  const host = window.chrome.webview;
  let seq = 0;
  function request(command, args = {}) {
    return new Promise((resolve, reject) => {
      const id = 'smoke-' + (++seq);
      function message(e) {
        if (e.data.id !== id) return;
        host.removeEventListener('message',message);
        if (e.data.ok) resolve(e.data.result);
        else reject(new Error(e.data.error.message));
      }
      host.addEventListener('message',message);
      host.postMessage({ id, request: { command, ...args } });
    });
  }
  const waitFor = async (step, test) => {
    for (let i = 0; i < 60; i++) {
      if (test()) return;
      await new Promise(resolve => setTimeout(resolve,100));
    }
    throw new Error(step + '超时 ' + document.querySelector('#role-status').textContent + document.querySelector('#dialog-status').textContent);
  };
  try {
    await request('role-open', {world:java,player:'local'});
    await request('preset-save', {name:'桌面测试'});
    await request('role-close');
    document.querySelector('#open-role').click();
    await waitFor('选人页',() => document.querySelector('#gallery .figure[data-pos="0"]') && !document.querySelector('#role[aria-busy]'));
    document.querySelector('#gallery .figure[data-pos="0"]').click();
    const slot = () => document.querySelector('.rm-item[data-area="Inventory"][data-item-slot="0"]');
    await waitFor('读取角色',() => slot() && !document.querySelector('#role[aria-busy],#role-dialog[aria-busy]'));
    if (document.querySelectorAll('#role-character .rm-item,#role-content .rm-item').length !== 41) throw new Error('背包和装备格数量不正确');
    await waitFor('常驻仓库', () => document.querySelector('#vault-items .rm-item') && document.querySelector('#vault-homes .rm-item'));
    await waitFor('读取人物', () => !document.querySelector('#role-character[aria-busy]'));
    const rect = selector => document.querySelector(selector).getBoundingClientRect();
    const player = rect('#role-character'), inventory = rect('#role-content'), detail = rect('#role-detail');
    if (rect('#vault').left <= detail.right || rect('#vault').right > innerWidth ||
        rect('#vault-homes').top <= rect('#vault-items').bottom) throw new Error('仓库或房屋栏布局错误');
    const slots = selector => [...document.querySelectorAll(selector)].map(b => Number(b.dataset.itemSlot));
    if (player.right >= inventory.left || detail.top <= player.bottom || detail.top <= inventory.bottom ||
        detail.left >= inventory.left || detail.right <= inventory.right) throw new Error('物品栏左右或底部布局错误');
    if (slots('#role-character .rm-item').join() !== '103,102,101,100,150' ||
        slots('#role-content .rm-item').some((n,i) => n !== (i+9)%36)) throw new Error('装备或快捷栏位置错误');
    const portrait = document.querySelector('#role-portrait');
    if (!portrait.hidden && !portrait.getContext('2d').getImageData(0,0,portrait.width,portrait.height).data.some(v=>v))
      throw new Error('人物预览为空');
    if (portrait.hidden && document.querySelector('#skin-status').hidden) throw new Error('皮肤资源缺失提示丢失');
    slot().click();
    await waitFor('查看物品',() => !document.querySelector('#role[aria-busy]'));
    const input = document.querySelector('[aria-label="物品数量"]');
    if (!input.closest('#role-detail')) throw new Error('修改数量不在下方操作栏');
    input.value = '8';
    input.dispatchEvent(new Event('input',{bubbles:true}));
    [...document.querySelectorAll('#role-detail button')].find(b=>b.textContent === '修改').click();
    await waitFor('修改物品',() => slot().textContent.includes('8') && !document.querySelector('#role[aria-busy]'));
    await request('role-save', {output:output+'/java.mcplayer'});
    const modernRole = await request('role-open',{world:modern,player:'local'});
    const bag = modernRole.containers.find(c => c.name === 'back/Stacks')?.items[0];
    if (bag?.contents?.maps[0] !== 3) throw new Error('新版背包未读取到地图');
    await request('role-save',{output:output+'/items.mcplayer'});
    await request('role-close');
    await request('role-open',{package:output+'/items.mcplayer'});
    const args = {target,player:'local',options:{mode:'replace',sections:['curios'],backupTarget:true}};
    const plan = await request('role-plan',args);
    if (!plan.canApply || !plan.slots.some(s => s.container === 'back/Stacks')) throw new Error('新版饰品预览失败');
    const migrated = await request('role-import',{...args,output:output+'/modern-copy'});
    if (!migrated.backup || (await request('show',{package:migrated.backup})).manifest.playerId !== 'local') throw new Error('替换前备份失败');
    await request('role-open', {world:bedrock,player:'~local_player'});
    await request('role-save', {output:output+'/bedrock.mcplayer'});
  } catch (e) {
    const name = ('错误 ' + e.message).replace(/[<>:"/\\|?*]/g,'_').slice(0,80).trim();
    await request('preset-save',{name});
  }
})();
