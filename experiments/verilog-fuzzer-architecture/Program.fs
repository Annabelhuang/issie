module ArchitectureExperiment

open CommonTypes
open SimGraphTypes
open SimTypes
#if FABLE_COMPILER
open Fable.Core
open Fable.SimpleJson

// The application's Emit bindings insert imports relative to a Renderer source file.
// The experiment entry is outside that tree, so bind the same JS exports explicitly.
[<Import("parseFromFile", "../../src/Renderer/VerilogComponent/parser.js")>]
let private parseWithNearley (_: string) : string = jsNative

[<Import("fix", "../../src/Renderer/VerilogComponent/parser.js")>]
let private fixNearleyAst (_: string) : string = jsNative

type private ParserEnvelope =
    { Result: string option; Error: string option; NewLinesIndex: int array option }
#endif

let private project =
    { ProjectPath = ""; OpenFileName = ""; WorkingFileName = Some ""; LoadedComponents = [] }

let private parse source =
#if FABLE_COMPILER
    let output = parseWithNearley source |> Json.parseAs<ParserEnvelope>
    match output.Result, output.Error with
    | Some result, None ->
        let ast = result |> fixNearleyAst |> Json.parseAs<VerilogTypes.VerilogInput>
        Ok (ast, output.NewLinesIndex |> Option.defaultValue [||] |> Array.toList)
    | _, Some error -> Error error
    | _ -> Error "Parser returned neither an AST nor an error"
#else
    DotNetParser.parseVerilog source
#endif

let private start name canvas =
    let sheet = CanvasBuilder.makeLdc name None canvas
    match Simulator.startCircuitSimulation 40 name canvas [ sheet ] with
    | Ok sim -> sim
    | Error error -> failwithf "%s: %A" name error.ErrType

let private signature ports =
    ports |> List.map (fun (_, ComponentLabel label, width) -> label, width) |> List.sort

let private evaluate (sim: SimulationData) vector =
    for cid, ComponentLabel label, width in sim.Inputs do
        let data = NumberHelpers.convertBigintToFastData width (Map.find label vector)
        FastExtract.changeInput cid (IData data) 0 sim.FastSim
    sim.Outputs
    |> List.map (fun (cid, ComponentLabel label, _) ->
        match FastExtract.extractFastSimulationOutput sim.FastSim 0 (cid, []) (OutputPortNumber 0) with
        | IData data -> label, data.GetBigInt
        | IAlg _ -> failwithf "Algebraic output %s" label)
    |> Map.ofList

type private RunConfig =
    { mode: string
      firstSeed: int
      lastSeed: int
      gateCount: int
      bitWidth: int
      sizePolicy: string
      stopPercent: int
      inputCount: int
      weights: int array
      injectOutputMismatch: bool
      injectParseError: bool }

#if FABLE_COMPILER
[<Emit("typeof window.location === 'undefined' ? null : new URLSearchParams(window.location.search).get('fuzzer')")>]
let private readRendererConfig () : string = jsNative

[<Emit("JSON.stringify($0)")>]
let private stringify (_: obj) : string = jsNative
#endif

let private config () =
    let baseline =
        { mode = "baseline"; firstSeed = 0; lastSeed = 0; gateCount = 0; bitWidth = 1
          sizePolicy = "stop"; stopPercent = 25; inputCount = 2; weights = [|1;1;1;1;1;1|]
          injectOutputMismatch = false; injectParseError = false }
#if FABLE_COMPILER
    match readRendererConfig () with
    | null -> baseline
    | raw -> Json.parseAs<RunConfig> raw
#else
    baseline
#endif

type private Case =
    { Id: string
      Seed: int option
      GateCount: int
      Mode: string }

let private namedValues values =
    values |> Map.toArray |> Array.map (fun (port, value) -> {| port = port; value = string value |})

let private fixedMultiBitAndCanvas () : CanvasState =
    let a = CanvasBuilder.makeComp 1 0 1 (Input1(2, None)) "A"
    let b = CanvasBuilder.makeComp 2 0 1 (Input1(2, None)) "B"
    let gate = CanvasBuilder.makeComp 3 2 1 (NbitsAnd 2) "AND_GATE"
    let y = CanvasBuilder.makeComp 4 1 0 (Output 2) "Y"
    [ a; b; gate; y ],
    [ CanvasBuilder.conn a 0 gate 0; CanvasBuilder.conn b 0 gate 1; CanvasBuilder.conn gate 0 y 0 ]

