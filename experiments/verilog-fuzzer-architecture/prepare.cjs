const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const tests = path.join(root, 'Tests/Issie.Tests');
const out = path.join(__dirname, 'generated');
fs.mkdirSync(out, { recursive: true });

function extract(file, start, end) {
  const source = fs.readFileSync(path.join(tests, file), 'utf8').replace(/\r\n/g, '\n');
  const first = source.indexOf(start);
  const last = source.indexOf(end, first);
  if (first < 0 || last <= first) throw new Error(`Could not locate ${start} in ${file}`);
  return source.slice(first, last);
}

// Select the existing pure construction functions without bringing Expecto or UI test helpers into Fable.
fs.writeFileSync(path.join(out, 'CanvasBuilder.fs'), extract('CanvasBuilder.fs', 'module CanvasBuilder', '/// A custom component'));
const fixed = extract('VerilogFuzzer.fs', 'let fixedAndCanvas', 'let exportFixedAnd');
const generated = extract('VerilogFuzzer.fs', 'let generateCanvas', 'type RoundTripFailure');
fs.writeFileSync(path.join(out, 'Generator.fs'), `module Generator\nopen CommonTypes\nopen CanvasBuilder\n${fixed}${generated}`);

// This is the MVP's parser bridge, including its error checks. Resolve its original source directory.
const bridge = extract('VerilogCompiler.fs', 'let private verilogDir', 'let private emptyProject');
fs.writeFileSync(path.join(out, 'DotNetParser.fs'), `module DotNetParser
#if !FABLE_COMPILER
open System.IO
open System.Diagnostics
let private failtestf format = Printf.ksprintf failwith format
${bridge.replace('"..", "..", "src"', '"..", "..", "..", "src"')}
#endif
`);
