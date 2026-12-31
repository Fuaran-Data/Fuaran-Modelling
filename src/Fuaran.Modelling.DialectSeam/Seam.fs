// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling.DialectSeam

open Fuaran.Core
open Fuaran.Modelling

// ============================================================================
//  The dialect seam.
//
//  The manager records decisions about spec states without ever reading one.
//  Everything it deliberately does not know — what a model is, which parameters
//  are legal, what the payload crossing the execution wire looks like — lives
//  behind this seam, in a DIALECT.
//
//  A dialect supplies six things, and this file is the contract for all of them:
//
//    1. spec-tree types      the closed vocabulary of its model class
//    2. validators           the deterministic verify tier
//    3. a projector          typed tree -> canonical payload bytes (+ the hash)
//    4. a parse-back importer with a RESIDUE report
//    5. default gate vocabulary, on the generic (name, threshold, direction) triple
//    6. a pack schema        priors / calibration / hierarchy bundles
//
//  and may supply six more, each optional and each its own interface:
//
//    7. invariant comparators  over sibling states                 (seam 1.1)
//    8. output projection      a quantity catalogue and a snapshot (seam 1.2)
//    9. model description      what a body needs, for its document (seam 1.3)
//   10. remedy catalogue       failure patterns to typed moves     (seam 1.4)
//   11. routine catalogue      post-fit routines and their binding (seam 1.5)
//   12. readable body          the body as lines a person reads    (seam 1.6)
//
//  The seam is a PUBLIC extension point: dialects are written by people who did
//  not write this library and cannot be asked to change it. So the contract is
//  executable (see `Conformance`) rather than described, it is versioned, and
//  version skew is a typed refusal rather than a subtle misbehaviour.
// ============================================================================

/// The version of the seam contract itself.
///
/// Two integers, compared by a stated rule rather than by ordering intuition: a MAJOR
/// change removes or re-types an obligation, a MINOR change adds one that older dialects
/// can decline to use. Anything that would break a conforming dialect is major, and that
/// is the only test.
type SeamVersion = { Major: int; Minor: int }

/// Why a dialect could not be used at all — the skew refusal, kept apart from every
/// other refusal in this file because it is answered differently. A dialect that fails a
/// validator obligation has a bug; a dialect that targets a seam this host does not
/// implement is not broken, it is not applicable, and the caller's move is to obtain a
/// different build rather than to fix anything.
type SeamRefusal =
    /// The dialect targets a different major seam. No compatibility is possible.
    | MajorSkew of dialect: SeamVersion * host: SeamVersion
    /// The dialect targets a newer minor of this major — it may rely on obligations this
    /// host does not implement.
    | NewerMinor of dialect: SeamVersion * host: SeamVersion

[<RequireQualifiedAccess>]
module SeamVersion =

    /// The seam version this library implements.
    ///
    /// 1.6 added the OPTIONAL readable-body obligation (`IReadableBody`, D54): a dialect renders a
    /// body it wrote as lines a person reads, for the document's readable view. Minor on the same
    /// test and by the same construction as 1.1 to 1.5 before it: a dialect that does not render
    /// keeps compiling and conforming, and its bodies are shown as written.
    ///
    /// 1.5 refined output projection with the OPTIONAL routine-catalogue obligation
    /// (`IRoutineCatalogue`, D53): a dialect declares its post-fit routines and binds each to an
    /// implementation. Minor on the same test and by the same construction as 1.1 to 1.4 before
    /// it: the eighth obligation's members are unchanged, and a dialect that declares no routine
    /// keeps compiling and conforming.
    ///
    /// 1.4 added the OPTIONAL remedy-catalogue obligation (`IRemedyCatalogue`, D51), minor on the
    /// same test and by the same construction as 1.1 to 1.3 before it.
    ///
    /// 1.3 added the OPTIONAL model-description obligation (`IModelDescription`, D47), minor on
    /// the same test and by the same construction as 1.1 and 1.2 before it.
    ///
    /// 1.2 added the OPTIONAL output-projection obligation (`IOutputProjection`, D46), minor on
    /// the same test and by the same construction as 1.1 before it.
    ///
    /// 1.1 added the OPTIONAL cross-sibling invariant obligation (`IInvariantComparators`).
    /// Minor, on D14's only test — a dialect written against 1.0 declines to implement the new
    /// interface, keeps compiling, and keeps conforming, because the obligation is carried by a
    /// separate interface rather than by a member on `IDialect`. Adding a member there would
    /// have stopped every existing dialect compiling, which is a MAJOR change however small the
    /// member.
    let current: SeamVersion = { Major = 1; Minor = 6 }

    let encode (v: SeamVersion) : string = string v.Major + "." + string v.Minor

    let tryParse (s: string) : Result<SeamVersion, string> =
        match s.Split '.' with
        | [| major; minor |] ->
            match System.Int32.TryParse major, System.Int32.TryParse minor with
            | (true, ma), (true, mi) when ma >= 0 && mi >= 0 -> Ok { Major = ma; Minor = mi }
            | _ ->
                Error(
                    "malformed seam version '"
                    + s
                    + "' (expected <major>.<minor>, both non-negative)"
                )
        | _ -> Error("malformed seam version '" + s + "' (expected <major>.<minor>)")

    /// May a host at `host` run a dialect targeting `dialect`?
    ///
    /// Same major, and the dialect's minor no newer than the host's. An OLDER minor is
    /// fine in both directions of reading: the dialect uses fewer obligations than the
    /// host implements, which is exactly what an additive minor means.
    let check (host: SeamVersion) (dialect: SeamVersion) : Result<unit, SeamRefusal> =
        if dialect.Major <> host.Major then
            Error(MajorSkew(dialect, host))
        elif dialect.Minor > host.Minor then
            Error(NewerMinor(dialect, host))
        else
            Ok()

