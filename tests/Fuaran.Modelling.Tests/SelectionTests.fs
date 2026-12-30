// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.SelectionTests

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.DialectSeam
open Fuaran.Modelling.Tests.Sample

// ============================================================================
//  Branch and bound, honestly (D51): the front, the three recorded prunes, the
//  remedy re-entry, the per-criterion counts, the third tension axis, and the
//  optional tenth seam obligation with its conformance vectors.
//
//  The fixture is one run of seven alternatives under one root, each fitted
//  in-sample on `ds-0` and out-of-time on `ds-1`, and judged on `ds-1` by a set
//  of one hard criterion (the estimate's sign) and one soft one (a band on a
//  spread, read as its margin):
//
//    state  holdout error  estimate  spread  gate   on ds-1
//    a      0.40           1.0       0.5     held   on the front
//    b      0.45           1.0       0.3     held   dominated by a
//    c      0.35           1.0       0.2     held   on the front
//    d      0.30          -1.0       0.9     held   fails the hard sign
//    e      0.35           1.0       0.1     held   dominated by c
//    g      0.20           1.0       0.5     fails  gates failed
//
//  Every name is neutral, because the library is public.
// ============================================================================

let private orFail (r: Result<'a, 'e>) : 'a =
    match r with
    | Ok x -> x
    | Error e -> failtestf "refused: %A" e

let private apply (op: ExplorationOp) (e: Exploration) : Exploration =
    match Reducer.apply op e with
    | Ok e -> e
    | Error r -> failtestf "rejected: %s" (Rejection.describe r)

let private rejection (op: ExplorationOp) (e: Exploration) : Rejection =
    match Reducer.apply op e with
    | Ok _ -> failtest "the fold admitted an op it should have refused"
    | Error r -> r

/// A run: the folded record and the ops that made it, so a replay can be checked against it.
type private Run =
    { E: Exploration
      Ops: ExplorationOp list }

let private step (op: ExplorationOp) (r: Run) : Run =
    { E = apply op r.E
      Ops = r.Ops @ [ op ] }

let private steps (ops: ExplorationOp list) (r: Run) : Run = List.fold (fun r op -> step op r) r ops

let private key (state: StateId) (datasetVersion: string) (seed: string) : CompositeKey =
    { compositeKey ("h-" + state) with
        DatasetVersion = datasetVersion
        Seed = seed }

let private fit (state: StateId) (datasetVersion: string) (seed: string) (error: float) (held: bool) =
    let base' = outcome ("h-" + state)

    Annotate
        { StateId = state
          Snapshot =
            { base' with
                Key = key state datasetVersion seed
                Diagnostics = Map.ofList [ "convergence", (if held then 0.75 else 0.25); "holdoutError", error ]
                Gates =
                    base'.Gates
                    |> List.map (fun g ->
                        { g with
                            Observed = (if held then 0.75 else 0.25)
                            Passed = held }) } }

let private criterion (id: string) (quantity: string) (expectation: Expectation) (force: Force) : Criterion =
    { Id = id
      Quantity = quantity
      Scope = ""
      Unit = None
      Expectation = expectation
      Force = force
      Source = SourceRef("source-of-" + id)
      Strength = Typical
      Routine = None }

let private sign = criterion "sign" "estimate" (Sign Positive) Hard

let private rules =
    [ sign; criterion "spread" "spread" (Band(0.0, 1.0)) (Soft 1.0) ]

/// The same rules with a tighter band: `a`'s spread now fails it, `b`'s does not.
let private tighter =
    [ sign; criterion "spread" "spread" (Band(0.0, 0.4)) (Soft 1.0) ]

let private snapshotOf (estimate: float) (spread: float) : OutputSnapshot =
    { Quantities =
        [ { Name = "estimate"
            Scope = ""
            Unit = None
            Value = Scalar estimate
            Routine = None }
          { Name = "spread"
            Scope = ""
            Unit = None
            Value = Scalar spread
            Routine = None } ] }

let private branches =
    [ "a", 0.40, 1.0, 0.5, true
      "b", 0.45, 1.0, 0.3, true
      "c", 0.35, 1.0, 0.2, true
      "d", 0.30, -1.0, 0.9, true
      "e", 0.35, 1.0, 0.1, true
      "g", 0.20, 1.0, 0.5, false ]

let private judge (state: StateId) (seed: string) (estimate: float) (spread: float) (r: Run) : Run =
    step
        (orFail (Scoring.judge Criteria.noBaselines r.E state (key state "ds-1" seed) (snapshotOf estimate spread) "t1"))
        r

let private fixture () : Run =
    let fitted =
        { E = Exploration.empty; Ops = [] }
        |> steps (
            seedOp "root"
            :: (branches
                |> List.collect (fun (id, error, _, _, held) ->
                    [ forkOp id "root"
                      fit id "ds-0" "7" (error + 0.1) true
                      fit id "ds-1" "7" error held ]))
        )

    let registered =
        step (orFail (Scoring.register fitted.E rules "the rules for this run" "curator" "t0")) fitted

    branches
    |> List.fold (fun r (id, _, estimate, spread, _) -> judge id "7" estimate spread r) registered

let private holdoutError =
    { Metric = "holdoutError"
      Direction = PreferLower
      Unit = None }

let private declaration =
    { DatasetVersion = "ds-1"
      Statistics = [ holdoutError ]
      TieBreak = None }

