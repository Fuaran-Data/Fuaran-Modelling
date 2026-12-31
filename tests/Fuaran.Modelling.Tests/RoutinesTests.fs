// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.RoutinesTests

// Registered, validated routines (D53): the register and its lifecycle, who may validate, the
// as-of lookup, snapshot provenance, criteria judged under routine status, the explicit re-score,
// the binding through the seam with its derivation check, the specification document's member,
// and the wire.

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.DialectSeam
open Fuaran.Modelling.Tests.Sample

let private v1 = ReferenceDialect.decomposition
let private v2 = ReferenceDialect.decompositionV2

let private registrationOf (r: RoutineRef) (derivation: RoutineDerivation option) : RoutineRegistration =
    { Routine = r
      Dialects = [ ReferenceDialect.dialectId ]
      Outputs = [ { Quantity = "share"; Unit = None } ]
      Derivation = derivation
      Reason = "decompose each fit into term shares"
      RegisteredBy = "curator"
      RegisteredAt = "2026-01-01T00:00:00Z" }

let private register (r: RoutineRef) =
    RegisterRoutine { Registration = registrationOf r None }

let private passingRun (r: RoutineRef) : VectorRun =
    { Routine = r
      VectorSetHash = "sha256:" + String.replicate 64 "b"
      Results =
        [ { Vector = "two-terms"
            Passed = true
            Detail = "" } ]
      RunBy = "curator"
      RunAt = "2026-01-02T00:00:00Z" }

let private validation (r: RoutineRef) (actor: RoutineActor) (at: string) : ValidateRoutineOp =
    { Routine = r
      VectorSetHash = (passingRun r).VectorSetHash
      AcceptedBy = actor
      AcceptedAt = at
      Reason = "the vectors pass" }

let private validated (r: RoutineRef) (at: string) =
    [ RecordValidation { Run = passingRun r }
      ValidateRoutine(validation r (PersonActor "curator") at) ]

let private retire (r: RoutineRef) (at: string) =
    RetireRoutine
        { Routine = r
          RetiredBy = "curator"
          RetiredAt = at
          Reason = "superseded" }

/// A seeded record with one fitted branch `s1` and the first version registered.
let private baseOps =
    [ seedOp "s0"
      forkOp "s1" "s0"
      Annotate
          { StateId = "s1"
            Snapshot = outcome "h-s1" }
      register v1 ]

let private fold (ops: ExplorationOp list) = Reducer.applyAll ops Exploration.empty

let private refusedWith (ops: ExplorationOp list) : string option =
    match fold ops with
    | Error(_, RoutineRefused r) -> Some(RoutineRefusal.code r)
    | _ -> None

let private shareCriterion (force: Force) : Criterion =
    { Id = "share-band"
      Quantity = "share"
      Scope = "term-a"
      Unit = None
      Expectation = Band(0.0, 1.0)
      Force = force
      Source = SourceRef "decomposition-guide"
      Strength = Typical
      Routine = Some v1 }

let private shares (r: RoutineRef option) : OutputSnapshot =
    { Quantities =
        [ { Name = "share"
            Scope = "term-a"
            Unit = None
            Value = Scalar 0.75
            Routine = r } ] }

/// The reference dialect with another routine catalogue: its outputs, and the routines given.
let private declaring (declared: RoutineDeclaration list) : IDialect<ReferenceSpec> =
    let r = ReferenceDialect.dialect
    let outputs = box r :?> IOutputProjection
    let catalogue = box r :?> IRoutineCatalogue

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
      interface IOutputProjection with
          member _.Quantities = outputs.Quantities
          member _.Snapshot artifact = outputs.Snapshot artifact
      interface IRoutineCatalogue with
          member _.Routines = declared
          member _.Run routine artifact = catalogue.Run routine artifact

          member _.ApplyDerivation predecessor payload =
              catalogue.ApplyDerivation predecessor payload }

/// The reference dialect's first routine, declared under another definition hash.
let private declaredUnder (hash: string) : RoutineDeclaration =
    { List.head ReferenceDialect.routines with
        Routine = { v1 with DefinitionHash = hash } }

/// The conformance pack over a corpus that carries no routine fixture, and no invariant fixture
/// for a dialect that declares none.
let private packWithoutRoutineFixtures (d: IDialect<ReferenceSpec>) =
    Conformance.run
        d
        { CorpusFixtures.corpus with
            Invariants = []
            Routines = [] }

let private standing (e: Exploration) (r: RoutineRef) = Routines.status r e.Routines