[<RequireQualifiedAccess>]
module SeamRefusal =

    let describe (r: SeamRefusal) : string =
        match r with
        | MajorSkew(d, h) ->
            "dialect targets seam "
            + SeamVersion.encode d
            + "; this host implements "
            + SeamVersion.encode h
            + " — a major difference removes or re-types an obligation, so no compatibility is possible"
        | NewerMinor(d, h) ->
            "dialect targets seam "
            + SeamVersion.encode d
            + "; this host implements "
            + SeamVersion.encode h
            + " — the dialect may rely on obligations this host does not implement"

/// Who a dialect says it is.
///
/// `Id` and `PayloadFormat` are the two strings the manager already carries on every
/// `SpecPayload` (`Dialect` / `Format`), so they are not decoration: a projected payload
/// whose tags disagree with its dialect's identity is unattributable the moment it is
/// stored, and the conformance harness treats the disagreement as a failure rather than
/// a style note.
///
/// `SpecHashAlgorithm` names the MINTING RULE — the byte-level canonicalisation applied
/// to a spec before hashing. It is recorded rather than assumed because the manager never
/// re-derives a hash (it cannot: the payload's canonical form is dialect knowledge), so
/// the algorithm identifier is the only thing that lets a later reader tell two minting
/// rules apart. A dialect that rotates its rule declares a new identifier.
type DialectIdentity =
    { Id: string
      Version: string
      PayloadFormat: string
      SpecHashAlgorithm: string
      TargetsSeam: SeamVersion }

// ============================================================================
//  The minting rule lives in ONE place, and it is not this file.
//
//  `canonical-json-sha256-v1` is a REGISTERED identifier (model-execution wire
//  specification §7.4), and this seam is not its home — the execution mirror is,
//  where the §3 encoder it is defined in terms of already lives and is certified
//  against the specification's own `spec-hash` vectors. A dialect that mints
//  reaches `Fuaran.Modelling.Execution.Minting`; there is no second
//  implementation here to drift from it. See D25.
//
//  This mattered more than it looks. The rule is stated in terms of §3.1's
//  escaping and number layout, and a second implementation built on the substrate's
//  own canonical-JSON discipline agreed with the registered rule on simple
//  documents and diverged on three whole classes of them — control characters
//  (short escapes against `\u00xx`), real numbers (the ECMAScript layout against
//  the .NET round-trip one), and `null`, which the substrate's value model cannot
//  represent at all. Two tiers declaring one identifier and minting three
//  different answers is precisely the failure §4.2 rule 2 makes undetectable
//  downstream: nobody is permitted to check a hash they were handed, so it
//  surfaces as a join that silently misses.
//
//  What survives here is the one piece that is genuinely the SEAM's rather than
//  the wire's: `Seam.mintTotal`, the totalisation that makes `IDialect.Mint`
//  answerable for arbitrary bytes.
// ============================================================================

/// How much a validator finding matters.
///
/// Only two levels, and the boundary is load-bearing rather than editorial: `Blocking`
/// means the projector MUST refuse, `Advisory` means it MUST NOT. A third level would
/// have no answer to "does this project?", which is the only question the seam asks of a
/// finding.
type Severity =
    | Blocking
    | Advisory

[<RequireQualifiedAccess>]
module Severity =

    let encode (s: Severity) : string =
        match s with
        | Blocking -> "blocking"
        | Advisory -> "advisory"

    let tryParse (s: string) : Result<Severity, string> =
        match s with
        | "blocking" -> Ok Blocking
        | "advisory" -> Ok Advisory
        | other -> Error("unknown severity '" + other + "' (expected blocking | advisory)")

/// One thing a validator found.
///
/// `Code` is a stable identifier the dialect owns and never re-purposes — a caller
/// branches on it, and a fixture pins it. `Message` is for a human and may be reworded
/// freely; nothing in the seam compares messages, on purpose.
type Finding =
    { Code: string
      Severity: Severity
      Path: string
      Message: string }

[<RequireQualifiedAccess>]
module Finding =

    /// Does this finding stop a projection?
    let blocks (f: Finding) : bool = f.Severity = Blocking

    /// The canonical comparison order — code, then path. Findings are compared as sorted
    /// sequences so a dialect is not forced into an arbitrary emission order, while its
    /// own emission order still has to be STABLE (checked separately).
    let sortKey (f: Finding) : string * string = f.Code, f.Path

/// One thing an import did not bring across.
///
/// The residue report is the difference between an importer and a parser. A brownfield
/// document written for another tool will contain terms this dialect does not model;
/// dropping them silently produces a spec that looks complete and is not, and the person
/// who finds out is whoever compares the fit to the original months later. So the
/// importer's contract is: model what you can, and NAME the rest.
type Residue =
    { Path: string
      Term: string
      Detail: string }

/// What an import produced: the typed spec, and everything that did not fit in it.
type ImportOutcome<'Spec> = { Spec: 'Spec; Residue: Residue list }