let private fixedDffCanvas () : CanvasState =
    let d = CanvasBuilder.makeComp 1 0 1 (Input1(1, None)) "D"
    let flipFlop = CanvasBuilder.makeComp 2 1 1 DFF "DFF_STATE"
    let q = CanvasBuilder.makeComp 3 1 0 (Output 1) "Q"
    [ d; flipFlop; q ], [ CanvasBuilder.conn d 0 flipFlop 0; CanvasBuilder.conn flipFlop 0 q 0 ]

type private DffSample =
    { cycle: int
      tick: int
      phase: string
      d: int
      expectedQ: int
      originalQ: int
      importedQ: int }

let private checkDffTiming original imported record =
    let drive tick d (sim: SimulationData) =
        let (cid, _, width) = List.exactlyOne sim.Inputs
        FastExtract.changeInput cid (IData (NumberHelpers.convertBigintToFastData width (bigint (d: int)))) tick sim.FastSim
    let readQ tick (sim: SimulationData) =
        let (cid, _, _) = List.exactlyOne sim.Outputs
        match FastExtract.extractFastSimulationOutput sim.FastSim tick (cid, []) (OutputPortNumber 0) with
        | IData data -> int data.GetBigInt
        | IAlg _ -> failwith "Algebraic Q"
    let advance tick (sim: SimulationData) =
        match FastRun.runFastSimulation None tick sim.FastSim with
        | RunCompleted -> ()
        | RunStoppedAt actual -> failwithf "Expected to advance to tick %d, stopped at %d" tick actual
    let sample cycle tick phase d expected =
        let result =
            { cycle = cycle; tick = tick; phase = phase; d = d; expectedQ = expected
              originalQ = readQ tick original; importedQ = readQ tick imported }
        record result
        if result.originalQ <> expected || result.importedQ <> expected then
            failwithf "Cycle %d %s: D=%d, expected Q=%d, original Q=%d, imported Q=%d"
                cycle phase d expected result.originalQ result.importedQ

    let mutable captured = 0
    for tick, d in List.indexed [0; 1; 0; 1] do
        let cycle = tick + 1
        drive tick d original
        drive tick d imported
        sample cycle tick "before-edge" d captured
        advance cycle original
        advance cycle imported
        sample cycle cycle "after-edge" d d
        captured <- d

let private replaceG6Assignment replacement (source: string) =
    let expected = "assign G6 = G4 ^ G5;"
    let lines = source.Split('\n')
    let matches = lines |> Array.indexed |> Array.filter (fun (_, line) -> line.Trim() = expected)
    match matches with
    | [| index, line |] ->
        lines[index] <- line.Replace(expected, replacement)
        String.concat "\n" lines
    | _ -> failwithf "Expected exactly one '%s' assignment, found %d" expected matches.Length

