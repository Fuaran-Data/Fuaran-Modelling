// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling.DialectSeam

open Fuaran.Core
open Fuaran.Modelling

// ============================================================================
//  The dialect conformance corpus and its harness.
//
//  The seam is a public extension point, so its contract has to be executable by
//  people who did not write this library. What ships here is the machinery a
//  dialect runs against ITSELF: six fixture families, a set of universal laws
//  that need no fixtures at all, and a report in which every failure carries a
//  stable code naming the obligation it broke.
//
//  The corpus is DATA — a JSON document in the shape below — and it is
//  per-dialect, because expected payload bytes are dialect knowledge by
//  definition. What is universal is the shape, the harness, and the codes. A
//  dialect written in another language authors the same document and implements
//  the same checks; nothing here needs .NET to be true.
//
//  Fixture families:
//
//    projector   source -> import -> project: canonical bytes + hash, pinned
//    importer    source -> import: the residue report, pinned
//    validator   source -> validate: the findings, pinned, and whether it projects
//    gates       the dialect's default gate vocabulary, pinned
//    packs       source + pack -> apply: applied bytes, or a typed refusal
//    invariants  sibling states -> compare: the findings, pinned (OPTIONAL —
//                a dialect declaring none passes visibly rather than silently)
//    outputs     artifact -> snapshot: the canonical snapshot bytes, or a
//                refusal (OPTIONAL, seam 1.2 — the same visible pass)
//
//    remedies    failure pattern -> the remedies the catalogue names for it
//                (OPTIONAL, seam 1.4 — the same visible pass)
//    routines    a routine standing in a record -> a run through its binding,
//                a registration with its derivation, or a hard criterion over
//                its output: the stamped snapshot bytes, or the refusal by
//                name (OPTIONAL, seam 1.5 — the same visible pass)
//
//  and one check run over the projector family's pinned payloads with no
//  fixtures of its own: the model description (OPTIONAL, seam 1.3) — each
//  payload described, deterministically, in a shape the manager would write;
//  and, for a dialect that declines, the empty description.
//
//  Every fixture pins an OBSERVED value rather than describing an intention.
//  A corpus of intentions passes against an implementation that does something
//  else entirely, which is the failure this file exists to make impossible.
// ============================================================================

/// The stable codes a conformance run reports. Every check has one, passing or
/// failing, so a report is greppable and a dialect author can look up what broke
/// without reading the harness.
module Codes =

    // ---- universal (no fixtures required) ----
    let identityIncomplete = "DIALECT-IDENTITY-INCOMPLETE"
    let identityMismatch = "DIALECT-IDENTITY-MISMATCH"
    let seamSkew = "DIALECT-SEAM-SKEW"
    let vocabularyEmpty = "DIALECT-VOCABULARY-EMPTY"
    let vocabularyDuplicate = "DIALECT-VOCABULARY-DUPLICATE"
    let vocabularyUncovered = "DIALECT-VOCABULARY-UNCOVERED"
    let vocabularyUndeclared = "DIALECT-VOCABULARY-UNDECLARED"
    let mintNondeterministic = "DIALECT-MINT-NONDETERMINISTIC"
    let packUndeclaredAccepted = "DIALECT-PACK-UNDECLARED-ACCEPTED"

    // ---- projector family ----
    let importFailed = "DIALECT-IMPORT-FAILED"
    let projectRefused = "DIALECT-PROJECT-REFUSED"
    let projectBytesDrift = "DIALECT-PROJECT-BYTES-DRIFT"
    let projectHashDrift = "DIALECT-PROJECT-HASH-DRIFT"
    let projectorNondeterministic = "DIALECT-PROJECTOR-NONDETERMINISTIC"
    let hashRule = "DIALECT-HASH-RULE"
    let hashCollision = "DIALECT-HASH-COLLISION"
    let projectNotIdempotent = "DIALECT-PROJECT-NOT-IDEMPOTENT"

    // ---- importer family ----
    let residueDrift = "DIALECT-RESIDUE-DRIFT"
    let importNondeterministic = "DIALECT-IMPORT-NONDETERMINISTIC"

    // ---- validator family ----
    let validatorDrift = "DIALECT-VALIDATOR-DRIFT"
    let validatorNondeterministic = "DIALECT-VALIDATOR-NONDETERMINISTIC"
    let projectAcceptsBlocking = "DIALECT-PROJECT-ACCEPTS-BLOCKING"
    let projectRefusesValid = "DIALECT-PROJECT-REFUSES-VALID"

    // ---- gates family ----
    let gateMissing = "DIALECT-GATE-MISSING"
    let gateDrift = "DIALECT-GATE-DRIFT"
    let gateDuplicate = "DIALECT-GATE-DUPLICATE"

    // ---- packs family ----
    let packOutcomeDrift = "DIALECT-PACK-OUTCOME-DRIFT"
    let packNondeterministic = "DIALECT-PACK-NONDETERMINISTIC"

    // ---- invariants family (optional obligation, seam 1.1) ----
    let invariantDuplicate = "DIALECT-INVARIANT-DUPLICATE"
    let invariantUndescribed = "DIALECT-INVARIANT-UNDESCRIBED"
    let invariantUndeclared = "DIALECT-INVARIANT-UNDECLARED"
    let invariantDrift = "DIALECT-INVARIANT-DRIFT"
    let invariantNondeterministic = "DIALECT-INVARIANT-NONDETERMINISTIC"

    // ---- outputs family (optional obligation, seam 1.2, D46) ----
    let outputDuplicate = "DIALECT-OUTPUT-DUPLICATE"
    let outputUndescribed = "DIALECT-OUTPUT-UNDESCRIBED"
    let outputShapes = "DIALECT-OUTPUT-SHAPES"
    let outputUndeclared = "DIALECT-OUTPUT-UNDECLARED"
    let outputDrift = "DIALECT-OUTPUT-DRIFT"
    let outputNondeterministic = "DIALECT-OUTPUT-NONDETERMINISTIC"

    // ---- description (optional obligation, seam 1.3, D47) ----
    let describeEmpty = "DIALECT-DESCRIBE-EMPTY"
    let describeFailed = "DIALECT-DESCRIBE-FAILED"
    let describeNondeterministic = "DIALECT-DESCRIBE-NONDETERMINISTIC"
    let describeRefused = "DIALECT-DESCRIBE-REFUSED"

    // ---- remedies family (optional obligation, seam 1.4, D51) ----
    let remedyDuplicate = "DIALECT-REMEDY-DUPLICATE"
    let remedyUndescribed = "DIALECT-REMEDY-UNDESCRIBED"
    let remedyUnrepairable = "DIALECT-REMEDY-UNREPAIRABLE"
    let remedyMoves = "DIALECT-REMEDY-MOVES"
    let remedyUndeclared = "DIALECT-REMEDY-UNDECLARED"
    let remedyDrift = "DIALECT-REMEDY-DRIFT"
    let remedyNondeterministic = "DIALECT-REMEDY-NONDETERMINISTIC"

    // ---- routines family (optional obligation, seam 1.5, D53) ----
    let routineDuplicate = "DIALECT-ROUTINE-DUPLICATE"
    let routineUndescribed = "DIALECT-ROUTINE-UNDESCRIBED"
    let routineUnaddressed = "DIALECT-ROUTINE-UNADDRESSED"
    let routineOutputs = "DIALECT-ROUTINE-OUTPUTS"
    let routineUndeclared = "DIALECT-ROUTINE-UNDECLARED"
    let routineDrift = "DIALECT-ROUTINE-DRIFT"
    let routineNondeterministic = "DIALECT-ROUTINE-NONDETERMINISTIC"

    // ---- the readable body (optional obligation, seam 1.6, D54) ----
    let renderDeclined = "DIALECT-RENDER-DECLINED"
    let renderFailed = "DIALECT-RENDER-FAILED"
    let renderNondeterministic = "DIALECT-RENDER-NONDETERMINISTIC"

    // ---- the recreate corpus (D54): the manager's, not a dialect's ----
    let recreateBindingUnknown = "RECREATE-BINDING-UNKNOWN"
    let recreateDrift = "RECREATE-DRIFT"
    let recreateNondeterministic = "RECREATE-NONDETERMINISTIC"
    let recreateView = "RECREATE-VIEW"
    let recreateCoverage = "RECREATE-COVERAGE"

/// A projector fixture: an authoring document, and the exact bytes and hash the dialect
/// must produce from it.
type ProjectorCase =
    {
        Name: string
        Source: string
        Bytes: string
        Hash: string
        /// Which vocabulary terms this fixture exercises — the coverage gate's input.
        Covers: string list
    }

/// One expected residue entry. `Detail` is deliberately not pinned: a dialect may reword
/// its explanation freely, but WHAT it dropped and WHERE are contract.
type ResidueExpectation = { Path: string; Term: string }

/// An importer fixture: a document, and everything the dialect must report as residue.
type ImporterCase =
    {
        Name: string
        Source: string
        Residue: ResidueExpectation list
        /// Whether the imported spec must re-project to the same bytes after a further
        /// import round — projection idempotence, checked where the fixture asserts it.
        RoundTrip: bool
    }

/// One expected finding. Message text is not pinned; code and severity are.
type FindingExpectation = { Code: string; Severity: Severity }

/// A validator fixture: a document, the findings it must produce, and whether it projects.
type ValidatorCase =
    { Name: string
      Source: string
      Findings: FindingExpectation list
      Projects: bool }

/// A gate fixture: one entry of the dialect's default gate vocabulary.
type GateCase =
    { Name: string
      Threshold: float
      Direction: GateDirection }

/// What applying a pack must do.
type PackExpectation =
    /// Applied, and the resulting spec projects to exactly these bytes.
    | PackApplied of bytes: string
    /// Refused, with a refusal of this kind (`unknownKind` | `malformed` | `conflicts`).
    | PackRefused of kind: string

/// A pack fixture: a document, a pack, and what applying it must do.
type PackCase =
    { Name: string
      Source: string
      Pack: Pack
      Expect: PackExpectation }

/// One sibling's contribution to an invariant fixture: which sibling it stands for, which
/// state id that sibling recorded, and the authoring document the state's payload comes from.
///
/// The sibling and state ids are the fixture's own naming, not the dialect's — a corpus
/// exercises a comparator, and a comparator's input is a set of (sibling, state, payload)
/// triples whatever the surrounding forest actually is.
type InvariantSibling =
    { Sibling: string
      State: string
      Source: string }

