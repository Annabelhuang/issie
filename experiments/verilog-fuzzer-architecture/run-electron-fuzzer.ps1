[CmdletBinding(DefaultParameterSetName = 'Baseline')]
param(
    [Parameter(ParameterSetName = 'Baseline')]
    [switch] $Baseline,

    [Parameter(Mandatory, ParameterSetName = 'TiedAnd')]
    [switch] $TiedAnd,

    [Parameter(Mandatory, ParameterSetName = 'FixedFanOut')]
    [switch] $FixedFanOut,

    [Parameter(Mandatory, ParameterSetName = 'FixedReconvergent')]
    [switch] $FixedReconvergent,

    [Parameter(Mandatory, ParameterSetName = 'FixedDff')]
    [switch] $FixedDff,

    [Parameter(Mandatory, ParameterSetName = 'FixedDffChain')]
    [switch] $FixedDffChain,

    [Parameter(Mandatory, ParameterSetName = 'FixedCombDff')]
    [switch] $FixedCombDff,

    [Parameter(Mandatory, ParameterSetName = 'FixedMultiBitAnd')]
    [switch] $FixedMultiBitAnd,

    [Parameter(Mandatory, ParameterSetName = 'SequentialSingle')]
    [Parameter(Mandatory, ParameterSetName = 'SequentialRange')]
    [switch] $Sequential,
    [switch] $RegisterPair,

    [Parameter(Mandatory, ParameterSetName = 'SequentialSingle')]
    [Parameter(Mandatory, ParameterSetName = 'Single')]
    [int] $Seed,

    [Parameter(Mandatory, ParameterSetName = 'SequentialRange')]
    [Parameter(Mandatory, ParameterSetName = 'Range')]
    [int] $FirstSeed,

    [Parameter(Mandatory, ParameterSetName = 'SequentialRange')]
    [Parameter(Mandatory, ParameterSetName = 'Range')]
    [int] $LastSeed,

    [Parameter(Mandatory, ParameterSetName = 'Single')]
    [Parameter(Mandatory, ParameterSetName = 'Range')]
    [ValidateRange(1, 10)]
    [int] $GateCount,

    [Parameter(ParameterSetName = 'Single')]
    [Parameter(ParameterSetName = 'Range')]
    [switch] $FanOut,

    [Parameter(ParameterSetName = 'Single')]
    [Parameter(ParameterSetName = 'Range')]
    [switch] $Reconvergent,

    [Parameter(ParameterSetName = 'Single')]
    [Parameter(ParameterSetName = 'Range')]
    [switch] $MultiBit,

    [Parameter(ParameterSetName = 'Single')]
    [Parameter(ParameterSetName = 'Range')]
    [switch] $RandomCircuit,

    [ValidateSet('uniform','stop','fixed')]
    [string] $SizePolicy = 'stop',
    [ValidateRange(1,100)]
    [int] $StopPercent = 25,
    [ValidateRange(1,6)]
    [int] $InputCount = 2,
    [string] $Weights = '1,1,1,1,1,1',

    [Parameter(ParameterSetName = 'Single')]
    [Parameter(ParameterSetName = 'Range')]
    [ValidateSet(2, 3)]
    [int] $BitWidth,

    [Parameter(ParameterSetName = 'Single')]
    [switch] $InjectOutputMismatch,

    [Parameter(ParameterSetName = 'Single')]
    [switch] $InjectParseError,

    [ValidateRange(1, 2147483647)]
    [int] $TimeoutMs = 30000,

    [switch] $SkipBuild
)

$ErrorActionPreference = 'Stop'
$experiment = 'experiments/verilog-fuzzer-architecture'
$bundleDir = 'build-fable/fuzzer-architecture'

function Invoke-BuildStep($Tool, $ToolArguments) {
    & $Tool @ToolArguments
    if ($LASTEXITCODE -ne 0) { throw "$Tool failed with exit code $LASTEXITCODE" }
}

