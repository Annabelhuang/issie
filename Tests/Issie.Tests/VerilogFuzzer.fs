module VerilogFuzzer

open System.Text.RegularExpressions
open Expecto
open CommonTypes
open CanvasBuilder
open SimGraphTypes
open SimTypes

let fixedAndCanvas () : CanvasState =
    let inputA = makeComp 1 0 1 (Input1(1, None)) "A"
    let inputB = makeComp 2 0 1 (Input1(1, None)) "B"
    let andGate = makeComp 3 2 1 (GateN(And, 2)) "AND_GATE"
    let output = makeComp 4 1 0 (Output 1) "Y"

    let components = [ inputA; inputB; andGate; output ]

    let connections =
        [ conn inputA 0 andGate 0
          conn inputB 0 andGate 1
          conn andGate 0 output 0 ]

    components, connections

let exportFixedAnd () : string =
    fixedAndCanvas ()
    |> VerilogOutput.verilogOf Verilog.ForSynthesis Verilog.Release

/// Builds a chain of one-bit gates. Each binary gate gets a fresh second input.
let generateCanvas (seed: int) (gateCount: int) : CanvasState =
    let random = System.Random seed
    let gateTypes = [| GateN(And, 2), 2; GateN(Or, 2), 2; GateN(Xor, 2), 2; Not, 1 |]
    let firstInput = makeComp 1 0 1 (Input1(1, None)) "A"

    let addGate (previous, components, connections) index =
        let gateType, inputCount = gateTypes[random.Next gateTypes.Length]
        let gate = makeComp (2 * index) inputCount 1 gateType $"G{index}"
        let fromPrevious = conn previous 0 gate 0

        match inputCount with
        | 1 -> gate, gate :: components, fromPrevious :: connections
        | _ ->
            let input = makeComp (2 * index + 1) 0 1 (Input1(1, None)) $"I{index}"
            gate, gate :: input :: components, conn input 0 gate 1 :: fromPrevious :: connections

    let lastGate, components, connections =
        [ 1 .. gateCount ] |> List.fold addGate (firstInput, [ firstInput ], [])

    let output = makeComp (2 * gateCount + 2) 1 0 (Output 1) "Y"
    List.rev (output :: components), List.rev (conn lastGate 0 output 0 :: connections)

type RoundTripFailure =
    | ExportFailure of error: exn
    | SyntaxFailure of source: string * message: string
    | ParserBridgeFailure of source: string * error: exn
    | SemanticFailure of source: string * messages: string list
    | SheetBuildFailure of source: string * error: exn

let private emptyProject =
    { ProjectPath = ""
      OpenFileName = ""
      WorkingFileName = Some ""
      LoadedComponents = [] }

let private tryStage onError run =
    try Ok (run ())
    with error -> Error (onError error)

let private buildSheet ast =
    // Standalone circuits use no parameter overrides that need an editor model or dispatch.
    SheetCreator.createSheet ast emptyProject Unchecked.defaultof<_> ignore

let private roundTripWith export build canvas =
    tryStage ExportFailure (fun () -> export canvas)
    |> Result.bind (fun source ->
        match tryStage (fun error -> ParserBridgeFailure(source, error)) (fun () -> VerilogCompiler.parseVerilog source) with
        | Error failure -> Error failure
        | Ok (Error message) -> Error (SyntaxFailure(source, message))
        | Ok (Ok (ast, linesIndex)) ->
            let check () = ErrorCheck.getSemanticErrors ast linesIndex VerilogTypes.NewVerilogFile emptyProject
            match tryStage (fun error -> SemanticFailure(source, [ error.ToString() ])) check with
            | Error failure -> Error failure
            | Ok [] -> tryStage (fun error -> SheetBuildFailure(source, error)) (fun () -> build ast)
            | Ok errors -> Error (SemanticFailure(source, errors |> List.map (fun error -> error.Message))))

/// Exports and reimports a standalone canvas with no external sheet dependencies.
let roundTrip (canvas: CanvasState) : Result<CanvasState, RoundTripFailure> =
    roundTripWith (VerilogOutput.verilogOf Verilog.ForSynthesis Verilog.Release) buildSheet canvas

let private describeFailure = function
    | ExportFailure error -> $"Export failure:\n{error}"
    | SyntaxFailure (source, message) -> $"Syntax failure:\n{message}\n\nExported Verilog:\n{source}"
    | ParserBridgeFailure (source, error) -> $"Parser bridge failure:\n{error}\n\nExported Verilog:\n{source}"
    | SemanticFailure (source, messages) ->
        let details = String.concat "\n" messages
        $"Semantic failure:\n{details}\n\nExported Verilog:\n{source}"
    | SheetBuildFailure (source, error) -> $"Sheet build failure:\n{error}\n\nExported Verilog:\n{source}"

