// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling.Execution

// ============================================================================
//  The DRIFT-CONFORMANCE harness.
//
//  A mirror is a copy of something that was true when it was written. What makes
//  it a snapshot rather than a stale duplicate is that something fails when the
//  original moves — and the only honest place to put that something is a build
//  gate, because a note in a document is not a mechanism.
//
//  Two failures, and they answer different questions.
//
//    * The MANIFEST PIN. This snapshot records the digest of the corpus manifest
//      it was taken against. A new family, a new vector, a changed digest,
//      anything at all — the pin no longer matches and the gate goes red with a
//      message naming the remedy. This catches the drift that behaviour cannot:
//      a specification can move in ways this mirror still happens to satisfy,
//      and "still passes" is not the same statement as "still current".
//    * The VECTORS. Every fixture in the chosen profile is decoded, re-encoded
//      byte for byte, and — where the corpus says so — has its digest recomputed
//      from the document's own content, or is refused with the class the
//      manifest names. This catches the drift the pin cannot: a mirror that
//      re-pinned without re-reading.
//
//  Two kinds of vector ask something of an EXECUTOR rather than of the mirror. A
//  `stateful-reject` vector (§9.1.1) is a sound document that only the state of the
//  executor it is put to condemns, and a `stateful-accept` vector (§9.1.2) a submission
//  whose key that state decides. Both are run against a backend composed in the state: by
//  `run` against the in-memory reference executor, and by `runStateful` against whatever
//  backend its caller composes.
//
//  And two things the corpus asks of a HARNESS rather than of an emitter, both
//  implemented here because a conformance suite is exactly the kind of code that
//  passes by doing nothing:
//
//    * assert that the number of vectors executed EQUALS the number the manifest
//      enumerates for the profile — not that they all passed, that the expected
//      count ran;
//    * be provable to go red. `Conformance.failedCodes` is what a go-red test
//      asserts on, and this library's own suite mutates a fixture to watch it.
//
//  This module performs NO IO. The host reads the files and hands them over, so
//  the same harness runs from a directory, an embedded resource, or a string a
//  test built — and so that nothing here has an opinion about where a corpus
//  lives.
// ============================================================================

/// Which families a participant must run (§2). Cumulative: an executor runs
/// everything a submitter runs, and a submitter everything an observer runs.
type Profile =
    /// Read an execution record: decode outcomes, recompute the identity that names
    /// them, and understand a refusal. Emits nothing.
    | Observer
    /// The above, plus authoring work: submit, score, and page the registry.
    | SubmitterProfile
    /// The above from the answering side — and the obligation unique to this
    /// profile: refuse every reject vector with the class the manifest names.
    | ExecutorProfile

[<RequireQualifiedAccess>]
module Profile =

    let encode (p: Profile) : string =
        match p with
        | Observer -> "observer"
        | SubmitterProfile -> "submitter"
        | ExecutorProfile -> "executor"

/// One corpus vector, as the manifest enumerates it.
type Vector =
    {
        Id: string
        Family: string
        /// The lowest profile that must run this vector. Reading it as always meaning
        /// "executor" is the mistake the specification warns about: the minting rule's
        /// reject vector is a SUBMITTER's pre-emit obligation, because the executor is
        /// forbidden to check it.
        Profile: string
        /// `round-trip` | `hash` | `reject` | `accept` | `stateful-reject` | `stateful-accept`.
        Kind: string
        File: string
        /// The digest of the fixture's own bytes.
        Sha256: string
        /// For a `hash` vector: the value an implementation must reproduce by
        /// recomputing it from the document's own content.
        Digest: string option
        /// For a `spec-hash` vector: the §4.5 intermediate, written out so an
        /// implementation that mints the wrong digest can see WHERE it diverged rather
        /// than only that it did.
        CanonicalPayload: string option
        /// For a `reject` or `stateful-reject` vector: the class the refusal must carry.
        Reject: string option
        /// For an `accept` vector: how a conformant reader must interpret it.
        Interpretation: string option
    }

/// The corpus manifest — the authoritative enumeration. Counts live here, never in
/// prose: a number written in a document drifts from the directory beside it.
type Manifest =
    {
        Specification: string
        EnvelopeVersion: int
        Families: string list
        /// Families the specification intends to add. A name here is not missing, and a
        /// certifying implementation is not failing to run it.
        ReservedFamilies: string list
        Profiles: Map<string, string list>
        Vectors: Vector list
    }

/// What an executor in a stated state must make of a vector's request.
type StatefulAnswer =
    /// Refuse it, with this `class` of the §5.7 refusal (`stateful-reject`, §9.1.1).
    | RefusedAs of refusal: string
    /// Accept the submission, and register the fit under the composite key this vector is,
    /// whose provider stands in for the executor's own (`stateful-accept`, §9.1.2).
    | KeyedAs of key: Vector

/// A vector decided against executor state: a request a conformant reader accepts, the
/// state, and the answer that state requires.
type StatefulVector =
    {
        /// The request, enumerated like any other vector.
        Vector: Vector
        /// The documents the executor has already answered with, each a vector of its own.
        State: Vector list
        /// What the executor must answer.
        Answer: StatefulAnswer
    }

/// What a vector's `state` says of the executor, read (§9.1.1).
type ExecutorState =
    {
        /// How the executor resolves each vintage named.
        Resolutions: ResolvedVintage list
        /// Pages the executor has returned: the outcomes it has registered, and the
        /// cursors it has issued.
        Pages: OutcomePage list
        /// Queries it issued a cursor for: each carries the cursor, as one of `Pages` does.
        Queries: RegistryQuery list
        /// Outcomes it has registered whose provider reports each diagnostic in the unit the
        /// outcome gives it, or in none.
        Outcomes: FitOutcome list
        /// What it said it held when it refused: the provider kinds it composes, its quota
        /// and spend, a capability it does not compose. No other class appears here.
        Refusals: Refusal list
    }

