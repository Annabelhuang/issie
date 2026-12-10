# 03 · Single-bit random circuits

[RandomCircuit.fs](../../../experiments/verilog-fuzzer-architecture/RandomCircuit.fs) draws 1–10 nodes, with fixed, uniform or capped stopping sizes. The default stops after each gate with probability 25%. Weights in order AND, OR, XOR, NOT, MUX2, full adder default to 1 each. Sources are sampled with replacement from existing one-bit signals. Every unused signal becomes a named output, so all gates lie on some output path and some inputs can pass through. Configuration permits 1–6 primary inputs. Each vector exhaustively drives the pins and compares both FastSims with a separate arithmetic/Boolean evaluator. The full adder takes CIN,A,B and emits SUM,COUT. MUX select is port 2.

Materialization checks references before publishing outputs and rejects duplicate signal names. Issie's canvas analyser then checks widths, port counts and drivers. Node order rules out combinational cycles. Cases retain nodes, connections as signal names, observations, structural counts and exact HDL. Summary counts failures by stage. Sequential, wider arithmetic and custom sheets are outside this mode.

From repository root run the following commands in PowerShell.

```powershell
$r='experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -ExecutionPolicy Bypass -File $r -RandomCircuit -FirstSeed 6100 -LastSeed 6123 -GateCount 10
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -RandomCircuit -Seed 6100 -GateCount 10
node experiments/verilog-fuzzer-architecture/verify-replay.cjs <batch-run> <single-run> 6100
```

Before the exporter change, 11/24 passed, 13 failed parsing a concatenated adder assignment. Seed 6112 provides the [original](fixtures/adder-before.v) and [revised](fixtures/adder-after.v) exports. Ordinary Release synthesis now emits separate one-bit sum and carry expressions. Repeating the same run passed 24/24, 96 exhaustive vectors with zero failures in any stage. Seed 6100 replay matched config, graph, HDL bytes and sampled records. Existing baseline passed 11/11, 592 vectors. `dotnet run --project Tests/Issie.Tests -c Release --no-restore -- --filter Issie.VerilogOutput` passed 48/48. This covers the stated seeds and settings only.
