module SequentialCases

open CommonTypes
open SimGraphTypes
open SimTypes
open CanvasBuilder

type Operation = And | Or | Xor

type Signal =
    | Input of string
    | State of string
    | Binary of Operation * Signal * Signal

type Design =
    { Inputs: string list
      RegisterPair: bool
      Registers: (string * Signal) list
      Stimuli: int list list }

let chain =
    { Inputs = ["D"]; RegisterPair = false
      Registers = ["Q1", Input "D"; "Q2", State "Q1"]
      Stimuli = [[1]; [0]; [1]] }

let combDff =
    { Inputs = ["A"; "B"]; RegisterPair = false
      Registers = ["Q", Binary(Xor, Input "A", Input "B")]
      Stimuli = [[0; 1]; [1; 1]; [1; 0]] }

let generate seed =
    let random = System.Random seed
    let operations = [| And; Or; Xor |]
    let operation () = operations[random.Next operations.Length]
    let first = "Q1", Binary(operation (), Input "A", Input "B")
    let registers =
        if random.Next(2) = 0 then [first]
        else
            let previous = State "Q1"
            let rhs =
                match random.Next(3) with
                | 0 -> previous
                | 1 -> Binary(operation (), previous, Input "A")
                | _ -> Binary(operation (), previous, Input "B")
            [first; "Q2", rhs]
    { Inputs = ["A"; "B"]; RegisterPair = false
      Registers = registers
      Stimuli = [for _ in 1 .. 6 -> [random.Next(2); random.Next(2)]] }

let gateCount design =
    let rec count = function
        | Binary (_, a, b) -> 1 + count a + count b
        | _ -> 0
    design.Registers.Length + (design.Registers |> List.sumBy (snd >> count))

let registerPair seed =
    let rng = System.Random(seed)
    { Inputs = ["D"; "EN"]; RegisterPair = true
      Registers = ["Q", Input "D"; "QE", Input "D"]
      Stimuli = [[1;0]; [1;1]; [0;0]; [0;1]] @ [for _ in 1..6 -> [rng.Next(2); rng.Next(2)]] }

let hasRegisterDependency design =
    let rec depends = function
        | State _ -> true
        | Binary (_, a, b) -> depends a || depends b
        | Input _ -> false
    design.Registers |> List.exists (snd >> depends)

let canvas design : CanvasState =
    let mutable id = 0
    let part inputs outputs kind label =
        id <- id + 1
        makeComp id inputs outputs kind label
    let inputs = design.Inputs |> List.map (fun label -> label, part 0 1 (Input1(1, None)) label) |> Map.ofList
    let states =
        design.Registers
        |> List.map (fun (label, _) ->
            let kind, ins =
                if design.RegisterPair && label = "QE" then RegisterE 1, 2
                elif design.RegisterPair then Register 1, 1
                else DFF, 1
            label, part ins 1 kind ("STATE_" + label))
        |> Map.ofList
    let rec buildSignal = function
        | Input label -> inputs[label], [], []
        | State label -> states[label], [], []
        | Binary (op, left, right) ->
            let leftSource, leftGates, leftWires = buildSignal left
            let rightSource, rightGates, rightWires = buildSignal right
            let gateType =
                match op with
                | And -> GateN(GateComponentType.And, 2)
                | Or -> GateN(GateComponentType.Or, 2)
                | Xor -> GateN(GateComponentType.Xor, 2)
            let gate = part 2 1 gateType $"LOGIC_{id + 1}"
            gate, gate :: (leftGates @ rightGates), leftWires @ rightWires @ [conn leftSource 0 gate 0; conn rightSource 0 gate 1]
    let extras =
        design.Registers |> List.map (fun (name, signal) ->
            let source, gates, wires = buildSignal signal
            let output = part 1 0 (Output 1) name
            let en = if design.RegisterPair && name = "QE" then [conn inputs["EN"] 0 states[name] 1] else []
            output :: gates, en @ wires @ [conn source 0 states[name] 0; conn states[name] 0 output 0])
    let components = (Map.toList inputs |> List.map snd) @ (Map.toList states |> List.map snd) @ List.collect fst extras
    let connections =
        extras |> List.collect snd |> List.mapi (fun index wire -> { wire with Id = ConnectionId(index + 1) })
    components, connections

let rec private canonical = function
    | Binary (op, a, b) ->
        let a, b = canonical a, canonical b
        Binary(op, min a b, max a b)
    | signal -> signal

let rec private describe = function
    | Input name -> name
    | State name -> "old " + name
    | Binary (op, a, b) ->
        let symbol = match op with And -> "&" | Or -> "|" | Xor -> "^"
        $"({describe a} {symbol} {describe b})"

