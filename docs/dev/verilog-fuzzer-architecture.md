# Issie Verilog Fuzzer Architecture Comparison

19 November 2026 · Issie v6.3.12 plus Milestone A (`d59341aef`) · branch `experiment/fuzzer-architecture-comparison`.

## Background and Objectives

Compare running the FYP fuzzer as Fable JavaScript in Issie's Electron renderer with running it as a standalone .NET F# process. The experiment tests whether both can generate the same circuits and run export, import and behavioural equivalence. It also measures the current implementation costs relevant to unattended fuzzing and eventual external simulator integration.

Evidence is labelled **Measured** for the runs below, **Source** for observations from this checkout, and **Open** for questions the runs did not answer.

## Current Architecture

**Source.** The Milestone A [Fuzzer](../../Tests/Issie.Tests/VerilogFuzzer.fs) lives in the Expecto test project. [CanvasBuilder](../../Tests/Issie.Tests/CanvasBuilder.fs) creates components, wires and sheet metadata. `Simulator.startCircuitSimulation` builds `FastSimulation`; `Verilog.getVerilog` exports it in `ForSynthesis + Release` mode. The parser's AST goes to `ErrorCheck.getSemanticErrors` and `SheetCreator.createSheet`. The comparison uses `FastExtract.changeInput` and `extractFastSimulationOutput` at cycle zero, matching port names and widths. Export, parser/bridge, semantic and sheet-build failures are distinguishable in the MVP.

**Source.** The renderer has a Fable/JavaScript FastSim. Issie also has a separately hosted [.NET sidecar](../../src/Sidecar/SimSession.fs). Neither experimental run used the sidecar, and the Electron run did not call .NET for simulation or launch a parser subprocess.

## Experimental Setup

**Measured.** Single Windows x64 checkout, PowerShell 5.1, .NET SDK 10.0.403, Node.js 26.13.0, Fable 5.13.0, Electron 43.8.0 and webpack 5.109.2. The controlled workload was the fixed two-input AND plus the existing generated cases 1–10, seeds 5001–5010 and gate counts 1–10. Each complete run exhaustively compared 592 vectors across the 11 circuits. The original Expecto MVP was run separately, including its export and diagnostic classification tests.

The [experiment source](../../experiments/verilog-fuzzer-architecture/) references `Renderer.fsproj`. `prepare.cjs` extracts the existing generator and CanvasBuilder functions into an ignored generated directory, keeping the MVP unchanged and avoiding an Expecto dependency on Fable. It also derives the .NET parser bridge from `VerilogCompiler.fs`; the only substitutions are the source-relative location and the test failure helper. The shared `Program.fs` supplies the runner and comparison instrumentation. The harness is not a new production API.

### Reproduction

From the Issie root, with repository dependencies already installed, run the following in Windows PowerShell. On a fresh checkout use the repository's normal `dotnet tool restore`, `dotnet paket restore`, and `npm.cmd ci` setup first.

```powershell
node experiments/verilog-fuzzer-architecture/prepare.cjs
New-Item -ItemType Directory -Force build-fable/fuzzer-architecture | Out-Null
dotnet build Tests/Issie.Tests -c Release
dotnet build experiments/verilog-fuzzer-architecture -c Release

$measure = 'experiments/verilog-fuzzer-architecture/measure.ps1'
powershell -NoProfile -ExecutionPolicy Bypass -File $measure -Runtime DotNet
powershell -NoProfile -ExecutionPolicy Bypass -File $measure -Runtime Node
powershell -NoProfile -ExecutionPolicy Bypass -File $measure -Runtime Electron
node experiments/verilog-fuzzer-architecture/compare.cjs dotnet-poc-run fable-electron-run
```

`Node` builds the bundle and runs the bare-Node comparison with the bootstrap shim. Its run is expected to exit nonzero on the DOM dependency; continue with the `Electron` command. `NodeRun` repeats that diagnostic using the existing bundle. `Electron` clears `ELECTRON_RUN_AS_NODE` for its child processes. The experiment writes its captures under [verilog-fuzzer-architecture-results](verilog-fuzzer-architecture-results/) and replaces prior captures with the same names. Generated F# and bundles are not required in source control.

## Architecture A and B

