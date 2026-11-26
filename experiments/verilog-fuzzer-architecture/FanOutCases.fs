module FanOutCases

open CommonTypes
open CanvasBuilder

// CanvasBuilder.conn can reuse an ID for the same source and input index on different gates.
let private canvasWithUniqueConnections components connections : CanvasState =
    components, connections |> List.mapi (fun index wire -> { wire with Id = ConnectionId (index + 1) })

let private fixedFork xorLabel orLabel =
    let a = makeComp 1 0 1 (Input1(1, None)) "A"
    let b = makeComp 2 0 1 (Input1(1, None)) "B"
    let c = makeComp 3 0 1 (Input1(1, None)) "C"
    let d = makeComp 4 0 1 (Input1(1, None)) "D"
    let t = makeComp 5 2 1 (GateN(And, 2)) "T"
    let xorGate = makeComp 6 2 1 (GateN(Xor, 2)) xorLabel
    let orGate = makeComp 7 2 1 (GateN(Or, 2)) orLabel
    let wires =
        [ conn a 0 t 0; conn b 0 t 1
          conn t 0 xorGate 0; conn c 0 xorGate 1
          conn t 0 orGate 0; conn d 0 orGate 1 ]
    [a; b; c; d; t; xorGate; orGate], wires, xorGate, orGate

let fixedCanvas () =
    let components, wires, xorGate, orGate = fixedFork "XOR_GATE" "OR_GATE"
    let y1 = makeComp 8 1 0 (Output 1) "Y1"
    let y2 = makeComp 9 1 0 (Output 1) "Y2"

    canvasWithUniqueConnections (components @ [y1; y2])
        (wires @ [conn xorGate 0 y1 0; conn orGate 0 y2 0])

let fixedReconvergentCanvas () =
    let components, wires, p, q = fixedFork "P" "Q"
    let joinGate = makeComp 8 2 1 (GateN(And, 2)) "JOIN_GATE"
    let y = makeComp 9 1 0 (Output 1) "Y"
    canvasWithUniqueConnections (components @ [joinGate; y])
        (wires @ [conn p 0 joinGate 0; conn q 0 joinGate 1; conn joinGate 0 y 0])

let reconvergentExpected (vector: Map<string, bigint>) =
    let abcd = [ "A"; "B"; "C"; "D" ] |> List.map (fun input -> string vector[input]) |> String.concat ""
    let high = List.contains abcd [ "0011"; "0111"; "1011"; "1100"; "1101" ]
    Map [ "Y", if high then 1I else 0I ]

let checkReconvergence ((components, connections): CanvasState) =
    let byLabel = components |> List.map (fun comp -> comp.Label, comp) |> Map.ofList
    [| "P", "JOIN_GATE", 0; "Q", "JOIN_GATE", 1; "JOIN_GATE", "Y", 0 |]
    |> Array.map (fun (source, target, targetPort) ->
        let sourceId = byLabel[source].OutputPorts[0].Id
        let targetId = byLabel[target].InputPorts[targetPort].Id
        match connections |> List.filter (fun wire -> wire.Target.Id = targetId) with
        | [wire] when wire.Source.Id = sourceId ->
            {| source = source; sourcePort = 0; target = target; targetPort = targetPort |}
        | _ -> failwithf "Expected %s output 0 alone to drive %s input %d" source target targetPort)

let fixedExpected (vector: Map<string, bigint>) =
    let t = vector["A"] = 1I && vector["B"] = 1I
    let bit condition = if condition then 1I else 0I
    Map [ "Y1", bit (t <> (vector["C"] = 1I))
          "Y2", bit (t || vector["D"] = 1I) ]

let generateCanvas seed gateCount =
    let random = System.Random seed
    let forkIndex = random.Next(1, gateCount - 1)
    let gateTypes = [| GateN(And, 2), 2; GateN(Or, 2), 2; GateN(Xor, 2), 2; Not, 1 |]
    let a = makeComp 1 0 1 (Input1(1, None)) "A"
    let gates =
        [| for index in 1 .. gateCount do
               let gateType, arity = gateTypes[random.Next gateTypes.Length]
               yield makeComp (2 * index) arity 1 gateType $"G{index}" |]
    let gateInputs =
        gates
        |> Array.mapi (fun offset gate ->
            let index = offset + 1
            let previous =
                if index = 1 then a
                elif index = gateCount then gates[forkIndex - 1]
                else gates[offset - 1]
            let primary = conn previous 0 gate 0
            if gate.InputPorts.Length = 1 then [], [primary]
            else
                let extra = makeComp (2 * index + 1) 0 1 (Input1(1, None)) $"I{index}"
                [extra], [primary; conn extra 0 gate 1])
        |> Array.toList

    // Each branch has its own observable output. Fresh operands let AND/OR gates
    // be sensitized independently along the path from the shared gate.
    let y1 = makeComp (2 * gateCount + 2) 1 0 (Output 1) "Y1"
    let y2 = makeComp (2 * gateCount + 3) 1 0 (Output 1) "Y2"
    let components = [a; y1; y2] @ Array.toList gates @ List.collect fst gateInputs
    let connections = List.collect snd gateInputs @ [conn gates[gateCount - 2] 0 y1 0; conn gates[gateCount - 1] 0 y2 0]
    canvasWithUniqueConnections components connections

