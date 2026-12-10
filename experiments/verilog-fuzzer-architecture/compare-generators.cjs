const fs = require('node:fs');
const path = require('node:path');
const [chain, fixed, uniform, stop] = process.argv.slice(2).map(run => {
  const dir = path.join(__dirname, 'fuzzer-results', run);
  return fs.readFileSync(path.join(dir,'cases.jsonl'),'utf8').trim().split(/\r?\n/).map(JSON.parse);
});
const matched = new Set(chain.filter(r => r.vectors === 8).map(r => r.seed));
function describe(name, rows) {
  const gates = rows.flatMap(r => r.coverage.instances.filter(g => !g.kind.startsWith('Output')));
  const sizes = Array.from({length:10}, (_,i) => rows.filter(r => r.gateCount === i+1).length);
  return {name, cases:rows.length, vectors:rows.reduce((n,r)=>n+r.vectors,0), full:gates.filter(g=>g.fraction===1).length,
    gates:gates.length, fork:rows.filter(r=>r.structure?.fork || r.fanOut.length).length,
    join:rows.filter(r=>r.structure?.reconverges || r.reconvergence).length, sizes, failures:rows.filter(r=>!r.passed).length};
}
for (const [name, rows] of [['old',chain],['new',fixed]]) {
  for (const match of [true,false]) console.log(JSON.stringify(describe(name+(match?' matched':' unmatched'),rows.filter(r=>matched.has(r.seed)===match))));
}
console.log(JSON.stringify(describe('uniform',uniform)));
console.log(JSON.stringify(describe('stop',stop)));
