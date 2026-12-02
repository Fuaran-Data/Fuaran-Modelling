// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.SpecificationDocumentTests

open Expecto
open Fuaran.Modelling
open Fuaran.Modelling.DialectSeam

// ============================================================================
//  The model specification document (D47): its corpus on disk, the writer
//  against it, the manager's refusals, and the seam's optional ninth
//  obligation through the reference dialect and through a dialect that
//  declines it.
// ============================================================================

/// Where the document corpus lives, relative to the repository root.
let corpusPath = "conformance/specification-document.json"

let corpusFile () =
    System.IO.Path.Combine(CorpusFixtures.repoRoot (), corpusPath)

/// The corpus as this build would write it.
let rendered () : string =
    Contract.renderDocumentCorpus (Contract.documentCorpus ())

/// Write the corpus out, LF-exact, for `--emit-corpus`.
let emit () : string =
    let path = corpusFile ()
    System.IO.File.WriteAllText(path, rendered ())
    path

let private lf (s: string) = s.Replace("\r\n", "\n")

let private committed () : DocumentCorpus =
    match Contract.parseDocumentCorpus (System.IO.File.ReadAllText(corpusFile ())) with
    | Ok c -> c
    | Error m -> failtestf "the committed document corpus does not parse: %s" m

let private failures (results: LawResult list) =
    results |> List.filter (fun r -> not r.Passed)

let private record = Contract.documentRecord

let private fitOf (state: StateId) =
    record.States.[state].Outcomes |> List.head |> (fun o -> o.Key)

