// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.RecreateTests

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.DialectSeam

// ============================================================================
//  The recreate check and the readable view (D54): the corpus on disk, one
//  vector per finding plus a recreatable and a migrated document, the values
//  each finding names, the check's order, portability, and the view over every
//  document the corpora carry.
// ============================================================================

/// Where the recreate corpus lives, relative to the repository root.
let corpusPath = "conformance/recreate.json"

let corpusFile () =
    System.IO.Path.Combine(CorpusFixtures.repoRoot (), corpusPath)

let private lf (s: string) = s.Replace("\r\n", "\n")

// ---- fixtures ------------------------------------------------------------------

let private payloadOf (source: string) : SpecPayload =
    match ReferenceDialect.import source with
    | Error f -> failwithf "the fixture source does not import: %s" (ImportFailure.describe f)
    | Ok o ->
        match ReferenceDialect.project o.Spec with
        | Error f -> failwithf "the fixture source does not project: %A" f
        | Ok p -> p

let private hex (c: char) = "sha256:" + System.String(c, 64)

let private seasonal: HostRequirement =
    { Reference =
        { Host = "seasonal-adjust"
          HostVersion = "2" }
      Signature = "series -> series"
      Exactness = "exact"
      VectorSetHash = hex 'b' }

let private salesSource: SourceDeclaration =
    { Role = "sales"
      Schema =
        [ { ColumnName = "week"
            ColumnType = "date"
            Unit = None }
          { ColumnName = "units"
            ColumnType = "number"
            Unit = None } ]
      Vintage = VintageRef "2026-W01"
      DeclaredRows = Some 52L
      DeclaredBytes = None }

let private holidays: ReferenceTable =
    { TableName = "holidays"
      Columns =
        [ { ColumnName = "date"
            ColumnType = "date"
            Unit = None }
          { ColumnName = "name"
            ColumnType = "text"
            Unit = None } ]
      TableRows = [ [ CellText "2026-12-25"; CellText "a holiday" ] ] }

/// A document that needs one of everything a host can supply: an evaluator, a host function, a
/// source, a reference table and a routine with a derivation behind it.
let baseDocument: SpecificationDocument =
    let payload = payloadOf CorpusFixtures.fullSource

    { Manifest =
        { DocumentVersion = SpecificationDocument.documentVersion
          Dialect = ReferenceDialect.dialectId
          DialectVersion = ReferenceDialect.identity.Version
          Format = ReferenceDialect.payloadFormat
          FormatVersion = Some ReferenceDialect.formatVersion
          SpecHash = payload.SpecHash
          SpecHashAlgorithm = ReferenceDialect.specHashAlgorithm
          Evaluator =
            [ { Package = "reference-evaluator"
                Range = ">=1.0 <2.0" } ]
          CreatedAt = "2026-01-01T00:00:00Z"
          CreatedBy = "curator" }
      Body = payload.Body
      Functions = []
      HostFunctions = [ seasonal ]
      Sources = [ salesSource ]
      ReferenceTables =
        [ { Included = holidays
            ContentAddress = SpecificationDocument.tableAddress holidays } ]
      Criteria = None
      Routines =
        [ { Routine = ReferenceDialect.decompositionV2
            Status = RoutineValidated
            Outputs = [ { Quantity = "share"; Unit = None } ]
            VectorSetHash = Some(hex 'd') } ]
      Provenance =
        { ExplorationId = "x1"
          StateId = "s1"
          Fit = None
          ArtifactRef = None } }

/// A host holding everything the base document needs.
let completeHost: InMemoryHost =
    { HeldDialects = [ "reference-linear" ]
      HeldEvaluators =
        [ { Evaluator = "reference-evaluator"
            HeldVersion = "1.4"
            Satisfies = [ ">=1.0 <2.0" ] } ]
      HeldHostFunctions = [ seasonal ]
      HeldSources = [ { salesSource with DeclaredRows = None } ]
      HeldDerivations = [ ReferenceDialect.decompositionV2, [ ReferenceDialect.decompositionDerivation ] ] }

/// A body in an older format version of the reference dialect: a term with no transform, which
/// the current projection states explicitly.
let private olderBody =
    """{"intercept":true,"response":"sales","terms":[{"name":"price"}]}"""

let private foreignBody = """{"model":"written for something else"}"""

