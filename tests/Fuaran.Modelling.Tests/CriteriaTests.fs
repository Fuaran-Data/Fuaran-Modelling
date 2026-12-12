// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.CriteriaTests

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.Tests.Sample

// ============================================================================
//  Output criteria (D46): evaluation, the declaration checks, pre-registration,
//  the fold's two new ops, the codec, and the criteria-aware set.
//
//  Every quantity name here is neutral — an estimate, a spread, a shape label —
//  because the library is public and its vocabulary stays generic.
// ============================================================================

let private kg =
    match UnitText.tryParse "kg" with
    | Ok u -> u
    | Error e -> failwith e

let private criterion (id: string) (expectation: Expectation) (force: Force) : Criterion =
    { Id = id
      Quantity = "estimate"
      Scope = ""
      Unit = None
      Expectation = expectation
      Force = force
      Source = SourceRef("source-of-" + id)
      Strength = Typical
      Routine = None }

let private quantity (name: string) (scope: string) (value: QuantityValue) : Quantity =
    { Name = name
      Scope = scope
      Unit = None
      Value = value
      Routine = None }

let private snapshotOf (qs: Quantity list) : OutputSnapshot = { Quantities = qs }

let private reads (x: float) =
    snapshotOf [ quantity "estimate" "" (Scalar x) ]

let private rowOf (c: Criterion) (baselines: Baselines) (s: OutputSnapshot) = Criteria.evaluateOne baselines s c

let private verdictOf c s =
    (rowOf c Criteria.noBaselines s).Verdict

let private isUnevaluated (v: Verdict) =
    match v with
    | Unevaluated _ -> true
    | Pass
    | Fail -> false

