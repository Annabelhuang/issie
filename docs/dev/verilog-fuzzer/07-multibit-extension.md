# 07 · Width-constrained split/join circuits

The [generator](../../../experiments/verilog-fuzzer-architecture/RandomCircuit.fs) splits A and B at bit 0, then merges each low bit with the other bus's upper bits. The remaining 0–6 gates pick two sources from the full-width pool with replacement, and one of AND, OR or XOR. Terminal signals become full-width named outputs. Input and output widths are 2 or 3. The four-node prefix keeps narrow slices on defined ports. Arbitrary split positions, arithmetic buses and mixed-width primary ports are outside this mode.

Each case compares four boundary pairs followed by eight pseudorandom pairs with replacement, independently seeded by circuit seed XOR 13759. The actual frames, stimulus seed and graph are archived. Seed 6400 at width 2 with four nodes passed all 12 vectors. For A=3, B=0, Y0=1 and Y1=2. Swapping A and B swapped those outputs. At width 3, eight nodes and seeds 6400–6415 passed 16/16 circuits and 192 vectors. Single-seed replay matched all compared fields and exact HDL bytes. Old three-gate chains passed 16 and 64 exhaustive vectors at widths 2 and 3. The final baseline passed 11/11 with 592 vectors.

Icarus 12.0 matched all 24 samples for seeds 6400/6408. Yosys 0.33 rejected [seed 6400](fixtures/wide.v) in Verilog mode at line 9, and mapped five SB_LUT4 cells in SystemVerilog mode. No board test. The wide stimulus budget can repeat vectors and does not exhaust the width-3 space.

```powershell
$r='experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -ExecutionPolicy Bypass -File $r -RandomCircuit -BitWidth 2 -Seed 6400 -GateCount 4
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -RandomCircuit -BitWidth 3 -FirstSeed 6400 -LastSeed 6415 -GateCount 8
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -RandomCircuit -BitWidth 3 -Seed 6400 -GateCount 8
node experiments/verilog-fuzzer-architecture/verify-replay.cjs <wide-batch> <replay> 6400
node experiments/verilog-fuzzer-architecture/cross-check-sv.cjs --cases <wide-batch> seed-6400 seed-6408
wsl -d Ubuntu-24.04 -- python3 experiments/verilog-fuzzer-architecture/synthesis-check.py docs/dev/verilog-fuzzer/fixtures/wide.v
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -MultiBit -BitWidth 2 -Seed 5006 -GateCount 3
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -MultiBit -BitWidth 3 -Seed 5006 -GateCount 3
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -Baseline
```
