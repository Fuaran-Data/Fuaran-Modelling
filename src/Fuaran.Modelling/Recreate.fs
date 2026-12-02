// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open Fuaran.Core

// ============================================================================
//  The recreate check (D54).
//
//  A model specification document (D47) states what a model is and what it
//  needs. This check answers the question a person handed one asks first: will
//  it rebuild HERE, with the same hash? The answer is `Recreatable`, a recorded
//  format migration, or `NotRecreatable` with every piece that is missing or
//  different, each named with the two values that disagreed. It never says
//  "partly".
//
//  The check is pure over ports the caller supplies — the dialects it holds,
//  its evaluators, its host-function registry, how it resolves a source by
//  role, and the routine derivations it can replay — so a host brings its own
//  environment, and an in-memory host stands in for one in a test or a corpus.
//
//  It is the one place this library recomputes a hash. That is allowed because
//  the party running it is the minter's successor, re-deriving what it is about
//  to depend on, not an executor checking a hash it was handed; and the body is
//  still read only through the dialect's own `Mint` and importer.
// ============================================================================

/// What the recreate check found missing or different, one case per piece. Each names the piece
/// and the two values that disagreed; where the host holds nothing, the held value is absent.
type RecreateFinding =
    /// The document's shape is a version this reader does not read.
    | DocumentVersionUnsupported of stated: string * supported: string
    /// No dialect is held under the document's dialect id.
    | DialectMissing of dialect: string * version: string
    /// The dialect held targets a seam this host does not implement, so it is not asked.
    | SeamSkew of dialect: string * targets: string * host: string
    /// The dialect cannot read the body in the format and format version the document states.
    | FormatUnreadable of format: string * formatVersion: string option * reason: string
    /// An evaluator the body needs is not held in the range the document states.
    | EvaluatorOutOfRange of package: string * range: string * held: string option
    /// A host function the body calls is not registered on this host.
    | HostFunctionAbsent of name: string * version: string
    /// A host function is registered with a different signature, exactness or vector set.
    | HostFunctionDiffers of name: string * version: string * field: string * stated: string * held: string
    /// No source resolves under a role the body reads.
    | SourceAbsent of role: string
    /// The source resolved under a role has a different schema.
    | SourceSchemaDiffers of role: string * stated: string * held: string
    /// The source resolved under a role is a different vintage or address.
    | SourceVintageDiffers of role: string * stated: string * held: string
    /// An included reference table no longer has the content address the document states.
    | ReferenceTableCorrupt of table: string * stated: string * computed: string
    /// The dialect held binds a routine under another definition hash, or binds none.
    | RoutineDefinitionDiffers of id: string * version: string * stated: string * held: string option
    /// Replaying a routine's derivation chain does not reach the hash the document registers.
    | DerivationBroken of id: string * version: string * reached: string * registered: string
    /// The dialect's `Mint` over the body is not the document's spec hash.
    | SpecHashMismatch of stated: string * reminted: string

/// A body written in an older format version, re-read and re-minted under the dialect's current
/// one: both formats, both hashes and the body as it now reads. A new spec hash, never a match.
type FormatMigration =
    { FromFormatVersion: string option
      ToFormatVersion: string option
      FromHash: string
      ToHash: string
      Body: string }

/// The answer: the document rebuilds here with the same hash, rebuilds only as a recorded format
/// migration, or does not, with every finding in the check's order.
type RecreateResult =
    | Recreatable
    | Migrated of FormatMigration
    | NotRecreatable of RecreateFinding list

/// How a dialect reads a body written under a stated format version.
type FormatReading =
    /// The body is in the format version the dialect writes, and is read as it stands.
    | ReadsAsWritten
    /// The body is in an older format version; this is it re-rendered under the current one.
    | ReadsByMigration of body: string * formatVersion: string option
    /// The dialect cannot read the body.
    | CannotRead of reason: string