let private runCase injection (config: RunConfig) testCase =
    let bitWidth = config.bitWidth
    let mutable randomDesign = None
    let wide = testCase.Mode = "random-wide"
    let stimulusSeed = (defaultArg testCase.Seed 0) ^^^ 13759
    let mutable stage = "generation"
    let mutable source = null
    let mutable fpgaSource = null
    let mutable variantSource = null
    let mutable vectors = 0
    let mutable mismatch: obj = null
    let mutable coverage: obj = null
    let mutable coverageMs = 0.
    let mutable fanOut = [||]
    let mutable referenceChecks = 0
    let mutable sensitiveOutputs = Set.empty
    let mutable reconvergence: obj = null
    let mutable outputVaries: obj = null
    let sequentialDesign =
        match testCase.Mode with
        | "register-pair" -> testCase.Seed |> Option.map SequentialCases.registerPair
        | "fixed-dff-chain" -> Some SequentialCases.chain
        | "fixed-comb-dff" -> Some SequentialCases.combDff
        | "seeded-sequential" -> testCase.Seed |> Option.map SequentialCases.generate
        | _ -> None
    let sequentialSamples = ResizeArray<SequentialCases.Sample>()
    let mutable sequentialWiring: obj = null
    let isDff = testCase.Mode = "fixed-dff"
    let dffSamples = ResizeArray<DffSample>()
    let mutable importedClockedComponents = [||]
    let isMultiBitAnd = testCase.Mode = "fixed-multibit-and"
    let isSeededMultiBit = testCase.Mode = "seeded-multibit"
    let isMultiBit = isMultiBitAnd || isSeededMultiBit
    let mutable gatePlan = []
    let mutable exportedDeclarations = [||]
    let mutable portWidths: obj = null
    let mutable spotChecks = []
    let vectorSamples = ResizeArray<_>()
    let isSeededReconvergent = testCase.Mode = "seeded-reconvergent"
    let isReconvergent = testCase.Mode = "fixed-reconvergent"
    let requiresFanOut = testCase.Mode = "fixed-fan-out" || testCase.Mode = "seeded-fan-out"

    let failure =
        try
            let canvas =
                match testCase.Mode, testCase.Seed with
                | ("random" | "random-wide"), Some seed ->
                    let design =
                        if wide then RandomCircuit.generateWide seed testCase.GateCount bitWidth
                        else RandomCircuit.generate seed testCase.GateCount config.sizePolicy config.stopPercent config.inputCount config.weights
                    randomDesign <- Some design
                    let generated = RandomCircuit.canvas bitWidth design
                    stage <- "legality"
                    match CanvasStateAnalyser.analyseState generated [] |> fst with
                    | Some error -> failwithf "%A" error.ErrType
                    | None -> generated
                | "fixed-dff-chain", _
                | "register-pair", Some _
                | "fixed-comb-dff", _
                | "seeded-sequential", Some _ -> SequentialCases.canvas (Option.get sequentialDesign)
                | "fixed-dff", _ -> fixedDffCanvas ()
                | "tied-and", _ ->
                    let a = CanvasBuilder.makeComp 1 0 1 (Input1(1, None)) "A"
                    let g = CanvasBuilder.makeComp 2 2 1 (GateN(And, 2)) "AND_GATE"
                    let y = CanvasBuilder.makeComp 3 1 0 (Output 1) "Y"
                    [a; g; y], [CanvasBuilder.conn a 0 g 0; CanvasBuilder.conn a 0 g 1; CanvasBuilder.conn g 0 y 0]
                | "fixed-multibit-and", _ -> fixedMultiBitAndCanvas ()
                | "seeded-multibit", Some seed ->
                    gatePlan <- MultiBitCases.generate seed
                    MultiBitCases.canvas bitWidth gatePlan
                | "fixed-reconvergent", _ -> FanOutCases.fixedReconvergentCanvas ()
                | "fixed-fan-out", _ -> FanOutCases.fixedCanvas ()
                | "seeded-reconvergent", Some seed -> FanOutCases.generateReconvergentCanvas seed testCase.GateCount
                | "seeded-fan-out", Some seed -> FanOutCases.generateCanvas seed testCase.GateCount
                | _, None -> Generator.fixedAndCanvas ()
                | _, Some seed -> Generator.generateCanvas seed testCase.GateCount

            stage <- "fan-out-wiring"
            fanOut <- FanOutCases.inspect canvas
            if testCase.Mode = "fixed-fan-out" || isReconvergent then
                let targets = if isReconvergent then [| "P", 0; "Q", 0 |] else [| "OR_GATE", 0; "XOR_GATE", 0 |]
                match fanOut with
                | [| branch |] when branch.gate = "T" && branch.port = 0
                                    && (branch.targets |> Array.map (fun target -> target.gate, target.port))
                                       = targets -> ()
                | _ -> failwithf "Expected T output 0 to drive %A" targets
            if isReconvergent then
                stage <- "reconvergence-wiring"
                reconvergence <- box (FanOutCases.checkReconvergence canvas)
            if isSeededReconvergent then
                stage <- "reconvergence-wiring"
                match FanOutCases.inspectReconvergence canvas with
                | Some topology -> reconvergence <- box topology
                | None -> failwith "Expected two different downstream gates to feed distinct inputs of an observable join"
            if requiresFanOut then
                let hasSeparateOutputs =
                    fanOut |> Array.exists (fun branch ->
                        let outputs = branch.targets |> Array.map (fun target -> target.outputs) |> Array.sort
                        outputs = [| [| "Y1" |]; [| "Y2" |] |])
                if not hasSeparateOutputs then
                    failwith "Expected the same gate output to drive two downstream gates leading to separate outputs"

            stage <- "original-simulation"
            let original = start "original" canvas
            stage <- "export"
            source <- Verilog.getVerilog Verilog.ForSynthesis original.FastSim Verilog.Release
            if isDff then
                fpgaSource <- Verilog.getVerilog Verilog.ForFpgaSynthesis original.FastSim Verilog.Release
            let escaped = source.Replace("\r", "").Replace("\n", "\\n")
            printfn "VERILOG %s %s" testCase.Id escaped

            if isMultiBit || isDff then
                stage <- "export-port-declarations"
                exportedDeclarations <-
                    source.Split('\n')
                    |> Array.map (fun line -> line.Trim())
                    |> Array.filter (fun line -> line.StartsWith("input ") || line.StartsWith("output "))
                let expected =
                    if isDff then [| "input bit D;"; "input bit clk;"; "output bit Q;" |]
                    else
                        let slice = $"[{bitWidth - 1}:0]"
                        [| $"input bit {slice} A;"; $"input bit {slice} B;"; $"output bit {slice} Y;" |]
                if Array.sort exportedDeclarations <> expected then
                    failwithf "Unexpected Verilog port declarations: %A" exportedDeclarations

            let importSource =
                match injection with
                | Some (_, replacement) ->
                    stage <- "fault-injection"
                    variantSource <- replaceG6Assignment replacement source
                    variantSource
                | None -> source

            stage <- "parse"
            let ast, lines =
                match parse importSource with
                | Ok parsed -> parsed
                | Error error -> failwith error

            stage <- "semantic-check"
            match ErrorCheck.getSemanticErrors ast lines VerilogTypes.NewVerilogFile project with
            | [] -> ()
            | errors -> failwithf "%A" (errors |> List.map (fun error -> error.Message))

            stage <- "sheet-build"
            // Standalone cases do not perform editor actions for custom instances or parameter overrides.
            let importedCanvas = SheetCreator.createSheet ast project Unchecked.defaultof<_> ignore
            if isDff then
                importedClockedComponents <-
                    fst importedCanvas
                    |> List.choose (fun comp ->
                        match comp.Type with
                        | DFF | Register _ -> Some {| label = comp.Label; componentType = sprintf "%A" comp.Type |}
                        | _ -> None)
                    |> List.toArray
            stage <- "imported-simulation"
            let imported = start "imported" importedCanvas

            stage <- "port-signature"
            let inputs = signature original.Inputs
            let outputs = signature original.Outputs
            let importedInputs, importedOutputs = signature imported.Inputs, signature imported.Outputs
            if isMultiBit then
                let describe ports =
                    ports |> List.map (fun (port, width) -> {| port = port; width = width |}) |> List.toArray
                portWidths <- box {| originalInputs = describe inputs; originalOutputs = describe outputs
                                     importedInputs = describe importedInputs; importedOutputs = describe importedOutputs |}
                if inputs <> [ "A", bitWidth; "B", bitWidth ] || outputs <> [ "Y", bitWidth ] then
                    failwithf "Expected %d-bit ports A, B and Y" bitWidth
            elif inputs |> List.exists (fun (_, width) -> width <> (if wide then bitWidth else 1)) then
                failwith "Expected one-bit inputs"
            if importedInputs <> inputs || importedOutputs <> outputs then
                failwithf "Port signature mismatch: original %A / %A; imported %A / %A" inputs outputs importedInputs importedOutputs

            if isReconvergent &&
                (inputs <> [ "A", 1; "B", 1; "C", 1; "D", 1 ] || signature original.Outputs <> [ "Y", 1 ]) then
                failwith "Expected one-bit inputs A, B, C, D and one-bit output Y"

            match sequentialDesign with
            | Some design ->
                stage <- "sequential-wiring"
                let expectedInputs = design.Inputs |> List.sort |> List.map (fun name -> name, 1)
                let expectedOutputs = design.Registers |> List.map (fun (name, _) -> name, 1) |> List.sort
                if inputs <> expectedInputs || outputs <> expectedOutputs then
                    failwithf "Unexpected sequential ports: %A / %A" inputs outputs
                if not design.RegisterPair then
                    sequentialWiring <- box {| original = SequentialCases.inspect design original
                                               imported = SequentialCases.inspect design imported |}
                stage <- "timing-comparison"
                SequentialCases.checkTiming design original imported (fun sample ->
                    sequentialSamples.Add sample
                    referenceChecks <- referenceChecks + 2 * sample.outputs.Length
                    if sample.outputs |> Array.exists (fun row -> row.original <> row.expected || row.imported <> row.expected) then
                        mismatch <- box sample)
            | None when isDff ->
                if inputs <> [ "D", 1 ] || outputs <> [ "Q", 1 ] then
                    failwithf "Expected just data input D and output Q; got %A / %A" inputs outputs
                stage <- "timing-comparison"
                checkDffTiming original imported (fun sample ->
                    dffSamples.Add sample
                    referenceChecks <- referenceChecks + 2
                    if sample.originalQ <> sample.expectedQ || sample.importedQ <> sample.expectedQ then
                        mismatch <- box sample)
            | None ->
                stage <- "vector-comparison"
                let observe, report = ComponentCoverage.observer canvas original
                let inputOrder = if isReconvergent || isMultiBit then List.rev inputs else inputs
                let layout, inputBits =
                    inputOrder |> List.mapFold (fun offset (label, width) -> (label, offset, width), offset + width) 0
                let vectorCount = 1 <<< inputBits
                // Sorted inputs put A at bit 0, so consecutive even/odd vectors differ only in A.
                if requiresFanOut && fst (List.head inputs) <> "A" then
                    failwith "Expected A as the first input"
                let mutable aLow = Map.empty
                let mutable seenOutput = Set.empty
                let patterns =
                    if wide then
                        let rng = System.Random(stimulusSeed)
                        let mask = (1 <<< bitWidth) - 1
                        [0; mask; mask <<< bitWidth; vectorCount - 1] @ [for _ in 1..8 -> rng.Next(vectorCount)]
                    else [0 .. vectorCount - 1]
                for pattern in patterns do
                    let vector =
                        layout
                        |> List.map (fun (label, offset, width) ->
                            label, bigint ((pattern >>> offset) &&& ((1 <<< width) - 1)))
                        |> Map.ofList
                    let before, after = evaluate original vector, evaluate imported vector
                    vectors <- vectors + 1
                    let sampleStart = TimeHelpers.getTimeMs ()
                    observe 0
                    coverageMs <- coverageMs + (TimeHelpers.getTimeMs () - sampleStart)
                    if isSeededReconvergent || isSeededMultiBit then seenOutput <- Set.add before["Y"] seenOutput
                    if requiresFanOut then
                        if (pattern &&& 1) = 0 then aLow <- before
                        else
                            for KeyValue(port, value) in before do
                                if aLow[port] <> value then sensitiveOutputs <- Set.add port sensitiveOutputs

                    let expected =
                        match testCase.Mode with
                        | "random" | "random-wide" -> Some (RandomCircuit.expected (Option.get randomDesign) vector)
                        | "fixed-reconvergent" -> Some (FanOutCases.reconvergentExpected vector)
                        | "fixed-fan-out" -> Some (FanOutCases.fixedExpected vector)
                        | "fixed-multibit-and" -> Some (Map [ "Y", vector["A"] &&& vector["B"] ])
                        | "baseline" when testCase.Id = "fixed-and" -> Some (Map [ "Y", vector["A"] &&& vector["B"] ])
                        | "seeded-multibit" -> Some (MultiBitCases.expected gatePlan vector)
                        | _ -> None
                    if isMultiBitAnd && vector["B"] = 3I && (vector["A"] = 1I || vector["A"] = 2I) then
                        spotChecks <-
                            {| inputs = namedValues vector
                               original = string before["Y"]
                               imported = string after["Y"]
                               expected = string (Map.find "Y" (Option.get expected)) |} :: spotChecks
                    if isMultiBitAnd || testCase.Id = "fixed-and" || randomDesign.IsSome then
                        vectorSamples.Add
                            {| inputs = namedValues vector
                               outputs = (Option.get expected) |> Map.toArray |> Array.map (fun (port, value) ->
                                   {| port = port; expected = string value; original = string before[port]; imported = string after[port] |}) |}
                    referenceChecks <- referenceChecks + (expected |> Option.map (fun values -> 2 * values.Count) |> Option.defaultValue 0)
                    if before <> after || (expected |> Option.exists (fun value -> before <> value || after <> value)) then
                        let outputs =
                            before |> Map.toArray |> Array.choose (fun (port, originalValue) ->
                                let importedValue = Map.find port after
                                let reference = expected |> Option.map (Map.find port)
                                if originalValue = importedValue && (reference |> Option.forall ((=) originalValue)) then None
                                else
                                    let width = Map.find port (Map.ofList outputs)
                                    let differingBits =
                                        [| for bit in 0 .. width - 1 do
                                               let mask = 1I <<< bit
                                               let originalBit, importedBit = originalValue &&& mask, importedValue &&& mask
                                               if originalBit <> importedBit ||
                                                  (reference |> Option.exists (fun value -> (value &&& mask) <> originalBit)) then
                                                   yield bit |]
                                    Some {| port = port
                                            differingBits = differingBits
                                            original = string originalValue
                                            imported = string importedValue
                                            expected = reference |> Option.map string |> Option.toObj |})
                        mismatch <- box {| inputs = namedValues vector; outputs = outputs |}
                        failwithf "Behaviour mismatch: %A -> %A / %A (expected %A)" vector before after expected
                let measured = report ()
                coverage <- box measured
                if testCase.Id = "fixed-and" || testCase.Mode = "tied-and" then
                    let gate = measured.instances |> Array.find (fun row -> row.label = "AND_GATE")
                    let expected = if testCase.Mode = "tied-and" then [|"00"; "11"|] else [|"00"; "01"; "10"; "11"|]
                    if gate.seen <> expected || gate.theoretical <> 4 then failwithf "Incorrect AND coverage %A" gate
                match injection with
                | Some (label, _) ->
                    stage <- "fault-injection-verification"
                    failwithf "Variant %s unexpectedly completed all comparisons" label
                | None -> ()
                if isSeededMultiBit then
                    outputVaries <- box (seenOutput.Count > 1)
                elif isSeededReconvergent then
                    outputVaries <- box (Set.contains 0I seenOutput && Set.contains 1I seenOutput)
                if requiresFanOut && sensitiveOutputs <> Set.ofList [ "Y1"; "Y2" ] then
                    stage <- "fan-out-observability"
                    failwithf "Expected A to affect both outputs independently; affected %A" sensitiveOutputs
            None
        with error ->
            Some (error.ToString())

    let passed = Option.isNone failure
    match failure with
    | None -> printfn "PASSED %s vectors=%d" testCase.Id vectors
    | Some error -> printfn "FAILED %s stage=%s vectors=%d %s" testCase.Id stage vectors error
