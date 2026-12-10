#r "../../packages/testing/FsCheck/lib/netstandard2.0/FsCheck.dll"
open FsCheck

// Signal indices 0 and 1 are A and B. Each gate adds one signal.
type Gate = { Op: string; Left: int; Right: int }

let rec stopped n =
    if n = 10 then Gen.constant n
    else Gen.frequency [1, Gen.constant n; 3, stopped (n + 1)]

let circuit size =
    gen {
        let! count = size
        return! [0 .. count - 1] |> List.map (fun i ->
            Gen.map3 (fun op a b -> { Op = op; Left = a; Right = b })
                (Gen.elements ["AND"; "OR"; "XOR"]) (Gen.choose (0, i + 1)) (Gen.choose (0, i + 1)))
            |> Gen.sequence
    }

let legal gates =
    let valid i g = [g.Left; g.Right] |> List.forall (fun s -> s >= 0 && s < i + 2)
    List.length gates >= 1 && List.length gates <= 10 && List.forall id (List.mapi valid gates)

let topology gates =
    let rec ancestors i =
        if i < 2 then Set.empty
        else
            let g = List.item (i - 2) gates
            Set.add i (Set.union (ancestors g.Left) (ancestors g.Right))
    let fork = gates |> List.mapi (fun i g -> [g.Left, i; g.Right, i]) |> List.concat
               |> List.distinct |> List.countBy fst |> List.exists (fun (s, n) -> s >= 2 && n > 1)
    let join = gates |> List.exists (fun g -> g.Left <> g.Right &&
                                              not (Set.isEmpty (Set.intersect (ancestors g.Left) (ancestors g.Right))))
    fork, join

for name, size in ["uniform", Gen.choose (1, 10); "stop25", stopped 1] do
    let counts = Array.zeroCreate<int> 10
    let mutable examples = 0
    let mutable forks, joins = 0, 0
    let config = { Config.QuickThrowOnFailure with MaxTest = 1000; Replay = Some (Random.StdGen (1489, 701)) }
    Check.One(config, Prop.forAll (Arb.fromGen (circuit size)) (fun gates ->
        counts[gates.Length - 1] <- counts[gates.Length - 1] + 1
        let fork, join = topology gates
        if fork then forks <- forks + 1
        if join then joins <- joins + 1
        if examples < 3 && (examples = 0 || fork || join) then
            printfn "%s example n=%d fork=%b join=%b %A" name gates.Length fork join gates
            examples <- examples + 1
        legal gates))
    printfn "%s counts=%A fork=%d join=%d" name counts forks joins