let private members (f: Front) =
    f.Members |> List.map (fun m -> m.State) |> List.sort

let private excludedAs (f: Front) =
    f.Excluded |> List.map (fun x -> x.State, x.Exclusion) |> List.sortBy fst

let private catalogue: RemedyDeclaration list =
    [ { Id = "add-control"
        Repairs =
          [ { Quantity = "estimate"
              Expectation = SignKind } ]
        Moves =
          [ { Id = "fork-with-control"
              Kind = ForkMove
              Description = "fork with one more control term" }
            { Id = "pick-control"
              Kind = CherryPickMove
              Description = "cherry-pick a control term from an alternative" } ]
        Description = "a wrong sign is often an omitted control" }
      { Id = "widen"
        Repairs =
          [ { Quantity = "spread"
              Expectation = BandKind } ]
        Moves =
          [ { Id = "relax"
              Kind = ForkMove
              Description = "fork with a relaxed spread" } ]
        Description = "a spread outside its band" } ]

let private killD (r: Run) : Run =
    step (orFail (Pruning.killByCriterion r.E "ds-1" "d" "sign" "curator" "t2")) r

/// One branch, `d`, killed by a hard criterion over a quantity that has a scope and a unit.
let private scopedKill () : Run =
    let kg = Some(orFail (UnitText.tryParse "kg"))

    let rule =
        { criterion "share-positive" "share" (Sign Positive) Hard with
            Scope = "price"
            Unit = kg }

    let snapshot =
        { Quantities =
            [ { Name = "share"
                Scope = "price"
                Unit = kg
                Value = Scalar -0.25
                Routine = None } ] }

    let fitted =
        steps [ seedOp "root"; forkOp "d" "root"; fit "d" "ds-1" "7" 0.3 true ] { E = Exploration.empty; Ops = [] }

    let registered =
        step (orFail (Scoring.register fitted.E [ rule ] "the rules for this run" "curator" "t0")) fitted

    let judged =
        step
            (orFail (Scoring.judge Criteria.noBaselines registered.E "d" (key "d" "ds-1" "7") snapshot "t1"))
            registered

    step (orFail (Pruning.killByCriterion judged.E "ds-1" "d" "share-positive" "curator" "t2")) judged

let private forkFrom (id: StateId) (from: StateId) = forkOp id from

let private cherryPick (id: StateId) (source: StateId) (onto: StateId) =
    CherryPick
        { StateId = id
          Source = source
          Onto = onto
          Label = "pick " + id
          Payload = payload ("{\"v\":\"" + id + "\"}") ("h-" + id) }

// ---- the front ---------------------------------------------------------------