/// Why an import produced nothing at all. Distinct from residue by kind, not by degree:
/// residue is a successful import that left something behind, this is no import.
type ImportFailure =
    /// The document is not well-formed in the declared format.
    | Malformed of detail: string
    /// The document is in a format this dialect does not read.
    | UnsupportedFormat of format: string * supported: string list
    /// The document is well-formed but says something the dialect's tree cannot hold at
    /// all — as opposed to something it can drop and report.
    | Unmappable of path: string * detail: string

[<RequireQualifiedAccess>]
module ImportFailure =

    let describe (f: ImportFailure) : string =
        match f with
        | Malformed detail -> "malformed document: " + detail
        | UnsupportedFormat(format, supported) ->
            "unsupported format '"
            + format
            + "' (this dialect reads "
            + String.concat ", " supported
            + ")"
        | Unmappable(path, detail) -> "unmappable at '" + path + "': " + detail

/// A gate the dialect offers by default, described for a human.
///
/// The request itself is the manager's generic `(name, threshold, direction)` triple —
/// the dialect's own gate vocabulary maps ONTO that triple rather than replacing it, so
/// a host, a policy or an execution backend can reason about gates from any dialect
/// without knowing any of them.
type GateSpec =
    { Request: GateRequest
      Description: string }

/// A parameter bundle a dialect can fold into a spec — priors, calibration results, a
/// hierarchy. Opaque to the seam exactly as a spec payload is opaque to the manager: the
/// seam carries the envelope, the dialect reads the body.
type Pack =
    { Id: string
      Kind: string
      Version: string
      Body: string }

/// Why a pack was not applied.
type PackRefusal =
    /// A kind this dialect does not declare. Refused rather than ignored — a pack that
    /// silently does nothing is indistinguishable from one that worked.
    | UnknownPackKind of kind: string * declared: string list
    | MalformedPack of detail: string
    /// The pack is well-formed and applicable but disagrees with the spec it was applied
    /// to (a prior for a term that is not there, two packs setting one bound).
    | PackConflicts of path: string * detail: string

[<RequireQualifiedAccess>]
module PackRefusal =

    let describe (r: PackRefusal) : string =
        match r with
        | UnknownPackKind(kind, declared) ->
            "unknown pack kind '"
            + kind
            + "' (this dialect declares "
            + String.concat ", " declared
            + ")"
        | MalformedPack detail -> "malformed pack: " + detail
        | PackConflicts(path, detail) -> "pack conflicts at '" + path + "': " + detail

/// The dialect contract: the six obligations, as one interface.
///
/// Generic in `'Spec` — the dialect's own closed spec tree — because that type is the one
/// thing the seam must NOT specify. Everything else crossing this interface is a string,
/// a number, or a closed enumeration declared here, so a dialect couples to the seam and
/// to nothing else.
///
/// The obligations are stated as laws in `Conformance`, and every one of them is checked
/// executably. In particular:
///
///   * `Project` refuses EXACTLY when `Validate` returns a blocking finding — neither
///     more (a valid spec must project) nor less (a blocking-invalid one must not);
///   * `Project` is deterministic to the byte, and `SpecHash` is `Mint` applied to those
///     bytes — nothing else;
///   * `Import` reports residue for everything it did not model, and is deterministic;
///   * an undeclared pack kind is refused.
type IDialect<'Spec when 'Spec: equality> =

    /// Who this dialect is, and which seam it targets.
    abstract Identity: DialectIdentity

    /// The closed term vocabulary of this dialect's spec tree, for introspection and for
    /// the corpus coverage gate. Publishing it is what makes "closed" checkable: a
    /// vocabulary term no fixture exercises, and a fixture exercising a term the dialect
    /// does not publish, are both corpus failures.
    abstract Vocabulary: string list

    /// Obligation 2 — the deterministic verify tier. Total: a validator that throws
    /// cannot be the thing that decides whether something is valid.
    abstract Validate: 'Spec -> Finding list

    /// Obligation 3 — the projector. Renders the typed tree to the opaque payload that
    /// crosses the execution wire, minting the spec hash over its canonical bytes. The
    /// rendered projection IS the interface payload; nothing downstream sees the tree.
    ///
    /// Refuses with the blocking findings rather than a bare error, so a caller can show
    /// the user why without validating again.
    abstract Project: 'Spec -> Result<SpecPayload, Finding list>

    /// The minting rule named by `Identity.SpecHashAlgorithm`: canonical payload bytes to
    /// spec hash. Exposed separately from `Project` so the relationship between them is
    /// checkable — a dialect whose hash is not this function of its bytes has a hash that
    /// means nothing.
    abstract Mint: string -> string

    /// Obligation 4 — the parse-back importer. Brownfield acquisition and the
    /// app-native → manager-governed migration path, which are the same operation.
    abstract Import: string -> Result<ImportOutcome<'Spec>, ImportFailure>

    /// Obligation 5 — the default gate vocabulary, on the generic triple.
    abstract DefaultGates: GateSpec list

    /// Obligation 6 — the pack kinds this dialect declares.
    abstract PackKinds: string list

    /// Apply a pack to a spec. Deterministic, and refuses an undeclared kind.
    abstract ApplyPack: Pack -> 'Spec -> Result<'Spec, PackRefusal>

