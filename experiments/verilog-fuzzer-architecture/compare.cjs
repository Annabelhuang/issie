const fs = require('node:fs');
const path = require('node:path');
const dir = path.resolve(__dirname, '../../docs/dev/verilog-fuzzer-architecture-results');

function readRun(name) {
  const output = fs.readFileSync(path.join(dir, `${name}.txt`), 'utf8');
  // Ignore indentation in the printed source, but preserve line order and operators.
  const circuits = new Map([...output.matchAll(/^VERILOG (\S+) (.+)$/gm)]
    .map(([, id, text]) => [id, text.replace(/[ \t]+/g, ' ').trim()]));
  const result = /^RESULT passed=(\d+) total=(\d+) vectors=(\d+) execution_ms=([\d.]+)/m.exec(output);
  const exit = /^EXIT=(-?\d+) WALL_MS=([\d.]+)/m.exec(output);
  if (!result || !exit) throw new Error(`Incomplete workload in ${name}`);
  return { circuits, pass: +result[1], total: +result[2], vectors: +result[3], runMs: +result[4], exit: +exit[1], wallMs: +exit[2] };
}

const base = readRun('dotnet-poc-run-1');
const runtimes = process.argv.slice(2);
for (const runtime of runtimes.length ? runtimes : ['dotnet-poc-run', 'fable-node-run', 'fable-electron-run']) {
  for (let index = 1; index <= 3; index++) {
    const name = `${runtime}-${index}`;
    try {
      const run = readRun(name);
      const mismatches = [...base.circuits].filter(([id, text]) => run.circuits.get(id) !== text).map(([id]) => id);
      const equal = mismatches.length === 0 && base.circuits.size === run.circuits.size;
      console.log(`${name}: exports=${run.circuits.size}, sameExports=${equal}, ` +
        `mismatches=${mismatches.join(',') || 'none'}, passed=${run.pass}/${run.total}, vectors=${run.vectors}, ` +
        `execution_ms=${run.runMs}, wall_ms=${run.wallMs}, residual_ms=${(run.wallMs - run.runMs).toFixed(3)}, exit=${run.exit}`);
      if (!equal || run.vectors !== base.vectors || run.pass !== run.total || run.exit !== 0) process.exitCode = 1;
    } catch (error) {
      console.error(error.message);
      process.exitCode = 1;
    }
  }
}
