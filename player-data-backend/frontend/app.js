// Desktop shell: world picker → character → map and blueprint. Talks to the WebView2 host with {id, request};
// replies have the --stdio shape {id, ok, result | error}. Add ?mock=1 to preview in a plain browser.
(() => {
  'use strict';

  // ---------- host bridge ----------
  const host = window.chrome && window.chrome.webview;
  const pending = new Map();
  let nextId = 1;
  if (host) host.addEventListener('message', e => {
    const reply = e.data, resolve = reply && pending.get(reply.id);
    if (resolve) { pending.delete(reply.id); resolve(reply); }
  });
  function call(request) {
    if (window.AppMock) return window.AppMock(request);
    if (!host) return Promise.resolve({ ok: false, error: { code: 'no_host', message: '请在桌面程序中打开（浏览器预览请加 ?mock=1）' } });
    return new Promise(resolve => { const id = nextId++; pending.set(id, resolve); host.postMessage({ id, request }); });
  }
  const errorText = e => (e && e.message) || '操作失败';

  // ---------- pixel text and glyphs (same 12px-font-at-2x look as terrain.js) ----------
  const FONT = '12px SimSun, "宋体", NSimSun, "Microsoft YaHei", monospace';
  function pixelText(str, rgb, scale = 2) {
    const m = document.createElement('canvas').getContext('2d'); m.font = FONT;
    const w = Math.max(1, Math.ceil(m.measureText(str).width) + 2);
    const c = document.createElement('canvas'); c.width = w; c.height = 14;
    const g = c.getContext('2d', { willReadFrequently: true });
    g.font = FONT; g.textBaseline = 'top'; g.fillStyle = '#fff'; g.fillText(str, 1, 0);
    const img = g.getImageData(0, 0, w, 14), p = img.data;
    for (let o = 0; o < p.length; o += 4) { const on = p[o + 3] >= 110; p[o] = rgb[0]; p[o + 1] = rgb[1]; p[o + 2] = rgb[2]; p[o + 3] = on ? 255 : 0; }
    g.putImageData(img, 0, 0);
    c.style.width = w * scale + 'px'; c.style.height = 14 * scale + 'px';
    c.setAttribute('aria-hidden', 'true');
    return c;
  }
  function glyph(rows, rgb, scale = 3) {
    const h = rows.length, w = rows[0].length, c = document.createElement('canvas'); c.width = w; c.height = h;
    const g = c.getContext('2d'); g.fillStyle = `rgb(${rgb})`;
    rows.forEach((row, y) => [...row].forEach((ch, x) => { if (ch === '#') g.fillRect(x, y, 1, 1); }));
    c.style.width = w * scale + 'px'; c.style.height = h * scale + 'px'; c.setAttribute('aria-hidden', 'true');
    return c;
  }
  const GLYPHS = {
    java: ['..####', '....#.', '....#.', '#...#.', '#...#.', '.###..'],
    bedrock: ['####.', '#...#', '####.', '#...#', '#...#', '####.'],
    refresh: ['..####..', '.#....#.', '#......#', '#....###', '#.......', '.#....#.', '..####..'],
    back: ['...#....', '..#.....', '.#######', '#.......', '.#######', '..#.....', '...#....'],
    plus: ['...#...', '...#...', '...#...', '#######', '...#...', '...#...', '...#...'],
    minus: ['.......', '.......', '.......', '#######', '.......', '.......', '.......'],
    target: ['...#...', '..###..', '.#.#.#.', '#######', '.#.#.#.', '..###..', '...#...'],
    check: ['.......#', '......##', '#....##.', '##..##..', '.####...', '..##....'],
  };
  const set = (el, ...nodes) => { el.replaceChildren(...nodes); return el; };

  // ---------- picker ----------
  const picker = document.getElementById('picker');
  const list = picker.querySelector('.mc-list'), message = picker.querySelector('.mc-message'), status = picker.querySelector('.mc-status');
  const titleText = picker.querySelector('.mc-title-text'), titleSub = picker.querySelector('.mc-title-sub');
  const backBtn = picker.querySelector('.mc-back'), refreshBtn = picker.querySelector('.mc-refresh');
  set(backBtn, glyph(GLYPHS.back, [226, 226, 226])); set(refreshBtn, glyph(GLYPHS.refresh, [226, 226, 226]));
  const ui = { worlds: [], world: null, busy: false };

  function setTitle(main, sub) {
    set(titleText, pixelText(main, [64, 64, 64]));
    set(titleSub, sub ? pixelText(sub, [96, 96, 96]) : document.createTextNode(''));
  }
  function setMessage(text) { set(message, text ? pixelText(text, [240, 244, 255]) : document.createTextNode('')); }
  function setStatus(text) { status.title = text; set(status, pixelText(text, [240, 240, 240])); }

  // Label a world by its modpack folder: …/versions/<pack>/saves/<world> or …/<pack>/saves/<world>.
  function packOf(w) {
    if (w.edition === 'bedrock') return '基岩版';
    const parts = String(w.path).split(/[\\/]+/);
    const s = parts.lastIndexOf('saves');
    if (s >= 2 && parts[s - 2] === 'versions') return parts[s - 1];
    if (s >= 1) return parts[s - 1] === '.minecraft' ? '官方启动器' : parts[s - 1];
    return parts.length >= 2 ? parts[parts.length - 2] : '';
  }
  function row(label, side, chip, onPick) {
    const li = document.createElement('li');
    li.className = 'mc-row'; li.tabIndex = 0; li.setAttribute('role', 'option'); li.setAttribute('aria-label', label);
    const chipEl = document.createElement('span'); chipEl.className = 'mc-chip'; if (chip) chipEl.append(glyph(GLYPHS[chip], [226, 226, 226]));
    const labelEl = document.createElement('span'); labelEl.className = 'mc-label'; labelEl.append(pixelText(label, [240, 240, 240]));
    const sideEl = document.createElement('span'); sideEl.className = 'mc-side'; if (side) sideEl.append(pixelText(side, [52, 52, 52]));
    li.title = label;
    li.append(chipEl, labelEl, sideEl);
    li.addEventListener('click', () => onPick(li));
    li.addEventListener('keydown', e => { if (e.target === li && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); onPick(li); } });
    return li;
  }

  async function showWorlds() {
    ui.world = null; ui.busy = true;
    setTitle('选择存档'); backBtn.hidden = true; list.replaceChildren(); setMessage('正在查找存档…'); setStatus('查找中');
    const r = await call({ command: 'discover' });
    ui.busy = false;
    if (!r.ok) { setMessage(errorText(r.error)); setStatus('查找失败'); return; }
    ui.worlds = [...r.result].sort((a, b) => (a.edition === b.edition ? 0 : a.edition === 'java' ? -1 : 1));
    if (!ui.worlds.length) { setMessage('没有找到存档'); setStatus('共 0 个存档'); return; }
    setMessage('');
    list.replaceChildren(...ui.worlds.map(w => {
      const folder = w.path.split(/[\\/]/).at(-1);
      const duplicate = folder !== w.name && ui.worlds.some(other => other !== w && other.name === w.name && packOf(other) === packOf(w));
      const entry = row(`${packOf(w)} · ${w.name}` + (duplicate ? '（' + folder + '）' : ''), w.edition === 'java' ? 'Java' : '基岩', w.edition, li => pickWorld(w, li));
      entry.title = w.path;
      return entry;
    }));
    setStatus(`共 ${ui.worlds.length} 个存档`);
  }

  async function pickWorld(w, li) {
    if (ui.busy) return;
    ui.busy = true; li?.setAttribute('aria-busy', 'true'); setStatus('正在读取存档…');
    const r = await call({ command: 'inspect', world: w.path });
    ui.busy = false; li?.removeAttribute('aria-busy');
    if (!r.ok) { setStatus(errorText(r.error)); return; }
    const players = r.result.players || [];
    if (!players.length) { setStatus('这个存档里没有玩家数据'); return; }
    w = { ...w, ...r.result.world };
    const index = ui.worlds.findIndex(old => old.path === w.path);
    if (index < 0) ui.worlds.unshift(w);
    else ui.worlds[index] = w;
    const open = player => window.AppMock ? openOverview(w, r.result.world, player) : roles.open(w, r.result.world, player);
    if (players.length === 1) return open(players[0]);
    ui.world = w;
    setTitle('选择玩家', `${packOf(w)} · ${w.name}`); backBtn.hidden = false;
    list.replaceChildren(...players.map(p => row(RoleManager.playerLabel(p), '', null, () => open(p))));
    setStatus(`共 ${players.length} 名玩家`);
  }
  const role = document.getElementById('role');
  const gallery = document.getElementById('gallery');
  const overview = document.getElementById('overview');
  const show = el => {
    const wasMap = !overview.hidden, wasRole = !role.hidden, isMap = el === overview;
    for (const s of [picker, gallery, role, overview]) s.hidden = s !== el;
    if ((wasMap !== isMap || wasRole !== !role.hidden) && host)
      call({ command:'host-map-window', open:isMap, role:el === role });
    fitStage();
  };
  const roles = RoleManager.create({ ui, call, setStatus, packOf, pickWorld, openOverview, showRole: () => show(role), showGallery: () => show(gallery),
    exit: () => { show(picker); if (ui.world) setStatus('选择玩家'); else showWorlds(); } });
  const map = HouseMap.create({ call, packOf,
    back: () => show(window.AppMock ? picker : role),
    tools: kind => roles.mapTools(kind),
    store: (path, carry) => roles.storeHouse(path,carry)
  });
  function openOverview(w, info, player) {
    show(overview);
    return map.open({ w, info, player });
  }

  backBtn.addEventListener('click', () => { if (!ui.busy) { ui.world = null; showWorlds(); } });
  refreshBtn.addEventListener('click', () => { if (!ui.busy) showWorlds(); });

  // Reduce the number of vault columns before shrinking the original inventory.
  const stage = document.querySelector('.tv-stage');
  const fitStage = () => {
    if (!innerWidth || !innerHeight) return;
    const zoom = Math.min(1, innerWidth / (role.hidden ? 874 : 1120), innerHeight / 748);
    stage.style.zoom = String(zoom);
    role.style.width = Math.min(1206, Math.floor(innerWidth/zoom - 64)) + 'px';
    overview.style.width = Math.floor(innerWidth/zoom - 64) + 'px';
    overview.style.height = Math.floor(innerHeight/zoom - 40) + 'px';
    if (!overview.hidden) map.resize();
  };
  addEventListener('resize', fitStage);
  fitStage();

  function start() { showWorlds(); }
  if (new URLSearchParams(location.search).get('mock') === '1') {
    const s = document.createElement('script'); s.src = 'app-mock.js'; s.onload = start; document.head.append(s);
  } else start();
})();
