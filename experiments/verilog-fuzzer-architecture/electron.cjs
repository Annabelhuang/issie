const path = require('node:path');
const fs = require('node:fs');
const { app, BrowserWindow, ipcMain } = require('electron');
const { bootstrap, root } = require('./bootstrap.cjs');

function readOptions() {
  const raw = process.env.ISSIE_FUZZER_CONFIG;
  const { mode = 'baseline', firstSeed, lastSeed, gateCount, bitWidth = 1, timeoutMs = 30_000, injectOutputMismatch = false, injectParseError = false } =
    raw ? JSON.parse(raw) : {};
  const isInt32 = n => Number.isInteger(n) && n >= -2147483648 && n <= 2147483647;
  if (!Number.isInteger(timeoutMs) || timeoutMs < 1 || timeoutMs > 2147483647) {
    throw new Error('TimeoutMs must be a positive Int32');
  }
  if (typeof injectOutputMismatch !== 'boolean' || typeof injectParseError !== 'boolean' ||
      (injectOutputMismatch && injectParseError)) {
    throw new Error('Choose at most one fault injection');
  }
  if ((injectOutputMismatch || injectParseError) &&
      (mode !== 'seeded-reconvergent' || firstSeed !== 5006 || lastSeed !== 5006 || gateCount !== 6)) {
    throw new Error('Fault injection requires reconvergent seed 5006 with 6 gates');
  }
  if (mode === 'baseline') return { mode, firstSeed: 0, lastSeed: 0, gateCount: 0, bitWidth: 1, timeoutMs, injectOutputMismatch, injectParseError };
  if (mode === 'random' || mode === 'random-wide') {
    const { sizePolicy, stopPercent, inputCount, weights } = JSON.parse(raw);
    if (mode === 'random-wide' && (![2, 3].includes(bitWidth) || gateCount < 4 ||
        inputCount !== 2 || sizePolicy !== 'fixed' || String(weights) !== '1,1,1,0,0,0')) {
      throw new Error('Wide circuits require 2/3-bit buses, two inputs and a fixed 4–10 node budget');
    }
    if (!isInt32(firstSeed) || !isInt32(lastSeed) || firstSeed > lastSeed ||
        !Number.isInteger(gateCount) || gateCount < 1 || gateCount > 10 ||
        !['uniform', 'stop', 'fixed'].includes(sizePolicy) ||
        !Number.isInteger(stopPercent) || stopPercent < 1 || stopPercent > 100 ||
        !Number.isInteger(inputCount) || inputCount < 1 || inputCount > 6 ||
        !Array.isArray(weights) || weights.length !== 6 || !weights.some(w => w > 0) ||
        !weights.every(w => Number.isInteger(w) && w >= 0 && w <= 1000)) throw new Error('Invalid random circuit parameters');
    return { mode, firstSeed, lastSeed, gateCount, bitWidth, timeoutMs, injectOutputMismatch, injectParseError, sizePolicy, stopPercent, inputCount, weights };
  }
  if (mode === 'fixed-fan-out') return { mode, firstSeed: 0, lastSeed: 0, gateCount: 3, bitWidth: 1, timeoutMs, injectOutputMismatch, injectParseError };
  if (mode === 'fixed-dff-chain' || mode === 'fixed-comb-dff') return { mode, firstSeed: 0, lastSeed: 0, gateCount: 2, bitWidth: 1, timeoutMs, injectOutputMismatch, injectParseError };
  if (mode === 'fixed-dff' || mode === 'tied-and') return { mode, firstSeed: 0, lastSeed: 0, gateCount: 1, bitWidth: 1, timeoutMs, injectOutputMismatch, injectParseError };
  if (mode === 'fixed-multibit-and') return { mode, firstSeed: 0, lastSeed: 0, gateCount: 1, bitWidth: 2, timeoutMs, injectOutputMismatch, injectParseError };
  if (mode === 'fixed-reconvergent') return { mode, firstSeed: 0, lastSeed: 0, gateCount: 4, bitWidth: 1, timeoutMs, injectOutputMismatch, injectParseError };
  if (mode === 'seeded-fan-out' && gateCount < 3) {
    throw new Error('Fan-out requires at least 3 gates: one source and two downstream gates');
  }
  if (mode === 'seeded-reconvergent' && gateCount < 4) {
    throw new Error('Reconvergence requires at least 4 gates: one fork, two branches and one join');
  }
  if (mode === 'seeded-multibit' && (![2, 3].includes(bitWidth) || gateCount !== 3)) {
    throw new Error('MultiBit requires a width of 2 or 3 and exactly 3 gates');
  }
  if (['seeded-sequential','register-pair'].includes(mode) && isInt32(firstSeed) && isInt32(lastSeed) && firstSeed <= lastSeed) {
    return { mode, firstSeed, lastSeed, gateCount: 0, bitWidth: 1, timeoutMs, injectOutputMismatch, injectParseError };
  }
  if (!['seeded', 'seeded-fan-out', 'seeded-reconvergent', 'seeded-multibit'].includes(mode) || !isInt32(firstSeed) || !isInt32(lastSeed) || firstSeed > lastSeed ||
      !Number.isInteger(gateCount) || gateCount < 1 || gateCount > 10) {
    throw new Error('Use an inclusive Int32 seed interval and a gate count from 1 to 10');
  }
  return { mode, firstSeed, lastSeed, gateCount, bitWidth: mode === 'seeded-multibit' ? bitWidth : 1, timeoutMs, injectOutputMismatch, injectParseError };
}