// FastSim's driver graph is derived from the constructed sheet, resolving named wires.
let inspect design (sim: SimulationData) =
    let fs = sim.FastSim
    let driver (fc: FastComponent) index =
        match fc.InputDrivers[index] with
        | Some (source, OutputPortNumber 0) -> fs.ComponentAt source
        | _ -> failwithf "Missing or unexpected driver on %s input %d" fc.FullName index
    let rec resolve (fc: FastComponent) =
        match fc.FType with
        | IOLabel -> resolve (driver fc 0)
        | _ -> fc
    let registers =
        sim.Outputs |> List.map (fun (cid, ComponentLabel output, _) ->
            let pin = fs.ComponentOf(cid, []) |> Option.get
            let state = resolve (driver pin 0)
            match state.FType with
            | DFF | Register 1 -> output, state
            | kind -> failwithf "Output %s is driven by %A, not a one-bit state element" output kind)
    let names = registers |> List.map (fun (output, state) -> state.fId, output) |> Map.ofList
    if names.Count <> design.Registers.Length || fs.FClockedComps.Length <> design.Registers.Length then
        failwithf "Expected %d distinct clocked components, found %d" design.Registers.Length fs.FClockedComps.Length
    let inputNames =
        sim.Inputs |> List.map (fun (cid, ComponentLabel name, _) -> (cid, []), name) |> Map.ofList
    let rec signal (part: FastComponent) =
        let fc = resolve part
        match fc.FType with
        | DFF | Register 1 -> State names[fc.fId]
        | Input1 _ -> Input inputNames[fc.fId]
        | GateN (GateComponentType.And, 2) | NbitsAnd 1 ->
            Binary(And, signal (driver fc 0), signal (driver fc 1))
        | GateN (GateComponentType.Or, 2) | NbitsOr 1 ->
            Binary(Or, signal (driver fc 0), signal (driver fc 1))
        | GateN (GateComponentType.Xor, 2) | NbitsXor (1, None) ->
            Binary(Xor, signal (driver fc 0), signal (driver fc 1))
        | kind -> failwithf "Unsupported data driver %A on %s" kind fc.FullName
    registers |> List.map (fun (output, state) ->
        let source = resolve (driver state 0)
        let actual = signal source
        let expected = design.Registers |> List.find (fun (name, _) -> name = output) |> snd
        if canonical actual <> canonical expected then
            failwithf "%s captures %s, expected %s" output (describe actual) (describe expected)
        {| output = output; register = state.FullName; registerType = sprintf "%A" state.FType
           dataDriver = source.FullName; dataDriverType = sprintf "%A" source.FType; dependency = describe actual |})
    |> List.sortBy (fun row -> row.output)
    |> List.toArray

type Sample =
    { cycle: int
      tick: int
      phase: string
      inputs: {| port: string; value: int |} array
      outputs: {| port: string; expected: int; original: int; imported: int |} array }

let checkTiming design (original: SimulationData) (imported: SimulationData) record =
    let simulations = [original; imported]
    let drive tick (inputs: Map<string, int>) (sim: SimulationData) =
        for cid, ComponentLabel name, width in sim.Inputs do
            let data = NumberHelpers.convertBigintToFastData width (bigint inputs[name])
            FastExtract.changeInput cid (IData data) tick sim.FastSim
    let read tick (sim: SimulationData) =
        sim.Outputs |> List.map (fun (cid, ComponentLabel name, _) ->
            match FastExtract.extractFastSimulationOutput sim.FastSim tick (cid, []) (OutputPortNumber 0) with
            | IData data -> name, int data.GetBigInt
            | IAlg _ -> failwithf "Algebraic output %s" name) |> Map.ofList
    let advance tick (sim: SimulationData) =
        match FastRun.runFastSimulation None tick sim.FastSim with
        | RunCompleted -> ()
        | RunStoppedAt actual -> failwithf "Expected tick %d, stopped at %d" tick actual
    let sample cycle tick phase inputs expected =
        let before, after = read tick original, read tick imported
        let result =
            { cycle = cycle; tick = tick; phase = phase
              inputs = inputs |> Map.toArray |> Array.map (fun (name, value) -> {| port = name; value = value |})
              outputs = expected |> Map.toArray |> Array.map (fun (name, value) ->
                  {| port = name; expected = value; original = before[name]; imported = after[name] |}) }
        record result
        if before <> expected || after <> expected then
            failwithf "Cycle %d %s: inputs %A, expected %A, original %A, imported %A" cycle phase inputs expected before after

    let mutable states = design.Registers |> List.map (fun (name, _) -> name, 0) |> Map.ofList
    for tick, stimulus in List.indexed design.Stimuli do
        let inputs = List.zip design.Inputs stimulus |> Map.ofList
        let rec evaluate = function
            | Input name -> inputs[name]
            | State name -> states[name]
            | Binary (And, a, b) -> evaluate a &&& evaluate b
            | Binary (Or, a, b) -> evaluate a ||| evaluate b
            | Binary (Xor, a, b) -> evaluate a ^^^ evaluate b
        let cycle = tick + 1
        simulations |> List.iter (drive tick inputs)
        sample cycle tick "before-edge" inputs states
        let next = design.Registers |> List.map (fun (name, expression) ->
            name, if design.RegisterPair && name = "QE" && inputs["EN"] = 0 then states[name] else evaluate expression) |> Map.ofList
        simulations |> List.iter (advance cycle)
        sample cycle cycle "after-edge" inputs next
        states <- next
