# 04 · Matched comparison and independent simulation

The matched stratum pairs identical circuit seeds, three gates, three primary inputs, all eight vectors and the AND/OR/XOR/NOT palette. Old chains introduce fresh side inputs. New circuits can reuse a driver and expose all terminal signals, so output counts can differ. Every gate lies on an output path in both arms. Unmatched rows retain all other seeds. Fork counts circuits with one gate feeding distinct gates. Join counts circuits with distinct inputs sharing a gate ancestor.

| Group | Circuits | Vectors | Fully covered / gates | Fork | Join | Failures |
|---|---:|---:|---:|---:|---:|---:|
| old matched | 14 | 112 | 42/42 | 0 | 0 | 0 |
| old unmatched | 18 | 204 | 54/54 | 0 | 0 | 0 |
| new matched | 14 | 112 | 32/42 | 3 | 3 | 0 |
| new unmatched | 18 | 144 | 35/54 | 1 | 0 | 0 |
| uniform | 100 | 400 | 176/563 | 66 | 54 | 0 |
| stop | 100 | 400 | 138/383 | 40 | 29 | 0 |

Matched reconvergence rose from 0/14 to 3/14 while fewer gate instances exercised every tuple. For seed 6204, G1 inverts A0 and G2 ORs G1 with A0. Its inputs can only be 01 or 10 even after exhausting all primary vectors. Whole-batch renderer times were 580.5 ms old and 665.5 ms new. The unmatched old group spans several input counts and is excluded from the paired result.

Experiment B fixed the full six-component palette, wiring, seed range, two primary inputs and four vectors. Renderer times were 4059.7 ms uniform and 2737.5 ms stopped. With stop at 25%, 44/100 designs contained one or two gates and eight reached ten. Retain 25% for the small-circuit workload. Uniform sampled more joins. Both settings remain available.

```mermaid
xychart-beta
    title "Circuits at each gate count (100 per strategy)"
    x-axis "Gates" [1,2,3,4,5,6,7,8,9,10]
    y-axis "Circuits" 0 --> 25
    bar [9,9,9,12,11,9,9,10,11,11]
    line [22,22,14,13,6,4,4,2,5,8]
```

Bars are uniform, line is stopped. Icarus 12.0 in SystemVerilog 2012 mode agreed on all 16 samples selected every 25th seed from the stopped batch, starting at 6200. Separately it agreed on all four samples for the previously failing adder at 6112. The bench uses the saved HDL bytes, actual named ports and recorded frames. Four-state comparisons keep x and z and record the first difference.

```powershell
$r='experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -ExecutionPolicy Bypass -File $r -FirstSeed 6200 -LastSeed 6231 -GateCount 3
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -RandomCircuit -FirstSeed 6200 -LastSeed 6231 -GateCount 3 -InputCount 3 -Weights 1,1,1,1,0,0 -SizePolicy fixed
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -RandomCircuit -FirstSeed 6200 -LastSeed 6299 -GateCount 10 -SizePolicy uniform
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -RandomCircuit -FirstSeed 6200 -LastSeed 6299 -GateCount 10 -SizePolicy stop
node experiments/verilog-fuzzer-architecture/compare-generators.cjs <old> <new> <uniform> <stop>
node experiments/verilog-fuzzer-architecture/cross-check-sv.cjs --cases <stop> seed-6200 seed-6225 seed-6250 seed-6275
node experiments/verilog-fuzzer-architecture/cross-check-sv.cjs --cases <stage-3-batch> seed-6112
```