/// The OPTIONAL seventh obligation, added at seam 1.1: comparators over sibling states.
///
/// It is a SEPARATE interface, and that is the whole of why it could be added at all. A new
/// member on `IDialect` would stop every existing dialect compiling — a major change by D14's
/// only test, however small the member — whereas an interface a dialect may additionally
/// implement leaves every 1.0 dialect conforming, untouched, and honestly described by its own
/// `TargetsSeam`. A host discovers it by type test and gets an empty list where it is absent,
/// so "declines to implement" and "declares no invariants" are the same thing to a caller,
/// which is what makes the obligation optional rather than merely new.
///
/// It is deliberately NOT generic in `'Spec`. A comparator reads projected payloads — the
/// dialect's own renderings, imported back into its own trees on its own side of the seam —
/// so nothing about the manager's call needs the spec type, and a non-generic interface is one
/// a host can type-test without knowing which dialect it holds.
///
/// The comparator answers in the manager's vocabulary (`InvariantFinding`), which is what
/// keeps the manager the host of evaluation: it calls a function over opaque payloads and
/// stamps the result, and acquires no opinion about what an invariant is.
type IInvariantComparators =

    /// The invariants this dialect declares, each with a stable id it owns and never
    /// re-purposes — a declaration recorded against an id is only meaningful while the id
    /// means what it did — and a description a person choosing invariants reads.
    abstract Invariants: InvariantComparator list

/// The OPTIONAL eighth obligation, added at seam 1.2: output projection (D46).
///
/// What a model SAYS is read off its fitted artifact by the dialect, because only the dialect
/// knows what the artifact holds — the execution backend fits and knows nothing of the domain,
/// and the manager never interprets a quantity. So the dialect declares a QUANTITY CATALOGUE
/// (which quantities it reports, in which unit, and which expectation kinds apply to each) and
/// computes the OUTPUT SNAPSHOT from an artifact. The manager then evaluates criteria against
/// the snapshot itself, as a pure function; the dialect never sees a criterion.
///
/// Optional, and carried by a separate interface, on the pattern the seventh set (D28, D14's
/// only test): a dialect written against 1.0 or 1.1 does not implement it, keeps compiling and
/// keeps conforming. A host type-tests for it and gets an empty catalogue where it is absent,
/// and a criteria set naming any quantity is then refused at registration rather than
/// registered and left to read as a column of `Unevaluated`.
///
/// Like the seventh, it is not generic in `'Spec`: the snapshot is computed from the artifact,
/// not from the spec tree, so a host can hold it without knowing which dialect it has.
type IOutputProjection =

    /// The quantities this dialect reports. Names distinct, each described, and a quantity
    /// admitting `Shape` declares the shape labels it can report.
    abstract Quantities: QuantityDeclaration list

    /// Read a fitted artifact's output snapshot. Deterministic in the artifact's bytes; every
    /// quantity it reports is in the catalogue, in the catalogue's unit. A refusal says why the
    /// artifact could not be read.
    abstract Snapshot: artifact: string -> Result<OutputSnapshot, string>

/// The OPTIONAL ninth obligation, added at seam 1.3: model description (D47).
///
/// A spec state's body is opaque to the manager, so what the body DEPENDS on — the version of
/// its format, the evaluator that reads it, the named functions it holds outside itself, the host
/// functions it calls, the sources it reads and the small tables it cannot do without — can only
/// be stated by the dialect that wrote it. The manager writes the model specification document
/// around that statement: the manifest, the provenance and the criteria from the decision record,
/// and the checks it can make without reading the body.
///
/// Optional, and carried by a separate interface, on the pattern the seventh set (D28, D14's only
/// test): a dialect written against an earlier minor does not implement it and keeps conforming.
/// A host type-tests for it and gets the empty description where it is absent, so a declining
/// dialect's document carries its dialect-owned members empty — omitted on the wire, never a
/// different shape. Not generic in `'Spec`: it reads the projected payload, as the seventh does.
type IModelDescription =

    /// Describe a projected payload. Deterministic in the payload's bytes. A refusal says why
    /// the body could not be read, rather than answering with an empty description that would
    /// read as a body needing nothing.
    abstract Describe: payload: SpecPayload -> Result<ModelDescription, string>

/// The OPTIONAL tenth obligation, added at seam 1.4: the remedy catalogue (D51).
///
/// In model space a failing branch does not prove its subtree fails — adding a control can repair
/// a wrong sign — so a branch a hard criterion killed stays reachable, but only through a move a
/// remedy names as expected to repair that criterion. Which moves repair which failures is model
/// knowledge, so the dialect declares it: each remedy maps failure patterns (an expectation kind on
/// one of its output quantities) to typed moves (a move id it owns, made as a fork or a
/// cherry-pick). The manager checks a re-entry against the catalogue and admits the named move and
/// nothing else; it never decides what a move does to a payload.
///
/// Optional, and carried by a separate interface, on the pattern the seventh set (D28, D14's only
/// test): a dialect written against an earlier minor does not implement it, keeps compiling and
/// keeps conforming. A host type-tests for it and gets an empty catalogue where it is absent, and a
/// criterion-killed branch is then reached by no remedy — it stays killed, which is what it was
/// before the catalogue existed. Not generic in `'Spec`: the patterns name quantities, not trees.
type IRemedyCatalogue =

    /// The remedies this dialect declares: ids distinct, each described, each repairing at least
    /// one pattern on a quantity its output catalogue declares, with an expectation kind the
    /// quantity admits, and each naming at least one move, move ids distinct within the remedy.
    abstract Remedies: RemedyDeclaration list

