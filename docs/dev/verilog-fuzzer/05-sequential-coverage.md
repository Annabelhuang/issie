# 05 · Register enable and old-state coverage

[SequentialCases.fs](../../../experiments/verilog-fuzzer-architecture/SequentialCases.fs) now constructs a one-bit Register and RegisterE driven by D, with EN on RegisterE port 1. Four directed cycles precede six seeded stimulus pairs. The runner drives at tick t, reads both named Q outputs before the rising edge, advances both graphs, then reads at t+1. Every comparison checks the reference using the same old state. All storage begins at simulation zero. Icarus samples one delay after driving or clocking.

| Cycle | Old QE | EN | D | New QE | New plain Q |
|---:|---:|---:|---:|---:|---:|
| 1 | 0 | 0 | 1 | 0 | 1 |
| 2 | 0 | 1 | 1 | 1 | 1 |
| 3 | 1 | 0 | 0 | 1 | 0 |
| 4 | 1 | 1 | 0 | 0 | 0 |

Seeds 6300–6302 passed 60 timing samples. DFF chain and combinational-to-DFF passed six samples each, old seeds 5005–5007 passed 36. Icarus 12.0 agreed on all 40 samples for 6300/6301 and all 12 for the random sequential design 5006. Every cycle's observed tuples and named outputs are archived in cases.jsonl. Ordinary Release export emits two-state bit and always_ff for both one-bit register variants. Yosys 0.33 rejected default Verilog at line 8, accepted -sv and mapped one SB_DFF and one SB_DFFE. No RTL init attribute or board measurement. [Exact HDL](fixtures/register-pair.v)

```powershell
$r='experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -ExecutionPolicy Bypass -File $r -Sequential -RegisterPair -FirstSeed 6300 -LastSeed 6302
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -FixedDffChain
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -FixedCombDff
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -Sequential -FirstSeed 5005 -LastSeed 5007
node experiments/verilog-fuzzer-architecture/cross-check-sv.cjs --cases <pair-run> seed-6300 seed-6301
node experiments/verilog-fuzzer-architecture/cross-check-sv.cjs --cases <sequential-run> seed-5006
wsl -d Ubuntu-24.04 -- python3 experiments/verilog-fuzzer-architecture/synthesis-check.py docs/dev/verilog-fuzzer/fixtures/register-pair.v
```