/// One finding an invariant fixture must produce: which invariant, and which siblings it
/// names. The detail is not pinned — it is for a person, on the same reasoning that leaves a
/// validator's message and a residue entry's detail unpinned.
type InvariantExpectation =
    { InvariantId: string
      Siblings: string list }

/// An invariant fixture: a set of sibling states, and everything comparing them must find.
///
/// Pinning the EMPTY expectation is as important as pinning a populated one. A comparator that
/// never fires satisfies every fixture that expects a finding to be absent and none that
/// expects one to be present, so a corpus with only clean cases certifies a comparator that
/// does nothing at all.
type InvariantCase =
    { Name: string
      Siblings: InvariantSibling list
      Findings: InvariantExpectation list }

/// What an output fixture's artifact must produce: the snapshot, as its canonical bytes, or a
/// refusal. The refusal's text is not pinned — it is for a person, as a validator's message is.
type OutputExpectation =
    | SnapshotBytes of bytes: string
    | ArtifactRefused

/// An output fixture: an artifact document, and what reading it must produce.
type OutputCase =
    { Name: string
      Artifact: string
      Expect: OutputExpectation }

/// A remedy fixture: a failure pattern — an expectation kind on one quantity — and the ids of
/// every remedy the catalogue must name for it, in catalogue order. Pinning the EMPTY list matters
/// as much as a populated one, for the reason an invariant fixture's does.
type RemedyCase =
    { Name: string
      Quantity: string
      Expectation: ExpectationKind
      Remedies: string list }

/// What a routine fixture does with its routine.
type RoutineAct =
    /// Run the routine over an artifact through the dialect's binding.
    | RunRoutine of artifact: string
    /// Register the routine through the seam, with a derivation from its predecessor or none.
    | RegisterThrough of derivation: RoutineDerivation option
    /// Register a hard criterion over the routine's first declared output.
    | HardCriterion

/// What a routine fixture's act must produce: the stamped snapshot as its canonical bytes, the
/// act admitted, or a refusal by its `RoutineRefusal` code. A code is pinned where an artifact
/// refusal's text is not, because the code is what a host acts on.
type RoutineExpectation =
    | RoutineBytes of bytes: string
    | RoutineAdmitted
    | RoutineRefusedAs of code: string

/// A routine fixture: a routine, where the record has it stand (registered under the cited
/// identity, validated by a person, or retired), an act, and what the act must produce.
type RoutineCase =
    { Name: string
      Routine: RoutineRef
      Standing: RoutineStatus
      Act: RoutineAct
      Expect: RoutineExpectation }

/// One dialect's conformance corpus.
type DialectCorpus =
    {
        CorpusVersion: int
        SeamVersion: SeamVersion
        Dialect: string
        Projector: ProjectorCase list
        Importer: ImporterCase list
        Validator: ValidatorCase list
        Gates: GateCase list
        Packs: PackCase list
        /// The optional invariant obligation's fixtures. Absent in a corpus authored before seam
        /// 1.1, and absent in a corpus for a dialect that declares no invariants — both decode
        /// to the empty list and neither is a failure.
        Invariants: InvariantCase list
        /// The optional output-projection obligation's fixtures (seam 1.2). Absent in a corpus
        /// authored before it, and for a dialect that reads no outputs; both decode to empty.
        Outputs: OutputCase list
        /// The optional remedy-catalogue obligation's fixtures (seam 1.4). Absent in a corpus
        /// authored before it, and for a dialect that declares no remedies; both decode to empty.
        Remedies: RemedyCase list
        /// The optional routine-catalogue obligation's fixtures (seam 1.5). Absent in a corpus
        /// authored before it, and for a dialect that declares no routines; both decode to empty.
        Routines: RoutineCase list
    }

/// One check: which family and fixture it ran under, which obligation it checked, and
/// whether that obligation held.
type CheckResult =
    { Family: string
      Case: string
      Code: string
      Passed: bool
      Detail: string }

/// One recreate vector (D54): a document, the host it is checked against, and the result the
/// check pins for it, as its canonical encoding.
type RecreateCase =
    { VectorName: string
      VectorDocument: SpecificationDocument
      VectorHost: InMemoryHost
      VectorExpect: JVal }

/// The recreate corpus: the manager's own, run against any dialect bindings a host supplies.
type RecreateCorpus =
    { ReadsDocumentVersion: string
      Cases: RecreateCase list }