[<Tests>]
let evaluationTests =
    testList
        "Criteria / evaluation"
        [ test "a sign is strict, and its margin is the signed value" {
              let c = criterion "c" (Sign Positive) Hard
              let row = rowOf c Criteria.noBaselines (reads 0.25)
              Expect.equal row.Verdict Pass "positive reads positive"
              Expect.equal row.Margin (Some 0.25) "the margin is the value"
              Expect.equal (verdictOf c (reads 0.0)) Fail "zero has no sign"
              Expect.equal (verdictOf (criterion "n" (Sign Negative) Hard) (reads -1.0)) Pass "negative reads negative"
          }

          test "an interval passes a sign or a band only whole" {
              let spread lo hi =
                  snapshotOf [ quantity "estimate" "" (Interval(lo, hi)) ]

              Expect.equal (verdictOf (criterion "s" (Sign Positive) Hard) (spread 0.1 0.9)) Pass "wholly positive"
              Expect.equal (verdictOf (criterion "s" (Sign Positive) Hard) (spread -0.1 0.9)) Fail "straddles zero"

              let band = criterion "b" (Band(0.0, 1.0)) Hard
              Expect.equal (verdictOf band (spread 0.2 0.8)) Pass "inside"
              Expect.equal (rowOf band Criteria.noBaselines (spread 0.2 1.3)).Margin (Some(1.0 - 1.3)) "the overhang"
          }

          test "a band's margin is the distance to the nearer edge, inclusive" {
              let band = criterion "b" (Band(0.0, 1.0)) (Soft 2.0)
              let row = rowOf band Criteria.noBaselines (reads 0.9)
              Expect.equal row.Verdict Pass "inside"
              Expect.floatClose Accuracy.high (Option.get row.Margin) 0.1 "nearer the top"
              Expect.equal (verdictOf band (reads 1.0)) Pass "the edge is inside"
              Expect.equal (verdictOf band (reads 1.5)) Fail "outside"
          }

          test "an ordering reads its scopes in turn, and its margin is the tightest step" {
              let c =
                  { criterion "o" (Ordering [ "a"; "b"; "c" ]) Hard with
                      Quantity = "estimate" }

              let s xs =
                  snapshotOf (List.map2 (fun scope x -> quantity "estimate" scope (Scalar x)) [ "a"; "b"; "c" ] xs)

              let row = rowOf c Criteria.noBaselines (s [ 3.0; 2.0; 1.5 ])
              Expect.equal row.Verdict Pass "non-increasing"
              Expect.equal row.Margin (Some 0.5) "the tightest step"
              Expect.equal (verdictOf c (s [ 3.0; 3.5; 1.0 ])) Fail "an increase"

              Expect.isTrue
                  (isUnevaluated (verdictOf c (snapshotOf [ quantity "estimate" "a" (Scalar 1.0) ])))
                  "a missing scope is not compared"
          }

          test "a shape compares a label the dialect reports" {
              let c =
                  { criterion "sh" (Shape "increasing") Hard with
                      Quantity = "shape" }

              let s label =
                  snapshotOf [ quantity "shape" "" (Categorical label) ]

              Expect.equal (verdictOf c (s "increasing")) Pass "the label"
              Expect.equal (verdictOf c (s "flat")) Fail "another label"
              Expect.isTrue (isUnevaluated (verdictOf c (snapshotOf [ quantity "shape" "" (Scalar 1.0) ]))) "a number"
          }

          test "stability compares against the baseline it names, and only when it is supplied" {
              let c = criterion "st" (Stability(0.2, PreviousVintage)) Hard

              let withPrevious x =
                  { Criteria.noBaselines with
                      Previous = Some(reads x) }

              Expect.equal (rowOf c (withPrevious 1.1) (reads 1.0)).Verdict Pass "moved 0.1"
              Expect.equal (rowOf c (withPrevious 1.5) (reads 1.0)).Verdict Fail "moved 0.5"
              Expect.isTrue (isUnevaluated (rowOf c Criteria.noBaselines (reads 1.0)).Verdict) "no baseline"

              let siblings =
                  { Criteria.noBaselines with
                      Siblings = [ reads 1.1; reads 0.7 ] }

              let set = criterion "ss" (Stability(0.2, SiblingSet)) Hard
              let row = rowOf set siblings (reads 1.0)
              Expect.equal row.Verdict Fail "the furthest sibling decides"
              Expect.floatClose Accuracy.high (Option.get row.Margin) (0.2 - 0.3) "by its distance"
          }

          test "concordance compares against the value the evidence states" {
              let c = criterion "cc" (Concordance(SourceRef "an-experiment", 0.5, 0.1)) Report
              Expect.equal (verdictOf c (reads 0.55)) Pass "within tolerance"
              Expect.equal (verdictOf c (reads 0.8)) Fail "outside it"
          }

          test "units are compared as canonical text and never converted (D39)" {
              let stated =
                  { criterion "u" (Band(0.0, 1.0)) Hard with
                      Unit = Some kg }

              let inKg =
                  snapshotOf
                      [ { quantity "estimate" "" (Scalar 0.5) with
                            Unit = Some kg } ]

              Expect.equal (verdictOf stated inKg) Pass "same unit"
              Expect.isTrue (isUnevaluated (verdictOf stated (reads 0.5))) "a quantity stating no unit is not compared"
          }

          test "an absent quantity, and a distribution, are unevaluated rather than judged" {
              let c = criterion "a" (Sign Positive) Hard
              Expect.isTrue (isUnevaluated (verdictOf c (snapshotOf []))) "absent"

              let d =
                  snapshotOf [ quantity "estimate" "" (Distribution(Map.ofList [ "p50", 1.0 ])) ]

              Expect.isTrue (isUnevaluated (verdictOf c d)) "carried, never compared"
          }

          test
              "a scorecard is pure, in canonical order, stamped with the set's hash, and shows source and strength on every row" {
              let set =
                  [ criterion "z" (Sign Positive) Hard
                    { criterion "a" (Band(0.0, 1.0)) (Soft 1.0) with
                        Strength = Weak
                        Routine = None } ]

              let card = Criteria.evaluate Criteria.noBaselines set (reads 0.5)
              Expect.equal card (Criteria.evaluate Criteria.noBaselines (List.rev set) (reads 0.5)) "order-blind"
              Expect.equal card.CriteriaHash (Criteria.hash set) "stamped with the set's hash"
              Expect.equal (card.Rows |> List.map (fun r -> r.CriterionId)) [ "a"; "z" ] "canonical order"

              Expect.equal
                  (card.Rows |> List.map (fun r -> SourceRef.value r.Source, r.Strength))
                  [ "source-of-a", Weak; "source-of-z", Typical ]
                  "every row carries its source and strength"
          }

          test "only a FAILED HARD row is a hard failure" {
              let set =
                  [ criterion "h" (Sign Positive) Hard
                    criterion "s" (Sign Positive) (Soft 1.0)
                    criterion "r" (Sign Positive) Report
                    { criterion "u" (Sign Positive) Hard with
                        Quantity = "absent" } ]

              Expect.equal
                  (Criteria.hardFailures (Criteria.evaluate Criteria.noBaselines set (reads -1.0)))
                  [ "h" ]
                  "h alone"
          }

          test "evaluateOne returns Unevaluated on Scalar nan and empty Ordering without throwing" {
              let cSign = criterion "nan-sign" (Sign Positive) Hard
              let rowNan = Criteria.evaluateOne Criteria.noBaselines (reads nan) cSign
              Expect.isTrue (isUnevaluated rowNan.Verdict) "Scalar nan is Unevaluated, not Fail"
              Expect.isNone rowNan.Margin "no NaN margin"

              let cEmptyOrd = criterion "empty-ord" (Ordering []) Hard
              let rowEmpty = Criteria.evaluateOne Criteria.noBaselines (reads 1.0) cEmptyOrd
              Expect.isTrue (isUnevaluated rowEmpty.Verdict) "empty Ordering is Unevaluated, does not throw"

              let cSingleOrd = criterion "single-ord" (Ordering [ "only" ]) Hard
              let rowSingle = Criteria.evaluateOne Criteria.noBaselines (reads 1.0) cSingleOrd
              Expect.isTrue (isUnevaluated rowSingle.Verdict) "single-scope Ordering is Unevaluated"

              let snapInv =
                  { Quantities =
                      [ { Name = "elasticity"
                          Scope = ""
                          Unit = None
                          Value = Interval(2.0, 1.0)
                          Routine = None } ] }

              let rowInv = Criteria.evaluateOne Criteria.noBaselines snapInv cSign
              Expect.isTrue (isUnevaluated rowInv.Verdict) "inverted Interval is Unevaluated"
          }

          test "evaluateOneUnder refuses Stability against a baseline computed by an unvalidated routine" {
              let unvalRoutine: RoutineRef =
                  { Id = "decomp"
                    Version = "1.0"
                    DefinitionHash = "sha256:def1" }

              let valRoutine: RoutineRef =
                  { Id = "decomp"
                    Version = "2.0"
                    DefinitionHash = "sha256:def2" }

              let standing (r: RoutineRef) =
                  if r = valRoutine then Some RoutineValidated
                  elif r = unvalRoutine then Some RoutineRegistered
                  else None

              let snap =
                  { Quantities =
                      [ { Name = "elasticity"
                          Scope = ""
                          Unit = None
                          Value = Scalar 1.0
                          Routine = Some valRoutine } ] }

              let baseSnap =
                  { Quantities =
                      [ { Name = "elasticity"
                          Scope = ""
                          Unit = None
                          Value = Scalar 1.0
                          Routine = Some unvalRoutine } ] }

              let baselines =
                  { Criteria.noBaselines with
                      Live = Some baseSnap }

              let c = criterion "stab" (Stability(0.5, LiveModel)) Hard
              let r = Criteria.evaluateOneUnder standing baselines snap c
              Expect.isTrue (isUnevaluated r.Verdict) "unvalidated baseline routine makes Stability Unevaluated"
          } ]

