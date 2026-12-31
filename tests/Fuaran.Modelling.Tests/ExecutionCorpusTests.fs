// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.ExecutionCorpusTests

open System.Text.Json.Nodes
open Expecto
open Fuaran.Modelling.Execution

// ============================================================================
//  The mirror, run against the specification's own corpus — and then run again
//  against fixtures that have been deliberately broken.
//
//  The second half is the point. This suite is what stands between "the mirror
//  is a snapshot" and "the mirror is a copy of something that used to be true",
//  and a suite that has only ever been seen to pass could be asking questions no
//  implementation can fail. So each mutation below breaks exactly one thing, and
//  the test asserts the run goes red with the code that names it.
// ============================================================================

let private certifyingProfile = ExecutorProfile

let private results () =
    Conformance.run certifyingProfile (SpecCorpus.manifestText ()) (SpecCorpus.manifest ()) SpecCorpus.load

let private stateful () =
    match Conformance.statefulVectors (SpecCorpus.manifestText ()) with
    | Ok vectors -> vectors
    | Error detail -> failtestf "the stateful vectors do not read: %s" detail

/// Those whose state condemns the request, each with the refusal it must meet.
let private refused () =
    stateful ()
    |> List.choose (fun s ->
        match s.Answer with
        | RefusedAs refusal -> Some(s, refusal)
        | KeyedAs _ -> None)

/// The stateful vectors run against an executor that behaves as `behave` makes it,
/// over a reference executor holding the stated outcomes and vintages.
let private runStatefulAs (behave: IModelExecutionBackend -> IModelExecutionBackend) =
    stateful ()
    |> List.collect (Conformance.runStateful (Conformance.referenceIn >> behave) SpecCorpus.load)

/// An executor's answers to the four operations the stateful vectors ask of it.
type private Answers =
    { Resolve: VintageRef -> Result<ResolvedVintage, Refusal>
      Query: RegistryQuery -> Result<OutcomePage, Refusal>
      Submit: FitSubmissionBatch -> Result<SubmissionReceipt, Refusal>
      Score: ScoreRequest -> Result<ResolvedVintage, Refusal> }

/// `inner`, answering those four as `change` makes it.
let private answering (change: Answers -> Answers) (inner: IModelExecutionBackend) =
    let answers =
        change
            { Resolve = inner.ResolveVintage
              Query = inner.GetOutcomes
              Submit = inner.SubmitFits
              Score = inner.Score }

    { new IModelExecutionBackend with
        member _.ProviderId = inner.ProviderId
        member _.ProviderVersion = inner.ProviderVersion
        member _.SubmitFits batch = answers.Submit batch
        member _.GetOutcomes q = answers.Query q
        member _.ResolveVintage v = answers.Resolve v
        member _.Score request = answers.Score request
        member _.QueryArtifacts q = inner.QueryArtifacts q
        member _.RequestRevintage request = inner.RequestRevintage request }

/// `submit`, with its receipt changed.
let private onReceipt (change: SubmissionReceipt -> SubmissionReceipt) submit : FitSubmissionBatch -> _ =
    submit >> Result.map change

/// Any vintage at all, resolved: what an executor that ignores its state says of a request.
let private resolvedAs (v: VintageRef) : Result<ResolvedVintage, Refusal> =
    Ok
        { Ref = v
          CreatedAt = "1970-01-01T00:00:00+00:00"
          IsLatest = true }

/// The cursor a caller builds over a key it knows: its unpadded base64url.
let private cursorOver (key: string) =
    System.Convert
        .ToBase64String(System.Text.Encoding.UTF8.GetBytes key)
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_')

let private expectFailure (code: string) (results: CheckResult list) =
    let failed = Conformance.failedCodes results

    Expect.isNonEmpty failed "the harness must report a failure for a corpus that has one"
    Expect.contains failed code ("expected " + code + "; the run reported: " + String.concat ", " failed)

/// The forms a content address is not written in (§4.1), each made from one that is sound.
let private malformed: (string -> string) list =
    [ fun _ -> ""
      fun address -> address.Substring 7
      fun address -> address.Substring(0, address.Length - 1)
      fun address -> address + "0"
      fun address -> "sha256:" + address.Substring(7).ToUpperInvariant()
      fun address -> "sha512:" + address.Substring 7 + address.Substring 7 ]

/// A document's text as a tree every place of which holds something: a `contentRef` left `null`
/// is given one, so that a hash is asked about wherever a vintage rides.
let private populated (text: string) : JsonNode =
    let rec fill (node: JsonNode) =
        match node with
        | :? JsonObject as fields ->
            if fields.ContainsKey "contentRef" && isNull fields["contentRef"] then
                fields["contentRef"] <-
                    JsonNode.Parse(
                        "{\"format\":\"parquet\",\"hash\":\""
                        + Digest.sha256 "the bytes of a vintage"
                        + "\",\"rowCount\":null}"
                    )

            for KeyValue(_, child) in List.ofSeq fields do
                fill child
        | :? JsonArray as items -> items |> Seq.iter fill
        | _ -> ()

    let document = JsonNode.Parse text
    fill document
    document

/// A tree as the bytes the encoding rules give it: `+` and its like are written as themselves.
let private bytesOf (node: JsonNode) : string =
    node.ToJsonString(
        System.Text.Json.JsonSerializerOptions(
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        )
    )

/// Each address a document carries, restated over its own composite key: a key whose hash is
/// malformed still agrees with its address, so nothing but the form can condemn it.
let rec private restamp (node: JsonNode) =
    match node with
    | :? JsonObject as fields ->
        if fields.ContainsKey "compositeKey" && fields.ContainsKey "compositeKeyHash" then
            fields["compositeKeyHash"] <- JsonValue.Create(Digest.sha256 (bytesOf fields["compositeKey"]))

        for KeyValue(_, child) in List.ofSeq fields do
            restamp child
    | :? JsonArray as items -> items |> Seq.iter restamp
    | _ -> ()

/// A document's kind, and the member behind each content address it carries, in order.
let private hashPlaces (text: string) : string * string list =
    let document = populated text
    let kind = document["kind"]
    kind.GetValue<string>(), SpecCorpus.contentAddressesOf document |> List.map fst

/// The document with the content address at `at` rewritten and nothing else wrong with it; with
/// none rewritten where `at` is not a place it has.
let private withHashAt (at: int) (form: string -> string) (text: string) : string =
    let document = populated text
    let isOwnAddress (place: string) = place.EndsWith ".compositeKeyHash"

    let rewrite () =
        match SpecCorpus.contentAddressesOf document |> List.tryItem at with
        | Some(_, hash) -> hash.ReplaceWith(form (hash.GetValue<string>()))
        | None -> ()

    match SpecCorpus.contentAddressesOf document |> List.tryItem at with
    | Some(place, _) when isOwnAddress place ->
        restamp document
        rewrite ()
    | _ ->
        rewrite ()
        restamp document

    bytesOf document

/// The §7.9 class a malformed hash is refused under, by the member that carries it and, for a
/// cited routine, the kind of document that cites it.
let private hashClass (kind: string) (place: string) : string =
    match place, kind with
    | "contentRef.hash", _ -> RejectClass.vintageHashInvalid
    | "compositeKey.specHash", _ -> RejectClass.compositeKeySpecHashInvalid
    | "artifactRef.contentHash", _ -> RejectClass.outcomeArtifactHashInvalid
    | "registryQuery.specHashes", _ -> RejectClass.querySpecHashInvalid
    | "scoreRequest.artifactKeyHash", _ -> RejectClass.scoreArtifactKeyInvalid
    | "fitSubmission.specHash", _ -> RejectClass.submissionSpecHashAbsent
    | "routineRef.definitionHash", "scorecard" -> RejectClass.scorecardRoutineInvalid
    | "routineRef.definitionHash", _ -> RejectClass.snapshotRoutineInvalid
    | "fitOutcome.compositeKeyHash", _ -> RejectClass.outcomeCompositeKeyMismatch
    | "outputSnapshot.compositeKeyHash", _ -> RejectClass.snapshotCompositeKeyMismatch
    | "scorecard.compositeKeyHash", _ -> RejectClass.scorecardCompositeKeyMismatch
    | _ -> failtestf "no class is given for a malformed %s" place

