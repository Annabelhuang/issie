const { BrowserWindow, ipcMain } = require('electron');
const fs = require('node:fs');
const path = require('node:path');
const { execFile } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const results = path.join(__dirname, 'fuzzer-results');
let window;
function list() {
  const items = [];
  if (!fs.existsSync(results)) return items;
  for (const entry of fs.readdirSync(results,{withFileTypes:true})) {
    if (!entry.isDirectory() || !/^run-[A-Za-z0-9]+$/.test(entry.name)) continue;
    const dir = path.join(results,entry.name);
    const file = name => {
      if (!name || path.basename(name)!==name) return null;
      const target = path.join(dir,name);
      return fs.existsSync(target) && fs.lstatSync(target).isFile() ? fs.readFileSync(target,'utf8') : null;
    };
    let config;
    try { config = JSON.parse(file('summary.json'))?.config; } catch {}
    for (const line of (file('cases.jsonl')||'').trim().split(/\r?\n/)) {
      let row;
      try { row = JSON.parse(line); } catch { continue; }
      if (row.passed !== false) continue;
      items.push({run:entry.name, id:row.id, seed:row.seed, stage:row.stage, error:row.error,
        mismatch:row.mismatch, config, source:file(row.verilogFile), variant:file(row.variantVerilogFile)});
    }
  }
  return items;
}
function replay(item) {
  if (!item?.config) throw Error('Run configuration unavailable');
  const config = {...item.config,timeoutMs:30000};
  if (Number.isInteger(item.seed)) {
    config.firstSeed=config.lastSeed=item.seed;
    if (config.mode==='baseline') { config.mode='seeded'; config.gateCount=Number(item.id.split('/')[0]); }
  }
  return new Promise((resolve,reject) => {
    const env = {...process.env, ISSIE_FUZZER_CONFIG:JSON.stringify(config)};
    delete env.ELECTRON_RUN_AS_NODE;
    execFile(process.execPath,[path.join(__dirname,'electron.cjs')],{cwd:root,env,timeout:45000,maxBuffer:8*1024*1024},(err,stdout,stderr)=>{
      const match=stdout.match(/^Results: .*[/\\](run-[A-Za-z0-9]+)\s*$/m);
      if (!match) return reject(Error(stderr || err?.message || 'Missing run'));
      let record;
      try { record=fs.readFileSync(path.join(results,match[1],'cases.jsonl'),'utf8').trim().split(/\r?\n/).map(JSON.parse)
        .find(r=>item.seed==null ? r.id===item.id : r.seed===item.seed); }
      catch (error) { return reject(error); }
      if (!record) return reject(Error('Replay produced no corresponding case'));
      resolve({run:match[1],stage:record.stage,mismatch:record.mismatch,reproduced:!record.passed && record.stage===item.stage &&
        JSON.stringify(record.mismatch)===JSON.stringify(item.mismatch)});
    });
  });
}
exports.open = function open() {
  if (window && !window.isDestroyed()) { window.focus(); return window; }
  window=new BrowserWindow({width:960,height:720,title:'Issie · Verilog failures',webPreferences:{
    preload:path.join(__dirname,'viewer-preload.cjs'),contextIsolation:true,sandbox:true,nodeIntegration:false}});
  const items=list();
  for (const [channel,operation] of [['list',()=>items],['replay',i=>replay(items[i])]]) {
    ipcMain.handle('issie:failure-'+channel,(event,arg)=>{
      if (event.sender!==window.webContents || event.senderFrame!==window.webContents.mainFrame) throw Error('Unexpected sender');
      return operation(arg);
    });
  }
  window.on('closed',()=>{for(const c of ['list','replay']) ipcMain.removeHandler('issie:failure-'+c); window=null;});
  window.loadFile(path.join(__dirname,'failure-viewer.html'));
  return window;
};
