# Issie Verilog Fuzzer MVP · Milestone A

2026-11-19 · Windows x64 · `master`，HEAD `26cbdec48efa6619d908883da95b9b84fb1fc799`（Issie v6.3.12）。基准对应当前工作树，包含尚未提交的 MVP。环境为 Windows PowerShell 5.1、.NET SDK 10.0.403、Node.js 26.13.0、npm 11.20.0、Nearley 2.20.1、Moo 0.5.3。

## MVP 与架构

[VerilogFuzzer.fs](../../../Tests/Issie.Tests/VerilogFuzzer.fs) 复用 `CanvasBuilder` 生成固定 AND 和 10 个可复现的 1-bit 组合电路。生成器把 AND、OR、XOR、NOT 组成 1–10 个门的无环链，Test ID 为 1–10，Seed 为 5001–5010。每个生成用例都有独立的 Expecto 结果。

`CanvasState` → `Simulator.startCircuitSimulation` → `Verilog.getVerilog`（`ForSynthesis + Release`）→ `VerilogCompiler.parseVerilog`（Node `run_parser.mjs` / Nearley / JSON）→ `ErrorCheck.getSemanticErrors` → `SheetCreator.createSheet` → 导入后的 `CanvasState`。`roundTrip` 保留导出、语法、解析桥接、语义及建图阶段的诊断。导入成功后，FastSim 按端口名和位宽匹配两边的 I/O，在第 0 步穷举输入向量并比较输出，包括固定 AND 的 4 种输入组合。输出不一致时报告 Test ID、Seed、输入向量和两侧输出。

## 三个兼容性问题

历史诊断取自修复前的调用记录；本轮执行的是当前修复后的测试。

| 问题 | 最小已观察复现与原始错误 | 根因及修复前后行为 | 独立回归验证 |
|---|---|---|---|
| 顶层端口缺少 `bit` | 固定双输入 AND 在 Release 导出中首先遇到 `input clk;`。Nearley 报 `Unexpected token "clk" at line 7 col 7.`，下一行是 `Expected: 'bit'`。 | Importer 的 `INPUT_DECL` / `OUTPUT_DECL` 要求显式 `bit`。`Verilog.fs` 的 `fastOutputDefinition` 和 `getMainHeader` 改为生成 `input bit` / `output bit`，保留标量或向量位宽。首个解析阻塞消失，测试进入语义检查。原修复同时更新了 `VerilogOutput.fs` 和 `VerilogFuzzer.fs` 的断言。 | 本轮新增 `synthesis declares scalar and vector ports with bit`，直接检查标量和 4-bit 输入、输出。现有 `VerilogCompiler` 负例独立确认缺少 `bit` 会被拒绝。 |
| 组合电路多余的 `clk` | 同一固定 AND 在端口已有 `bit` 后可解析，但语义检查报 `Variable 'clk' is defined as an input port but is not used`。 | `Verilog.fs` 的 `getMainHeader` 原先对 Release 无条件生成时钟。现在只有 `FastSimulation.FClockedComps` 非空时才同时生成 `clk` 端口和声明。组合 AND 只导出 `A`、`B`、`Y` 并通过建图，时序电路继续声明时钟。原修复同时更新了 `VerilogOutput.fs` 和 `VerilogFuzzer.fs`。 | 本轮新增 `combinational synthesis omits the clock port`，直接检查模块头和全文无 `clk`。现有混合时序电路测试检查头部和 `input bit clk;`，防止无条件移除。 |
| 1-bit NOT 输出裸 `!` | 最小已观察的生成失败为 Test ID 2、Seed 5002，首条赋值为 `assign G1 = ! A;`。原始错误为 `Unexpected token "!" at line 13 col 13.`，下一行是 `Expected: '(', {OPERATOR}, {NUMBER};, '{', {IDENTIFIER}`。 | Importer 的该一元表达式规则接受前缀 `~`，拒绝裸前缀 `!`。`Verilog.fs` 仅将单比特 `Not` 的导出改为 `assign G1 = ~ A;`。`!` 是归约到一位的逻辑非，`~` 是逐位取反，两者在此一位输入上等效。改后 Seed 5002 及其他八个同类失败通过。 | 现有 `VerilogOutput` 的 `gate logic.Not` 独立断言 `~` 输出及输入 0 和 1 的结果，生成用例另经真实 Nearley 和 FastSim 验证。本轮保留原测试。 |