[<Tests>]
let frontTests =
    testList
        "Selection / the front"
        [ test "the front is what no eligible alternative dominates, and every other branch is named" {
              let f = Selection.front (fixture ()).E declaration
              Expect.equal f.Axes [ "statistic:holdoutError"; "criterion:spread" ] "statistics, then soft criteria"
              Expect.equal (members f) [ "a"; "c" ] "not dominated under the declared criteria"

              Expect.equal
                  (f.Dominated |> List.map (fun d -> d.State, d.DominatedBy) |> List.sortBy fst)
                  [ "b", [ "a" ]; "e", [ "c" ] ]
                  "each dominated branch names every branch that dominates it"

              Expect.equal
                  (excludedAs f)
                  [ "d", FailsHardCriteria [ "sign" ]
                    "g", GatesFailed [ "convergence" ]
                    "root", NotFitted ]
                  "every branch not compared is named with its reason"

              Expect.isSome f.CriteriaHash "the registration read is named"
              Expect.isNone f.Proposed "no tie-break, no proposal"
          }

          test "an in-sample reading is not compared" {
              let f =
                  Selection.front
                      (fixture ()).E
                      { declaration with
                          DatasetVersion = "ds-0" }

              Expect.isEmpty f.Members "the first vintage is in-sample for every branch"

              Expect.isTrue
                  (f.Excluded
                   |> List.forall (fun x -> x.Exclusion = InSample || x.Exclusion = NotFitted))
                  "named, not dropped"
          }

          test "a statistic in another unit, or absent, is an unreadable axis" {
              let f =
                  Selection.front
                      (fixture ()).E
                      { declaration with
                          Statistics =
                              [ holdoutError
                                { Metric = "absent"
                                  Direction = PreferHigher
                                  Unit = None } ] }

              Expect.isEmpty f.Members "nothing reads an absent axis"

              Expect.contains
                  (excludedAs f)
                  ("a", UnreadableAxes [ "statistic:absent" ])
                  "the axis is named on the branch"
          }

          test "a declared tie-break proposes one member, and changes nothing else" {
              let e = (fixture ()).E

              let under tieBreak =
                  Selection.front e { declaration with TieBreak = tieBreak }

              let plain = under None
              let byError = under (Some(Lexicographic [ "statistic:holdoutError" ]))
              let bySpread = under (Some(Lexicographic [ "criterion:spread" ]))
              let weighted = under (Some(Weighted [ "criterion:spread", 1.0 ]))

              Expect.equal byError.Proposed (Some "c") "the lower error, read in its improving direction"
              Expect.equal bySpread.Proposed (Some "a") "the wider margin"
              Expect.equal weighted.Proposed (Some "a") "a weighted sum"

              for f in [ byError; bySpread; weighted ] do
                  Expect.equal { f with Proposed = None } plain "a proposal is the only difference"

              Expect.isNone (under (Some(Lexicographic []))).Proposed "a tie-break that separates nothing proposes none"

              Expect.isNone
                  (under (Some(Lexicographic [ "statistic:nothing" ]))).Proposed
                  "a tie-break over an axis the front does not read proposes none"

              let sentence = Selection.describeFront byError
              Expect.stringContains sentence "not dominated under the declared criteria" "what a front is"
              Expect.stringContains sentence "proposes 'c'" "the proposal, as a proposal"
              Expect.stringContains sentence "a person does, through assent" "and who chooses"
          }

          test "only scorecards under the current registration are compared" {
              let r = fixture ()
              let oldHash = (Scoring.current r.E |> Option.get).Hash

              let changed =
                  step (orFail (Scoring.register r.E tighter "the band was too loose" "curator" "t3")) r

              let f = Selection.front changed.E declaration
              Expect.isEmpty f.Members "nothing is judged by the new set yet"

              Expect.contains
                  (excludedAs f)
                  ("a", NotJudgedUnderCurrentRules(Some oldHash))
                  "a card from the superseded set is named, not compared"
          }

          test "with no set registered the front compares statistics only" {
              let r =
                  { E = Exploration.empty; Ops = [] }
                  |> steps (
                      seedOp "root"
                      :: (branches
                          |> List.collect (fun (id, error, _, _, held) ->
                              [ forkOp id "root"
                                fit id "ds-0" "7" (error + 0.1) true
                                fit id "ds-1" "7" error held ]))
                  )

              let f = Selection.front r.E declaration
              Expect.isNone f.CriteriaHash "no set"
              Expect.equal f.Axes [ "statistic:holdoutError" ] "one axis"
              Expect.equal (members f) [ "d" ] "the lowest error among the held gates"
          }

          test "over no axes nothing dominates anything" {
              let r =
                  { E = Exploration.empty; Ops = [] }
                  |> steps (
                      [ seedOp "root" ]
                      @ ([ "a"; "b" ]
                         |> List.collect (fun id ->
                             [ forkOp id "root"; fit id "ds-0" "7" 0.5 true; fit id "ds-1" "7" 0.4 true ]))
                  )

              let f = Selection.front r.E { declaration with Statistics = [] }

              Expect.equal (members f) [ "a"; "b" ] "both are on it"
          }

          test "Selection.propose returns None when Weighted tie-break has NaN weights" {
              let r =
                  { E = Exploration.empty; Ops = [] }
                  |> steps (
                      [ seedOp "root" ]
                      @ ([ "a"; "b" ]
                         |> List.collect (fun id ->
                             [ forkOp id "root"; fit id "ds-0" "7" 0.5 true; fit id "ds-1" "7" 0.4 true ]))
                  )

              let f =
                  Selection.front
                      r.E
                      { declaration with
                          TieBreak = Some(Weighted [ "statistic:holdoutError", nan ]) }

              Expect.isNone f.Proposed "NaN weights must not arbitrarily propose a branch"
          } ]

// ---- the prunes ----------------------------------------------------------------

