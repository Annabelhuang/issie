# 06 · Failure inspection and replay

In a development checkout build the fuzzer once, run Issie with its Development menu enabled, and choose **Development → Verilog Round-trip Failures**. The main process opens a sandboxed Electron window in Issie. Select a run and case from the dropdown to inspect the original export, injected variant, seed, config and first differing outputs. Select **Replay case** to execute a fresh Electron round trip. The window compares the new stage and mismatch with the selected record. Missing optional fields display as unavailable. Records without a saved configuration can be inspected. This development tool reads the checkout's fuzzer-results directory.

The [viewer](../../../experiments/verilog-fuzzer-architecture/failure-viewer.cjs) restricts replay to the fixed fuzzer program and the selected case. The UI renders archived HDL as text.

```powershell
$r='experiments/verilog-fuzzer-architecture/run-electron-fuzzer.ps1'
powershell -ExecutionPolicy Bypass -File $r -Reconvergent -Seed 5006 -GateCount 6 -InjectOutputMismatch
Remove-Item Env:ELECTRON_RUN_AS_NODE -ErrorAction SilentlyContinue
node node_modules/electron/cli.js experiments/verilog-fuzzer-architecture/viewer-smoke.cjs <printed-run-name>
node scripts/dev.js --once --no-app
```

The real Electron window test selected stage 0's older run-Vos5hd, inspected XOR and OR assignments and asserted the Y=0/1 difference. Clicking Replay created run-9md9uC and displayed Reproduced at vector-comparison with the identical first mismatch. Both Issie Fable projects compiled. The automated test opens the same window constructor directly. During the final integration run the three Issie bundles were rebuilt and the full app launched with an isolated profile. Invoking the registered native Development submenu item opened the viewer, selecting run-Vos5hd and clicking Replay produced run-1ZZ5jb at vector-comparison.
