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

// Exported text captures gate choices, wiring and port names. Emit it on a single line for diffing.
let private runCase caseId canvas =
    let original = start "original" canvas
    let source = Verilog.getVerilog Verilog.ForSynthesis original.FastSim Verilog.Release
    printfn "VERILOG %s %s" caseId (source.Replace("\r", "").Replace("\n", "\\n"))
    let ast, lines =
        match parse source with
        | Ok parsed -> parsed
        | Error error -> failwithf "Parse: %s" error
    match ErrorCheck.getSemanticErrors ast lines VerilogTypes.NewVerilogFile project with
    | [] -> ()
    | errors -> failwithf "Semantic: %A" (errors |> List.map (fun error -> error.Message))
    // These standalone cases have no custom instances or parameter override editor actions.
    let imported = SheetCreator.createSheet ast project Unchecked.defaultof<_> ignore |> start "imported"
    let inputs = signature original.Inputs
    if signature imported.Inputs <> inputs || signature imported.Outputs <> signature original.Outputs then
        failwith "Port signature mismatch"
    let vectorCount = 1 <<< inputs.Length
    for pattern in 0 .. vectorCount - 1 do
        let vector =
            inputs |> List.mapi (fun index (label, _) -> label, bigint ((pattern >>> index) &&& 1)) |> Map.ofList
        let before, after = evaluate original vector, evaluate imported vector
        if before <> after then failwithf "Behaviour mismatch: %A -> %A / %A" vector before after
    printfn "PASSED %s vectors=%d" caseId vectorCount
    vectorCount

[<EntryPoint>]
let main _ =
    let startTime = TimeHelpers.getTimeMs ()
    let fixedCanvas () = Generator.fixedAndCanvas ()
    let cases = ("fixed-and", fixedCanvas) :: [ for id in 1 .. 10 -> $"{id}/{5000 + id}", fun () -> Generator.generateCanvas (5000 + id) id ]
    let results =
        cases |> List.map (fun (caseId, createCanvas) ->
            try Some (runCase caseId (createCanvas ()))
            with error -> printfn "FAILED %s %O" caseId error; None)
    let passed = List.choose id results
    printfn "RESULT passed=%d total=%d vectors=%d execution_ms=%.3f"
        passed.Length cases.Length (List.sum passed) (TimeHelpers.getTimeMs () - startTime)
    if passed.Length = cases.Length then 0 else 1