[<Tests>]
let killTests =
    testList
        "Selection / kill by a hard criterion, and the remedy re-entry"
        [ test "a kill carries the criterion and the value its row read" {
              let r = killD (fixture ())
              let d = Query.tryState "d" r.E |> Option.get

              match Query.criterionKill d with
              | Some k ->
                  Expect.equal k.CriterionId "sign" "the criterion"
                  Expect.equal k.Value (Some(Scalar -1.0)) "the value"
                  Expect.equal k.Margin (Some -1.0) "and its margin"

                  Expect.equal
                      k.Quantity
                      (Some
                          { Name = "estimate"
                            Scope = ""
                            Unit = None })
                      "of the quantity the row names"

                  Expect.equal k.Fit (key "d" "ds-1" "7") "on the fit it was read on"
                  Expect.equal k.CriteriaHash (Scoring.current r.E |> Option.get).Hash "under the current set"
              | None -> failtest "no kill recorded"

              Expect.isTrue (Query.isKilled d) "killed"
          }

          test "a kill names the scope and unit of the quantity its row read" {
              let r = scopedKill ()

              Expect.equal
                  (Query.tryState "d" r.E
                   |> Option.bind Query.criterionKill
                   |> Option.bind (fun k -> k.Quantity))
                  (Some
                      { Name = "share"
                        Scope = "price"
                        Unit = Some(orFail (UnitText.tryParse "kg")) })
                  "the name, the scope and the unit"
          }

          test "a kill whose row names no quantity names none" {
              // The same run with `a` not yet scored, then scored by a card from before a row named
              // its quantity: the sign's row fails with a value, and nothing to say of what.
              let r =
                  steps
                      ((fixture ()).Ops
                       |> List.filter (function
                           | Score s -> s.StateId <> "a"
                           | _ -> true))
                      { E = Exploration.empty; Ops = [] }

              let snapshot = snapshotOf -1.0 0.5
              let card = Criteria.evaluate Criteria.noBaselines rules snapshot

              let unnamed =
                  { card with
                      Rows = card.Rows |> List.map (fun row -> { row with Quantity = None }) }

              let r =
                  step
                      (orFail (
                          Scoring.score
                              r.E
                              "a"
                              { Key = key "a" "ds-1" "7"
                                Snapshot = snapshot
                                Scorecard = Some unnamed
                                RecordedAt = "t2"
                                Rescored = None }
                      ))
                      r

              let op = orFail (Pruning.killByCriterion r.E "ds-1" "a" "sign" "curator" "t3")
              let k = Query.tryState "a" (step op r).E |> Option.bind Query.criterionKill

              Expect.equal
                  (k |> Option.map (fun k -> k.Value, k.Quantity))
                  (Some(Some(Scalar -1.0), None))
                  "the value is carried, and the quantity is not guessed from the criterion"

              Expect.isFalse ((Wire.renderOp op).Contains "\"quantity\"") "and no key is written"
          }

          test "a kill is refused without grounds" {
              let e = (fixture ()).E

              let kill state c =
                  Pruning.killByCriterion e "ds-1" state c "curator" "t"

              Expect.equal (kill "a" "sign") (Error(CriterionHeld("a", "sign"))) "the criterion held"
              Expect.equal (kill "d" "spread") (Error(NotHardCriterion "spread")) "only a hard criterion kills"

              Expect.equal
                  (kill "d" "nothing")
                  (Error(UnknownCriterion("nothing", [ "sign"; "spread" ])))
                  "the set has no such criterion"

              Expect.equal (kill "zz" "sign") (Error(NoSuchState "zz")) "no such state"
              Expect.equal (kill "root" "sign") (Error(NotJudged("root", "ds-1"))) "no scorecard"

              Expect.equal
                  (Pruning.killByCriterion (foldOrFail [ seedOp "root" ]) "ds-1" "root" "sign" "c" "t")
                  (Error NoCriteriaRegistered)
                  "no set"
          }

          test "a killed branch refuses every move, and a keep" {
              let r = killD (fixture ())

              Expect.equal
                  (rejection (forkFrom "d2" "d") r.E)
                  (KilledByCriterion("d", "sign"))
                  "no fork without a remedy"

              Expect.equal
                  (rejection (cherryPick "d2" "a" "d") r.E)
                  (KilledByCriterion("d", "sign"))
                  "no cherry-pick either"

              Expect.equal
                  (rejection (curateOp "d" Keep "on reflection") r.E)
                  (KilledByCriterion("d", "sign"))
                  "a keep cannot lift a criterion kill"
          }

          test "a remedy for the criterion re-enters through exactly the move it names" {
              let r = killD (fixture ())

              let r =
                  step
                      (orFail (Pruning.reenter catalogue r.E "d" "add-control" "fork-with-control" "d2" "curator" "t3"))
                      r

              let r = step (forkFrom "d2" "d") r
              Expect.isSome (Query.tryState "d2" r.E) "the granted child exists"
              Expect.isTrue (Query.isKilled (Query.tryState "d" r.E |> Option.get)) "the parent stays killed"
              Expect.isFalse (Query.isKilled (Query.tryState "d2" r.E |> Option.get)) "the child is live"

              Expect.equal (rejection (forkFrom "d3" "d") r.E) (KilledByCriterion("d", "sign")) "one grant, one child"

              Expect.equal
                  (Query.reentries (Query.tryState "d" r.E |> Option.get)
                   |> List.map (fun g -> g.Child))
                  [ "d2" ]
                  "the re-entry is in the record"
          }

          test "a grant is for one op kind" {
              let r = killD (fixture ())

              let r =
                  step (orFail (Pruning.reenter catalogue r.E "d" "add-control" "pick-control" "d4" "curator" "t3")) r

              Expect.equal (rejection (forkFrom "d4" "d") r.E) (KilledByCriterion("d", "sign")) "a fork is not the move"
              let r = step (cherryPick "d4" "a" "d") r
              Expect.isSome (Query.tryState "d4" r.E) "the cherry-pick is"
          }

          test "a re-entry is refused without a remedy for the criterion" {
              let r = killD (fixture ())

              let reenter state remedy move =
                  Pruning.reenter catalogue r.E state remedy move "d2" "c" "t"

              Expect.equal
                  (reenter "d" "widen" "relax")
                  (Error(RemedyDoesNotTarget("widen", "sign")))
                  "a remedy for another failure"

              Expect.equal
                  (reenter "d" "nothing" "relax")
                  (Error(UnknownRemedy("nothing", [ "add-control"; "widen" ])))
                  "no such remedy"

              Expect.equal
                  (reenter "d" "add-control" "relax")
                  (Error(UnknownMove("add-control", "relax", [ "fork-with-control"; "pick-control" ])))
                  "no such move"

              Expect.equal
                  (reenter "a" "add-control" "fork-with-control")
                  (Error(NotKilledByCriterion "a"))
                  "not killed"

              Expect.equal
                  (Pruning.reenter [] r.E "d" "add-control" "fork-with-control" "d2" "c" "t")
                  (Error(UnknownRemedy("add-control", [])))
                  "a dialect that declares no catalogue reaches no killed branch"
          }

          test "the fold refuses a re-entry aimed at another criterion, or at nothing killed" {
              let r = killD (fixture ())

              let grant state criterion =
                  curateOp
                      state
                      (RemedyReentry
                          { Remedy = "widen"
                            Move = "relax"
                            Kind = ForkMove
                            Criterion = criterion
                            Child = "x" })
                      "r"

              Expect.equal
                  (rejection (grant "d" "spread") r.E)
                  (RemedyMisdirected("d", "spread", Some "sign"))
                  "the kill's criterion is the only target"

              Expect.equal
                  (rejection (grant "a" "spread") r.E)
                  (RemedyMisdirected("a", "spread", None))
                  "and a live branch needs no re-entry"

              Expect.equal
                  (rejection
                      (curateOp
                          "d"
                          (RemedyReentry
                              { Remedy = "add-control"
                                Move = "fork-with-control"
                                Kind = ForkMove
                                Criterion = "sign"
                                Child = "a" })
                          "r")
                      r.E)
                  (DuplicateState "a")
                  "a grant names a fresh child"
          } ]

