# Verilog round-trip experiments

The tested property compares named outputs of an original Issie sheet and the sheet obtained by importing its ordinary Release synthesis export. Clocks, input vectors and sampling phases agree across the two simulations. Some workloads also have an independent reference and Icarus samples. Results apply to the recorded domains and stimuli.

| Dr Clarke's question | Implementation | Reproduction and evidence |
|---|---|---|
| Generate legal single-bit circuits with a bias toward small circuits | [FsCheck prototype](../../../experiments/verilog-fuzzer-architecture/size-study.fsx), [maintained generator](../../../experiments/verilog-fuzzer-architecture/RandomCircuit.fs) | [01 · Size study](01-fscheck-design-study.md), [03 · Generation and replay](03-single-bit-generator.md), [04 · Matched comparison](04-generator-comparison-and-icarus.md) |
| Measure what each instance experiences | [FastSim observer](../../../experiments/verilog-fuzzer-architecture/ComponentCoverage.fs), [sequential reference](../../../experiments/verilog-fuzzer-architecture/SequentialCases.fs) | [02 · Known answers](02-component-coverage.md), [04 · Coverage differences](04-generator-comparison-and-icarus.md), [05 · Register transitions](05-sequential-coverage.md), [cycle evidence](fixtures/register-observations.json) |
| Can the reimportable HDL synthesize? | [Exporter](../../../src/Renderer/VerilogComponent/Verilog.fs), [Yosys probe](../../../experiments/verilog-fuzzer-architecture/synthesis-check.py) | [00 · AND and DFF](00-baseline-and-synthesis.md), [05 · Register enable](05-sequential-coverage.md), [07 · Wide circuit](07-multibit-extension.md). The tested files mapped to iCE40 with -sv. Issie's current default Verilog frontend rejected them. |

[06 · In-app failure inspection](06-issie-failure-viewer.md) covers the expected XOR→OR failure, including a full-app native menu invocation. [07 · Multi-bit limits](07-multibit-extension.md) documents split/join, replay and finite input budgets. [Saved wide circuit and frames](fixtures/wide-observations.json).

| Scope | Components and bounds |
|---|---|
| Single-bit combinational | One sheet, 1–6 primary inputs, 1–10 gates, AND/OR/XOR/NOT, MUX2 and NbitsAdder 1 with CIN, SUM and COUT. Exhaustive primary-input vectors. |
| Single-bit clocked | Fixed and seeded DFF arrangements, Register 1 and RegisterE 1 pair with fixed topology and seeded stimuli. Initial simulated Q=0. |
| Multi-bit combinational | Legacy 2/3-bit bitwise chains; two-input 2/3-bit buses with a controlled split/join prefix and AND/OR/XOR tail, 4–10 nodes. Four boundary and eight seeded draws. |

From root, `dotnet run --project Tests/Issie.Tests -c Release --no-restore -- --summary` ran 905 tests successfully, with two ignored, zero failed and zero errored. The final Electron baseline passed 11/11. Final smoke runs also exercised fixed DFF, tied AND, fixed reconvergence and the single-bit random CLI. Full Issie development Fable builds and all three Webpack bundles completed. No place-and-route, programming or hardware power-up measurement was performed.