#if FABLE_COMPILER
    let seed = testCase.Seed |> Option.map box |> Option.defaultValue null
    let result =
        {| id = testCase.Id
           seed = seed
           stimulusSeed = if wide then box stimulusSeed else null
           gateCount = randomDesign |> Option.map (fun d -> d.nodes.Length)
                       |> Option.defaultValue (sequentialDesign |> Option.map SequentialCases.gateCount |> Option.defaultValue testCase.GateCount)
           design = randomDesign |> Option.map box |> Option.toObj
           structure = randomDesign |> Option.map (RandomCircuit.structure >> box) |> Option.toObj
           registerCount = sequentialDesign |> Option.map (fun design -> design.Registers.Length) |> Option.defaultValue (if isDff then 1 else 0)
           registerDependency = not (isNull sequentialWiring) && (sequentialDesign |> Option.exists SequentialCases.hasRegisterDependency)
           sequentialStimuli =
               sequentialDesign |> Option.map (fun design ->
                   design.Stimuli |> List.map (fun values ->
                       List.zip design.Inputs values |> List.map (fun (port, value) -> {| port = port; value = value |}) |> List.toArray)
                   |> List.toArray) |> Option.defaultValue [||]
           registerTransitions =
               sequentialSamples.ToArray() |> Array.chunkBySize 2 |> Array.choose (fun pair ->
                   if testCase.Mode <> "register-pair" || pair.Length <> 2 then None
                   else
                       let q (s: SequentialCases.Sample) = (s.outputs |> Array.find (fun x -> x.port = "QE")).original
                       let pin name = (pair[0].inputs |> Array.find (fun x -> x.port = name)).value
                       Some {| oldQ = q pair[0]; en = pin "EN"; d = pin "D"; newQ = q pair[1] |})
           sequentialOutputChanged =
               passed && (sequentialSamples |> Seq.exists (fun sample -> sample.outputs |> Array.exists (fun output -> output.original <> 0)))
           bitWidth = bitWidth
           gatePlan = MultiBitCases.describe gatePlan
           passed = passed
           vectors = vectors
           stage = if passed then null else stage
           error = Option.toObj failure
           mismatch = mismatch
           coverage = coverage
           coverageSampleMs = coverageMs
           fanOut = fanOut
           reconvergence = reconvergence
           outputVaries = outputVaries
           referenceChecks = referenceChecks
           timingSamples = if Option.isSome sequentialDesign then box (sequentialSamples.ToArray()) else box (dffSamples.ToArray())
           sequentialWiring = sequentialWiring
           importedClockedComponents = importedClockedComponents
           exportedDeclarations = exportedDeclarations
           portWidths = portWidths
           spotChecks = spotChecks |> List.rev |> List.toArray
           vectorSamples = vectorSamples.ToArray()
           outputsAffectedByA = Set.toArray sensitiveOutputs
           injection = injection |> Option.map fst |> Option.toObj
           source = source
           fpgaSource = fpgaSource
           variantSource = variantSource |}
    printfn "FUZZ_CASE %s" (stringify (box result))