[<Tests>]
let corpusTests =
    testList
        "Execution / the specification corpus"
        [ test "the corpus is present, and is the one this mirror was pinned against" {
              // The manifest pin is the drift trigger the behavioural checks cannot be:
              // a specification can move in ways this mirror still happens to satisfy,
              // and "still passes" is not the same statement as "still current".
              let pin = Conformance.checkManifestPin (SpecCorpus.manifestText ())
              Expect.isTrue pin.Passed pin.Detail
          }

          test "the manifest enumerates the families this mirror models" {
              let m = SpecCorpus.manifest ()
              Expect.equal m.Specification "model-execution-wire" "the corpus names the specification"
              Expect.equal m.EnvelopeVersion Document.envelopeVersion "and the envelope version this mirror implements"

              Expect.equal
                  (List.sort m.Families)
                  (List.sort Conformance.implementedFamilies)
                  "every enumerated family is modelled, and nothing is claimed that is not enumerated"
          }

          test "the executor profile certifies against every vector" {
              match
                  Conformance.certify
                      certifyingProfile
                      (SpecCorpus.manifestText ())
                      (SpecCorpus.manifest ())
                      SpecCorpus.load
              with
              | Ok() -> ()
              | Error detail -> failtestf "the mirror does not conform: %s" detail
          }

          test "and every individual check in the run passes" {
              let all = results ()

              // A run that reported nothing would "pass" vacuously.
              Expect.isGreaterThan (List.length all) 60 "the run exercised a substantial number of checks"

              for r in all do
                  Expect.isTrue r.Passed (r.Code + " @ " + r.Vector + ": " + r.Detail)
          }

          test "the spec-hash family is recomputed under each registered minting rule" {
              // Two rules are registered (§7.4) and the family carries vectors under both.
              // A harness that assumed one rule for the family would fail the other's
              // vectors; one that skipped them would pass by doing nothing, so the count
              // under each is asserted, and each is asserted to have been recomputed.
              let m = SpecCorpus.manifest ()

              let algorithmOf (v: Vector) =
                  match Codec.read (SpecCorpus.load v) with
                  | Ok(FitSubmissionDoc s) -> s.SpecHashAlgorithm
                  | _ -> failtestf "%s is not a fit submission" v.Id

              let hashVectors =
                  m.Vectors |> List.filter (fun v -> v.Family = "spec-hash" && v.Kind = "hash")

              let byAlgorithm = hashVectors |> List.countBy algorithmOf |> Map.ofList

              Expect.equal
                  (byAlgorithm |> Map.toList |> List.map fst |> List.sort)
                  (List.sort Registry.mintingAlgorithms)
                  "the family carries vectors under exactly the registered rules"

              let recomputed =
                  results ()
                  |> List.filter (fun r -> r.Code = ExecutionCodes.digestDrift && r.Passed)
                  |> List.map (fun r -> r.Vector)
                  |> Set.ofList

              for v in hashVectors do
                  Expect.isTrue (recomputed.Contains v.Id) (v.Id + ": its minted hash was recomputed and matched")
          }

          test "the number of vectors executed equals the number the manifest enumerates" {
              // §9.3 asks this of a harness rather than of an emitter, because a
              // conformance suite is exactly the kind of code that passes by doing
              // nothing. Asserted here as well as inside the run so that a harness which
              // stopped counting is caught by something other than itself.
              let m = SpecCorpus.manifest ()
              let selected = Conformance.vectorsFor certifyingProfile m

              Expect.equal
                  (List.length selected)
                  (List.length m.Vectors)
                  "the executor profile runs every family, so it runs every vector"

              let executed =
                  results ()
                  |> List.map (fun r -> r.Vector)
                  |> List.filter (fun v -> v <> "manifest")
                  |> List.distinct

              Expect.equal (List.length executed) (List.length selected) "every enumerated vector ran"
          }

          test "the profiles are cumulative, and a narrower one runs strictly fewer vectors" {
              let m = SpecCorpus.manifest ()

              let observer =
                  Conformance.vectorsFor Observer m |> List.map (fun v -> v.Id) |> Set.ofList

              let submitter =
                  Conformance.vectorsFor SubmitterProfile m
                  |> List.map (fun v -> v.Id)
                  |> Set.ofList

              let executor =
                  Conformance.vectorsFor ExecutorProfile m
                  |> List.map (fun v -> v.Id)
                  |> Set.ofList

              Expect.isTrue (Set.isSubset observer submitter) "an observer's vectors are a submitter's"
              Expect.isTrue (Set.isSubset submitter executor) "a submitter's are an executor's"
              Expect.isLessThan (Set.count observer) (Set.count executor) "and the profiles genuinely differ"
          }

          test "the observer profile certifies too — a read-only consumer is conformant" {
              // Worth asserting separately: a claim of conformance names a profile, and
              // an implementation that can only certify at the widest one has made the
              // stratification meaningless.
              match
                  Conformance.certify Observer (SpecCorpus.manifestText ()) (SpecCorpus.manifest ()) SpecCorpus.load
              with
              | Ok() -> ()
              | Error detail -> failtestf "the mirror does not conform as an observer: %s" detail
          }

          test "no family is reserved — an empty list is a statement, not an omission" {
              // If this fails the specification has reserved a name, which is additive
              // and means a family is coming rather than that anything is broken. The
              // manifest pin will have fired first; this names what changed.
              Expect.isEmpty (SpecCorpus.manifest ()).ReservedFamilies "reservedFamilies"
          }

          test "the output families are addressed by the fit they are about, and each address is recomputed" {
              // §5.8 / §5.9 — a snapshot and a scorecard join to their fit through the
              // composite-key address. A harness that defined no recomputation for these
              // families would fail them; one that skipped them would pass by doing
              // nothing, so each hash vector is asserted to have been recomputed.
              let m = SpecCorpus.manifest ()

              let hashVectors =
                  m.Vectors
                  |> List.filter (fun v -> (v.Family = "output-snapshot" || v.Family = "scorecard") && v.Kind = "hash")

              Expect.equal
                  (hashVectors |> List.map (fun v -> v.Family) |> List.distinct |> List.sort)
                  [ "output-snapshot"; "scorecard" ]
                  "each output family carries a hash vector"

              let recomputed =
                  results ()
                  |> List.filter (fun r -> r.Code = ExecutionCodes.digestDrift && r.Passed)
                  |> List.map (fun r -> r.Vector)
                  |> Set.ofList

              for v in hashVectors do
                  Expect.isTrue (recomputed.Contains v.Id) (v.Id + ": its address was recomputed and matched")
          }

          test "every output reject class is exercised by a vector, and refused under its own class" {
              let classes =
                  [ RejectClass.snapshotCompositeKeyMismatch
                    RejectClass.snapshotUnitInvalid
                    RejectClass.snapshotIntervalInverted
                    RejectClass.snapshotDistributionEmpty
                    RejectClass.snapshotQuantityDuplicate
                    RejectClass.snapshotValueKindUnknown
                    RejectClass.snapshotRoutineInvalid
                    RejectClass.scorecardCompositeKeyMismatch
                    RejectClass.scorecardCriterionDuplicate
                    RejectClass.scorecardUnevaluatedMargin
                    RejectClass.scorecardVocabularyUnknown
                    RejectClass.scorecardUnitInvalid
                    RejectClass.scorecardRoutineInvalid
                    RejectClass.scorecardRoutineDuplicate ]

              let rejects =
                  (SpecCorpus.manifest ()).Vectors
                  |> List.filter (fun v ->
                      v.Kind = "reject" && (v.Family = "output-snapshot" || v.Family = "scorecard"))

              Expect.equal
                  (rejects |> List.choose (fun v -> v.Reject) |> List.distinct |> List.sort)
                  (List.sort classes)
                  "every §7.9 output class has a reject vector, and every reject vector one of these"

              for v in rejects do
                  match Codec.read (SpecCorpus.load v) with
                  | Ok _ -> failtestf "%s was read; it must be refused" v.Id
                  | Error refusal -> Expect.equal (Some refusal.RejectClass) v.Reject v.Id
          }

          test "the classes named for one member of a submission, query, outcome, vintage or score are refused as such" {
              // data#51 (D55) and data#135 (D71) — §7.9 once tabulated none of these, so a reader
              // could refuse one under another name, or read it, and pass.
              let classes =
                  [ RejectClass.submissionGateDuplicate, "fit-submission/reject-gate-duplicate"
                    RejectClass.queryStatusUnknown, "registry-query/reject-status-unknown"
                    RejectClass.vintageHashInvalid, "vintage-ref/reject-hash-algorithm"
                    RejectClass.compositeKeySpecHashInvalid, "fit-outcome/reject-spec-hash-truncated"
                    RejectClass.outcomeArtifactHashInvalid, "fit-outcome/reject-artifact-hash-uppercase"
                    RejectClass.querySpecHashInvalid, "registry-query/reject-spec-hash-bare"
                    RejectClass.scoreArtifactKeyInvalid, "score-request/reject-artifact-key-algorithm-case" ]

              let vectors = (SpecCorpus.manifest ()).Vectors

              for expected, id in classes do
                  let v = vectors |> List.find (fun v -> v.Id = id)
                  Expect.equal v.Reject (Some expected) (id + " names its class")

                  match Codec.read (SpecCorpus.load v) with
                  | Ok _ -> failtestf "%s was read; it must be refused" id
                  | Error refusal -> Expect.equal refusal.RejectClass expected id
          }

          test "what is decided against executor state is certified against the reference executor" {
              // D64, D67, D68, D69, D73 — no document provokes any of these classes. Each
              // is asserted to have been refused for its state AND to have left the control
              // answered: an executor that refused everything would pass the first alone.
              Expect.equal
                  (refused ()
                   |> List.map (fun (s, refusal) -> s.Vector.Reject, refusal)
                   |> List.sort)
                  (List.sort
                      [ Some RejectClass.vintageContentRefMismatch, "invalidSubmission"
                        Some RejectClass.vintageContentRefMismatch, "invalidSubmission"
                        Some RejectClass.vintageNotFound, "notFound"
                        Some RejectClass.submissionGateUnitMismatch, "gateUnitMismatch"
                        Some RejectClass.submissionProviderUnknown, "unknownProvider"
                        Some RejectClass.submissionBudgetSpent, "budgetDenied"
                        Some RejectClass.queryCursorInvalid, "invalidQuery"
                        Some RejectClass.queryCursorInvalid, "invalidQuery"
                        Some RejectClass.queryCursorInvalid, "invalidQuery"
                        Some RejectClass.scoreArtifactNotFound, "notFound"
                        Some RejectClass.scoreInputUnavailable, "scoreRefused"
                        Some RejectClass.scoreSurfaceUnavailable, "substrateUnavailable" ])
                  "a vector for each class, three for a cursor and two for a content ref, under the refusal §7.9 gives it"

              // D74 — and the two keys, one for each side that may not know a row count.
              Expect.equal
                  (stateful ()
                   |> List.choose (fun s ->
                       match s.Answer with
                       | KeyedAs key -> Some(s.Vector.Id, key.Id)
                       | RefusedAs _ -> None))
                  [ "fit-submission/stateful-key-own-rows-unknown", "fit-outcome/composite-key-rows-unknown"
                    "fit-submission/stateful-key-caller-rows-unknown", "fit-outcome/composite-key" ]
                  "each names the key of the executor's own resolution"

              let ran = results ()

              for s in stateful () do
                  Expect.isOk (Codec.read (SpecCorpus.load s.Vector)) (s.Vector.Id + ": the reader accepts the request")

                  let codes =
                      match s.Answer with
                      | RefusedAs _ -> [ ExecutionCodes.stateRefusalDrift; ExecutionCodes.stateControlUnanswered ]
                      | KeyedAs _ -> [ ExecutionCodes.acceptRefused; ExecutionCodes.stateKeyDrift ]

                  for code in codes do
                      Expect.equal
                          (ran
                           |> List.filter (fun r -> r.Vector = s.Vector.Id && r.Code = code)
                           |> List.map (fun r -> r.Passed))
                          [ true ]
                          (s.Vector.Id + ": " + code + " was checked, once, and held")
          }

          test
              "a provider's refusal round-trips on its own and on a refused outcome, and its reject classes fire by name" {
              let vectors = (SpecCorpus.manifest ()).Vectors

              let vector id =
                  vectors |> List.find (fun v -> v.Id = id)

              match Codec.read (SpecCorpus.load (vector "refusal/provider-refused")) with
              | Ok(RefusalDoc(ProviderRefused(reason, detail) as r)) ->
                  Expect.equal reason "input-outside-fitted-range" "reason is preserved"
                  Expect.isTrue (detail.Length > 0) "detail is preserved"

                  Expect.equal
                      (Bridge.toManagerRefusal r)
                      (Fuaran.Modelling.BackendPolicyRefused "wire:providerRefused")
                      "the bridge narrows providerRefused by wire class (D24)"
              | other -> failtestf "expected ProviderRefused, got %A" other

              match Codec.read (SpecCorpus.load (vector "fit-outcome/outcome-refused")) with
              | Ok(FitOutcomeDoc o) ->
                  Expect.equal o.Status "refused" "status is refused"

                  match o.Refusal with
                  | Some(ProviderRefused(reason, _)) ->
                      Expect.equal reason "seed-not-supported" "outcome carries refusal reason"
                  | other -> failtestf "expected Some ProviderRefused, got %A" other
              | other -> failtestf "expected FitOutcomeDoc, got %A" other

              let rejects =
                  [ RejectClass.outcomeRefusalMismatch, "fit-outcome/reject-refused-without-refusal"
                    RejectClass.outcomeRefusalMismatch, "fit-outcome/reject-refusal-on-failed"
                    RejectClass.refusalProviderRefusedMalformed, "refusal/reject-provider-refused-malformed" ]

              for expected, id in rejects do
                  let v = vector id
                  Expect.equal v.Reject (Some expected) (id + " names its class")

                  match Codec.read (SpecCorpus.load v) with
                  | Ok _ -> failtestf "%s was read; it must be refused" id
                  | Error refusal -> Expect.equal refusal.RejectClass expected id

              let missingDetail =
                  """{"envelopeVersion":1,"kind":"refusal","body":{"class":"providerRefused","reason":"seed-not-supported"}}"""

              match Codec.read missingDetail with
              | Error refusal ->
                  Expect.equal
                      refusal.RejectClass
                      RejectClass.refusalProviderRefusedMalformed
                      "providerRefused without detail is refused under refusal-provider-refused-malformed"
              | Ok _ -> failtest "providerRefused without detail must be refused"
          }

          test "a scorecard carries the verdicts it was given and recomputes none of them" {
              // §5.9 — the verdict is the judging party's. A hard failure, its source and
              // strength, and the unevaluated rows each read back exactly as written;
              // nothing here derives a verdict from a value and a margin.
              let m = SpecCorpus.manifest ()

              let card id =
                  match Codec.read (SpecCorpus.load (m.Vectors |> List.find (fun v -> v.Id = id))) with
                  | Ok(ScorecardDoc c) -> c
                  | other -> failtestf "%s is not a scorecard: %A" id other

              let rows = (card "scorecard/scorecard").Rows

              let row id =
                  rows |> List.find (fun r -> r.CriterionId = id)

              Expect.equal (row "uplift-band").Verdict VerdictFail "a hard failure on an interval"
              Expect.equal (row "uplift-band").Force ForceHard "is carried as hard"
              Expect.equal (row "elasticity-price-sign").Source "norm:price-response" "a source is carried, opaque"
              Expect.equal (row "elasticity-price-sign").Strength StrengthFirm "and the strength beside it"

              let mismatch = (card "scorecard/scorecard-unit-mismatch").Rows

              for r in mismatch do
                  match r.Verdict with
                  | VerdictUnevaluated _ ->
                      Expect.isNone r.Margin (r.CriterionId + ": no margin where nothing was compared")
                  | other -> failtestf "%s: expected unevaluated, got %A" r.CriterionId other
          }

          test "a row that names its quantity joins the snapshot without the criteria set" {
              // §5.9 (D56) — `(compositeKeyHash, name, scope)` addresses one value of the
              // snapshot of the same fit, so the join needs nothing but the two documents.
              let m = SpecCorpus.manifest ()

              let read id =
                  Codec.read (SpecCorpus.load (m.Vectors |> List.find (fun v -> v.Id = id)))

              match read "scorecard/scorecard-quantity", read "output-snapshot/snapshot" with
              | Ok(ScorecardDoc card), Ok(OutputSnapshotDoc snapshot) ->
                  Expect.equal card.CompositeKeyHash snapshot.CompositeKeyHash "both are about one fit"

                  let named = card.Rows |> List.filter (fun r -> r.Quantity.IsSome)
                  Expect.equal named.Length 3 "three rows name a quantity"

                  for r in named do
                      let q = r.Quantity.Value

                      match
                          snapshot.Quantities
                          |> List.filter (fun x -> x.Name = q.Name && x.Scope = q.Scope)
                      with
                      | [ found ] ->
                          Expect.equal (Some found.Value) r.Value (r.CriterionId + ": the row shows that value")
                          Expect.equal found.Unit q.Unit (r.CriterionId + ": in that unit")
                      | other -> failtestf "%s joins %d quantities" r.CriterionId other.Length

                  let unnamed = card.Rows |> List.filter (fun r -> r.Quantity.IsNone)

                  Expect.equal
                      (unnamed |> List.map (fun r -> r.CriterionId))
                      [ "intercept-band" ]
                      "the row that read nothing names nothing"
              | other -> failtestf "unexpected reads: %A" other
          }

          test "a citation of the wrong shape is refused under its family's routine class, and an empty one is nothing" {
              // §7.9 (D65) — the shape faults the corpus does not enumerate one by one. Each edit
              // is made to a sound vector's bytes, and each must land: an edit that found nothing
              // to change would leave a document that reads.
              let m = SpecCorpus.manifest ()

              let text id =
                  SpecCorpus.load (m.Vectors |> List.find (fun v -> v.Id = id))

              let edited (id: string) (find: string) (replacement: string) =
                  let source = text id
                  Expect.stringContains source find (id + " holds what the edit replaces")
                  Codec.read (source.Replace(find, replacement))

              let curve =
                  "{\"name\":\"response-curve\",\"version\":\"1.3\",\"definitionHash\":\"sha256:7e1cafe72369d1065f98d22c5ae4bc90208f416155b43bfde5b6d6179bee5238\"}"

              for shape in
                  [ "\"response-curve@1.3\""
                    "[" + curve + "]"
                    curve.Replace("\"1.3\"", "1.3")
                    "{}" ] do
                  match edited "output-snapshot/snapshot-routine" curve shape with
                  | Error refusal -> Expect.equal refusal.RejectClass RejectClass.snapshotRoutineInvalid shape
                  | Ok _ -> failtestf "a quantity whose routine is %s was read" shape

              for shape in [ curve; "[\"response-curve\"]"; "[" + curve.Replace("\"1.3\"", "\"\"") + "]" ] do
                  match edited "scorecard/scorecard-routine" ("[" + curve + "]") shape with
                  | Error refusal -> Expect.equal refusal.RejectClass RejectClass.scorecardRoutineInvalid shape
                  | Ok _ -> failtestf "a row whose routines are %s was read" shape

              // §3.1 rule 5 — a late member that arrives carrying nothing is read as omitted,
              // and written so.
              for nothing in [ "null"; "[]" ] do
                  match edited "scorecard/scorecard-routine" ("[" + curve + "]") nothing with
                  | Ok document ->
                      Expect.equal
                          (Codec.render document)
                          ((text "scorecard/scorecard-routine").Replace(",\"routines\":[" + curve + "]", ""))
                          (nothing + " re-encodes as an omission")
                  | Error refusal -> failtestf "%s was refused: %A" nothing refusal
          }

          test "a hash that is not a content address is refused at every place the schemas put one" {
              // D71 — the places come from the specification's schemas and the documents from its
              // corpus, so a member added there is asked about here before anybody remembers to.
              let sound =
                  (SpecCorpus.manifest ()).Vectors
                  |> List.filter (fun v -> List.contains v.Kind [ "round-trip"; "hash"; "stateful-reject" ])

              // Two hundred and more documents are read, each differing from one that is accepted in
              // one hash alone.
              let asked =
                  [ for v in sound do
                        let kind, places = hashPlaces (SpecCorpus.load v)

                        for at, place in List.indexed places do
                            for form in malformed do
                                let text = withHashAt at form (SpecCorpus.load v)

                                match Codec.read text with
                                | Ok _ -> place, Some(sprintf "%s: %s written %A was read" v.Id place form)
                                | Error refusal when refusal.RejectClass <> hashClass kind place ->
                                    place, Some(sprintf "%s: %s was refused as '%s'" v.Id place refusal.RejectClass)
                                | Error _ -> place, None

                        // The control: the same document, prepared the same way, with its own hashes.
                        match Codec.read (withHashAt -1 id (SpecCorpus.load v)) with
                        | Ok _ -> ()
                        | Error refusal -> failtestf "the control for %s was refused: %s" v.Id refusal.Detail ]

              Expect.equal
                  (asked |> List.map fst |> set)
                  (SpecCorpus.contentAddressMembers ())
                  "every member was asked about"

              let wider = asked |> List.choose snd |> List.distinct

              Expect.isEmpty
                  wider
                  ("every other form is refused, under its member's class:\n"
                   + String.concat "\n" wider)
          } ]