[<Tests>]
let setAsideTests =
    testList
        "Selection / set aside by dominance"
        [ test "a set-aside names the dominating alternative and the axes" {
              let r = fixture ()
              let r = step (orFail (Pruning.setAside r.E declaration "b" "a" "curator" "t2")) r

              match Query.currentVerdict (Query.tryState "b" r.E |> Option.get) with
              | Some(SetAside g) ->
                  Expect.equal g.DominatedBy "a" "the alternative"
                  Expect.equal g.Axes [ "statistic:holdoutError"; "criterion:spread" ] "the axes"
                  Expect.equal g.DatasetVersion "ds-1" "the vintage"
              | other -> failtestf "expected a set-aside, got %A" other

              Expect.equal
                  (Selection.setAsideReview r.E declaration
                   |> List.map (fun s -> s.State, s.Stands))
                  [ "b", true ]
                  "the domination stands"

              Expect.isEmpty (Selection.returned r.E declaration) "nothing has returned"
          }

          test "a set-aside is refused without the domination" {
              let r = step (forkFrom "a1" "a") (fixture ())

              let setAside state by =
                  Pruning.setAside r.E declaration state by "c" "t"

              Expect.equal (setAside "a" "b") (Error(NotDominated("a", "b"))) "b does not dominate a"
              Expect.equal (setAside "a" "c") (Error(NotDominated("a", "c"))) "and neither does c"

              Expect.equal
                  (setAside "d" "a")
                  (Error(NotComparable("d", FailsHardCriteria [ "sign" ])))
                  "a branch not compared"

              Expect.equal (setAside "a1" "b") (Error(NotAlternatives("a1", "b"))) "never alternatives"
              Expect.equal (setAside "b" "zz") (Error(NoSuchState "zz")) "no such state"
          }

          test "a set-aside branch returns when a change of criteria removes the domination" {
              let r = fixture ()
              let r = step (orFail (Pruning.setAside r.E declaration "b" "a" "curator" "t2")) r

              let r =
                  step (orFail (Scoring.register r.E tighter "the band was too loose" "curator" "t3")) r

              // New out-of-time fits of both, judged by the new set: a's spread now fails the
              // tighter band, so its margin is below b's, and a no longer dominates b.
              let r =
                  r
                  |> steps [ fit "a" "ds-1" "8" 0.40 true; fit "b" "ds-1" "8" 0.45 true ]
                  |> judge "a" "8" 1.0 0.5
                  |> judge "b" "8" 1.0 0.3

              Expect.equal
                  (Selection.setAsideReview r.E declaration
                   |> List.map (fun s -> s.State, s.Stands))
                  [ "b", false ]
                  "the domination is gone"

              Expect.equal (Selection.returned r.E declaration) [ "b" ] "b has returned"
              Expect.contains (members (Selection.front r.E declaration)) "b" "and is on the front again"
          } ]

[<Tests>]
let budgetTests =
    testList
        "Selection / budget exhausted"
        [ test "a budget names itself and the branches left unexpanded, and rejects none" {
              let r = fixture ()

              let budget =
                  { Budget = "fits"
                    Limit = 12.0
                    Spent = 12.0 }

              let ops = orFail (Pruning.budgetExhausted r.E budget [ "a"; "c" ] "curator" "t2")
              Expect.equal (List.length ops) 2 "one curation per branch"
              let r = steps ops r

              Expect.equal (Selection.unexpanded r.E) [ "a", budget; "c", budget ] "named, with the budget"

              for id in [ "a"; "c" ] do
                  Expect.isFalse (Query.isKilled (Query.tryState id r.E |> Option.get)) "not rejected"

              Expect.equal (members (Selection.front r.E declaration)) [ "a"; "c" ] "and still on the front"
          }

          test "a budget that has not run out, or has no name, is refused" {
              let e = (fixture ()).E

              let budget =
                  { Budget = "fits"
                    Limit = 12.0
                    Spent = 11.0 }

              Expect.equal
                  (Pruning.budgetExhausted e budget [ "a" ] "c" "t")
                  (Error(BudgetNotSpent("fits", 12.0, 11.0)))
                  "not spent"

              Expect.equal
                  (Pruning.budgetExhausted
                      e
                      { budget with
                          Budget = " "
                          Spent = 12.0 }
                      [ "a" ]
                      "c"
                      "t")
                  (Error UnnamedBudget)
                  "unnamed"

              Expect.equal
                  (Pruning.budgetExhausted e { budget with Spent = 12.0 } [ "zz" ] "c" "t")
                  (Error(NoSuchState "zz"))
                  "no such state"
          } ]

// ---- the counts ----------------------------------------------------------------