/// What the check needs of one dialect a host holds — the dialect seam's answers as a port, so
/// this library asks them without knowing any dialect. `Seam.recreating` binds one.
type DialectBinding =
    {
        BindingId: string
        BindingVersion: string
        BindingFormat: string
        /// The seam version the dialect targets, and the one this host implements.
        SeamTargeted: string
        SeamHosted: string
        /// Whether a host implementing `SeamHosted` may run a dialect targeting `SeamTargeted`.
        SeamCompatible: bool
        /// Read a body written under a stated format version.
        Read: string option -> string -> FormatReading
        /// The dialect's minting rule.
        Mint: string -> string
        /// The definition hash the dialect binds under a routine id and version, if any.
        RoutineDefinition: string -> string -> string option
        /// Apply a derivation payload to a predecessor, answering the hash it yields.
        ApplyDerivation: RoutineRef -> string -> Result<string, string>
    }

/// Where a host stands against an evaluator requirement. The range is opaque to this library, so
/// the host answers it.
type EvaluatorStanding =
    | Satisfied
    | Unsatisfied of held: string option

/// The ports the check runs over: a caller supplies its own host.
type RecreateHost =
    {
        DialectOf: string -> DialectBinding option
        EvaluatorOf: EvaluatorRequirement -> EvaluatorStanding
        /// The host-function registry: what is registered under a name and version.
        HostFunctionOf: HostReference -> HostRequirement option
        /// Source resolution: what this host reads under a role.
        SourceOf: string -> SourceDeclaration option
        /// The derivation chain a host can replay to reach a routine version, oldest first;
        /// empty where it has none.
        DerivationsOf: RoutineRef -> RoutineDerivation list
    }

/// An evaluator a host holds: its version, and the ranges it satisfies, stated by the host.
type HeldEvaluator =
    { Evaluator: string
      HeldVersion: string
      Satisfies: string list }

/// An in-memory host: the reference implementation of every port, and the shape a corpus
/// vector states its host in. Dialects are held by name, resolved to bindings by the caller.
type InMemoryHost =
    { HeldDialects: string list
      HeldEvaluators: HeldEvaluator list
      HeldHostFunctions: HostRequirement list
      HeldSources: SourceDeclaration list
      HeldDerivations: (RoutineRef * RoutineDerivation list) list }

/// What a document claims about where it can be rebuilt, derived from its declarations.
type Portability =
    | Portable
    | RequiresHostFunctions of names: string list