[<Tests>]
let goRedTests =
    testList
        "Execution / the harness goes red"
        [ test "a fixture whose bytes were edited is caught" {
              let m = SpecCorpus.manifest ()

              Conformance.run
                  certifyingProfile
                  (SpecCorpus.manifestText ())
                  m
                  (SpecCorpus.loadMutated "quarterly-panel" "quarterly-panelX")
              |> expectFailure ExecutionCodes.fixtureDrift
          }

          test "a manifest that moved is caught even when every vector still passes" {
              // The mutation is a description, which no behavioural check reads — so
              // this is the pin doing the one job the vectors cannot do for it.
              let moved =
                  (SpecCorpus.manifestText ()).Replace("The join, on its own.", "The join.")

              Expect.notEqual moved (SpecCorpus.manifestText ()) "the probe must actually change the manifest"

              Conformance.run certifyingProfile moved (SpecCorpus.manifest ()) SpecCorpus.load
              |> expectFailure ExecutionCodes.manifestDrift
          }

          test "an outcome whose stated identity was altered is caught" {
              // §4.3 consequence 3 — corrupt, and refused rather than stored. The
              // altered document is still schema-valid; only the identity rule sees it.
              let m = SpecCorpus.manifest ()

              Conformance.run
                  certifyingProfile
                  (SpecCorpus.manifestText ())
                  m
                  (SpecCorpus.loadMutated
                      "\"compositeKeyHash\":\"sha256:2ac4e6853673e53cfd662018aafa79a8ba026b40e1648e9adb5da829c5744980\""
                      "\"compositeKeyHash\":\"sha256:2ac4e6853673e53cfd662018aafa79a8ba026b40e1648e9adb5da829c5744981\"")
              |> expectFailure ExecutionCodes.fixtureDrift
          }

          test "a reject vector that the reader accepts is caught" {
              // Repair the out-of-range limit so the query becomes readable. The vector
              // still says it must be refused, so the harness must notice that it was
              // not — this is the check that catches a reader which validates nothing.
              let m = SpecCorpus.manifest ()

              let load (v: Vector) =
                  if v.Id = "registry-query/reject-limit" then
                      (SpecCorpus.load v).Replace("\"limit\":0", "\"limit\":50")
                  else
                      SpecCorpus.load v

              let results = Conformance.run certifyingProfile (SpecCorpus.manifestText ()) m load

              expectFailure ExecutionCodes.rejectAccepted results
          }

          test "a mutated spec-hash payload is caught by the minting rule" {
              // The payload changes, so its minted hash no longer equals the one the
              // submission carries. Two checks must fire: the recomputed digest and the
              // pinned canonical intermediate.
              let m = SpecCorpus.manifest ()

              let load (v: Vector) =
                  if v.Id = "spec-hash/canonical-form" then
                      (SpecCorpus.load v).Replace("\\\"scale\\\":2.5", "\\\"scale\\\":2.6")
                  else
                      SpecCorpus.load v

              let results = Conformance.run certifyingProfile (SpecCorpus.manifestText ()) m load
              expectFailure ExecutionCodes.digestDrift results
              expectFailure ExecutionCodes.canonicalPayloadDrift results
          }

          test "a round-trip vector whose member order was permuted is caught" {
              // §3.2 divergence 1 — a record's members are in declaration order, and an
              // implementation that sorts them produces a different, non-conformant
              // document. Re-encoding restores the declaration order, so the bytes no
              // longer match what was read.
              let m = SpecCorpus.manifest ()

              let load (v: Vector) =
                  if v.Id = "vintage-ref/ref-unpinned" then
                      "{\"envelopeVersion\":1,\"kind\":\"vintageRef\",\"body\":{\"contentRef\":null,\"datasetId\":\"quarterly-panel\",\"version\":7}}"
                  else
                      SpecCorpus.load v

              let results = Conformance.run certifyingProfile (SpecCorpus.manifestText ()) m load
              expectFailure ExecutionCodes.roundTripBytes results
          }

          test "a scorecard reader that let a margin onto an unevaluated row would be caught" {
              // Remove the one thing that makes the vector a reject. The vector still says
              // it must be refused, so a reader that skipped §5.9's margin rule shows up as
              // a reject accepted — and the repaired document must itself be readable, or
              // the probe proved nothing.
              let m = SpecCorpus.manifest ()
              let target = "scorecard/reject-unevaluated-margin"

              let load (v: Vector) =
                  if v.Id = target then
                      (SpecCorpus.load v).Replace(",\"margin\":-12.5", "")
                  else
                      SpecCorpus.load v

              let repaired = m.Vectors |> List.find (fun v -> v.Id = target) |> load
              Expect.isOk (Codec.read repaired) "the repaired scorecard reads"

              Conformance.run certifyingProfile (SpecCorpus.manifestText ()) m load
              |> expectFailure ExecutionCodes.rejectAccepted
          }

          test "a snapshot whose quantities were reordered is caught" {
              // §5.8 — quantities sort by name then scope. Re-encoding restores the
              // order, so a document emitted in another order is not the canonical one.
              let m = SpecCorpus.manifest ()

              let load (v: Vector) =
                  if v.Id = "output-snapshot/snapshot" then
                      (SpecCorpus.load v).Replace("\"scope\":\"price\"", "\"scope\":\"zz-price\"")
                  else
                      SpecCorpus.load v

              let results = Conformance.run certifyingProfile (SpecCorpus.manifestText ()) m load
              expectFailure ExecutionCodes.roundTripBytes results
          }

          test "an executor that prefers its own vintage, or restarts on a bad cursor, is caught" {
              // The two failures the vectors exist for (§5.2, §5.5). Both answer, and
              // neither answer says anything went wrong.
              let silent =
                  answering (fun inner ->
                      { Resolve = resolvedAs
                        Query =
                          fun q ->
                              match inner.Query q with
                              | Error(InvalidQuery _) ->
                                  inner.Query
                                      { q with
                                          Page = { q.Page with Cursor = None } }
                              | answer -> answer
                        Submit =
                          inner.Submit
                          |> onReceipt (fun receipt ->
                              { receipt with
                                  Accepted = [ { Index = 0; JobId = "job" } ]
                                  Rejected = [] })
                        Score = fun request -> resolvedAs request.Input })

              let failed = runStatefulAs silent |> List.filter (fun r -> not r.Passed)

              Expect.equal
                  (failed |> List.map (fun r -> r.Vector, r.Code) |> List.sort)
                  (refused ()
                   |> List.map (fun (s, _) -> s.Vector.Id, ExecutionCodes.stateIgnored)
                   |> List.sort)
                  "each vector whose request must be refused fails, and only because it was answered"
          }

          test "an executor that pages from any cursor it can decode is caught, by one vector alone" {
              // D68 — what the reference executor itself did. The first cursor vector passes
              // it, because that one's text decodes to nothing it holds.
              let everything (inner: Answers) =
                  match
                      inner.Query
                          { SpecHashes = []
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first Page.maxLimit }
                  with
                  | Ok page -> page.Outcomes
                  | Error refusal -> failtestf "the outcomes were not read: %s" (Refusal.describe refusal)

              let decoding =
                  answering (fun inner ->
                      { inner with
                          Query =
                              fun q ->
                                  let named =
                                      q.Page.Cursor
                                      |> Option.bind (fun cursor ->
                                          everything inner
                                          |> List.tryFindIndex (fun o -> cursorOver o.CompositeKeyHash = cursor))

                                  match inner.Query q, named with
                                  | Error(InvalidQuery _), Some at ->
                                      Ok
                                          { Outcomes = everything inner |> List.skip (at + 1)
                                            NextCursor = None }
                                  | answer, _ -> answer })

              Expect.equal
                  (runStatefulAs decoding
                   |> List.filter (fun r -> not r.Passed)
                   |> List.map (fun r -> r.Vector, r.Code))
                  [ "registry-query/stateful-cursor-constructed", ExecutionCodes.stateIgnored ]
                  "the constructed cursor was answered, and nothing else is wrong with it"
          }

          test "an executor that ties a cursor to too little or to too much is caught" {
              // D73 — the two readings of §5.5 it rules out, each over an executor that keeps
              // its own record of what it issued.
              let failing (tie: RegistryQuery -> obj) =
                  let tying (inner: Answers) =
                      // What the cursor was issued under, and the query that still pages it.
                      let issued = System.Collections.Generic.Dictionary<obj * string, RegistryQuery>()

                      { inner with
                          Query =
                              fun q ->
                                  let asked =
                                      match q.Page.Cursor with
                                      | None -> Ok q
                                      | Some cursor ->
                                          match issued.TryGetValue((tie q, cursor)) with
                                          | true, own -> Ok { own with Page = q.Page }
                                          | false, _ -> Error(InvalidQuery "not a cursor of this query")

                                  asked
                                  |> Result.bind inner.Query
                                  |> Result.map (fun page ->
                                      page.NextCursor |> Option.iter (fun next -> issued[(tie q, next)] <- q)
                                      page) }

                  runStatefulAs (answering tying)
                  |> List.filter (fun r -> not r.Passed)
                  |> List.map (fun r -> r.Vector, r.Code)
                  |> List.sort

              let filters (q: RegistryQuery) = { q with Page = Page.first 1 }

              Expect.isEmpty (failing (filters >> box)) "tied to its query, limit aside, it conforms"

              Expect.equal
                  (failing (fun _ -> box ()))
                  [ "registry-query/stateful-cursor-other-query", ExecutionCodes.stateIgnored ]
                  "tied to nothing, it answers another query, and one vector alone says so"

              Expect.equal
                  (failing (fun q -> box (filters q, q.Page.Limit)))
                  (stateful ()
                   |> List.filter (fun s -> s.Vector.Reject = Some RejectClass.queryCursorInvalid)
                   |> List.map (fun s -> s.Vector.Id, ExecutionCodes.stateControlUnanswered)
                   |> List.sort)
                  "tied to its limit as well, it refuses every control"
          }

          test "an executor that reads a row count another way is caught, by one vector alone" {
              // D69 — the two readings of §5.2 it rules out. One compares the hash and never
              // the count; the other takes a count the caller does not know for one that differs.
              let failing resolve =
                  runStatefulAs (answering (fun inner -> { inner with Resolve = resolve inner }))
                  |> List.filter (fun r -> not r.Passed)
                  |> List.map (fun r -> r.Vector, r.Code)

              let stating count (v: VintageRef) =
                  { v with
                      ContentRef = v.ContentRef |> Option.map (fun c -> { c with RowCount = count }) }

              Expect.equal
                  (failing (fun inner asked -> inner.Resolve(stating None asked)))
                  [ "vintage-ref/stateful-row-count-mismatch", ExecutionCodes.stateIgnored ]
                  "a count that differs was answered"

              Expect.equal
                  (failing (fun inner asked ->
                      match asked.ContentRef with
                      | Some { RowCount = None } -> inner.Resolve(stating (Some -1L) asked)
                      | _ -> inner.Resolve asked))
                  [ "vintage-ref/stateful-row-count-mismatch", ExecutionCodes.stateControlUnanswered ]
                  "a count the caller does not know was refused"
          }

          test "an executor that keys a fit by any ref but its own resolution is caught" {
              // D74 — §4.3. Each of these accepts what it should and registers a sound outcome,
              // and differs from the rule only in whose row count the key carries.
              let own, caller =
                  "fit-submission/stateful-key-own-rows-unknown", "fit-submission/stateful-key-caller-rows-unknown"

              let failing (keyedBy: ContentRef -> ContentRef -> ContentRef) =
                  let rekeying (inner: Answers) =
                      let submitted = ResizeArray<FitSubmission>()

                      let rekeyed (o: FitOutcome) =
                          submitted
                          |> Seq.tryFind (fun s -> s.SpecHash = o.CompositeKey.SpecHash)
                          |> Option.map (fun s ->
                              let content =
                                  Option.map2 keyedBy s.Vintage.ContentRef o.CompositeKey.Vintage.ContentRef

                              let key =
                                  { o.CompositeKey with
                                      Vintage = { s.Vintage with ContentRef = content } }

                              { o with
                                  CompositeKeyHash = Codec.compositeKeyHash key
                                  CompositeKey = key })
                          |> Option.defaultValue o

                      { inner with
                          Submit =
                              fun batch ->
                                  submitted.AddRange batch.Submissions
                                  inner.Submit batch
                          Query =
                              inner.Query
                              >> Result.map (fun page ->
                                  { page with
                                      Outcomes = page.Outcomes |> List.map rekeyed }) }

                  runStatefulAs (answering rekeying)
                  |> List.filter (fun r -> not r.Passed)
                  |> List.map (fun r -> r.Vector, r.Code)

              let drifted ids =
                  ids |> List.map (fun id -> id, ExecutionCodes.stateKeyDrift)

              let counting choose (carried: ContentRef) (resolved: ContentRef) =
                  { resolved with
                      RowCount = choose carried.RowCount resolved.RowCount }

              Expect.isEmpty (failing (fun _ resolved -> resolved)) "keyed by its own resolution, it conforms"

              Expect.equal
                  (failing (fun carried _ -> carried))
                  (drifted [ own; caller ])
                  "keyed by the ref it was handed"

              Expect.equal (failing (counting Option.orElse)) (drifted [ own ]) "keyed by whichever count is known"

              Expect.equal
                  (failing (counting (Option.map2 (fun _ known -> known))))
                  (drifted [ caller ])
                  "keyed by the count only where both know it"
          }

          test "an executor that refuses a fit its state accepts, or registers none, is caught" {
              let failing change =
                  runStatefulAs (answering change)
                  |> List.filter (fun r -> not r.Passed && r.Vector.StartsWith "fit-submission/stateful-key-")
                  |> List.map (fun r -> r.Code)

              Expect.equal
                  (failing (fun inner ->
                      { inner with
                          Submit =
                              inner.Submit
                              |> onReceipt (fun receipt ->
                                  { receipt with
                                      Accepted = []
                                      Rejected =
                                          [ { Index = 0
                                              Reason = InvalidSubmission "a row count is not known" } ] }) }))
                  [ ExecutionCodes.acceptRefused; ExecutionCodes.acceptRefused ]
                  "the item was refused"

              Expect.equal
                  (failing (fun inner ->
                      { inner with
                          Query = inner.Query >> Result.map (fun page -> { page with Outcomes = [] }) }))
                  [ ExecutionCodes.stateKeyDrift; ExecutionCodes.stateKeyDrift ]
                  "nothing was registered, so nothing shows the key"
          }

          test "an executor that refuses every request, or refuses under another class, is caught" {
              // Refusing everything, always under the refusal a vector names, satisfies that
              // vector on its own; the control is what tells a refusal decided against the
              // state from one that is not.
              let refusals =
                  (SpecCorpus.manifest ()).Vectors
                  |> List.filter (fun v -> v.Family = "refusal" && v.Kind = "round-trip")
                  |> List.choose (fun v ->
                      match Codec.read (SpecCorpus.load v) with
                      | Ok(RefusalDoc r) -> Some(Refusal.wireClass r, r)
                      | _ -> None)
                  |> Map.ofList

              let rejecting change =
                  onReceipt (fun receipt ->
                      { receipt with
                          Accepted = []
                          Rejected = change receipt.Rejected })

              for s, named in refused () do
                  let refusal = refusals[named]

                  let refuseAll =
                      answering (fun inner ->
                          { Resolve = fun _ -> Error refusal
                            Query = fun _ -> Error refusal
                            Submit = inner.Submit |> rejecting (fun _ -> [ { Index = 0; Reason = refusal } ])
                            Score = fun _ -> Error refusal })

                  Expect.equal
                      (Conformance.runStateful (Conformance.referenceIn >> refuseAll) SpecCorpus.load s
                       |> Conformance.failedCodes)
                      [ ExecutionCodes.stateControlUnanswered ]
                      (s.Vector.Id + ": the refusal passes and the control does not")

              let other = Unspecified "no"

              let otherwise =
                  answering (fun inner ->
                      { Resolve = inner.Resolve >> Result.mapError (fun _ -> other)
                        Query = inner.Query >> Result.mapError (fun _ -> other)
                        Submit =
                          inner.Submit
                          |> onReceipt (fun receipt ->
                              { receipt with
                                  Rejected = receipt.Rejected |> List.map (fun r -> { r with Reason = other }) })
                        Score = inner.Score >> Result.mapError (fun _ -> other) })

              Expect.equal
                  (runStatefulAs otherwise
                   |> List.filter (fun r -> not r.Passed)
                   |> List.map (fun r -> r.Vector, r.Code)
                   |> List.sort)
                  (refused ()
                   |> List.map (fun (s, _) -> s.Vector.Id, ExecutionCodes.stateRefusalDrift)
                   |> List.sort)
                  "a refusal under another class is not the refusal any vector names"

              Expect.isEmpty (Conformance.failedCodes (runStatefulAs id)) "and the reference executor passes as it is"
          }

          test "an executor that refuses the batch rather than its item is caught" {
              // §5.3 — the class is the one the vector names, on an answer a submitter of
              // several items could not read.
              let wholeBatch =
                  answering (fun inner ->
                      { inner with
                          Submit =
                              fun batch ->
                                  match inner.Submit batch with
                                  | Ok { Rejected = item :: _ } -> Error item.Reason
                                  | answer -> answer })

              Expect.equal
                  (runStatefulAs wholeBatch
                   |> List.filter (fun r -> not r.Passed)
                   |> List.map (fun r -> r.Vector, r.Code)
                   |> List.sort)
                  (refused ()
                   |> List.filter (fun (s, _) -> s.Vector.Family = "fit-submission")
                   |> List.map (fun (s, _) -> s.Vector.Id, ExecutionCodes.stateRefusalDrift)
                   |> List.sort)
                  "every submission that must be refused fails, and no other"
          }

          test "the reference executor refuses each stateful vector in the terms its state gives" {
              // The vector names a class; the members are what the caller acts on.
              let refusalOf (id: string) =
                  let s = stateful () |> List.find (fun s -> s.Vector.Id = id)

                  Conformance.runStateful Conformance.referenceIn SpecCorpus.load s
                  |> List.find (fun r -> r.Code = ExecutionCodes.stateRefusalDrift)
                  |> fun r -> r.Detail

              for id, refusal in
                  [ "vintage-ref/stateful-not-found", NotFound("vintage", "quarterly-holdout@2")
                    "fit-submission/stateful-gate-unit-mismatch", GateUnitMismatch("rmse", Some "g", Some "kg")
                    "fit-submission/stateful-provider-unknown",
                    UnknownProvider("hierarchical-bayes", [ "reference-linear"; "reference-mean"; "reference-null" ])
                    "fit-submission/stateful-budget-spent", BudgetDenied(5000.0, 5127.25, "core-seconds")
                    "score-request/stateful-input-unavailable",
                    ScoreRefused("input-unavailable", "no such vintage: quarterly-panel@8")
                    "score-request/stateful-surface-unavailable", SubstrateUnavailable "scoring" ] do
                  Expect.equal (refusalOf id) ("refused: " + Refusal.describe refusal) id
          }

          test "a stateful vector with no usable state is reported, never passed over" {
              let m = SpecCorpus.manifest ()
              let stated = "\"state\": [ \"registry-query/page.json\" ]"
              Expect.stringContains (SpecCorpus.manifestText ()) stated "the probe matches the manifest"

              let withState (state: string) =
                  Conformance.run
                      certifyingProfile
                      ((SpecCorpus.manifestText ()).Replace(stated, "\"state\": " + state))
                      m
                      SpecCorpus.load

              for state in
                  [ "[]"
                    "[ \"registry-query/no-such-page.json\" ]"
                    // Two documents that state nothing of an executor.
                    "[ \"registry-query/query.json\" ]"
                    "[ \"refusal/forbidden.json\" ]" ] do
                  withState state |> expectFailure ExecutionCodes.stateUnusable

              // One outcome issues no cursor, so nothing shows the refusal was the state's.
              withState "[ \"registry-query/page-last.json\" ]"
              |> expectFailure ExecutionCodes.stateControlUnanswered

              // The key a submission is to be given is a composite key, and one the corpus holds.
              for key in [ "fit-outcome/no-such-key.json"; "fit-outcome/outcome.json" ] do
                  let named = "\"key\": \"fit-outcome/composite-key.json\""
                  Expect.stringContains (SpecCorpus.manifestText ()) named "the probe matches the manifest"

                  Conformance.run
                      certifyingProfile
                      ((SpecCorpus.manifestText ()).Replace(named, "\"key\": \"" + key + "\""))
                      m
                      SpecCorpus.load
                  |> expectFailure ExecutionCodes.stateUnusable

              let cursorVector =
                  m.Vectors
                  |> List.find (fun v -> v.Id = "registry-query/stateful-cursor-invalid")

              Conformance.runVector SpecCorpus.load cursorVector
              |> expectFailure ExecutionCodes.stateUnusable
          }

          test "certify reports the failure rather than swallowing it" {
              match
                  Conformance.certify
                      certifyingProfile
                      ((SpecCorpus.manifestText ()).Replace("\"envelopeVersion\": 1", "\"envelopeVersion\": 2"))
                      (SpecCorpus.manifest ())
                      SpecCorpus.load
              with
              | Ok() -> failtest "a moved corpus certified"
              | Error detail -> Expect.stringContains detail ExecutionCodes.manifestDrift "the verdict names the pin"
          }

          test "every probe is exercised — a mutation nobody runs proves nothing" {
              // The mutations above each break one thing. This asserts that each of them
              // genuinely changes the corpus it is applied to, so that a probe which
              // silently matched nothing cannot masquerade as a passing test.
              let probes =
                  [ "quarterly-panel", "quarterly-panelX"
                    "\"limit\":0", "\"limit\":50"
                    "\\\"scale\\\":2.5", "\\\"scale\\\":2.6"
                    ",\"margin\":-12.5", ""
                    "\"scope\":\"price\"", "\"scope\":\"zz-price\"" ]

              let corpus =
                  (SpecCorpus.manifest ()).Vectors
                  |> List.map SpecCorpus.load
                  |> String.concat "\n"

              for find, _ in probes do
                  Expect.stringContains corpus find ("the probe '" + find + "' must match something in the corpus")
          } ]