let generateReconvergentCanvas seed gateCount =
    let random = System.Random seed
    let fork = random.Next(1, gateCount - 2)
    let join = fork + 3
    let gateTypes = [| GateN(And, 2), 2; GateN(Or, 2), 2; GateN(Xor, 2), 2; Not, 1 |]
    let a = makeComp 1 0 1 (Input1(1, None)) "A"
    let gates =
        [| for index in 1 .. gateCount do
               let choices = if index = join then 3 else gateTypes.Length
               let gateType, arity = gateTypes[random.Next choices]
               yield makeComp (2 * index) arity 1 gateType $"G{index}" |]
    let gate index = gates[index - 1]
    let inputsAndWires =
        [ for index in 1 .. gateCount do
              let current = gate index
              if index = join then
                  yield [], [conn (gate (fork + 1)) 0 current 0; conn (gate (fork + 2)) 0 current 1]
              else
                  let previous =
                      if index = 1 then a
                      elif index = fork + 2 then gate fork
                      else gate (index - 1)
                  let primary = conn previous 0 current 0
                  if current.InputPorts.Length = 1 then
                      yield [], [primary]
                  else
                      let extra = makeComp (2 * index + 1) 0 1 (Input1(1, None)) $"I{index}"
                      yield [extra], [primary; conn extra 0 current 1] ]
    let y = makeComp (2 * gateCount + 2) 1 0 (Output 1) "Y"
    let components = [a; y] @ Array.toList gates @ List.collect fst inputsAndWires
    let wires = List.collect snd inputsAndWires @ [conn (gate gateCount) 0 y 0]
    canvasWithUniqueConnections components wires

let inspectReconvergence ((components, connections): CanvasState) =
    let byId = components |> List.map (fun comp -> comp.Id, comp) |> Map.ofList
    let isGate id =
        match byId[id].Type with
        | GateN _ | Not -> true
        | _ -> false
    let outgoing = connections |> List.groupBy (fun wire -> wire.Source.HostId) |> Map.ofList
    let wiresFrom id = outgoing |> Map.tryFind id |> Option.defaultValue []
    let edge (wire: Connection) =
        let source, target = byId[wire.Source.HostId], byId[wire.Target.HostId]
        {| source = source.Label
           sourcePort = source.OutputPorts |> List.findIndex (fun port -> port.Id = wire.Source.Id)
           target = target.Label
           targetPort = target.InputPorts |> List.findIndex (fun port -> port.Id = wire.Target.Id) |}
    let rec pathToOutput visited id =
        match byId[id].Type with
        | Output _ -> Some []
        | _ when Set.contains id visited -> None
        | _ ->
            wiresFrom id
            |> List.tryPick (fun wire ->
                pathToOutput (Set.add id visited) wire.Target.HostId
                |> Option.map (fun rest -> edge wire :: rest))
    connections
    |> List.filter (fun wire -> isGate wire.Source.HostId && isGate wire.Target.HostId)
    |> List.groupBy (fun wire -> wire.Source.HostId, wire.Source.Id)
    |> List.tryPick (fun ((forkId, _), branches) ->
        match branches with
        | [left; right] when left.Target.HostId <> right.Target.HostId ->
            let leftId, rightId = left.Target.HostId, right.Target.HostId
            wiresFrom leftId
            |> List.tryPick (fun leftJoin ->
                let joinId = leftJoin.Target.HostId
                if not (isGate joinId) || List.contains joinId [forkId; leftId; rightId] then None
                else
                    wiresFrom rightId
                    |> List.tryPick (fun rightJoin ->
                        if rightJoin.Target.HostId <> joinId || rightJoin.Target.Id = leftJoin.Target.Id then None
                        else
                            pathToOutput Set.empty joinId
                            |> Option.map (fun outputPath ->
                                let first = edge left
                                {| fork = first.source
                                   forkPort = first.sourcePort
                                   join = byId[joinId].Label
                                   paths = [| [|first; edge leftJoin|]; [|edge right; edge rightJoin|] |]
                                   outputPath = List.toArray outputPath |})))
        | _ -> None)

let inspect ((components, connections): CanvasState) =
    let byId = components |> List.map (fun comp -> comp.Id, comp) |> Map.ofList
    let isGate id =
        match byId[id].Type with
        | GateN _ | Not -> true
        | _ -> false
    let incoming = connections |> List.groupBy (fun wire -> wire.Target.HostId) |> Map.ofList
    let rec visit seen id =
        if Set.contains id seen then seen
        else
            incoming
            |> Map.tryFind id
            |> Option.defaultValue []
            |> List.fold (fun reached wire -> visit reached wire.Source.HostId) (Set.add id seen)
    let observable =
        components
        |> List.choose (fun comp ->
            match comp.Type with
            | Output _ -> Some (comp.Label, visit Set.empty comp.Id)
            | _ -> None)
        |> List.sortBy fst
    let outputsFrom id =
        observable
        |> List.choose (fun (label, reached) -> if Set.contains id reached then Some label else None)

    connections
    |> List.filter (fun wire ->
        isGate wire.Source.HostId && isGate wire.Target.HostId
        && not (List.isEmpty (outputsFrom wire.Target.HostId)))
    |> List.groupBy (fun wire -> wire.Source.HostId, wire.Source.Id)
    |> List.choose (fun ((sourceId, sourcePort), wires) ->
        if (wires |> List.distinctBy (fun wire -> wire.Target.HostId) |> List.length) < 2 then None
        else
            let source = byId[sourceId]
            let targets =
                wires |> List.map (fun wire ->
                    let target = byId[wire.Target.HostId]
                    {| gate = target.Label
                       port = target.InputPorts |> List.findIndex (fun port -> port.Id = wire.Target.Id)
                       outputs = outputsFrom target.Id |> List.toArray |})
                |> List.sortBy (fun target -> target.gate, target.port)
                |> List.toArray
            Some {| gate = source.Label
                    port = source.OutputPorts |> List.findIndex (fun port -> port.Id = sourcePort)
                    targets = targets |})
    |> List.toArray