| | A. Fable JavaScript in Electron | B. Standalone .NET F# |
|---|---|---|
| Build/runtime | Fable and webpack at build time; Chromium/Electron at runtime for the verified complete path. The renderer runs with Node integration disabled. | .NET build and test executable; Node on `PATH` and the existing Nearley/Moo npm dependencies for import. Electron, Chromium, Fable and webpack are outside the runtime path. |
| Reusable components | Same F# generator, `CommonTypes`, graph/simulator, exporter, semantic checker, sheet creator and FastSim I/O compiled to JS. The app parser uses JS bindings; the PoC uses explicit Fable imports of the same `parser.js` exports because the app's Emit imports assume a Renderer module location. | The existing Fuzzer and Expecto registration, the same native F# model/import/export/FastSim logic, and `VerilogCompiler.parseVerilog` for subprocess parsing and AST JSON decoding. |
| Import boundaries | Nearley and `fix` run in-process; Fable SimpleJson decodes the result. `FilesIO` transitively loads renderer bootstrap data; `SheetCreator` also calls layout that needs DOM canvas text measurement in Fable. | `parseVerilog` writes a temp file, launches `node run_parser.mjs` for each case, reads stdout JSON and deletes the file. Layout has a .NET text-width path. |
| Integration scope | The PoC runs in a hidden Chromium renderer using Issie's actual preload and a minimal `issie:bootstrap` IPC reply. It supplies no project filesystem handler and does not start the full Issie app. | The original executable runs directly under .NET and is already integrated with the existing test suite. |

**Source.** See the [webpack web target](../../webpack.config.renderer.js), [renderer bridge](../../src/Renderer/Interface/Bridge.fs), [preload](../../src/Preload/preload.js), [layout and text measurement](../../src/Renderer/Common/DrawHelpers.fs), and the [.NET parser bridge](../../Tests/Issie.Tests/VerilogCompiler.fs). Standalone fixtures avoid custom module/parameter-override branches that may use project I/O and editor dispatch.

## Experimental Results

**Measured.** Three fresh process runs per final configuration. The [matched-workload validation](verilog-fuzzer-architecture-results/matched-workloads.txt) compares the exported port and assignment text after normalizing whitespace. For these chain circuits, this checks the generated gate choices and named wiring. It does not compare internal object identities or imported drawing geometry.

| Runtime | Export match to .NET | Round-trip / FastSim | Workload time, ms (three runs) | Wall time, ms (three runs) |
|---|---|---|---|---|
| B: Existing Expecto MVP | Export-match check performed in the controlled harness below | 16/16 Expecto tests each time, including fixed and generated equivalence | 1404.9 / 1392.3 / 1361.3 | 3270.6 / 3365.3 / 3339.0 |
| B: Shared PoC under .NET | 11/11 each run | 11/11, 592 vectors each | 1293.7 / 1284.1 / 1271.8 | 1356.0 / 1342.7 / 1329.1 |
| A: Shared PoC in hidden Electron renderer | 11/11 each run | 11/11, 592 vectors each | 185.3 / 150.1 / 151.5 | 500.1 / 455.2 / 465.5 |
| Fable/Node with bootstrap shim | 11/11 each run | 0/11, 0 vectors; DOM dependency during sheet construction | 133.2 / 132.5 / 132.6 (incomplete) | 276.9 / 261.9 / 278.7 (exit 1) |

**Measured.** Bare Node first failed on `window.issieBridge` initialization. With bootstrap data supplied, the actual exports matched, but imported sheet building raised `ReferenceError: document is not defined`. A separate [DOM trace](verilog-fuzzer-architecture-results/node-dom-trace.txt) located `getTextWidthInPixels` through symbol construction. Neither incomplete Node observation is used as a speed comparison. The Electron result proves feasibility in an isolated renderer with the real preload. It does not prove menu integration, live model compatibility, app packaging or behaviour under a busy UI.

**Measured.** The common harness's internal timer measures generation through comparison, including parser subprocess costs in B and diagnostic printing. Outer wall time is process invocation through exit. For the matched .NET PoC runs, wall minus internal time was 57.3–62.3 ms; for Electron it was 305.1–314.8 ms. This residual includes runtime startup, module loading, output capture and teardown. Electron separately reported 27.6–29.2 ms from main-harness initialization to `app.whenReady()`, a narrower measure than total startup. The Expecto timer measures its registered test work and its wall residual also includes runner startup and summary reporting.

