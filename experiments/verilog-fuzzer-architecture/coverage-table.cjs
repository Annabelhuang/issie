const fs = require('node:fs');
const path = require('node:path');

function summarize(directory) {
  const read = name => fs.readFileSync(path.join(__dirname, 'fuzzer-results', directory, name), 'utf8');
  const rows = read('cases.jsonl').trim().split(/\r?\n/).map(line => JSON.parse(line));
  const summary = JSON.parse(read('summary.json'));
  const groups = new Map();
  for (const row of rows) {
    for (const instance of row.coverage?.instances || []) {
      const { kind, seen, theoretical } = instance;
      if (!groups.has(kind)) groups.set(kind, { instances: 0, full: 0, union: new Set() });
      const group = groups.get(kind);
      group.instances++;
      group.full += Number(seen.length === theoretical);
      for (const value of seen) group.union.add(value);
    }
  }
  return {
    mode: summary.config.mode, passed: summary.passed, vectors: summary.vectors,
    executionMs: summary.executionMs, sampleMs: +rows.reduce((n, row) => n + row.coverageSampleMs, 0).toFixed(3),
    byType: [...groups].map(([kind, g]) => ({ kind, instances: g.instances, full: g.full, union: [...g.union].sort() })),
  };
}
for (const run of process.argv.slice(2)) console.log(JSON.stringify(summarize(run)));
