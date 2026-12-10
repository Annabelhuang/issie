module ComponentCoverage

open CommonTypes
open SimGraphTypes
open SimTypes

type Instance =
    { label: string; kind: string; seen: string array; theoretical: int; fraction: float }

let observer ((components, _): CanvasState) (sim: SimulationData) =
    let fs = sim.FastSim
    let probes = components |> List.choose (fun part ->
        if part.InputPorts.IsEmpty then None
        else
            let fc = fs.ComponentOf(part.Id, []) |> Option.get
            let drivers = part.InputPorts |> List.sortBy (fun p -> p.PortNumber) |> List.map (fun p ->
                let port = Option.get p.PortNumber
                let index, (OutputPortNumber n as output) = Option.get fc.InputDrivers[port]
                let source = fs.ComponentAt index
                source.fId, output, source.OutputWidth n)
            let bits = drivers |> List.sumBy (fun (_, _, width) -> width)
            let seen = System.Collections.Generic.HashSet<string>()
            let observe tick =
                drivers |> List.map (fun (source, output, width) ->
                    match FastExtract.extractFastSimulationOutput fs tick source output with
                    | IData data -> System.Convert.ToString(int data.GetBigInt, 2).PadLeft(width, '0')
                    | IAlg _ -> failwithf "Algebraic input at %s" part.Label)
                |> String.concat "" |> seen.Add |> ignore
            let report () =
                let total = 1 <<< bits
                { label = part.Label; kind = sprintf "%A" part.Type; seen = seen |> Seq.sort |> Seq.toArray
                  theoretical = total; fraction = float seen.Count / float total }
            Some (observe, report))
    let sample tick = probes |> List.iter (fun (observe, _) -> observe tick)
    let report () =
        let instances = probes |> List.map (fun (_, report) -> report ()) |> List.toArray
        let byType = instances |> Array.groupBy (fun row -> row.kind) |> Array.map (fun (kind, rows) ->
            {| kind = kind; instances = rows.Length
               full = rows |> Array.filter (fun row -> row.seen.Length = row.theoretical) |> Array.length
               union = rows |> Array.collect (fun row -> row.seen) |> Array.distinct |> Array.sort |})
        {| instances = instances; byType = byType |}
    sample, report