[<Tests>]
let declarationTests =
    testList
        "Criteria / declaration"
        [ test "a well-formed set validates, and any criterion may be hard whatever its strength (M5)" {
              let weakHard =
                  { criterion "c" (Sign Positive) Hard with
                      Strength = Weak
                      Routine = None }

              Expect.isEmpty (Criteria.validate [ weakHard ]) "no strength rule at declaration"
          }

          test "ill-formed criteria are refused by name" {
              let refusals =
                  Criteria.validate
                      [ criterion "" (Sign Positive) Hard
                        criterion "dup" (Sign Positive) Hard
                        criterion "dup" (Sign Negative) Hard
                        criterion "inverted" (Band(1.0, 0.0)) Hard
                        criterion "move" (Stability(-1.0, LiveModel)) Hard
                        criterion "tol" (Concordance(SourceRef "e", 0.0, -1.0)) Hard
                        criterion "weight" (Sign Positive) (Soft(-1.0))
                        criterion "order" (Ordering [ "a"; "a" ]) Hard
                        criterion "nan" (Band(nan, 1.0)) Hard ]

              for expected in
                  [ BlankCriterionId
                    DuplicateCriterion "dup"
                    InvertedBand("inverted", 1.0, 0.0)
                    NegativeMove("move", -1.0)
                    NegativeTolerance("tol", -1.0)
                    NegativeWeight("weight", -1.0)
                    DegenerateOrdering "order"
                    NonFiniteNumber "nan" ] do
                  Expect.contains refusals expected (sprintf "%A" expected)
          }

          test "a set is checked against a dialect's catalogue before it is registered" {
              let catalogue: QuantityDeclaration list =
                  [ { Name = "estimate"
                      Unit = None
                      Admits = [ SignKind; BandKind ]
                      Shapes = []
                      Description = "d" }
                    { Name = "shape"
                      Unit = None
                      Admits = [ ShapeKind ]
                      Shapes = [ "flat" ]
                      Description = "d" } ]

              let refusals =
                  Criteria.checkAgainst
                      catalogue
                      [ criterion "ok" (Sign Positive) Hard
                        { criterion "q" (Sign Positive) Hard with
                            Quantity = "nowhere" }
                        criterion "k" (Stability(0.1, LiveModel)) Hard
                        { criterion "u" (Sign Positive) Hard with
                            Unit = Some kg }
                        { criterion "sh" (Shape "wavy") Hard with
                            Quantity = "shape" } ]

              Expect.equal
                  refusals
                  [ UndeclaredQuantity("q", "nowhere", [ "estimate"; "shape" ])
                    InadmissibleExpectation("k", "estimate", StabilityKind, [ SignKind; BandKind ])
                    UnitDisagrees("u", "estimate", Some kg, None)
                    UndeclaredShape("sh", "shape", "wavy", [ "flat" ]) ]
                  "each refusal names what is declarable"

              for r in refusals do
                  Expect.isNotEmpty (CriterionRefusal.describe r) "described"
          }

          test "the hash is order-blind, and moves with any change to any criterion" {
              let a = criterion "a" (Sign Positive) Hard
              let b = criterion "b" (Band(0.0, 1.0)) Report
              Expect.equal (Criteria.hash [ a; b ]) (Criteria.hash [ b; a ]) "order-blind"
              Expect.notEqual (Criteria.hash [ a; b ]) (Criteria.hash [ { a with Force = Report }; b ]) "the force"

              Expect.notEqual
                  (Criteria.hash [ a ])
                  (Criteria.hash [ { a with Source = SourceRef "another" } ])
                  "the source"
          } ]

