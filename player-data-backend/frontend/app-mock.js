// Browser-only stand-in for the desktop host (loaded by app.js when the URL has ?mock=1).
// Sample terrain data is supplied in test-results/terrain.
window.AppMock = async request => {
  const delay = ms => new Promise(r => setTimeout(r, ms));
  await delay(150);
  switch (request.command) {
    case 'discover':
      return { ok: true, result: [
        { path: 'F:/mock/.minecraft/versions/Example/saves/新的世界', edition: 'java', name: '新的世界' },
        { path: 'F:/mock/example-multiplayer/saves/新的世界', edition: 'java', name: '新的世界' },
        { path: 'F:/mock/locked/saves/正在玩的世界', edition: 'java', name: '正在玩的世界' },
        { path: 'F:/mock/minecraftWorlds/abc=', edition: 'bedrock', name: '冒险！' },
      ] };
    case 'inspect':
      if (request.world.includes('locked')) return { ok: false, error: { code: 'world_in_use', message: '存档正在使用中，请退出该世界或关闭服务器后重试。' } };
      if (request.world.includes('example-multiplayer')) return { ok: true, result: { world: { name: '新的世界', edition: 'java' }, players: [{ id: 'local' }, { id: 'ffffffff-ffff-4fff-bfff-ffffffffffff' }] } };
      return { ok: true, result: { world: { name: '新的世界', edition: 'java' }, players: [{ id: request.world.includes('abc=') ? '~local_player' : 'local' }] } };
    case 'house-blocks':
      return fetch('/test-results/terrain/example.json', { cache: 'no-store' }).then(r => r.json());
    case 'world-map':
      return fetch('/test-results/terrain/example-map.json', { cache: 'no-store' }).then(r => r.json());
    case 'host-save-dialog':
      return { ok: true, result: { path: 'F:/mock/导出/' + request.name } };
    case 'house-export':
      await delay(400);
      return { ok: true, result: { output: request.output } };
    default:
      return { ok: false, error: { code: 'unknown_command', message: '模拟宿主不认识：' + request.command } };
  }
};