/// The base document with its body replaced by one stated in format version "0".
let private inFormatZero (body: string) : SpecificationDocument =
    { baseDocument with
        Body = body
        Manifest =
            { baseDocument.Manifest with
                FormatVersion = Some "0"
                SpecHash = ReferenceDialect.mint body } }

let private corruptTable: SpecificationDocument =
    { baseDocument with
        ReferenceTables =
            [ { Included =
                  { holidays with
                      TableRows = [ [ CellText "2026-12-26"; CellText "a holiday" ] ] }
                ContentAddress = SpecificationDocument.tableAddress holidays } ] }

let private otherDefinition: SpecificationDocument =
    { baseDocument with
        Routines =
            baseDocument.Routines
            |> List.map (fun r ->
                { r with
                    Routine =
                        { r.Routine with
                            DefinitionHash = hex 'c' } }) }

let private nextVersion: SpecificationDocument =
    { baseDocument with
        Manifest =
            { baseDocument.Manifest with
                DocumentVersion = "2" } }

let private holding (dialects: string list) =
    { completeHost with
        HeldDialects = dialects }

/// The vectors, each with the result codes CLAIMED for it by hand. The pinned bytes are generated
/// from the check; the claims are not, so a check that drifted cannot re-pin itself silently.
let vectors: (string * SpecificationDocument * InMemoryHost * string list) list =
    [ "recreatable", baseDocument, completeHost, [ "recreatable" ]
      "migrated", inFormatZero olderBody, completeHost, [ "migrated" ]
      "document-version-unsupported", nextVersion, holding [], [ "documentVersionUnsupported" ]
      "dialect-missing", baseDocument, holding [], [ "dialectMissing" ]
      "seam-skew", baseDocument, holding [ "reference-linear/stale-seam" ], [ "seamSkew" ]
      "format-unreadable", inFormatZero foreignBody, completeHost, [ "formatUnreadable" ]
      "evaluator-out-of-range",
      baseDocument,
      { completeHost with
          HeldEvaluators =
              [ { Evaluator = "reference-evaluator"
                  HeldVersion = "2.1"
                  Satisfies = [] } ] },
      [ "evaluatorOutOfRange" ]
      "host-function-absent",
      baseDocument,
      { completeHost with
          HeldHostFunctions = [] },
      [ "hostFunctionAbsent" ]
      "host-function-differs",
      baseDocument,
      { completeHost with
          HeldHostFunctions =
              [ { seasonal with
                    Exactness = "approximate" } ] },
      [ "hostFunctionDiffers" ]
      "source-absent", baseDocument, { completeHost with HeldSources = [] }, [ "sourceAbsent" ]
      "source-schema-differs",
      baseDocument,
      { completeHost with
          HeldSources =
              [ { salesSource with
                    Schema = List.take 1 salesSource.Schema } ] },
      [ "sourceSchemaDiffers" ]
      "source-vintage-differs",
      baseDocument,
      { completeHost with
          HeldSources =
              [ { salesSource with
                    Vintage = VintageRef "2026-W02" } ] },
      [ "sourceVintageDiffers" ]
      "reference-table-corrupt", corruptTable, completeHost, [ "referenceTableCorrupt" ]
      "routine-definition-differs", otherDefinition, completeHost, [ "routineDefinitionDiffers" ]
      "derivation-broken",
      baseDocument,
      { completeHost with
          HeldDerivations =
              [ ReferenceDialect.decompositionV2,
                [ { ReferenceDialect.decompositionDerivation with
                      Payload = "{}" } ] ] },
      [ "derivationBroken" ]
      "spec-hash-mismatch/mint-disagrees",
      baseDocument,
      holding [ "reference-linear/constant-hash" ],
      [ "specHashMismatch" ] ]

let private hostOf (h: InMemoryHost) =
    RecreateHost.inMemory ReferenceDialect.recreateBinding h

/// The corpus as this build would emit it: each vector's pinned result is the check's.
let corpus () : RecreateCorpus =
    { ReadsDocumentVersion = SpecificationDocument.documentVersion
      Cases =
        vectors
        |> List.map (fun (name, doc, host, _) ->
            { VectorName = name
              VectorDocument = doc
              VectorHost = host
              VectorExpect = RecreateResult.encode (Recreate.check (hostOf host) doc) }) }

let rendered () : string =
    Conformance.renderRecreateCorpus (corpus ())

