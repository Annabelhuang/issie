// Run with Electron, supplying the printed run name of an XOR-to-OR failure.
const {app}=require('electron');
const assert=require('node:assert/strict');
app.whenReady().then(async()=>{
  const run=process.argv[2];
  assert.match(run,/^run-[A-Za-z0-9]+$/);
  const win=require('./failure-viewer.cjs').open();
  await new Promise(resolve=>win.webContents.once('did-finish-load',resolve));
  const evaluate=s=>win.webContents.executeJavaScript(s);
  async function wait(test) {
    const end=Date.now()+45000;
    while(Date.now()<end) {
      if(await evaluate(test)) return;
      await new Promise(resolve=>setTimeout(resolve,100));
    }
    throw Error('Timed out: '+test);
  }
  await wait("document.querySelector('#cases').options.length>0");
  const result=await evaluate(`(() => {
    const select=document.querySelector('#cases');
    select.selectedIndex=[...select.options].findIndex(o=>o.text.startsWith(${JSON.stringify(run)}+' ·'));
    select.dispatchEvent(new Event('change'));
    return {difference:JSON.parse(document.querySelector('#difference').textContent),
      original:document.querySelector('#source').textContent, variant:document.querySelector('#variant').textContent};
  })()`);
  assert.match(result.original,/G6 = G4 \^ G5/);
  assert.match(result.variant,/G6 = G4 \| G5/);
  assert.deepEqual(result.difference.outputs.map(o=>[o.port,o.original,o.imported]),[['Y','0','1']]);
  await evaluate("document.querySelector('#replay').click()");
  await wait("document.querySelector('#status').textContent.startsWith('Reproduced')");
  console.log(await evaluate("document.querySelector('#status').textContent"));
  app.exit(0);
}).catch(error=>{console.error(error);app.exit(1);});