[<Tests>]
let countTests =
    testList
        "Selection / per-criterion counts"
        [ test "each criterion counts its kills and the branches it demoted" {
              let r = killD (fixture ())
              let counts = Selection.counts r.E declaration

              Expect.equal
                  (counts |> List.map (fun c -> c.CriterionId, c.Killed, c.Demoted))
                  [ "sign", [ "d" ], [ "d" ]; "spread", [], [ "e" ] ]
                  "the sign killed and demoted d; the spread demoted e, which ties c on error"

              Expect.equal (counts |> List.map (fun c -> c.Force)) [ Hard; Soft 1.0 ] "each with its force"
          }

          test "a kill under a superseded set is not counted against the current one" {
              let r = killD (fixture ())

              let r =
                  step (orFail (Scoring.register r.E tighter "the band was too loose" "curator" "t3")) r

              Expect.isTrue
                  (Selection.counts r.E declaration |> List.forall (fun c -> List.isEmpty c.Killed))
                  "one set judges a count"
          }

          test "no set, no counts" {
              Expect.isEmpty (Selection.counts (foldOrFail [ seedOp "root" ]) declaration) "nothing to count"
          } ]

// ---- the third tension axis -----------------------------------------------------

[<Tests>]
let outputTensionTests =
    testList
        "Selection / statistics against outputs"
        [ test "a fit whose gates held and whose outputs failed, and the reverse" {
              let tensions =
                  PartyAssent.outputTensions (fixture ()).E
                  |> List.map (fun t -> t.State, t.Direction, t.FailedGates, t.FailedCriteria)

              Expect.equal
                  tensions
                  [ "d", OutputsFailedWhereGatesHeld, [], [ "sign" ]
                    "g", OutputsHeldWhereGatesFailed, [ "convergence" ], [] ]
                  "both directions, each read off one fit"
          }

          test "a card from a superseded set is no verdict" {
              let r = fixture ()

              let r =
                  step (orFail (Scoring.register r.E tighter "the band was too loose" "curator" "t3")) r

              Expect.isEmpty (PartyAssent.outputTensions r.E) "nothing judged by the current set"
          } ]

// ---- replay --------------------------------------------------------------------

/// Every prune, in one record: a kill with its re-entry and the granted fork, a set-aside, and
/// a budget run out.
let private everyPrune () : Run =
    let r = killD (fixture ())

    let r =
        step (orFail (Pruning.reenter catalogue r.E "d" "add-control" "fork-with-control" "d2" "curator" "t3")) r

    let r = step (forkFrom "d2" "d") r
    let r = step (orFail (Pruning.setAside r.E declaration "e" "c" "curator" "t4")) r

    let budget =
        { Budget = "fits"
          Limit = 12.0
          Spent = 12.5 }

    steps (orFail (Pruning.budgetExhausted r.E budget [ "a" ] "curator" "t5")) r

[<Tests>]
let replayTests =
    testList
        "Selection / replay"
        [ test "every prune op round-trips the wire with its grounds" {
              let r = everyPrune ()

              let prunes =
                  r.Ops
                  |> List.filter (function
                      | Curate _ -> true
                      | _ -> false)

              Expect.equal (List.length prunes) 4 "kill, re-entry, set-aside, budget"

              for op in prunes do
                  let text = Wire.renderOp op
                  Expect.stringContains text "\"grounds\"" "the grounds are on the wire"
                  Expect.equal (Wire.parseOp text) (Ok op) "and come back"
          }

          // `fixtures/pre-quantity-kill-session.jsonl` was written by the build before a kill
          // named its quantity (D66), from the ops `scopedKill` makes. Its node ids are the
          // content hashes that build minted, so a kill that gained a key on the way through
          // would fail the verification and the byte comparison.
          test "a kill recorded before it named a quantity keeps its bytes and its hash" {
              let stored =
                  System.IO.Path.Combine(
                      CorpusFixtures.repoRoot (),
                      "tests",
                      "Fuaran.Modelling.Tests",
                      "fixtures",
                      "pre-quantity-kill-session.jsonl"
                  )
                  |> System.IO.File.ReadAllText
                  |> fun text -> text.Replace("\r\n", "\n")

              match Session.ofJsonl hashFn stored with
              | Error m -> failtestf "the persisted kill did not re-fold: %s" m
              | Ok s ->
                  let k = Query.tryState "d" s.Record |> Option.bind Query.criterionKill
                  let now = Query.tryState "d" (scopedKill ()).E |> Option.bind Query.criterionKill

                  Expect.isTrue (Session.verify hashFn s) "every stored content id still verifies"
                  Expect.equal (Session.toJsonl s) stored "and every byte is the byte it was"

                  Expect.equal
                      k
                      (now |> Option.map (fun g -> { g with Quantity = None }))
                      "it is the kill this build records, less the quantity"
          }

          test "a bare curation keeps its bytes" {
              let text = Wire.renderOp (curateOp "a" Keep "r")
              Expect.isFalse (text.Contains "grounds") "no grounds key"
              Expect.equal (Wire.parseOp text) (Ok(curateOp "a" Keep "r")) "and it round-trips"
          }

          test "a replay of the record reproduces every prune, the front and the counts" {
              let r = everyPrune ()

              let replayed =
                  r.Ops
                  |> List.map (fun op -> Wire.renderOp op |> Wire.parseOp |> orFail)
                  |> foldOrFail

              Expect.equal (Wire.renderExploration replayed) (Wire.renderExploration r.E) "the same bytes"
              Expect.equal (Selection.front replayed declaration) (Selection.front r.E declaration) "the same front"
              Expect.equal (Selection.counts replayed declaration) (Selection.counts r.E declaration) "the same counts"

              Expect.equal
                  (Selection.setAsideReview replayed declaration)
                  (Selection.setAsideReview r.E declaration)
                  "the same set-asides"

              Expect.equal (Selection.unexpanded replayed) (Selection.unexpanded r.E) "the same budget"
          }

          test "a session's log replays the prunes" {
              let r = everyPrune ()
              let s = sessionOrFail r.Ops

              let replay (s: Session) =
                  match Session.ofJsonl hashFn (Session.toJsonl s) with
                  | Error m -> failtestf "the log does not replay: %s" m
                  | Ok s' -> s'

              // A log folds in its DAG's global order, so exploration order — the order a
              // front lists its branches in — is the log's, and a replay of the log is exact.
              let once = replay s
              let twice = replay once

              Expect.equal
                  (Selection.front twice.Record declaration)
                  (Selection.front once.Record declaration)
                  "the same front, exactly"

              Expect.equal
                  (Selection.counts twice.Record declaration)
                  (Selection.counts once.Record declaration)
                  "the same counts, exactly"

              // Against the fold the ops were submitted in, the same front up to that order.
              let normal (f: Front) =
                  members f,
                  f.Dominated |> List.map (fun d -> d.State, d.DominatedBy) |> List.sortBy fst,
                  excludedAs f,
                  f.Proposed

              Expect.equal
                  (normal (Selection.front once.Record declaration))
                  (normal (Selection.front r.E declaration))
                  "the same front"

              Expect.equal
                  (Selection.counts once.Record declaration
                   |> List.map (fun c -> c.CriterionId, List.sort c.Killed, List.sort c.Demoted))
                  (Selection.counts r.E declaration
                   |> List.map (fun c -> c.CriterionId, List.sort c.Killed, List.sort c.Demoted))
                  "the same counts"

              Expect.equal
                  (Selection.unexpanded once.Record |> List.sortBy fst)
                  (Selection.unexpanded r.E |> List.sortBy fst)
                  "the same budget"
          } ]

