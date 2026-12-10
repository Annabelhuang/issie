const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const root = path.resolve(__dirname, '../..');
const runs = path.join(__dirname, 'fuzzer-results');
const distro = process.env.ISSIE_WSL_DISTRO || 'Ubuntu-24.04';
const tools = process.env.ISSIE_IVERILOG_ROOT || 'build-fable/fuzzer-architecture/external-tools/iverilog/usr';
const ivl = tools + '/lib/x86_64-linux-gnu/ivl';
const wslPath = file => path.relative(root, file).split(path.sep).join('/');
const writeJson = (file, data) => fs.writeFileSync(file, JSON.stringify(data, null, 2) + '\n');
const selections = [
  ['fixed-and', 1, false], ['fixed-dff', 1, true],
  ['fixed-multibit-and', 2, false], ['fixed-dff-chain', 1, true],
];

function invoke(program, args, directory, logName, commands) {
  const argv = ['-d', distro, '--', program, ...args];
  commands.push(['wsl.exe', ...argv]);
  writeJson(path.join(directory, 'commands.json'), commands);
  const result = spawnSync('wsl.exe', argv, { cwd: root, encoding: 'utf8', timeout: 60000 });
  fs.writeFileSync(path.join(directory, logName + '.stdout.txt'), result.stdout || '');
  fs.writeFileSync(path.join(directory, logName + '.stderr.txt'), result.stderr || '');
  if (result.error || result.status !== 0) {
    throw new Error(result.error ? String(result.error) : (result.stderr || result.stdout || '').trim() || 'Exit ' + result.status);
  }
  return result.stdout;
}

function samples(row, clocked) {
  if (!clocked) return row.vectorSamples.map((sample, index) => ({ ...sample, vector: index }));
  return row.timingSamples.map(sample => sample.inputs ? sample : {
    cycle: sample.cycle, tick: sample.tick, phase: sample.phase,
    inputs: [{ port: 'D', value: sample.d }],
    outputs: [{ port: 'Q', expected: sample.expectedQ, original: sample.originalQ, imported: sample.importedQ }],
  });
}

function testbench(frames, width, clocked) {
  const inputs = frames[0].inputs.map(pin => pin.port);
  const outputs = frames[0].outputs.map(pin => pin.port);
  const ports = clocked ? ['clk', ...inputs, ...outputs] : [...inputs, ...outputs];
  const range = width === 1 ? '' : '[' + (width - 1) + ':0] ';
  const lines = ['`timescale 1ns/1ps', 'module tb;'];
  if (clocked) lines.push('  reg clk;');
  for (const input of inputs) lines.push('  reg ' + range + input + ';');
  for (const output of outputs) lines.push('  wire ' + range + output + ';');
  lines.push('  main dut(' + ports.map(port => '.' + port + '(' + port + ')').join(', ') + ');', '  initial begin');
  frames.forEach((frame, index) => {
    if (clocked) lines.push('    clk = ' + (frame.phase === 'before-edge' ? 0 : 1) + ';');
    if (!clocked || frame.phase === 'before-edge') {
      for (const input of frame.inputs) lines.push('    ' + input.port + ' = ' + width + "'d" + input.value + ';');
    }
    // Delay past the nonblocking assignment region and continuous output updates.
    lines.push('    #1;');
    lines.push('    $display("SAMPLE ' + index + ' ' + outputs.map(() => '%b').join(' ') + '", ' + outputs.join(', ') + ');');
  });
  lines.push('    $finish;', '  end', 'endmodule');
  return lines.join('\n') + '\n';
}

function compare(frames, stdout, width) {
  const observed = new Map();
  for (const line of stdout.split(/\r?\n/)) {
    if (!line.startsWith('SAMPLE ')) continue;
    const parts = line.trim().split(/\s+/);
    const index = Number(parts[1]);
    if (!Number.isInteger(index) || !frames[index] || observed.has(index)) throw new Error('Unexpected sample: ' + line);
    observed.set(index, parts.slice(2).map(value => value.toLowerCase()));
  }
  if (observed.size !== frames.length) throw new Error('Expected ' + frames.length + ' samples, got ' + observed.size);
  const binary = value => Number(value).toString(2).padStart(width, '0');
  return frames.map((frame, index) => {
    const actual = observed.get(index);
    if (actual.length !== frame.outputs.length || actual.some(value => value.length !== width || !/^[01xz]+$/.test(value))) {
      throw new Error('Invalid simulator output for sample ' + index + ': ' + actual.join(' '));
    }
    const outputs = frame.outputs.map((pin, output) => ({
      port: pin.port, original: binary(pin.original), imported: binary(pin.imported),
      expected: binary(pin.expected), external: actual[output],
    }));
    return { ...frame, outputs, matches: outputs.every(pin =>
      pin.original === pin.expected && pin.imported === pin.expected && pin.external === pin.expected) };
  });
}