// ---- the bridge reproduces the output vectors (D49) ------------------------

let private vectorText (id: string) =
    SpecCorpus.load ((SpecCorpus.manifest ()).Vectors |> List.find (fun v -> v.Id = id))

/// The wire key of the fit the output vectors are about, read off that fit's own outcome
/// vector — the key a projection is handed, because the manager's key drops the vintage's
/// content reference the address covers.
let private outcomeKey () =
    match Codec.read (vectorText "fit-outcome/outcome-units") with
    | Ok(FitOutcomeDoc o) -> o.CompositeKey
    | other -> failtestf "fit-outcome/outcome-units is not an outcome: %A" other

let private managerUnit (text: string) =
    match Fuaran.Modelling.UnitText.tryParse text with
    | Ok u -> Some u
    | Error e -> failwith e

let private quantity name scope unit value : Fuaran.Modelling.Quantity =
    { Name = name
      Scope = scope
      Unit = unit |> Option.bind managerUnit
      Value = value
      Routine = None }

/// The manager record behind `output-snapshot/snapshot` and `scorecard/scorecard`, its
/// quantities and rows in an order the wire does not use. The record holds one time for
/// its snapshot and its card; the two vectors were written a second apart, so each is
/// reproduced from the record at its own time.
let private vectorRecord (key: CompositeKey) (recordedAt: string) : Fuaran.Modelling.OutputRecord =
    let row id force source strength verdict value margin : Fuaran.Modelling.ScoreRow =
        { CriterionId = id
          Force = force
          Source = Fuaran.Modelling.SourceRef source
          Strength = strength
          Verdict = verdict
          Value = Some value
          Margin = margin
          Routines = []
          Quantity = None }

    { Key = Bridge.toManagerKey key
      Snapshot =
        { Quantities =
            [ quantity "uplift" "promotion" (Some "c[GBP]") (Fuaran.Modelling.Interval(1.5, 4.25))
              quantity "seasonality" "" None (Fuaran.Modelling.Categorical "weekly")
              quantity "intercept" "" (Some "kg") (Fuaran.Modelling.Scalar 12.5)
              quantity "elasticity" "promotion" (Some "1") (Fuaran.Modelling.Scalar 0.18)
              quantity
                  "forecast-error"
                  ""
                  (Some "kg")
                  (Fuaran.Modelling.Distribution(Map.ofList [ "p10", -0.8; "p50", 0.05; "p90", 0.9 ]))
              quantity "elasticity" "price" (Some "1") (Fuaran.Modelling.Scalar -0.42) ] }
      Scorecard =
        Some
            { CriteriaHash = "97932203695c7207b7d6b1848dc81bfc6178342fe6aeabaeac1d326947728a09"
              Rows =
                [ row
                      "uplift-band"
                      Fuaran.Modelling.Hard
                      "experiment:2026-q2"
                      Fuaran.Modelling.Typical
                      Fuaran.Modelling.Fail
                      (Fuaran.Modelling.Interval(1.5, 4.25))
                      (Some -0.75)
                  row
                      "seasonality-shape"
                      Fuaran.Modelling.Report
                      "modeller"
                      Fuaran.Modelling.Weak
                      Fuaran.Modelling.Pass
                      (Fuaran.Modelling.Categorical "weekly")
                      None
                  row
                      "elasticity-promotion-band"
                      (Fuaran.Modelling.Soft 0.5)
                      "experiment:2026-q2"
                      Fuaran.Modelling.Typical
                      Fuaran.Modelling.Fail
                      (Fuaran.Modelling.Scalar 0.18)
                      (Some -0.03)
                  row
                      "elasticity-price-sign"
                      Fuaran.Modelling.Hard
                      "norm:price-response"
                      Fuaran.Modelling.Firm
                      Fuaran.Modelling.Pass
                      (Fuaran.Modelling.Scalar -0.42)
                      (Some 0.42) ] }
      RecordedAt = recordedAt
      Rescored = None }

