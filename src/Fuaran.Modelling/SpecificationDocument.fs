// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open Fuaran.Core

// ============================================================================
//  The model specification document (D47).
//
//  A spec state carries an opaque body and the hash that proves its identity.
//  Neither says what the model DEPENDS on: which dialect and format version
//  wrote it, which evaluator reads it, the sources it reads, the host functions
//  it calls, the small tables it cannot do without, or the criteria that judged
//  it. This document is that record — a projection of one state in the decision
//  record, written by the manager, with everything that needs vocabulary
//  supplied by the dialect through the seam's optional `describe` obligation.
//
//  Three rules hold it to the library's boundaries:
//
//    * the body stays opaque: the manager never parses it, and every member it
//      checks is one the dialect DECLARED beside it;
//    * data is never carried, except reference tables under a stated cap — a
//      source is named by role, schema and address, and a host function by its
//      requirement, never its code;
//    * an empty member is an absent key, so a document for a dialect with
//      nothing to declare keeps the bytes it would have had before the member
//      existed.
//
//  Its identity is a FOURTH digest, beside the three the model-execution
//  specification names: a content address over the whole canonical document.
//  It is not the `specHash` (what was fitted), not the composite key (the fit),
//  and not the artifact hash (what the fit produced).
// ============================================================================

/// A version range of an evaluating package, as the dialect states it. The range is opaque
/// text in the package ecosystem's own notation; the manager carries it and compares nothing.
type EvaluatorRequirement = { Package: string; Range: string }

/// A named function whose definition the dialect holds outside the body, included in full.
/// `Definition` is opaque, in the dialect's own wire.
type FunctionDefinition =
    { Function: string
      Version: string
      Definition: string }

/// A host function the body calls, as the body names it: a name and a version.
type HostReference = { Host: string; HostVersion: string }

/// What a host must have registered for a body's host reference to resolve. A requirement,
/// never code: `Signature`, `Exactness` and `VectorSetHash` are the dialect's statements,
/// carried for a recreating host to compare against its own registration.
type HostRequirement =
    { Reference: HostReference
      Signature: string
      Exactness: string
      VectorSetHash: string }

/// One column of a source's or a table's schema. `ColumnType` is the dialect's own type
/// name; the unit is canonical unit text where the column states one (D39).
type SchemaColumn =
    { ColumnName: string
      ColumnType: string
      Unit: UnitOfMeasure option }

/// Where a source's bytes are found: a registered vintage, or a content address of the
/// bytes with the format they are in. Either way the bytes themselves are not carried.
type SourceVintage =
    | VintageRef of vintage: string
    | ContentAddressed of address: string * format: string

/// One source the body reads, by the role the body gives it.
type SourceDeclaration =
    {
        Role: string
        Schema: SchemaColumn list
        Vintage: SourceVintage
        /// The declared row count, where the dialect states one.
        DeclaredRows: int64 option
        /// The declared byte size, where the dialect states one.
        DeclaredBytes: int64 option
    }

/// One cell of an included reference table: text or a number.
type TableCell =
    | CellText of string
    | CellNumber of float

/// A small table the model depends on and that would not otherwise exist on another machine,
/// included whole. Every row has one cell per column.
type ReferenceTable =
    { TableName: string
      Columns: SchemaColumn list
      TableRows: TableCell list list }

/// An included table with the content address the manager minted over its columns and rows,
/// so a recreating host can confirm that the table it holds is this one.
type AddressedTable =
    { Included: ReferenceTable
      ContentAddress: string }

/// The members the manager writes: who wrote the document, of what, and in which versions.
type SpecificationManifest =
    {
        DocumentVersion: string
        Dialect: string
        DialectVersion: string
        Format: string
        /// The version of the body's format, as the dialect states it for this body. Absent
        /// where the dialect states none.
        FormatVersion: string option
        SpecHash: string
        SpecHashAlgorithm: string
        Evaluator: EvaluatorRequirement list
        CreatedAt: string
        CreatedBy: string
    }

/// What a dialect says a body needs, through the seam's optional `describe` obligation. Every
/// member is a list rather than an option: a dialect that declines the obligation describes
/// the empty description, and "declined" and "needs nothing" are one state to the manager.
type ModelDescription =
    {
        /// The version of the body's format.
        FormatVersion: string option
        Evaluator: EvaluatorRequirement list
        Functions: FunctionDefinition list
        /// Every host function the body calls. Not written to the document — the body
        /// carries the references — but checked against `HostFunctions`.
        HostReferences: HostReference list
        HostFunctions: HostRequirement list
        Sources: SourceDeclaration list
        ReferenceTables: ReferenceTable list
        /// The routines the body's outputs are computed through (D53), by identity. Each is
        /// checked against the record's registration: one the record does not hold, or holds
        /// under another definition hash, is refused by name.
        Routines: RoutineRef list
    }

