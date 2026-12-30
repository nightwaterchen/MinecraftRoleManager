// Player packages, pre-import backups and presets share one stage. Only entering a player replaces the draft.
const RoleGallery = (() => {
  'use strict';
  const $ = id => document.getElementById('gallery-' + id);
  const key = path => path.replaceAll('\\','/').toLowerCase();
  const dates = new Intl.DateTimeFormat('zh-CN', {year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit'});
  function create({send,run,show,back,enter,save,createRole,version,local}) {
    const root = document.getElementById('gallery'), figures = $('people'), follow = RolePortrait.follow(root);
    const visible = new Map(), external = new Map();
    let entries = [], index = 0, selected;
    const name = entry => {
      if (entry.kind !== '替换前备份' || !entry.manifest) return entry.name;
      const m = entry.manifest, owner = local(m.playerId) ? m.resourcePackFolder : '玩家 ' + m.playerId.slice(0,8);
      return [owner,m.source.name].filter(Boolean).join(' · ');
    };
    function remember(path, manifest) {
      const id = key(path);
      external.set(id,{name:path.split(/[\\/]/).at(-1).replace(/\.mcplayer$/i,''),kind:'角色包',path,manifest,modified:new Date()});
      selected = id;
    }
    function close() {
      follow.clear(); visible.clear(); figures.replaceChildren();
      entries = [];
    }
    function choose(entry) {
      if (entry.draft) { close(); back(); return; }
      selected = key(entry.path);
      return enter(entry.kind === '开局预设' ? {preset:entry.name} : {package:entry.path});
    }
    async function portrait(entry, node) {
      const label = node.querySelector('span'), canvas = node.querySelector('canvas');
      try {
        const data = entry.appearance || await RolePortrait.decode(await (entry.draft ?
          send('role-appearance') : send('package-appearance',{package:entry.path})));
        if (!node.isConnected) return;
        if (!data.images.skin) { label.textContent = name(entry) + ' · 未找到本机皮肤'; return; }
        const model = RolePortrait.draw(canvas,data);
        label.hidden = true; canvas.hidden = false; follow.add(canvas,model);
        node.title += data.custom ? ' · 本机缓存皮肤' : ' · 默认皮肤';
      } catch (e) {
        label.textContent = name(entry) + ' · 无法预览';
        node.title = e.message;
      } finally { node.removeAttribute('aria-busy'); }
    }
    function draw() {
      $('status').hidden = true;
      const n = entries.length, current = entries[index];
      root.classList.toggle('empty',!n);
      $('prev').hidden = $('next').hidden = n < 2;
      $('position').textContent = n ? (index + 1) + ' / ' + n : '';
      $('save').hidden = !current?.draft;
      $('bag').hidden = !n || !!current.draft;
      $('bag').disabled = !!current?.error;
      $('name').textContent = n ? name(current) : '还没有角色包或预设';
      $('name').title = current?.path || '';
      const m = current?.manifest;
      $('source').textContent = n ? current.error || [current.kind,version(m.source),
        current.draft ? '点击人物继续编辑' : dates.format(new Date(current.modified))].join('  ·  ')
        : '可打开 .mcplayer 文件，或从存档导出角色。';
      $('source').title = m ? [m.source.name,m.playerId,current.path].filter(Boolean).join(' · ') : '';
      const positions = new Map();
      for (const delta of [0,1,-1,2,-2]) {
        if (positions.size >= n) break;
        positions.set(entries[(index+n+delta)%n],delta);
      }
      for (const [entry,node] of visible) if (!positions.has(entry)) {
        follow.remove(node.querySelector('canvas')); node.remove(); visible.delete(entry);
      }
      for (const [entry,pos] of positions) {
        let node = visible.get(entry);
        if (!node) {
          node = document.createElement('button'); node.className = 'figure';
          node.setAttribute('aria-label', (entry.draft ? '继续编辑 ' : '查看背包 ') + name(entry));
          node.title = [name(entry),entry.kind,entry.path].filter(Boolean).join(' · ');
          node.onclick = () => run(() => choose(entry));
          const canvas = document.createElement('canvas'), fallback = document.createElement('span');
          canvas.width = 384; canvas.height = 555; canvas.hidden = true;
          fallback.textContent = entry.error ? entry.name + ' · 文件损坏' : '正在读取…';
          node.append(canvas,fallback); figures.append(node); visible.set(entry,node);
          if (entry.error) node.disabled = true;
          else { node.setAttribute('aria-busy','true'); portrait(entry,node); }
        }
        // A wrapped character enters at the far edge instead of crossing in front of the selection.
        if (Math.abs(Number(node.dataset.pos)-pos)>1) {
          node.style.transition = 'none';
          requestAnimationFrame(() => requestAnimationFrame(() => node.style.removeProperty('transition')));
        }
        node.dataset.pos = String(pos);
        node.setAttribute('aria-current',String(!pos));
      }
    }
    async function open(draft, focus) {
      const list = await send('library-list',{scope:'roles'});
      close();
      const rows = new Map(external);
      for (const [kind,items] of [['角色包',list.packages],['替换前备份',list.backups],['开局预设',list.presets]]) {
        for (const item of items) rows.set(key(item.path),{...item,kind});
      }
      entries = [...rows.values()].sort((a,b) => new Date(b.modified)-new Date(a.modified));
      if (draft) {
        entries.unshift({...draft,draft:true,kind:'当前草稿'});
        $('input').value = draft.preset ? draft.preset + ' 副本' : '';
      }
      const id = focus ? key(focus) : draft ? null : selected;
      index = Math.max(0,entries.findIndex(e => e.path && key(e.path) === id));
      show(); draw(); $('back').focus();
    }
    function step(by) {
      if (entries.length < 2) return;
      index = (index + entries.length + by) % entries.length;
      if (entries[index].path) selected = key(entries[index].path);
      draw();
    }
    $('back').onclick = () => run(() => { close(); back(); });
    $('file').onclick = () => run(async () => {
      const file = await send('host-open-role');
      if (file) return enter({package:file.path});
    });
    $('new').onclick = () => run(() => createRole());
    $('bag').onclick = () => run(() => choose(entries[index]));
    $('prev').onclick = () => run(() => step(-1));
    $('next').onclick = () => run(() => step(1));
    $('save').onsubmit = event => { event.preventDefault(); run(() => save($('input').value.trim())); };
    root.addEventListener('keydown',e => {
      if (e.key === 'Escape') { $('back').click(); return; }
      if (e.target === $('input') || e.altKey || e.ctrlKey || e.metaKey) return;
      if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
        e.preventDefault(); run(() => step(e.key === 'ArrowLeft' ? -1 : 1));
      }
    });
    return {open,close,remember};
  }
  return {create};
})();