[<RequireQualifiedAccess>]
module RecreateFinding =

    /// The stable code of a finding, which the corpus pins.
    let code (f: RecreateFinding) : string =
        match f with
        | DocumentVersionUnsupported _ -> "documentVersionUnsupported"
        | DialectMissing _ -> "dialectMissing"
        | SeamSkew _ -> "seamSkew"
        | FormatUnreadable _ -> "formatUnreadable"
        | EvaluatorOutOfRange _ -> "evaluatorOutOfRange"
        | HostFunctionAbsent _ -> "hostFunctionAbsent"
        | HostFunctionDiffers _ -> "hostFunctionDiffers"
        | SourceAbsent _ -> "sourceAbsent"
        | SourceSchemaDiffers _ -> "sourceSchemaDiffers"
        | SourceVintageDiffers _ -> "sourceVintageDiffers"
        | ReferenceTableCorrupt _ -> "referenceTableCorrupt"
        | RoutineDefinitionDiffers _ -> "routineDefinitionDiffers"
        | DerivationBroken _ -> "derivationBroken"
        | SpecHashMismatch _ -> "specHashMismatch"

    /// Every code, in the check's order.
    let codes =
        [ "documentVersionUnsupported"
          "dialectMissing"
          "seamSkew"
          "formatUnreadable"
          "evaluatorOutOfRange"
          "hostFunctionAbsent"
          "hostFunctionDiffers"
          "sourceAbsent"
          "sourceSchemaDiffers"
          "sourceVintageDiffers"
          "referenceTableCorrupt"
          "routineDefinitionDiffers"
          "derivationBroken"
          "specHashMismatch" ]

    let private orNone (v: string option) = defaultArg v "none"

    let describe (f: RecreateFinding) : string =
        match f with
        | DocumentVersionUnsupported(stated, supported) ->
            "the document is version " + stated + "; this reader reads " + supported
        | DialectMissing(dialect, version) ->
            "no dialect '" + dialect + "' is held (the document names " + version + ")"
        | SeamSkew(dialect, targets, host) ->
            "dialect '"
            + dialect
            + "' targets seam "
            + targets
            + "; this host implements "
            + host
        | FormatUnreadable(format, version, reason) ->
            "the body in '"
            + format
            + "' version "
            + orNone version
            + " cannot be read: "
            + reason
        | EvaluatorOutOfRange(package, range, held) ->
            "evaluator '"
            + package
            + "' is needed in "
            + range
            + "; this host holds "
            + orNone held
        | HostFunctionAbsent(name, version) -> "host function '" + name + "' " + version + " is not registered"
        | HostFunctionDiffers(name, version, field, stated, held) ->
            "host function '"
            + name
            + "' "
            + version
            + " is registered with "
            + field
            + " '"
            + held
            + "', the document states '"
            + stated
            + "'"
        | SourceAbsent role -> "no source resolves under role '" + role + "'"
        | SourceSchemaDiffers(role, stated, held) ->
            "source '" + role + "' has schema " + held + ", the document states " + stated
        | SourceVintageDiffers(role, stated, held) ->
            "source '" + role + "' resolves to " + held + ", the document states " + stated
        | ReferenceTableCorrupt(table, stated, computed) ->
            "reference table '"
            + table
            + "' addresses to "
            + computed
            + ", the document states "
            + stated
        | RoutineDefinitionDiffers(id, version, stated, held) ->
            "routine '"
            + id
            + "@"
            + version
            + "' is bound with definition hash "
            + orNone held
            + ", the document states "
            + stated
        | DerivationBroken(id, version, reached, registered) ->
            "routine '"
            + id
            + "@"
            + version
            + "' derives to "
            + reached
            + ", the document registers "
            + registered
        | SpecHashMismatch(stated, reminted) -> "the body mints to " + reminted + ", the document states " + stated

    /// A finding as data. The reason a format could not be read is the dialect's text for a
    /// person, and is not encoded, as a validator finding's message is not pinned.
    let encode (f: RecreateFinding) : JVal =
        let typed fields = Canonical.typed (code f) fields

        match f with
        | DocumentVersionUnsupported(stated, supported) -> typed [ "stated", JStr stated; "supported", JStr supported ]
        | DialectMissing(dialect, version) -> typed [ "dialect", JStr dialect; "version", JStr version ]
        | SeamSkew(dialect, targets, host) ->
            typed [ "dialect", JStr dialect; "targets", JStr targets; "host", JStr host ]
        | FormatUnreadable(format, version, _) ->
            typed ([ "format", JStr format ] @ Wire.optKey "formatVersion" version)
        | EvaluatorOutOfRange(package, range, held) ->
            typed ([ "package", JStr package; "range", JStr range ] @ Wire.optKey "held" held)
        | HostFunctionAbsent(name, version) -> typed [ "name", JStr name; "version", JStr version ]
        | HostFunctionDiffers(name, version, field, stated, held) ->
            typed
                [ "name", JStr name
                  "version", JStr version
                  "field", JStr field
                  "stated", JStr stated
                  "held", JStr held ]
        | SourceAbsent role -> typed [ "role", JStr role ]
        | SourceSchemaDiffers(role, stated, held)
        | SourceVintageDiffers(role, stated, held) ->
            typed [ "role", JStr role; "stated", JStr stated; "held", JStr held ]
        | ReferenceTableCorrupt(table, stated, computed) ->
            typed [ "table", JStr table; "stated", JStr stated; "computed", JStr computed ]
        | RoutineDefinitionDiffers(id, version, stated, held) ->
            typed (
                [ "id", JStr id; "version", JStr version; "stated", JStr stated ]
                @ Wire.optKey "held" held
            )
        | DerivationBroken(id, version, reached, registered) ->
            typed
                [ "id", JStr id
                  "version", JStr version
                  "reached", JStr reached
                  "registered", JStr registered ]
        | SpecHashMismatch(stated, reminted) -> typed [ "stated", JStr stated; "reminted", JStr reminted ]

