const el=id=>document.getElementById(id);
async function initialize() {
  const rows=await window.failures.list();
  function details() {
    const row=rows[el('cases').selectedIndex];
    el('replay').disabled=!row?.config;
    el('status').textContent=row?.stage || 'No failure stage recorded';
    el('difference').textContent=JSON.stringify(row?.mismatch,null,2) || row?.error || 'No difference recorded';
    el('config').textContent=JSON.stringify({seed:row?.seed,config:row?.config,error:row?.error},null,2);
    for(const name of ['source','variant']) el(name).textContent=row?.[name] || 'Unavailable in this record';
  }
  rows.forEach(row=>el('cases').add(new Option(row.run+' · '+row.id+' · '+(row.stage || 'unknown'))));
  el('cases').onchange=details;
  el('replay').onclick=async()=>{
    el('replay').disabled=el('cases').disabled=true;
    el('status').textContent='Replaying…';
    try {
      const r=await window.failures.replay(el('cases').selectedIndex);
      el('status').textContent=(r.reproduced?'Reproduced':'Different outcome')+' · '+r.run+' · '+(r.stage || 'passed');
      el('difference').textContent=JSON.stringify(r.mismatch,null,2);
    } catch(e) {el('status').textContent=e.message;}
    finally {el('replay').disabled=el('cases').disabled=false;}
  };
  details();
}
initialize().catch(e=>el('status').textContent=e.message);