源码定位：[Exporter](../../../src/Renderer/VerilogComponent/Verilog.fs)、[Importer 语法](../../../src/Renderer/VerilogComponent/VerilogGrammar.ne)、[导出回归](../../../Tests/Issie.Tests/VerilogOutput.fs)、[导入回归](../../../Tests/Issie.Tests/VerilogCompiler.fs)。

## Git 审查

[开工前状态](git-before.txt) 记录 HEAD、分支、37 个 tracked 修改、2 个 untracked 文件和空暂存区。MVP 范围包括 `Verilog.fs`、测试注册与编译顺序、`VerilogOutput.fs` 和新增的 `VerilogFuzzer.fs`。[MVP diff 快照](mvp.diff) 包含这些路径及本轮补的两条测试。

开工前已有独立于 MVP 的 `paket.lock` 变动（框架 restriction 收窄至 `net10.0`）、`test/output/semantic` 与 `test/output/valid` 的生成 JSON 各 16 个，以及未跟踪的 `README.zh-CN.md`。JSON 包含解析数据变化，不能一概视为换行或格式变化；这些路径均保留原样，未纳入 MVP diff。本轮只补测试和报告证据，生产代码无新增改动，未暂存或提交。

## 测试记录

| 范围与日志 | 已运行 | 通过 | 失败 | 异常 | 忽略 | 退出码 | Expecto 用时 | 命令总耗时 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| [VerilogFuzzer](VerilogFuzzer.txt) | 16 | 16 | 0 | 0 | 0 | 0 | 1.399 s | 13.224 s |
| [VerilogOutput](VerilogOutput.txt) | 47 | 47 | 0 | 0 | 0 | 0 | 0.412 s | 7.361 s |
| [VerilogCompiler](VerilogCompiler.txt) | 13 | 13 | 0 | 0 | 0 | 0 | 12.250 s | 19.311 s |
| [完整 Issie.Tests](Full.txt) | 904 | 904 | 0 | 0 | 2 | 0 | 57.114 s | 64.081 s |

完整套件包含两项默认忽略的可选性能基准，分别是 `RamBenchmark.benchmark` 和 `SimBenchmark.build and run`，启用条件为 `ISSIE_BENCH`。完整日志中的 `excbuftest` 错误行是 `ExceptionBuffer` 用例故意生成的诊断。四次测试都在清除 `CI` 后运行，包含依赖 Node 的用例。日志保留测试输出、退出码和命令耗时，已移除终端颜色控制符。

在 Windows PowerShell 中，从仓库根目录复跑：

```powershell
Set-Location 'C:\Users\Administrator\Desktop\cw\fyp\issie'
Remove-Item Env:CI,Env:ISSIE_UPDATE_GOLDEN,Env:ISSIE_BENCH -ErrorAction SilentlyContinue

dotnet run --project Tests/Issie.Tests -c Release -- --filter Issie.VerilogFuzzer --summary
dotnet run --project Tests/Issie.Tests -c Release -- --filter Issie.VerilogOutput
dotnet run --project Tests/Issie.Tests -c Release -- --filter Issie.VerilogCompiler
dotnet run --project Tests/Issie.Tests -c Release
```

## 已知限制

- 生成范围是单 sheet、单输出、1-bit、链式组合逻辑。当前行为比较不覆盖多位、时序、存储器、任意拓扑或跨 sheet 参数覆盖。
- 导入与等价性使用仓库自己的实现。外部 Verilog 工具和 FPGA 流程未验证。应用的 Yosys 路径当前使用未带 `-sv` 的 `read_verilog`，板卡 Release PCF 仍提供 `clk` 约束。新导出文本在实际工具链中的兼容性仍需单独查证。
- [Tests/README.md](../../../Tests/README.md) 的部分旧计数与当前实测有出入。本报告以 Expecto 摘要为准。
