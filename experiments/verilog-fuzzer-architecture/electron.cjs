const path = require('node:path');
const fs = require('node:fs');
const { app, BrowserWindow, ipcMain } = require('electron');
const { bootstrap, root } = require('./bootstrap.cjs');
const launch = performance.now();
let window;
const profile = path.join(root, 'build-fable/fuzzer-architecture/electron-profile');
fs.mkdirSync(profile, { recursive: true });
app.setPath('userData', profile);
ipcMain.on('issie:bootstrap', event => { event.returnValue = bootstrap(); });

function finish(code) {
  clearTimeout(timeout);
  app.exit(code);
}

const timeout = setTimeout(() => {
  console.error('Timed out waiting for the renderer result');
  finish(1);
}, 30_000);

app.whenReady().then(async () => {
  console.log(`ELECTRON_READY_MS=${(performance.now() - launch).toFixed(3)}`);
  window = new BrowserWindow({
    show: false,
    webPreferences: {
      nodeIntegration: false, contextIsolation: true, sandbox: true,
      preload: path.join(root, 'src/Preload/preload.js'),
    },
  });
  window.webContents.on('console-message', (event, _level, legacyMessage) => {
    const message = event.message ?? legacyMessage;
    console.log(message);
    const result = /^RESULT passed=(\d+) total=(\d+)/.exec(message);
    if (result) finish(result[1] === result[2] ? 0 : 1);
  });
  window.webContents.on('render-process-gone', (_event, details) => {
    console.error(details);
    finish(1);
  });
  await window.loadFile(path.join(__dirname, 'renderer.html'));
}).catch(error => {
  console.error(error);
  finish(1);
});