#endif
    passed, vectors

let private cases config =
    seq {
        if config.mode = "tied-and" then
            yield { Id = "tied-and"; Seed = None; GateCount = 1; Mode = config.mode }
        elif config.mode = "fixed-comb-dff" then
            yield { Id = "fixed-comb-dff"; Seed = None; GateCount = 2; Mode = config.mode }
        elif config.mode = "fixed-dff-chain" then
            yield { Id = "fixed-dff-chain"; Seed = None; GateCount = 2; Mode = config.mode }
        elif config.mode = "fixed-dff" then
            yield { Id = "fixed-dff"; Seed = None; GateCount = 1; Mode = config.mode }
        elif config.mode = "fixed-multibit-and" then
            yield { Id = "fixed-multibit-and"; Seed = None; GateCount = 1; Mode = config.mode }
        elif config.mode = "fixed-reconvergent" then
            yield { Id = "fixed-reconvergent"; Seed = None; GateCount = 4; Mode = config.mode }
        elif config.mode = "fixed-fan-out" then
            yield { Id = "fixed-fan-out"; Seed = None; GateCount = 3; Mode = config.mode }
        elif config.mode = "baseline" then
            yield { Id = "fixed-and"; Seed = None; GateCount = 1; Mode = config.mode }
            for count in 1 .. 10 do
                let seed = 5000 + count
                yield { Id = $"{count}/{seed}"; Seed = Some seed; GateCount = count; Mode = config.mode }
        else
            for seed in int64 config.firstSeed .. int64 config.lastSeed do
                yield { Id = $"seed-{seed}"; Seed = Some (int seed); GateCount = config.gateCount; Mode = config.mode }
    }

[<EntryPoint>]
let main _ =
    let startTime = TimeHelpers.getTimeMs ()
    let mutable total, passed, vectors = 0L, 0L, 0L
    let runConfig = config ()
    let injection =
        if runConfig.injectParseError then Some ("G6-missing-rhs", "assign G6 = ;")
        elif runConfig.injectOutputMismatch then Some ("G6-xor-to-or", "assign G6 = G4 | G5;")
        else None
    for testCase in cases runConfig do
        let success, compared = runCase injection runConfig testCase
        total <- total + 1L
        if success then passed <- passed + 1L
        vectors <- vectors + int64 compared
    printfn "RESULT passed=%d total=%d vectors=%d execution_ms=%.3f"
        passed total vectors (TimeHelpers.getTimeMs () - startTime)
    if passed = total then 0 else 1