[<Tests>]
let bridgeVectorTests =
    testList
        "Execution / the bridge reproduces the output vectors"
        [ test "the snapshot behind output-snapshot/snapshot projects to that vector's bytes" {
              let key = outcomeKey ()

              match Bridge.toWireOutputSnapshot key (vectorRecord key "2026-10-13T08:07:02+00:00") with
              | Error refusal -> failtestf "refused: %A" refusal
              | Ok s ->
                  Expect.equal
                      (Codec.render (OutputSnapshotDoc s))
                      (vectorText "output-snapshot/snapshot")
                      "byte for byte, the address the outcome carries"
          }

          test "the scorecard behind scorecard/scorecard projects to that vector's bytes" {
              let key = outcomeKey ()

              match Bridge.toWireScorecard key (vectorRecord key "2026-10-13T08:07:03+00:00") with
              | Ok(Some c) ->
                  Expect.equal
                      (Codec.render (ScorecardDoc c))
                      (vectorText "scorecard/scorecard")
                      "byte for byte, rows sorted, verdicts carried"
              | other -> failtestf "expected a scorecard, got %A" other
          }

          test "the empty snapshot behind output-snapshot/snapshot-empty projects to that vector's bytes" {
              let key =
                  match Codec.read (vectorText "output-snapshot/snapshot-empty") with
                  | Ok(OutputSnapshotDoc s) -> s.CompositeKey
                  | other -> failtestf "not a snapshot: %A" other

              let record =
                  { Key = Bridge.toManagerKey key
                    Snapshot = { Quantities = [] }
                    Scorecard = None
                    RecordedAt = "2026-07-20T09:48:00+00:00"
                    Rescored = None }
                  : Fuaran.Modelling.OutputRecord

              match Bridge.toWireOutputSnapshot key record with
              | Error refusal -> failtestf "refused: %A" refusal
              | Ok s ->
                  Expect.equal
                      (Codec.render (OutputSnapshotDoc s))
                      (vectorText "output-snapshot/snapshot-empty")
                      "an empty list, never an omission"
          }

          test "a card the manager scored names each quantity it read, and projects to scorecard/scorecard-quantity" {
              // D56 end to end: `Criteria.evaluate` fills each row's quantity from the read it
              // made, the bridge carries it, and the bytes are the specification's vector. The
              // row stated in grams over a quantity in kilograms read nothing and names nothing.
              let key = outcomeKey ()
              let record = vectorRecord key "2026-10-13T08:07:05+00:00"

              let criterion id quantity scope unit expectation force source strength : Fuaran.Modelling.Criterion =
                  { Id = id
                    Quantity = quantity
                    Scope = scope
                    Unit = unit |> Option.bind managerUnit
                    Expectation = expectation
                    Force = force
                    Source = Fuaran.Modelling.SourceRef source
                    Strength = strength
                    Routine = None }

              let set =
                  [ criterion
                        "uplift-band"
                        "uplift"
                        "promotion"
                        (Some "c[GBP]")
                        (Fuaran.Modelling.Band(2.25, 3.5))
                        Fuaran.Modelling.Hard
                        "experiment:2026-q2"
                        Fuaran.Modelling.Typical
                    criterion
                        "seasonality-shape"
                        "seasonality"
                        ""
                        None
                        (Fuaran.Modelling.Shape "weekly")
                        Fuaran.Modelling.Report
                        "modeller"
                        Fuaran.Modelling.Weak
                    criterion
                        "intercept-band"
                        "intercept"
                        ""
                        (Some "g")
                        (Fuaran.Modelling.Band(0.0, 20000.0))
                        Fuaran.Modelling.Hard
                        "norm:intercept"
                        Fuaran.Modelling.Firm
                    criterion
                        "elasticity-price-sign"
                        "elasticity"
                        "price"
                        (Some "1")
                        (Fuaran.Modelling.Sign Fuaran.Modelling.Negative)
                        Fuaran.Modelling.Hard
                        "norm:price-response"
                        Fuaran.Modelling.Firm ]

              let card =
                  { Fuaran.Modelling.Criteria.evaluate Fuaran.Modelling.Criteria.noBaselines set record.Snapshot with
                      // The vector's set identity is an opaque label (§5.9), not this set's hash.
                      CriteriaHash = "97932203695c7207b7d6b1848dc81bfc6178342fe6aeabaeac1d326947728a09" }

              match Bridge.toWireScorecard key { record with Scorecard = Some card } with
              | Ok(Some c) ->
                  Expect.equal
                      (Codec.render (ScorecardDoc c))
                      (vectorText "scorecard/scorecard-quantity")
                      "byte for byte, each row naming what it read"
              | other -> failtestf "expected a scorecard, got %A" other
          }

          test
              "a record whose quantities and rows cite routines projects to both routine vectors, and reads back the same" {
              // D65 end to end. The card is one `Criteria.evaluateUnder` reached under a register
              // that validated both versions of the decomposition and not the response curve, so
              // the citations are the manager's own; the bytes are the specification's.
              let key = outcomeKey ()

              let routine id version label : Fuaran.Modelling.RoutineRef =
                  { Id = id
                    Version = version
                    DefinitionHash = Digest.sha256 label }

              let decomposition version =
                  routine "additive-decomposition" version ("an example additive decomposition, version " + version)

              let curve = routine "response-curve" "1.3" "an example response curve, version 1.3"

              let snapshot: Fuaran.Modelling.OutputSnapshot =
                  { Quantities =
                      [ { quantity "share" "promotion" (Some "1") (Fuaran.Modelling.Scalar 0.25) with
                            Routine = Some(decomposition "1") }
                        { quantity "saturation" "promotion" (Some "c[GBP]") (Fuaran.Modelling.Interval(120.0, 180.5)) with
                            Routine = Some curve }
                        { quantity "share" "price" (Some "1") (Fuaran.Modelling.Scalar 0.75) with
                            Routine = Some(decomposition "2") }
                        quantity "intercept" "" (Some "kg") (Fuaran.Modelling.Scalar 12.5) ] }

              let criterion id name scope unit expectation force source strength : Fuaran.Modelling.Criterion =
                  { Id = id
                    Quantity = name
                    Scope = scope
                    Unit = managerUnit unit
                    Expectation = expectation
                    Force = force
                    Source = Fuaran.Modelling.SourceRef source
                    Strength = strength
                    Routine = None }

              let set =
                  [ criterion
                        "share-price-band"
                        "share"
                        "price"
                        "1"
                        (Fuaran.Modelling.Band(0.5, 1.25))
                        Fuaran.Modelling.Hard
                        "experiment:2026-q2"
                        Fuaran.Modelling.Typical
                    criterion
                        "share-ordering"
                        "share"
                        ""
                        "1"
                        (Fuaran.Modelling.Ordering [ "price"; "promotion" ])
                        (Fuaran.Modelling.Soft 0.5)
                        "modeller"
                        Fuaran.Modelling.Weak
                    criterion
                        "saturation-promotion-band"
                        "saturation"
                        "promotion"
                        "c[GBP]"
                        (Fuaran.Modelling.Band(100.0, 200.0))
                        Fuaran.Modelling.Hard
                        "norm:saturation"
                        Fuaran.Modelling.Firm
                    criterion
                        "intercept-band"
                        "intercept"
                        ""
                        "kg"
                        (Fuaran.Modelling.Band(10.0, 20.0))
                        Fuaran.Modelling.Hard
                        "norm:intercept"
                        Fuaran.Modelling.Firm ]

              let standing (r: Fuaran.Modelling.RoutineRef) =
                  if r = curve then
                      Some Fuaran.Modelling.RoutineRegistered
                  else
                      Some Fuaran.Modelling.RoutineValidated

              let card =
                  Fuaran.Modelling.Criteria.evaluateUnder standing Fuaran.Modelling.Criteria.noBaselines set snapshot

              let recordAt recordedAt : Fuaran.Modelling.OutputRecord =
                  { Key = Bridge.toManagerKey key
                    Snapshot = snapshot
                    // The vector's set identity is an opaque label (§5.9), not this set's hash.
                    Scorecard =
                      Some
                          { card with
                              CriteriaHash = "97932203695c7207b7d6b1848dc81bfc6178342fe6aeabaeac1d326947728a09" }
                    RecordedAt = recordedAt
                    Rescored = None }

              let bytesOf wrap projected =
                  match projected with
                  | Ok document -> Codec.render (wrap document)
                  | Error refusal -> failtestf "refused: %A" refusal

              let snapshotBytes =
                  Bridge.toWireOutputSnapshot key (recordAt "2026-10-13T08:07:06+00:00")
                  |> bytesOf OutputSnapshotDoc

              let cardBytes =
                  Bridge.toWireScorecard key (recordAt "2026-10-13T08:07:07+00:00")
                  |> bytesOf (Option.get >> ScorecardDoc)

              Expect.equal snapshotBytes (vectorText "output-snapshot/snapshot-routine") "the snapshot, byte for byte"
              Expect.equal cardBytes (vectorText "scorecard/scorecard-routine") "the scorecard, byte for byte"

              // The reference the record holds is the reference the bytes yield.
              let held (r: Fuaran.Modelling.RoutineRef) = r.Id, r.Version, r.DefinitionHash
              let read (r: RoutineRef) = r.Name, r.Version, r.DefinitionHash

              match Codec.read snapshotBytes, Codec.read cardBytes with
              | Ok(OutputSnapshotDoc s), Ok(ScorecardDoc c) ->
                  Expect.equal
                      (s.Quantities
                       |> List.map (fun q -> q.Name, Option.defaultValue "" q.Scope, Option.map read q.Routine)
                       |> List.sort)
                      (snapshot.Quantities
                       |> List.map (fun q -> q.Name, q.Scope, Option.map held q.Routine)
                       |> List.sort)
                      "each quantity cites the routine its record cites, or none"

                  Expect.equal
                      (c.Rows |> List.map (fun r -> r.CriterionId, r.Routines |> List.map read))
                      (card.Rows
                       |> List.map (fun r ->
                           r.CriterionId, r.Routines |> List.map (fun cited -> held cited.Routine) |> List.sort)
                       |> List.sort)
                      "and each row every routine it was judged through"
              | other -> failtestf "unexpected reads: %A" other
          }

          test "the manager's own key would address another fit, which is why the projection is handed the wire's" {
              // The probe in the other direction: re-reading the manager key as a wire key
              // loses the content reference, and the address moves with it.
              let key = outcomeKey ()

              match VintageName.tryParse (Bridge.toManagerKey key).DatasetVersion with
              | Error e -> failtest e
              | Ok unpinned ->
                  Expect.notEqual
                      (Codec.compositeKeyHash { key with Vintage = unpinned })
                      (Codec.compositeKeyHash key)
                      "an unpinned vintage is a different address"
          } ]
