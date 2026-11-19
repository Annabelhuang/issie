const path = require('node:path');
const { bootstrap, root } = require('./bootstrap.cjs');
globalThis.window = { issieBridge: { bootstrap: bootstrap() } };
if (process.argv.includes('--trace-dom')) {
  Object.defineProperty(globalThis, 'document', {
    get() {
      console.error(new Error('DOM access in Node').stack);
      return undefined;
    },
  });
}
const log = console.log;
let completed = false;
console.log = (...args) => {
  log(...args);
  const result = /^RESULT passed=(\d+) total=(\d+)/.exec(String(args[0]));
  if (result) {
    completed = true;
    process.exitCode = result[1] === result[2] ? 0 : 1;
  }
};
require(path.join(root, 'build-fable/fuzzer-architecture/poc.bundle.cjs'));
if (!completed) process.exitCode = 1;
