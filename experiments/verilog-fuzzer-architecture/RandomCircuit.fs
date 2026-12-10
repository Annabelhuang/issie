module RandomCircuit

open CommonTypes
open CanvasBuilder

type Node = { label: string; op: string; inputs: string array; outputs: string array }
type Design = { inputs: string array; nodes: Node array; outputs: (string * string) array }

let operations = [|"AND"; "OR"; "XOR"; "NOT"; "MUX"; "ADD"|]

let private spec = function
    | "AND" -> GateN(And, 2), 2, 1
    | "OR" -> GateN(Or, 2), 2, 1
    | "XOR" -> GateN(Xor, 2), 2, 1
    | "NOT" -> Not, 1, 1
    | "MUX" -> Mux2, 3, 1
    | "ADD" -> NbitsAdder 1, 3, 2
    | other -> failwithf "Unknown operation %s" other

let generate seed limit policy stop inputCount (weights: int array) =
    let random = System.Random(seed)
    let rec size n = if n = limit || random.Next(100) < stop then n else size (n + 1)
    let count =
        match policy with
        | "fixed" -> limit
        | "uniform" -> random.Next(1, limit + 1)
        | "stop" -> size 1
        | _ -> invalidArg "policy" policy
    let inputs = Array.init inputCount (fun i -> $"A{i}")
    let mutable available = inputs
    let nodes = Array.init count (fun i ->
        let draw = random.Next(Array.sum weights)
        let index = weights |> Array.scan (+) 0 |> Array.findIndex (fun upper -> upper > draw)
        let op = operations[index - 1]
        let _, ins, outs = spec op
        let label = $"G{i + 1}"
        let sources = Array.init ins (fun _ -> available[random.Next(available.Length)])
        let produced = Array.init outs (fun port -> $"{label}_{port}")
        available <- Array.append available produced
        { label = label; op = op; inputs = sources; outputs = produced })
    let used = nodes |> Array.collect (fun n -> n.inputs) |> Set.ofArray
    let outputs = available |> Array.filter (fun signal -> not (used.Contains signal))
                            |> Array.mapi (fun i signal -> $"Y{i}", signal)
    { inputs = inputs; nodes = nodes; outputs = outputs }

let generateWide seed count width =
    if not (List.contains width [2;3]) || count < 4 || count > 10 then invalidArg "count" "Expected width 2/3 and 4–10 gates"
    let rng = System.Random(seed)
    let node label op inputs outputs = { label = label; op = op; inputs = inputs; outputs = outputs }
    let prefix =
        [|node "S1" "SPLIT" [|"A"|] [|"AL";"AH"|]; node "S2" "SPLIT" [|"B"|] [|"BL";"BH"|]
          node "J1" "JOIN" [|"AL";"BH"|] [|"X"|]; node "J2" "JOIN" [|"BL";"AH"|] [|"Z"|]|]
    let mutable pool = [|"A";"B";"X";"Z"|]
    let logic = Array.init (count - 4) (fun index ->
        let op = operations[rng.Next(3)]
        let inputs = Array.init 2 (fun _ -> pool[rng.Next(pool.Length)])
        let name = $"G{index + 1}"
        pool <- Array.append pool [|name|]
        node name op inputs [|name|])
    let nodes = Array.append prefix logic
    let used = nodes |> Array.collect (fun n -> n.inputs) |> Set.ofArray
    let outputs = pool |> Array.filter (used.Contains >> not) |> Array.mapi (fun i s -> $"Y{i}", s)
    { inputs = [|"A";"B"|]; nodes = nodes; outputs = outputs }

