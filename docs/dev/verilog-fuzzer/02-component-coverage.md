# 02 · Inputs actually observed at original component instances

[ComponentCoverage.fs](../../../experiments/verilog-fuzzer-architecture/ComponentCoverage.fs) resolves each original canvas component in FastSim, sorts its physical input ports by port number and follows each InputDrivers entry to the specific source output port. After the entire vector has been applied at tick zero, it reads the settled FastSim drivers. A fixed-width binary string concatenates port 0 first, then port 1, etc. A component with b total input bits has 2^b theoretical tuples. Primary inputs have no input tuple to sample. Output pins are included separately. Internal IDs from the imported sheet play no role. Named output comparisons still run on both simulations.

| Workload | Circuits passed | Vectors | Sampling ms | Renderer ms |
|---|---:|---:|---:|---:|
| baseline | 11 | 592 | 28.1 | 613.5 |
| tied-and | 1 | 2 | 0.4 | 167 |
| fixed-fan-out | 1 | 16 | 1.7 | 200.4 |
| seeded-reconvergent | 1 | 32 | 3.2 | 224.4 |

Sampling time measures the instrumented read/encode/insert loop on this run. It excludes probe setup, reporting and serialization and includes clock quantization. Baseline without coverage in stage 0 took 415.3 ms renderer time. Single launches cannot isolate the causal end-to-end cost.

| Workload | Type | Full / instances | Tuple union |
|---|---|---:|---|
| baseline | GateN ("and", 2) | 11/11 | 00, 01, 10, 11 |
| baseline | Output 1 | 11/11 | 0, 1 |
| baseline | GateN ("or", 2) | 13/13 | 00, 01, 10, 11 |
| baseline | Not | 19/19 | 0, 1 |
| baseline | GateN ("xor", 2) | 13/13 | 00, 01, 10, 11 |
| tied-and | GateN ("and", 2) | 0/1 | 00, 11 |
| tied-and | Output 1 | 1/1 | 0, 1 |
| fixed-fan-out | GateN ("and", 2) | 1/1 | 00, 01, 10, 11 |
| fixed-fan-out | GateN ("xor", 2) | 1/1 | 00, 01, 10, 11 |
| fixed-fan-out | GateN ("or", 2) | 1/1 | 00, 01, 10, 11 |
| fixed-fan-out | Output 1 | 2/2 | 0, 1 |
| seeded-reconvergent | Output 1 | 1/1 | 0, 1 |
| seeded-reconvergent | GateN ("xor", 2) | 2/2 | 00, 01, 10, 11 |
| seeded-reconvergent | Not | 1/1 | 0, 1 |
| seeded-reconvergent | GateN ("and", 2) | 1/1 | 00, 01, 10, 11 |
| seeded-reconvergent | GateN ("or", 2) | 2/2 | 00, 01, 10, 11 |

The known-answer regressions assert exact sets in the runner. Independent A and B exercised all four AND tuples. Tying both pins to A exercised 00 and 11. In this exhaustive, memoryless two-input-pin example the wiring proves 01 and 10 unreachable. For sampled designs, missing tuples are recorded as unobserved.

From the root, set `$r='experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'`. Run `powershell -ExecutionPolicy Bypass -File $r -Baseline`, then repeat with `-SkipBuild -TiedAnd`, `-SkipBuild -FixedFanOut` and `-SkipBuild -Reconvergent -Seed 5006 -GateCount 6`. Each cases.jsonl gives every instance's label, type, sorted seen set, denominator and fraction. Run `node experiments/verilog-fuzzer-architecture/coverage-table.cjs <run-directory-names>` to reproduce the type summaries. Sequential sampling is handled separately.
