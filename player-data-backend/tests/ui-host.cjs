// Run with a completed PlayerData.Tests fixture directory. Only OS dialogs and the list of worlds are stubbed.
// All player reads, edits, previews and writes use the real --stdio backend.
const { spawn } = require('node:child_process');
const { createInterface } = require('node:readline');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const fs = require('node:fs');
const { MC_BIN, MC_UI_OUT, MC_PAGE } = process.env;
const output = path.resolve(MC_UI_OUT);
fs.mkdirSync(output, {recursive:true});
const client = spawn(MC_BIN, ['--stdio'], {windowsHide:true,env:{...process.env,MC_PLAYER_LIBRARY:path.join(output,'library')}});
const waiting = new Map();
let n = 0;
createInterface({input:client.stdout}).on('line', s => {
  const reply = JSON.parse(s);
  waiting.get(reply.id)(reply);
  waiting.delete(reply.id);
});
client.stderr.pipe(process.stderr);
function send(request) {
  return new Promise(resolve => {
    waiting.set(++n,resolve);
    client.stdin.write(JSON.stringify({ ...request,id:n })+'\n');
  });
}
async function connect(page,bridge) {
  await page.exposeFunction('hostCall',req => req.command === 'host-map-window' ? {ok:true,result:null} : bridge(req));
  await page.addInitScript(() => {
    let cb;
    window.chrome = window.chrome || {};
    window.chrome.webview = { addEventListener: (_,f) => { cb=f; },
      postMessage: async ({id,request}) => cb({data:{ ...await window.hostCall(request), id }}) };
  });
  await page.goto(pathToFileURL(MC_PAGE || path.resolve(__dirname,'../frontend/app.html')).href);
}
module.exports = { send, output, connect, stop:()=>client.stdin.end() };