[<Tests>]
let registerTests =
    testList
        "Routines / the register"
        [ test "registration starts a routine Registered, and validation by a person makes it Validated" {
              let e = foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z")
              Expect.equal (Routines.status v1 e.Routines) (Some RoutineValidated) "validated"

              let entry = Routines.tryEntry v1 e.Routines |> Option.get

              Expect.equal
                  (entry.Transitions |> List.map (fun t -> t.Status))
                  [ RoutineRegistered; RoutineValidated ]
                  "every transition recorded, in order"

              Expect.isTrue
                  (entry.Transitions |> List.forall (fun t -> t.Reason <> "" && t.By <> ""))
                  "actor and reason"
          }

          test "a registration with no reason, no output or a blank identity is refused" {
              let refusedRegistration (g: RoutineRegistration) =
                  refusedWith (baseOps @ [ RegisterRoutine { Registration = g } ])

              Expect.equal
                  (refusedRegistration
                      { registrationOf v2 None with
                          Reason = " " })
                  (Some "unreasonedTransition")
                  "reason"

              Expect.equal
                  (refusedRegistration
                      { registrationOf v2 None with
                          Outputs = [] })
                  (Some "malformedRoutine")
                  "outputs"

              Expect.equal
                  (refusedRegistration (registrationOf { v2 with DefinitionHash = "" } None))
                  (Some "malformedRoutine")
                  "hash"

              Expect.equal (refusedWith (baseOps @ [ register v1 ])) (Some "duplicateRoutine") "duplicate"
          }

          test
              "a definition hash that is not a content address cannot be newly registered, and the refusal says what is" {
              let bare = v2.DefinitionHash.Substring 7

              let refusal (r: Result<'a, RoutineRefusal>) =
                  match r with
                  | Error(MalformedRoutine(_, _, reason)) ->
                      Expect.stringContains reason bare "names the hash"
                      Expect.stringContains reason "'sha256:' and 64 lowercase hex digits" "and the form"
                  | other -> failtestf "expected the bare digest refused, got %A" other

              let unaddressed = registrationOf { v2 with DefinitionHash = bare } None
              let op = RegisterRoutine { Registration = unaddressed }

              let bySession (r: Result<string * Session, Rejection>) =
                  match r with
                  | Error(RoutineRefused r) -> Error r
                  | Error other -> failtestf "expected a routine refusal, got %s" (Rejection.describe other)
                  | Ok _ -> Ok()

              refusal (Routines.register unaddressed Routines.empty)

              let s =
                  sessionOrFail (
                      baseOps
                      @ [ Mandate
                              { Mandate =
                                  { MandateId = "r1"
                                    Turn = { TurnId = "t1"; Cause = Instructed }
                                    Terms = Run
                                    IssuedBy = "curator"
                                    IssuedAt = "2026-01-01T00:00:00Z" } } ]
                  )

              let under (op: ExplorationOp) =
                  Under { Mandate = "r1"; Op = op; Move = None }

              refusal (bySession (Session.submit hashFn curator op s))
              refusal (bySession (Session.submit hashFn curator (under op) s))

              // The control: the same submissions, stating the address.
              for op in [ register v2; under (register v2) ] do
                  Expect.isOk (bySession (Session.submit hashFn curator op s)) "an address is registered"
          }

          test "a record made before the rule loads, replays to the same hashes, and can be registered past" {
              // Written by the build before D70: a routine registered under a bare digest, and
              // then run and validated. The node ids are the content hashes that build minted.
              let written =
                  [ """{"node":true,"id":"3d44f66c","parents":[],"actor":{"kind":"human","id":"curator"},"op":{"$type":"seed","label":"root","payload":{"body":"{\"v\":0}","dialect":"reference","format":"json","specHash":"h-s0"},"stateId":"s0"}}"""
                    """{"node":true,"id":"b48c3bcf","parents":["b7cd7689"],"actor":{"kind":"human","id":"curator"},"op":{"$type":"validateRoutine","acceptedAt":"2026-01-02T00:00:00Z","acceptedBy":{"id":"curator","kind":"person"},"reason":"the vectors pass","routine":{"definitionHash":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","id":"additive-decomposition","version":"1"},"vectorSetHash":"sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}}"""
                    """{"node":true,"id":"b7cd7689","parents":["f8d24f99"],"actor":{"kind":"human","id":"curator"},"op":{"$type":"recordValidation","run":{"results":[{"passed":true,"vector":"two-terms"}],"routine":{"definitionHash":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","id":"additive-decomposition","version":"1"},"runAt":"2026-01-02T00:00:00Z","runBy":"curator","vectorSetHash":"sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}}}"""
                    """{"node":true,"id":"f8d24f99","parents":["3d44f66c"],"actor":{"kind":"human","id":"curator"},"op":{"$type":"registerRoutine","registration":{"dialects":["reference"],"outputs":[{"quantity":"share"}],"reason":"decompose each fit into term shares","registeredAt":"2026-01-01T00:00:00Z","registeredBy":"curator","routine":{"definitionHash":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","id":"additive-decomposition","version":"1"}}}}""" ]
                  |> String.concat "\n"

              let old =
                  { v1 with
                      DefinitionHash = String.replicate 64 "c" }

              match Session.ofJsonl hashFn written with
              | Error m -> failtestf "the record did not load: %s" m
              | Ok s ->
                  Expect.equal (Session.toJsonl s) written "byte for byte, every node under its own id"
                  Expect.isTrue (Session.verify hashFn s) "and every id the hash of what it holds"
                  Expect.equal (standing s.Record old) (Some RoutineValidated) "with its standing"

                  match Session.replayTo s "b48c3bcf" with
                  | Ok line -> Expect.equal line s.Record "the line replays to the same record"
                  | Error m -> failtestf "the line did not replay: %s" m

                  // The remedy: a new version, stating the address and deriving from the old one.
                  let next =
                      registrationOf
                          { v2 with Id = old.Id }
                          (Some
                              { ReferenceDialect.decompositionDerivation with
                                  Predecessor = old })

                  match Session.submit hashFn curator (RegisterRoutine { Registration = next }) s with
                  | Ok(_, s') ->
                      Expect.equal (Routines.supersededBy old s'.Record.Routines) [ next.Routine ] "superseded"
                  | Error r -> failtestf "the new version was refused: %s" (Rejection.describe r)
          }

          test "a vector run citing another definition hash is refused by name" {
              let run =
                  { passingRun v1 with
                      Routine =
                          { v1 with
                              DefinitionHash = "sha256:other" } }

              match fold (baseOps @ [ RecordValidation { Run = run } ]) with
              | Error(_, RoutineRefused(RoutineHashMismatch(id, version, stated, recorded))) ->
                  Expect.equal
                      (id, version, stated, recorded)
                      (v1.Id, v1.Version, "sha256:other", v1.DefinitionHash)
                      "names both"
              | other -> failtestf "expected a hash mismatch, got %A" other
          }

          test "validation by a policy or a peer actor is refused by name" {
              for actor in [ PolicyActor "auto-accept"; PeerActor "reviewer-agent" ] do
                  match
                      fold (
                          baseOps
                          @ [ RecordValidation { Run = passingRun v1 }
                              ValidateRoutine(validation v1 actor "2026-01-02T00:00:00Z") ]
                      )
                  with
                  | Error(_, RoutineRefused(ValidationNotByPerson(_, _, kind, id))) ->
                      Expect.equal (kind, id) (RoutineActor.kind actor, RoutineActor.id actor) "names the actor"
                  | other -> failtestf "expected a refusal for %A, got %A" actor other
          }

          test "an agent node submitting a validation is refused, whatever the op names" {
              let s = sessionOrFail (baseOps @ [ RecordValidation { Run = passingRun v1 } ])

              match Session.submit hashFn explorer (ValidateRoutine(validation v1 (PersonActor "curator") "t")) s with
              | Error(RoutineRefused(ValidationNotByPerson(_, _, "agent", _))) -> ()
              | other -> failtestf "expected the agent refused, got %A" other

              match Session.submit hashFn curator (ValidateRoutine(validation v1 (PersonActor "curator") "t")) s with
              | Ok _ -> ()
              | Error r -> failtestf "a person's validation was refused: %s" (Rejection.describe r)
          }

          test "validation needs a recorded run whose vectors all pass" {
              Expect.equal
                  (refusedWith (baseOps @ [ ValidateRoutine(validation v1 (PersonActor "curator") "t") ]))
                  (Some "noVectorRun")
                  "no run"

              let failing =
                  { passingRun v1 with
                      Results =
                          [ { Vector = "two-terms"
                              Passed = false
                              Detail = "the shares add to 0.9" } ] }

              Expect.equal
                  (refusedWith (
                      baseOps
                      @ [ RecordValidation { Run = failing }
                          ValidateRoutine(validation v1 (PersonActor "curator") "t") ]
                  ))
                  (Some "vectorsFailed")
                  "a failing vector"
          }

          test "a retired routine takes no further run, validation or retirement" {
              let retired = baseOps @ [ retire v1 "2026-01-03T00:00:00Z" ]

              Expect.equal
                  (refusedWith (retired @ [ RecordValidation { Run = passingRun v1 } ]))
                  (Some "routineRetired")
                  "run"

              Expect.equal (refusedWith (retired @ [ retire v1 "t" ])) (Some "routineRetired") "retire"
          }

          test "a new version names its predecessor and starts Registered; a foreign predecessor is refused" {
              let e =
                  foldOrFail (
                      baseOps
                      @ validated v1 "2026-01-02T00:00:00Z"
                      @ [ RegisterRoutine
                              { Registration = registrationOf v2 (Some ReferenceDialect.decompositionDerivation) } ]
                  )

              Expect.equal (Routines.status v2 e.Routines) (Some RoutineRegistered) "a new version starts Registered"
              Expect.equal (Routines.supersededBy v1 e.Routines) [ v2 ] "the successor reads as superseding"

              let foreign =
                  { ReferenceDialect.decompositionDerivation with
                      Predecessor = { v1 with Id = "another-routine" } }

              Expect.isSome
                  (refusedWith (
                      baseOps
                      @ [ RegisterRoutine { Registration = registrationOf v2 (Some foreign) } ]
                  ))
                  "a predecessor that is another routine"
          }

          test "the as-of lookup answers which version was valid at an instant" {
              let e =
                  foldOrFail (
                      baseOps
                      @ validated v1 "2026-01-02T00:00:00Z"
                      @ [ RegisterRoutine
                              { Registration = registrationOf v2 (Some ReferenceDialect.decompositionDerivation) } ]
                      @ [ RecordValidation { Run = passingRun v2 }
                          ValidateRoutine(validation v2 (PersonActor "curator") "2026-01-05T00:00:00Z")
                          retire v1 "2026-01-05T00:00:00Z" ]
                  )

              Expect.equal (Routines.validAt "2026-01-01T12:00:00Z" v1.Id e.Routines) None "nothing valid yet"
              Expect.equal (Routines.validAt "2026-01-03T00:00:00Z" v1.Id e.Routines) (Some v1) "the first version"
              Expect.equal (Routines.validAt "2026-01-06T00:00:00Z" v1.Id e.Routines) (Some v2) "the second version"

              Expect.equal
                  (Routines.statusAt "2026-01-03T00:00:00Z" v1 e.Routines)
                  (Some RoutineValidated)
                  "status as of"

              Expect.equal (Routines.status v1 e.Routines) (Some RoutineRetired) "status now"
          }

          test "blank actor, blank quantity, and non-monotonic transition timestamps are refused" {
              let blankActorReg =
                  { registrationOf v1 None with
                      RegisteredBy = "  " }

              match Routines.register blankActorReg Routines.empty with
              | Error(MalformedRoutine _) -> ()
              | other -> failtestf "blank RegisteredBy should be refused: %A" other

              let blankQtyReg =
                  { registrationOf v1 None with
                      Outputs = [ { Quantity = " "; Unit = None } ] }

              match Routines.register blankQtyReg Routines.empty with
              | Error(MalformedRoutine _) -> ()
              | other -> failtestf "blank output quantity should be refused: %A" other

              let book =
                  Routines.empty
                  |> fun b ->
                      match Routines.register (registrationOf v1 None) b with
                      | Ok b' -> b'
                      | Error e -> failtestf "register: %A" e
                  |> fun b ->
                      match Routines.recordRun (passingRun v1) b with
                      | Ok b' -> b'
                      | Error e -> failtestf "recordRun: %A" e

              match
                  Routines.validate v1 (passingRun v1).VectorSetHash (PersonActor " ") "2026-01-02T00:00:00Z" "ok" book
              with
              | Error(MalformedRoutine _) -> ()
              | other -> failtestf "blank validator actor should be refused: %A" other

              // Timestamp earlier than RegisteredAt (2026-01-01T00:00:00Z) must be refused.
              match
                  Routines.validate
                      v1
                      (passingRun v1).VectorSetHash
                      (PersonActor "curator")
                      "2025-12-31T23:59:59Z"
                      "ok"
                      book
              with
              | Error(MalformedRoutine _) -> ()
              | other -> failtestf "non-monotonic validation timestamp should be refused: %A" other

              // Fractional-second UTC timestamp comparisons in statusAt.
              let bookVal =
                  match
                      Routines.validate
                          v1
                          (passingRun v1).VectorSetHash
                          (PersonActor "curator")
                          "2026-01-02T00:00:00Z"
                          "ok"
                          book
                  with
                  | Ok b' -> b'
                  | Error e -> failtestf "validate: %A" e

              Expect.equal
                  (Routines.statusAt "2026-01-02T00:00:00.500Z" v1 bookVal)
                  (Some RoutineValidated)
                  "fractional second after validation sees RoutineValidated"
          } ]

[<Tests>]
let judgingTests =
    testList
        "Routines / judging through a routine"
        [ test "a hard criterion over an unvalidated routine is refused at registration; a report criterion is not" {
              let e = foldOrFail baseOps

              match Scoring.register e [ shareCriterion Hard ] "the share" "curator" "t" with
              | Error(RoutineFindings [ UnvalidatedRoutineActs("share-band", _, _, RoutineRegistered) ]) -> ()
              | other -> failtestf "expected the hard criterion refused, got %A" other

              Expect.isOk (Scoring.register e [ shareCriterion Report ] "the share" "curator" "t") "report only"
          }

          test "the set's hash covers the routine a criterion names, and a set naming none keeps its hash" {
              let plain =
                  { shareCriterion Hard with
                      Routine = None }

              Expect.notEqual
                  (Criteria.hash [ shareCriterion Hard ])
                  (Criteria.hash [ plain ])
                  "the routine is in the hash"

              Expect.notEqual
                  (Criteria.hash [ shareCriterion Hard ])
                  (Criteria.hash
                      [ { shareCriterion Hard with
                            Routine = Some v2 } ])
                  "swapping the routine is a change of rules"

              Expect.isFalse ((Wire.renderCriteria [ plain ]).Contains "\"routine\"") "absent when none"
          }

          test "judged under the register, rows cite the routine and its status, and only a validated routine acts" {
              let e = foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z")

              let row (e: Exploration) (force: Force) =
                  (Criteria.evaluateUnder (standing e) Criteria.noBaselines [ shareCriterion force ] (shares (Some v1)))
                      .Rows
                  |> List.exactlyOne

              let valid = row e Hard
              Expect.equal valid.Verdict Pass "a validated routine's quantity acts"

              Expect.equal
                  valid.Routines
                  [ { Routine = v1
                      Status = RoutineValidated } ]
                  "cited with its status"

              let retired =
                  foldOrFail (
                      baseOps
                      @ validated v1 "2026-01-02T00:00:00Z"
                      @ [ retire v1 "2026-01-03T00:00:00Z" ]
                  )

              let hardRow = row retired Hard

              match hardRow.Verdict with
              | Unevaluated _ -> ()
              | other -> failtestf "a retired routine's quantity acted: %A" other

              Expect.equal hardRow.Value (Some(Scalar 0.75)) "the value is still shown"
              Expect.equal hardRow.Margin None "and no margin is claimed"
              Expect.equal (row retired Report).Verdict Pass "a report row is judged as ever"
          }

          test "a criterion naming a routine does not read another routine's quantity" {
              let row =
                  (Criteria.evaluateUnder
                      (fun _ -> Some RoutineValidated)
                      Criteria.noBaselines
                      [ shareCriterion Hard ]
                      (shares (Some v2)))
                      .Rows
                  |> List.exactlyOne

              match row.Verdict with
              | Unevaluated _ -> ()
              | other -> failtestf "read a quantity from another version: %A" other
          }

          test "once a run declares routines, an unattributed quantity is refused" {
              let e = foldOrFail baseOps

              let record =
                  { Key = compositeKey "h-s1"
                    Snapshot = shares None
                    Scorecard = None
                    RecordedAt = "t"
                    Rescored = None }

              match Scoring.score e "s1" record with
              | Error(RoutineFindings [ UnattributedQuantity("share", "term-a") ]) -> ()
              | other -> failtestf "expected an unattributed quantity, got %A" other

              Expect.isOk
                  (Scoring.score
                      e
                      "s1"
                      { record with
                          Snapshot = shares (Some v1) })
                  "attributed"

              Expect.isOk
                  (Scoring.score (foldOrFail (List.take 3 baseOps)) "s1" record)
                  "a run declaring no routine reads as before"
          }

          test "a scorecard whose acting row read an unvalidated routine is refused" {
              let registered = foldOrFail baseOps
              let set = [ shareCriterion Report ]

              let withSet =
                  match Scoring.register registered set "the share" "curator" "t" with
                  | Ok op -> foldOrFail (baseOps @ [ op ])
                  | Error r -> failtestf "%s" (ScoringRefusal.describe r)

              // A card computed by a caller that ignored the routine's standing: the row acts.
              let acting =
                  { Criteria.evaluate Criteria.noBaselines [ shareCriterion Hard ] (shares (Some v1)) with
                      CriteriaHash = Criteria.hash set }

              let record =
                  { Key = compositeKey "h-s1"
                    Snapshot = shares (Some v1)
                    Scorecard = Some acting
                    RecordedAt = "t"
                    Rescored = None }

              match Scoring.score withSet "s1" record with
              | Error(RoutineFindings _) -> ()
              | other -> failtestf "expected the card refused, got %A" other
          } ]

[<Tests>]
let rescoreTests =
    testList
        "Routines / re-score"
        [ test "a re-score is an explicit op with a reason, and the record it follows stays" {
              let e = foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z")

              let record =
                  { Key = compositeKey "h-s1"
                    Snapshot = shares (Some v1)
                    Scorecard = None
                    RecordedAt = "t"
                    Rescored = None }

              let first =
                  match Scoring.score e "s1" record with
                  | Ok op -> op
                  | Error r -> failtestf "%s" (ScoringRefusal.describe r)

              let e1 = foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z" @ [ first ])

              Expect.equal
                  (refusedWith (baseOps @ validated v1 "2026-01-02T00:00:00Z" @ [ first; first ]))
                  None
                  "a second score is not a routine refusal"

              match fold (baseOps @ validated v1 "2026-01-02T00:00:00Z" @ [ first; first ]) with
              | Error(_, DuplicateOutput _) -> ()
              | other -> failtestf "a second Score must be refused as a duplicate: %A" other

              let again =
                  match Scoring.rescore e1 "s1" { record with RecordedAt = "t2" } "the routine was re-validated" with
                  | Ok op -> op
                  | Error r -> failtestf "%s" (ScoringRefusal.describe r)

              let e2 =
                  foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z" @ [ first; again ])

              let s = e2.States["s1"]
              Expect.equal (List.length s.Outputs) 2 "both records stay"

              Expect.equal
                  (s.Outputs |> List.map (fun o -> o.Rescored))
                  [ None; Some "the routine was re-validated" ]
                  "named"

              Expect.equal
                  (Scoring.outputOn "ds-1" s |> Option.map (fun o -> o.RecordedAt))
                  (Some "t2")
                  "the latest record is the one read"
          }

          test "a re-score with no prior record, or no reason, is refused" {
              let record =
                  { Key = compositeKey "h-s1"
                    Snapshot = shares (Some v1)
                    Scorecard = None
                    RecordedAt = "t"
                    Rescored = Some "why" }

              match fold (baseOps @ [ Rescore { StateId = "s1"; Record = record } ]) with
              | Error(_, NothingToRescore("s1", _)) -> ()
              | other -> failtestf "expected nothing to re-score, got %A" other

              let scored =
                  baseOps
                  @ [ Score
                          { StateId = "s1"
                            Record = { record with Rescored = None } } ]

              match
                  fold (
                      scored
                      @ [ Rescore
                              { StateId = "s1"
                                Record = { record with Rescored = Some " " } } ]
                  )
              with
              | Error(_, UnreasonedRescore("s1", _)) -> ()
              | other -> failtestf "expected an unreasoned re-score, got %A" other
          } ]

[<Tests>]
let seamTests =
    testList
        "Routines / the binding (seam 1.5)"
        [ test "the seam carries routines from 1.5, and the reference dialect declares them" {
              Expect.equal SeamVersion.current.Major 1 "a minor: the obligation is optional"
              Expect.isGreaterThanOrEqual SeamVersion.current.Minor 5 "the seam carries it from 1.5"

              Expect.equal
                  (Seam.routines ReferenceDialect.dialect |> List.map (fun r -> r.Routine))
                  [ v1; v2 ]
                  "two versions"
          }

          test "a run through the binding stamps each quantity with the routine" {
              let e = foldOrFail baseOps

              match Seam.runRoutine ReferenceDialect.dialect e v1 """{"estimates":{"term-a":3,"term-b":1}}""" with
              | Ok s ->
                  Expect.isTrue (s.Quantities |> List.forall (fun q -> q.Routine = Some v1)) "stamped"
                  Expect.equal (s.Quantities |> List.map (fun q -> q.Value)) [ Scalar 0.75; Scalar 0.25 ] "computed"
              | Error r -> failtestf "%s" (RoutineRefusal.describe r)
          }

          test "a run is refused where the record and the binding disagree" {
              let e = foldOrFail baseOps
              let artifact = """{"estimates":{"term-a":3,"term-b":1}}"""

              let code r =
                  Seam.runRoutine ReferenceDialect.dialect e r artifact
                  |> Result.mapError RoutineRefusal.code

              Expect.equal (code v2) (Error "unknownRoutine") "unregistered in the record"

              Expect.equal
                  (code
                      { v1 with
                          DefinitionHash = "sha256:other" })
                  (Error "routineHashMismatch")
                  "the record registered another hash"

              let mismatched =
                  { v1 with
                      DefinitionHash = "sha256:" + String.replicate 64 "e" }

              let e' = foldOrFail (List.take 3 baseOps @ [ register mismatched ])

              Expect.equal
                  (Seam.runRoutine ReferenceDialect.dialect e' mismatched artifact
                   |> Result.mapError RoutineRefusal.code)
                  (Error "bindingHashMismatch")
                  "the binding states another hash"

              let other = { v1 with Id = "unbound" }
              let e'' = foldOrFail (List.take 3 baseOps @ [ register other ])

              Expect.equal
                  (Seam.runRoutine ReferenceDialect.dialect e'' other artifact
                   |> Result.mapError RoutineRefusal.code)
                  (Error "notBound")
                  "no binding"
          }

          test "the snapshot through routines appends each routine's quantities to the dialect's own" {
              let e = foldOrFail baseOps

              match
                  Seam.snapshotThrough ReferenceDialect.dialect e [ v1 ] """{"estimates":{"term-a":3,"term-b":1}}"""
              with
              | Ok s ->
                  Expect.equal
                      (s.Quantities |> List.map (fun q -> q.Name, q.Routine.IsSome))
                      [ "estimate", false; "estimate", false; "share", true; "share", true ]
                      "own, then routed"
              | Error e -> failtestf "%A" e
          }

          test "registration through the seam checks the derivation reproduces the new version" {
              match
                  Seam.registerRoutine
                      ReferenceDialect.dialect
                      v2
                      (Some ReferenceDialect.decompositionDerivation)
                      "magnitudes"
                      "curator"
                      "t"
              with
              | Ok(RegisterRoutine g) ->
                  Expect.equal g.Registration.Derivation (Some ReferenceDialect.decompositionDerivation) "stored"
              | other -> failtestf "expected a registration, got %A" other

              let wrong =
                  { ReferenceDialect.decompositionDerivation with
                      Payload = """{"divide":"estimate"}""" }

              match Seam.registerRoutine ReferenceDialect.dialect v2 (Some wrong) "magnitudes" "curator" "t" with
              | Error(DerivationDisagrees(_, _, derived, stated)) ->
                  Expect.equal stated v2.DefinitionHash "states the version's hash"
                  Expect.notEqual derived stated "and what the derivation yields"
              | other -> failtestf "expected the derivation refused, got %A" other
          }

          test "a dialect declaring a routine under a bare digest fails the pack with no routine fixture to catch it" {
              let bare = v1.DefinitionHash.Substring 7

              let failures =
                  packWithoutRoutineFixtures (declaring [ declaredUnder bare ])
                  |> List.filter (fun r -> not r.Passed)

              match failures with
              | [ f ] ->
                  Expect.equal f.Code Codes.routineUnaddressed "its own code, and no other"
                  Expect.stringContains f.Detail (RoutineRef.label v1) "names the routine"
                  Expect.stringContains f.Detail bare "and the hash it states"
                  Expect.stringContains f.Detail "'sha256:' and 64 lowercase hex digits" "and the form required"
              | other -> failtestf "expected one failure, got %A" other

              // The control: the same dialect, stating the address.
              Expect.isEmpty
                  (Conformance.failedCodes (packWithoutRoutineFixtures (declaring ReferenceDialect.routines)))
                  "an address passes"
          }

          test "the pack fails exactly the definition hashes a session refuses" {
              let seeded = sessionOrFail (List.take 3 baseOps)
              let digest = v1.DefinitionHash.Substring 7

              for hash in
                  [ v1.DefinitionHash
                    "sha256:" + String.replicate 64 "0"
                    digest
                    "sha256:" + digest.Substring 1
                    "sha256:" + digest + "0"
                    "sha256:" + digest.ToUpperInvariant()
                    "sha512:" + digest
                    " " + v1.DefinitionHash
                    "sha256:def1"
                    "" ] do
                  let d = declaring [ declaredUnder hash ]
                  let declared = (Seam.routines d |> List.head).Routine

                  let flagged =
                      packWithoutRoutineFixtures d
                      |> Conformance.failedCodes
                      |> List.contains Codes.routineUnaddressed

                  // The seam builds the op whatever the form, and the session is what refuses it.
                  match Seam.registerRoutine d declared None "decompose" "curator" "t" with
                  | Error r -> failtestf "the seam refused %A: %s" hash (RoutineRefusal.describe r)
                  | Ok op ->
                      match Session.submit hashFn curator op seeded with
                      | Ok _ -> Expect.isFalse flagged (sprintf "registered, so passed: %A" hash)
                      | Error(RoutineRefused(MalformedRoutine _)) ->
                          Expect.isTrue flagged (sprintf "refused, so flagged: %A" hash)
                      | Error other -> failtestf "%A: %s" hash (Rejection.describe other)
          }

          test "a dialect that passes the pack registers every routine it declares" {
              let d = ReferenceDialect.dialect
              Expect.isEmpty (Conformance.failedCodes (Conformance.run d CorpusFixtures.corpus)) "passes the pack"
              Expect.isNonEmpty (Seam.routines d) "and declares routines"

              let registered =
                  (sessionOrFail (List.take 3 baseOps), Seam.routines d)
                  ||> List.fold (fun s x ->
                      match Seam.registerRoutine d x.Routine None "decompose" "curator" "t" with
                      | Error r -> failtestf "%s" (RoutineRefusal.describe r)
                      | Ok op ->
                          match Session.submit hashFn curator op s with
                          | Ok(_, s) -> s
                          | Error r -> failtestf "%s" (Rejection.describe r))

              for x in Seam.routines d do
                  Expect.equal
                      (Routines.status x.Routine registered.Record.Routines)
                      (Some RoutineRegistered)
                      (RoutineRef.label x.Routine)
          }

          test "a binding reporting a quantity the routine does not declare is caught" {
              let e = foldOrFail baseOps

              match
                  Seam.runRoutine
                      (ReferenceDialect.mutant StrayRoutineOutput)
                      e
                      v1
                      """{"estimates":{"term-a":3,"term-b":1}}"""
              with
              | Error(QuantityNotProduced("estimate", _, _)) -> ()
              | other -> failtestf "expected the stray output refused, got %A" other
          } ]

[<Tests>]
let documentAndWireTests =
    testList
        "Routines / the document and the wire"
        [ test "a document names the routines a fit's quantities cite, with their standing" {
              let e = foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z")

              let record =
                  { Key = compositeKey "h-s1"
                    Snapshot = shares (Some v1)
                    Scorecard = None
                    RecordedAt = "t"
                    Rescored = None }

              let e =
                  match Scoring.score e "s1" record with
                  | Ok op -> foldOrFail (baseOps @ validated v1 "2026-01-02T00:00:00Z" @ [ op ])
                  | Error r -> failtestf "%s" (ScoringRefusal.describe r)

              let request description =
                  { DescribedState = "s1"
                    Exploration = "x1"
                    Fit = Some(compositeKey "h-s1")
                    Stamp =
                      { DialectId = "reference"
                        DialectVersion = "1"
                        PayloadFormat = "json"
                        SpecHashAlgorithm = "canonical-json-sha256-v1" }
                    Description = description
                    CreatedBy = "curator"
                    CreatedAt = "t" }

              match SpecificationDocument.write e (request ModelDescription.empty) with
              | Ok doc ->
                  Expect.equal
                      (doc.Routines |> List.map (fun r -> r.Routine, r.Status))
                      [ v1, RoutineValidated ]
                      "cited"
              | Error rs -> failtestf "refused: %A" rs

              let disagreeing =
                  { v1 with
                      DefinitionHash = "sha256:other" }

              match
                  SpecificationDocument.write
                      e
                      (request
                          { ModelDescription.empty with
                              Routines = [ disagreeing ] })
              with
              | Error [ RoutineDisagrees(id, _, stated, recorded) ] ->
                  Expect.equal (id, stated, recorded) (v1.Id, "sha256:other", v1.DefinitionHash) "names both hashes"
              | other -> failtestf "expected the disagreeing routine refused, got %A" other
          }

          test "the register round-trips the wire, and a record with none keeps its bytes" {
              let e =
                  foldOrFail (
                      baseOps
                      @ validated v1 "2026-01-02T00:00:00Z"
                      @ [ RegisterRoutine
                              { Registration = registrationOf v2 (Some ReferenceDialect.decompositionDerivation) }
                          retire v1 "2026-01-03T00:00:00Z" ]
                  )

              Expect.equal (Wire.parseExploration (Wire.renderExploration e)) (Ok e) "round-trip"

              let plain = foldOrFail (List.take 3 baseOps)
              Expect.isFalse ((Wire.renderExploration plain).Contains "\"routines\"") "no routines key"
          }

          test "every routine op round-trips the op codec" {
              let ops =
                  [ register v1
                    RecordValidation { Run = passingRun v1 }
                    ValidateRoutine(validation v1 (PersonActor "curator") "t")
                    retire v1 "t"
                    Rescore
                        { StateId = "s1"
                          Record =
                            { Key = compositeKey "h-s1"
                              Snapshot = shares (Some v1)
                              Scorecard = None
                              RecordedAt = "t"
                              Rescored = Some "why" } } ]

              for op in ops do
                  Expect.equal (Wire.parseOp (Wire.renderOp op)) (Ok op) (Wire.renderOp op)
          } ]
