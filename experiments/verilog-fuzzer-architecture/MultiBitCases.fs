module MultiBitCases

open CommonTypes
open CanvasBuilder

type Operation = And | Or | Xor

type Gate =
    { Operation: Operation
      RightInput: string }

let generate seed =
    let random = System.Random seed
    let operations = [| And; Or; Xor |]
    [ for index in 1 .. 3 do
          let operation = operations[random.Next operations.Length]
          let rightInput = if index = 1 || random.Next(2) = 0 then "B" else "A"
          yield { Operation = operation; RightInput = rightInput } ]

let describe plan =
    plan
    |> List.mapi (fun index gate ->
        {| gate = $"G{index + 1}"
           operation = string gate.Operation
           left = if index = 0 then "A" else $"G{index}"
           right = gate.RightInput |})
    |> List.toArray

let canvas width plan : CanvasState =
    let a = makeComp 1 0 1 (Input1(width, None)) "A"
    let b = makeComp 2 0 1 (Input1(width, None)) "B"
    let last, gates, wires =
        plan
        |> List.indexed
        |> List.fold (fun (previous, gates, wires) (index, gate) ->
            let componentType =
                match gate.Operation with
                | And -> NbitsAnd width
                | Or -> NbitsOr width
                | Xor -> NbitsXor(width, None)
            let current = makeComp (index + 3) 2 1 componentType $"G{index + 1}"
            let right = if gate.RightInput = "A" then a else b
            current, current :: gates, conn previous 0 current 0 :: conn right 0 current 1 :: wires)
            (a, [], [])
    let y = makeComp (plan.Length + 3) 1 0 (Output width) "Y"
    let connections =
        List.rev wires @ [conn last 0 y 0]
        |> List.mapi (fun index wire -> { wire with Id = ConnectionId (index + 1) })
    [a; b] @ List.rev gates @ [y], connections

let expected plan (vector: Map<string, bigint>) =
    let y =
        plan |> List.fold (fun previous gate ->
            let right = vector[gate.RightInput]
            match gate.Operation with
            | And -> previous &&& right
            | Or -> previous ||| right
            | Xor -> previous ^^^ right) vector["A"]
    Map [ "Y", y ]