/// The corpus document format, and the harness that runs it.
[<RequireQualifiedAccess>]
module Conformance =

    /// The corpus document's own version. Bumped when the document SHAPE changes, which is
    /// a different question from the seam version — a corpus can gain a field without the
    /// dialect contract moving at all.
    let corpusVersion = 1

    let private tag = "dialect-conformance"

    // ---- decoding ------------------------------------------------------------

    type private ResultBuilder() =
        member _.Bind(m: Result<'a, 'e>, f: 'a -> Result<'b, 'e>) = Result.bind f m
        member _.Return(v: 'a) : Result<'a, 'e> = Ok v
        member _.ReturnFrom(m: Result<'a, 'e>) = m

    let private res = ResultBuilder()

    /// The string-error readers this file is written against. Core 0.37.0 retired its own
    /// (`Decode.getProp`, `strField`, `asString` and the rest) for the typed `Decoder`; these
    /// are its migration table's one-line replacements, kept under the old names so that every
    /// call site reads exactly as it did and the error stays a string at this boundary.
    module private Decode =
        let getProp (name: string) (el: JVal) : Result<JVal, string> =
            Decoder.describing (Decoder.field name Decoder.json) el

        let strField (name: string) (el: JVal) : Result<string, string> =
            Decoder.describing (Decoder.field name Decoder.str) el

        let asString (el: JVal) : Result<string, string> = Decoder.describing Decoder.str el
        let asFloat (el: JVal) : Result<float, string> = Decoder.describing Decoder.float el
        let asBool (el: JVal) : Result<bool, string> = Decoder.describing Decoder.bool el
        let asInt (el: JVal) : Result<int, string> = Decoder.describing Decoder.int el

        let mapList (d: JVal -> Result<'T, string>) (el: JVal) : Result<'T list, string> =
            Decoder.describing Decoder.items el
            |> Result.bind (fun items ->
                (items, Ok [])
                ||> List.foldBack (fun item acc ->
                    match d item, acc with
                    | Ok x, Ok xs -> Ok(x :: xs)
                    | Error e, _ -> Error e
                    | _, Error e -> Error e))

    let private listField (name: string) (d: JVal -> Result<'T, string>) (el: JVal) : Result<'T list, string> =
        Decode.getProp name el |> Result.bind (Decode.mapList d)

    /// An optional list field: absent key ⇒ empty. A family a dialect has no fixtures for
    /// is an omitted key, not an empty array it had to remember to write.
    let private optListField (name: string) (d: JVal -> Result<'T, string>) (el: JVal) : Result<'T list, string> =
        match el with
        | JObj fields when not (fields |> List.exists (fun (k, _) -> k = name)) -> Ok []
        | _ -> listField name d el

    let private boolField (name: string) (el: JVal) : Result<bool, string> =
        Decode.getProp name el |> Result.bind Decode.asBool

    let private floatField (name: string) (el: JVal) : Result<float, string> =
        Decode.getProp name el |> Result.bind Decode.asFloat

    let private decodeProjectorCase (el: JVal) : Result<ProjectorCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! source = Decode.strField "source" el
            let! bytes = Decode.strField "bytes" el
            let! hash = Decode.strField "hash" el
            let! covers = listField "covers" Decode.asString el

            return
                { Name = name
                  Source = source
                  Bytes = bytes
                  Hash = hash
                  Covers = covers }
        }

    let private decodeResidue (el: JVal) : Result<ResidueExpectation, string> =
        res {
            let! path = Decode.strField "path" el
            let! term = Decode.strField "term" el
            return { Path = path; Term = term }
        }

    let private decodeImporterCase (el: JVal) : Result<ImporterCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! source = Decode.strField "source" el
            let! residue = listField "residue" decodeResidue el
            let! roundTrip = boolField "roundTrip" el

            return
                { Name = name
                  Source = source
                  Residue = residue
                  RoundTrip = roundTrip }
        }

    let private decodeFinding (el: JVal) : Result<FindingExpectation, string> =
        res {
            let! code = Decode.strField "code" el
            let! sevText = Decode.strField "severity" el
            let! severity = Severity.tryParse sevText
            return { Code = code; Severity = severity }
        }

    let private decodeValidatorCase (el: JVal) : Result<ValidatorCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! source = Decode.strField "source" el
            let! findings = listField "findings" decodeFinding el
            let! projects = boolField "projects" el

            return
                { Name = name
                  Source = source
                  Findings = findings
                  Projects = projects }
        }

    let private decodeGateCase (el: JVal) : Result<GateCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! threshold = floatField "threshold" el
            let! dirText = Decode.strField "direction" el
            let! direction = GateDirection.tryParse dirText

            return
                { Name = name
                  Threshold = threshold
                  Direction = direction }
        }

    let private decodePack (el: JVal) : Result<Pack, string> =
        res {
            let! id = Decode.strField "id" el
            let! kind = Decode.strField "kind" el
            let! version = Decode.strField "version" el
            let! body = Decode.strField "body" el

            return
                { Id = id
                  Kind = kind
                  Version = version
                  Body = body }
        }

    let private decodeExpectation (el: JVal) : Result<PackExpectation, string> =
        res {
            let! t = Decode.strField "$type" el

            match t with
            | "applied" ->
                let! bytes = Decode.strField "bytes" el
                return PackApplied bytes
            | "refused" ->
                let! kind = Decode.strField "refusal" el
                return PackRefused kind
            | other -> return! Error("unknown pack expectation '" + other + "' (expected applied | refused)")
        }

    let private decodePackCase (el: JVal) : Result<PackCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! source = Decode.strField "source" el
            let! packEl = Decode.getProp "pack" el
            let! pack = decodePack packEl
            let! expectEl = Decode.getProp "expect" el
            let! expect = decodeExpectation expectEl

            return
                { Name = name
                  Source = source
                  Pack = pack
                  Expect = expect }
        }

    let private decodeInvariantSibling (el: JVal) : Result<InvariantSibling, string> =
        res {
            let! sibling = Decode.strField "sibling" el
            let! state = Decode.strField "state" el
            let! source = Decode.strField "source" el

            return
                { Sibling = sibling
                  State = state
                  Source = source }
        }

    let private decodeInvariantExpectation (el: JVal) : Result<InvariantExpectation, string> =
        res {
            let! invariantId = Decode.strField "invariantId" el
            let! siblings = listField "siblings" Decode.asString el

            return
                { InvariantId = invariantId
                  Siblings = siblings }
        }

    let private decodeInvariantCase (el: JVal) : Result<InvariantCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! siblings = listField "siblings" decodeInvariantSibling el
            let! findings = listField "findings" decodeInvariantExpectation el

            return
                { Name = name
                  Siblings = siblings
                  Findings = findings }
        }

    let private decodeOutputCase (el: JVal) : Result<OutputCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! artifact = Decode.strField "artifact" el
            let! expectEl = Decode.getProp "expect" el
            let! tag = Decode.strField "$type" expectEl

            let! expect =
                match tag with
                | "snapshot" -> Decode.strField "bytes" expectEl |> Result.map SnapshotBytes
                | "refused" -> Ok ArtifactRefused
                | other -> Error("unknown output expectation '" + other + "' (expected snapshot | refused)")

            return
                { Name = name
                  Artifact = artifact
                  Expect = expect }
        }

    let private decodeRemedyCase (el: JVal) : Result<RemedyCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! quantity = Decode.strField "quantity" el
            let! kindText = Decode.strField "expectation" el
            let! kind = ExpectationKind.tryParse kindText
            let! remedies = listField "remedies" Decode.asString el

            return
                { Name = name
                  Quantity = quantity
                  Expectation = kind
                  Remedies = remedies }
        }

    let private decodeRoutineCase (el: JVal) : Result<RoutineCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! routine = Decode.getProp "routine" el |> Result.bind Wire.decodeRoutineRef
            let! standingText = Decode.strField "standing" el
            let! standing = RoutineStatus.tryParse standingText
            let! actEl = Decode.getProp "act" el
            let! actTag = Decode.strField "$type" actEl

            let! act =
                match actTag with
                | "run" -> Decode.strField "artifact" actEl |> Result.map RunRoutine
                | "register" ->
                    match actEl with
                    | JObj fields when fields |> List.exists (fun (k, _) -> k = "derivation") ->
                        Decode.getProp "derivation" actEl
                        |> Result.bind Wire.decodeRoutineDerivation
                        |> Result.map (Some >> RegisterThrough)
                    | _ -> Ok(RegisterThrough None)
                | "hardCriterion" -> Ok HardCriterion
                | other -> Error("unknown routine act '" + other + "' (expected run | register | hardCriterion)")

            let! expectEl = Decode.getProp "expect" el
            let! expectTag = Decode.strField "$type" expectEl

            let! expect =
                match expectTag with
                | "snapshot" -> Decode.strField "bytes" expectEl |> Result.map RoutineBytes
                | "admitted" -> Ok RoutineAdmitted
                | "refused" -> Decode.strField "code" expectEl |> Result.map RoutineRefusedAs
                | other ->
                    Error(
                        "unknown routine expectation '"
                        + other
                        + "' (expected snapshot | admitted | refused)"
                    )

            return
                { Name = name
                  Routine = routine
                  Standing = standing
                  Act = act
                  Expect = expect }
        }

    let decodeCorpus (el: JVal) : Result<DialectCorpus, string> =
        res {
            let! marker = Decode.strField "corpus" el

            if marker <> tag then
                return! Error("not a dialect-conformance corpus (found '" + marker + "')")
            else
                let! version = Decode.getProp "corpusVersion" el |> Result.bind Decode.asInt
                let! seamText = Decode.strField "seamVersion" el
                let! seam = SeamVersion.tryParse seamText
                let! dialect = Decode.strField "dialect" el
                let! projector = optListField "projector" decodeProjectorCase el
                let! importer = optListField "importer" decodeImporterCase el
                let! validator = optListField "validator" decodeValidatorCase el
                let! gates = optListField "gates" decodeGateCase el
                let! packs = optListField "packs" decodePackCase el
                let! invariants = optListField "invariants" decodeInvariantCase el
                let! outputs = optListField "outputs" decodeOutputCase el
                let! remedies = optListField "remedies" decodeRemedyCase el
                let! routines = optListField "routines" decodeRoutineCase el

                return
                    { CorpusVersion = version
                      SeamVersion = seam
                      Dialect = dialect
                      Projector = projector
                      Importer = importer
                      Validator = validator
                      Gates = gates
                      Packs = packs
                      Invariants = invariants
                      Outputs = outputs
                      Remedies = remedies
                      Routines = routines }
        }

    /// Parse a corpus document. The host reads the file; this library performs no IO, so
    /// the same harness runs from a file, a resource, or a string a test built.
    let parseCorpus (json: string) : Result<DialectCorpus, string> =
        Json.parse json |> Result.bind decodeCorpus

    // ---- encoding ------------------------------------------------------------

    let private encodeResidue (r: ResidueExpectation) : JVal =
        JObj [ "path", JStr r.Path; "term", JStr r.Term ]

    let private encodeProjectorCase (c: ProjectorCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "source", JStr c.Source
              "bytes", JStr c.Bytes
              "hash", JStr c.Hash
              "covers", JArr(c.Covers |> List.map JStr) ]

    let private encodeImporterCase (c: ImporterCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "source", JStr c.Source
              "residue", JArr(c.Residue |> List.map encodeResidue)
              "roundTrip", JBool c.RoundTrip ]

    let private encodeValidatorCase (c: ValidatorCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "source", JStr c.Source
              "findings",
              JArr(
                  c.Findings
                  |> List.map (fun f -> JObj [ "code", JStr f.Code; "severity", JStr(Severity.encode f.Severity) ])
              )
              "projects", JBool c.Projects ]

    let private encodeGateCase (c: GateCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "threshold", JFloat c.Threshold
              "direction", JStr(GateDirection.encode c.Direction) ]

    let private encodePackCase (c: PackCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "source", JStr c.Source
              "pack",
              JObj
                  [ "id", JStr c.Pack.Id
                    "kind", JStr c.Pack.Kind
                    "version", JStr c.Pack.Version
                    "body", JStr c.Pack.Body ]
              "expect",
              (match c.Expect with
               | PackApplied bytes -> Canonical.typed "applied" [ "bytes", JStr bytes ]
               | PackRefused kind -> Canonical.typed "refused" [ "refusal", JStr kind ]) ]

    let private encodeInvariantCase (c: InvariantCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "siblings",
              JArr(
                  c.Siblings
                  |> List.map (fun s ->
                      JObj [ "sibling", JStr s.Sibling; "state", JStr s.State; "source", JStr s.Source ])
              )
              "findings",
              JArr(
                  c.Findings
                  |> List.map (fun f ->
                      JObj
                          [ "invariantId", JStr f.InvariantId
                            "siblings", JArr(f.Siblings |> List.map JStr) ])
              ) ]

    let private encodeOutputCase (c: OutputCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "artifact", JStr c.Artifact
              "expect",
              (match c.Expect with
               | SnapshotBytes bytes -> Canonical.typed "snapshot" [ "bytes", JStr bytes ]
               | ArtifactRefused -> Canonical.typed "refused" []) ]

    let private encodeRemedyCase (c: RemedyCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "quantity", JStr c.Quantity
              "expectation", JStr(ExpectationKind.encode c.Expectation)
              "remedies", JArr(c.Remedies |> List.map JStr) ]

    let private encodeRoutineCase (c: RoutineCase) : JVal =
        JObj
            [ "name", JStr c.Name
              "routine", Wire.encodeRoutineRef c.Routine
              "standing", JStr(RoutineStatus.encode c.Standing)
              "act",
              (match c.Act with
               | RunRoutine artifact -> Canonical.typed "run" [ "artifact", JStr artifact ]
               | RegisterThrough None -> Canonical.typed "register" []
               | RegisterThrough(Some d) -> Canonical.typed "register" [ "derivation", Wire.encodeRoutineDerivation d ]
               | HardCriterion -> Canonical.typed "hardCriterion" [])
              "expect",
              (match c.Expect with
               | RoutineBytes bytes -> Canonical.typed "snapshot" [ "bytes", JStr bytes ]
               | RoutineAdmitted -> Canonical.typed "admitted" []
               | RoutineRefusedAs code -> Canonical.typed "refused" [ "code", JStr code ]) ]

    /// The `invariants` key is emitted only when the family is populated.
    ///
    /// That is what keeps an existing corpus byte-identical after this seam version: a dialect
    /// declaring no invariants re-emits exactly the document it had, so the corpus pin does not
    /// move for a feature it does not use.
    let encodeCorpus (c: DialectCorpus) : JVal =
        JObj(
            [ "corpus", JStr tag
              "corpusVersion", JInt c.CorpusVersion
              "seamVersion", JStr(SeamVersion.encode c.SeamVersion)
              "dialect", JStr c.Dialect
              "projector", JArr(c.Projector |> List.map encodeProjectorCase)
              "importer", JArr(c.Importer |> List.map encodeImporterCase)
              "validator", JArr(c.Validator |> List.map encodeValidatorCase)
              "gates", JArr(c.Gates |> List.map encodeGateCase)
              "packs", JArr(c.Packs |> List.map encodePackCase) ]
            @ (match c.Invariants with
               | [] -> []
               | xs -> [ "invariants", JArr(xs |> List.map encodeInvariantCase) ])
            // The same construction for the output family (seam 1.2): a corpus with no output
            // fixtures re-emits the document it had.
            @ (match c.Outputs with
               | [] -> []
               | xs -> [ "outputs", JArr(xs |> List.map encodeOutputCase) ])
            // And for the remedy family (seam 1.4).
            @ (match c.Remedies with
               | [] -> []
               | xs -> [ "remedies", JArr(xs |> List.map encodeRemedyCase) ])
            // And for the routine family (seam 1.5).
            @ (match c.Routines with
               | [] -> []
               | xs -> [ "routines", JArr(xs |> List.map encodeRoutineCase) ])
        )

    /// Render a corpus for storage: canonical key order (Ordinal, as everywhere else in
    /// this library) with indentation, because a corpus is read by dialect authors as often
    /// as it is parsed by a harness. Deterministic — re-rendering an unchanged corpus
    /// produces identical bytes, so a diff means a change.
    let renderCorpus (c: DialectCorpus) : string = Wire.renderIndented (encodeCorpus c)

    // ---- the harness ---------------------------------------------------------

    let private check family case code passed detail =
        { Family = family
          Case = case
          Code = code
          Passed = passed
          Detail = detail }

    let private ok family case code detail = check family case code true detail
    let private fail family case code detail = check family case code false detail

    /// Import a fixture source, or report the import failure under the family's own name.
    let private tryImport
        (d: IDialect<'Spec>)
        (family: string)
        (case: string)
        (source: string)
        : Choice<'Spec * Residue list, CheckResult> =
        match d.Import source with
        | Error f -> Choice2Of2(fail family case Codes.importFailed (ImportFailure.describe f))
        | Ok outcome -> Choice1Of2(outcome.Spec, outcome.Residue)

    // ---- universal laws ------------------------------------------------------

    /// The checks that need no fixtures: identity, seam compatibility, vocabulary shape,
    /// minting determinism, and the pack-kind refusal.
    ///
    /// These are where a dialect fails FIRST if it is going to, and none of them can be
    /// satisfied by writing a fixture — which is the point of separating them.
    let universalLaws (host: SeamVersion) (d: IDialect<'Spec>) : CheckResult list =
        let family = "universal"
        let ident = d.Identity

        let identity =
            let missing =
                [ if ident.Id = "" then
                      "id"
                  if ident.Version = "" then
                      "version"
                  if ident.PayloadFormat = "" then
                      "payloadFormat"
                  if ident.SpecHashAlgorithm = "" then
                      "specHashAlgorithm" ]

            if List.isEmpty missing then
                ok family "identity" Codes.identityIncomplete "every identity field is populated"
            else
                fail family "identity" Codes.identityIncomplete ("empty: " + String.concat ", " missing)

        let skew =
            match SeamVersion.check host ident.TargetsSeam with
            | Ok() ->
                ok
                    family
                    "identity"
                    Codes.seamSkew
                    ("targets seam "
                     + SeamVersion.encode ident.TargetsSeam
                     + ", host "
                     + SeamVersion.encode host)
            | Error r -> fail family "identity" Codes.seamSkew (SeamRefusal.describe r)

        let vocabEmpty =
            if List.isEmpty d.Vocabulary then
                fail family "vocabulary" Codes.vocabularyEmpty "the dialect publishes no vocabulary"
            else
                ok family "vocabulary" Codes.vocabularyEmpty (sprintf "%d terms" (List.length d.Vocabulary))

        let vocabDuplicate =
            let dupes =
                d.Vocabulary
                |> List.countBy id
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map fst

            if List.isEmpty dupes then
                ok family "vocabulary" Codes.vocabularyDuplicate "no duplicate terms"
            else
                fail family "vocabulary" Codes.vocabularyDuplicate ("duplicated: " + String.concat ", " dupes)

        let mint =
            let probes = [ ""; "{}"; "{\"a\":1}"; ident.Id ]
            let unstable = probes |> List.filter (fun p -> d.Mint p <> d.Mint p)

            if List.isEmpty unstable then
                let hashes = probes |> List.map d.Mint |> List.distinct

                if List.length hashes = List.length (List.distinct probes) then
                    ok family "mint" Codes.mintNondeterministic "stable and discriminating over the probe set"
                else
                    fail family "mint" Codes.mintNondeterministic "distinct inputs minted to the same hash"
            else
                fail family "mint" Codes.mintNondeterministic "the same input minted two different hashes"

        [ identity; skew; vocabEmpty; vocabDuplicate; mint ]

    // ---- projector family ----------------------------------------------------

    let private runProjectorCase (d: IDialect<'Spec>) (c: ProjectorCase) : CheckResult list =
        let family = "projector"

        match tryImport d family c.Name c.Source with
        | Choice2Of2 f -> [ f ]
        | Choice1Of2(spec, _) ->
            match d.Project spec with
            | Error findings ->
                [ fail
                      family
                      c.Name
                      Codes.projectRefused
                      ("projection refused: "
                       + (findings |> List.map (fun f -> f.Code) |> String.concat ", ")) ]
            | Ok payload ->
                let bytes =
                    if payload.Body = c.Bytes then
                        ok family c.Name Codes.projectBytesDrift "canonical bytes match the pin"
                    else
                        fail family c.Name Codes.projectBytesDrift ("expected " + c.Bytes + ", got " + payload.Body)

                let hash =
                    if payload.SpecHash = c.Hash then
                        ok family c.Name Codes.projectHashDrift "spec hash matches the pin"
                    else
                        fail family c.Name Codes.projectHashDrift ("expected " + c.Hash + ", got " + payload.SpecHash)

                // The hash IS the minting rule applied to the bytes. A hash that is
                // anything else names nothing, and the composite key that carries it joins
                // two records that were never the same fit.
                let rule =
                    let minted = d.Mint payload.Body

                    if minted = payload.SpecHash then
                        ok family c.Name Codes.hashRule "hash = mint(canonical bytes)"
                    else
                        fail
                            family
                            c.Name
                            Codes.hashRule
                            ("mint(bytes) = " + minted + " but the payload carries " + payload.SpecHash)

                let identity =
                    let idOk =
                        payload.Dialect = d.Identity.Id && payload.Format = d.Identity.PayloadFormat

                    if idOk then
                        ok family c.Name Codes.identityMismatch "payload tags match the dialect identity"
                    else
                        fail
                            family
                            c.Name
                            Codes.identityMismatch
                            ("payload is tagged ("
                             + payload.Dialect
                             + ", "
                             + payload.Format
                             + ") but the dialect is ("
                             + d.Identity.Id
                             + ", "
                             + d.Identity.PayloadFormat
                             + ")")

                // Determinism is checked by repetition rather than by inspection: three
                // projections of the same spec, byte-identical, or the payload's identity
                // depends on when it was produced.
                let determinism =
                    let again =
                        [ 1..3 ]
                        |> List.map (fun _ ->
                            match d.Project spec with
                            | Ok p -> Some(p.Body, p.SpecHash)
                            | Error _ -> None)

                    if again |> List.forall (fun r -> r = Some(payload.Body, payload.SpecHash)) then
                        ok family c.Name Codes.projectorNondeterministic "three projections agree byte for byte"
                    else
                        fail
                            family
                            c.Name
                            Codes.projectorNondeterministic
                            "repeated projection produced a different payload"

                // Importing the dialect's OWN projection must reproduce it exactly. This is
                // the property that makes a payload a faithful rendering of a tree rather
                // than a lossy report about one.
                let idempotence =
                    match d.Import payload.Body with
                    | Error f ->
                        fail
                            family
                            c.Name
                            Codes.projectNotIdempotent
                            ("the dialect cannot import its own projection: " + ImportFailure.describe f)
                    | Ok back ->
                        match d.Project back.Spec with
                        | Error findings ->
                            fail
                                family
                                c.Name
                                Codes.projectNotIdempotent
                                ("re-projection refused: "
                                 + (findings |> List.map (fun f -> f.Code) |> String.concat ", "))
                        | Ok p2 when p2.Body = payload.Body && List.isEmpty back.Residue ->
                            ok family c.Name Codes.projectNotIdempotent "project ∘ import ∘ project is stable"
                        | Ok p2 when p2.Body <> payload.Body ->
                            fail
                                family
                                c.Name
                                Codes.projectNotIdempotent
                                ("re-projection drifted: " + payload.Body + " -> " + p2.Body)
                        | Ok _ ->
                            fail
                                family
                                c.Name
                                Codes.projectNotIdempotent
                                ("importing its own projection reported residue: "
                                 + (back.Residue |> List.map (fun r -> r.Term) |> String.concat ", "))

                [ bytes; hash; rule; identity; determinism; idempotence ]

    /// Distinct canonical bytes must mint distinct hashes, across the whole family.
    ///
    /// Checked against what the dialect ACTUALLY produces, not against the pins: a dialect
    /// whose hash is a constant satisfies every per-fixture comparison as soon as its
    /// corpus is regenerated — the pins move with it — and fails only here.
    let private projectorDiscrimination (d: IDialect<'Spec>) (cases: ProjectorCase list) : CheckResult list =
        let projected =
            cases
            |> List.choose (fun c ->
                match d.Import c.Source with
                | Error _ -> None
                | Ok o ->
                    match d.Project o.Spec with
                    | Error _ -> None
                    | Ok p -> Some(p.Body, p.SpecHash))
            |> List.distinctBy fst

        let collisions =
            projected
            |> List.groupBy snd
            |> List.filter (fun (_, xs) -> List.length xs > 1)
            |> List.map fst

        if List.isEmpty collisions then
            [ ok
                  "projector"
                  "*"
                  Codes.hashCollision
                  (sprintf "%d distinct payloads, all with distinct hashes" (List.length projected)) ]
        else
            [ fail
                  "projector"
                  "*"
                  Codes.hashCollision
                  ("distinct payloads share a hash: " + String.concat ", " collisions) ]

    /// The coverage gate: the published vocabulary and the fixtures' `covers` tags must be
    /// the same set. An uncovered term is an untested claim; an undeclared tag is a
    /// fixture exercising something the dialect does not admit to having.
    let private coverage (d: IDialect<'Spec>) (cases: ProjectorCase list) : CheckResult list =
        let declared = Set.ofList d.Vocabulary
        let covered = cases |> List.collect (fun c -> c.Covers) |> Set.ofList
        let uncovered = Set.difference declared covered |> Set.toList
        let undeclared = Set.difference covered declared |> Set.toList

        [ (if List.isEmpty uncovered then
               ok "projector" "*" Codes.vocabularyUncovered "every vocabulary term is exercised"
           else
               fail "projector" "*" Codes.vocabularyUncovered ("never exercised: " + String.concat ", " uncovered))
          (if List.isEmpty undeclared then
               ok "projector" "*" Codes.vocabularyUndeclared "every covered term is declared"
           else
               fail
                   "projector"
                   "*"
                   Codes.vocabularyUndeclared
                   ("covered but not declared: " + String.concat ", " undeclared)) ]

    // ---- importer family -----------------------------------------------------

    let private runImporterCase (d: IDialect<'Spec>) (c: ImporterCase) : CheckResult list =
        let family = "importer"

        match tryImport d family c.Name c.Source with
        | Choice2Of2 f -> [ f ]
        | Choice1Of2(spec, residue) ->
            // Compared as sorted sets of (path, term): a dialect is not forced into an
            // arbitrary emission order, but its own order still has to be stable, which is
            // the next check.
            let actual = residue |> List.map (fun r -> r.Path, r.Term) |> List.sort
            let expected = c.Residue |> List.map (fun r -> r.Path, r.Term) |> List.sort

            let show xs =
                xs |> List.map (fun (p, t) -> p + ":" + t) |> String.concat ", "

            let drift =
                if actual = expected then
                    ok family c.Name Codes.residueDrift (sprintf "%d residue entries, as pinned" (List.length actual))
                else
                    fail
                        family
                        c.Name
                        Codes.residueDrift
                        ("expected [" + show expected + "], got [" + show actual + "]")

            let determinism =
                let again =
                    [ 1..3 ]
                    |> List.map (fun _ ->
                        match d.Import c.Source with
                        | Ok o -> Some(o.Spec, o.Residue |> List.map (fun r -> r.Path, r.Term))
                        | Error _ -> None)

                let first = Some(spec, residue |> List.map (fun r -> r.Path, r.Term))

                if again |> List.forall (fun r -> r = first) then
                    ok family c.Name Codes.importNondeterministic "three imports agree"
                else
                    fail family c.Name Codes.importNondeterministic "repeated import produced a different outcome"

            let roundTrip =
                if not c.RoundTrip then
                    []
                else
                    match d.Project spec with
                    | Error findings ->
                        [ fail
                              family
                              c.Name
                              Codes.projectNotIdempotent
                              ("projection refused: "
                               + (findings |> List.map (fun f -> f.Code) |> String.concat ", ")) ]
                    | Ok payload ->
                        match d.Import payload.Body with
                        | Error f ->
                            [ fail
                                  family
                                  c.Name
                                  Codes.projectNotIdempotent
                                  ("cannot import its own projection: " + ImportFailure.describe f) ]
                        | Ok back ->
                            if back.Spec = spec then
                                [ ok
                                      family
                                      c.Name
                                      Codes.projectNotIdempotent
                                      "import ∘ project is the identity on the tree" ]
                            else
                                [ fail
                                      family
                                      c.Name
                                      Codes.projectNotIdempotent
                                      "importing its own projection produced a different tree" ]

            [ drift; determinism ] @ roundTrip

    // ---- validator family ----------------------------------------------------

    let private runValidatorCase (d: IDialect<'Spec>) (c: ValidatorCase) : CheckResult list =
        let family = "validator"

        match tryImport d family c.Name c.Source with
        | Choice2Of2 f -> [ f ]
        | Choice1Of2(spec, _) ->
            let findings = d.Validate spec

            let actual =
                findings |> List.map (fun f -> f.Code, Severity.encode f.Severity) |> List.sort

            let expected =
                c.Findings
                |> List.map (fun f -> f.Code, Severity.encode f.Severity)
                |> List.sort

            let show xs =
                xs |> List.map (fun (c, s) -> c + "/" + s) |> String.concat ", "

            let drift =
                if actual = expected then
                    ok family c.Name Codes.validatorDrift (sprintf "%d findings, as pinned" (List.length actual))
                else
                    fail
                        family
                        c.Name
                        Codes.validatorDrift
                        ("expected [" + show expected + "], got [" + show actual + "]")

            let determinism =
                let again = [ 1..3 ] |> List.map (fun _ -> d.Validate spec)

                if again |> List.forall (fun f -> f = findings) then
                    ok family c.Name Codes.validatorNondeterministic "three validations agree, in the same order"
                else
                    fail family c.Name Codes.validatorNondeterministic "repeated validation produced different findings"

            // The projector and the validator must agree about what "valid" means. This is
            // the seam's single most load-bearing law: it is what lets a caller trust that
            // anything holding a payload holds one whose spec passed.
            let blocks = findings |> List.exists Finding.blocks

            let agreement =
                match d.Project spec, blocks, c.Projects with
                | Ok _, true, _ ->
                    fail
                        family
                        c.Name
                        Codes.projectAcceptsBlocking
                        "the spec has a blocking finding and projected anyway"
                | Ok _, false, true -> ok family c.Name Codes.projectAcceptsBlocking "valid, and projects"
                | Ok _, false, false ->
                    fail family c.Name Codes.projectRefusesValid "the fixture pins a refusal but the spec projected"
                | Error _, true, false -> ok family c.Name Codes.projectAcceptsBlocking "blocking, and refused"
                | Error _, true, true ->
                    fail
                        family
                        c.Name
                        Codes.projectRefusesValid
                        "the fixture pins a projection but the spec was refused"
                | Error findings', false, _ ->
                    fail
                        family
                        c.Name
                        Codes.projectRefusesValid
                        ("no blocking finding, but projection refused with: "
                         + (findings' |> List.map (fun f -> f.Code) |> String.concat ", "))

            [ drift; determinism; agreement ]

    // ---- gates family --------------------------------------------------------

    let private runGates (d: IDialect<'Spec>) (cases: GateCase list) : CheckResult list =
        let family = "gates"
        let declared = d.DefaultGates

        let duplicates =
            declared
            |> List.countBy (fun g -> g.Request.Name)
            |> List.filter (fun (_, n) -> n > 1)
            |> List.map fst

        let dupCheck =
            if List.isEmpty duplicates then
                ok family "*" Codes.gateDuplicate (sprintf "%d gates, names distinct" (List.length declared))
            else
                fail family "*" Codes.gateDuplicate ("duplicated gate names: " + String.concat ", " duplicates)

        let perCase =
            cases
            |> List.map (fun c ->
                match declared |> List.tryFind (fun g -> g.Request.Name = c.Name) with
                | None ->
                    fail
                        family
                        c.Name
                        Codes.gateMissing
                        ("the dialect declares no default gate named '" + c.Name + "'")
                | Some g ->
                    if g.Request.Threshold = c.Threshold && g.Request.Direction = c.Direction then
                        ok family c.Name Codes.gateDrift "threshold and direction match the pin"
                    else
                        fail
                            family
                            c.Name
                            Codes.gateDrift
                            (sprintf
                                "expected %g %s, got %g %s"
                                c.Threshold
                                (GateDirection.encode c.Direction)
                                g.Request.Threshold
                                (GateDirection.encode g.Request.Direction)))

        dupCheck :: perCase

    // ---- packs family --------------------------------------------------------

    let private refusalKind (r: PackRefusal) : string =
        match r with
        | UnknownPackKind _ -> "unknownKind"
        | MalformedPack _ -> "malformed"
        | PackConflicts _ -> "conflicts"

    let private runPackCase (d: IDialect<'Spec>) (c: PackCase) : CheckResult list =
        let family = "packs"

        match tryImport d family c.Name c.Source with
        | Choice2Of2 f -> [ f ]
        | Choice1Of2(spec, _) ->
            let applied = d.ApplyPack c.Pack spec

            let determinism =
                let again = [ 1..3 ] |> List.map (fun _ -> d.ApplyPack c.Pack spec)

                if again |> List.forall (fun r -> r = applied) then
                    ok family c.Name Codes.packNondeterministic "three applications agree"
                else
                    fail family c.Name Codes.packNondeterministic "repeated application produced a different result"

            let outcome =
                match applied, c.Expect with
                | Ok spec', PackApplied expectedBytes ->
                    match d.Project spec' with
                    | Error findings ->
                        fail
                            family
                            c.Name
                            Codes.packOutcomeDrift
                            ("the packed spec does not project: "
                             + (findings |> List.map (fun f -> f.Code) |> String.concat ", "))
                    | Ok payload when payload.Body = expectedBytes ->
                        ok family c.Name Codes.packOutcomeDrift "the packed spec projects to the pinned bytes"
                    | Ok payload ->
                        fail
                            family
                            c.Name
                            Codes.packOutcomeDrift
                            ("expected " + expectedBytes + ", got " + payload.Body)
                | Ok _, PackRefused kind ->
                    fail
                        family
                        c.Name
                        Codes.packOutcomeDrift
                        ("expected a '" + kind + "' refusal, but the pack applied")
                | Error r, PackRefused kind when refusalKind r = kind ->
                    ok family c.Name Codes.packOutcomeDrift ("refused: " + PackRefusal.describe r)
                | Error r, PackRefused kind ->
                    fail
                        family
                        c.Name
                        Codes.packOutcomeDrift
                        ("expected a '"
                         + kind
                         + "' refusal, got '"
                         + refusalKind r
                         + "': "
                         + PackRefusal.describe r)
                | Error r, PackApplied _ ->
                    fail family c.Name Codes.packOutcomeDrift ("expected the pack to apply: " + PackRefusal.describe r)

            // A kind no dialect can have declared, synthesised by the harness rather than
            // taken from a fixture — a dialect must not be able to satisfy this law by
            // declining to write the fixture that would have caught it. A pack that
            // silently does nothing is indistinguishable from one that worked.
            let undeclared =
                let probe =
                    { Id = "conformance-probe"
                      Kind = "conformance-undeclared-kind"
                      Version = "1"
                      Body = "{}" }

                match d.ApplyPack probe spec with
                | Error(UnknownPackKind _) ->
                    ok family c.Name Codes.packUndeclaredAccepted "an undeclared kind is refused"
                | Error other ->
                    fail
                        family
                        c.Name
                        Codes.packUndeclaredAccepted
                        ("refused, but not as an unknown kind: " + PackRefusal.describe other)
                | Ok _ -> fail family c.Name Codes.packUndeclaredAccepted "an undeclared pack kind was applied"

            [ determinism; outcome; undeclared ]

    // ---- invariants family (the optional obligation) -------------------------

    /// The shape checks over a dialect's declared comparators.
    ///
    /// Run for every dialect, including one declaring none — and a dialect declaring none
    /// PASSES, visibly, with a check that says so. A silently-skipped family reads in a report
    /// exactly like a family that was never authored, and the difference between "this dialect
    /// has no cross-sibling invariants" and "somebody forgot" is the whole thing a reader of
    /// an optional obligation needs to know.
    let private invariantShape (d: IDialect<'Spec>) : CheckResult list =
        let family = "invariants"
        let declared = Seam.invariants d

        if List.isEmpty declared then
            [ ok family "*" Codes.invariantDuplicate "the dialect declares no invariant comparators (optional)" ]
        else
            let dupes =
                declared
                |> List.countBy (fun c -> c.Id)
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map fst

            let dupCheck =
                if List.isEmpty dupes then
                    ok
                        family
                        "*"
                        Codes.invariantDuplicate
                        (sprintf "%d invariants, ids distinct" (List.length declared))
                else
                    fail family "*" Codes.invariantDuplicate ("duplicated invariant ids: " + String.concat ", " dupes)

            // An id nobody can name cannot be declared a divergence from, and a description
            // nobody wrote leaves the person choosing invariants guessing what one means.
            let unnamed =
                declared
                |> List.filter (fun c -> c.Id.Trim() = "" || c.Description.Trim() = "")
                |> List.map (fun c -> if c.Id.Trim() = "" then "<empty id>" else c.Id)

            let describedCheck =
                if List.isEmpty unnamed then
                    ok family "*" Codes.invariantUndescribed "every invariant carries an id and a description"
                else
                    fail
                        family
                        "*"
                        Codes.invariantUndescribed
                        ("missing an id or a description: " + String.concat ", " unnamed)

            [ dupCheck; describedCheck ]

    /// Project one fixture sibling through the dialect's own projector.
    ///
    /// Through the projector rather than from a literal, deliberately: a comparator's real
    /// input is what the dialect PRODUCES, so a fixture that handed it hand-written bytes
    /// would certify the comparator against a payload the dialect might never emit.
    let private projectSibling
        (d: IDialect<'Spec>)
        (case: string)
        (s: InvariantSibling)
        : Choice<ProjectedState, CheckResult> =
        let family = "invariants"

        match d.Import s.Source with
        | Error f -> Choice2Of2(fail family case Codes.importFailed (ImportFailure.describe f))
        | Ok outcome ->
            match d.Project outcome.Spec with
            | Error findings ->
                Choice2Of2(
                    fail
                        family
                        case
                        Codes.projectRefused
                        ("projection refused: "
                         + (findings |> List.map (fun f -> f.Code) |> String.concat ", "))
                )
            | Ok payload ->
                Choice1Of2
                    { Sibling = s.Sibling
                      State = s.State
                      Payload = payload }

    let private runInvariantCase (d: IDialect<'Spec>) (c: InvariantCase) : CheckResult list =
        let family = "invariants"
        let declared = Seam.invariants d
        let declaredIds = declared |> List.map (fun x -> x.Id) |> Set.ofList

        let named = c.Findings |> List.map (fun f -> f.InvariantId) |> List.distinct

        let undeclared = named |> List.filter (fun id -> not (Set.contains id declaredIds))

        if not (List.isEmpty undeclared) then
            // A fixture naming an invariant the dialect does not declare is the optional
            // obligation's version of the coverage gate's undeclared-term failure: the corpus
            // is testing something this dialect does not admit to having.
            [ fail
                  family
                  c.Name
                  Codes.invariantUndeclared
                  ("the fixture expects findings from invariants this dialect does not declare: "
                   + String.concat ", " undeclared) ]
        else

            let projected = c.Siblings |> List.map (projectSibling d c.Name) |> List.ofSeq

            match
                projected
                |> List.tryPick (function
                    | Choice2Of2 f -> Some f
                    | _ -> None)
            with
            | Some failure -> [ failure ]
            | None ->
                let states =
                    projected
                    |> List.choose (function
                        | Choice1Of2 p -> Some p
                        | Choice2Of2 _ -> None)

                // Run through the manager's own evaluation host, exactly as a caller would — so
                // the id-stamping and the ordering are part of what is certified rather than
                // conveniences the harness reimplements.
                let findings = Forest.evaluate declared states

                let actual =
                    findings
                    |> List.map (fun f -> f.InvariantId, String.concat "," f.Siblings)
                    |> List.sort

                let expected =
                    c.Findings
                    |> List.map (fun f ->
                        f.InvariantId, (f.Siblings |> List.distinct |> List.sort |> String.concat ","))
                    |> List.sort

                let show xs =
                    if List.isEmpty xs then
                        "none"
                    else
                        xs |> List.map (fun (i, s) -> i + "@[" + s + "]") |> String.concat ", "

                let drift =
                    if actual = expected then
                        ok family c.Name Codes.invariantDrift (sprintf "%d findings, as pinned" (List.length actual))
                    else
                        fail family c.Name Codes.invariantDrift ("expected " + show expected + ", got " + show actual)

                let determinism =
                    let again = [ 1..3 ] |> List.map (fun _ -> Forest.evaluate declared states)

                    if again |> List.forall (fun f -> f = findings) then
                        ok family c.Name Codes.invariantNondeterministic "three comparisons agree, in the same order"
                    else
                        fail
                            family
                            c.Name
                            Codes.invariantNondeterministic
                            "repeated comparison produced different findings"

                [ drift; determinism ]

    // ---- outputs (the optional eighth obligation, D46) ------------------------

    /// The catalogue's own shape: names distinct, each described, and shape labels declared
    /// exactly where `Shape` applies. A dialect declaring no quantities passes visibly.
    let private outputShape (d: IDialect<'Spec>) : CheckResult list =
        let family = "outputs"
        let declared = Seam.quantities d

        if List.isEmpty declared then
            [ ok family "*" Codes.outputDuplicate "the dialect declares no output quantities (optional)" ]
        else
            let dupes =
                declared
                |> List.countBy (fun q -> q.Name)
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map fst

            let undescribed =
                declared
                |> List.filter (fun q -> q.Name.Trim() = "" || q.Description.Trim() = "")
                |> List.map (fun q -> if q.Name.Trim() = "" then "<empty name>" else q.Name)

            // A quantity a shape applies to with no labels can never pass a shape criterion,
            // and labels on one it does not apply to are labels nothing can ask about.
            let shapeless =
                declared
                |> List.filter (fun q -> List.contains ShapeKind q.Admits = List.isEmpty q.Shapes)
                |> List.map (fun q -> q.Name)

            let check' code okText failText xs =
                if List.isEmpty xs then
                    ok family "*" code okText
                else
                    fail family "*" code (failText + String.concat ", " xs)

            [ check'
                  Codes.outputDuplicate
                  (sprintf "%d quantities, names distinct" (List.length declared))
                  "duplicated quantity names: "
                  dupes
              check'
                  Codes.outputUndescribed
                  "every quantity carries a name and a description"
                  "missing a name or a description: "
                  undescribed
              check'
                  Codes.outputShapes
                  "shape labels are declared exactly where a shape expectation applies"
                  "shape labels and the shape expectation disagree for: "
                  shapeless ]

    /// Everything a snapshot reports that its catalogue does not declare as reported — the
    /// name, the unit, and for a label, the label.
    let private undeclaredIn (catalogue: QuantityDeclaration list) (s: OutputSnapshot) : string list =
        s.Quantities
        |> List.choose (fun q ->
            match catalogue |> List.tryFind (fun c -> c.Name = q.Name) with
            | None -> Some(q.Name + " (not in the catalogue)")
            | Some c when c.Unit <> q.Unit -> Some(q.Name + " (in another unit than declared)")
            | Some c ->
                match q.Value with
                | Categorical label when not (List.contains label c.Shapes) ->
                    Some(q.Name + " (label '" + label + "' is not declared)")
                | _ -> None)

    let private runOutputCase (d: IDialect<'Spec>) (c: OutputCase) : CheckResult list =
        let family = "outputs"
        let catalogue = Seam.quantities d

        if List.isEmpty catalogue then
            // Fixtures for a dialect that declares no quantities test something it does not
            // admit to having — the invariant family's undeclared failure, for outputs.
            [ fail
                  family
                  c.Name
                  Codes.outputUndeclared
                  "the corpus carries output fixtures for a dialect that declares no output quantities" ]
        else
            let first = Seam.snapshot d c.Artifact

            match c.Expect, first with
            | ArtifactRefused, Error _ -> [ ok family c.Name Codes.outputDrift "the artifact is refused, as pinned" ]
            | ArtifactRefused, Ok s ->
                [ fail family c.Name Codes.outputDrift ("expected a refusal, got " + Wire.renderOutputSnapshot s) ]
            | SnapshotBytes _, Error reason ->
                [ fail family c.Name Codes.outputDrift ("expected a snapshot, the artifact was refused: " + reason) ]
            | SnapshotBytes pinned, Ok s ->
                let bytes = Wire.renderOutputSnapshot s

                let drift =
                    if bytes = pinned then
                        ok family c.Name Codes.outputDrift "the snapshot bytes are the pinned bytes"
                    else
                        fail family c.Name Codes.outputDrift ("expected " + pinned + ", got " + bytes)

                let undeclared =
                    match undeclaredIn catalogue s with
                    | [] -> ok family c.Name Codes.outputUndeclared "every quantity reported is declared, as declared"
                    | xs ->
                        fail
                            family
                            c.Name
                            Codes.outputUndeclared
                            ("reported beyond the catalogue: " + String.concat ", " xs)

                let determinism =
                    if [ 1..3 ] |> List.forall (fun _ -> Seam.snapshot d c.Artifact = first) then
                        ok family c.Name Codes.outputNondeterministic "three readings agree"
                    else
                        fail family c.Name Codes.outputNondeterministic "repeated readings of one artifact differ"

                [ drift; undeclared; determinism ]

    // ---- description (the optional ninth obligation, D47) ----------------------

    /// A projector fixture's pinned payload, tagged as this dialect's: what the description and
    /// readable-body checks hand the dialect, so each is asked about a body it projects.
    let private fixturePayload (d: IDialect<'Spec>) (c: ProjectorCase) : SpecPayload =
        { Dialect = d.Identity.Id
          Format = d.Identity.PayloadFormat
          Body = c.Bytes
          SpecHash = c.Hash }

    /// The description of every projector fixture's pinned payload. A dialect that declines the
    /// obligation must describe the empty description — its document's dialect-owned members
    /// empty rather than some other shape — and passes visibly. One that implements it must
    /// describe every payload it projects, the same way three times, in a shape the manager's
    /// write checks accept. No fixture pins a description: what it must SAY is the dialect's,
    /// and what the manager requires of it is checked here.
    let private describeChecks (d: IDialect<'Spec>) (cases: ProjectorCase list) : CheckResult list =
        let family = "describe"
        let payloadOf = fixturePayload d

        match box d with
        | :? IModelDescription ->
            cases
            |> List.collect (fun c ->
                let payload = payloadOf c
                let first = Seam.describe d payload

                match first with
                | Error reason ->
                    [ fail
                          family
                          c.Name
                          Codes.describeFailed
                          ("the dialect could not describe a payload it projects: " + reason) ]
                | Ok description ->
                    let determinism =
                        if [ 1..3 ] |> List.forall (fun _ -> Seam.describe d payload = first) then
                            ok family c.Name Codes.describeNondeterministic "three descriptions agree"
                        else
                            fail
                                family
                                c.Name
                                Codes.describeNondeterministic
                                "repeated descriptions of one payload differ"

                    let shape =
                        match SpecificationDocument.checkDescription description with
                        | [] ->
                            ok family c.Name Codes.describeRefused "the manager's write checks accept the description"
                        | refusals ->
                            fail
                                family
                                c.Name
                                Codes.describeRefused
                                (refusals |> List.map DocumentRefusal.describe |> String.concat "; ")

                    [ ok family c.Name Codes.describeFailed "the payload is described"
                      determinism
                      shape ])
        | _ ->
            let nonEmpty =
                cases
                |> List.filter (fun c -> Seam.describe d (payloadOf c) <> Ok ModelDescription.empty)
                |> List.map (fun c -> c.Name)

            if List.isEmpty nonEmpty then
                [ ok
                      family
                      "*"
                      Codes.describeEmpty
                      "the dialect declines the model-description obligation (optional); its description is empty" ]
            else
                [ fail
                      family
                      "*"
                      Codes.describeEmpty
                      ("a declining dialect described a non-empty description for: "
                       + String.concat ", " nonEmpty) ]

    // ---- the readable body (the optional twelfth obligation, D54) ---------------

    /// A dialect implementing the readable-body obligation must render every payload it projects,
    /// the same way three times. No fixture pins a rendering: what a view of a body says is the
    /// dialect's, for a person to read. A dialect that declines is reported with a passing check:
    /// its bodies are shown as written.
    let private renderChecks (d: IDialect<'Spec>) (cases: ProjectorCase list) : CheckResult list =
        let family = "render"

        match box d with
        | :? IReadableBody ->
            cases
            |> List.collect (fun c ->
                let payload = fixturePayload d c

                match Seam.renderBody d payload with
                | BodyAsWritten reason ->
                    [ fail
                          family
                          c.Name
                          Codes.renderFailed
                          ("the dialect could not render a payload it projects: " + reason) ]
                | first ->
                    [ ok family c.Name Codes.renderFailed "the payload is rendered"
                      (if [ 1..3 ] |> List.forall (fun _ -> Seam.renderBody d payload = first) then
                           ok family c.Name Codes.renderNondeterministic "three renderings agree"
                       else
                           fail family c.Name Codes.renderNondeterministic "repeated renderings of one payload differ") ])
        | _ ->
            [ ok
                  family
                  "*"
                  Codes.renderDeclined
                  "the dialect declines the readable-body obligation (optional); its bodies are shown as written" ]

    // ---- remedies (the optional tenth obligation, D51) -------------------------

    /// The catalogue's own shape: ids distinct, each described, each repairing at least one
    /// pattern the dialect's output catalogue can fail (a declared quantity, a kind it admits), and
    /// each naming at least one move with move ids distinct. A dialect declaring no remedies
    /// passes visibly.
    let private remedyShape (d: IDialect<'Spec>) : CheckResult list =
        let family = "remedies"
        let declared = Seam.remedies d

        if List.isEmpty declared then
            [ ok family "*" Codes.remedyDuplicate "the dialect declares no remedies (optional)" ]
        else
            let quantities = Seam.quantities d

            let dupes =
                declared
                |> List.countBy (fun r -> r.Id)
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map fst

            let undescribed =
                declared
                |> List.filter (fun r -> r.Id.Trim() = "" || r.Description.Trim() = "")
                |> List.map (fun r -> if r.Id.Trim() = "" then "<empty id>" else r.Id)

            let repairable (p: FailurePattern) =
                quantities
                |> List.exists (fun q -> q.Name = p.Quantity && List.contains p.Expectation q.Admits)

            let unrepairable =
                declared
                |> List.filter (fun r -> List.isEmpty r.Repairs || not (List.forall repairable r.Repairs))
                |> List.map (fun r -> r.Id)

            let moveless =
                declared
                |> List.filter (fun r ->
                    List.isEmpty r.Moves
                    || (r.Moves |> List.map (fun m -> m.Id) |> List.distinct |> List.length)
                       <> List.length r.Moves
                    || r.Moves |> List.exists (fun m -> m.Id.Trim() = "" || m.Description.Trim() = ""))
                |> List.map (fun r -> r.Id)

            let check' code okText failText xs =
                if List.isEmpty xs then
                    ok family "*" code okText
                else
                    fail family "*" code (failText + String.concat ", " xs)

            [ check'
                  Codes.remedyDuplicate
                  (sprintf "%d remedies, ids distinct" (List.length declared))
                  "duplicated remedy ids: "
                  dupes
              check'
                  Codes.remedyUndescribed
                  "every remedy carries an id and a description"
                  "missing an id or a description: "
                  undescribed
              check'
                  Codes.remedyUnrepairable
                  "every remedy repairs a failure the output catalogue can report"
                  "repairing no pattern, or a pattern on an undeclared quantity or kind: "
                  unrepairable
              check'
                  Codes.remedyMoves
                  "every remedy names its moves, each with a distinct id and a description"
                  "naming no move, a duplicated move or an undescribed one: "
                  moveless ]

    let private runRemedyCase (d: IDialect<'Spec>) (c: RemedyCase) : CheckResult list =
        let family = "remedies"
        let catalogue = Seam.remedies d

        if List.isEmpty catalogue then
            [ fail
                  family
                  c.Name
                  Codes.remedyUndeclared
                  "the corpus carries remedy fixtures for a dialect that declares no remedies" ]
        else
            let pattern =
                { Quantity = c.Quantity
                  Expectation = c.Expectation }

            let named () =
                Seam.remedies d
                |> List.filter (fun r -> List.contains pattern r.Repairs)
                |> List.map (fun r -> r.Id)

            let first = named ()

            [ (if first = c.Remedies then
                   ok family c.Name Codes.remedyDrift "the catalogue names the pinned remedies"
               else
                   fail
                       family
                       c.Name
                       Codes.remedyDrift
                       ("expected ["
                        + String.concat ", " c.Remedies
                        + "], got ["
                        + String.concat ", " first
                        + "]"))
              (if [ 1..3 ] |> List.forall (fun _ -> named () = first) then
                   ok family c.Name Codes.remedyNondeterministic "three readings agree"
               else
                   fail family c.Name Codes.remedyNondeterministic "repeated readings of the catalogue differ") ]

    // ---- routines (the optional eleventh obligation, D53) ----------------------

    /// The routine catalogue's own shape: identities distinct by (id, version), each with a
    /// content address for its definition hash, each described, and each producing at least
    /// one quantity the output catalogue declares, in the declared unit. A dialect declaring no routines passes visibly.
    let private routineShape (d: IDialect<'Spec>) : CheckResult list =
        let family = "routines"
        let declared = Seam.routines d

        if List.isEmpty declared then
            [ ok family "*" Codes.routineDuplicate "the dialect declares no routines (optional)" ]
        else
            let quantities = Seam.quantities d
            let label (x: RoutineDeclaration) = RoutineRef.label x.Routine

            let dupes =
                declared
                |> List.countBy (fun x -> x.Routine.Id, x.Routine.Version)
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map (fun ((id, version), _) -> id + "@" + version)

            let undescribed =
                declared
                |> List.filter (fun x ->
                    x.Routine.Id.Trim() = ""
                    || x.Routine.Version.Trim() = ""
                    || x.Routine.DefinitionHash.Trim() = ""
                    || x.Description.Trim() = "")
                |> List.map label

            // The manager's own rule for a new registration (D70), so a dialect that passes here
            // is not refused for its hashes the first time a host registers one (D72).
            let unaddressed =
                declared
                |> List.filter (fun x -> not (Routines.isContentAddress x.Routine.DefinitionHash))
                |> List.map (fun x -> label x + " states '" + x.Routine.DefinitionHash + "'")

            let produces (o: RoutineOutput) =
                quantities |> List.exists (fun q -> q.Name = o.Quantity && q.Unit = o.Unit)

            let outputless =
                declared
                |> List.filter (fun x -> List.isEmpty x.Outputs || not (List.forall produces x.Outputs))
                |> List.map label

            let check' code okText failText xs =
                if List.isEmpty xs then
                    ok family "*" code okText
                else
                    fail family "*" code (failText + String.concat ", " xs)

            [ check'
                  Codes.routineDuplicate
                  (sprintf "%d routines, identities distinct" (List.length declared))
                  "duplicated routine identities: "
                  dupes
              check'
                  Codes.routineUndescribed
                  "every routine carries an id, a version, a definition hash and a description"
                  "missing an id, a version, a definition hash or a description: "
                  undescribed
              check'
                  Codes.routineUnaddressed
                  "every routine's definition hash is a content address"
                  "a definition hash is not a content address — 'sha256:' and 64 lowercase hex digits are required, or no session registers the routine: "
                  unaddressed
              check'
                  Codes.routineOutputs
                  "every routine produces quantities the output catalogue declares, in the declared unit"
                  "producing nothing, or a quantity the output catalogue does not declare as produced: "
                  outputless ]

    /// The record a routine fixture runs against: the routine registered under the cited
    /// identity with the outputs the dialect declares for its id and version, then validated by a
    /// person or retired as the fixture says. A dialect that declares no such id and version
    /// gets no record; the act then reads the refusal the seam gives for an unbound routine.
    let private standingRecord (d: IDialect<'Spec>) (c: RoutineCase) : Exploration =
        let r = c.Routine
        let at = "2026-01-01T00:00:00Z"

        let outputs =
            Seam.routines d
            |> List.tryFind (fun x -> x.Routine.Id = r.Id && x.Routine.Version = r.Version)
            |> Option.map (fun x -> x.Outputs)
            |> Option.defaultValue []

        let registered =
            Routines.register
                { Routine = r
                  Dialects = [ d.Identity.Id ]
                  Outputs = outputs
                  Derivation = None
                  Reason = "conformance"
                  RegisteredBy = "conformance"
                  RegisteredAt = at }
                Routines.empty

        let stood =
            match c.Standing, registered with
            | RoutineRegistered, _
            | _, Error _ -> registered
            | RoutineValidated, Ok book ->
                Routines.recordRun
                    { Routine = r
                      VectorSetHash = "conformance"
                      Results =
                        [ { Vector = "conformance"
                            Passed = true
                            Detail = "" } ]
                      RunBy = "conformance"
                      RunAt = at }
                    book
                |> Result.bind (Routines.validate r "conformance" (PersonActor "conformance") at "conformance")
            | RoutineRetired, Ok book -> Routines.retire r "conformance" at "conformance" book

        { Exploration.empty with
            Routines = stood |> Result.defaultValue Routines.empty }

    /// What one routine fixture's act produced, in the expectation's own vocabulary.
    let private routineAct (d: IDialect<'Spec>) (c: RoutineCase) : RoutineExpectation =
        let e = standingRecord d c

        let refused (r: RoutineRefusal) = RoutineRefusedAs(RoutineRefusal.code r)

        match c.Act with
        | RunRoutine artifact ->
            match Seam.runRoutine d e c.Routine artifact with
            | Ok s -> RoutineBytes(Wire.renderOutputSnapshot s)
            | Error r -> refused r
        | RegisterThrough derivation ->
            match Seam.registerRoutine d c.Routine derivation "conformance" "conformance" "2026-01-01T00:00:00Z" with
            | Ok _ -> RoutineAdmitted
            | Error r -> refused r
        | HardCriterion ->
            let quantity =
                match Routines.tryEntry c.Routine e.Routines with
                | Some entry ->
                    match entry.Registration.Outputs with
                    | o :: _ -> o.Quantity
                    | [] -> ""
                | None -> ""

            let criterion =
                { Id = "conformance-hard"
                  Quantity = quantity
                  Scope = ""
                  Unit = None
                  Expectation = Sign Positive
                  Force = Hard
                  Source = SourceRef "conformance"
                  Strength = Firm
                  Routine = Some c.Routine }

            match Scoring.register e [ criterion ] "" "conformance" "2026-01-01T00:00:00Z" with
            | Ok _ -> RoutineAdmitted
            | Error(RoutineFindings(r :: _)) -> refused r
            | Error other -> RoutineRefusedAs(ScoringRefusal.describe other)

    let private describeExpectation (x: RoutineExpectation) : string =
        match x with
        | RoutineBytes bytes -> bytes
        | RoutineAdmitted -> "admitted"
        | RoutineRefusedAs code -> "refused (" + code + ")"

    let private runRoutineCase (d: IDialect<'Spec>) (c: RoutineCase) : CheckResult list =
        let family = "routines"

        if List.isEmpty (Seam.routines d) then
            [ fail
                  family
                  c.Name
                  Codes.routineUndeclared
                  "the corpus carries routine fixtures for a dialect that declares no routines" ]
        else
            let first = routineAct d c

            let drift =
                if first = c.Expect then
                    ok family c.Name Codes.routineDrift ("the act produces the pinned " + describeExpectation first)
                else
                    fail
                        family
                        c.Name
                        Codes.routineDrift
                        ("expected "
                         + describeExpectation c.Expect
                         + ", got "
                         + describeExpectation first)

            let determinism =
                if [ 1..3 ] |> List.forall (fun _ -> routineAct d c = first) then
                    ok family c.Name Codes.routineNondeterministic "three acts agree"
                else
                    fail family c.Name Codes.routineNondeterministic "repeated acts on one fixture differ"

            [ drift; determinism ]

    // ---- the run -------------------------------------------------------------

    /// Run a dialect against a corpus, as a host implementing `host` would.
    ///
    /// Ordered universal-laws-first so a report reads top-down: a dialect whose identity or
    /// seam version is wrong has nothing to learn from thirty fixture failures underneath.
    let runWith (host: SeamVersion) (d: IDialect<'Spec>) (corpus: DialectCorpus) : CheckResult list =
        let dialectTag =
            if corpus.Dialect = d.Identity.Id then
                [ ok "universal" "corpus" Codes.identityMismatch "the corpus names this dialect" ]
            else
                [ fail
                      "universal"
                      "corpus"
                      Codes.identityMismatch
                      ("the corpus is for '"
                       + corpus.Dialect
                       + "' but the dialect is '"
                       + d.Identity.Id
                       + "'") ]

        universalLaws host d
        @ dialectTag
        @ coverage d corpus.Projector
        @ (corpus.Projector |> List.collect (runProjectorCase d))
        @ projectorDiscrimination d corpus.Projector
        @ (corpus.Importer |> List.collect (runImporterCase d))
        @ (corpus.Validator |> List.collect (runValidatorCase d))
        @ runGates d corpus.Gates
        @ (corpus.Packs |> List.collect (runPackCase d))
        @ invariantShape d
        @ (corpus.Invariants |> List.collect (runInvariantCase d))
        @ outputShape d
        @ (corpus.Outputs |> List.collect (runOutputCase d))
        @ describeChecks d corpus.Projector
        @ renderChecks d corpus.Projector
        @ remedyShape d
        @ (corpus.Remedies |> List.collect (runRemedyCase d))
        @ routineShape d
        @ (corpus.Routines |> List.collect (runRoutineCase d))

    /// Run against the seam version this build implements.
    let run (d: IDialect<'Spec>) (corpus: DialectCorpus) : CheckResult list = runWith SeamVersion.current d corpus

    /// The whole run as one verdict, every failure named by its code.
    let certify (d: IDialect<'Spec>) (corpus: DialectCorpus) : Result<unit, string> =
        match run d corpus |> List.filter (fun r -> not r.Passed) with
        | [] -> Ok()
        | failures ->
            failures
            |> List.map (fun r -> r.Code + " @ " + r.Family + "/" + r.Case + ": " + r.Detail)
            |> String.concat "; "
            |> Error

    /// The codes a run reported as FAILING — what a go-red self-test asserts on. A harness
    /// that has never been seen to fail is a harness nobody has tested.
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
            + r.Family
            + "/"
            + r.Case
            + ": "
            + r.Detail)

    // ---- the recreate corpus (D54) ---------------------------------------------

    let private recreateTag = "recreate-check"

    let private encodeRecreateCase (c: RecreateCase) : JVal =
        JObj
            [ "name", JStr c.VectorName
              "document", SpecificationDocument.encode c.VectorDocument
              "host", RecreateHost.encodeInMemory c.VectorHost
              "expect", c.VectorExpect ]

    let private decodeRecreateCase (el: JVal) : Result<RecreateCase, string> =
        res {
            let! name = Decode.strField "name" el
            let! document = Decode.getProp "document" el |> Result.bind SpecificationDocument.decode
            let! host = Decode.getProp "host" el |> Result.bind RecreateHost.decodeInMemory
            let! expect = Decode.getProp "expect" el

            return
                { VectorName = name
                  VectorDocument = document
                  VectorHost = host
                  VectorExpect = expect }
        }

    let encodeRecreateCorpus (c: RecreateCorpus) : JVal =
        JObj
            [ "corpus", JStr recreateTag
              "corpusVersion", JInt corpusVersion
              "documentVersion", JStr c.ReadsDocumentVersion
              "vectors", JArr(c.Cases |> List.map encodeRecreateCase) ]

    let renderRecreateCorpus (c: RecreateCorpus) : string =
        Wire.renderIndented (encodeRecreateCorpus c)

    let parseRecreateCorpus (json: string) : Result<RecreateCorpus, string> =
        Json.parse json
        |> Result.bind (fun el ->
            res {
                let! tag = Decode.strField "corpus" el

                let! () =
                    if tag = recreateTag then
                        Ok()
                    else
                        Error("not a " + recreateTag + " corpus ('" + tag + "')")

                let! version = Decode.strField "documentVersion" el
                let! cases = listField "vectors" decodeRecreateCase el

                return
                    { ReadsDocumentVersion = version
                      Cases = cases }
            })

    /// Run the recreate corpus with the dialect bindings a host supplies by name. Per vector: every
    /// dialect it holds resolves to a binding; the check returns the pinned result, the same way
    /// three times; and the readable view carries the document's address and one requirement line
    /// per host function. Across the corpus: the pinned document version is this build's, and the
    /// vectors reach `recreatable`, `migrated` and every finding.
    let runRecreateCorpus (bindings: string -> DialectBinding option) (corpus: RecreateCorpus) : CheckResult list =
        let family = "recreate"
        let canonical (v: JVal) = Canonical.write Rendering.CrossHost v

        let runCase (c: RecreateCase) : CheckResult list * RecreateResult option =
            match c.VectorHost.HeldDialects |> List.filter (bindings >> Option.isNone) with
            | (_ :: _) as unknown ->
                [ fail
                      family
                      c.VectorName
                      Codes.recreateBindingUnknown
                      ("no binding is supplied for " + String.concat ", " unknown) ],
                None
            | [] ->
                let host = RecreateHost.inMemory bindings c.VectorHost
                let first = Recreate.check host c.VectorDocument
                let got = canonical (RecreateResult.encode first)
                let pinned = canonical c.VectorExpect

                let drift =
                    if got = pinned then
                        ok family c.VectorName Codes.recreateDrift "the check returns the pinned result"
                    else
                        fail family c.VectorName Codes.recreateDrift ("expected " + pinned + ", got " + got)

                let determinism =
                    if [ 1..3 ] |> List.forall (fun _ -> Recreate.check host c.VectorDocument = first) then
                        ok family c.VectorName Codes.recreateNondeterministic "three checks agree"
                    else
                        fail family c.VectorName Codes.recreateNondeterministic "repeated checks of one vector differ"

                let view =
                    ReadableView.project (BodyAsWritten "the corpus renders no body") c.VectorDocument

                let viewCheck =
                    if
                        view.Address = SpecificationDocument.address c.VectorDocument
                        && List.length view.Requirements = List.length c.VectorDocument.HostFunctions
                    then
                        ok family c.VectorName Codes.recreateView "the view carries the address and every requirement"
                    else
                        fail
                            family
                            c.VectorName
                            Codes.recreateView
                            "the view does not carry the address or a requirement line per host function"

                [ drift; determinism; viewCheck ], (if got = pinned then Some first else None)

        let runs = corpus.Cases |> List.map runCase

        let reached =
            runs |> List.choose snd |> List.collect RecreateResult.codes |> List.distinct

        let missing =
            ("recreatable" :: "migrated" :: RecreateFinding.codes)
            |> List.filter (fun code -> not (List.contains code reached))

        let version =
            if corpus.ReadsDocumentVersion = SpecificationDocument.documentVersion then
                ok family "corpus" Codes.recreateCoverage "the corpus pins this build's document version"
            else
                fail
                    family
                    "corpus"
                    Codes.recreateCoverage
                    ("the corpus pins document version "
                     + corpus.ReadsDocumentVersion
                     + "; this build writes "
                     + SpecificationDocument.documentVersion)

        let coverage =
            if List.isEmpty missing then
                ok family "corpus" Codes.recreateCoverage "every result and every finding is reached"
            else
                fail family "corpus" Codes.recreateCoverage ("no vector reaches " + String.concat ", " missing)

        (runs |> List.collect fst) @ [ version; coverage ]