// ---- the record --------------------------------------------------------------

let private fitted () =
    foldOrFail
        [ seedOp "root"
          forkOp "a" "root"
          Annotate
              { StateId = "a"
                Snapshot = outcome "h-a" } ]

let private orFail (r: Result<ExplorationOp, ScoringRefusal>) =
    match r with
    | Ok op -> op
    | Error refusal -> failtest (ScoringRefusal.describe refusal)

let private apply (op: ExplorationOp) (e: Exploration) =
    match Reducer.apply op e with
    | Ok e -> e
    | Error r -> failtest (Rejection.describe r)

let private hardSet = [ criterion "c1" (Sign Positive) Hard ]

[<Tests>]
let registrationTests =
    testList
        "Criteria / pre-registration and the record"
        [ test "a set registered before any fit is the run's pre-registration, and needs no reason" {
              let e = foldOrFail [ seedOp "root" ]
              let e = apply (orFail (Scoring.register e hardSet "" "curator" "t0")) e
              Expect.equal ((Scoring.current e) |> Option.map (fun r -> r.Hash)) (Some(Criteria.hash hardSet)) "current"
          }

          test "once the run has started, a change of rules needs a reason, and is recorded with it" {
              let e = fitted ()

              match Scoring.register e hardSet "  " "curator" "t1" with
              | Error(UnreasonedChange h) -> Expect.equal h (Criteria.hash hardSet) "names the set"
              | other -> failtestf "expected an unreasoned-change refusal, got %A" other

              let e =
                  apply (orFail (Scoring.register e hardSet "the first rules" "curator" "t1")) e

              let changed = [ criterion "c2" (Sign Negative) Hard ]
              Expect.isError (Scoring.register e changed "" "curator" "t2") "a mid-run change without a reason"

              let e =
                  apply (orFail (Scoring.register e changed "the estimate was mis-signed" "curator" "t2")) e

              Expect.equal
                  (e.Criteria |> List.map (fun r -> r.Reason))
                  [ "the first rules"; "the estimate was mis-signed" ]
                  "both acts are on the record, in order"
          }

          test "an ill-formed set is refused at registration" {
              match Scoring.register (fitted ()) [ criterion "b" (Band(2.0, 1.0)) Hard ] "r" "c" "t" with
              | Error(InvalidCriteria [ InvertedBand _ ]) -> ()
              | other -> failtestf "expected the inverted band, got %A" other
          }

          test "a scorecard records the hash that judged it, and later scorecards record a changed set" {
              let e = fitted ()
              let e = apply (orFail (Scoring.register e hardSet "first" "curator" "t1")) e

              let e =
                  apply (orFail (Scoring.judge Criteria.noBaselines e "a" (compositeKey "h-a") (reads -1.0) "t2")) e

              let changed = [ criterion "c2" (Sign Negative) Hard ]
              let e = apply (orFail (Scoring.register e changed "second" "curator" "t3")) e
              let e = apply (forkOp "b" "root") e

              let e =
                  apply
                      (Annotate
                          { StateId = "b"
                            Snapshot = outcome "h-b" })
                      e

              let e =
                  apply (orFail (Scoring.judge Criteria.noBaselines e "b" (compositeKey "h-b") (reads -1.0) "t4")) e

              let history = Scoring.scorecards e |> List.map (fun (s, _, c) -> s, c.CriteriaHash)

              Expect.equal
                  history
                  [ "a", Criteria.hash hardSet; "b", Criteria.hash changed ]
                  "which set judged which branch"

              Expect.equal
                  (Scoring.registration (Criteria.hash hardSet) e |> Option.map (fun r -> r.Reason))
                  (Some "first")
                  "and the hash resolves to the set and its reason"
          }

          test "a scorecard citing a set the record never registered is refused" {
              let e = fitted ()

              let record =
                  { Key = compositeKey "h-a"
                    Snapshot = reads 1.0
                    Scorecard = Some(Criteria.evaluate Criteria.noBaselines hardSet (reads 1.0))
                    RecordedAt = "t"
                    Rescored = None }

              match Scoring.score e "a" record with
              | Error(UnregisteredCriteria(h, [])) -> Expect.equal h (Criteria.hash hardSet) "names the hash"
              | other -> failtestf "expected an unregistered-criteria refusal, got %A" other
          }

          test "with no set registered, judging records the snapshot and no scorecard" {
              let e = fitted ()

              let e =
                  apply (orFail (Scoring.judge Criteria.noBaselines e "a" (compositeKey "h-a") (reads 1.0) "t")) e

              Expect.equal
                  ((Query.tryState "a" e |> Option.get).Outputs |> List.map (fun o -> o.Scorecard))
                  [ None ]
                  "a snapshot without a question"
          }

          test "the fold joins an output record to a recorded fit, once" {
              let e = fitted ()

              let record key =
                  Score
                      { StateId = "a"
                        Record =
                          { Key = key
                            Snapshot = reads 1.0
                            Scorecard = None
                            RecordedAt = "t"
                            Rescored = None } }

              match Reducer.apply (record (compositeKey "h-unfitted")) e with
              | Error(UnknownOutcome("a", k)) -> Expect.equal k (compositeKey "h-unfitted") "names the key"
              | other -> failtestf "expected unknown-outcome, got %A" other

              let e = apply (record (compositeKey "h-a")) e

              match Reducer.apply (record (compositeKey "h-a")) e with
              | Error(DuplicateOutput("a", _)) -> ()
              | other -> failtestf "expected duplicate-output, got %A" other

              Expect.equal
                  ((Query.tryState "a" e |> Option.get).Outcomes |> List.map (fun o -> o.Key))
                  [ compositeKey "h-a" ]
                  "the outcome and its composite key are untouched"
          }

          test "the fold refuses a registration whose hash is not its set's" {
              let op =
                  Register
                      { Registration =
                          { Hash = "not-the-hash"
                            Criteria = hardSet
                            Reason = ""
                            RegisteredBy = "c"
                            RegisteredAt = "t" } }

              match Reducer.apply op (fitted ()) with
              | Error(CriteriaHashMismatch("not-the-hash", minted)) ->
                  Expect.equal minted (Criteria.hash hardSet) "minted"
              | other -> failtestf "expected a hash mismatch, got %A" other
          }

          test "registrations and output records replay line by line, and survive the history's serialisation" {
              let e0 = fitted ()

              let ops =
                  [ seedOp "root"
                    forkOp "a" "root"
                    Annotate
                        { StateId = "a"
                          Snapshot = outcome "h-a" }
                    orFail (Scoring.register e0 hardSet "first" "curator" "t1")
                    forkOp "b" "root"
                    Score
                        { StateId = "a"
                          Record =
                            { Key = compositeKey "h-a"
                              Snapshot = reads 1.0
                              Scorecard = Some(Criteria.evaluate Criteria.noBaselines hardSet (reads 1.0))
                              RecordedAt = "t2"
                              Rescored = None } } ]

              let s = sessionOrFail ops

              match Session.replayState "a" s with
              | Error m -> failtest m
              | Ok line ->
                  Expect.equal
                      (Query.tryState "a" line |> Option.map (fun st -> List.length st.Outputs))
                      (Some 1)
                      "a's line"

                  Expect.isEmpty
                      line.Criteria
                      "the registration is the run's, on no branch's line, and the fold does not need it"

              match Session.ofJsonl hashFn (Session.toJsonl s) with
              | Error m -> failtest m
              | Ok back ->
                  // The read-back record folds in the D34 global order, which may interleave
                  // concurrent lines differently from submission; what it must carry is the same
                  // registration and the same output record.
                  Expect.equal back.Record.Criteria s.Record.Criteria "the registration is in it"

                  Expect.equal
                      (Query.tryState "a" back.Record |> Option.map (fun st -> st.Outputs))
                      (Query.tryState "a" s.Record |> Option.map (fun st -> st.Outputs))
                      "and the output record"
          } ]