/// Write the corpus out, LF-exact, for `--emit-corpus`.
let emit () : string =
    let path = corpusFile ()
    System.IO.File.WriteAllText(path, rendered ())
    path

let private committed () : RecreateCorpus =
    match Conformance.parseRecreateCorpus (System.IO.File.ReadAllText(corpusFile ())) with
    | Ok c -> c
    | Error m -> failtestf "the committed recreate corpus does not parse: %s" m

let private failures (results: CheckResult list) =
    results |> List.filter (fun r -> not r.Passed)

let private checkWith (host: InMemoryHost) (doc: SpecificationDocument) = Recreate.check (hostOf host) doc

let private findingsOf (r: RecreateResult) =
    match r with
    | NotRecreatable fs -> fs
    | other -> failtestf "expected findings, got %A" other

[<Tests>]
let corpusTests =
    testList
        "Recreate / corpus"
        [ test "the corpus on disk is the corpus this build would emit" {
              Expect.equal
                  (lf (System.IO.File.ReadAllText(corpusFile ())))
                  (lf (rendered ()))
                  "re-emit with `dotnet run --project tests/Fuaran.Modelling.Tests -- --emit-corpus` and commit the diff"
          }

          test "each vector produces exactly the result claimed for it by hand" {
              for name, doc, host, claim in vectors do
                  Expect.equal (RecreateResult.codes (checkWith host doc)) claim name
          }

          test "the committed corpus passes, reaching every result and every finding" {
              let results =
                  Conformance.runRecreateCorpus ReferenceDialect.recreateBinding (committed ())

              Expect.isEmpty (failures results) "every vector, the version and the coverage"
              Expect.equal (List.length (committed ()).Cases) 16 "one vector per finding, a recreatable and a migrated"
          }

          test "a moved pin is caught, naming the vector" {
              let c = committed ()

              let moved =
                  { c with
                      Cases =
                          c.Cases
                          |> List.map (fun v ->
                              if v.VectorName = "recreatable" then
                                  { v with
                                      VectorExpect = RecreateResult.encode (NotRecreatable [ SourceAbsent "sales" ]) }
                              else
                                  v) }

              let failed =
                  failures (Conformance.runRecreateCorpus ReferenceDialect.recreateBinding moved)
                  |> List.map (fun r -> r.Code, r.Case)

              Expect.contains failed (Codes.recreateDrift, "recreatable") "the drift"
              Expect.contains failed (Codes.recreateCoverage, "corpus") "and the result it no longer reaches"
          }

          test "a dialect name the host supplies no binding for is caught" {
              let c = committed ()

              let unknown =
                  { c with
                      Cases =
                          c.Cases
                          |> List.map (fun v ->
                              { v with
                                  VectorHost =
                                      { v.VectorHost with
                                          HeldDialects = [ "some-other-dialect" ] } }) }

              Expect.contains
                  (Conformance.runRecreateCorpus ReferenceDialect.recreateBinding unknown
                   |> Conformance.failedCodes)
                  Codes.recreateBindingUnknown
                  "refused rather than read as a missing dialect"
          } ]