**Measured.** Build commands were timed separately. Existing .NET MVP builds with restore disabled took 9.385 / 1.890 / 1.856 s. The shared .NET PoC's warm build checks took 1.476 / 1.435 / 1.362 s. Fable took 32.664 s for the first successful full compilation after correcting the project inputs and 25.743 s after the final Fable entry changes, then 0.555 / 0.547 s for up-to-date checks that skipped compilation. Final webpack bundles took 1.450 / 1.423 / 1.437 s. These are observed build states with dependencies already installed; they are not an apples-to-apples clean build benchmark.

Raw captures include successful runs, intermediate failures, independent timings, and [before](verilog-fuzzer-architecture-results/git-before.txt) and [after](verilog-fuzzer-architecture-results/git-after.txt) status snapshots for existing local paths. Initial obstacles included Windows sandbox path enumeration during Fable compilation (successful outside the sandbox), a missing webpack CLI (used the installed API), `ELECTRON_RUN_AS_NODE=1`, and an Electron console-event callback change in the PoC. Initial Node runs also exposed that the default Fable entry point did not propagate its return value as the process exit code; the final Node launcher propagates the reported result.

## Comparative Analysis

**Measured.** On the matched harness, Electron had lower workload and end-to-end times in all three runs. Electron had higher startup/teardown overhead. The measurement compares today's complete paths, including the .NET per-file parser bridge. It does not isolate FastSim throughput or prove that JS is intrinsically faster. A long-lived .NET parser bridge could change the comparison; it was not prototyped here.

**Source.** .NET fits the existing Expecto and CLI workflow and can invoke an external simulator with a normal process API. It requires a plan for installing and versioning external tools and handling process I/O, timeouts and custody of artifacts. The isolated Electron renderer cannot directly start an OS process. Doing that from the app would require an explicit main-process or external-runner boundary. The existing [main-process build tools](../../src/Main/Bridge.fs#L655) are a useful boundary example, but they do not provide a general external-simulator runner. Neither architecture ran an external Verilog simulator in these trials.

**Source.** The PoC has high production-code reuse in both runtimes. .NET additionally reuses the existing test runner and needs fewer host components. Electron tests the real JavaScript execution path and can diagnose platform-specific differences. Its automation requires an Electron executable, renderer harness or app entry point, and build/launch tooling.

## Recommendation

Use standalone .NET as the primary FYP development and automation architecture, retaining the current MVP, its reproducible failure reporting and the straightforward boundary for external simulation. Keep the Electron PoC as a cross-runtime smoke test and as evidence that an in-app execution path is feasible. If campaign speed becomes a bottleneck, profile the .NET parser boundary before committing to either a persistent Node bridge or Electron as the primary runner. If the deliverable requires interactive use inside Issie, agree on that requirement and validate the actual app entry point separately.

## Limitations

- Three runs on one Windows workstation and one bounded corpus. No performance extrapolation to sequential designs, wider data, larger networks or concurrent campaigns.
- Gate chains, one-bit ports, one output, standalone sheets and cycle-zero behaviour. Cross-sheet dependencies, parameter overrides, layout parity, and independent simulator agreement are open.
- .NET and Electron do not use the same parser process model. No controls for cold filesystem caches, process scheduling or JIT behaviour; build and runtime figures describe this session only.
- Electron used a hidden renderer and the existing preload with a bootstrap-only main process. The full Issie lifecycle, UI responsiveness, worker isolation and headless CI behaviour are open.
- Bare Node would need a deliberate host-independent sheet-construction/measurement seam or a DOM-capable host. The experiment leaves this boundary unchanged.

## Questions for Tom Clarke

1. Is the FYP deliverable primarily a reproducible CLI/CI fuzzer, or must it also be launchable inside Issie?
2. Should Electron coverage be a cross-runtime smoke test or part of every campaign run?
3. What should serve as the independent oracle, and which Verilog dialect, simulator and tool version should be pinned?
4. Is per-file Node startup acceptable for the target campaign size, or should a persistent bridge be the next experiment?
5. Should seeded cross-runtime reproducibility be enforced via a versioned PRNG contract, a saved circuit manifest, or both?