/// One check: which vector it ran under, which obligation it checked, and whether
/// that obligation held.
type CheckResult =
    { Vector: string
      Code: string
      Passed: bool
      Detail: string }

/// The stable codes a conformance run reports, so a report is greppable and a
/// failure can be looked up without reading the harness.
module ExecutionCodes =

    /// The corpus manifest is not the one this snapshot was pinned against.
    let manifestDrift = "EXEC-MANIFEST-DRIFT"
    /// A fixture's bytes are not the bytes the manifest records for it.
    let fixtureDrift = "EXEC-FIXTURE-DRIFT"
    /// Fewer (or more) vectors ran than the manifest enumerates for the profile.
    let vectorCount = "EXEC-VECTOR-COUNT"
    /// The manifest names a family this snapshot does not implement.
    let familyUnknown = "EXEC-FAMILY-UNKNOWN"
    /// A document this reader should have accepted was refused.
    let readRefused = "EXEC-READ-REFUSED"
    /// Re-encoding a decoded document did not reproduce its bytes.
    let roundTripBytes = "EXEC-ROUND-TRIP-BYTES"
    /// A recomputed identity does not equal the one the manifest records.
    let digestDrift = "EXEC-DIGEST-DRIFT"
    /// The §4.5 intermediate does not equal the one the corpus pins.
    let canonicalPayloadDrift = "EXEC-CANONICAL-PAYLOAD-DRIFT"
    /// A document that must be refused was accepted.
    let rejectAccepted = "EXEC-REJECT-ACCEPTED"
    /// A document was refused with the wrong class.
    let rejectClassDrift = "EXEC-REJECT-CLASS-DRIFT"
    /// A vector that must be answered was refused: a forward-compatibility one, so the
    /// implementation will break on the next additive change, or a `stateful-accept` one.
    let acceptRefused = "EXEC-ACCEPT-REFUSED"
    /// An accepted document was not interpreted as the manifest states.
    let interpretationDrift = "EXEC-INTERPRETATION-DRIFT"
    /// The reader caught a submitter's pre-emit obligation — which it is forbidden to
    /// check (§4.2 rule 2), because a party that verifies a hash it was handed has no
    /// conformant action available in the failing case.
    let preEmitCheckedByReader = "EXEC-PRE-EMIT-CHECKED-BY-READER"
    /// A stateful vector could not be run: its state is absent, unreadable, or says
    /// nothing this harness can put an executor in, or the key it names is not one.
    let stateUnusable = "EXEC-STATE-UNUSABLE"
    /// The executor answered a request its own state condemns.
    let stateIgnored = "EXEC-STATE-IGNORED"
    /// The executor refused such a request, as another refusal than the one named.
    let stateRefusalDrift = "EXEC-STATE-REFUSAL-DRIFT"
    /// The executor, in the same state, did not answer a request that state does not
    /// condemn, so its refusal of the vector says nothing about the state.
    let stateControlUnanswered = "EXEC-STATE-CONTROL-UNANSWERED"
    /// The executor registered an accepted fit under another composite key than its own
    /// resolution of the vintage gives (§4.3), or registered none.
    let stateKeyDrift = "EXEC-STATE-KEY-DRIFT"