[<Tests>]
let checkTests =
    testList
        "Recreate / the check"
        [ test "each finding names the piece and the two values that disagreed" {
              let one name =
                  let _, doc, host, _ = vectors |> List.find (fun (n, _, _, _) -> n = name)
                  findingsOf (checkWith host doc) |> List.exactlyOne

              Expect.equal
                  (one "dialect-missing")
                  (DialectMissing(ReferenceDialect.dialectId, ReferenceDialect.identity.Version))
                  "dialect"

              Expect.equal
                  (one "seam-skew")
                  (SeamSkew(ReferenceDialect.dialectId, "2.0", SeamVersion.encode SeamVersion.current))
                  "seam"

              Expect.equal
                  (one "evaluator-out-of-range")
                  (EvaluatorOutOfRange("reference-evaluator", ">=1.0 <2.0", Some "2.1"))
                  "evaluator"

              Expect.equal
                  (one "host-function-differs")
                  (HostFunctionDiffers("seasonal-adjust", "2", "exactness", "exact", "approximate"))
                  "host function"

              Expect.equal
                  (one "source-vintage-differs")
                  (SourceVintageDiffers(
                      "sales",
                      """{"$type":"vintageRef","vintage":"2026-W01"}""",
                      """{"$type":"vintageRef","vintage":"2026-W02"}"""
                  ))
                  "source vintage"

              Expect.equal
                  (one "routine-definition-differs")
                  (RoutineDefinitionDiffers(
                      "additive-decomposition",
                      "2",
                      hex 'c',
                      Some ReferenceDialect.decompositionV2.DefinitionHash
                  ))
                  "routine"

              Expect.equal
                  (one "derivation-broken")
                  (DerivationBroken(
                      "additive-decomposition",
                      "2",
                      ReferenceDialect.mint "{}",
                      ReferenceDialect.decompositionV2.DefinitionHash
                  ))
                  "derivation"

              Expect.equal
                  (one "spec-hash-mismatch/mint-disagrees")
                  (SpecHashMismatch(baseDocument.Manifest.SpecHash, "00000000"))
                  "the mutant's mint"
          }

          test "a format migration is recorded with both formats and both hashes, and is never a match" {
              let _, doc, host, _ = vectors |> List.find (fun (n, _, _, _) -> n = "migrated")

              match checkWith host doc with
              | Migrated m ->
                  Expect.equal m.FromFormatVersion (Some "0") "from"
                  Expect.equal m.ToFormatVersion (Some ReferenceDialect.formatVersion) "to"
                  Expect.equal m.FromHash (ReferenceDialect.mint olderBody) "the old hash"
                  Expect.equal m.ToHash (ReferenceDialect.mint m.Body) "the new hash is the body's"
                  Expect.notEqual m.ToHash m.FromHash "a new spec hash"
                  Expect.stringContains m.Body "\"transform\"" "the body as the current format writes it"
              | other -> failtestf "expected a migration, got %A" other
          }

          test "an unsupported document version ends the check: nothing else is asked" {
              let doc =
                  { baseDocument with
                      Manifest =
                          { baseDocument.Manifest with
                              DocumentVersion = "9" } }

              Expect.equal
                  (checkWith { completeHost with HeldSources = [] } doc)
                  (NotRecreatable [ DocumentVersionUnsupported("9", "1") ])
                  "one finding"
          }

          test "a missing dialect is not reported again as its routines or its hash" {
              let found =
                  checkWith
                      { completeHost with
                          HeldDialects = []
                          HeldSources = [] }
                      baseDocument
                  |> RecreateResult.codes

              Expect.equal found [ "dialectMissing"; "sourceAbsent" ] "the pieces, in the check's order"
          }

          test "findings are reported in the check's order, every one of them" {
              let host =
                  { completeHost with
                      HeldEvaluators = []
                      HeldHostFunctions = []
                      HeldSources = []
                      HeldDialects = [ "reference-linear/constant-hash" ] }

              Expect.equal
                  (checkWith host baseDocument |> RecreateResult.codes)
                  [ "evaluatorOutOfRange"
                    "hostFunctionAbsent"
                    "sourceAbsent"
                    "specHashMismatch" ]
                  "steps 3, 4, 5 and 8"
          }

          test "a portable document needs no host function to be recreatable" {
              let portable = { baseDocument with HostFunctions = [] }
              Expect.equal (Portability.ofDocument portable) Portable "portable"

              Expect.equal
                  (Portability.ofDocument baseDocument)
                  (RequiresHostFunctions [ "seasonal-adjust@2" ])
                  "the claim names what to register"

              Expect.equal
                  (checkWith
                      { completeHost with
                          HeldHostFunctions = [] }
                      portable)
                  Recreatable
                  "and the check agrees with the claim"
          }

          test "a record's derivation chain is read back through its predecessors" {
              let entry (r: RoutineRef) (derivation: RoutineDerivation option) : RoutineEntry =
                  { Registration =
                      { Routine = r
                        Dialects = [ ReferenceDialect.dialectId ]
                        Outputs = [ { Quantity = "share"; Unit = None } ]
                        Derivation = derivation
                        Reason = "fixture"
                        RegisteredBy = "curator"
                        RegisteredAt = "2026-01-01T00:00:00Z" }
                    Runs = []
                    Validation = None
                    Transitions = [] }

              let book =
                  { Entries =
                      [ entry ReferenceDialect.decomposition None
                        entry ReferenceDialect.decompositionV2 (Some ReferenceDialect.decompositionDerivation) ] }

              Expect.equal
                  (Recreate.derivationsFrom book ReferenceDialect.decompositionV2)
                  [ ReferenceDialect.decompositionDerivation ]
                  "v2 derives from v1"

              Expect.isEmpty (Recreate.derivationsFrom book ReferenceDialect.decomposition) "v1 derives from nothing"
          } ]