/// One routine a dialect declares (D53): its identity, the quantities it produces, and a line a
/// person choosing routines reads. The definition hash is the dialect's statement of what the
/// bound implementation computes, as a content address; the record registers the same
/// identity, and a run through the binding is refused where the two disagree.
type RoutineDeclaration =
    { Routine: RoutineRef
      Description: string
      Outputs: RoutineOutput list }

/// The OPTIONAL eleventh obligation, added at seam 1.5: the routine catalogue (D53). It refines
/// the eighth: a quantity read off an artifact is computed by a named, versioned routine, and the
/// snapshot says which.
///
/// The dialect declares its routines and binds each to an implementation. Executing a routine runs
/// through the binding; the manager checks the identity against the record before the run and
/// stamps every quantity the run reports with it after. A routine's body stays opaque, as a spec
/// payload is: the manager stores and checks identities, contracts and validation records, never
/// the computation.
///
/// A new version may name its predecessor and carry the edit that produced it as an opaque payload
/// only the dialect can apply. `ApplyDerivation` applies it and answers the definition hash it
/// yields; the manager refuses a derivation whose answer is not the new version's hash.
///
/// Optional, and carried by a separate interface, on the pattern the seventh set (D28, D14's only
/// test): changing the eighth obligation's members would stop every dialect that implements it
/// compiling, which is major. A dialect that does not implement this one declares no routine, and
/// its snapshots carry no routine reference, which is what they carried before. Not generic in
/// `'Spec`: a routine reads the artifact, as the snapshot does.
type IRoutineCatalogue =

    /// The routines this dialect declares: identities distinct by (id, version), each described,
    /// each producing at least one quantity its output catalogue declares, in that quantity's unit.
    abstract Routines: RoutineDeclaration list

    /// Run one declared routine over a fitted artifact, through its binding. Deterministic in the
    /// artifact's bytes; every quantity it reports is one of the routine's declared outputs. A
    /// refusal says why the routine could not compute.
    abstract Run: routine: RoutineRef -> artifact: string -> Result<OutputSnapshot, string>

    /// Apply a derivation payload to a declared predecessor and answer the definition hash the
    /// result has. A refusal says why the payload could not be applied.
    abstract ApplyDerivation: predecessor: RoutineRef -> payload: string -> Result<string, string>

/// The OPTIONAL twelfth obligation, added at seam 1.6: the readable body (D54).
///
/// A document's readable view is the manager's projection — the manifest, the sources, the
/// routines, the criteria and the provenance — but its body is opaque to the manager, so only the
/// dialect that wrote it can show what it says. The dialect renders it as titled sections of lines,
/// stating what the body says and judging nothing.
///
/// Optional, and carried by a separate interface, on the pattern the seventh set (D28, D14's only
/// test): a dialect written against an earlier minor does not implement it and keeps conforming,
/// and a view of its bodies shows them as written. Not generic in `'Spec`: it reads the projected
/// payload, as `IModelDescription` does.
type IReadableBody =

    /// Render a projected payload as titled sections of lines. Deterministic in the payload's
    /// bytes. A refusal says why the body could not be read.
    abstract Render: payload: SpecPayload -> Result<ViewSection list, string>