$config = @{ mode = 'baseline'; timeoutMs = $TimeoutMs }
if ($RegisterPair -and -not $Sequential) { throw '-RegisterPair requires -Sequential.' }
if ($TiedAnd) {
    $config.mode = 'tied-and'
} elseif ($PSCmdlet.ParameterSetName -eq 'FixedFanOut') {
    $config.mode = 'fixed-fan-out'
} elseif ($PSCmdlet.ParameterSetName -eq 'FixedReconvergent') {
    $config.mode = 'fixed-reconvergent'
} elseif ($PSCmdlet.ParameterSetName -eq 'FixedCombDff') {
    $config.mode = 'fixed-comb-dff'
} elseif ($PSCmdlet.ParameterSetName -eq 'FixedDffChain') {
    $config.mode = 'fixed-dff-chain'
} elseif ($PSCmdlet.ParameterSetName -eq 'FixedDff') {
    $config.mode = 'fixed-dff'
} elseif ($PSCmdlet.ParameterSetName -eq 'FixedMultiBitAnd') {
    $config.mode = 'fixed-multibit-and'
} elseif ($PSCmdlet.ParameterSetName -ne 'Baseline') {
    if ($PSCmdlet.ParameterSetName -in 'Single', 'SequentialSingle') { $FirstSeed = $LastSeed = $Seed }
    if ($FirstSeed -gt $LastSeed) { throw 'FirstSeed must be less than or equal to LastSeed' }
    $config += @{ firstSeed = $FirstSeed; lastSeed = $LastSeed; gateCount = $GateCount }
    if (($FanOut -and $Reconvergent) -or ($MultiBit -and ($FanOut -or $Reconvergent))) {
        throw 'Choose at most one of -FanOut, -Reconvergent and -MultiBit.'
    }
    if ($RandomCircuit) {
        if ($MultiBit -or $FanOut -or $Reconvergent) {
            throw 'RandomCircuit requires a separate generation mode.'
        }
        $config += @{sizePolicy = $SizePolicy; stopPercent = $StopPercent; inputCount = $InputCount; weights = [int[]]($Weights.Split(','))}
        $config.mode = 'random'
        if ($PSBoundParameters.ContainsKey('BitWidth')) {
            if (($PSBoundParameters.ContainsKey('SizePolicy') -and $SizePolicy -ne 'fixed') -or
                ($PSBoundParameters.ContainsKey('Weights') -and $Weights -ne '1,1,1,0,0,0') -or
                $InputCount -ne 2 -or $PSBoundParameters.ContainsKey('StopPercent')) {
                throw 'Wide circuits use two inputs, a fixed size and equal AND/OR/XOR weights.'
            }
            if ($GateCount -lt 4) { throw 'Wide circuits need at least four gates for the split/join pair.' }
            $config.mode = 'random-wide'
            $config.bitWidth = $BitWidth
            $config.inputCount = 2
            $config.sizePolicy = 'fixed'
            $config.weights = @(1,1,1,0,0,0)
        }
    } elseif ($Sequential) {
        $config.mode = if ($RegisterPair) { 'register-pair' } else { 'seeded-sequential' }
    } elseif ($MultiBit) {
        if ($BitWidth -notin 2, 3 -or $GateCount -ne 3) {
            throw '-MultiBit requires -BitWidth 2 or 3 and -GateCount 3.'
        }
        $config.mode = 'seeded-multibit'
        $config.bitWidth = $BitWidth
    } elseif ($PSBoundParameters.ContainsKey('BitWidth')) {
        throw '-BitWidth requires -MultiBit.'
    } elseif ($Reconvergent) {
        if ($GateCount -lt 4) { throw 'Reconvergence requires at least 4 gates: one fork, two branches and one join.' }
        $config.mode = 'seeded-reconvergent'
    } elseif ($FanOut) {
        if ($GateCount -lt 3) { throw 'Fan-out requires at least 3 gates: one source and two downstream gates.' }
        $config.mode = 'seeded-fan-out'
    } else {
        $config.mode = 'seeded'
    }
}

if ($InjectOutputMismatch -and $InjectParseError) {
    throw 'Choose either -InjectOutputMismatch or -InjectParseError.'
}
if ($InjectOutputMismatch -or $InjectParseError) {
    if (-not $Reconvergent -or $Seed -ne 5006 -or $GateCount -ne 6) {
        throw 'Fault injection requires -Reconvergent -Seed 5006 -GateCount 6.'
    }
    $config.injectOutputMismatch = [bool] $InjectOutputMismatch
    $config.injectParseError = [bool] $InjectParseError
}

$previousNodeMode = $env:ELECTRON_RUN_AS_NODE
$previousConfig = $env:ISSIE_FUZZER_CONFIG
Push-Location (Join-Path $PSScriptRoot '../..')
try {
    if (-not $SkipBuild) {
        Invoke-BuildStep node @("$experiment/prepare.cjs")
        New-Item -ItemType Directory -Force $bundleDir | Out-Null
        Invoke-BuildStep dotnet @('restore', $experiment)
        Invoke-BuildStep dotnet @('fable', $experiment, '-o', $bundleDir, '-e', '.fs.js', '--noRestore', '--noCache')
        Invoke-BuildStep node @("$experiment/bundle.cjs")
    }
    if (-not (Test-Path "$bundleDir/poc.bundle.cjs" -PathType Leaf)) {
        throw 'Electron bundle missing. Run without -SkipBuild first.'
    }

    Remove-Item Env:ELECTRON_RUN_AS_NODE -ErrorAction SilentlyContinue
    $env:ISSIE_FUZZER_CONFIG = $config | ConvertTo-Json -Compress
    & node node_modules/electron/cli.js "$experiment/electron.cjs"
    exit $LASTEXITCODE
} finally {
    $env:ELECTRON_RUN_AS_NODE = $previousNodeMode
    $env:ISSIE_FUZZER_CONFIG = $previousConfig
    Pop-Location
}
