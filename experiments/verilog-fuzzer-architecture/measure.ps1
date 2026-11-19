param(
    [ValidateSet('DotNet', 'Node', 'NodeRun', 'Electron')]
    [string] $Runtime = 'DotNet',
    [int] $Repeats = 3
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$results = Join-Path $root 'docs/dev/verilog-fuzzer-architecture-results'
$plainUtf8 = [Text.UTF8Encoding]::new($false)
$script:hasFailure = $false
New-Item -ItemType Directory -Force $results | Out-Null

function Measure-Run($Name, $Program, $Arguments) {
    for ($index = 1; $index -le $Repeats; $index++) {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        # Capture stdout and stderr without PowerShell turning native stderr into a terminating error.
        $ErrorActionPreference = 'Continue'
        $output = @(& $Program @Arguments 2>&1 | ForEach-Object { $_.ToString() })
        $code = $LASTEXITCODE
        if ($code -ne 0) { $script:hasFailure = $true }
        $watch.Stop()
        $header = "COMMAND: $Program $($Arguments -join ' ')"
        $footer = 'EXIT={0} WALL_MS={1:F3}' -f $code, $watch.Elapsed.TotalMilliseconds
        $output = $output | ForEach-Object { $_ -replace '\x1b\[[0-?]*[ -/]*[@-~]', '' }
        [IO.File]::WriteAllLines((Join-Path $results "$Name-$index.txt"), [string[]](@($header) + $output + @($footer)), $plainUtf8)
        Write-Output "$Name/$index $footer"
    }
}

Push-Location $root
try {
    Remove-Item Env:CI -ErrorAction SilentlyContinue
    switch ($Runtime) {
        DotNet {
            Measure-Run 'dotnet-mvp-build' 'dotnet' @('build', 'Tests/Issie.Tests', '-c', 'Release', '--no-restore', '-v', 'quiet')
            Measure-Run 'dotnet-mvp-run' 'dotnet' @('Tests/Issie.Tests/bin/Release/net10.0/Issie.Tests.dll', '--filter', 'Issie.VerilogFuzzer', '--summary')
            Measure-Run 'dotnet-poc-build' 'dotnet' @('build', 'experiments/verilog-fuzzer-architecture', '-c', 'Release', '--no-restore', '-v', 'quiet')
            Measure-Run 'dotnet-poc-run' 'dotnet' @('experiments/verilog-fuzzer-architecture/bin/Release/net10.0/Architecture.dll')
        }
        Node {
            Measure-Run 'fable-compile' 'dotnet' @('fable', 'experiments/verilog-fuzzer-architecture', '-o', 'build-fable/fuzzer-architecture', '-e', '.fs.js', '--noRestore')
            Measure-Run 'webpack-bundle' 'node' @('experiments/verilog-fuzzer-architecture/bundle.cjs')
            Measure-Run 'fable-node-run' 'node' @('experiments/verilog-fuzzer-architecture/node.cjs')
        }
        NodeRun {
            Measure-Run 'fable-node-run' 'node' @('experiments/verilog-fuzzer-architecture/node.cjs')
        }
        Electron {
            Remove-Item Env:ELECTRON_RUN_AS_NODE -ErrorAction SilentlyContinue
            Measure-Run 'fable-electron-run' 'node_modules/electron/dist/electron.exe' @('experiments/verilog-fuzzer-architecture/electron.cjs')
        }
    }
} finally {
    Pop-Location
}
if ($script:hasFailure) { exit 1 }