/// Every document the repository's corpora carry: the recreate vectors' and the documents the
/// specification-document corpus writes.
let private corpusDocuments () : SpecificationDocument list =
    let written =
        (Contract.documentCorpus ()).Vectors
        |> List.choose (fun v ->
            match v.Expect with
            | Writes(bytes, _) ->
                match SpecificationDocument.parse bytes with
                | Ok d -> Some d
                | Error m -> failtestf "a corpus document does not parse: %s" m
            | _ -> None)

    (vectors |> List.map (fun (_, d, _, _) -> d)) @ written

[<Tests>]
let viewTests =
    testList
        "Recreate / the readable view"
        [ test "every corpus document renders, its address in the header and its requirements flagged first" {
              let documents = corpusDocuments ()
              Expect.isGreaterThan (List.length documents) 20 "the corpora carry documents"

              for d in documents do
                  let lines =
                      (Seam.view ReferenceDialect.dialect d |> ReadableView.toText).Split '\n'
                      |> List.ofArray

                  Expect.equal
                      (List.head lines)
                      ("# modelSpecification " + SpecificationDocument.address d)
                      "the header carries the content address"

                  let flagged = lines |> List.skip 1 |> List.takeWhile (fun l -> l.StartsWith "! ")

                  Expect.equal
                      (List.length flagged)
                      (List.length d.HostFunctions)
                      "one flag per host function, right after the header"
          }

          test "the reference dialect renders its body; a body it cannot render is shown as written" {
              let view = Seam.view ReferenceDialect.dialect baseDocument
              let titles = view.Sections |> List.map (fun s -> s.Title)

              Expect.contains titles "Body: Linear form" "rendered through the dialect"

              Expect.equal
                  titles
                  [ "Manifest"
                    "Portability"
                    "Body: Linear form"
                    "Host functions"
                    "Sources"
                    "Reference tables"
                    "Routines"
                    "Provenance" ]
                  "the manager's sections around the dialect's"

              let stale = Seam.view (ReferenceDialect.mutant StaleSeam) baseDocument

              Expect.exists
                  stale.Sections
                  (fun s -> s.Title = "Body" && List.contains baseDocument.Body s.Lines)
                  "a dialect this host cannot run is not asked; the body is shown as written"
          }

          test "the view states what the document says and judges nothing" {
              let text = Seam.view ReferenceDialect.dialect baseDocument |> ReadableView.toText

              for word in [ "recreatable"; "pass"; "fail"; "valid " ] do
                  Expect.isFalse (text.Contains word) ("no verdict: " + word)

              Expect.stringContains text "requires host functions: seasonal-adjust@2" "the portability claim"
          }

          test "the readable body is the seam's twelfth obligation, optional, at 1.6" {
              Expect.equal (SeamVersion.encode SeamVersion.current) "1.6" "seam"

              Expect.isTrue (box ReferenceDialect.dialect :? IReadableBody) "the reference dialect binds it"
          }

          test "the reference corpus exercises the readable body; a declining dialect passes visibly" {
              let reference =
                  match
                      Conformance.parseCorpus (
                          System.IO.File.ReadAllText(
                              System.IO.Path.Combine(CorpusFixtures.repoRoot (), "conformance/reference-linear.json")
                          )
                      )
                  with
                  | Ok c -> c
                  | Error m -> failtestf "the reference corpus does not parse: %s" m

              let rendered =
                  Conformance.run ReferenceDialect.dialect reference
                  |> List.filter (fun r -> r.Family = "render")

              Expect.isNonEmpty rendered "render checks ran"
              Expect.all rendered (fun r -> r.Passed) "and passed"
              Expect.exists rendered (fun r -> r.Code = Codes.renderNondeterministic) "determinism is checked"

              let declined =
                  Conformance.run Fuaran.Modelling.Compute.ComputeDialect.dialect ComputeCorpusFixtures.corpus
                  |> List.filter (fun r -> r.Family = "render")

              Expect.equal
                  (declined |> List.map (fun r -> r.Code, r.Passed))
                  [ Codes.renderDeclined, true ]
                  "the Compute dialect declines, and the family reports a pass rather than vanishing"
          } ]
