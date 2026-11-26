# Electron Verilog round-trip fuzzer

Run these commands from the Issie worktree root in Windows PowerShell. A fresh checkout needs `dotnet tool restore`, `dotnet paket restore` and `npm.cmd ci`. The Electron npm launcher resolves the pinned Electron executable and can install it on first use.

```powershell
$runner = 'experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -Baseline
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Seed 5006 -GateCount 6
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -FirstSeed 5000 -LastSeed 5099 -GateCount 6
```

Baseline mode is also the default. It includes the fixed AND and seeds 5001–5010 with gate counts 1–10 respectively. The single-seed and inclusive-range modes run only the requested generated circuits. Gate counts are limited to 1–10 because the fuzzer exhausts all one-bit inputs. Omit `-SkipBuild` after changing the F# sources or build configuration. The runner prepares the extracted sources, restores the project and builds the Fable bundle before launching Electron.

Each run prints a unique results directory under `fuzzer-results/`. Its `cases.jsonl` records the seed, gate count, outcome, number of completed comparisons and failure details per circuit. A mismatching vector counts as a completed comparison and includes the input values and the differing named outputs. The referenced `.v` file contains the original export whenever a case finished after export. `summary.json` records the planned and completed case counts, passes, failures, compared vectors, elapsed time and any runtime error. A timeout leaves the completed cases available and returns a nonzero exit code, as does a failed case. The timeout defaults to 30 seconds and can be set with `-TimeoutMs`.

The historical architecture comparison captures in `docs/dev/verilog-fuzzer-architecture-results/` are separate from these runs.

## Fan-out coverage

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -FixedFanOut
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -FanOut -FirstSeed 5000 -LastSeed 5099 -GateCount 6
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -FanOut -Seed 5006 -GateCount 6
```

The fixed case checks that the AND output `T` drives both the XOR and OR input ports. Its 16 input vectors compare the original and imported outputs to each other and to `Y1 = (A & B) ^ C` and `Y2 = (A & B) | D`. The seeded mode uses 3–10 gates. A shared gate drives a continuation of the main chain and a separate final gate. The two branches lead to `Y1` and `Y2` respectively. Both modes check those paths on the original canvas and verify that changing input `A` can change each output with the other inputs held constant.

The per-case `fanOut` array identifies each shared gate output and the downstream gate input ports and reachable outputs. `outputsAffectedByA` records the sensitivity check, `referenceChecks` counts scalar comparisons against the fixed Boolean reference, and `casesWithFanOut` in the summary counts cases with detected fan-out. `-Baseline` keeps its original workload.

## Reconvergent fan-out coverage

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -FixedReconvergent
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Reconvergent -FirstSeed 5000 -LastSeed 5099 -GateCount 6
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Reconvergent -Seed 5006 -GateCount 6
```

Seeded reconvergence uses 4–10 gates. The seed chooses the fork position and gate types. The actual canvas must contain two different downstream gates driven by one output port, feeding distinct input ports of one join, with a path from that join to the sheet output. The per-case `reconvergence` record identifies those edges and ports. `outputVaries` is true if Y takes both values and false for a constant output after a complete comparison. It is null when the run does not complete the comparison or uses another mode. The summary counts verified reconvergence and constant-output cases separately.

## Multi-bit chains and controlled failures

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -FixedMultiBitAnd
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -MultiBit -BitWidth 3 -GateCount 3 -FirstSeed 5000 -LastSeed 5049
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Reconvergent -Seed 5006 -GateCount 6 -InjectParseError
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Reconvergent -Seed 5006 -GateCount 6 -InjectOutputMismatch
```

Seeded multi-bit chains contain three bitwise gates at width 2 or 3. Each input vector is checked against a separate bitwise reference. The two fault injections are mutually exclusive and limited to the indicated six-gate case. Expect exit 1 and stage `parse` or `vector-comparison` respectively. The runner archives each variant alongside the original Verilog.

## Fixed DFF

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -FixedDff
```

The DFF case calls the same Release synthesis exporter as the sheet menu and imports its output directly. It records eight samples across four clock edges, starting with Q at tick 0. The synthesis export uses default-zero two-state storage and an `always_ff` block for plain DFFs. Build and upload, Build and Debug, and simulation export retain their previous DFF syntax and explicit initializer.


The standalone synthesis file uses SystemVerilog. For a plain DFF, `bit` supplies the HDL simulation default of zero and `always_ff` is accepted by Issie's importer. The FPGA Build buttons use `ForFpgaSynthesis` to keep the legacy DFF declaration and clock block. In the minimal DFF comparison, Yosys 0.33 rejected both exports at `input bit clk;` with the current `read_verilog` frontend. Diagnostic runs with `read_verilog -sv` synthesized both to the same iCE40 DFF, but only the legacy declaration had an explicit RTL `init` attribute. This comparison did not test programming or hardware power-up.


## Sequential cases

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -FixedDffChain
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -FixedCombDff
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Sequential -FirstSeed 5000 -LastSeed 5049
powershell -NoProfile -ExecutionPolicy Bypass -File $runner -SkipBuild -Sequential -Seed 5000
```

The sequential modes use the same Release synthesis exporter as the sheet menu. The runner checks the original and imported driver graphs and records input stimuli, register dependencies, and before/after-edge samples, including tick zero. The reference evaluates all next-state expressions against the same old state before advancing. Random cases use six seeded input patterns. The summary counts timing samples separately from combinational vectors.


## Independent SystemVerilog comparison on Windows

Use Ubuntu WSL with Icarus Verilog. The default tool path points to a package extracted under the ignored build directory. To set it up from the Issie root on Ubuntu 24.04 amd64:

```powershell
$toolDir = 'build-fable/fuzzer-architecture/external-tools'
New-Item -ItemType Directory -Force $toolDir | Out-Null
Push-Location $toolDir
wsl -d Ubuntu-24.04 -- apt-get download iverilog
wsl -d Ubuntu-24.04 -- bash -lc 'pkg=$(ls -t iverilog_*_amd64.deb | head -n 1); dpkg-deb -x "$pkg" iverilog'
Pop-Location
```

Build and run `-Baseline`, `-FixedDff`, `-FixedMultiBitAnd`, and `-FixedDffChain` with the Electron runner. Pass their printed run directory names in that order. The last two names may be omitted for the initial AND/DFF pair.

```powershell
node experiments/verilog-fuzzer-architecture/cross-check-sv.cjs $baselineRun $dffRun $multibitRun $chainRun
```

The script copies the original exports byte-for-byte, compiles them with `iverilog -g2012`, and runs `vvp` with the generated testbenches. The testbench samples after a delay so nonblocking updates are visible. Four-state output values are retained in the comparison. Results under `fuzzer-results/external-sv-*` include the HDL, testbench, version, commands, stdout, stderr, all sample comparisons and the first difference, if any. The command exits nonzero on compilation, execution or comparison failure.
