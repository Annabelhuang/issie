const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const [batch, replay, seed] = process.argv.slice(2);
function read(run) {
  const dir = path.join(__dirname, 'fuzzer-results', run);
  const row = fs.readFileSync(path.join(dir, 'cases.jsonl'), 'utf8').trim().split(/\r?\n/)
    .map(JSON.parse).find(c => c.seed === Number(seed));
  assert.ok(row, 'seed missing from run');
  const { firstSeed, lastSeed, timeoutMs, ...parameters } = JSON.parse(fs.readFileSync(path.join(dir, 'summary.json'))).config;
  const { coverageSampleMs, verilogFile, variantVerilogFile, ...record } = row;
  const bytes = name => name ? fs.readFileSync(path.join(dir, name)) : null;
  return { parameters, record, hdl: bytes(verilogFile), variant: bytes(variantVerilogFile) };
}
assert.deepEqual(read(batch), read(replay));
console.log('Matched configuration, circuit, HDL bytes, stimuli, observed results and failure fields for seed ' + seed);