/// A routine as the document records it (D53): its identity, its standing in the record when
/// the document was written, what it produces, and the vector set it was validated against.
type DocumentRoutine =
    { Routine: RoutineRef
      Status: RoutineStatus
      Outputs: RoutineOutput list
      VectorSetHash: string option }

/// Where the document came from in the decision record.
type DocumentProvenance =
    {
        ExplorationId: string
        StateId: StateId
        /// The fit the document describes, where it describes one.
        Fit: CompositeKey option
        /// The fit's artifact reference, where the outcome retained one.
        ArtifactRef: string option
    }

/// The `modelSpecification` document.
type SpecificationDocument =
    {
        Manifest: SpecificationManifest
        Body: string
        Functions: FunctionDefinition list
        HostFunctions: HostRequirement list
        Sources: SourceDeclaration list
        ReferenceTables: AddressedTable list
        /// The registered criteria set that judged the described fit, where one did (D46).
        Criteria: CriteriaRegistration option
        /// The routines the description names and the routines the described fit's quantities
        /// cite, each once, in canonical order (D53). Omitted when empty.
        Routines: DocumentRoutine list
        Provenance: DocumentProvenance
    }

/// Who a dialect is, as the manifest records it — the seam's identity, in the manager's terms.
type DialectStamp =
    { DialectId: string
      DialectVersion: string
      PayloadFormat: string
      SpecHashAlgorithm: string }

/// A request to write the document for one state.
type DocumentRequest =
    { DescribedState: StateId
      Exploration: string
      Fit: CompositeKey option
      Stamp: DialectStamp
      Description: ModelDescription
      CreatedBy: string
      CreatedAt: string }

/// The two caps a document is written under (F2): cells per included reference table, and the
/// canonical bytes of the whole document. A document over either is refused, never truncated.
type DocumentCaps =
    { CellsPerTable: int
      BytesPerDocument: int }

/// Why a document was not written. Each a named finding; a write that refuses reports every
/// one it found, in a canonical order.
type DocumentRefusal =
    /// The state is not in the decision record.
    | StateNotRecorded of state: StateId
    /// The fit the request names is not one the state carries.
    | FitNotRecorded of state: StateId * fit: CompositeKey
    /// What the dialect or the request states disagrees with what the record holds.
    | ManifestDisagrees of field: string * stated: string * recorded: string
    /// A source declared with no schema.
    | SourceWithoutSchema of role: string
    /// A host function the body calls with no requirement entry for it.
    | HostReferenceUndeclared of host: string * version: string
    /// A reference table over the per-table cell cap.
    | ReferenceTableOverCap of table: string * cells: int * cap: int
    /// A reference table row whose cell count is not the column count.
    | ReferenceTableRagged of table: string * row: int * cells: int * columns: int
    /// The whole document over the per-document byte cap.
    | DocumentOverCap of bytes: int * cap: int
    /// Two entries in one member under one key.
    | DuplicateEntry of member': string * key: string
    /// The dialect could not describe the body, or could not be asked.
    | DescriptionUnavailable of reason: string
    /// A routine the description or the described fit names that the record does not register.
    | RoutineNotRecorded of id: string * version: string
    /// A routine whose definition hash disagrees with the one the record registered.
    | RoutineDisagrees of id: string * version: string * stated: string * recorded: string

[<RequireQualifiedAccess>]
module DocumentRefusal =

    /// The stable code of a refusal, which the corpus pins.
    let code (r: DocumentRefusal) : string =
        match r with
        | StateNotRecorded _ -> "stateNotRecorded"
        | FitNotRecorded _ -> "fitNotRecorded"
        | ManifestDisagrees _ -> "manifestDisagrees"
        | SourceWithoutSchema _ -> "sourceWithoutSchema"
        | HostReferenceUndeclared _ -> "hostReferenceUndeclared"
        | ReferenceTableOverCap _ -> "referenceTableOverCap"
        | ReferenceTableRagged _ -> "referenceTableRagged"
        | DocumentOverCap _ -> "documentOverCap"
        | DuplicateEntry _ -> "duplicateEntry"
        | DescriptionUnavailable _ -> "descriptionUnavailable"
        | RoutineNotRecorded _ -> "routineNotRecorded"
        | RoutineDisagrees _ -> "routineDisagrees"

    let describe (r: DocumentRefusal) : string =
        match r with
        | StateNotRecorded s -> "state '" + s + "' is not in the decision record"
        | FitNotRecorded(s, k) ->
            "state '"
            + s
            + "' carries no outcome for the fit of spec hash '"
            + k.SpecHash
            + "'"
        | ManifestDisagrees(field, stated, recorded) ->
            "the manifest's "
            + field
            + " is '"
            + stated
            + "' but the record holds '"
            + recorded
            + "'"
        | SourceWithoutSchema role -> "source '" + role + "' declares no schema"
        | HostReferenceUndeclared(host, version) ->
            "the body calls host function '"
            + host
            + "' "
            + version
            + " and no requirement declares it"
        | ReferenceTableOverCap(t, cells, cap) ->
            sprintf "reference table '%s' has %d cells, over the cap of %d" t cells cap
        | ReferenceTableRagged(t, row, cells, columns) ->
            sprintf "reference table '%s' row %d has %d cells for %d columns" t row cells columns
        | DocumentOverCap(bytes, cap) -> sprintf "the document is %d bytes, over the cap of %d" bytes cap
        | DuplicateEntry(m, key) -> m + " carries '" + key + "' more than once"
        | DescriptionUnavailable reason -> "the dialect could not describe the body: " + reason
        | RoutineNotRecorded(id, version) ->
            "routine '" + id + "@" + version + "' is not registered in the decision record"
        | RoutineDisagrees(id, version, stated, recorded) ->
            "routine '"
            + id
            + "@"
            + version
            + "' is stated with definition hash "
            + stated
            + " but the record registered "
            + recorded