let private documentOf (d: IDialect<'Spec>) (state: StateId) (fit: CompositeKey option) =
    Seam.document d record "x1" state fit "curator" "2026-01-01T00:00:00Z"

/// The document record's root, re-seeded with a payload the reference dialect projected, so
/// the dialect is asked about a body it wrote.
let private referenceRecord () =
    let spec =
        match ReferenceDialect.import CorpusFixtures.fullSource with
        | Ok o -> o.Spec
        | Error f -> failtestf "the fixture source does not import: %s" (ImportFailure.describe f)

    match ReferenceDialect.project spec with
    | Error f -> failtestf "the fixture source does not project: %A" f
    | Ok payload ->
        match
            Reducer.apply
                (Seed
                    { StateId = "r1"
                      Label = "root"
                      Payload = payload })
                Exploration.empty
        with
        | Ok e -> e
        | Error r -> failtestf "the seed does not fold: %s" (Rejection.describe r)

[<Tests>]
let corpusTests =
    testList
        "Specification document / corpus"
        [ test "the corpus on disk is the corpus this build would emit" {
              Expect.equal
                  (lf (System.IO.File.ReadAllText(corpusFile ())))
                  (lf (rendered ()))
                  "re-emit with `dotnet run --project tests/Fuaran.Modelling.Tests -- --emit-corpus` and commit the diff"
          }

          test "the committed corpus passes against this build" {
              let results = Contract.runDocumentCorpus (committed ())
              Expect.isEmpty (failures results) "every vector, the coverage gates and the caps"
              Expect.isGreaterThan (List.length results) 15 "and the run checked something"
          }

          test "a moved pin is caught" {
              let c = committed ()

              let movedBody =
                  { c with
                      Vectors =
                          c.Vectors
                          |> List.map (fun v ->
                              match v.Expect with
                              | Writes(bytes, address) when v.Vector = "minimal" ->
                                  { v with
                                      Expect = Writes(bytes.Replace("curator", "someone"), address) }
                              | _ -> v) }

              let failed =
                  failures (Contract.runDocumentCorpus movedBody) |> List.map (fun r -> r.Law)

              Expect.contains failed "document/minimal" "the drift names the vector"
          }

          test "a refusal claimed wrongly is caught" {
              let c = committed ()

              let wrong =
                  { c with
                      Vectors =
                          c.Vectors
                          |> List.map (fun v ->
                              if v.Vector = "refused/source-without-schema" then
                                  { v with
                                      Expect = Refuses [ "duplicateEntry" ] }
                              else
                                  v) }

              let failed =
                  failures (Contract.runDocumentCorpus wrong) |> List.map (fun r -> r.Law)

              Expect.contains failed "document/refused/source-without-schema" "the vector fails"
          }

          test "a corpus missing a refusal or a member family fails its coverage gate" {
              let c = committed ()

              let thin =
                  { c with
                      Vectors =
                          c.Vectors
                          |> List.filter (fun v ->
                              v.Vector <> "refused/document-over-cap" && v.Vector <> "every-member") }

              let failed = failures (Contract.runDocumentCorpus thin) |> List.map (fun r -> r.Law)
              Expect.contains failed "document/coverage/refusals" "a refusal nobody exercises"
              Expect.contains failed "document/coverage/members" "and member families nobody exercises"
          }

          test "the corpus pins the caps as ruled" {
              let c = committed ()
              Expect.equal c.RuledCaps.CellsPerTable 10000 "10,000 cells per table"
              Expect.equal c.RuledCaps.BytesPerDocument 1048576 "1 MiB per document"
          } ]

[<Tests>]
let writerTests =
    testList
        "Specification document / writer"
        [ test "the minimal document carries the manifest, the body and the provenance, and nothing else" {
              match SpecificationDocument.write record (Contract.documentCorpus().Vectors.Head.Request) with
              | Error rs -> failtestf "refused: %A" rs
              | Ok doc ->
                  let bytes = SpecificationDocument.render doc

                  Expect.equal
                      bytes
                      "{\"body\":\"{\\\"x\\\":0}\",\"kind\":\"modelSpecification\",\"manifest\":{\"createdAt\":\"2026-01-01T00:00:00Z\",\"createdBy\":\"curator\",\"dialect\":\"reference\",\"dialectVersion\":\"1\",\"documentVersion\":\"1\",\"format\":\"json\",\"specHash\":\"h1\",\"specHashAlgorithm\":\"canonical-json-sha256-v1\"},\"provenance\":{\"explorationId\":\"x1\",\"stateId\":\"s1\"}}"
                      "the bytes, every empty member absent"
          }

          test "the address is a content address over the canonical bytes, and none of the other three digests" {
              match SpecificationDocument.write record (Contract.documentCorpus().Vectors.Head.Request) with
              | Error rs -> failtestf "refused: %A" rs
              | Ok doc ->
                  let address = SpecificationDocument.address doc

                  let expected =
                      "sha256:"
                      + (System.Text.Encoding.UTF8.GetBytes(SpecificationDocument.render doc)
                         |> System.Security.Cryptography.SHA256.HashData
                         |> Array.map (fun b -> b.ToString "x2")
                         |> String.concat "")

                  Expect.equal address expected "SHA-256 over the canonical bytes"
                  Expect.notEqual address doc.Manifest.SpecHash "not the spec hash"
          }

          test "two documents of one specification with different provenance are two documents" {
              let write fit =
                  SpecificationDocument.write
                      record
                      { (Contract.documentCorpus().Vectors.Head.Request) with
                          Fit = fit }

              match write None, write (Some(fitOf "s1")) with
              | Ok a, Ok b ->
                  Expect.equal a.Manifest.SpecHash b.Manifest.SpecHash "one specification"
                  Expect.notEqual (SpecificationDocument.address a) (SpecificationDocument.address b) "two addresses"
              | other -> failtestf "refused: %A" other
          }

          test "the judged fit carries the set that judged it, with its hash" {
              match
                  SpecificationDocument.write
                      record
                      { (Contract.documentCorpus().Vectors.Head.Request) with
                          Fit = Some(fitOf "s1") }
              with
              | Error rs -> failtestf "refused: %A" rs
              | Ok doc ->
                  match doc.Criteria with
                  | Some r -> Expect.equal r.Hash (Criteria.hash r.Criteria) "the registered set, by its hash"
                  | None -> failtest "the judged fit's criteria are missing"

                  Expect.equal doc.Provenance.ArtifactRef (Some "ref:abcd1234") "and the outcome's artifact reference"
          }

          test "an unjudged fit carries no criteria, and an outcome with no artifact carries no reference" {
              match
                  SpecificationDocument.write
                      record
                      { (Contract.documentCorpus().Vectors.Head.Request) with
                          DescribedState = "s2"
                          Fit = Some(fitOf "s2") }
              with
              | Error rs -> failtestf "refused: %A" rs
              | Ok doc ->
                  Expect.isNone doc.Criteria "no set judged it"
                  Expect.isNone doc.Provenance.ArtifactRef "no artifact was retained"
          }

          test "a reference table's address is over its columns and rows, not its name" {
              let t =
                  { TableName = "a"
                    Columns =
                      [ { ColumnName = "c"
                          ColumnType = "text"
                          Unit = None } ]
                    TableRows = [ [ CellText "x" ] ] }

              Expect.equal
                  (SpecificationDocument.tableAddress t)
                  (SpecificationDocument.tableAddress { t with TableName = "b" })
                  "the name is the table's role"

              Expect.notEqual
                  (SpecificationDocument.tableAddress t)
                  (SpecificationDocument.tableAddress
                      { t with
                          TableRows = [ [ CellText "y" ] ] })
                  "the rows are its content"
          }

          test "a document over the ruled byte cap is refused, never truncated" {
              let big = String.replicate 1048576 "a"

              let e =
                  match
                      Reducer.apply
                          (Seed
                              { StateId = "big"
                                Label = "big"
                                Payload =
                                  { Dialect = "reference"
                                    Format = "json"
                                    Body = big
                                    SpecHash = "h" } })
                          Exploration.empty
                  with
                  | Ok e -> e
                  | Error r -> failtestf "%s" (Rejection.describe r)

              match
                  SpecificationDocument.write
                      e
                      { (Contract.documentCorpus().Vectors.Head.Request) with
                          DescribedState = "big" }
              with
              | Error [ DocumentOverCap(bytes, cap) ] ->
                  Expect.isGreaterThan bytes cap "over"
                  Expect.equal cap 1048576 "the ruled cap"
              | other -> failtestf "expected the byte cap's refusal, got %A" other
          }

          test "every refusal is described, and its code is distinct" {
              let all =
                  [ StateNotRecorded "s"
                    FitNotRecorded("s", fitOf "s1")
                    ManifestDisagrees("dialect", "a", "b")
                    SourceWithoutSchema "r"
                    HostReferenceUndeclared("h", "1")
                    ReferenceTableOverCap("t", 2, 1)
                    ReferenceTableRagged("t", 0, 1, 2)
                    DocumentOverCap(2, 1)
                    DuplicateEntry("sources", "r")
                    DescriptionUnavailable "why" ]

              Expect.equal
                  (all |> List.map DocumentRefusal.code |> List.distinct |> List.length)
                  (List.length all)
                  "distinct codes"

              for r in all do
                  Expect.isNotEmpty (DocumentRefusal.describe r) "described"
          }

          test "the description round-trips through its codec" {
              let text = SpecificationDocument.renderDescription Contract.documentDescription

              match
                  Fuaran.Core.Json.parse text
                  |> Result.bind SpecificationDocument.decodeDescription
              with
              | Ok back -> Expect.equal back Contract.documentDescription "the same description"
              | Error m -> failtestf "%s" m

              Expect.equal
                  (SpecificationDocument.renderDescription ModelDescription.empty)
                  "{}"
                  "the empty description is the empty object"
          } ]

[<Tests>]
let seamTests =
    testList
        "Specification document / the ninth obligation"
        [ test "the ninth obligation arrived at 1.3, a minor" {
              Expect.equal SeamVersion.current.Major 1 "a minor: the obligation is optional"
              Expect.isGreaterThanOrEqual SeamVersion.current.Minor 3 "the seam carries it from 1.3"
          }

          test "the reference dialect describes its format version and nothing else" {
              let e = referenceRecord ()

              match Seam.document ReferenceDialect.dialect e "x1" "r1" None "curator" "t" with
              | Error rs -> failtestf "refused: %A" rs
              | Ok doc ->
                  Expect.equal doc.Manifest.FormatVersion (Some ReferenceDialect.formatVersion) "its format version"
                  Expect.equal doc.Manifest.Dialect ReferenceDialect.dialectId "its id"
                  Expect.equal doc.Manifest.SpecHashAlgorithm ReferenceDialect.specHashAlgorithm "its minting rule"
                  Expect.isEmpty doc.Sources "no source"
                  Expect.isEmpty doc.HostFunctions "no host function"
                  Expect.isEmpty doc.ReferenceTables "no table"
          }

          test "a payload the dialect did not write is refused on the manifest, without asking the dialect" {
              // The document record's states carry another dialect's tags.
              match documentOf ReferenceDialect.dialect "s1" None with
              | Error rs ->
                  Expect.isTrue
                      (rs
                       |> List.forall (function
                           | ManifestDisagrees _ -> true
                           | _ -> false))
                      (sprintf "only the manifest disagrees: %A" rs)
              | Ok _ -> failtest "a foreign payload was documented"
          }

          test "a description the dialect cannot give is a named refusal" {
              let e = referenceRecord ()

              let refusing =
                  { new IDialect<ReferenceSpec> with
                      member _.Identity = ReferenceDialect.identity
                      member _.Vocabulary = ReferenceDialect.dialect.Vocabulary
                      member _.Validate s = ReferenceDialect.validate s
                      member _.Project s = ReferenceDialect.project s
                      member _.Mint b = ReferenceDialect.mint b
                      member _.Import t = ReferenceDialect.import t
                      member _.DefaultGates = ReferenceDialect.defaultGates
                      member _.PackKinds = ReferenceDialect.packKinds
                      member _.ApplyPack p s = ReferenceDialect.applyPack p s
                    interface IModelDescription with
                        member _.Describe _ = Error "unreadable" }

              match Seam.document refusing e "x1" "r1" None "curator" "t" with
              | Error [ DescriptionUnavailable reason ] -> Expect.equal reason "unreadable" "the dialect's reason"
              | other -> failtestf "expected the description's refusal, got %A" other
          }

          test "a dialect that declines the obligation describes the empty description, and conforms" {
              let declining =
                  { new IDialect<ReferenceSpec> with
                      member _.Identity = ReferenceDialect.identity
                      member _.Vocabulary = ReferenceDialect.dialect.Vocabulary
                      member _.Validate s = ReferenceDialect.validate s
                      member _.Project s = ReferenceDialect.project s
                      member _.Mint b = ReferenceDialect.mint b
                      member _.Import t = ReferenceDialect.import t
                      member _.DefaultGates = ReferenceDialect.defaultGates
                      member _.PackKinds = ReferenceDialect.packKinds
                      member _.ApplyPack p s = ReferenceDialect.applyPack p s }

              let payload =
                  { Dialect = ReferenceDialect.dialectId
                    Format = ReferenceDialect.payloadFormat
                    Body = "{}"
                    SpecHash = "h" }

              Expect.equal (Seam.describe declining payload) (Ok ModelDescription.empty) "the empty description"

              let corpus =
                  match Conformance.parseCorpus (System.IO.File.ReadAllText(CorpusFixtures.corpusFile ())) with
                  | Ok c -> c
                  | Error m -> failtestf "%s" m

              let describe =
                  Conformance.run declining corpus |> List.filter (fun r -> r.Family = "describe")

              Expect.equal
                  (describe |> List.map (fun r -> r.Code, r.Passed))
                  [ Codes.describeEmpty, true ]
                  "a visible pass"

              // And its document is the document of a body that needs nothing: the same bytes.
              let e = referenceRecord ()

              match
                  Seam.document declining e "x1" "r1" None "curator" "t",
                  SpecificationDocument.write
                      e
                      { DescribedState = "r1"
                        Exploration = "x1"
                        Fit = None
                        Stamp = Seam.stamp declining
                        Description = ModelDescription.empty
                        CreatedBy = "curator"
                        CreatedAt = "t" }
              with
              | Ok a, Ok b ->
                  Expect.equal (SpecificationDocument.render a) (SpecificationDocument.render b) "one set of bytes"
              | other -> failtestf "refused: %A" other
          }

          test "the Compute dialect declines the obligation and conforms visibly" {
              let payload =
                  { Dialect = "x"
                    Format = "y"
                    Body = "{}"
                    SpecHash = "h" }

              Expect.equal
                  (Seam.describe Fuaran.Modelling.Compute.ComputeDialect.dialect payload)
                  (Ok ModelDescription.empty)
                  "the empty description"
          }

          test "a description naming an unrequired host function goes red in the harness" {
              let corpus =
                  match Conformance.parseCorpus (System.IO.File.ReadAllText(CorpusFixtures.corpusFile ())) with
                  | Ok c -> c
                  | Error m -> failtestf "%s" m

              let failed =
                  Conformance.run (ReferenceDialect.mutant UnrequiredHostReference) corpus
                  |> Conformance.failedCodes

              Expect.equal failed [ Codes.describeRefused ] "the description's refusal, and nothing else"
          } ]