[<Tests>]
let codecTests =
    testList
        "Criteria / the codec"
        [ test "every expectation, force and value round-trips" {
              let set =
                  [ criterion "a" (Sign Negative) Hard
                    { criterion "b" (Band(-1.0, 1.0)) (Soft 0.5) with
                        Scope = "part-b"
                        Unit = Some kg
                        Strength = Firm
                        Routine = None }
                    criterion "c" (Ordering [ "x"; "y" ]) Report
                    criterion "d" (Shape "flat") Hard
                    criterion "e" (Stability(0.3, SiblingSet)) Hard
                    criterion "f" (Concordance(SourceRef "ev", 2.0, 0.5)) (Soft 1.0) ]

              Expect.equal (Wire.parseCriteria (Wire.renderCriteria set)) (Ok(Criteria.canonicalOrder set)) "criteria"

              let snapshot =
                  snapshotOf
                      [ quantity "estimate" "" (Scalar 1.5)
                        quantity "estimate-interval" "part-b" (Interval(0.0, 2.0))
                        quantity "spread" "" (Distribution(Map.ofList [ "p10", 0.1; "p90", 0.9 ]))
                        { quantity "shape" "" (Categorical "flat") with
                            Unit = Some kg } ]

              Expect.equal (Wire.parseOutputSnapshot (Wire.renderOutputSnapshot snapshot)) (Ok snapshot) "snapshot"

              let card = Criteria.evaluate Criteria.noBaselines set snapshot
              Expect.equal (Wire.parseScorecard (Wire.renderScorecard card)) (Ok card) "scorecard"
          }

          test "an exploration whose registration names another set does not decode" {
              let e = foldOrFail [ seedOp "root" ]
              let e = apply (orFail (Scoring.register e hardSet "" "c" "t")) e
              let bytes = Wire.renderExploration e
              let forged = bytes.Replace(Criteria.hash hardSet, String.replicate 64 "0")
              Expect.isOk (Wire.parseExploration bytes) "the record as written"
              Expect.isError (Wire.parseExploration forged) "the record with its hash replaced"
          }

          test "a record with no outputs or criteria keeps its bytes" {
              let e = fitted ()
              let bytes = Wire.renderExploration e
              Expect.isFalse (bytes.Contains "\"outputs\"") "no outputs key"
              Expect.isFalse (bytes.Contains "\"criteria\"") "no criteria key"
          } ]

