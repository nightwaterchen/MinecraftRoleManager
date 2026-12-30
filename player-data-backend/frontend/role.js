// Character management in the existing schematic-table shell. All writes are explicit operations.
const RoleManager = (() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const el = (tag, text, className) => {
    const element = document.createElement(tag);
    if (text != null) element.textContent = text;
    if (className) element.className = className;
    return element;
  };
  const row = (...children) => { const r = el('div', null, 'rm-row'); r.append(...children); return r; };
  const note = text => el('p', text, 'rm-hint');
  const local = id => id === 'local' || id === '~local_player';
  const playerLabel = p => local(p.id) ? '本地玩家' : (p.name ? p.name + ' · ' : '玩家 ') + p.id;
  const version = w => (w.edition === 'java' ? 'Java ' : '基岩版 ') + w.version;
  const safe = s => String(s).replace(/[\\/:*?"<>|]+/g, '_').slice(0, 78);
  const effects = { slowness:'缓慢', mining_fatigue:'挖掘疲劳', nausea:'反胃', blindness:'失明', hunger:'饥饿', weakness:'虚弱', poison:'中毒', wither:'凋零' };
  const effectLabel = e => effects[e.id] + ' ' + e.level + ' 级　' + (e.ticks === -1 ? '无限' : Math.ceil(e.ticks / 20) + ' 秒');
  const groups = { inventory:'背包与快捷栏', equipment:'装备与副手', enderChest:'末影箱', experience:'经验', vitals:'生命与饥饿', effects:'负面效果', trinkets:'Trinkets 饰品', curios:'Curios 饰品' };
  const portableGroups = new Set(['inventory', 'equipment', 'enderChest']);
  const conversionHint = '所选分组的原版物品会自动转换为目标版本。无法保留的物品会在预览中说明。';
  const sameVersion = (a,b) => a.edition === b.edition && (a.edition === 'java'
    ? a.dataVersion != null && a.dataVersion === b.dataVersion : a.version === b.version);
  const active = item => item?.id && item.id !== 'minecraft:air' && item.count !== 0;
  const textOf = value => {
    if (!value?.snbt) return '';
    try { return JSON.parse(value.snbt); } catch { return value.snbt.replace(/^['"]|['"]$/g, ''); }
  };
  const meta = item => item?.data?.children?.tag?.children;
  const house = item => meta(item)?.HouseBridge?.children;
  const isPack = item => item.id.startsWith('sophisticatedbackpacks:') && item.id.endsWith('backpack');
  const accessoryNames = {back:'背部', belt:'腰带', body:'身体', bracelet:'手镯', charm:'护符', curio:'饰品',
    feet:'脚部', hands:'手部', head:'头部', necklace:'项链', ring:'戒指', face:'面部', cape:'披风', spellbook:'法术书',
    skull:'头骨', wallet:'钱包', aether_cape:'天境披风', aether_gloves:'天境手套', aether_pendant:'天境吊坠'};
  function accessoryLabel(c) {
    if (!c.adapter.startsWith('curios')) return c.name;
    const [part,layer] = c.name.split('/');
    return (accessoryNames[part] || part) + (layer === 'Cosmetics' ? '（外观）' : '');
  }
  function attachmentText(files) {
    if (!files?.length) return '';
    const packs = files.filter(f => f.key.startsWith('backpack_'));
    const maps = files.length - packs.length;
    return [packs.length && (packs.length + ' 个背包，' + packs.reduce((n,f) => n + f.stacks,0) + ' 组物品'), maps && (maps + ' 张地图')].filter(Boolean).join(' · ');
  }
  function customName(item) {
    const h = house(item);
    if (h) return '房屋胶囊 · ' + (textOf(h.Name) || '未命名');
    const name = textOf(meta(item)?.display?.children?.Name || item?.data?.children?.components?.children?.['minecraft:custom_name']);
    if (!name) return '';
    if (typeof name !== 'string') return name.text || '';
    if (!name.startsWith('{')) return name;
    try { return JSON.parse(name).text || ''; } catch { return name; }
  }

  function create({ ui, call, setStatus, packOf, pickWorld, openOverview, showRole, showGallery, exit }) {
    const dlg = $('role-dialog'), body = $('dialog-body'), actions = $('dialog-actions');
    const content = $('role-content'), detail = $('role-detail'), page = $('role');
    const galleryPage = $('gallery');
    const gallery = RoleGallery.create({
      send,run,show:showGallery,version,local, createRole: () => confirmLeave(newRole),
      back: () => role ? showRole() : exit(),
      enter: args => confirmLeave(() => load(args)),
      save: async name => {
        const saved = await send('preset-save',{name});
        dirty = false; render(); await gallery.open(currentDraft(),saved.output);
      }
    });
    let role, context, tab, selected, moving, dragSource, dirty, busy = false, pictures = {}, generation = 0, vanillaCatalog;
    let appearance, equipped, portraitRequest = 0;
    const gear = [
      ['头盔','helmet',103], ['胸甲','chestplate',102], ['护腿','leggings',101], ['靴子','boots',100], ['副手','shield',150]
    ];
    const changed = new Set(), editedEffects = new Set();
    let currentEffect;
    const src = () => role.manifest.source;
    const isBedrock = () => src().edition === 'bedrock';
    const armor = (name, slot) => name === 'Armor' || name === 'Inventory' && slot >= 100 && slot <= 103;
    const container = name => role.containers.find(c => c.name === name);
    const ender = () => isBedrock() ? 'EnderChestInventory' : 'EnderItems';
    const itemAt = (c, slot) => c?.items.find(i => i.slot === slot && active(i));
    const title = item => customName(item) || pictures[item.id]?.name || item.id;
    const displayName = item => title(item) === item.id ? item.id.split(':').at(-1) : title(item);
    const origin = () => role.preset || (context ? packOf(context.w) + ' · ' : '') + src().name;
    const currentDraft = () => ({name:origin(),preset:role.preset,manifest:role.manifest,appearance});
    function status(text, error = false) {
      const line = dlg.open ? $('dialog-status') : !galleryPage.hidden ? $('gallery-status') : $('role-status');
      if (page.hidden && galleryPage.hidden && !dlg.open) { setStatus(text); return; }
      line.textContent = text; line.title = text; line.hidden = !text; line.classList.toggle('error', error);
    }
    async function send(command, args = {}) {
      const r = await call({ command, ...args });
      if (!r.ok) throw new Error(r.error?.message || '操作失败');
      return r.result;
    }
    async function run(fn) {
      if (busy || ui.busy) return;
      busy = true;
      const parent = dlg.open ? dlg : !galleryPage.hidden ? galleryPage : page;
      parent.setAttribute('aria-busy','true');
      if (dlg.open) status('');
      try { await fn(); }
      catch (error) { status(error.message, true); }
      finally { parent.removeAttribute('aria-busy'); busy = false; }
    }
    const button = (label, fn, main = false) => {
      const b = el('button', label, 'rm-btn' + (main ? ' rm-main' : ''));
      b.type = 'button'; b.onclick = () => run(fn);
      return b;
    };
    const choice = (label, sub, fn) => {
      const b = button(label, fn); b.classList.add('rm-choice');
      if (sub) b.append(el('small', sub));
      return b;
    };
    const input = (label, value, min, max) => {
      const field = el('input');
      field.type = min == null ? 'text' : 'number'; field.value = value ?? '';
      if (min != null) { field.min = min; field.max = max; field.step = '1'; }
      field.setAttribute('aria-label', label); return field;
    };
    const field = (label, control) => { const wrap = el('label', label, 'rm-field'); wrap.append(control); return wrap; };
    const check = (label, checked) => {
      const box = el('input'); box.type = 'checkbox'; box.checked = checked;
      const wrap = el('label', null, 'rm-check'); wrap.append(box, label); return { box, wrap };
    };
    function modal(label, ...items) {
      $('dialog-title').textContent = label;
      body.replaceChildren(...items); body.scrollTop = 0; actions.replaceChildren();
      if (!dlg.open) dlg.showModal();
      status('');
    }
    function close() { dlg.close(); }
    $('dismiss').onclick = () => { if (!busy) close(); };
    dlg.oncancel = e => { if (busy) e.preventDefault(); };
    function confirmLeave(fn) {
      if (!dirty) return fn();
      modal('还有未保存的修改', el('p', '继续会丢弃当前草稿。尚未保存或迁入副本的取回物品会按取回前的状态退回仓库。'));
      actions.append(button('继续编辑', close), button('放弃草稿', () => { close(); return fn(); }));
    }
    function browse(picked) {
      modal('打开存档', choice('存档文件夹', '选择含 level.dat 的世界目录', () => choose('host-world-folder')),
        choice('世界压缩包', '.zip 或 .mcworld', () => choose('host-open-world')));
      async function choose(cmd) {
        const file = await send(cmd);
        if (file) { close(); await picked(file); }
      }
    }
    $('browse').onclick = () => run(() => browse(pickWorld));
    $('open-role').onclick = () => run(() => gallery.open());
    function open(w, info, player) {
      // A manually chosen world can already be inside the browse handler.
      const start = () => load({ world: w.path, player: player.id }, { w, info, player });
      return busy ? start() : run(start);
    }
    async function load(args, source = null, existing = null) {
      status('正在读取角色…');
      const data = existing || await send('role-open', args);
      close();
      gallery.close();
      if (args.package) gallery.remember(args.package,data.manifest);
      role = data; context = source; generation++; pictures = {}; appearance = equipped = null;
      $('role-version').hidden = isBedrock();
      $('role-portrait').hidden = true;
      $('skin-status').textContent = '正在读取皮肤…'; $('skin-status').hidden = false;
      currentEffect = data.status.effects[0]?.id || 'slowness';
      tab = 'bag'; selected = null; moving = dragSource = null; dirty = false; changed.clear(); editedEffects.clear();
      if (args.preset) {
        if (data.status.health != null && data.status.food != null) changed.add('vitals');
        if (data.status.effects.length) changed.add('effects');
      }
      const bag = container('Inventory'), first = itemAt(bag,role.selected) ||
        bag?.items.find(i => active(i) && house(i)) || bag?.items.find(i => active(i) && i.slot < 36);
      if (first) selected = { name: 'Inventory', slot: first.slot };
      showRole(); render(); refreshImages();
      $('houses').textContent = context ? '地图打包' : '打开房屋包';
      vaultSearch.value = ''; library=[]; highlighted=null;
      vaultItems.scrollTop=vaultHomes.scrollLeft=0;
      vaultItems.replaceChildren(); vaultHomes.replaceChildren();
      vaultTake.disabled = true; vaultInfo('正在读取仓库…','');
      // The inventory is already interactive. Loading another page of icons must
      // not swallow the next click on Back, a slot, or the map button.
      refreshVault();
      $('role-tabs').querySelector('[aria-pressed=true]').focus();
    }

    async function newRole() {
      vanillaCatalog ||= await send('vanilla-items');
      const bedrock = await send('vanilla-items', { edition: 'bedrock' });
      const name = input('角色名称', '新建角色');
      name.maxLength = 96;
      const edition = el('select');
      edition.append(new Option('Java 版', 'java'), new Option('基岩版', 'bedrock'));
      const select = el('select');
      const custom = input('完整版本号', '');
      custom.placeholder = '例如 1.21.120.0.0';
      const manual = field('完整版本', custom);
      const hint = note('');
      hint.id = 'new-role-version-hint';
      hint.setAttribute('aria-live', 'polite');
      select.setAttribute('aria-describedby', hint.id);
      custom.setAttribute('aria-describedby', hint.id);
      const pattern = new RegExp(bedrock.versionPattern);
      const worlds = ui.worlds.filter(w => w.edition === 'bedrock' && pattern.test(w.version));
      const detected = new Set(worlds.map(w => w.version));
      const updateVersion = () => {
        manual.hidden = select.value !== 'custom';
        custom.required = !manual.hidden;
        custom.removeAttribute('aria-invalid');
        if (edition.value === 'java') {
          hint.textContent = '原版物品可以跨版本和平台迁移。要带上模组物品或房屋，请选择与目标存档相同的版本。';
          return;
        }
        const matches = worlds.filter(w => w.version === select.value);
        hint.textContent = matches.length
          ? '匹配本机存档「' + matches[0].name + '」' + (matches.length > 1 ? '等 ' + matches.length + ' 个世界' : '') + '。迁往其他版本时，兼容的原版物品会自动转换。'
          : '支持基岩版 1.20、1.21 和 1.26 系列。请填写五段版本号，迁往其他版本时会检查物品兼容性。';
      };
      edition.onchange = () => {
        select.replaceChildren();
        if (edition.value === 'java') {
          for (const item of vanillaCatalog.versions) select.append(new Option(item.label, item.version));
          select.value = '1.20.1';
        } else {
          for (const v of new Set([...detected, ...bedrock.versions]))
            select.append(new Option(v + (detected.has(v) ? '（本机存档）' : ''), v));
          select.append(new Option('手动填写…', 'custom'));
        }
        updateVersion();
      };
      select.onchange = updateVersion;
      custom.oninput = () => { if (custom.hasAttribute('aria-invalid')) updateVersion(); };
      edition.onchange();
      modal('新建角色', field('角色名称', name), field('游戏类型', edition), field('游戏版本', select), manual, hint);
      actions.append(button('取消', close), button('创建并编辑', async () => {
        const label = name.value.trim() || '新建角色';
        const version = manual.hidden ? select.value : custom.value.trim();
        if (!manual.hidden && !pattern.test(version)) {
          custom.setAttribute('aria-invalid', 'true');
          hint.textContent = '请填写 1.20、1.21 或 1.26 开头的完整五段版本号，例如 1.21.120.0.0。';
          custom.focus();
          return;
        }
        const data = await send('role-new', { name: label, edition: edition.value, version });
        await load({}, null, data);
      }, true));
      name.focus(); name.select();
    }

    async function loadImages(items) {
      const now = generation;
      const ids = [...new Set(items.map(i => i.id).filter(id => !pictures[id]))];
      for (let i = 0; i < ids.length; i += 256) {
        const r = await call({ command: 'item-images', ids:ids.slice(i,i+256) });
        if (now !== generation || !role || !r.ok) return false;
        Object.assign(pictures, r.result);
      }
      return true;
    }
    async function refreshImages() {
      if (!await loadImages(role.containers.flatMap(c => c.items.filter(active)))) return;
      for (const box of page.querySelectorAll('.rm-icon:not(#vault *)')) fillImage(box, box.dataset.item);
      for (const button of page.querySelectorAll('[data-item-slot]')) {
        const item = itemAt(container(button.dataset.area), Number(button.dataset.itemSlot));
        if (item) labelItem(button, item);
      }
      const item = selection();
      if (item && $('item-name')) {
        $('item-name').textContent = displayName(item);
        $('item-name').title = title(item);
      }
    }
    function fillImage(box, id) {
      box.dataset.item = id;
      const art = pictures[id];
      if (art?.png) {
        const img = el('img'); img.alt = ''; img.draggable = false; img.src = 'data:image/png;base64,' + art.png;
        box.replaceChildren(img);
      } else box.textContent = (art?.name || id).split(':').at(-1);
    }
    function selection() { return selected && itemAt(container(selected.name), selected.slot); }
    function sectionFor(name, slot) {
      const c = container(name);
      if (c?.adapter !== 'vanilla' && c) return c.adapter.split('-')[0];
      return name === ender() ? 'enderChest' : name === 'Inventory' && slot < 36 ? 'inventory' : 'equipment';
    }
    async function update(op, args, next = selected) {
      const direct = ['role-selector','role-attach-house','vault-store','vault-take','vault-swap'].includes(op);
      role = await send(direct ? op : 'role-edit', direct ? args : { op, ...args });
      if (op === 'effect') { changed.add('effects'); editedEffects.add(args.resourceId); }
      else if (op === 'vitals') changed.add('vitals');
      else {
        if (selected && ['move','remove','vault-store','count'].includes(op)) changed.add(sectionFor(selected.name, selected.slot));
        if (op === 'swap') {
          if (args.fromName != null) changed.add(sectionFor(args.fromName, args.fromSlot));
          if (args.container != null) changed.add(sectionFor(args.container, args.slot));
        }
        if (next) changed.add(sectionFor(next.name, next.slot));
        if (['role-selector','role-attach-house','vault-take','vault-swap'].includes(op)) changed.add('inventory');
      }
      selected = next; moving = null; dirty = true; close(); render(); refreshImages();
      if (op === 'vault-store') { vaultSearch.value = ''; highlighted=null; vaultItems.scrollTop=0; await refreshVault(); }
      else if (op === 'vault-take' || op === 'vault-swap') { highlighted=null; await refreshVault(); }
      else if (highlighted) chooseStored(highlighted);
    }
    function labelItem(b, item) {
      const description = b.dataset.label + ' · ' + title(item) + ' × ' + (item.count ?? 1);
      b.title = description + '\n' + item.id; b.setAttribute('aria-label', description);
    }
    function cell(name, slot, label) {
      const c = container(name), item = itemAt(c, slot);
      const editable = c && (name === ender() || name === 'Inventory' ||
        (name === 'Armor' || name === 'Offhand') && c.items.some(i => i.slot === slot));
      const b = el('button', null, 'rm-item');
      b.dataset.label = label; b.dataset.area = name; b.dataset.itemSlot = slot;
      b.disabled = !item && !editable;
      b.draggable = !!item;
      b.title = label + ' · 空'; b.setAttribute('aria-label', b.title);
      b.setAttribute('aria-pressed', String(selected?.name === name && selected.slot === slot));
      if (item) {
        const box = el('span', null, 'rm-icon'); fillImage(box, item.id); b.append(box); labelItem(b, item);
        if (item.count > 1) b.append(el('b', String(item.count)));
      }
      b.ondragstart = e => {
        if (!item || busy) { e.preventDefault(); return; }
        dragSource = { kind:'slot', item, name, slot };
        moving = item;
        e.dataTransfer?.setData('text/plain', `${name}:${slot}`);
        if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
        b.classList.add('is-dragging');
      };
      b.ondragend = () => {
        b.classList.remove('is-dragging');
        if (dragSource?.kind === 'slot' && dragSource.name === name && dragSource.slot === slot) {
          dragSource = null; moving = null;
        }
      };
      b.ondragover = e => {
        if (!dragSource || (dragSource.kind === 'slot' && dragSource.name === name && dragSource.slot === slot)) return;
        if (dragSource.kind === 'vault' && !editable) return;
        if (dragSource.kind === 'slot' && !editable) return;
        e.preventDefault();
        if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
      };
      b.ondrop = e => {
        if (!dragSource) return;
        e.preventDefault();
        const source = dragSource;
        dragSource = null; moving = null;
        if (source.kind === 'vault') {
          if (!editable || source.entry.file) return;
          run(() => {
            if (storedWarning(source.entry)) { chooseStored(source.entry); return; }
            return update(item ? 'vault-swap' : 'vault-take', {name:source.entry.name, container:name, slot}, {name,slot});
          });
          return;
        }
        if (source.name === name && source.slot === slot) return;
        run(() => update('swap', {path:source.item.path, fromName:source.name, fromSlot:source.slot, container:name, slot}, {name,slot}));
      };
      b.onclick = e => run(async () => {
        if (e.shiftKey && item && !moving) {
          await update('vault-store', {path:item.path}, null);
          return;
        }
        if (moving) {
          if (!editable || item) { status('请选择背包、装备栏或末影箱中的空格。', true); return; }
          await update('move', { path: moving.path, container: name, slot }, { name, slot }); return;
        }
        selected = { name, slot };
        for (const button of page.querySelectorAll('[data-item-slot]')) button.setAttribute('aria-pressed', String(button === b));
        renderDetail(); status(dirty ? '草稿已修改' : '只写入新副本');
      });
      return b;
    }
    function grid(name, first, count) {
      const g = el('div', null, 'rm-grid');
      for (let slot = first; slot < first + count; slot++) {
        const label = name === ender() ? '末影箱 ' + (slot + 1) : slot < 9 ? '快捷栏 ' + (slot + 1) : '背包 ' + (slot - 8);
        g.append(cell(name, slot, label));
      }
      return g;
    }
    const bar = (text, sub = '') => { const line = el('div', text, 'rm-bar'); line.append(el('small', sub)); return line; };
    function renderPlayer() {
      const player = context?.player || { id: role.manifest.playerId, name: role.manifest.playerId === 'preset' ? src().name : null };
      const display = playerLabel(player);
      $('player-name').textContent = player.name || (local(player.id) ? display : '玩家 ' + player.id.slice(0,8));
      $('player-name').title = display;
      $('player-level').textContent = role.experience == null ? '' : '经验等级 ' + role.experience;
      $('role-source').title = display + '　/　' + version(src());
      const slots = gear.map(([label,kind,javaSlot],i) => {
        const b = isBedrock() ? (i === 4 ? cell('Offhand',0,label) : cell('Armor',i,label)) : cell('Inventory',javaSlot,label);
        if (!b.children.length) b.dataset.empty = kind;
        return b;
      });
      $('role-armor').replaceChildren(...slots.slice(0,4)); $('role-offhand').replaceChildren(slots[4]);
      decoratePlayer();
      const key = slots.slice(0,4).map(b => b.querySelector('.rm-icon')?.dataset.item || '').join('|');
      if (key !== equipped) {
        equipped = key;
        refreshPortrait(++portraitRequest);
      }
    }
    // Keep equipment buttons and keyboard focus in place when the local images arrive.
    function decoratePlayer() {
      $('role-source').textContent = appearance?.images.skin && !appearance.custom ? '默认皮肤　/　' + version(src()) : version(src());
      for (const b of $('role-character').querySelectorAll('[data-empty]')) {
        const art = appearance?.images[b.dataset.empty];
        if (art) {
          const img = art.cloneNode(); img.className = 'rm-slot-icon'; img.alt = ''; img.draggable = false;
          b.replaceChildren(img);
        } else b.replaceChildren(el('span',b.dataset.label,'rm-empty-slot'));
      }
      RolePortrait.vitals(role.status,appearance?.images);
    }
    async function refreshPortrait(request) {
      $('role-character').setAttribute('aria-busy','true');
      const r = await call({command:'role-appearance'});
      if (request !== portraitRequest || !role) return;
      const data = r.ok ? await RolePortrait.decode(r.result) : { images:{} };
      if (request !== portraitRequest || !role) return;
      appearance = data;
      decoratePlayer();
      RolePortrait.show(appearance);
      $('role-character').removeAttribute('aria-busy');
    }
    function render() {
      const label = origin(); $('role-name').textContent = label; $('role-name').title = label;
      renderPlayer();
      for (const b of $('role-tabs').children) b.setAttribute('aria-pressed', String(b.dataset.tab === tab));
      if (content.dataset.tab !== tab) content.scrollTop = 0;
      content.dataset.tab = tab;
      content.replaceChildren();
      if (tab === 'bag') {
        const bag = container('Inventory');
        const used = bag?.items.filter(i => active(i) && i.slot < 36).length || 0;
        content.append(bar('背包', bag ? '已用 ' + used + ' / 36 格' : '当前玩家没有可识别的背包'), grid('Inventory', 9, 27),
          bar('快捷栏', '游戏手持格　' + (role.selected + 1)), grid('Inventory', 0, 9));
      } else if (tab === 'ender') {
        if (container(ender())) content.append(bar('末影箱'), grid(ender(), 0, 27));
        else content.append(note('这名玩家没有可识别的末影箱。'));
      } else if (tab === 'extras') {
        const extras = role.containers.filter(c => c.adapter !== 'vanilla');
        if (!extras.length) content.append(note('未找到已适配的饰品槽。Curios 支持 Java 1.20.1 和 1.21.1，Trinkets 支持 1.20.1。'));
        for (const c of extras) {
          const items = el('div', null, 'rm-extra');
          const label = accessoryLabel(c);
          for (const i of c.items.filter(active)) items.append(cell(c.name, i.slot, label));
          if (!items.children.length) continue;
          const heading = bar(label, c.adapter.startsWith('curios') ? 'Curios' : 'Trinkets');
          heading.title = c.name;
          content.append(heading, items);
        }
        if (extras.length && !content.children.length) content.append(note('此角色没有佩戴饰品。'));
      } else renderStatus();
      renderDetail();
      status(moving ? '选择要移入的空格' : role.warnings[0] || (dirty ? '草稿已修改' : '只写入新副本'), !!role.warnings.length);
    }
    for (const b of $('role-tabs').children) b.onclick = () => run(() => {
      tab = b.dataset.tab;
      if (!['bag','ender'].includes(tab)) moving = null;
      if (!moving) selected = null;
      render();
    });
    function showContents(item, summary) {
      if (!item.contents) return;
      const {stacks, maps, backpacks, problems} = item.contents;
      const caption = [backpacks && ('背包内 ' + stacks.length + ' 组物品'), maps.length && (maps.length + ' 张地图')].filter(Boolean).join(' · ');
      if (!stacks.length && !problems.length) {
        if (caption) summary.append(note(caption + (maps.length ? '　#' + maps.join('、#') : '')));
        return;
      }
      const open = button(problems.length ? '查看数据问题' : caption, () => {
        const rows = el('div',null,'rm-contents');
        modal(caption || '物品数据',...problems.map(t => el('p',t,'rm-alert')),rows);
        for (const stack of stacks) {
          const art = el('span',null,'rm-icon');
          fillImage(art,stack.id);
          const line = row(art,el('span',title(stack)),el('b','×' + stack.count));
          line.title = stack.id;
          rows.append(line);
        }
        loadImages(stacks).then(ready => {
          if (!ready || !rows.isConnected) return;
          stacks.forEach((stack,i) => {
            const line = rows.children[i];
            fillImage(line.firstChild,stack.id);
            line.children[1].textContent = title(stack);
          });
        });
      });
      open.classList.add('rm-view-contents');
      if (problems.length) open.classList.add('rm-warning');
      summary.append(open);
    }
    function renderDetail() {
      detail.replaceChildren();
      if (tab === 'status' && !selected) { effectEditor(); return; }
      if (moving) {
        const titleLine = el('strong',title(moving) + ' × ' + (moving.count ?? 1), 'rm-cut');
        const cancel = button('取消移动', () => { moving = null; selected = null; render(); });
        detail.append(titleLine,row(note('选择背包、装备栏或末影箱中的空格。请核对装备部位。'), cancel));
        return;
      }
      const item = selection();
      if (!item) {
        if (!selected) {
          detail.append(el('strong', '物品详情'), note('选择物品查看详情，选择空格添加物品。'));
          return;
        }
        const id = input('物品编号', 'minecraft:'); id.className = 'rm-id'; id.spellcheck = false; id.autocomplete = 'off';
        const equip = sectionFor(selected.name, selected.slot) === 'equipment';
        const count = input('数量', 1, 1, armor(selected.name, selected.slot) ? 1 : 99);
        count.disabled = count.max === '1';
        const where = page.querySelector('.rm-item[aria-pressed=true]')?.dataset.label;
        const add = button('添加物品', () => update('add', { resourceId: id.value.trim(), count: count.valueAsNumber, slot: selected.slot, container: selected.name }), true);
        const pick = button('选择原版物品', () => chooseVanilla(id));
        const controls = row(field('物品编号',id),field('数量', count), pick, add);
        controls.classList.add('rm-summary');
        detail.append(row(el('strong', where), note(equip ? '请填写适合此部位的物品编号。' : '使用游戏里的物品编号，例如 minecraft:bread。')), controls);
        return;
      }
      const picture = el('div', null, 'rm-picture'), art = el('span', null, 'rm-icon'); fillImage(art,item.id); picture.append(art);
      const name = el('strong', displayName(item),'rm-cut'); name.id = 'item-name'; name.title = title(item);
      const identifier = el('small',item.id,'rm-cut'); identifier.title = item.id;
      const description = el('div',null,'rm-description'); description.append(name,identifier);
      const summary = row(picture,description); summary.classList.add('rm-summary');
      detail.append(summary);
      showContents(item,summary);
      const h = house(item);
      if (h || item.id.startsWith('housebridge:h')) {
        const key = (h ? textOf(h.House) : item.id).split(':')[1];
        const size = h?.Size?.snbt?.replace(/^\[I;\s*|\]$/g,'').split(/,\s*/).join(' × ');
        const link = role.manifest.houses?.find(v => v.key === key);
        const alignment = link?.standingOffset != null ? '地基对齐脚底，地下 ' + link.standingOffset + ' 层。' : '';
        const state = h?.Expanded ? '已展开，请先回到游戏收回。' : !link ? '缺少房屋结构，请从原世界重新导出。' :
          alignment || '迁移时会带上房屋和箱内物品。';
        summary.append(note((size ? size + ' 格。' : '') + state));
        if (h?.Expanded) return;
      } else if (armor(selected.name, selected.slot)) summary.append(note('护甲每格一件，可移至其他空格。'));
      else if (!item.id.startsWith('housebridge:') && !isPack(item)) {
        const n = input('物品数量', item.count ?? 1, 1, 99);
        const set = button('修改', () => update('count', { path: item.path, count: n.valueAsNumber }));
        set.disabled = true; n.oninput = () => { set.disabled = !n.validity.valid || !n.value || n.valueAsNumber === item.count; };
        summary.append(row(el('span','数量'), n, set));
      }
      detail.append(row(button('移动到其他格', () => { moving = item; render(); }),
        button('存入仓库', () => update('vault-store', { path: item.path }, null))));
    }
    async function chooseVanilla(target) {
      const catalog = isBedrock()
        ? await send('vanilla-items', { edition: 'bedrock', version: src().version })
        : (vanillaCatalog ||= await send('vanilla-items'));
      const version = isBedrock() ? null : catalog.versions.find(v => v.dataVersion === src().dataVersion)?.version;
      const search = input('搜索原版物品', ''); search.type = 'search'; search.placeholder = '名称或 minecraft:item_id';
      const list = el('div', null, 'rm-vanilla-list');
      const draw = () => {
        const query = search.value.trim().toLowerCase();
        const rows = catalog.items.filter(item => (isBedrock() || item.versions.includes(version)) &&
          (!query || item.id.includes(query) || item.name.includes(query)));
        list.replaceChildren(...rows.map(item => choice(item.name, item.maxStack ? item.id + ' · 每格最多 ' + item.maxStack : item.id,
          () => { target.value = item.id; close(); target.focus(); })));
        if (!rows.length) list.append(note('没有匹配的原版物品。'));
      };
      search.oninput = draw;
      modal('选择原版物品', note(isBedrock()
        ? '这里列出基岩版常用原版物品。其他物品请核对目标版本后手动填写编号。'
        : '这里只显示原版物品。整合包物品请在目标整合包中确认后再用编号添加。'), search, list);
      actions.append(button('关闭', close)); draw(); search.focus();
    }
    async function switchVersion() {
      if (isBedrock()) { status('基岩版角色不能切换到 Java 版本。', true); return; }
      const catalog = await send('vanilla-items');
      const select = el('select');
      for (const item of catalog.versions) select.append(new Option(item.label, item.version));
      select.value = src().version;
      const ids = [...new Set(role.containers.flatMap(c => c.items.filter(active).map(i => i.id)).filter(id => !id.startsWith('minecraft:')))].sort();
      const notes = [note('转换原版物品编号、数量和兼容的物品属性。请先将房屋、已填写地图和依赖世界数据的模组背包存入原版本仓库。')];
      if (ids.length) notes.push(el('p', '检测到整合包物品，转换时会原样保留并在结果中再次提醒：' + ids.join('、'), 'rm-alert'));
      modal('切换 Java 版本', ...notes, field('目标版本', select));
      actions.append(button('取消', close), button('转换并保留草稿', async () => {
        if (select.value === src().version) { close(); return; }
        const data = await send('role-convert', { version: select.value });
        await load({}, null, data); dirty = true; changed.add('inventory');
        const warning = (data.warnings || []).join(' ');
        if (warning) status('已切换版本。' + warning);
      }, true));
    }
    function renderStatus() {
      const s = role.status;
      content.append(bar('开局状态'));
      const values = el('div',null,'rm-condition');
      const hp = input('生命', s.health, 1, 20), food = input('饥饿值', s.food, 0, 20);
      hp.disabled = s.health == null; food.disabled = s.food == null;
      values.append(field('生命', hp), field('饥饿值', food)); content.append(values);
      const apply = button('修改状态', () => update('vitals', {
        health: hp.valueAsNumber !== s.health && !hp.disabled ? hp.valueAsNumber : null,
        food: food.valueAsNumber !== s.food && !food.disabled ? food.valueAsNumber : null
      }));
      apply.disabled = true;
      hp.oninput = food.oninput = () => {
        const valid = (f,v) => f.disabled || f.valueAsNumber === v || (f.value && f.validity.valid);
        apply.disabled = !valid(hp,s.health) || !valid(food,s.food) ||
          (hp.disabled || hp.valueAsNumber === s.health) && (food.disabled || food.valueAsNumber === s.food);
      };
      content.append(apply, bar('负面效果'));
      if (!s.effects.length) content.append(note('未设置可编辑的负面效果。'));
      for (const e of s.effects) {
        const r = row(el('span', effectLabel(e)),
          button('移除', () => update('effect', { resourceId: e.id, level: 0 })));
        r.classList.add('rm-line'); content.append(r);
      }
    }
    function effectEditor() {
      const title = el('strong','困难开局');
      detail.append(title);
      if (!role.status.supportsEffects) { detail.append(note('负面效果支持 Java 1.20.1、1.21.1 和基岩版。')); return; }
      const select = el('select');
      Object.entries(effects).forEach(([id,label]) => select.append(new Option(label,id)));
      select.value = currentEffect;
      const level = input('效果等级',1,1,128), seconds = input('持续秒数',120,1,1000000);
      const updateFields = () => {
        currentEffect = select.value;
        const old = role.status.effects.find(e => e.id === currentEffect);
        level.value = old?.level ?? 1; seconds.value = old?.ticks > 0 ? Math.ceil(old.ticks / 20) : 120;
      };
      select.onchange = updateFields; updateFields();
      const controls = row(field('效果', select), field('等级',level), field('秒数',seconds),
        button('设置效果', () => update('effect',{ resourceId: select.value, level: level.valueAsNumber, seconds: seconds.valueAsNumber }), true));
      controls.classList.add('rm-summary');
      detail.replaceChildren(row(title, note('设置同名效果会替换原等级和时长。可另存为开局预设。')),controls);
    }
    const vaultSearch = $('vault-search'), vaultItems = $('vault-items'), vaultHomes = $('vault-homes');
    const vaultTake = $('vault-take'), vaultLabel = $('vault-label'), vaultTrash = $('vault-trash');
    let library = [], highlighted, vaultRequest = 0;
    const canCarry = () => isBedrock() || src().dataVersion === 3465;
    function vaultInfo(first, second, error = false) {
      vaultLabel.classList.toggle('error',error);
      vaultLabel.replaceChildren(...[first,second].filter(Boolean).map(s => el('span',s)));
      vaultLabel.title = [first,second].filter(Boolean).join('\n');
    }
    function storedWarning(entry) {
      if (entry.error) return entry.error;
      const matches = sameVersion(entry.manifest.source, src());
      if (entry.home) {
        if (!matches) return '房屋版本不匹配';
        return entry.file && !canCarry() && !context ? '请从目标存档打开背包' : '';
      }
      return entry.conversion?.error || (entry.conversion?.id || matches ? '' : '物品版本不匹配');
    }
    const storedConversion = entry => entry.conversion?.id && !entry.conversion.error
      ? '取回时转换为 ' + entry.conversion.id + ' × ' + entry.conversion.count : '';
    function chooseStored(entry) {
      highlighted = entry;
      for (const b of $('vault').querySelectorAll('button[data-path]'))
        b.setAttribute('aria-pressed',String(b.dataset.path === entry?.path));
      vaultTake.textContent = '取回背包';
      vaultTake.disabled = true;
      if (!entry) {
        vaultInfo(vaultSearch.value ? '没有匹配的物品或房屋' : '选择背包物品，点「存入仓库」','');
        return;
      }
      if (entry.error) { vaultInfo(entry.name,entry.error,true); return; }
      const m = entry.manifest, from = m.source;
      const native = entry.file && !canCarry();
      const full = container('Inventory')?.items.filter(i=>active(i) && i.slot>=0 && i.slot<36).length>=36;
      const carried = entry.file && role.manifest.houses?.some(h=>h.key==='h'+m.id);
      const warn = storedWarning(entry);
      vaultTake.disabled = !!warn || (!native && (full || !!carried));
      vaultTake.textContent = native ? '导入世界副本' : carried ? '已在背包' : full ? '背包已满' : '取回背包';
      const text = version(from) + ' · ' + from.name;
      vaultInfo(entry.label, warn || storedConversion(entry) || text, !!warn);
      vaultLabel.title = entry.description;
    }
    async function takeStored(entry, target = null) {
      if (!entry) return;
      if (storedWarning(entry)) { chooseStored(entry); return; }
      if (entry.file) {
        if (canCarry()) return attachHouse(entry.path);
        return nativeHouse(entry.path);
      }
      const before = new Set(container('Inventory').items.filter(active).map(i=>i.slot));
      tab = 'bag';
      await update('vault-take', {name:entry.name, ...(target || {})}, target || null);
      if (!target) selectNewItem(before);
    }
    function renderVault(focus) {
      const query = vaultSearch.value.trim().toLowerCase();
      const visible = library.filter(entry => entry.search.includes(query));
      const regular = visible.filter(v => !v.home), homes = visible.filter(v => v.home);
      $('vault-count').textContent = regular.length + ' 组';
      $('vault-home-count').textContent = homes.length + ' 栋';
      for (const [grid,items] of [[vaultItems,regular],[vaultHomes,homes]]) {
        grid.ondragover = e => {
          if (dragSource?.kind !== 'slot') return;
          e.preventDefault();
          if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
        };
        grid.ondrop = e => {
          if (dragSource?.kind !== 'slot') return;
          e.preventDefault();
          const source = dragSource;
          dragSource = null; moving = null;
          run(() => update('vault-store', {path:source.item.path}, null));
        };
        const fragment = document.createDocumentFragment();
        for (const entry of items) {
          const cell = el('button',null,'rm-item');
          cell.type = 'button'; cell.dataset.path = entry.path;
          cell.draggable = !entry.error;
          cell.title = entry.description; cell.setAttribute('aria-label',entry.description.replaceAll('\n',' · '));
          const icon = el('span',null,'rm-icon');
          if (entry.error) icon.textContent='损坏';
          else {
            fillImage(icon,entry.art);
            if (entry.home && !icon.firstElementChild) icon.textContent = entry.label;
            if (icon.firstElementChild) icon.firstElementChild.loading = 'lazy';
          }
          cell.append(icon);
          if (entry.count > 1) cell.append(el('b',String(entry.count)));
          cell.ondragstart = e => {
            if (!cell.draggable) { e.preventDefault(); return; }
            dragSource = {kind:'vault',entry};
            e.dataTransfer?.setData('text/plain',`vault:${entry.name}`);
            if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
            cell.classList.add('is-dragging');
          };
          cell.ondragend = () => {
            cell.classList.remove('is-dragging');
            if (dragSource?.kind === 'vault' && dragSource.entry.path === entry.path) dragSource = null;
          };
          if (grid === vaultItems) {
            cell.ondragover = e => {
              if (dragSource?.kind !== 'vault' || dragSource.entry.path === entry.path) return;
              e.preventDefault();
              if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
            };
            cell.ondrop = e => {
              if (dragSource?.kind !== 'vault' || dragSource.entry.path === entry.path) return;
              e.preventDefault();
              const source = dragSource;
              dragSource = null; moving = null;
              run(async () => {
                const reply = await send('vault-reorder', {source:source.entry.name, target:entry.name});
                if (!reply.ok) throw new Error(reply.error?.message || '仓库排序失败');
                await refreshVault();
              });
            };
          }
          cell.onclick = e => e.shiftKey ? run(() => takeStored(entry)) : chooseStored(entry);
          fragment.append(cell);
        }
        const columns = Math.max(1,Math.floor((grid.clientWidth+1)/47));
        const fill = grid===vaultHomes ? columns : columns*Math.max(1, Math.floor((grid.clientHeight+1)/47));
        for (let i=items.length; i<fill; i++) fragment.append(el('span',null,'rm-item'));
        grid.replaceChildren(fragment);
      }
      chooseStored(visible.find(e=>e.path===focus) || visible.find(e=>e.path===highlighted?.path) || visible[0]);
      if (focus) $('vault').querySelector('[aria-pressed=true]')?.scrollIntoView({block:'nearest',inline:'nearest'});
    }
    async function refreshVault(focus) {
      const request = ++vaultRequest, now = generation;
      const reply = await call({command:'library-list',scope:'vault'});
      if (now !== generation || request !== vaultRequest) return;
      if (!reply.ok) {
        vaultItems.replaceChildren(); vaultHomes.replaceChildren(); library=[];
        vaultTake.disabled = true; vaultInfo('无法读取仓库',reply.error?.message,true); return;
      }
      const { vault, homes=[] } = reply.result;
      const entries = [...vault,...homes.map(e=>({...e,file:true}))];
      for (const entry of entries) {
        const m = entry.manifest, item = m?.storedItem;
        entry.home = !!entry.file || (m?.houses?.length && (item?.id==='housebridge:deployer' || item?.id.startsWith('housebridge:h')));
        if (!(entry.file || item?.id) || !m?.source) entry.error = '无法读取该文件';
        entry.art = entry.home ? 'housebridge:deployer' : entry.conversion?.id || item?.id;
      }
      await loadImages(entries.filter(e=>e.art).map(e=>({id:e.art})));
      if (now !== generation || request !== vaultRequest) return;
      for (const entry of entries) {
        const m = entry.manifest, i = m?.storedItem;
        entry.count = i?.count || 1;
        const name = entry.home ? (entry.file ? m?.name : m.houses[0].name) : pictures[entry.art]?.name || i?.id;
        entry.label = entry.error ? entry.name : (name || '房屋方块') + (entry.count>1 ? ' × '+entry.count : '');
        const origin = m?.source ? version(m.source)+' · '+m.source.name : '';
        const size = entry.file && m?.bounds ? ['x','y','z'].map(a => m.bounds.max[a]-m.bounds.min[a]+1).join(' × ')+' 格' : '';
        entry.description = [entry.label,i?.id,size,origin,attachmentText(m?.itemFiles),storedWarning(entry) || storedConversion(entry)].filter(Boolean).join('\n');
        entry.search = entry.description.toLowerCase();
      }
      library = entries.sort((a,b)=>b.modified.localeCompare(a.modified));
      if (focus) vaultSearch.value = '';
      renderVault(focus);
    }
    new ResizeObserver(() => {
      if (!page.hidden && role && vaultItems.childElementCount)
        renderVault();
    }).observe(vaultItems);
    vaultSearch.oninput = () => { vaultItems.scrollTop = vaultHomes.scrollLeft = 0; renderVault(); };
    vaultHomes.onwheel = e => {
      if (vaultHomes.scrollWidth <= vaultHomes.clientWidth || !e.deltaY) return;
      e.preventDefault(); vaultHomes.scrollLeft += e.deltaY;
    };
    vaultTake.onclick = () => run(async () => {
      if (!highlighted || vaultTake.disabled) return;
      await takeStored(highlighted);
    });
    vaultTrash.ondragover = e => {
      if (!dragSource || (dragSource.kind !== 'slot' && dragSource.kind !== 'vault')) return;
      e.preventDefault();
      e.stopPropagation();
      if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
      vaultTrash.classList.add('is-trash-over');
    };
    vaultTrash.ondragleave = () => vaultTrash.classList.remove('is-trash-over');
    vaultTrash.ondrop = e => {
      if (!dragSource || (dragSource.kind !== 'slot' && dragSource.kind !== 'vault')) return;
      e.preventDefault();
      e.stopPropagation();
      vaultTrash.classList.remove('is-trash-over');
      const source = dragSource;
      dragSource = null; moving = null;
      run(async () => {
        if (source.kind === 'slot') {
          await update('remove', {path:source.item.path}, null);
          return;
        }
        await send('vault-delete', {name:source.entry.name, house:!!source.entry.file});
        highlighted = null;
        await refreshVault();
      });
    };
    vaultTrash.onclick = () => status('请把要删除的物品拖到这个格子。');

    async function newCopy(w) {
      const folder = w.path.split(/[\\/]/).filter(Boolean).at(-1).replace(/\.(mcworld|zip)$/i,'');
      const name = safe(folder) + '_角色副本' + (w.edition === 'bedrock' ? '.mcworld' : '');
      return send('host-copy-dialog', { name, edition:w.edition, target:w.path });
    }
    function finished(path, description, backup) {
      modal('新副本已生成', el('p', description), el('div',path,'rm-data'));
      if (backup) body.append(el('strong','替换前的目标玩家已备份到「角色包与预设」'),el('div',backup,'rm-data'));
      actions.append(button(page.hidden ? '返回地图' : '返回角色',close));
    }
    function selectNewItem(occupied, onlyHouse = false) {
      const added = container('Inventory').items.find(i=>active(i) && i.slot < 36 && !occupied.has(i.slot) &&
        (!onlyHouse || house(i) || i.id.startsWith('housebridge:h')));
      if (added) { selected = {name:'Inventory',slot:added.slot}; render(); refreshImages(); }
    }
    async function attachHouse(path) {
      const occupied = new Set(container('Inventory').items.filter(active).map(i=>i.slot));
      const result = await send('role-attach-house',{package:path});
      if (result.shelved) {
        await refreshVault(result.shelved);
        const msg = '背包已满，已单独保存到房屋方块栏。';
        $('role-status').textContent = msg; $('role-status').hidden = false;
        return msg;
      }
      role = result; tab = 'bag'; changed.add('inventory'); dirty = true; selected = moving = null;
      selectNewItem(occupied,true);
      if (highlighted) chooseStored(highlighted);
      return '房屋已放进背包草稿。';
    }
    async function storeHouse(path,carry) {
      if (carry) return attachHouse(path);
      const saved = await send('vault-house',{package:path});
      await refreshVault(saved.output);
      return '已保存到房屋方块栏。';
    }
    async function nativeHouse(path) {
      const params = { package:path, target:context.w.path, player:context.player.id };
      const plan = await send('house-plan-import',params);
      modal('导入原生结构', ...plan.conflicts.map(t => el('p',t,'rm-alert')), ...itemChanges(plan), ...plan.warnings.map(note));
      actions.append(button('返回',close));
      if (plan.canApply) actions.append(button('生成房屋副本',async () => {
        const out = await newCopy(context.w);
        if (!out) return;
        status('正在生成副本…');
        const r = await send('house-import',{...params,output:out.path}); finished(r.output,r.deployment);
      },true));
    }
    async function mapTools(kind) {
      if (kind === 'open') {
        const file = await send('host-open-house');
        if (!file) return;
        if (canCarry()) return attachHouse(file.path);
        return nativeHouse(file.path);
      }
      if (kind === 'selector') {
        tab = 'bag'; await update('role-selector',{},null);
        return '选区工具已在背包草稿中。';
      }
      const result = await send('house-selections', {world:context.w.path});
      modal('游戏内选区');
      if (!result.selections.length) body.append(note('没有保存的选区。请在游戏内保存选区后退出世界。'));
      for (const s of result.selections) {
        const size = s.size ? [s.size.x,s.size.y,s.size.z].join(' × ') + ' 格' : '';
        const b = choice(s.id, s.error || size, async () => {
          const file = await send('host-save-dialog', {name:safe(s.id)+'.mchouse'});
          if (!file) return;
          const name = file.path.split(/[\\/]/).at(-1).replace(/\.mchouse$/i,'');
          await send('house-export-selection',{world:context.w.path,selection:s.id,name,output:file.path});
          await storeHouse(file.path,false);
          status('已存入房屋方块栏，另存于 '+file.path);
        });
        b.disabled=!!s.error; body.append(b);
      }
      actions.append(button('返回地图',close));
    }
    function chooseTarget() {
      modal('选择目标存档');
      const worlds = [...ui.worlds].sort((a,b) => Number(b.edition === src().edition) - Number(a.edition === src().edition));
      for (const w of worlds) body.append(choice(packOf(w) + ' · ' + w.name, w.path, () => choosePlayer(w)));
      actions.append(button('手动打开存档', () => browse(choosePlayer)));
    }
    async function choosePlayer(w) {
      modal('选择目标玩家', note('正在读取目标存档…'));
      actions.append(button('返回', chooseTarget));
      const r = await send('inspect', {world:w.path});
      w = { ...w, ...r.world };
      body.replaceChildren(el('p', packOf(w) + ' · ' + w.name + '　' + version(w)), note(w.path));
      if (!r.players.length) body.append(note('没有找到目标玩家。请先在游戏里进入一次这个世界。'));
      for (const p of r.players) body.append(choice(playerLabel(p), local(p.id) ? p.uuid || p.id : p.location, () => selectGroups(w,p)));
    }
    function selectGroups(w,p,previous) {
      const converting = !sameVersion(src(), w);
      const heading = el('p', origin() + '　→　' + packOf(w) + ' · ' + w.name);
      modal('选择迁移内容', heading, note('目标玩家　' + playerLabel(p) + '　' + version(w)));
      const mode = el('select');
      mode.append(new Option('替换所选分组','replace'), new Option('只补入背包空槽','merge'));
      mode.value = previous?.mode || 'replace';
      const fields = el('div',null,'rm-checks');
      const boxes = {};
      const has = {
        inventory: !!container('Inventory'), equipment: !!container(isBedrock() ? 'Armor' : 'Inventory'), enderChest: !!container(ender()),
        experience: role.experience != null, vitals: role.status.health != null && role.status.food != null,
        effects: role.status.supportsEffects && (role.status.effects.length > 0 || editedEffects.size > 0),
        curios: role.containers.some(c => c.adapter.startsWith('curios')), trinkets: role.containers.some(c => c.adapter.startsWith('trinkets'))
      };
      for (const [key,label] of Object.entries(groups)) {
        if (!has[key] || (converting && !portableGroups.has(key))) continue;
        const on = previous ? previous.sections.includes(key) : key === 'inventory' || (!converting && (key === 'equipment' || changed.has(key)));
        const {box,wrap} = check(label,on); fields.append(wrap); boxes[key] = box;
      }
      const explanation = note('');
      const modes = () => {
        const merge = mode.value === 'merge';
        for (const [key,box] of Object.entries(boxes)) {
          if (merge) { if (!box.disabled) box.dataset.saved = String(box.checked); box.checked = key === 'inventory'; }
          else if (box.disabled) box.checked = box.dataset.saved === 'true';
          box.disabled = merge;
        }
        explanation.textContent = merge ? '把背包物品放进目标空槽。目标物品与装备保留，槽位不足时停止。' :
          '仅替换勾选分组。目标玩家的身份、位置和其他玩家的数据保持不变。';
      };
      mode.onchange = modes; modes();
      body.append(field('导入方式',mode), fields, explanation);
      if (converting) {
        body.append(note('跨版本迁移可选背包与快捷栏、装备与副手、末影箱。' + conversionHint));
      } else {
        const carried = new Set(role.containers.flatMap(c => c.items.filter(i => active(i) && i.contents).map(i => groups[sectionFor(c.name,i.slot)])));
        if (carried.size) body.append(note('背包内容和地图随所在分组迁移。请勾选需要带走的分组（' + [...carried].join('、') + '）。'));
        if (role.manifest.houses?.length) body.append(note('草稿携带 ' + role.manifest.houses.length + ' 座房屋。请一并勾选胶囊所在的分组。'));
        if (has.effects) body.append(note('只调整草稿内列出的负面效果与本次明确移除的效果，其他状态保留。'));
      }
      actions.append(button('返回', () => choosePlayer(w)), button('检查兼容性和差异', async () => {
        const sections = Object.keys(boxes).filter(k => boxes[k].checked);
        if (!sections.length) { status('请勾选至少一项。',true); return; }
        const options = {mode:mode.value,sections,backupTarget:mode.value === 'replace' && (previous?.mode === 'replace' ? previous.backupTarget : true)};
        if (sections.includes('effects')) options.effects = [...new Set([...role.status.effects.map(e => e.id), ...editedEffects])];
        await preview(w,p,options);
      },true));
    }

    function itemChanges(plan) {
      const transfers = plan.changes.filter(c => /^(backpack|map)\//.test(c.path));
      return transfers.map(c => el('p', c.before ? c.before + ' → ' + c.after + '，保留目标原件' : '随包带入　' + c.after));
    }
    async function preview(w,p,options) {
      status('正在核对目标玩家和物品…');
      const request = {target:w.path, player:p.id, options};
      const plan = await send('role-plan',request);
      const checks = plan.checks || [];
      const missing = checks.filter(c => c.status === 'unregistered');
      const candidates = role.containers.filter(c => c.name !== 'Mainhand').flatMap(c => c.items.filter(active)
        .filter(i => options.sections.includes(sectionFor(c.name,i.slot))).map(i => ({c,i})));
      const absent = new Set(missing.filter(c => c.kind === 'item').map(c => c.id));
      const batch = candidates.filter(({c,i}) => !i.contents?.problems.length && !house(i)?.Expanded &&
        (plan.incompatibleAccessories?.includes(c.name) || absent.has(i.id) || i.contents?.ids.some(id => absent.has(id))));
      const refresh = async () => { render(); await refreshVault(); await preview(w,p,{...options,allowUnregistered:false}); };
      const stash = async entries => {
        let stored = 0;
        try {
          // Java inventories are sparse lists. Remove higher indices first so earlier paths keep pointing at the same item.
          for (const {c,i} of entries.slice().sort((a,b) => b.i.index - a.i.index)) {
            if (entries.length > 1) status('正在暂存 ' + (stored + 1) + ' / ' + entries.length);
            role = await send('vault-store',{path:i.path});
            dirty = true; selected = null; changed.add(sectionFor(c.name,i.slot)); stored++;
          }
        } catch (error) {
          if (stored) await refresh();
          throw new Error((stored ? '已有 ' + stored + ' 组存入仓库，其余仍在草稿。' : '') + error.message);
        }
        await refresh();
      };
      modal('迁移预览', el('p',packOf(w) + ' · ' + w.name + '　/　' + version(w)), note('目标玩家　' + playerLabel(p)),
        note((options.mode === 'merge' ? '补入空槽' : '替换') + '　' + options.sections.map(k => groups[k]).join('、')));
      if (options.mode === 'replace') {
        const {box,wrap} = check('备份目标玩家到角色包',options.backupTarget);
        box.id = 'backup-target';
        box.onchange = () => run(async () => {
          const next = {...options,backupTarget:box.checked};
          box.disabled = true;
          try { await preview(w,p,next); }
          finally { box.checked = options.backupTarget; box.disabled = false; }
          $('backup-target').focus();
        });
        body.append(wrap,note(options.backupTarget ? '保存替换前的完整角色。可从「角色包与预设」打开备份。' : '不另存角色包。原世界仍保留。'));
      }
      if (!sameVersion(src(), w)) body.append(note(conversionHint));
      body.append(...plan.conflicts.map(t => el('p',t,'rm-alert')));
      if (batch.length > 1) body.append(button('批量暂存 ' + batch.length + ' 组',() => {
        modal('确认暂存清单',note('以下物品的饰品栏不匹配，或含目标未登记的物品。背包和胶囊会连同内含物品整件暂存。只从草稿移出，原存档不变。'));
        for (const {c,i} of batch) {
          const where = c.adapter === 'vanilla' ? groups[sectionFor(c.name,i.slot)] : accessoryLabel(c);
          const line = row(el('span',title(i) + ' ×' + (i.count ?? 1)),el('small',where));
          line.classList.add('rm-line'); line.title = i.id;
          body.append(line);
        }
        actions.append(button('返回预览',() => preview(w,p,options)),button('确认暂存 ' + batch.length + ' 组',() => stash(batch),true));
      }));
      for (const area of plan.incompatibleAccessories || []) {
        const source = container(area);
        if (!source) continue;
        for (const item of source.items.filter(active)) {
          const line = row(el('span',accessoryLabel(source) + '　' + title(item)));
          line.classList.add('rm-line');
          if (options.sections.includes('inventory')) line.append(button('移到背包',async () => {
            role = await send('role-edit',{op:'move',path:item.path});
            dirty = true; selected = null; changed.add(sectionFor(area,item.slot)); changed.add('inventory');
            await refresh();
          }));
          if (!item.contents?.problems.length) line.append(button('暂存',() => stash([{c:source,i:item}])));
          body.append(line);
        }
      }
      if (plan.incompatibleAccessories?.length && !options.sections.includes('inventory'))
        body.append(note('要把不匹配的饰品放入背包，请先在“调整分组”里勾选背包与快捷栏。'));
      const skipped = new Set(role.containers.flatMap(c => c.items.filter(i => active(i) && i.contents)
        .map(i => sectionFor(c.name,i.slot)).filter(group => !options.sections.includes(group)).map(group => groups[group])));
      if (skipped.size) body.append(note([...skipped].join('、') + '未勾选，其中的背包和地图不会带入。'));
      body.append(...itemChanges(plan));
      const state = [];
      if (options.sections.includes('vitals')) state.push('生命 ' + role.status.health, '饥饿值 ' + role.status.food);
      for (const id of options.effects || []) {
        const effect = role.status.effects.find(e => e.id === id);
        state.push(effect ? effectLabel(effect) : '移除' + effects[id]);
      }
      if (state.length) body.append(el('p', '开局状态　' + state.join('　·　')));
      if (checks.length) {
        const type = {item:'物品',block:'方块',entity_type:'实体'};
        const evidence = {registered:'目标已登记',unregistered:'目标未登记',unknown:'无法确认'};
        const list = el('details');
        list.open = missing.length > 0;
        const offered = new Set();
        list.append(el('summary', '模组内容 ' + checks.length + ' 种 · 未登记 ' + missing.length + ' · 无记录可核对 ' + checks.filter(c => c.status === 'unknown').length));
        for (const c of [...checks].sort((a,b) => Number(b.status === 'unregistered') - Number(a.status === 'unregistered'))) {
          const r = row(el('span', (type[c.kind] || c.kind) + '　' + c.id), el('small',evidence[c.status]));
          r.classList.add('rm-line');
          if (c.kind === 'item' && c.status !== 'registered') {
            const found = candidates.find(({i}) => i.id === c.id) || candidates.find(({i}) => i.contents?.ids.includes(c.id));
            if (found && found.i.id !== c.id) r.firstChild.append(el('small','　位于' + title(found.i)));
            if (found && !offered.has(found) && !found.i.contents?.problems.length && !plan.incompatibleAccessories?.includes(found.c.name)) {
              offered.add(found);
              const label = isPack(found.i) ? '暂存整个背包' : house(found.i) ? '暂存房屋胶囊' : '暂存';
              r.append(button(label,() => stash([found])));
            }
          }
          list.append(r);
        }
        body.append(list);
      }
      for (const c of plan.changes.filter(c => c.path.startsWith('house/'))) body.append(el('p','随角色迁移房屋　' + c.after));
      if (plan.slots?.length) {
        const changedSlots = el('details');
        const lost = plan.slots.filter(c => c.before && !c.after).length;
        changedSlots.open = plan.slots.length <= 5 || lost > 0;
        changedSlots.append(el('summary', '物品栏有 ' + plan.slots.length + ' 格变化' + (lost ? '，其中 ' + lost + ' 格将清空' : '')));
        const show = item => item ? (pictures[item.id]?.name || item.id) + ' ×' + item.count : '空';
        for (const {container, slot, before, after} of plan.slots) {
          const accessory = role.containers.find(c => c.adapter !== 'vanilla' && c.name === container);
          const name = accessory ? accessoryLabel(accessory) + ' ' + (slot + 1) :
            container === 'Armor' ? ['头盔','胸甲','护腿','靴子'][slot] : container === 'Offhand' ? '副手' :
            container.startsWith('Ender') ? '末影箱 ' + (slot + 1) : slot < 9 ? '快捷栏 ' + (slot + 1) :
            slot < 36 ? '背包 ' + (slot - 8) : slot === 150 ? '副手' : ['靴子','护腿','胸甲','头盔'][slot - 100];
          const extra = before && after && before.id === after.id && before.count === after.count;
          const r = el('div',null,'rm-slot-diff');
          r.append(el('span',name || container + ' ' + (slot + 1)), el('span',show(before) + (extra ? '　物品数据变化' : ' → ' + show(after))));
          r.title = [before?.id,after?.id].filter(Boolean).join(' → ');
          changedSlots.append(r);
        }
        body.append(changedSlots);
      }
      const info = el('details'); info.append(el('summary','查看 ' + plan.changes.length + ' 项原始数据变化'));
      for (const c of plan.changes) {
        const line = el('details'); line.append(el('summary',c.path),el('pre','原值　' + (c.before ?? '空') + '\n新值　' + (c.after ?? '空'),'rm-data')); info.append(line);
      }
      body.append(info, ...plan.warnings.map(note));
      if (missing.length) {
        const {box,wrap} = check('我已确认目标补装了对应模组，仍要带入未登记的内容',!!options.allowUnregistered);
        box.onchange = () => run(() => preview(w,p,{...options,allowUnregistered:box.checked}));
        body.append(wrap);
      }
      actions.append(button('调整分组',() => selectGroups(w,p,options)));
      const copy = button('生成新副本',async () => {
        const file = await newCopy(w); if (!file) return;
        status(options.backupTarget ? '正在备份目标玩家并生成副本，请勿关闭窗口…' : '正在复制世界并核对玩家数据，请勿关闭窗口…');
        copy.disabled = true;
        try {
          const result = await send('role-import', {...request,output:file.path});
          finished(result.output,'只修改了新副本。请在游戏内检查背包和相关模组物品，再使用此副本。',result.backup);
        } finally { copy.disabled = false; }
      },true);
      copy.disabled = !plan.canApply; actions.append(copy);
    }

    $('leave-role').onclick = () => run(() => confirmLeave(async () => {
      const returnToGallery = !context;
      await send('role-close'); generation++; portraitRequest++; role = null; context = null; appearance = null; dirty = false;
      content.replaceChildren(); detail.replaceChildren();
      if (returnToGallery) await gallery.open(); else exit();
    }));
    $('save-role').onclick = () => run(async () => {
      const file = await send('host-save-role', { name:safe(origin()) + '.mcplayer' });
      if (!file) return;
      const r = await send('role-save',{output:file.path}); dirty = false;
      gallery.remember(r.output,role.manifest);
      status('已导出 ' + r.output.split(/[\\/]/).at(-1));
    });
    $('presets').onclick = () => run(() => gallery.open(currentDraft()));
    $('role-version').onclick = () => run(switchVersion);
    $('houses').onclick = () => run(async () => {
      if (context) return openOverview(context.w, context.info, context.player);
      const file = await send('host-open-house');
      if (file) status(await storeHouse(file.path, canCarry()));
    });
    $('choose-target').onclick = () => run(chooseTarget);
    return { open, mapTools, storeHouse };
  }
  return { create, playerLabel };
})();