function run(config) {
  const launch = performance.now();
  const includesFixedAnd = config.mode === 'baseline';
  const total = includesFixedAnd ? 11 : config.lastSeed - config.firstSeed + 1;
  const parent = path.join(root, 'experiments/verilog-fuzzer-architecture/fuzzer-results');
  fs.mkdirSync(parent, { recursive: true });
  const output = fs.mkdtempSync(path.join(parent, 'run-'));
  const casesFile = path.join(output, 'cases.jsonl');
  fs.writeFileSync(casesFile, '');
  const profile = path.join(output, 'electron-profile');
  fs.mkdirSync(profile);
  app.setPath('userData', profile);
  ipcMain.on('issie:bootstrap', event => { event.returnValue = bootstrap(); });
  console.log(`Results: ${output}`);
  console.log(`Cases planned: ${total}; fixed AND included: ${includesFixedAnd ? 'yes' : 'no'}`);

  let window;
  let passed = 0;
  let failed = 0;
  const failuresByStage = {};
  let vectors = 0;
  let casesWithFanOut = 0;
  let casesWithReconvergence = 0;
  let constantOutputCases = 0;
  let timingSamples = 0;
  let casesWithRegisterDependency = 0;
  let casesWithSequentialOutputChange = 0;
  let finished = false;

  function finish(runtimeError = null, executionMs = null) {
    if (finished) return;
    finished = true;
    clearTimeout(timeout);
    const summary = {
      config, includesFixedAnd, total, completed: passed + failed, passed, failed, vectors, casesWithFanOut,
      casesWithReconvergence, constantOutputCases, timingSamples, casesWithRegisterDependency, casesWithSequentialOutputChange,
      executionMs, wallMs: performance.now() - launch,
      status: runtimeError ? 'runtime-error' : failed ? 'failed' : 'passed', runtimeError, failuresByStage,
    };
    let code = runtimeError || failed ? 1 : 0;
    try {
      fs.writeFileSync(path.join(output, 'summary.json'), JSON.stringify(summary, null, 2) + '\n');
    } catch (error) {
      console.error(error);
      code = 1;
    }
    console.log(JSON.stringify(summary));
    app.exit(code);
  }

  const timeout = setTimeout(() => {
    finish({ stage: 'timeout', error: `Timed out waiting for the renderer after ${config.timeoutMs} ms` });
  }, config.timeoutMs);

  app.whenReady().then(async () => {
    console.log(`ELECTRON_READY_MS=${(performance.now() - launch).toFixed(3)}`);
    window = new BrowserWindow({
      show: false,
      webPreferences: {
        nodeIntegration: false, contextIsolation: true, sandbox: true,
        preload: path.join(root, 'src/Preload/preload.js'),
      },
    });
    window.webContents.on('console-message', ({ message }) => {
      try {
        if (message.startsWith('FUZZ_CASE ')) {
          const { source, fpgaSource, variantSource, ...result } = JSON.parse(message.slice('FUZZ_CASE '.length));
          if (typeof fpgaSource === 'string') {
            result.fpgaVerilogFile = `case-${passed + failed + 1}-fpga.v`;
            fs.writeFileSync(path.join(output, result.fpgaVerilogFile), fpgaSource);
          }
          if (typeof source === 'string') {
            result.verilogFile = `case-${passed + failed + 1}.v`;
            fs.writeFileSync(path.join(output, result.verilogFile), source);
          }
          if (typeof variantSource === 'string') {
            result.variantVerilogFile = `case-${passed + failed + 1}-variant.v`;
            fs.writeFileSync(path.join(output, result.variantVerilogFile), variantSource);
          }
          fs.appendFileSync(casesFile, JSON.stringify(result) + '\n');
          if (result.passed) passed++;
          else {
            failed++;
            failuresByStage[result.stage] = (failuresByStage[result.stage] || 0) + 1;
          }
          vectors += result.vectors;
          if (result.fanOut.length > 0) casesWithFanOut++;
          if (result.reconvergence !== null) casesWithReconvergence++;
          if (result.outputVaries === false) constantOutputCases++;
          timingSamples += result.timingSamples.length;
          if (result.registerDependency) casesWithRegisterDependency++;
          if (result.sequentialOutputChanged) casesWithSequentialOutputChange++;
          return;
        }
        console.log(message);
        const done = /^RESULT passed=(\d+) total=(\d+) vectors=(\d+) execution_ms=([\d.]+)$/.exec(message);
        if (done) {
          if (+done[1] !== passed || +done[2] !== total || passed + failed !== total || +done[3] !== vectors) {
            finish({ stage: 'renderer-result', error: `Incomplete or inconsistent result: ${message}` });
          } else {
            finish(null, +done[4]);
          }
        }
      } catch (error) {
        finish({ stage: 'record-result', error: String(error.stack || error) });
      }
    });
    window.webContents.on('render-process-gone', (_event, details) => {
      finish({ stage: 'renderer-exit', error: JSON.stringify(details) });
    });
    await window.loadFile(path.join(__dirname, 'renderer.html'), { query: { fuzzer: JSON.stringify(config) } });
  }).catch(error => finish({ stage: 'renderer-startup', error: String(error.stack || error) }));
}

try {
  run({ sizePolicy: 'stop', stopPercent: 25, inputCount: 2, weights: [1,1,1,1,1,1], ...readOptions() });
} catch (error) {
  console.error(`Fuzzer startup error: ${error.stack || error}`);
  app.exit(1);
}