// ---- the row names the quantity it read (D56) -------------------------------

[<Tests>]
let quantityRefTests =
    testList
        "Criteria / a row names the quantity it read"
        [ test "a row that read one quantity names it, in the quantity's scope and unit, beside its value" {
              let c =
                  { criterion "a" (Band(0.0, 2.0)) Hard with
                      Scope = "part-b"
                      Unit = Some kg }

              let row =
                  rowOf
                      c
                      Criteria.noBaselines
                      (snapshotOf
                          [ { quantity "estimate" "part-b" (Scalar 1.5) with
                                Unit = Some kg } ])

              Expect.equal row.Verdict Pass "judged"

              Expect.equal
                  row.Quantity
                  (Some
                      { Name = "estimate"
                        Scope = "part-b"
                        Unit = Some kg })
                  "the quantity it read"
          }

          test "a row names a quantity exactly where it shows a value" {
              let shapeOverNumber = criterion "s" (Shape "flat") Report

              let rows =
                  [ rowOf (criterion "absent" (Sign Positive) Hard) Criteria.noBaselines (snapshotOf [])
                    rowOf
                        { criterion "other-unit" (Sign Positive) Hard with
                            Unit = Some kg }
                        Criteria.noBaselines
                        (reads 1.0)
                    rowOf (criterion "o" (Ordering [ "x"; "y" ]) Hard) Criteria.noBaselines (reads 1.0)
                    rowOf shapeOverNumber Criteria.noBaselines (reads 1.0)
                    rowOf (criterion "stable" (Stability(0.1, LiveModel)) Hard) Criteria.noBaselines (reads 1.0)
                    rowOf
                        (criterion "spread" (Band(0.0, 1.0)) (Soft 1.0))
                        Criteria.noBaselines
                        (snapshotOf [ quantity "estimate" "" (Distribution(Map.ofList [ "p50", 0.5 ])) ]) ]

              for r in rows do
                  Expect.equal
                      r.Quantity.IsSome
                      r.Value.IsSome
                      (r.CriterionId + ": a name where, and only where, a value")

              Expect.equal
                  (rows
                   |> List.filter (fun r -> r.Quantity.IsSome)
                   |> List.map (fun r -> r.CriterionId))
                  [ "s"; "stable"; "spread" ]
                  "an absent quantity, another unit and an ordering read no one quantity"
          }

          test "a shape row names the unit the quantity states, which it reads without comparing" {
              let row =
                  rowOf
                      (criterion "s" (Shape "flat") Report)
                      Criteria.noBaselines
                      (snapshotOf
                          [ { quantity "estimate" "" (Categorical "flat") with
                                Unit = Some kg } ])

              Expect.equal (row.Quantity |> Option.bind (fun q -> q.Unit)) (Some kg) "the quantity's unit"
          }

          test "the row's quantity rides the codec, and a row without one keeps its bytes" {
              let card = Criteria.evaluate Criteria.noBaselines hardSet (reads 0.5)

              let bare =
                  { card with
                      Rows = card.Rows |> List.map (fun r -> { r with Quantity = None }) }

              let hash = Criteria.hash hardSet

              // The bytes a row wrote before it named its quantity, unchanged.
              Expect.equal
                  (Wire.renderScorecard bare)
                  ("{\"criteriaHash\":\""
                   + hash
                   + "\",\"rows\":[{\"criterionId\":\"c1\",\"force\":{\"$type\":\"hard\"},\"margin\":0.5,\"source\":\"source-of-c1\",\"strength\":\"typical\",\"value\":{\"$type\":\"scalar\",\"value\":0.5},\"verdict\":{\"$type\":\"pass\"}}]}")
                  "a row without the member"

              Expect.equal
                  (Wire.renderScorecard card)
                  ("{\"criteriaHash\":\""
                   + hash
                   + "\",\"rows\":[{\"criterionId\":\"c1\",\"force\":{\"$type\":\"hard\"},\"margin\":0.5,\"quantity\":{\"name\":\"estimate\"},\"source\":\"source-of-c1\",\"strength\":\"typical\",\"value\":{\"$type\":\"scalar\",\"value\":0.5},\"verdict\":{\"$type\":\"pass\"}}]}")
                  "a row naming a whole-model quantity with no unit"

              let scoped =
                  { card with
                      Rows =
                          card.Rows
                          |> List.map (fun r ->
                              { r with
                                  Quantity =
                                      Some
                                          { Name = "estimate"
                                            Scope = "part-b"
                                            Unit = Some kg } }) }

              Expect.stringContains
                  (Wire.renderScorecard scoped)
                  "\"quantity\":{\"name\":\"estimate\",\"scope\":\"part-b\",\"unit\":\"kg\"}"
                  "scope and unit where there are some"

              for c in [ bare; card; scoped ] do
                  Expect.equal (Wire.parseScorecard (Wire.renderScorecard c)) (Ok c) "round-trips"
          } ]