[<RequireQualifiedAccess>]
module RecreateResult =

    /// The result's own code: `recreatable`, `migrated`, or each finding's code in order.
    let codes (r: RecreateResult) : string list =
        match r with
        | Recreatable -> [ "recreatable" ]
        | Migrated _ -> [ "migrated" ]
        | NotRecreatable findings -> findings |> List.map RecreateFinding.code

    let encode (r: RecreateResult) : JVal =
        match r with
        | Recreatable -> Canonical.typed "recreatable" []
        | Migrated m ->
            Canonical.typed
                "migrated"
                (Wire.optKey "fromFormatVersion" m.FromFormatVersion
                 @ Wire.optKey "toFormatVersion" m.ToFormatVersion
                 @ [ "fromHash", JStr m.FromHash; "toHash", JStr m.ToHash; "body", JStr m.Body ])
        | NotRecreatable findings ->
            Canonical.typed "notRecreatable" [ "findings", JArr(findings |> List.map RecreateFinding.encode) ]

[<RequireQualifiedAccess>]
module Portability =

    /// The claim a document makes: portable where it declares no host function, otherwise the
    /// host functions a host must register, as `name@version` in the document's order.
    let ofDocument (d: SpecificationDocument) : Portability =
        match d.HostFunctions with
        | [] -> Portable
        | hosts -> RequiresHostFunctions(hosts |> List.map (fun h -> h.Reference.Host + "@" + h.Reference.HostVersion))

    let describe (p: Portability) : string =
        match p with
        | Portable -> "portable: the body calls no host function"
        | RequiresHostFunctions names -> "requires host functions: " + String.concat ", " names

[<RequireQualifiedAccess>]
module RecreateHost =

    /// A host over in-memory holdings, with each held dialect name resolved through `bindings`.
    /// A name `bindings` does not resolve is held as nothing.
    let inMemory (bindings: string -> DialectBinding option) (h: InMemoryHost) : RecreateHost =
        let dialects = h.HeldDialects |> List.choose bindings

        { DialectOf = fun id -> dialects |> List.tryFind (fun b -> b.BindingId = id)
          EvaluatorOf =
            fun r ->
                match h.HeldEvaluators |> List.tryFind (fun e -> e.Evaluator = r.Package) with
                | None -> Unsatisfied None
                | Some e when List.contains r.Range e.Satisfies -> Satisfied
                | Some e -> Unsatisfied(Some e.HeldVersion)
          HostFunctionOf = fun r -> h.HeldHostFunctions |> List.tryFind (fun x -> x.Reference = r)
          SourceOf = fun role -> h.HeldSources |> List.tryFind (fun s -> s.Role = role)
          DerivationsOf =
            fun r ->
                h.HeldDerivations
                |> List.tryFind (fun (x, _) -> x = r)
                |> Option.map snd
                |> Option.defaultValue [] }

    let private encodeEvaluator (e: HeldEvaluator) : JVal =
        JObj
            [ "package", JStr e.Evaluator
              "version", JStr e.HeldVersion
              "satisfies", JArr(e.Satisfies |> List.map JStr) ]

    let private decodeEvaluator (el: JVal) : Result<HeldEvaluator, string> =
        Wire.res {
            let! package = Wire.Decode.strField "package" el
            let! version = Wire.Decode.strField "version" el
            let! satisfies = Wire.listField "satisfies" Wire.Decode.asString el

            return
                { Evaluator = package
                  HeldVersion = version
                  Satisfies = satisfies }
        }

    let private encodeDerivations (r: RoutineRef, chain: RoutineDerivation list) : JVal =
        JObj
            [ "routine", Wire.encodeRoutineRef r
              "chain", JArr(chain |> List.map Wire.encodeRoutineDerivation) ]

    let private decodeDerivations (el: JVal) : Result<RoutineRef * RoutineDerivation list, string> =
        Wire.res {
            let! r = Wire.Decode.getProp "routine" el |> Result.bind Wire.decodeRoutineRef
            let! chain = Wire.listField "chain" Wire.decodeRoutineDerivation el
            return r, chain
        }

    /// An in-memory host as data, every empty holding an absent key.
    let encodeInMemory (h: InMemoryHost) : JVal =
        JObj(
            Wire.optListKey "dialects" JStr h.HeldDialects
            @ Wire.optListKey "evaluators" encodeEvaluator h.HeldEvaluators
            @ Wire.optListKey "hostFunctions" SpecificationDocument.encodeHostRequirement h.HeldHostFunctions
            @ Wire.optListKey "sources" SpecificationDocument.encodeSource h.HeldSources
            @ Wire.optListKey "derivations" encodeDerivations h.HeldDerivations
        )

    let decodeInMemory (el: JVal) : Result<InMemoryHost, string> =
        Wire.res {
            let! dialects = Wire.optListField "dialects" Wire.Decode.asString el
            let! evaluators = Wire.optListField "evaluators" decodeEvaluator el
            let! hosts = Wire.optListField "hostFunctions" SpecificationDocument.decodeHostRequirement el
            let! sources = Wire.optListField "sources" SpecificationDocument.decodeSource el
            let! derivations = Wire.optListField "derivations" decodeDerivations el

            return
                { HeldDialects = dialects
                  HeldEvaluators = evaluators
                  HeldHostFunctions = hosts
                  HeldSources = sources
                  HeldDerivations = derivations }
        }

