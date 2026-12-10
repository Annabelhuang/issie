# 01 · Choosing a generator

[Prototype](../../../experiments/verilog-fuzzer-architecture/size-study.fsx) uses the pinned FsCheck 2.16.6 DLL from Paket. Run `dotnet fsi experiments/verilog-fuzzer-architecture/size-study.fsx` after `dotnet paket restore`. Each arm used the same replay pair (1489,701), 1,000 circuits, two primary inputs, equiprobable binary AND/OR/XOR, two independent uniform draws from earlier signals per gate, final gate as the output. Both runs passed all 1,000 legal-wiring properties. These checks concern the generator representation only.

| Gate count | Uniform probability | Uniform observed | Stop probability | Stop observed |
|---:|---:|---:|---:|---:|
| 1 | 10% | 100 | 25.000% | 251 |
| 2 | 10% | 81 | 18.750% | 207 |
| 3 | 10% | 98 | 14.063% | 138 |
| 4 | 10% | 102 | 10.547% | 114 |
| 5 | 10% | 101 | 7.910% | 68 |
| 6 | 10% | 105 | 5.933% | 51 |
| 7 | 10% | 91 | 4.449% | 39 |
| 8 | 10% | 109 | 3.337% | 28 |
| 9 | 10% | 97 | 2.503% | 36 |
| 10 | 10% | 116 | 7.508% | 68 |

At cap 10 all surviving runs stop. Uniform yielded 660 circuits with a gate driving two distinct gates, and 440 with two distinct join inputs sharing a gate ancestor. Stop-at-25% yielded 360 and 191 respectively. These counts include gates outside the final output cone. For example, the first stopped circuit wired `g2=A XOR B; g3=A AND g2`, with no gate fork. The first uniform circuit (7 gates) sent g2 to g3 and g4, with no shared-gate-ancestor join. The second uniform circuit (7 gates) reused its first gate on both a direct path and a path through two AND gates into an OR. The script prints the actual connections.

[Repository properties](../../../Tests/Issie.Tests/Properties.fs) combine Expecto with custom arbitrary instances, recursive size reduction and an independent reference. Size bounds recursion, while explicit weighted choices control the histogram. Replay fixes the random stream for a pinned implementation. A shrink candidate could replace a gate by a width-compatible earlier driver, reconnect consumers, prune unused nodes, and rerun legality and the same failure predicate. A general list shrink can leave dangling indices. The prototype uses a generator without shrinking. [FsCheck generators and shrinkers](https://fscheck.github.io/FsCheck/TestData.html) · [FsCheck test runner](https://fscheck.github.io/FsCheck/RunningTests.html)

| Approach | Integration and evidence |
|---|---|
| Fixed templates | Existing Electron runner and reference answers. Each new topology requires a builder. Keep as controls. |
| FsCheck directly | Executable legality property, replay and distributions under .NET. Driving the Electron parser would require a process/serialization boundary or a Fable-compatible port of the runner. |
| Custom generator with existing runner | Select this for end-to-end work. Materialize a CanvasState with CanvasBuilder, then reuse the same original FastSim, synthesis exporter, parser, importer and named-output comparisons in Program.fs. Save the graph, stimulus and seed alongside HDL. |

The 25% rule is a candidate for the integrated experiment. Neither the prototype's legality property nor its frequency counts establish behavioural equivalence.