[<RequireQualifiedAccess>]
module ModelDescription =

    /// The description of a body that needs nothing — and what a dialect declining the
    /// obligation describes.
    let empty: ModelDescription =
        { FormatVersion = None
          Evaluator = []
          Functions = []
          HostReferences = []
          HostFunctions = []
          Sources = []
          ReferenceTables = []
          Routines = [] }

[<RequireQualifiedAccess>]
module SpecificationDocument =

    /// The document kind's tag on the wire.
    let kind = "modelSpecification"

    /// The version of this document's shape. Moves on any change to a member's bytes (F6);
    /// an additive member omitted when empty does not move it.
    let documentVersion = "1"

    /// The caps as ruled (F2): 10,000 cells per table, counted as the cells its rows carry, and
    /// 1 MiB (1,048,576 bytes) of canonical UTF-8 per document.
    let caps: DocumentCaps =
        { CellsPerTable = 10000
          BytesPerDocument = 1048576 }

    // ---- canonical order -----------------------------------------------------

    let private ordinal (a: string) (b: string) = System.String.CompareOrdinal(a, b)

    let private byKeys (keys: 'T -> string list) (xs: 'T list) : 'T list =
        xs
        |> List.sortWith (fun a b ->
            List.zip (keys a) (keys b)
            |> List.tryPick (fun (x, y) ->
                match ordinal x y with
                | 0 -> None
                | c -> Some c)
            |> Option.defaultValue 0)

    // ---- codec ---------------------------------------------------------------

    let private sha256 (text: string) : string =
        "sha256:"
        + (System.Text.Encoding.UTF8.GetBytes text
           |> System.Security.Cryptography.SHA256.HashData
           |> Array.map (fun b -> b.ToString "x2")
           |> String.concat "")

    let private optSize (name: string) (n: int64 option) : (string * JVal) list =
        match n with
        | Some n -> [ name, JFloat(float n) ]
        | None -> []

    let private optSizeField (name: string) (el: JVal) : Result<int64 option, string> =
        Wire.optField name Wire.Decode.asFloat el
        |> Result.bind (function
            | None -> Ok None
            | Some x when x >= 0.0 && x <= 9007199254740992.0 && System.Math.Floor x = x -> Ok(Some(int64 x))
            | Some x -> Error(sprintf "'%s' is %g, not a whole non-negative size" name x))

    let encodeEvaluator (r: EvaluatorRequirement) : JVal =
        JObj [ "package", JStr r.Package; "range", JStr r.Range ]

    let decodeEvaluator (el: JVal) : Result<EvaluatorRequirement, string> =
        Wire.res {
            let! package = Wire.Decode.strField "package" el
            let! range = Wire.Decode.strField "range" el
            return { Package = package; Range = range }
        }

    let encodeFunction (f: FunctionDefinition) : JVal =
        JObj
            [ "name", JStr f.Function
              "version", JStr f.Version
              "definition", JStr f.Definition ]

    let decodeFunction (el: JVal) : Result<FunctionDefinition, string> =
        Wire.res {
            let! name = Wire.Decode.strField "name" el
            let! version = Wire.Decode.strField "version" el
            let! definition = Wire.Decode.strField "definition" el

            return
                { Function = name
                  Version = version
                  Definition = definition }
        }

    let encodeHostRequirement (h: HostRequirement) : JVal =
        JObj
            [ "name", JStr h.Reference.Host
              "version", JStr h.Reference.HostVersion
              "signature", JStr h.Signature
              "exactness", JStr h.Exactness
              "vectorSetHash", JStr h.VectorSetHash ]

    let decodeHostRequirement (el: JVal) : Result<HostRequirement, string> =
        Wire.res {
            let! name = Wire.Decode.strField "name" el
            let! version = Wire.Decode.strField "version" el
            let! signature = Wire.Decode.strField "signature" el
            let! exactness = Wire.Decode.strField "exactness" el
            let! vectors = Wire.Decode.strField "vectorSetHash" el

            return
                { Reference = { Host = name; HostVersion = version }
                  Signature = signature
                  Exactness = exactness
                  VectorSetHash = vectors }
        }

    let encodeHostReference (h: HostReference) : JVal =
        JObj [ "name", JStr h.Host; "version", JStr h.HostVersion ]

    let decodeHostReference (el: JVal) : Result<HostReference, string> =
        Wire.res {
            let! name = Wire.Decode.strField "name" el
            let! version = Wire.Decode.strField "version" el
            return { Host = name; HostVersion = version }
        }

    let encodeColumn (c: SchemaColumn) : JVal =
        JObj(
            [ "name", JStr c.ColumnName; "type", JStr c.ColumnType ]
            @ Wire.optUnitKey "unit" c.Unit
        )

    let decodeColumn (el: JVal) : Result<SchemaColumn, string> =
        Wire.res {
            let! name = Wire.Decode.strField "name" el
            let! columnType = Wire.Decode.strField "type" el
            let! unit = Wire.optUnitField "unit" el

            return
                { ColumnName = name
                  ColumnType = columnType
                  Unit = unit }
        }

    let encodeVintage (v: SourceVintage) : JVal =
        match v with
        | VintageRef vintage -> Canonical.typed "vintageRef" [ "vintage", JStr vintage ]
        | ContentAddressed(address, format) ->
            Canonical.typed "contentAddress" [ "address", JStr address; "format", JStr format ]

    let decodeVintage (el: JVal) : Result<SourceVintage, string> =
        Wire.tagOf el
        |> Result.bind (fun tag ->
            match tag with
            | "vintageRef" -> Wire.Decode.strField "vintage" el |> Result.map VintageRef
            | "contentAddress" ->
                Wire.res {
                    let! address = Wire.Decode.strField "address" el
                    let! format = Wire.Decode.strField "format" el
                    return ContentAddressed(address, format)
                }
            | other -> Wire.unknownTag "source vintage" other [ "vintageRef"; "contentAddress" ])

    let encodeSource (s: SourceDeclaration) : JVal =
        JObj(
            [ "role", JStr s.Role
              "schema", JArr(s.Schema |> List.map encodeColumn)
              "vintage", encodeVintage s.Vintage ]
            @ optSize "rows" s.DeclaredRows
            @ optSize "bytes" s.DeclaredBytes
        )

    let decodeSource (el: JVal) : Result<SourceDeclaration, string> =
        Wire.res {
            let! role = Wire.Decode.strField "role" el
            let! schema = Wire.listField "schema" decodeColumn el
            let! vintage = Wire.Decode.getProp "vintage" el |> Result.bind decodeVintage
            let! rows = optSizeField "rows" el
            let! bytes = optSizeField "bytes" el

            return
                { Role = role
                  Schema = schema
                  Vintage = vintage
                  DeclaredRows = rows
                  DeclaredBytes = bytes }
        }

    let private encodeCell (c: TableCell) : JVal =
        match c with
        | CellText s -> JStr s
        | CellNumber x -> JFloat x

    let private decodeCell (el: JVal) : Result<TableCell, string> =
        match el with
        | JStr s -> Ok(CellText s)
        | JInt i -> Ok(CellNumber(float i))
        | JFloat x -> Ok(CellNumber x)
        | _ -> Error "a reference table cell is a string or a number"

    /// A table's columns and rows as canonical JSON — the bytes its content address is minted
    /// over. The name is the table's role in the model, not its content, so it is not addressed.
    let private tableContent (t: ReferenceTable) : (string * JVal) list =
        [ "columns", JArr(t.Columns |> List.map encodeColumn)
          "rows", JArr(t.TableRows |> List.map (fun row -> JArr(row |> List.map encodeCell))) ]

    /// The content address of a reference table: SHA-256 over the canonical JSON of its
    /// columns and rows, as `sha256:<lowercase hex>`.
    let tableAddress (t: ReferenceTable) : string =
        sha256 (Canonical.write Rendering.CrossHost (JObj(tableContent t)))

    let encodeReferenceTable (t: ReferenceTable) : JVal =
        JObj([ "name", JStr t.TableName ] @ tableContent t)

    let decodeReferenceTable (el: JVal) : Result<ReferenceTable, string> =
        Wire.res {
            let! name = Wire.Decode.strField "name" el
            let! columns = Wire.listField "columns" decodeColumn el
            let! rows = Wire.listField "rows" (Wire.Decode.mapList decodeCell) el

            return
                { TableName = name
                  Columns = columns
                  TableRows = rows }
        }

    let encodeAddressedTable (t: AddressedTable) : JVal =
        match encodeReferenceTable t.Included with
        | JObj fields -> JObj(fields @ [ "contentAddress", JStr t.ContentAddress ])
        | other -> other

    /// Decoded AS STATED: an address that disagrees with the rows is the recreate check's to
    /// report by name, which a decoder refusing the document would make impossible.
    let decodeAddressedTable (el: JVal) : Result<AddressedTable, string> =
        Wire.res {
            let! table = decodeReferenceTable el
            let! address = Wire.Decode.strField "contentAddress" el

            return
                { Included = table
                  ContentAddress = address }
        }

    let encodeManifest (m: SpecificationManifest) : JVal =
        JObj(
            [ "documentVersion", JStr m.DocumentVersion
              "dialect", JStr m.Dialect
              "dialectVersion", JStr m.DialectVersion
              "format", JStr m.Format ]
            @ Wire.optKey "formatVersion" m.FormatVersion
            @ [ "specHash", JStr m.SpecHash; "specHashAlgorithm", JStr m.SpecHashAlgorithm ]
            @ Wire.optListKey "evaluator" encodeEvaluator m.Evaluator
            @ [ "createdAt", JStr m.CreatedAt; "createdBy", JStr m.CreatedBy ]
        )

    let decodeManifest (el: JVal) : Result<SpecificationManifest, string> =
        Wire.res {
            let! documentVersion = Wire.Decode.strField "documentVersion" el
            let! dialect = Wire.Decode.strField "dialect" el
            let! dialectVersion = Wire.Decode.strField "dialectVersion" el
            let! format = Wire.Decode.strField "format" el
            let! formatVersion = Wire.optStrField "formatVersion" el
            let! specHash = Wire.Decode.strField "specHash" el
            let! algorithm = Wire.Decode.strField "specHashAlgorithm" el
            let! evaluator = Wire.optListField "evaluator" decodeEvaluator el
            let! createdAt = Wire.Decode.strField "createdAt" el
            let! createdBy = Wire.Decode.strField "createdBy" el

            return
                { DocumentVersion = documentVersion
                  Dialect = dialect
                  DialectVersion = dialectVersion
                  Format = format
                  FormatVersion = formatVersion
                  SpecHash = specHash
                  SpecHashAlgorithm = algorithm
                  Evaluator = evaluator
                  CreatedAt = createdAt
                  CreatedBy = createdBy }
        }

    let encodeProvenance (p: DocumentProvenance) : JVal =
        JObj(
            [ "explorationId", JStr p.ExplorationId; "stateId", JStr p.StateId ]
            @ (match p.Fit with
               | Some k -> [ "fit", Wire.encodeCompositeKey k ]
               | None -> [])
            @ Wire.optKey "artifactRef" p.ArtifactRef
        )

    let decodeProvenance (el: JVal) : Result<DocumentProvenance, string> =
        Wire.res {
            let! exploration = Wire.Decode.strField "explorationId" el
            let! state = Wire.Decode.strField "stateId" el
            let! fit = Wire.optField "fit" Wire.decodeCompositeKey el
            let! artifact = Wire.optStrField "artifactRef" el

            return
                { ExplorationId = exploration
                  StateId = state
                  Fit = fit
                  ArtifactRef = artifact }
        }

    let encodeDocumentRoutine (r: DocumentRoutine) : JVal =
        JObj(
            [ "routine", Wire.encodeRoutineRef r.Routine
              "status", JStr(RoutineStatus.encode r.Status)
              "outputs", JArr(r.Outputs |> List.map Wire.encodeRoutineOutput) ]
            @ Wire.optKey "vectorSetHash" r.VectorSetHash
        )

    let decodeDocumentRoutine (el: JVal) : Result<DocumentRoutine, string> =
        Wire.res {
            let! routine = Wire.Decode.getProp "routine" el |> Result.bind Wire.decodeRoutineRef

            let! status = Wire.Decode.strField "status" el |> Result.bind RoutineStatus.tryParse

            let! outputs = Wire.listField "outputs" Wire.decodeRoutineOutput el
            let! vectorSetHash = Wire.optStrField "vectorSetHash" el

            return
                { Routine = routine
                  Status = status
                  Outputs = outputs
                  VectorSetHash = vectorSetHash }
        }

    /// The document as canonical JSON. Every member that carries nothing is an absent key.
    let encode (d: SpecificationDocument) : JVal =
        JObj(
            [ "kind", JStr kind
              "manifest", encodeManifest d.Manifest
              "body", JStr d.Body ]
            @ Wire.optListKey "functions" encodeFunction d.Functions
            @ Wire.optListKey "hostFunctions" encodeHostRequirement d.HostFunctions
            @ Wire.optListKey "sources" encodeSource d.Sources
            @ Wire.optListKey "referenceTables" encodeAddressedTable d.ReferenceTables
            @ (match d.Criteria with
               | Some r -> [ "criteria", Wire.encodeCriteriaRegistration r ]
               | None -> [])
            @ Wire.optListKey "routines" encodeDocumentRoutine d.Routines
            @ [ "provenance", encodeProvenance d.Provenance ]
        )

    let decode (el: JVal) : Result<SpecificationDocument, string> =
        Wire.res {
            let! tag = Wire.Decode.strField "kind" el

            let! () =
                if tag = kind then
                    Ok()
                else
                    Error("not a " + kind + " document (kind '" + tag + "')")

            let! manifest = Wire.Decode.getProp "manifest" el |> Result.bind decodeManifest
            let! body = Wire.Decode.strField "body" el
            let! functions = Wire.optListField "functions" decodeFunction el
            let! hosts = Wire.optListField "hostFunctions" decodeHostRequirement el
            let! sources = Wire.optListField "sources" decodeSource el
            let! tables = Wire.optListField "referenceTables" decodeAddressedTable el
            let! criteria = Wire.optField "criteria" Wire.decodeCriteriaRegistration el
            let! routines = Wire.optListField "routines" decodeDocumentRoutine el
            let! provenance = Wire.Decode.getProp "provenance" el |> Result.bind decodeProvenance

            return
                { Manifest = manifest
                  Body = body
                  Functions = functions
                  HostFunctions = hosts
                  Sources = sources
                  ReferenceTables = tables
                  Criteria = criteria
                  Routines = routines
                  Provenance = provenance }
        }

    /// The canonical bytes of a document.
    let render (d: SpecificationDocument) : string =
        Canonical.write Rendering.CrossHost (encode d)

    let parse (json: string) : Result<SpecificationDocument, string> = Json.parse json |> Result.bind decode

    /// The document's own identity — the FOURTH digest: SHA-256 over its canonical bytes, as
    /// `sha256:<lowercase hex>`. Two documents describing one specification with different
    /// sources, criteria or provenance are two documents; this is not the `specHash`, not the
    /// composite key, and not the artifact hash.
    let address (d: SpecificationDocument) : string = sha256 (render d)

    // ---- description codec (the seam's `describe` answer, as data) -------------

    let encodeDescription (m: ModelDescription) : JVal =
        JObj(
            Wire.optKey "formatVersion" m.FormatVersion
            @ Wire.optListKey "evaluator" encodeEvaluator m.Evaluator
            @ Wire.optListKey "functions" encodeFunction m.Functions
            @ Wire.optListKey "hostReferences" encodeHostReference m.HostReferences
            @ Wire.optListKey "hostFunctions" encodeHostRequirement m.HostFunctions
            @ Wire.optListKey "sources" encodeSource m.Sources
            @ Wire.optListKey "referenceTables" encodeReferenceTable m.ReferenceTables
            @ Wire.optListKey "routines" Wire.encodeRoutineRef m.Routines
        )

    let decodeDescription (el: JVal) : Result<ModelDescription, string> =
        Wire.res {
            let! formatVersion = Wire.optStrField "formatVersion" el
            let! evaluator = Wire.optListField "evaluator" decodeEvaluator el
            let! functions = Wire.optListField "functions" decodeFunction el
            let! references = Wire.optListField "hostReferences" decodeHostReference el
            let! hosts = Wire.optListField "hostFunctions" decodeHostRequirement el
            let! sources = Wire.optListField "sources" decodeSource el
            let! tables = Wire.optListField "referenceTables" decodeReferenceTable el
            let! routines = Wire.optListField "routines" Wire.decodeRoutineRef el

            return
                { FormatVersion = formatVersion
                  Evaluator = evaluator
                  Functions = functions
                  HostReferences = references
                  HostFunctions = hosts
                  Sources = sources
                  ReferenceTables = tables
                  Routines = routines }
        }

    let renderDescription (m: ModelDescription) : string =
        Canonical.write Rendering.CrossHost (encodeDescription m)

    // ---- request codec (a write, as data) -------------------------------------

    let encodeStamp (s: DialectStamp) : JVal =
        JObj
            [ "dialectId", JStr s.DialectId
              "dialectVersion", JStr s.DialectVersion
              "payloadFormat", JStr s.PayloadFormat
              "specHashAlgorithm", JStr s.SpecHashAlgorithm ]

    let decodeStamp (el: JVal) : Result<DialectStamp, string> =
        Wire.res {
            let! id = Wire.Decode.strField "dialectId" el
            let! version = Wire.Decode.strField "dialectVersion" el
            let! format = Wire.Decode.strField "payloadFormat" el
            let! algorithm = Wire.Decode.strField "specHashAlgorithm" el

            return
                { DialectId = id
                  DialectVersion = version
                  PayloadFormat = format
                  SpecHashAlgorithm = algorithm }
        }

    let encodeRequest (r: DocumentRequest) : JVal =
        JObj(
            [ "state", JStr r.DescribedState; "explorationId", JStr r.Exploration ]
            @ (match r.Fit with
               | Some k -> [ "fit", Wire.encodeCompositeKey k ]
               | None -> [])
            @ [ "stamp", encodeStamp r.Stamp
                "description", encodeDescription r.Description
                "createdBy", JStr r.CreatedBy
                "createdAt", JStr r.CreatedAt ]
        )

    let decodeRequest (el: JVal) : Result<DocumentRequest, string> =
        Wire.res {
            let! state = Wire.Decode.strField "state" el
            let! exploration = Wire.Decode.strField "explorationId" el
            let! fit = Wire.optField "fit" Wire.decodeCompositeKey el
            let! stamp = Wire.Decode.getProp "stamp" el |> Result.bind decodeStamp
            let! description = Wire.Decode.getProp "description" el |> Result.bind decodeDescription
            let! createdBy = Wire.Decode.strField "createdBy" el
            let! createdAt = Wire.Decode.strField "createdAt" el

            return
                { DescribedState = state
                  Exploration = exploration
                  Fit = fit
                  Stamp = stamp
                  Description = description
                  CreatedBy = createdBy
                  CreatedAt = createdAt }
        }

    let encodeCaps (c: DocumentCaps) : JVal =
        JObj
            [ "cellsPerTable", JInt c.CellsPerTable
              "bytesPerDocument", JInt c.BytesPerDocument ]

    let decodeCaps (el: JVal) : Result<DocumentCaps, string> =
        Wire.res {
            let! cells = Wire.Decode.getProp "cellsPerTable" el |> Result.bind Wire.Decode.asInt
            let! bytes = Wire.Decode.getProp "bytesPerDocument" el |> Result.bind Wire.Decode.asInt

            return
                { CellsPerTable = cells
                  BytesPerDocument = bytes }
        }

    // ---- checks at write -----------------------------------------------------

    let private duplicates (memberName: string) (key: 'T -> string) (xs: 'T list) : DocumentRefusal list =
        xs
        |> List.countBy key
        |> List.filter (fun (_, n) -> n > 1)
        |> List.map (fun (k, _) -> DuplicateEntry(memberName, k))

    let private hostKey (h: HostReference) = h.Host + " " + h.HostVersion

    /// What the manager refuses in a dialect's description, without reading the body: a source
    /// with no schema, a host reference with no requirement entry, a reference table over the
    /// cap or ragged, and two entries in one member under one key. Every finding, in a
    /// canonical order; empty when the description can be written.
    let checkDescriptionWith (limits: DocumentCaps) (m: ModelDescription) : DocumentRefusal list =
        let schemaless =
            m.Sources
            |> List.filter (fun s -> List.isEmpty s.Schema)
            |> List.map (fun s -> SourceWithoutSchema s.Role)

        let declared = m.HostFunctions |> List.map (fun h -> h.Reference)

        let undeclared =
            m.HostReferences
            |> List.distinct
            |> List.filter (fun r -> not (List.contains r declared))
            |> List.map (fun r -> HostReferenceUndeclared(r.Host, r.HostVersion))

        let tables =
            m.ReferenceTables
            |> List.collect (fun t ->
                let columns = List.length t.Columns

                let ragged =
                    t.TableRows
                    |> List.indexed
                    |> List.filter (fun (_, row) -> List.length row <> columns)
                    |> List.map (fun (i, row) -> ReferenceTableRagged(t.TableName, i, List.length row, columns))

                let cells = t.TableRows |> List.sumBy List.length

                ragged
                @ (if cells > limits.CellsPerTable then
                       [ ReferenceTableOverCap(t.TableName, cells, limits.CellsPerTable) ]
                   else
                       []))

        let dupes =
            duplicates "evaluator" (fun (e: EvaluatorRequirement) -> e.Package) m.Evaluator
            @ duplicates "functions" (fun (f: FunctionDefinition) -> f.Function + " " + f.Version) m.Functions
            @ duplicates "hostFunctions" (fun (h: HostRequirement) -> hostKey h.Reference) m.HostFunctions
            @ duplicates "sources" (fun (s: SourceDeclaration) -> s.Role) m.Sources
            @ duplicates "referenceTables" (fun (t: ReferenceTable) -> t.TableName) m.ReferenceTables
            @ duplicates "routines" RoutineRef.label m.Routines
            @ (m.Sources
               |> List.collect (fun s ->
                   duplicates ("sources/" + s.Role + "/schema") (fun (c: SchemaColumn) -> c.ColumnName) s.Schema))
            @ (m.ReferenceTables
               |> List.collect (fun t ->
                   duplicates
                       ("referenceTables/" + t.TableName + "/columns")
                       (fun (c: SchemaColumn) -> c.ColumnName)
                       t.Columns))

        schemaless @ undeclared @ tables @ dupes

    /// `checkDescriptionWith` under the caps as ruled.
    let checkDescription (m: ModelDescription) : DocumentRefusal list = checkDescriptionWith caps m

    /// Write the `modelSpecification` document for one state in the decision record.
    ///
    /// The manager writes the manifest, the provenance and the criteria from the record; the
    /// dialect's description supplies every member that needs vocabulary, in canonical order.
    /// Refused, with every named finding, when the state or the fit is not in the record, when
    /// the dialect's stamp or the fit disagrees with the record, when the description fails
    /// `checkDescription`, or when the whole document is over the byte cap. Nothing is ever
    /// truncated to fit.
    let writeWith
        (limits: DocumentCaps)
        (e: Exploration)
        (req: DocumentRequest)
        : Result<SpecificationDocument, DocumentRefusal list> =
        match Map.tryFind req.DescribedState e.States with
        | None -> Error [ StateNotRecorded req.DescribedState ]
        | Some state ->
            let payload = state.Payload

            let disagree field stated recorded =
                if stated = recorded then
                    []
                else
                    [ ManifestDisagrees(field, stated, recorded) ]

            let outcome =
                req.Fit
                |> Option.bind (fun k -> state.Outcomes |> List.tryFindBack (fun o -> o.Key = k))

            let fitFindings =
                match req.Fit, outcome with
                | Some k, None -> [ FitNotRecorded(state.Id, k) ]
                | Some k, Some _ -> disagree "fit specHash" k.SpecHash payload.SpecHash
                | None, _ -> []

            let manifestFindings =
                disagree "dialect" req.Stamp.DialectId payload.Dialect
                @ disagree "format" req.Stamp.PayloadFormat payload.Format
                @ fitFindings

            // The routines the description names and the routines the described fit's quantities
            // cite (D53), each checked against the record's registration.
            let fitRoutines =
                req.Fit
                |> Option.bind (fun k -> state.Outputs |> List.tryFindBack (fun r -> r.Key = k))
                |> Option.map (fun r -> r.Snapshot.Quantities |> List.choose (fun q -> q.Routine))
                |> Option.defaultValue []

            let named = (req.Description.Routines @ fitRoutines) |> List.distinct

            let resolved =
                named
                |> List.map (fun r ->
                    match Routines.resolve r e.Routines with
                    | Ok entry -> Ok(r, entry)
                    | Error(RoutineHashMismatch(id, version, stated, recorded)) ->
                        Error(RoutineDisagrees(id, version, stated, recorded))
                    | Error _ -> Error(RoutineNotRecorded(r.Id, r.Version)))

            let routineFindings =
                resolved
                |> List.choose (function
                    | Error f -> Some f
                    | Ok _ -> None)

            match manifestFindings @ checkDescriptionWith limits req.Description @ routineFindings with
            | (_ :: _) as findings -> Error findings
            | [] ->
                let m = req.Description

                let routines =
                    resolved
                    |> List.choose (function
                        | Ok(r, entry) ->
                            Some
                                { Routine = r
                                  Status = Routines.statusOf entry
                                  Outputs = entry.Registration.Outputs
                                  VectorSetHash = entry.Validation |> Option.map (fun v -> v.VectorSetHash) }
                        | Error _ -> None)
                    |> byKeys (fun r -> [ r.Routine.Id; r.Routine.Version ])

                let criteria =
                    req.Fit
                    |> Option.bind (fun k -> state.Outputs |> List.tryFindBack (fun r -> r.Key = k))
                    |> Option.bind (fun r -> r.Scorecard)
                    |> Option.bind (fun card -> e.Criteria |> List.tryFind (fun r -> r.Hash = card.CriteriaHash))

                let doc =
                    { Manifest =
                        { DocumentVersion = documentVersion
                          Dialect = payload.Dialect
                          DialectVersion = req.Stamp.DialectVersion
                          Format = payload.Format
                          FormatVersion = m.FormatVersion
                          SpecHash = payload.SpecHash
                          SpecHashAlgorithm = req.Stamp.SpecHashAlgorithm
                          Evaluator = m.Evaluator |> byKeys (fun r -> [ r.Package ])
                          CreatedAt = req.CreatedAt
                          CreatedBy = req.CreatedBy }
                      Body = payload.Body
                      Functions = m.Functions |> byKeys (fun f -> [ f.Function; f.Version ])
                      HostFunctions =
                        m.HostFunctions
                        |> byKeys (fun h -> [ h.Reference.Host; h.Reference.HostVersion ])
                      Sources = m.Sources |> byKeys (fun s -> [ s.Role ])
                      ReferenceTables =
                        m.ReferenceTables
                        |> byKeys (fun t -> [ t.TableName ])
                        |> List.map (fun t ->
                            { Included = t
                              ContentAddress = tableAddress t })
                      Criteria = criteria
                      Routines = routines
                      Provenance =
                        { ExplorationId = req.Exploration
                          StateId = state.Id
                          Fit = req.Fit
                          ArtifactRef =
                            outcome
                            |> Option.map (fun o -> o.ArtifactRef)
                            |> Option.filter (fun a -> a <> "") } }

                let bytes = System.Text.Encoding.UTF8.GetByteCount(render doc)

                if bytes > limits.BytesPerDocument then
                    Error [ DocumentOverCap(bytes, limits.BytesPerDocument) ]
                else
                    Ok doc

    /// `writeWith` under the caps as ruled — the write every host makes. The caps are a
    /// parameter of `writeWith` only so a corpus can exercise the over-cap refusals without
    /// shipping a megabyte.
    let write (e: Exploration) (req: DocumentRequest) : Result<SpecificationDocument, DocumentRefusal list> =
        writeWith caps e req