function crossCheck(selection, run, directory) {
  const [id, presetWidth, presetClocked] = selection;
  fs.mkdirSync(directory);
  const commands = [];
  let stage = 'electron-results';
  try {
    const input = path.resolve(runs, run);
    const row = fs.readFileSync(path.join(input, 'cases.jsonl'), 'utf8').trim().split(/\r?\n/)
      .map(line => JSON.parse(line)).find(result => result.id === id);
    if (!row?.passed || row.variantVerilogFile) throw new Error('Missing successful direct round-trip case ' + id);
    const width = presetWidth ?? row.bitWidth;
    const clocked = presetClocked ?? Boolean(row.timingSamples?.length);
    const frames = samples(row, clocked);
    if (!frames.length || frames.length !== (presetWidth == null ? (clocked ? row.timingSamples.length : row.vectors) :
        (clocked ? (id === 'fixed-dff' ? 8 : 6) : (1 << (2 * width))))) {
      throw new Error('Unexpected sample count: ' + frames.length);
    }
    const hdl = path.join(directory, 'original.v');
    const tb = path.join(directory, 'testbench.sv');
    const executable = path.join(directory, 'simulation.vvp');
    fs.copyFileSync(path.join(input, row.verilogFile), hdl);
    fs.writeFileSync(tb, testbench(frames, width, clocked));
    writeJson(path.join(directory, 'issie-samples.json'), frames);
    stage = 'external-compile';
    invoke(tools + '/bin/iverilog', ['-B', ivl, '-g2012', '-s', 'tb', '-o', wslPath(executable), wslPath(hdl), wslPath(tb)],
      directory, 'compile', commands);
    stage = 'external-run';
    const stdout = invoke(tools + '/bin/vvp', ['-M', ivl, wslPath(executable)], directory, 'run', commands);
    stage = 'external-comparison';
    const compared = compare(frames, stdout, width);
    writeJson(path.join(directory, 'comparison.json'), compared);
    const difference = compared.find(frame => !frame.matches);
    return { id, run, samples: compared.length, passed: !difference, stage: difference ? stage : null, firstDifference: difference || null };
  } catch (error) {
    return { id, run, passed: false, stage, error: error.message };
  }
}

function main(args) {
  const selected = args[0] === '--cases';
  const jobs = selected ? args.slice(2).map(id => [args[1], [id]]) : args.map((run, i) => [run, selections[i]]);
  if (!jobs.length || (!selected && ![2, 4].includes(args.length)) ||
      jobs.some(([run, selection]) => !/^run-[a-zA-Z0-9]+$/.test(run) || !/^[a-zA-Z0-9-]+$/.test(selection[0]))) {
    throw new Error('Usage: node cross-check-sv.cjs <baseline-run> <dff-run> [<multibit-and-run> <dff-chain-run>]');
  }
  fs.mkdirSync(runs, { recursive: true });
  const directory = fs.mkdtempSync(path.join(runs, 'external-sv-'));
  console.log('External results: ' + directory);
  const version = invoke(tools + '/bin/iverilog', ['-B', ivl, '-V'], directory, 'version', []);
  const cases = jobs.map(([run, selection]) => crossCheck(selection, run, path.join(directory, selection[0])));
  const summary = { distro, language: 'SystemVerilog 2012 (-g2012)', version: version.split(/\r?\n/)[0], cases };
  writeJson(path.join(directory, 'summary.json'), summary);
  console.log(JSON.stringify(summary));
  return cases.every(result => result.passed) ? 0 : 1;
}

try { process.exitCode = main(process.argv.slice(2)); }
catch (error) { console.error(error.message); process.exitCode = 1; }