// ---- the criteria-aware set ------------------------------------------------

let private setFixture () =
    let reading (state: StateId) (x: float) =
        Annotate
            { StateId = state
              Snapshot =
                { outcome ("h-" + state) with
                    Diagnostics = Map.ofList [ "holdoutError", x ] } }

    foldOrFail
        [ seedOp "root"
          forkOp "ref" "root"
          forkOp "near" "root"
          forkOp "nearToo" "root"
          forkOp "far" "root"
          reading "ref" 0.40
          reading "near" 0.41
          reading "nearToo" 0.42
          reading "far" 0.60 ]

let private judgeAll (set: Criterion list) (values: (StateId * float) list) (e: Exploration) =
    let e = apply (orFail (Scoring.register e set "the rules" "curator" "t")) e

    values
    |> List.fold
        (fun e (state, x) ->
            apply (orFail (Scoring.judge Criteria.noBaselines e state (compositeKey ("h-" + state)) (reads x) "t")) e)
        e

let private derive (e: Exploration) =
    match Indistinguishability.declare e "holdoutError" 0.05 EveryAlternative with
    | Error r -> failtest (IndistinguishabilityRefusal.describe r)
    | Ok d ->
        match Indistinguishability.report (Some d) "ref" e with
        | Derived s -> s
        | other -> failtestf "no set: %A" other