// ---- the vocabulary ------------------------------------------------------------

[<Tests>]
let vocabularyTests =
    testList
        "Selection / the vocabulary"
        [ test "the front's surface names a relation, never an order" {
              // `Scorecard` is D46's term of art for a judged output record, so "score" is not
              // banned here; every other word on the indistinguishability list is.
              let banned =
                  Contract.bannedIndistinguishabilityVocabulary |> List.filter ((<>) "score")

              let recordFields (t: System.Type) =
                  Microsoft.FSharp.Reflection.FSharpType.GetRecordFields t
                  |> Array.map (fun p -> p.Name)
                  |> List.ofArray

              let unionCases (t: System.Type) =
                  Microsoft.FSharp.Reflection.FSharpType.GetUnionCases t
                  |> Array.collect (fun c -> Array.append [| c.Name |] (c.GetFields() |> Array.map (fun p -> p.Name)))
                  |> List.ofArray

              let names =
                  [ typeof<Front>
                    typeof<FrontMember>
                    typeof<DominatedBranch>
                    typeof<ExcludedBranch>
                    typeof<SetAsideStatus>
                    typeof<CriterionCount>
                    typeof<AxisReading>
                    typeof<FrontDeclaration>
                    typeof<StatisticAxis> ]
                  |> List.collect recordFields
                  |> List.append ([ typeof<FrontExclusion>; typeof<TieBreak> ] |> List.collect unionCases)

              let sentence =
                  Selection.describeFront (
                      Selection.front
                          (fixture ()).E
                          { declaration with
                              TieBreak = Some(Lexicographic [ "statistic:holdoutError" ]) }
                  )

              for word in sentence :: names do
                  let lowered = word.ToLowerInvariant()

                  match banned |> List.tryFind lowered.Contains with
                  | Some b -> failtestf "'%s' carries '%s'" word b
                  | None -> ()
          } ]

// ---- the tenth obligation --------------------------------------------------------

/// The reference dialect, with a remedy catalogue beside its other optional obligations.
let private withRemedies (remedies: RemedyDeclaration list) : IDialect<ReferenceSpec> =
    let r = ReferenceDialect.dialect
    let outputs = box r :?> IOutputProjection
    let invariants = box r :?> IInvariantComparators
    let description = box r :?> IModelDescription
    let routines = box r :?> IRoutineCatalogue

    { new IDialect<ReferenceSpec> with
        member _.Identity = r.Identity
        member _.Vocabulary = r.Vocabulary
        member _.Validate spec = r.Validate spec
        member _.Project spec = r.Project spec
        member _.Mint body = r.Mint body
        member _.Import text = r.Import text
        member _.DefaultGates = r.DefaultGates
        member _.PackKinds = r.PackKinds
        member _.ApplyPack pack spec = r.ApplyPack pack spec
      interface IInvariantComparators with
          member _.Invariants = invariants.Invariants
      interface IOutputProjection with
          member _.Quantities = outputs.Quantities
          member _.Snapshot artifact = outputs.Snapshot artifact
      interface IModelDescription with
          member _.Describe p = description.Describe p
      interface IRoutineCatalogue with
          member _.Routines = routines.Routines
          member _.Run routine artifact = routines.Run routine artifact

          member _.ApplyDerivation predecessor payload =
              routines.ApplyDerivation predecessor payload
      interface IRemedyCatalogue with
          member _.Remedies = remedies }