/// Seam-level operations over any dialect.
[<RequireQualifiedAccess>]
module Seam =

    /// The minting rule a dialect uses unless it has a reason not to — the registered
    /// `canonical-json-sha256-v1`, taken from the execution mirror rather than
    /// reimplemented here (D25). Re-exported under this name so a dialect author reads one
    /// identifier in one place and cannot pick up a second rule by accident.
    let mintingAlgorithmId = Fuaran.Modelling.Execution.Minting.algorithmId

    /// The total form the seam's `Mint` obligation takes.
    ///
    /// A rendering outside the rule's domain is hashed AS GIVEN, under a distinct
    /// `raw:`-prefixed content address so the two cases can never be confused for one
    /// another. This never arises from a dialect's own projector — a projector emits
    /// renderings it can mint — and exists so that `Mint` is total, which is what lets a
    /// conformance harness probe it with arbitrary bytes.
    ///
    /// The totalisation is the SEAM's, which is why it is here and not in the mirror: the
    /// wire specification has no notion of a hash over unmintable bytes, and inventing one
    /// there would put a shape on the wire that no document may carry.
    let mintTotal (rendered: string) : string =
        match Fuaran.Modelling.Execution.Minting.mint rendered with
        | Ok hash -> hash
        | Error _ -> "raw:" + Fuaran.Modelling.Execution.Digest.sha256Hex rendered

    /// Is this dialect usable by a host implementing `host`? The skew check, as data.
    let checkVersion (host: SeamVersion) (d: IDialect<'Spec>) : Result<unit, SeamRefusal> =
        SeamVersion.check host d.Identity.TargetsSeam

    /// Is this dialect usable by THIS build?
    let check (d: IDialect<'Spec>) : Result<unit, SeamRefusal> = checkVersion SeamVersion.current d

    /// The blocking findings for a spec, in canonical order.
    let blockingFindings (d: IDialect<'Spec>) (spec: 'Spec) : Finding list =
        d.Validate spec |> List.filter Finding.blocks |> List.sortBy Finding.sortKey

    /// Project a spec, refusing first on seam skew.
    ///
    /// The order matters: a dialect this host cannot run must not be asked to produce a
    /// payload that would then be stored under a contract nobody implements.
    let project (d: IDialect<'Spec>) (spec: 'Spec) : Result<SpecPayload, Choice<SeamRefusal, Finding list>> =
        match check d with
        | Error skew -> Error(Choice1Of2 skew)
        | Ok() -> d.Project spec |> Result.mapError Choice2Of2

    /// The gate requests a submission would carry if it took the dialect's defaults.
    let defaultGateRequests (d: IDialect<'Spec>) : GateRequest list =
        d.DefaultGates |> List.map (fun g -> g.Request)

    // ---- the optional invariant obligation -----------------------------------

    /// The invariant comparators a dialect declares — empty when it declares none, and equally
    /// empty when it does not implement the obligation at all.
    ///
    /// Those two cases are deliberately indistinguishable to a caller. An optional obligation
    /// that a host could tell had been DECLINED would invite the host to treat declining as a
    /// defect, and then it is not optional; a dialect with nothing to say across siblings and
    /// one that predates the question are in the same position, and it is a correct one.
    let invariants (d: IDialect<'Spec>) : InvariantComparator list =
        match box d with
        | :? IInvariantComparators as c -> c.Invariants
        | _ -> []

    /// The invariant ids a dialect declares — the vocabulary `Forest.declareDivergence` gates
    /// a declaration against.
    let invariantIds (d: IDialect<'Spec>) : string list =
        invariants d |> List.map (fun c -> c.Id)

    /// Run a dialect's invariants over a projection, refusing first on seam skew.
    ///
    /// Same ordering argument as `project`: a dialect this host cannot run must not be asked a
    /// question whose answer would then be acted on — here, a finding downgraded (or not) by
    /// declarations recorded under a contract nobody implements.
    let compare (d: IDialect<'Spec>) (projected: ProjectedState list) : Result<InvariantFinding list, SeamRefusal> =
        match check d with
        | Error skew -> Error skew
        | Ok() -> Ok(Forest.evaluate (invariants d) projected)

    // ---- the optional output-projection obligation (D46) ---------------------

    /// The quantity catalogue a dialect declares — empty when it declares none, and equally
    /// empty when it does not implement the obligation at all, for the reason `invariants`
    /// does not tell the two apart.
    let quantities (d: IDialect<'Spec>) : QuantityDeclaration list =
        match box d with
        | :? IOutputProjection as p -> p.Quantities
        | _ -> []

    /// Read an artifact's output snapshot through the dialect, refusing first on seam skew and
    /// then where the dialect does not project outputs at all.
    let snapshot (d: IDialect<'Spec>) (artifact: string) : Result<OutputSnapshot, string> =
        match check d with
        | Error skew -> Error(SeamRefusal.describe skew)
        | Ok() ->
            match box d with
            | :? IOutputProjection as p -> p.Snapshot artifact
            | _ -> Error("dialect '" + d.Identity.Id + "' does not project outputs (seam 1.2, optional)")

    /// What the dialect's catalogue says is wrong with a criteria set — the check a host runs
    /// before registering the set against a run that uses this dialect.
    let checkCriteria (d: IDialect<'Spec>) (criteria: Criterion list) : CriterionRefusal list =
        Criteria.checkAgainst (quantities d) criteria

    // ---- the optional model-description obligation (D47) -----------------------

    /// What a dialect says a payload needs, refusing first on seam skew. The empty description
    /// where the dialect does not implement the obligation, for the reason `invariants` does not
    /// tell declining from declaring nothing.
    let describe (d: IDialect<'Spec>) (payload: SpecPayload) : Result<ModelDescription, string> =
        match check d with
        | Error skew -> Error(SeamRefusal.describe skew)
        | Ok() ->
            match box d with
            | :? IModelDescription as m -> m.Describe payload
            | _ -> Ok ModelDescription.empty

    // ---- the optional remedy-catalogue obligation (D51) ------------------------

    /// The remedies a dialect declares — empty when it declares none, and equally empty when it
    /// does not implement the obligation, for the reason `invariants` does not tell the two apart.
    let remedies (d: IDialect<'Spec>) : RemedyDeclaration list =
        match box d with
        | :? IRemedyCatalogue as c -> c.Remedies
        | _ -> []

    /// The remedies a dialect expects to repair this criterion's failure, refusing first on seam
    /// skew, as every read through a dialect does.
    let remediesFor (d: IDialect<'Spec>) (c: Criterion) : Result<RemedyDeclaration list, SeamRefusal> =
        match check d with
        | Error skew -> Error skew
        | Ok() -> Ok(Remedies.forCriterion (remedies d) c)

    // ---- the optional routine-catalogue obligation (D53) -----------------------

    /// The routines a dialect declares — empty when it declares none, and equally empty when it
    /// does not implement the obligation, for the reason `invariants` does not tell the two apart.
    let routines (d: IDialect<'Spec>) : RoutineDeclaration list =
        match box d with
        | :? IRoutineCatalogue as c -> c.Routines
        | _ -> []

    let private sameRoutine (r: RoutineRef) (x: RoutineDeclaration) =
        x.Routine.Id = r.Id && x.Routine.Version = r.Version

    /// The binding a dialect has for a routine, checked against the identity cited: `NotBound`
    /// where the dialect declares no such id and version, `BindingHashMismatch` where it declares
    /// them with another definition hash.
    let binding (d: IDialect<'Spec>) (r: RoutineRef) : Result<RoutineDeclaration, RoutineRefusal> =
        match routines d |> List.tryFind (sameRoutine r) with
        | None -> Error(NotBound(r.Id, r.Version))
        | Some x when x.Routine.DefinitionHash <> r.DefinitionHash ->
            Error(BindingHashMismatch(r.Id, r.Version, x.Routine.DefinitionHash, r.DefinitionHash))
        | Some x -> Ok x

    /// Run one routine over an artifact through the dialect's binding, refusing first on seam
    /// skew, then where the record and the binding disagree about the routine, and stamping every
    /// quantity the run reports with the routine's identity.
    ///
    /// The checks, in order: the record registers the routine with the hash cited
    /// (`UnknownRoutine`, `RoutineHashMismatch`); the routine is not retired; the dialect binds it
    /// with the same hash (`NotBound`, `BindingHashMismatch`); the run computes (`RoutineFailed`);
    /// and every quantity reported is one the registration declares (`QuantityNotProduced`). The
    /// routine's validation status is not checked here: an unvalidated routine's quantities are
    /// shown and marked, and which criteria they may feed is decided where criteria are judged.
    let runRoutine
        (d: IDialect<'Spec>)
        (e: Exploration)
        (r: RoutineRef)
        (artifact: string)
        : Result<OutputSnapshot, RoutineRefusal> =
        match check d with
        | Error skew -> Error(RoutineFailed(r.Id, r.Version, SeamRefusal.describe skew))
        | Ok() ->
            match Routines.resolve r e.Routines with
            | Error refusal -> Error refusal
            | Ok entry when Routines.statusOf entry = RoutineRetired -> Error(RoutineIsRetired(r.Id, r.Version))
            | Ok entry ->
                match binding d r, box d with
                | Error refusal, _ -> Error refusal
                | Ok _, (:? IRoutineCatalogue as c) ->
                    match c.Run r artifact with
                    | Error reason -> Error(RoutineFailed(r.Id, r.Version, reason))
                    | Ok snapshot ->
                        let produced = entry.Registration.Outputs |> List.map (fun o -> o.Quantity)

                        match
                            snapshot.Quantities
                            |> List.tryFind (fun q -> not (List.contains q.Name produced))
                        with
                        | Some q -> Error(QuantityNotProduced(q.Name, r.Id, r.Version))
                        | None ->
                            Ok { Quantities = snapshot.Quantities |> List.map (fun q -> { q with Routine = Some r }) }
                | Ok _, _ -> Error(NotBound(r.Id, r.Version))

    /// The snapshot a fitted artifact yields under a set of routines: the dialect's own snapshot
    /// with every quantity a routine reports appended, each stamped with its routine. The first
    /// refusal ends the read.
    let snapshotThrough
        (d: IDialect<'Spec>)
        (e: Exploration)
        (rs: RoutineRef list)
        (artifact: string)
        : Result<OutputSnapshot, Choice<string, RoutineRefusal>> =
        match snapshot d artifact with
        | Error reason -> Error(Choice1Of2 reason)
        | Ok own ->
            let folded =
                (Ok own, rs)
                ||> List.fold (fun acc r ->
                    match acc with
                    | Error _ -> acc
                    | Ok so ->
                        runRoutine d e r artifact
                        |> Result.map (fun s -> { Quantities = so.Quantities @ s.Quantities }))

            folded |> Result.mapError Choice2Of2

    /// Build the op registering one declared routine, refusing first on seam skew and on an
    /// identity the dialect does not bind. With a derivation, the dialect applies the payload to
    /// the predecessor and must answer the new version's definition hash: a derivation that does
    /// not reproduce the version it explains is refused by name (`DerivationDisagrees`). The fold
    /// then checks the predecessor is registered and is the same routine.
    ///
    /// What takes the dialect to answer is checked here, and the record's own rules are not: the
    /// op is built for a definition hash that is not a content address, and `Session.submit`
    /// refuses it as `MalformedRoutine` (D70). A dialect that passes the conformance pack
    /// declares no such hash (`DIALECT-ROUTINE-UNADDRESSED`, D72).
    let registerRoutine
        (d: IDialect<'Spec>)
        (r: RoutineRef)
        (derivation: RoutineDerivation option)
        (reason: string)
        (registeredBy: string)
        (registeredAt: string)
        : Result<ExplorationOp, RoutineRefusal> =
        match check d with
        | Error skew -> Error(RoutineFailed(r.Id, r.Version, SeamRefusal.describe skew))
        | Ok() ->
            match binding d r with
            | Error refusal -> Error refusal
            | Ok declared ->
                let derived =
                    match derivation, box d with
                    | None, _ -> Ok()
                    | Some v, (:? IRoutineCatalogue as c) ->
                        match c.ApplyDerivation v.Predecessor v.Payload with
                        | Error why -> Error(RoutineFailed(r.Id, r.Version, why))
                        | Ok hash when hash <> r.DefinitionHash ->
                            Error(DerivationDisagrees(r.Id, r.Version, hash, r.DefinitionHash))
                        | Ok _ -> Ok()
                    | Some _, _ -> Error(NotBound(r.Id, r.Version))

                derived
                |> Result.map (fun () ->
                    RegisterRoutine
                        { Registration =
                            { Routine = r
                              Dialects = [ d.Identity.Id ]
                              Outputs = declared.Outputs
                              Derivation = derivation
                              Reason = reason
                              RegisteredBy = registeredBy
                              RegisteredAt = registeredAt } })

    /// The dialect's identity, as the document's manifest records it.
    let stamp (d: IDialect<'Spec>) : DialectStamp =
        { DialectId = d.Identity.Id
          DialectVersion = d.Identity.Version
          PayloadFormat = d.Identity.PayloadFormat
          SpecHashAlgorithm = d.Identity.SpecHashAlgorithm }

    /// Write the model specification document for one state through a dialect: the dialect
    /// describes the state's payload, and the manager writes and checks the document
    /// (`SpecificationDocument.write`).
    ///
    /// A payload this dialect did not write is never handed to it: the write is made with the
    /// empty description, and refuses on the manifest naming what disagrees.
    let document
        (d: IDialect<'Spec>)
        (e: Exploration)
        (explorationId: string)
        (state: StateId)
        (fit: CompositeKey option)
        (createdBy: string)
        (createdAt: string)
        : Result<SpecificationDocument, DocumentRefusal list> =
        let request description =
            { DescribedState = state
              Exploration = explorationId
              Fit = fit
              Stamp = stamp d
              Description = description
              CreatedBy = createdBy
              CreatedAt = createdAt }

        match Map.tryFind state e.States with
        | None -> Error [ StateNotRecorded state ]
        | Some s when
            s.Payload.Dialect <> d.Identity.Id
            || s.Payload.Format <> d.Identity.PayloadFormat
            ->
            SpecificationDocument.write e (request ModelDescription.empty)
        | Some s ->
            match describe d s.Payload with
            | Error reason -> Error [ DescriptionUnavailable reason ]
            | Ok description -> SpecificationDocument.write e (request description)

    // ---- the recreate check and the readable view (D54) ------------------------

    /// The payload a document carries, as the dialect that wrote it projected it.
    let private payloadOf (doc: SpecificationDocument) : SpecPayload =
        { Dialect = doc.Manifest.Dialect
          Format = doc.Manifest.Format
          Body = doc.Body
          SpecHash = doc.Manifest.SpecHash }

    /// A dialect as the recreate check asks it (`Recreate.check`): its identity and seam, its
    /// minting rule, its routine bindings, and how it reads a body written under a stated format
    /// version.
    ///
    /// A body is read through the dialect's own importer and projector, which is the migration
    /// path the importer already is (obligation 4): imported with no residue and projected again,
    /// it is read AS WRITTEN where the dialect describes the projection in the stated format
    /// version, and BY MIGRATION, as the projection, where it describes another. A body that does
    /// not import, imports with residue or does not project cannot be read.
    let recreating (d: IDialect<'Spec>) : DialectBinding =
        let ident = d.Identity

        let read (stated: string option) (body: string) : FormatReading =
            match d.Import body with
            | Error f -> CannotRead(ImportFailure.describe f)
            | Ok o when not (List.isEmpty o.Residue) ->
                CannotRead(
                    "the body imports with residue at "
                    + (o.Residue |> List.map (fun r -> r.Path) |> String.concat ", ")
                )
            | Ok o ->
                match d.Project o.Spec with
                | Error findings ->
                    CannotRead(
                        "the body does not project: "
                        + (findings |> List.map (fun f -> f.Code) |> String.concat ", ")
                    )
                | Ok projected ->
                    let current =
                        match describe d projected with
                        | Ok m -> m.FormatVersion
                        | Error _ -> None

                    if current = stated then
                        ReadsAsWritten
                    else
                        ReadsByMigration(projected.Body, current)

        let applyDerivation (predecessor: RoutineRef) (payload: string) =
            match box d with
            | :? IRoutineCatalogue as c -> c.ApplyDerivation predecessor payload
            | _ -> Error("dialect '" + ident.Id + "' declares no routines (seam 1.5, optional)")

        { BindingId = ident.Id
          BindingVersion = ident.Version
          BindingFormat = ident.PayloadFormat
          SeamTargeted = SeamVersion.encode ident.TargetsSeam
          SeamHosted = SeamVersion.encode SeamVersion.current
          SeamCompatible = Result.isOk (check d)
          Read = read
          Mint = d.Mint
          RoutineDefinition =
            fun id version ->
                routines d
                |> List.tryFind (fun x -> x.Routine.Id = id && x.Routine.Version = version)
                |> Option.map (fun x -> x.Routine.DefinitionHash)
          ApplyDerivation = applyDerivation }

    /// The body of a payload as a view shows it: the dialect's rendering, refusing first on a
    /// payload this dialect did not write and on seam skew; as written where the dialect declines
    /// the obligation or cannot read the body, with the reason.
    let renderBody (d: IDialect<'Spec>) (payload: SpecPayload) : BodyView =
        if payload.Dialect <> d.Identity.Id || payload.Format <> d.Identity.PayloadFormat then
            BodyAsWritten("the body is not in dialect '" + d.Identity.Id + "''s format")
        else
            match check d with
            | Error skew -> BodyAsWritten(SeamRefusal.describe skew)
            | Ok() ->
                match box d with
                | :? IReadableBody as r ->
                    match r.Render payload with
                    | Ok sections -> BodyRendered sections
                    | Error reason -> BodyAsWritten reason
                | _ ->
                    BodyAsWritten(
                        "dialect '"
                        + d.Identity.Id
                        + "' renders no view of its bodies (seam 1.6, optional)"
                    )

    /// A document's readable view, its body rendered through this dialect.
    let view (d: IDialect<'Spec>) (doc: SpecificationDocument) : ReadableView =
        ReadableView.project (renderBody d (payloadOf doc)) doc