/// The harness.
[<RequireQualifiedAccess>]
module Conformance =

    /// The digest of the corpus manifest this snapshot mirrors.
    ///
    /// **When this fails**, the specification moved. The remedy is never to update the
    /// constant on its own: re-read what changed, bring the mirror to it, re-run the
    /// vectors, and re-pin in the same commit. A pin advanced by itself is a snapshot
    /// that has stopped being one.
    let pinnedManifestDigest =
        "3d24e893264885ad8bb17785e0a5133b47ddc9d364c32ab3bdbfa15fd620efb8"

    /// The families this snapshot implements. A manifest naming one that is not here
    /// is a specification that grew a shape the mirror does not model.
    let implementedFamilies =
        [ "envelope"
          "vintage-ref"
          "fit-submission"
          "fit-outcome"
          "registry-query"
          "score-request"
          "refusal"
          "spec-hash"
          "output-snapshot"
          "scorecard" ]

    // ---- reading the manifest ------------------------------------------------

    let private prop (name: string) (v: JsonValue) =
        match v with
        | JsonObject fields -> fields |> List.tryFind (fun (k, _) -> k = name) |> Option.map snd
        | _ -> None

    let private str (name: string) (v: JsonValue) =
        match prop name v with
        | Some(JsonString s) -> Some s
        | _ -> None

    let private strList (name: string) (v: JsonValue) =
        match prop name v with
        | Some(JsonArray items) ->
            items
            |> List.choose (function
                | JsonString s -> Some s
                | _ -> None)
        | _ -> []

    let private vectorOf (v: JsonValue) : Vector =
        { Id = str "id" v |> Option.defaultValue ""
          Family = str "family" v |> Option.defaultValue ""
          Profile = str "profile" v |> Option.defaultValue ""
          Kind = str "kind" v |> Option.defaultValue ""
          File = str "file" v |> Option.defaultValue ""
          Sha256 = str "sha256" v |> Option.defaultValue ""
          Digest = str "digest" v
          CanonicalPayload = str "canonicalPayload" v
          Reject = str "reject" v
          Interpretation = str "interpretation" v }

    /// The manifest's root and its vector entries, unread.
    let private entriesOf (json: string) : Result<JsonValue * JsonValue list, string> =
        match Canonical.parse json with
        | Error detail -> Error("the corpus manifest does not parse: " + detail)
        | Ok root ->
            match prop "vectors" root with
            | Some(JsonArray(_ :: _ as items)) -> Ok(root, items)
            | _ -> Error "the corpus manifest enumerates no vectors"

    /// Parse the corpus manifest. Tolerant of members it does not know — adding one is
    /// additive, and a harness that refuses an unrecognised member is a harness that
    /// breaks on the next extension rather than reporting it.
    let parseManifest (json: string) : Result<Manifest, string> =
        entriesOf json
        |> Result.map (fun (root, entries) ->
            let profiles =
                match prop "profiles" root with
                | Some(JsonObject fields as listed) ->
                    fields |> List.map (fun (k, _) -> k, strList k listed) |> Map.ofList
                | _ -> Map.empty

            { Specification = str "specification" root |> Option.defaultValue ""
              EnvelopeVersion =
                match prop "envelopeVersion" root with
                | Some(JsonNumber(v, _)) -> int v
                | _ -> 0
              Families = strList "families" root
              ReservedFamilies = strList "reservedFamilies" root
              Profiles = profiles
              Vectors = entries |> List.map vectorOf })

    let private statefulReject = "stateful-reject"
    let private statefulAccept = "stateful-accept"

    /// The manifest's stateful vectors, each with the state and the answer its entry
    /// carries beyond an ordinary vector's (§9.1.1, §9.1.2). An entry that names no state,
    /// no answer, or a file the manifest does not enumerate is an error, because a vector
    /// whose state is missing would be run against an executor in no particular state.
    let statefulVectors (manifestText: string) : Result<StatefulVector list, string> =
        entriesOf manifestText
        |> Result.bind (fun (_, entries) ->
            let byFile =
                entries |> List.map vectorOf |> List.map (fun v -> v.File, v) |> Map.ofList

            let read (entry: JsonValue) =
                let v = vectorOf entry
                let files = strList "state" entry

                let answer =
                    if v.Kind = statefulReject then
                        str "refusal" entry
                        |> Option.map (RefusedAs >> Ok)
                        |> Option.defaultValue (Error(v.Id + " names no refusal"))
                    else
                        str "key" entry
                        |> Option.bind byFile.TryFind
                        |> Option.map (KeyedAs >> Ok)
                        |> Option.defaultValue (Error(v.Id + " names no key the manifest enumerates"))

                match answer, files |> List.filter (fun f -> not (byFile.ContainsKey f)) with
                | _, unknown :: _ -> Error(v.Id + " states a document the manifest does not enumerate: " + unknown)
                | Error detail, _ -> Error detail
                | Ok _, [] when List.isEmpty files -> Error(v.Id + " states no executor state")
                | Ok answer, [] ->
                    Ok
                        { Vector = v
                          State = files |> List.map (fun f -> byFile[f])
                          Answer = answer }

            let isStateful entry =
                List.contains (str "kind" entry) [ Some statefulReject; Some statefulAccept ]

            (entries |> List.filter isStateful, Ok [])
            ||> List.foldBack (fun entry acc ->
                acc |> Result.bind (fun read' -> read entry |> Result.map (fun s -> s :: read'))))

    /// The vectors a profile must run: every vector in every family the manifest maps
    /// to that profile. Certifying a subset is not certifying.
    let vectorsFor (profile: Profile) (manifest: Manifest) : Vector list =
        let families =
            manifest.Profiles
            |> Map.tryFind (Profile.encode profile)
            |> Option.defaultValue manifest.Families
            |> Set.ofList

        manifest.Vectors |> List.filter (fun v -> families.Contains v.Family)

    // ---- the checks ----------------------------------------------------------

    let private pass vector code detail =
        { Vector = vector
          Code = code
          Passed = true
          Detail = detail }

    let private fail vector code detail =
        { Vector = vector
          Code = code
          Passed = false
          Detail = detail }

    /// Is the corpus the one this snapshot was pinned against?
    let checkManifestPin (manifestText: string) : CheckResult =
        let normalised = manifestText.Replace("\r\n", "\n")
        let actual = Digest.sha256Hex normalised

        if actual = pinnedManifestDigest then
            pass "manifest" ExecutionCodes.manifestDrift "the corpus manifest is the one this mirror was pinned against"
        else
            fail
                "manifest"
                ExecutionCodes.manifestDrift
                ("the specification moved: the manifest now digests to "
                 + actual
                 + ", this mirror is pinned to "
                 + pinnedManifestDigest
                 + ". Read what changed, bring the mirror to it, re-run the vectors, and re-pin in the same commit.")

    let private checkFixtureBytes (v: Vector) (text: string) : CheckResult =
        let actual = Digest.sha256Hex (text.Replace("\r\n", "\n"))

        if actual = v.Sha256 then
            pass v.Id ExecutionCodes.fixtureDrift "the fixture's bytes are the bytes the manifest records"
        else
            fail v.Id ExecutionCodes.fixtureDrift ("expected " + v.Sha256 + ", the file digests to " + actual)

    /// Decode and re-encode. The bytes MUST be identical — this is the whole of a
    /// round-trip vector, and it is the check that catches member ordering, absent
    /// optionals, integer formatting and real-number layout all at once.
    let private checkRoundTrip (v: Vector) (text: string) : CheckResult list =
        match Codec.read text with
        | Error refusal ->
            [ fail
                  v.Id
                  ExecutionCodes.readRefused
                  ("the document was refused as '" + refusal.RejectClass + "': " + refusal.Detail) ]
        | Ok document ->
            let reEncoded = Codec.render document

            if reEncoded = text then
                [ pass v.Id ExecutionCodes.roundTripBytes "re-encoding reproduced the document byte for byte" ]
            else
                [ fail v.Id ExecutionCodes.roundTripBytes ("expected\n  " + text + "\ngot\n  " + reEncoded) ]

    /// The pipeline hash's identifier (§7.4). The rule is another specification's: it
    /// digests a pipeline's canonical document, and that specification's corpus is where
    /// an encoder is certified.
    let private pipelineHashAlgorithm = "compute-pipeline-sha256-v1"

    /// The bytes a submission's `specHash` is the digest of, under the rule it names.
    ///
    /// Under §4.5 that is the canonicalisation of the payload. Under the pipeline hash it
    /// is the payload itself, because every payload the corpus carries under that rule is
    /// already the canonical document, imported from the pipeline specification's corpus
    /// (§9.4). This mirror does not encode a pipeline and does not judge whether a payload
    /// is one: it checks carriage, which is all these vectors ask.
    let private intermediateOf (submission: FitSubmission) : Result<string, string> =
        if submission.SpecHashAlgorithm = Minting.algorithmId then
            Minting.canonicalise submission.SpecPayload
            |> Result.mapError Minting.describeRefusal
        elif submission.SpecHashAlgorithm = pipelineHashAlgorithm then
            Ok submission.SpecPayload
        else
            Error(
                "no recomputation is defined for a spec-hash vector minted under '"
                + submission.SpecHashAlgorithm
                + "'"
            )

    /// A `hash` vector asks a DIFFERENT recomputation depending on its family, and
    /// conflating the two is the most consequential implementation error available:
    /// a `fit-outcome` vector's digest is the composite-key address recomputed from the
    /// document's own key, while a `spec-hash` vector's is the minted `specHash`
    /// recomputed from the document's own payload.
    ///
    /// A `spec-hash` vector is recomputed under the rule ITS document names (§7.4), never
    /// under one assumed for the family: two rules are registered, and they write
    /// different bytes for the same payload.
    let private checkDigest (v: Vector) (document: Document) : CheckResult list =
        match v.Digest with
        | None -> []
        | Some expected ->
            let recomputed =
                match v.Family, document with
                | "fit-outcome", CompositeKeyDoc key -> Ok(Codec.compositeKeyHash key)
                | "fit-outcome", FitOutcomeDoc outcome -> Ok(Codec.compositeKeyHash outcome.CompositeKey)
                // The output families are addressed by the fit they are about (§9.4).
                | "output-snapshot", OutputSnapshotDoc snapshot -> Ok(Codec.compositeKeyHash snapshot.CompositeKey)
                | "scorecard", ScorecardDoc card -> Ok(Codec.compositeKeyHash card.CompositeKey)
                | "spec-hash", FitSubmissionDoc submission -> intermediateOf submission |> Result.map Digest.sha256
                | family, _ -> Error("no recomputation is defined for a hash vector in family '" + family + "'")

            let digestCheck =
                match recomputed with
                | Error detail -> fail v.Id ExecutionCodes.digestDrift detail
                | Ok actual when actual = expected ->
                    pass v.Id ExecutionCodes.digestDrift "the recomputed identity equals the one the corpus records"
                | Ok actual -> fail v.Id ExecutionCodes.digestDrift ("expected " + expected + ", recomputed " + actual)

            let payloadCheck =
                match v.CanonicalPayload, document with
                | Some expectedBytes, FitSubmissionDoc submission ->
                    match intermediateOf submission with
                    | Error detail -> [ fail v.Id ExecutionCodes.canonicalPayloadDrift detail ]
                    | Ok actual when actual = expectedBytes ->
                        [ pass
                              v.Id
                              ExecutionCodes.canonicalPayloadDrift
                              "the intermediate equals the one the corpus pins" ]
                    | Ok actual ->
                        [ fail
                              v.Id
                              ExecutionCodes.canonicalPayloadDrift
                              ("expected\n  " + expectedBytes + "\ngot\n  " + actual) ]
                | _ -> []

            digestCheck :: payloadCheck

    let private checkHash (v: Vector) (text: string) : CheckResult list =
        match Codec.read text with
        | Error refusal ->
            [ fail
                  v.Id
                  ExecutionCodes.readRefused
                  ("the document was refused as '" + refusal.RejectClass + "': " + refusal.Detail) ]
        | Ok document -> checkRoundTrip v text @ checkDigest v document

    /// A reject vector, routed by WHOSE obligation it is.
    ///
    /// The minting rule is the one class an executor is forbidden to check, so its
    /// vector is checked twice over: the reader must ACCEPT the document — anything
    /// else is a reader that has taken on a judgement it was not delegated — and the
    /// submitter's pre-emit check must refuse it.
    let private checkReject (v: Vector) (text: string) : CheckResult list =
        let expected = v.Reject |> Option.defaultValue ""

        if expected = RejectClass.submissionSpecHashNonCanonical then
            match Codec.read text with
            | Error refusal ->
                [ fail
                      v.Id
                      ExecutionCodes.preEmitCheckedByReader
                      ("the reader refused a pre-emit obligation as '"
                       + refusal.RejectClass
                       + "'; §4.2 rule 2 forbids it from checking this at all") ]
            | Ok(FitSubmissionDoc submission) ->
                let accepted =
                    pass
                        v.Id
                        ExecutionCodes.preEmitCheckedByReader
                        "the reader stored the hash it was handed, as §4.2 rule 2 requires"

                match Submitter.checkMinting submission with
                | Ok() ->
                    [ accepted
                      fail
                          v.Id
                          ExecutionCodes.rejectAccepted
                          "the submitter's pre-emit check did not catch a hash minted over the wrong bytes" ]
                | Error refusal when refusal.RejectClass = expected ->
                    [ accepted
                      pass v.Id ExecutionCodes.rejectClassDrift ("refused pre-emit: " + refusal.Detail) ]
                | Error refusal ->
                    [ accepted
                      fail
                          v.Id
                          ExecutionCodes.rejectClassDrift
                          ("expected '" + expected + "', got '" + refusal.RejectClass + "'") ]
            | Ok other ->
                [ fail
                      v.Id
                      ExecutionCodes.readRefused
                      ("a spec-hash vector must be a fit submission, this read as "
                       + Document.kindOf other) ]
        else
            match Codec.read text with
            | Ok document ->
                [ fail
                      v.Id
                      ExecutionCodes.rejectAccepted
                      ("the document was accepted as "
                       + Document.kindOf document
                       + "; it must be refused") ]
            | Error refusal when refusal.RejectClass = expected ->
                [ pass v.Id ExecutionCodes.rejectClassDrift ("refused as '" + expected + "': " + refusal.Detail) ]
            | Error refusal ->
                [ fail
                      v.Id
                      ExecutionCodes.rejectClassDrift
                      ("expected '"
                       + expected
                       + "', got '"
                       + refusal.RejectClass
                       + "': "
                       + refusal.Detail) ]

    /// A forward-compatibility vector: a document a conformant reader MUST accept, and
    /// must interpret as the manifest states. An implementation that refuses one is an
    /// implementation that will break on the next additive change.
    let private checkAccept (v: Vector) (text: string) : CheckResult list =
        match Codec.read text with
        | Error refusal ->
            [ fail v.Id ExecutionCodes.acceptRefused ("refused as '" + refusal.RejectClass + "': " + refusal.Detail) ]
        | Ok document ->
            let accepted =
                pass v.Id ExecutionCodes.acceptRefused "accepted, as forward compatibility requires"

            match v.Interpretation, document with
            | Some expected, RefusalDoc refusal ->
                let actual = Refusal.interpretation refusal

                if actual = expected then
                    [ accepted
                      pass v.Id ExecutionCodes.interpretationDrift ("interpreted as '" + expected + "'") ]
                else
                    [ accepted
                      fail
                          v.Id
                          ExecutionCodes.interpretationDrift
                          ("expected '" + expected + "', interpreted as '" + actual + "'") ]
            | _ -> [ accepted ]

    /// Run one vector.
    let runVector (load: Vector -> string) (v: Vector) : CheckResult list =
        let text = load v
        let bytes = checkFixtureBytes v text

        let behaviour =
            match v.Kind with
            | "round-trip" -> checkRoundTrip v text
            | "hash" -> checkHash v text
            | "reject" -> checkReject v text
            | "accept" -> checkAccept v text
            | kind when kind = statefulReject || kind = statefulAccept ->
                [ fail
                      v.Id
                      ExecutionCodes.stateUnusable
                      ("a "
                       + kind
                       + " vector is run against an executor in its state: use `runStateful`") ]
            | unknown -> [ fail v.Id ExecutionCodes.familyUnknown ("unknown vector kind '" + unknown + "'") ]

        bytes :: behaviour

    /// Read a vector's stated documents into the state they describe.
    let private readState (load: Vector -> string) (state: Vector list) : Result<ExecutorState, string> =
        let nothing v what =
            Error(v.Id + " is a " + what + ", which states nothing of an executor")

        (state,
         Ok
             { Resolutions = []
               Pages = []
               Queries = []
               Outcomes = []
               Refusals = [] })
        ||> List.foldBack (fun v acc ->
            acc
            |> Result.bind (fun read ->
                match Codec.read (load v) with
                | Ok(ResolvedVintageDoc r) ->
                    Ok
                        { read with
                            Resolutions = r :: read.Resolutions }
                | Ok(OutcomePageDoc p) -> Ok { read with Pages = p :: read.Pages }
                | Ok(RegistryQueryDoc q) when q.Page.Cursor.IsSome ->
                    Ok
                        { read with
                            Queries = q :: read.Queries }
                | Ok(FitOutcomeDoc o) ->
                    Ok
                        { read with
                            Outcomes = o :: read.Outcomes }
                | Ok(RefusalDoc(UnknownProvider _ | BudgetDenied _ | SubstrateUnavailable _ as r)) ->
                    Ok
                        { read with
                            Refusals = r :: read.Refusals }
                | Ok(RefusalDoc r) -> nothing v ("'" + Refusal.wireClass r + "' refusal")
                | Ok other -> nothing v (Document.kindOf other)
                | Error refusal -> Error(v.Id + " was refused as '" + refusal.RejectClass + "': " + refusal.Detail)))

    /// Every outcome a state registers, on a page or on its own.
    let private registeredIn (state: ExecutorState) : FitOutcome list =
        (state.Pages |> List.collect (fun p -> p.Outcomes)) @ state.Outcomes

    /// Put a request to the operation that answers it. The outer `Error` is an answer nobody
    /// can read as one, with the code it is reported under.
    let private ask
        (backend: IModelExecutionBackend)
        (request: Document)
        : Result<Result<unit, Refusal>, string * string> =
        match request with
        | VintageRefDoc asked -> Ok(backend.ResolveVintage asked |> Result.map ignore)
        | RegistryQueryDoc query -> Ok(backend.GetOutcomes query |> Result.map ignore)
        | ScoreRequestDoc score -> Ok(backend.Score score |> Result.map ignore)
        | FitSubmissionDoc submission ->
            // §5.3 — an item is refused on the receipt, never by refusing its batch.
            match Port.submitOne backend "stateful" submission with
            | Ok { Accepted = [ { Index = 0 } ]
                   Rejected = [] } -> Ok(Ok())
            | Ok { Accepted = []
                   Rejected = [ { Index = 0; Reason = reason } ] } -> Ok(Error reason)
            | Ok _ -> Error(ExecutionCodes.stateRefusalDrift, "the receipt does not account for the one item submitted")
            | Error refusal ->
                Error(
                    ExecutionCodes.stateRefusalDrift,
                    "the whole batch was refused, where a receipt refuses the item: "
                    + Refusal.describe refusal
                )
        | other -> Error(ExecutionCodes.stateUnusable, "no operation answers a " + Document.kindOf other)

    /// The page a cursor is asked for with: the smallest, so that two outcomes issue one.
    let private issuing = Page.first 1

    /// A cursor the executor issues now for a query, over the stated outcomes. Its text is
    /// the executor's own, so it is asked for and never taken from a document (§9.1.1).
    let private issueFor (backend: IModelExecutionBackend) (query: RegistryQuery) : Result<string, string> =
        match backend.GetOutcomes { query with Page = issuing } with
        | Ok { NextCursor = Some issued } -> Ok issued
        | Ok { NextCursor = None } -> Error "the executor issued no cursor over the stated outcomes"
        | Error refusal -> Error("the first page was refused: " + Refusal.describe refusal)

    /// The query a state says the request's cursor was issued for, where it says.
    let private issuedFor (state: ExecutorState) (query: RegistryQuery) : RegistryQuery option =
        state.Queries |> List.tryFind (fun q -> q.Page.Cursor = query.Page.Cursor)

    /// The request as this executor can be asked it: a cursor the state says was issued is
    /// one the executor does issue, for the query the state says (§9.1.1).
    let private requestOf
        (backend: IModelExecutionBackend)
        (state: ExecutorState)
        (request: Document)
        : Result<Document, string> =
        match request with
        | RegistryQueryDoc query ->
            match issuedFor state query with
            | None -> Ok request
            | Some own ->
                issueFor backend own
                |> Result.map (fun issued ->
                    RegistryQueryDoc
                        { query with
                            Page = { query.Page with Cursor = Some issued } })
        | _ -> Ok request

    /// The pin itself where the state would answer it, or would but for the row count it
    /// states, which is then left unstated (§5.2); otherwise a vintage the state resolves.
    let private resolvable (state: ExecutorState) (pin: VintageRef) : Result<VintageRef, string> =
        let stated = state.Resolutions |> List.map (fun r -> r.Ref)

        match
            stated
            |> List.tryFind (fun v -> v.DatasetId = pin.DatasetId && v.Version = pin.Version)
        with
        | Some own ->
            let unstated =
                Option.map (fun (c: ContentRef) -> { c with RowCount = None }) pin.ContentRef

            match own.ContentRef with
            | _ when pin.ContentRef.IsNone -> Ok pin
            | Some resolved when pin <> own && unstated = Some { resolved with RowCount = None } ->
                Ok { pin with ContentRef = unstated }
            | _ -> Ok own
        | None ->
            stated
            |> List.tryHead
            |> Option.map Ok
            |> Option.defaultValue (Error "the state resolves no vintage")

    /// The request with only what the state condemns changed (§9.1.1), and what the state
    /// still says of the executor it is asked of: a spent quota condemns every submission and
    /// a capability not composed every request for it, so those are left out.
    let private controlOf (state: ExecutorState) (request: Document) : Result<Document * Refusal list, string> =
        let without lifted =
            state.Refusals |> List.filter (lifted >> not)

        match request with
        | VintageRefDoc asked -> resolvable state asked |> Result.map (fun v -> VintageRefDoc v, state.Refusals)
        | FitSubmissionDoc submission ->
            let kind =
                state.Refusals
                |> List.tryPick (function
                    | UnknownProvider(_, known) when not (List.contains submission.ProviderKind known) ->
                        List.tryHead known
                    | _ -> None)
                |> Option.defaultValue submission.ProviderKind

            let reported (gate: Gate) =
                state.Outcomes
                |> List.tryFind (fun o -> Map.containsKey gate.Name o.Diagnostics)
                |> Option.map (fun o ->
                    { gate with
                        Unit = Map.tryFind gate.Name o.DiagnosticUnits })
                |> Option.defaultValue gate

            resolvable state submission.Vintage
            |> Result.map (fun vintage ->
                FitSubmissionDoc
                    { submission with
                        Vintage = vintage
                        ProviderKind = kind
                        Gates = submission.Gates |> List.map reported },
                without _.IsBudgetDenied)
        | ScoreRequestDoc score ->
            let registered = registeredIn state

            let artifact =
                if registered |> List.exists (fun o -> o.CompositeKeyHash = score.ArtifactKeyHash) then
                    Some score.ArtifactKeyHash
                else
                    registered
                    |> List.tryFind (fun o -> o.Status = "approved" && o.ArtifactRef.IsSome)
                    |> Option.map (fun o -> o.CompositeKeyHash)

            match artifact, resolvable state score.Input with
            | None, _ -> Error "the state registers no approved outcome with an artifact"
            | _, Error detail -> Error detail
            | Some key, Ok input ->
                Ok(
                    ScoreRequestDoc
                        { score with
                            ArtifactKeyHash = key
                            Input = input },
                    without _.IsSubstrateUnavailable
                )
        | other -> Error("no control is defined for a " + Document.kindOf other)

    /// A request the state does not condemn, asked of the same executor, or of one in that
    /// state less the refusals that condemn every such request (§9.1.1). `Error` says why it
    /// was not answered.
    let private askControl
        (compose: ExecutorState -> IModelExecutionBackend)
        (backend: IModelExecutionBackend)
        (state: ExecutorState)
        (request: Document)
        : Result<string, string> =
        let answered what =
            function
            | Ok(Ok()) -> Ok what
            | Ok(Error refusal) -> Error(what + " was refused: " + Refusal.describe refusal)
            | Error(_, detail) -> Error detail

        match request with
        | RegistryQueryDoc query ->
            // §5.5 — a cursor is good for its own query, at the limit it was issued under and
            // at any other.
            let own = issuedFor state query |> Option.defaultValue query

            issueFor backend own
            |> Result.bind (fun issued ->
                [ issuing.Limit; Page.maxLimit ]
                |> List.fold
                    (fun acc limit ->
                        acc
                        |> Result.bind (fun _ ->
                            { own with
                                Page = { Cursor = Some issued; Limit = limit } }
                            |> RegistryQueryDoc
                            |> ask backend
                            |> answered (
                                "a cursor the executor had just issued for this query at limit "
                                + string issuing.Limit
                                + ", presented at limit "
                                + string limit
                            )))
                    (Ok ""))
        | _ ->
            controlOf state request
            |> Result.bind (fun (control, refusals) ->
                let asked =
                    if List.length refusals = List.length state.Refusals then
                        backend
                    else
                        compose { state with Refusals = refusals }

                ask asked control
                |> answered "the request, changed only in what the state condemns")

    /// Is the request refused as its state requires, and one that state does not condemn
    /// still answered (§9.1.1)?
    let private checkRefused
        (compose: ExecutorState -> IModelExecutionBackend)
        (s: StatefulVector)
        (state: ExecutorState)
        (request: Document)
        (expected: string)
        : CheckResult list =
        let v = s.Vector
        let backend = compose state

        match
            requestOf backend state request
            |> Result.mapError (fun detail -> ExecutionCodes.stateControlUnanswered, detail)
            |> Result.bind (ask backend)
        with
        | Error(code, detail) -> [ fail v.Id code detail ]
        | Ok answer ->
            let refusal =
                match answer with
                | Ok() ->
                    fail
                        v.Id
                        ExecutionCodes.stateIgnored
                        ("the executor answered a request its state condemns; it must be refused as '"
                         + Option.defaultValue "" v.Reject
                         + "'")
                | Error refusal when Refusal.wireClass refusal = expected ->
                    pass v.Id ExecutionCodes.stateRefusalDrift ("refused: " + Refusal.describe refusal)
                | Error refusal ->
                    fail
                        v.Id
                        ExecutionCodes.stateRefusalDrift
                        ("expected '"
                         + expected
                         + "', got '"
                         + Refusal.wireClass refusal
                         + "': "
                         + Refusal.describe refusal)

            let control =
                match askControl compose backend state request with
                | Ok detail -> pass v.Id ExecutionCodes.stateControlUnanswered ("answered: " + detail)
                | Error detail -> fail v.Id ExecutionCodes.stateControlUnanswered detail

            [ refusal; control ]

    /// Is the submission accepted, and the fit registered under the key its state gives
    /// (§9.1.2)? The provider in `key` stands in for the executor's own.
    let private checkKeyed
        (backend: IModelExecutionBackend)
        (s: StatefulVector)
        (submission: FitSubmission)
        (key: CompositeKey)
        : CheckResult list =
        let id = s.Vector.Id

        let expected =
            { key with
                ProviderId = backend.ProviderId
                ProviderVersion = backend.ProviderVersion }

        let registered () =
            backend.GetOutcomes
                { SpecHashes = [ submission.SpecHash ]
                  Vintages = []
                  Statuses = []
                  BatchId = None
                  Page = Page.first Page.maxLimit }
            |> Result.map (fun page ->
                page.Outcomes
                |> List.filter (fun o -> o.CompositeKey.Seed = submission.Seed)
                |> List.map (fun o -> o.CompositeKeyHash, o.CompositeKey))

        match ask backend (FitSubmissionDoc submission) with
        | Error(code, detail) -> [ fail id code detail ]
        | Ok(Error refusal) ->
            [ fail id ExecutionCodes.acceptRefused ("the submission was refused: " + Refusal.describe refusal) ]
        | Ok(Ok()) ->
            let keyed =
                match registered () with
                | Error refusal -> Error("the outcomes were not read: " + Refusal.describe refusal)
                | Ok [] -> Error "the submission was accepted and no outcome is registered for it"
                | Ok found ->
                    found
                    |> List.tryFind (fun f -> f <> (Codec.compositeKeyHash expected, expected))
                    |> Option.map (fun (hash, other) ->
                        "expected\n  "
                        + Codec.render (CompositeKeyDoc expected)
                        + "\ngot, as "
                        + hash
                        + "\n  "
                        + Codec.render (CompositeKeyDoc other))
                    |> Option.map Error
                    |> Option.defaultValue (Ok())

            [ pass id ExecutionCodes.acceptRefused "accepted, as its state requires"
              match keyed with
              | Ok() -> pass id ExecutionCodes.stateKeyDrift "registered under the executor's own resolution"
              | Error detail -> fail id ExecutionCodes.stateKeyDrift detail ]

    /// Run one stateful vector against an executor (§9.1.1, §9.1.2).
    ///
    /// `compose` builds the executor under test in the state the vector gives. The request
    /// must round-trip like any sound document. Where the vector is a refusal, the executor
    /// must refuse it as the manifest names, and must still answer a request the same state
    /// does not condemn: without that last check an executor that refuses everything passes.
    /// Where it is a key, the executor must accept the submission and register the fit under
    /// that key. The outcome is read as soon as the receipt is, so a backend that fits in its
    /// own time is composed here so that a submission returns once its fit is registered.
    let runStateful
        (compose: ExecutorState -> IModelExecutionBackend)
        (load: Vector -> string)
        (s: StatefulVector)
        : CheckResult list =
        let v = s.Vector
        let text = load v

        let behaviour =
            match Codec.read text, readState load s.State with
            // `checkRoundTrip` has already reported a request the reader refused.
            | Error _, _ -> []
            | _, Error detail -> [ fail v.Id ExecutionCodes.stateUnusable detail ]
            | Ok request, Ok state ->
                match s.Answer with
                | RefusedAs expected -> checkRefused compose s state request expected
                | KeyedAs key ->
                    match request, Codec.read (load key) with
                    | FitSubmissionDoc submission, Ok(CompositeKeyDoc key) ->
                        checkKeyed (compose state) s submission key
                    | _, Ok(CompositeKeyDoc _) ->
                        [ fail v.Id ExecutionCodes.stateUnusable (Document.kindOf request + " is given no key") ]
                    | _ -> [ fail v.Id ExecutionCodes.stateUnusable (key.Id + " is not a composite key") ]

        checkFixtureBytes v text :: checkRoundTrip v text @ behaviour

    /// The in-memory reference executor, in the state a vector gives: what `run` composes
    /// for `runStateful`. It has one provider, which answers for every kind stated, and what
    /// a state does not describe is composed so that it condemns nothing.
    let referenceIn (state: ExecutorState) : IModelExecutionBackend =
        let quota, spent =
            state.Refusals
            |> List.tryPick (function
                | BudgetDenied(quota, spent, _) -> Some(Some quota, spent)
                | _ -> None)
            |> Option.defaultValue (None, 0.0)

        ReferenceExecutor.createHolding
            { ProviderId = "reference"
              ProviderVersion = "1"
              ProviderKinds =
                state.Refusals
                |> List.tryPick (function
                    | UnknownProvider(_, known) -> Some known
                    | _ -> None)
                |> Option.defaultValue [ "reference" ]
              Vintages = state.Resolutions |> List.map (fun r -> r.Ref)
              Instant = "1970-01-01T00:00:00+00:00"
              Quota = quota
              DiagnosticUnits =
                state.Outcomes
                |> List.collect (fun o -> Map.toList o.DiagnosticUnits)
                |> Map.ofList }
            { Outcomes = registeredIn state
              Spent = spent
              NotComposed =
                state.Refusals
                |> List.choose (function
                    | SubstrateUnavailable surface -> Some surface
                    | _ -> None) }

    /// Run a whole profile against the corpus. A stateful vector is run against
    /// the in-memory reference executor; every other vector against this mirror.
    ///
    /// `load` reads a vector's bytes; it is the host's, because this library performs
    /// no IO. `manifestText` is passed as well as the parsed manifest so the pin can be
    /// taken over the bytes rather than over a re-rendering of them — a re-rendering
    /// would agree with any manifest this harness can parse, which is the one thing the
    /// pin exists not to do.
    let run (profile: Profile) (manifestText: string) (manifest: Manifest) (load: Vector -> string) : CheckResult list =
        let selected = vectorsFor profile manifest

        let unknownFamilies =
            manifest.Families
            |> List.filter (fun f -> not (List.contains f implementedFamilies))

        let familyCheck =
            if List.isEmpty unknownFamilies then
                pass
                    "manifest"
                    ExecutionCodes.familyUnknown
                    ("every enumerated family is implemented: "
                     + String.concat ", " manifest.Families)
            else
                fail
                    "manifest"
                    ExecutionCodes.familyUnknown
                    ("the specification enumerates families this mirror does not model: "
                     + String.concat ", " unknownFamilies)

        let stateful, statefulChecks =
            match statefulVectors manifestText with
            | Ok vectors -> vectors |> List.map (fun s -> s.Vector.Id, s) |> Map.ofList, []
            | Error detail -> Map.empty, [ fail "manifest" ExecutionCodes.stateUnusable detail ]

        let results =
            selected
            |> List.collect (fun v ->
                match Map.tryFind v.Id stateful with
                | Some s -> runStateful referenceIn load s
                | None -> runVector load v)

        // §9.3 — assert that the number of vectors EXECUTED equals the number the
        // manifest enumerates. Not that they all passed: that the expected count ran.
        // A green run that exercised nothing looks exactly like a green run that
        // exercised everything.
        let executed =
            results
            |> List.map (fun r -> r.Vector)
            |> List.filter (fun v -> v <> "manifest")
            |> List.distinct

        let countCheck =
            if List.length executed = List.length selected then
                pass
                    "manifest"
                    ExecutionCodes.vectorCount
                    (string (List.length selected)
                     + " vectors enumerated for the "
                     + Profile.encode profile
                     + " profile, "
                     + string (List.length executed)
                     + " executed")
            else
                fail
                    "manifest"
                    ExecutionCodes.vectorCount
                    ("the manifest enumerates "
                     + string (List.length selected)
                     + " vectors for the "
                     + Profile.encode profile
                     + " profile but "
                     + string (List.length executed)
                     + " ran")

        checkManifestPin manifestText :: familyCheck :: countCheck :: statefulChecks
        @ results

    /// The whole run as one verdict, every failure named by its code.
    let certify
        (profile: Profile)
        (manifestText: string)
        (manifest: Manifest)
        (load: Vector -> string)
        : Result<unit, string> =
        match run profile manifestText manifest load |> List.filter (fun r -> not r.Passed) with
        | [] -> Ok()
        | failures ->
            failures
            |> List.map (fun r -> r.Code + " @ " + r.Vector + ": " + r.Detail)
            |> String.concat "; "
            |> Error

    /// The codes a run reported as FAILING — what a go-red self-test asserts on. A
    /// harness that has never been seen to fail is a harness nobody has tested.
    let failedCodes (results: CheckResult list) : string list =
        results
        |> List.filter (fun r -> not r.Passed)
        |> List.map (fun r -> r.Code)
        |> List.distinct
        |> List.sort

    /// A one-line-per-check report, for a host that wants to print one.
    let report (results: CheckResult list) : string list =
        results
        |> List.map (fun r ->
            (if r.Passed then "pass  " else "FAIL  ")
            + r.Code
            + " @ "
            + r.Vector
            + ": "
            + r.Detail)