[<RequireQualifiedAccess>]
module Recreate =

    /// The document versions this check reads.
    let supportedDocumentVersions = [ SpecificationDocument.documentVersion ]

    let private canonical (v: JVal) = Canonical.write Rendering.CrossHost v

    let private schemaText (columns: SchemaColumn list) =
        canonical (JArr(columns |> List.map SpecificationDocument.encodeColumn))

    let private vintageText (v: SourceVintage) =
        canonical (SpecificationDocument.encodeVintage v)

    /// The derivation chain a decision record holds for a routine version, oldest first: each
    /// registration's derivation, followed back through its predecessor. Empty for a version
    /// registered with none, and bounded by the record's size, so a malformed cycle ends.
    let derivationsFrom (book: RoutineBook) (r: RoutineRef) : RoutineDerivation list =
        let rec walk (steps: int) (r: RoutineRef) (acc: RoutineDerivation list) =
            if steps > List.length book.Entries then
                acc
            else
                match Routines.tryEntry r book |> Option.bind (fun e -> e.Registration.Derivation) with
                | None -> acc
                | Some d -> walk (steps + 1) d.Predecessor (d :: acc)

        walk 0 r []

    /// Replay a chain through the dialect: each link applied in turn, each starting from the hash
    /// the one before reached. The hash reached, or what stopped the replay.
    let private replay (b: DialectBinding) (chain: RoutineDerivation list) : Result<string, string> =
        let rec go (reached: string option) (links: RoutineDerivation list) =
            match reached, links with
            | Some h, [] -> Ok h
            | None, [] -> Error "an empty chain"
            | Some h, link :: _ when h <> link.Predecessor.DefinitionHash ->
                Error(h + ", and the next link derives from " + link.Predecessor.DefinitionHash)
            | _, link :: rest ->
                match b.ApplyDerivation link.Predecessor link.Payload with
                | Error why -> Error("refused: " + why)
                | Ok h -> go (Some h) rest

        go None chain

    let private hostFunctionFindings (host: RecreateHost) (h: HostRequirement) : RecreateFinding list =
        let name, version = h.Reference.Host, h.Reference.HostVersion

        match host.HostFunctionOf h.Reference with
        | None -> [ HostFunctionAbsent(name, version) ]
        | Some held ->
            [ "signature", h.Signature, held.Signature
              "exactness", h.Exactness, held.Exactness
              "vectorSetHash", h.VectorSetHash, held.VectorSetHash ]
            |> List.choose (fun (field, stated, have) ->
                if stated = have then
                    None
                else
                    Some(HostFunctionDiffers(name, version, field, stated, have)))

    let private sourceFindings (host: RecreateHost) (s: SourceDeclaration) : RecreateFinding list =
        match host.SourceOf s.Role with
        | None -> [ SourceAbsent s.Role ]
        | Some held ->
            (if held.Schema = s.Schema then
                 []
             else
                 [ SourceSchemaDiffers(s.Role, schemaText s.Schema, schemaText held.Schema) ])
            @ (if held.Vintage = s.Vintage then
                   []
               else
                   [ SourceVintageDiffers(s.Role, vintageText s.Vintage, vintageText held.Vintage) ])

    let private routineFindings (host: RecreateHost) (b: DialectBinding) (dr: DocumentRoutine) : RecreateFinding list =
        let r = dr.Routine

        match b.RoutineDefinition r.Id r.Version with
        | held when held <> Some r.DefinitionHash ->
            [ RoutineDefinitionDiffers(r.Id, r.Version, r.DefinitionHash, held) ]
        | _ ->
            match host.DerivationsOf r with
            | [] -> []
            | chain ->
                match replay b chain with
                | Ok h when h = r.DefinitionHash -> []
                | Ok reached
                | Error reached -> [ DerivationBroken(r.Id, r.Version, reached, r.DefinitionHash) ]

    /// Check a document against a host, in order: the document version; the dialect, its seam
    /// and the format it reads; the evaluator ranges; each host function; each source by role;
    /// each reference table re-addressed; each routine's definition and derivation chain; and the
    /// spec hash re-minted through the dialect.
    ///
    /// A document version this reader does not read ends the check: none of its members can be
    /// trusted to mean what this reader means by them. A dialect that is missing or cannot run
    /// is not asked anything further, and a body it cannot read is not minted, so each removed or
    /// altered piece is reported by the one finding that names it, not by its consequences.
    let check (host: RecreateHost) (d: SpecificationDocument) : RecreateResult =
        let m = d.Manifest

        if not (List.contains m.DocumentVersion supportedDocumentVersions) then
            NotRecreatable
                [ DocumentVersionUnsupported(m.DocumentVersion, String.concat ", " supportedDocumentVersions) ]
        else
            let runnable, dialectFindings =
                match host.DialectOf m.Dialect with
                | None -> None, [ DialectMissing(m.Dialect, m.DialectVersion) ]
                | Some b when not b.SeamCompatible -> None, [ SeamSkew(m.Dialect, b.SeamTargeted, b.SeamHosted) ]
                | Some b -> Some b, []

            let reading, formatFindings =
                match runnable with
                | None -> None, []
                | Some b when b.BindingFormat <> m.Format ->
                    None, [ FormatUnreadable(m.Format, m.FormatVersion, "the dialect reads '" + b.BindingFormat + "'") ]
                | Some b ->
                    match b.Read m.FormatVersion d.Body with
                    | CannotRead reason -> None, [ FormatUnreadable(m.Format, m.FormatVersion, reason) ]
                    | reading -> Some(b, reading), []

            let evaluators =
                m.Evaluator
                |> List.choose (fun r ->
                    match host.EvaluatorOf r with
                    | Satisfied -> None
                    | Unsatisfied held -> Some(EvaluatorOutOfRange(r.Package, r.Range, held)))

            let tables =
                d.ReferenceTables
                |> List.choose (fun t ->
                    let computed = SpecificationDocument.tableAddress t.Included

                    if computed = t.ContentAddress then
                        None
                    else
                        Some(ReferenceTableCorrupt(t.Included.TableName, t.ContentAddress, computed)))

            let routines =
                match runnable with
                | None -> []
                | Some b -> d.Routines |> List.collect (routineFindings host b)

            let hashFindings, migration =
                match reading with
                | None -> [], None
                | Some(b, reading) ->
                    let reminted = b.Mint d.Body

                    let mismatch =
                        if reminted = m.SpecHash then
                            []
                        else
                            [ SpecHashMismatch(m.SpecHash, reminted) ]

                    match reading with
                    | ReadsByMigration(body, version) ->
                        mismatch,
                        Some
                            { FromFormatVersion = m.FormatVersion
                              ToFormatVersion = version
                              FromHash = m.SpecHash
                              ToHash = b.Mint body
                              Body = body }
                    | _ -> mismatch, None

            let findings =
                dialectFindings
                @ formatFindings
                @ evaluators
                @ (d.HostFunctions |> List.collect (hostFunctionFindings host))
                @ (d.Sources |> List.collect (sourceFindings host))
                @ tables
                @ routines
                @ hashFindings

            match findings, migration with
            | [], None -> Recreatable
            | [], Some mg -> Migrated mg
            | _, _ -> NotRecreatable findings