let canvas width (design: Design) : CanvasState =
    let inputs = design.inputs |> Array.mapi (fun i name -> makeComp (i + 1) 0 1 (Input1(width, None)) name)
    let mutable drivers = inputs |> Array.map (fun c -> c.Label, (c, 0)) |> Map.ofArray
    let connect target index name =
        let source, port = Map.find name drivers
        conn source port target index
    let buildGate i (node: Node) =
        let kind, ins, outs =
            match node.op with
            | "SPLIT" -> SplitWire 1, 1, 2
            | "JOIN" -> MergeWires, 2, 1
            | "AND" when width > 1 -> NbitsAnd width, 2, 1
            | "OR" when width > 1 -> NbitsOr width, 2, 1
            | "XOR" when width > 1 -> NbitsXor(width,None), 2, 1
            | op -> spec op
        if node.inputs.Length <> ins || node.outputs.Length <> outs then failwithf "Port count on %s" node.label
        let part = makeComp (inputs.Length + i + 1) ins outs kind node.label
        // Resolve all drivers before publishing outputs. Missing and forward references fail here.
        let edges = Array.mapi (connect part) node.inputs
        node.outputs |> Array.iteri (fun port name ->
            if drivers.ContainsKey name then failwithf "Duplicate signal %s" name
            drivers <- drivers.Add(name, (part, port)))
        part, edges
    let gates, wires = design.nodes |> Array.mapi buildGate |> Array.unzip
    if design.outputs.Length = 0 then failwith "No primary output"
    let buildOutput i (label, signal) =
        let pin = makeComp (inputs.Length + gates.Length + i + 1) 1 0 (Output width) label
        pin, connect pin 0 signal
    let outputs, pins = design.outputs |> Array.mapi buildOutput |> Array.unzip
    Array.concat [inputs; gates; outputs] |> Array.toList,
    Array.append (Array.concat wires) pins |> Array.mapi (fun i c -> { c with Id = ConnectionId(i + 1) }) |> Array.toList

let expected design vector =
    let step (values: Map<string, bigint>) (node: Node) =
        let x = node.inputs |> Array.map (fun s -> values[s])
        let result =
            match node.op with
            | "SPLIT" -> [|x[0] &&& 1I; x[0] >>> 1|]
            | "JOIN" -> [|x[0] ||| (x[1] <<< 1)|]
            | "AND" -> [|x[0] &&& x[1]|]
            | "OR" -> [|x[0] ||| x[1]|]
            | "XOR" -> [|x[0] ^^^ x[1]|]
            | "NOT" -> [|1I ^^^ x[0]|]
            | "MUX" -> [|if x[2] = 0I then x[0] else x[1]|]
            | "ADD" ->
                let total = x[0] + x[1] + x[2]
                [|total &&& 1I; total >>> 1|]
            | op -> failwithf "No reference for %s" op
        Array.zip node.outputs result |> Array.fold (fun (m: Map<_,_>) (k, v) -> m.Add(k, v)) values
    let values = Array.fold step vector design.nodes
    design.outputs |> Array.map (fun (label, signal) -> label, values[signal]) |> Map.ofArray

let structure (design: Design) =
    let mutable ancestors = design.inputs |> Array.map (fun s -> s, Set.empty<string>) |> Map.ofArray
    let mutable reconverges = false
    for node in design.nodes do
        let parents = node.inputs |> Array.distinct |> Array.map (fun s -> ancestors[s])
        reconverges <- reconverges || (parents |> Array.mapi (fun i a ->
            parents |> Array.skip (i + 1) |> Array.exists (fun b -> not (Set.isEmpty (Set.intersect a b)))) |> Array.contains true)
        let cone = parents |> Set.unionMany |> Set.add node.label
        for signal in node.outputs do ancestors <- ancestors.Add(signal, cone)
    let fork = design.nodes |> Array.collect (fun n -> n.inputs |> Array.distinct)
                            |> Array.countBy id |> Array.exists (fun (s, n) -> n > 1 && not (Array.contains s design.inputs))
    let onPath = design.outputs |> Array.map (fun (_, signal) -> ancestors[signal]) |> Set.unionMany
    {| gates = design.nodes.Length; onOutputPath = onPath.Count; fork = fork; reconverges = reconverges |}