let private referenceCatalogue: RemedyDeclaration list =
    [ { Id = "add-control"
        Repairs =
          [ { Quantity = "estimate"
              Expectation = SignKind } ]
        Moves =
          [ { Id = "fork-with-control"
              Kind = ForkMove
              Description = "fork with one more term" } ]
        Description = "a wrong sign is often an omitted control" }
      { Id = "respecify-shape"
        Repairs =
          [ { Quantity = "shape"
              Expectation = ShapeKind } ]
        Moves =
          [ { Id = "pick-shape"
              Kind = CherryPickMove
              Description = "cherry-pick a term with another shape" } ]
        Description = "a shape the outputs do not show" } ]

let private remedyCases: RemedyCase list =
    [ { Name = "a sign on the estimate"
        Quantity = "estimate"
        Expectation = SignKind
        Remedies = [ "add-control" ] }
      { Name = "a shape"
        Quantity = "shape"
        Expectation = ShapeKind
        Remedies = [ "respecify-shape" ] }
      { Name = "a band nothing repairs"
        Quantity = "estimate"
        Expectation = BandKind
        Remedies = [] } ]

let private corpus () =
    match Conformance.parseCorpus (System.IO.File.ReadAllText(CorpusFixtures.corpusFile ())) with
    | Ok c -> c
    | Error m -> failtestf "the committed corpus does not parse: %s" m

let private expectFailure (code: string) (results: CheckResult list) =
    Expect.contains (Conformance.failedCodes results) code ("expected " + code)

[<Tests>]
let remedyCatalogueTests =
    testList
        "Selection / the remedy catalogue (seam 1.4)"
        [ test "a dialect declaring a catalogue conforms against its pinned remedies" {
              let c =
                  { corpus () with
                      Remedies = remedyCases }

              match Conformance.certify (withRemedies referenceCatalogue) c with
              | Ok() -> ()
              | Error m -> failtestf "does not conform: %s" m

              Expect.equal
                  (Seam.remediesFor (withRemedies referenceCatalogue) sign
                   |> Result.map (List.map (fun r -> r.Id)))
                  (Ok [ "add-control" ])
                  "the remedies for a criterion's failure"
          }

          test "each defect in a catalogue fails the code that names it" {
              let c =
                  { corpus () with
                      Remedies = remedyCases }

              let first = List.head referenceCatalogue

              let run remedies =
                  Conformance.run (withRemedies remedies) c

              expectFailure Codes.remedyDuplicate (run (referenceCatalogue @ [ first ]))

              expectFailure Codes.remedyUndescribed (run [ { first with Description = " " } ])

              expectFailure
                  Codes.remedyUnrepairable
                  (run
                      [ { first with
                            Repairs =
                                [ { Quantity = "nothing"
                                    Expectation = SignKind } ] } ])

              expectFailure
                  Codes.remedyUnrepairable
                  (run
                      [ { first with
                            Repairs =
                                [ { Quantity = "shape"
                                    Expectation = SignKind } ] } ])

              expectFailure Codes.remedyMoves (run [ { first with Moves = [] } ])

              expectFailure
                  Codes.remedyMoves
                  (run
                      [ { first with
                            Moves = first.Moves @ first.Moves } ])

              expectFailure Codes.remedyDrift (run (List.tail referenceCatalogue))
          }

          test "the reference dialect declines, conforms, and refuses remedy fixtures" {
              let c = corpus ()
              Expect.isEmpty (Seam.remedies ReferenceDialect.dialect) "no catalogue"

              match Conformance.certify ReferenceDialect.dialect c with
              | Ok() -> ()
              | Error m -> failtestf "the reference dialect no longer conforms: %s" m

              Expect.isNonEmpty
                  (Conformance.run ReferenceDialect.dialect c
                   |> List.filter (fun r -> r.Family = "remedies" && r.Passed))
                  "the family reports rather than vanishing"

              expectFailure
                  Codes.remedyUndeclared
                  (Conformance.run ReferenceDialect.dialect { c with Remedies = remedyCases })
          }

          test "remedy fixtures round-trip the corpus, and an absent family keeps its bytes" {
              let c = corpus ()
              let withCases = { c with Remedies = remedyCases }
              Expect.equal (Conformance.parseCorpus (Conformance.renderCorpus withCases)) (Ok withCases) "round-trip"
              Expect.isFalse ((Conformance.renderCorpus c).Contains "\"remedies\"") "no remedies key"
          }

          test "a killed branch is reached through the dialect's catalogue" {
              let r = killD (fixture ())
              let remedies = Seam.remedies (withRemedies referenceCatalogue)

              Expect.isOk
                  (Pruning.reenter remedies r.E "d" "add-control" "fork-with-control" "d2" "c" "t")
                  "the catalogue names a move for the sign"

              Expect.equal
                  (Pruning.reenter
                      (Seam.remedies ReferenceDialect.dialect)
                      r.E
                      "d"
                      "add-control"
                      "fork-with-control"
                      "d2"
                      "c"
                      "t")
                  (Error(UnknownRemedy("add-control", [])))
                  "a declining dialect reaches nothing"
          } ]