[<Tests>]
let indistinguishabilityTests =
    testList
        "Criteria / the criteria-aware set"
        [ test "a set with no scorecards is the set it always was" {
              let s = derive (setFixture ())
              Expect.isEmpty s.RemovedByCriteria "nothing removed"
              Expect.isEmpty s.ReferenceFailures "nothing failed"
              Expect.isFalse ((Indistinguishability.describeSet s).Contains "removed") "and the sentence is unchanged"
          }

          test "a member failing a hard criterion leaves the set, named with the criterion" {
              let e =
                  judgeAll hardSet [ "ref", 1.0; "near", -1.0; "nearToo", 1.0 ] (setFixture ())

              let before = derive (setFixture ())
              let s = derive e

              Expect.equal
                  (before.Members |> List.map (fun m -> m.State))
                  [ "ref"; "near"; "nearToo" ]
                  "within the margin"

              Expect.equal (s.Members |> List.map (fun m -> m.State)) [ "ref"; "nearToo" ] "and passing"
              Expect.equal (s.RemovedByCriteria |> List.map (fun r -> r.State, r.Criteria)) [ "near", [ "c1" ] ] "named"

              Expect.stringContains
                  (Indistinguishability.describeSet s)
                  "removed by declared hard criteria ('near': c1)"
                  "and said"
          }

          test "a soft or report failure removes nothing, and an unscored member stays" {
              let soft =
                  [ criterion "s" (Sign Positive) (Soft 1.0)
                    criterion "r" (Sign Positive) Report ]

              let s = derive (judgeAll soft [ "near", -1.0 ] (setFixture ()))
              Expect.equal (s.Members |> List.map (fun m -> m.State)) [ "ref"; "near"; "nearToo" ] "all stay"
          }

          test "a reference failing a hard criterion stays the anchor and says so" {
              let s = derive (judgeAll hardSet [ "ref", -1.0 ] (setFixture ()))
              Expect.equal (s.Members |> List.head).State "ref" "still the anchor"
              Expect.equal s.ReferenceFailures [ "c1" ] "its failure named"
          }

          test "the set's new fields round-trip, and are absent when empty" {
              let s = derive (judgeAll hardSet [ "near", -1.0 ] (setFixture ()))
              let r = Derived s

              Expect.equal
                  (Wire.parseIndistinguishabilityReport (Wire.renderIndistinguishabilityReport r))
                  (Ok r)
                  "round-trip"

              Expect.isFalse
                  ((Wire.renderIndistinguishabilityReport (Derived(derive (setFixture ())))).Contains
                      "removedByCriteria")
                  "absent when empty"
          }

          test "across a forest, a branch the criteria removed is its own row, never 'separated'" {
              let unjudged = setFixture ()
              let judged = judgeAll hardSet [ "near", -1.0 ] (setFixture ())

              let forest =
                  { Forest.empty "f" "criteria" with
                      Siblings =
                          [ { Sibling = "unit-a"
                              Label = "a"
                              ExplorationRef = "ref:a" }
                            { Sibling = "unit-b"
                              Label = "b"
                              ExplorationRef = "ref:b" } ] }

              let decl =
                  match Indistinguishability.declare unjudged "holdoutError" 0.05 EveryAlternative with
                  | Ok d -> Some d
                  | Error r -> failtest (IndistinguishabilityRefusal.describe r)

              let view =
                  Indistinguishability.forestView
                      decl
                      "ref"
                      forest
                      (Map.ofList [ "unit-a", unjudged; "unit-b", judged ])

              let near = view.Recurrence |> List.find (fun r -> r.State = "near")
              Expect.equal near.IndistinguishableIn [ "unit-a" ] "indistinguishable where unjudged"
              Expect.equal near.RemovedByCriteriaIn [ "unit-b" ] "removed where judged"
              Expect.isEmpty near.SeparatedIn "and never separated"
          } ]
