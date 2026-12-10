# 00 · Round-trip baseline and iCE40 synthesis

Starting revision `dda58daadcda6cceee64115b61c71db4b2e584e6` on `feature/electron-roundtrip-fuzzer`, clean index and worktree. The sibling worktree holds the earlier architecture comparison. Git 2.56.0.windows.4, .NET 10.0.403, Paket 10.3.1, Fable 5.13.0, webpack 5.109.2, Node 26.13.0, npm 11.20.0, Electron 43.8.0. The first invocation restored and rebuilt from maintained sources. The only runner change archives the actual FPGA Build Release export alongside the ordinary export for the fixed DFF.

| Workload | Passed/planned | Combinational vectors | Timing samples | Exit |
|---|---:|---:|---:|---:|
| Baseline | 11/11 | 592 | 0 | 0 |
| Reconvergent 5006, six gates | 1/1 | 32 | 0 | 0 |
| Fixed DFF | 1/1 | 0 | 8 | 0 |
| Sequential 5005–5007 | 3/3 | 0 | 36 | 0 |
| Injected XOR→OR, expected failure | 0/1 | 5 through mismatch | 0 | 1 |

The original reconvergent export matched the injection run's archived original byte-for-byte. At the fifth comparison, `A=0 I1=0 I3=1 I4=0 I5=0`, original Y was 0 and reimported mutant Y was 1. The failed stage was `vector-comparison`. See [original](fixtures/xor.v) and [variant](fixtures/or.v). Sequential comparisons sample before and after each edge against the previous-state reference, including the initial zero state.

## Synthesis

The same fixed AND and DFF bytes that passed Issie reimport were supplied to Yosys 0.33 (2584903a060), Ubuntu 24.04 WSL. As a control the same original DFF canvas also went through the mode selected by [BuildView](../../../src/Renderer/UI/BuildView.fs). The synthesis stage in [Bridge](../../../src/Main/Bridge.fs) selects the iCE40 family. IceStick's HX1K/TQ144 selection applies at the later placement stage.

| Export | SHA-256 | Default Verilog frontend | SystemVerilog frontend and mapping | RTL init |
|---|---|---|---|---|
| [ForSynthesis Release AND](fixtures/and.v) | ef02a9fb565bbeec6c77f9594d6774ad151613268a482b478b1c28f36f813416 | exit 1, line 7 | exit 0, 1 SB_LUT4 | none |
| [ForSynthesis Release DFF](fixtures/dff.v) | 17ed66d7d8150d6d139590c6ceac3efe64da74a2b26f360df669168e7648e16f | exit 1, line 6 | exit 0, 1 SB_DFF | none |
| [ForFpgaSynthesis Release DFF](fixtures/dff-fpga.v) | 5960ebf835a94854eee5e69fd3ac323a35e3e115c8f7e71f44879843d259af2c | exit 1, line 6 | exit 0, 1 SB_DFF | DFF_STATE=0 |

All three default frontend runs stopped at the first `input bit` declaration with `syntax error, unexpected TOK_ID`. Specifying `-sv` changed only the frontend mode. The default-zero SystemVerilog bit and the explicit legacy initializer gave different RTL attributes. Placement, bitstream generation and hardware power-up were outside this measurement.

## Reproduce from repository root

```powershell
$r = 'experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -ExecutionPolicy Bypass -File $r -Baseline
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -FixedDff
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -Reconvergent -Seed 5006 -GateCount 6
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -Sequential -FirstSeed 5005 -LastSeed 5007
powershell -ExecutionPolicy Bypass -File $r -SkipBuild -Reconvergent -Seed 5006 -GateCount 6 -InjectOutputMismatch
$d = 'docs/dev/verilog-fuzzer/fixtures'
wsl -d Ubuntu-24.04 -- python3 experiments/verilog-fuzzer-architecture/synthesis-check.py "$d/and.v" "$d/dff.v" "$d/dff-fpga.v"
```

The [probe](../../../experiments/verilog-fuzzer-architecture/synthesis-check.py) runs `read_verilog [-sv] -Istatic/hdl FILE; proc; write_json RTL; synth_ice40 -flatten -json MAPPED` in a fresh temporary directory for each file and mode. It reports individual exits, hashes, mapped cell counts and every explicit RTL net init attribute.