let private checkBehaviour testCaseId originalCanvas =
    let importedCanvas =
        match roundTrip originalCanvas with
        | Ok canvas -> canvas
        | Error failure -> failtestf "%s\nRound-trip failure\n%s" testCaseId (describeFailure failure)

    let startSimulation name canvas =
        let sheet = makeLdc name None canvas
        match Simulator.startCircuitSimulation 40 name canvas [ sheet ] with
        | Ok simulation -> simulation
        | Error error -> failtestf "%s\nSimulation setup failure (%s): %A" testCaseId name error.ErrType

    let original = startSimulation "original" originalCanvas
    let imported = startSimulation "imported" importedCanvas
    let signature ports =
        ports |> List.map (fun (_, ComponentLabel label, width) -> label, width) |> List.sort

    let inputs = signature original.Inputs
    Expect.equal (signature imported.Inputs) inputs $"{testCaseId}: input port signature mismatch"
    Expect.equal (signature imported.Outputs) (signature original.Outputs) $"{testCaseId}: output port signature mismatch"
    Expect.isTrue (inputs |> List.forall (fun (_, width) -> width = 1)) $"{testCaseId}: expected 1-bit inputs"

    let evaluate vector (simulation: SimulationData) =
        for cid, ComponentLabel label, width in simulation.Inputs do
            let data = NumberHelpers.convertBigintToFastData width (Map.find label vector)
            FastExtract.changeInput cid (IData data) 0 simulation.FastSim

        simulation.Outputs
        |> List.map (fun (cid, ComponentLabel label, _) ->
            match FastExtract.extractFastSimulationOutput simulation.FastSim 0 (cid, []) (OutputPortNumber 0) with
            | IData data -> label, data.GetBigInt
            | IAlg _ -> failtestf "%s\nUnexpected algebraic output %s for inputs %A" testCaseId label vector)
        |> Map.ofList

    // These small circuits have only one-bit inputs, so test every vector in name order.
    for pattern in 0 .. (1 <<< inputs.Length) - 1 do
        let vector =
            inputs
            |> List.mapi (fun index (label, _) -> label, bigint ((pattern >>> index) &&& 1))
            |> Map.ofList
        let originalOutputs = evaluate vector original
        let importedOutputs = evaluate vector imported
        if originalOutputs <> importedOutputs then
            failtestf "%s\nBehaviour Mismatch\nInput vector: %A\nOriginal outputs: %A\nImported outputs: %A"
                testCaseId vector originalOutputs importedOutputs

[<Tests>]
let tests =
    testList "VerilogFuzzer" [
        test "exports a fixed two-input AND circuit" {
            let verilog = exportFixedAnd ()
            let header = Regex.Match(verilog, @"\bmodule\s+main\s*\(([^)]*)\)\s*;")
            Expect.isTrue header.Success "Expected a main module with a port list"
            let ports = header.Groups[1].Value.Split(',') |> Array.map (fun port -> port.Trim())
            Expect.equal (Array.sort ports) [| "A"; "B"; "Y" |] "Expected only the combinational circuit ports"
            Expect.isTrue (verilog.TrimEnd().EndsWith("endmodule")) "Expected the module to end"

            Expect.isFalse (Regex.IsMatch(verilog, @"\binput\s+(?:bit\s+)?clk\s*;")) "A combinational circuit needs no clock input"
            Expect.isMatch verilog @"\binput\s+bit\s+A\s*;" "A should be a scalar input"
            Expect.isMatch verilog @"\binput\s+bit\s+B\s*;" "B should be a scalar input"
            Expect.isMatch verilog @"\boutput\s+bit\s+Y\s*;" "Y should be a scalar output"
            Expect.isMatch verilog @"\bassign\s+AND_GATE\s*=\s*(?:A\s*&\s*B|B\s*&\s*A)\s*;" "The gate should AND A and B"
            Expect.isMatch verilog @"\bassign\s+Y\s*=\s*AND_GATE\s*;" "The AND gate should drive Y"
        }

        test "classifies export failure" {
            let error = System.InvalidOperationException("deliberate export error")
            let export _ = raise error
            match roundTripWith export buildSheet (fixedAndCanvas ()) with
            | Error (ExportFailure actual) -> Expect.equal actual error "Expected the original export exception"
            | result -> failtestf "Expected ExportFailure, got %A" result
        }

        // As in Main.fs, keep Node-based compiler tests out of CI runs.
        if System.String.IsNullOrEmpty(System.Environment.GetEnvironmentVariable "CI") then
            test "imports the exported fixed AND circuit" {
                checkBehaviour "Test ID fixed AND, Seed n/a" (fixedAndCanvas ())
            }

            test "classifies syntax failure" {
                let source = "module main;"
                match roundTripWith (fun _ -> source) buildSheet (fixedAndCanvas ()) with
                | Error (SyntaxFailure (actual, message)) ->
                    Expect.equal actual source "Expected the original source"
                    Expect.stringContains message "Unexpected token \";\" at line 1 col 12." "Expected the Nearley diagnostic"
                | result -> failtestf "Expected SyntaxFailure, got %A" result
            }

            test "classifies semantic failure" {
                let source = "module main (A, Y); input bit A; output bit Y; assign Y = 1'b0; endmodule"
                match roundTripWith (fun _ -> source) buildSheet (fixedAndCanvas ()) with
                | Error (SemanticFailure (actual, messages)) ->
                    Expect.equal actual source "Expected the original source"
                    Expect.contains messages "Variable 'A' is defined as an input port but is not used"
                        "Expected the original unused-input diagnostic"
                | result -> failtestf "Expected SemanticFailure, got %A" result
            }

            test "classifies sheet build failure" {
                let source = exportFixedAnd ()
                let error = System.InvalidOperationException("deliberate sheet build error")
                let build _ = raise error
                match roundTripWith (fun _ -> source) build (fixedAndCanvas ()) with
                | Error (SheetBuildFailure (actual, original)) ->
                    Expect.equal actual source "Expected the original source"
                    Expect.equal original error "Expected the original sheet build exception"
                | result -> failtestf "Expected SheetBuildFailure, got %A" result
            }

            testList "generated round-trips" [
                // Distinct gate counts keep the fixtures different even if some gate choices repeat.
                for testId in 1 .. 10 do
                    let seed = 5000 + testId
                    let testCaseId = $"Test ID {testId}, Seed {seed}"
                    test testCaseId {
                        checkBehaviour testCaseId (generateCanvas seed testId)
                    }
            ]
    ]
