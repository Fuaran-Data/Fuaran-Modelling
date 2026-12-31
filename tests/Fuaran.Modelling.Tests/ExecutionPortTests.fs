// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.ExecutionPortTests

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.Execution

// ============================================================================
//  The port, its reference implementation, and the bridge into the decision
//  record.
//
//  The acceptance this suite is written for: the manager runs a full scripted
//  exploration against the in-memory backend, with every outcome reaching a
//  branch THROUGH THE PORT — no side door, no synthesised snapshot, no test
//  helper that annotates a branch with something the executor never produced.
// ============================================================================

let private instant = "2026-01-01T00:00:00+00:00"

let private panel = ReferenceExecutor.vintage "quarterly-panel" 7
let private holdout = ReferenceExecutor.vintage "quarterly-holdout" 2

let private config: ReferenceExecutorConfig =
    { ProviderId = "reference-linear"
      ProviderVersion = "1.4.0"
      ProviderKinds = [ "reference-linear" ]
      Vintages = [ panel; holdout ]
      Instant = instant
      Quota = Some 100000.0
      DiagnosticUnits = Map.empty }

let private executor () = ReferenceExecutor.create config

let private bridgeConfig: BridgeConfig =
    { ProviderKind = "reference-linear"
      SpecHashAlgorithm = Minting.algorithmId
      BatchPrefix = "manager" }

/// A payload and the hash a conformant submitter mints for it. Minted rather than
/// invented, so that nothing in this suite carries a hash the rule would refuse.
let private minted (body: string) : Fuaran.Modelling.SpecPayload =
    match Minting.mint body with
    | Error refusal -> failwithf "the fixture payload is not mintable: %s" (Minting.describeRefusal refusal)
    | Ok hash ->
        { Dialect = "reference"
          Format = "json"
          Body = body
          SpecHash = hash }

let private wireSubmission (body: string) (gates: Gate list) : FitSubmission =
    let payload = minted body

    { Vintage = { panel with ContentRef = None }
      SpecPayload = payload.Body
      SpecHash = payload.SpecHash
      SpecHashAlgorithm = Minting.algorithmId
      ProviderKind = "reference-linear"
      Seed = 20260720L
      Gates = gates
      SubmitterClass = SubmitterHuman }

/// An executor that has fitted `count` specifications, submitted one at a time in one batch.
let private filled (batchId: string) (count: int) : IModelExecutionBackend =
    let port = executor ()

    for i in 1..count do
        Port.submitOne port batchId (wireSubmission (sprintf "{\"family\":\"linear\",\"i\":%d}" i) [])
        |> ignore

    port

/// A gate the reference executor's deterministic diagnostic always clears, and one it
/// never does. Both are derived from what the executor actually produces rather than
/// guessed, because a gate fixture that happens to pass teaches nothing.
let private alwaysPasses (specHash: string) (name: string) : Gate =
    { Name = name
      Threshold = ReferenceExecutor.diagnostic specHash name
      Unit = None
      Direction = AtLeast }

/// An executor whose provider reports one diagnostic in kilograms (§5.3's gate rule).
let private unitExecutor () =
    ReferenceExecutor.create
        { config with
            DiagnosticUnits = Map.ofList [ "rmse", "kg" ] }

let private neverPasses (specHash: string) (name: string) : Gate =
    { Name = name
      Threshold = ReferenceExecutor.diagnostic specHash name + 0.5
      Unit = None
      Direction = AtLeast }

[<Tests>]
let mirrorTierTests =
    testList
        "Execution / the mirror tier stays a mirror"
        [ test "no file above the bridge takes the substrate's own wire model" {
              // The pinned-snapshot posture, made checkable rather than remembered. The
              // mirror models a FOREIGN specification, and the substrate's canonical wire
              // discipline differs from it in member ordering, string escaping, real
              // formatting and the existence of null — four silent, hash-changing
              // divergences. Borrowing it would make the mirror a translation.
              let root =
                  System.IO.Path.Combine(SpecCorpus.repoRoot (), "src", "Fuaran.Modelling.Execution")

              let mirrorTier =
                  [ "Mirror.fs"
                    "Canonical.fs"
                    "Codec.fs"
                    "Port.fs"
                    "Reference.fs"
                    "Conformance.fs" ]

              for file in mirrorTier do
                  let path = System.IO.Path.Combine(root, file)
                  Expect.isTrue (System.IO.File.Exists path) ("the mirror tier still contains " + file)
                  let text = System.IO.File.ReadAllText path

                  Expect.isFalse
                      (text.Contains "open Fuaran.Core")
                      (file
                       + " opens Fuaran.Core; the mirror tier is FSharp.Core and the BCL only — the bridge is where the substrate's types enter")

                  // One qualified reference is admitted, and only one (D39): the unit algebra,
                  // which the specification's unit-text rule reads and which has no wire of its
                  // own to borrow. Anything else reached by a qualified name would be the
                  // substrate's wire model arriving by a side door.
                  let qualified =
                      System.Text.RegularExpressions.Regex.Matches(text, @"Fuaran\.Core\.[A-Za-z]+")
                      |> Seq.map (fun m -> m.Value)
                      |> Seq.distinct
                      |> List.ofSeq

                  for reference in qualified do
                      Expect.equal
                          reference
                          "Fuaran.Core.Unit"
                          (file
                           + " reaches "
                           + reference
                           + "; the mirror tier admits the unit algebra and nothing else")
          }

          test "the canonical real encoder follows the ECMAScript layout, not the .NET one" {
              // The divergence that would otherwise be invisible until a digest
              // disagreed across two parties, with nothing in either record saying why.
              Expect.equal (Canonical.real 1e-7) "1e-7" "a small value keeps its exponent"
              Expect.equal (Canonical.real 1e21) "1e+21" "and so does a large one"
              Expect.equal (Canonical.real 1e3) "1000" "an exponent that fits becomes its shortest decimal"
              Expect.equal (Canonical.real 1.50) "1.5" "a trailing zero is dropped"
              Expect.equal (Canonical.real -0.0) "0" "negative zero collapses"
              Expect.equal (Canonical.real 42.0) "42" "an integral real has no decimal point"
              Expect.equal (Canonical.real -0.0025) "-0.0025" "and a small negative keeps its digits"
          }

          test "64-bit integers carry an explicit sign, including zero" {
              Expect.equal (Canonical.int64Text 0L) "+0" "zero is signed"
              Expect.equal (Canonical.int64Text -1L) "-1" "and so is a negative"
              Expect.equal (Canonical.int64Text 9007199254740993L) "+9007199254740993" "beyond exact double range"

              Expect.equal
                  (Canonical.tryParseInt64Text "+9007199254740993")
                  (Ok 9007199254740993L)
                  "and it reads back exactly"

              Expect.isError (Canonical.tryParseInt64Text "20260720") "a bare decimal is a different encoding"
          }

          test "the minting rule refuses what it cannot mint deterministically" {
              Expect.isError (Minting.mint "{\"a\":1,\"a\":2}") "duplicate members have no deterministic ordering"
              Expect.isError (Minting.mint "not json") "a rendering that is not JSON is outside the domain"

              Expect.isError
                  (Minting.mint "{\"id\":9007199254740993}")
                  "a number beyond exact double range is rendered as a string instead"

              Expect.isOk (Minting.mint "{\"id\":\"9007199254740993\"}") "which is the shape the rule requires"
          }

          test "two authoring orders of one specification mint one hash" {
              // §4.2 rule 3, made observable — and the property the composite key rests
              // on, since nothing at the seam is permitted to verify it.
              let a =
                  "{\"family\":\"linear\",\"prior\":{\"scale\":2.5},\"terms\":[\"price\",\"promotion\"]}"

              let b =
                  "{ \"terms\" : [ \"price\", \"promotion\" ],\n  \"prior\": {\"scale\":2.5},\n\"family\":\"linear\" }"

              Expect.notEqual a b "the two renderings genuinely differ"
              Expect.equal (Minting.mint a) (Minting.mint b) "but they are one specification"

              let permuted =
                  "{\"family\":\"linear\",\"prior\":{\"scale\":2.5},\"terms\":[\"promotion\",\"price\"]}"

              Expect.notEqual
                  (Minting.mint a)
                  (Minting.mint permuted)
                  "an array's order is data, so permuting it is a different specification"
          } ]

[<Tests>]
let referenceExecutorTests =
    testList
        "Execution / the reference executor"
        [ test "a batch of fits comes back as a receipt that accounts for every item" {
              let port = executor ()
              let s = wireSubmission "{\"family\":\"linear\"}" []

              let batch =
                  { BatchId = "batch-1"
                    Submissions =
                      [ s
                        { s with Seed = -1L }
                        { s with
                            ProviderKind = "hierarchical-bayes" } ] }

              match port.SubmitFits batch with
              | Error refusal -> failtestf "the batch was refused: %s" (Refusal.describe refusal)
              | Ok receipt ->
                  Expect.equal receipt.ItemCount 3 "the receipt echoes what it was given"
                  Expect.isTrue (Port.receiptIsTotal receipt) "accepted and rejected partition the indices exactly"
                  Expect.equal (List.length receipt.Accepted) 2 "two items were taken"

                  match receipt.Rejected with
                  | [ item ] ->
                      Expect.equal item.Index 2 "the third item is the one that was refused"

                      match item.Reason with
                      | UnknownProvider(kind, known) ->
                          Expect.equal kind "hierarchical-bayes" "the refusal names what was asked for"
                          Expect.contains known "reference-linear" "and what IS available, so a submitter can re-aim"
                      | other -> failtestf "expected an unknown-provider refusal, got %s" (Refusal.describe other)
                  | other -> failtestf "expected exactly one rejection, got %d" (List.length other)
          }

          test "partial acceptance is data — a bad item never refuses the whole batch" {
              let port = executor ()
              let s = wireSubmission "{\"family\":\"linear\"}" []

              let batch =
                  { BatchId = "batch-2"
                    Submissions =
                      [ { s with
                            ProviderKind = "hierarchical-bayes" }
                        s ] }

              match port.SubmitFits batch with
              | Error refusal -> failtestf "the batch was refused whole: %s" (Refusal.describe refusal)
              | Ok receipt ->
                  Expect.equal (List.length receipt.Accepted) 1 "the good item was still taken"
                  Expect.equal (List.length receipt.Rejected) 1 "and the bad one reported"
          }

          test "an empty batch IS refused whole — a receipt for nothing says nothing" {
              let port = executor ()

              match
                  port.SubmitFits
                      { BatchId = "batch-3"
                        Submissions = [] }
              with
              | Ok _ -> failtest "an empty batch produced a receipt"
              | Error refusal ->
                  Expect.equal (Refusal.wireClass refusal) "invalidSubmission" "refused as an invalid submission"
          }

          test "gate verdicts are computed from the thresholds the submitter declared" {
              let port = executor ()
              let payload = minted "{\"family\":\"linear\",\"terms\":[\"price\"]}"

              let submission =
                  { wireSubmission payload.Body [] with
                      SpecHash = payload.SpecHash
                      Gates =
                          [ alwaysPasses payload.SpecHash "coverage"
                            neverPasses payload.SpecHash "r-squared" ] }

              match Port.submitOne port "batch-gates" submission with
              | Error refusal -> failtestf "refused: %s" (Refusal.describe refusal)
              | Ok _ ->
                  match
                      port.GetOutcomes
                          { SpecHashes = [ payload.SpecHash ]
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first 10 }
                  with
                  | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)
                  | Ok page ->
                      match page.Outcomes with
                      | [ outcome ] ->
                          let byName =
                              outcome.GateVerdicts |> List.map (fun v -> v.Name, v.Passed) |> Map.ofList

                          Expect.equal
                              (Map.tryFind "coverage" byName)
                              (Some true)
                              "the gate at the observed value holds"

                          Expect.equal (Map.tryFind "r-squared" byName) (Some false) "the one above it does not"

                          Expect.equal
                              outcome.Status
                              "failed"
                              "a fit that did not clear its gates is registered as failed"

                          Expect.isNone outcome.ArtifactRef "and retains no artifact — but is registered anyway"
                      | other -> failtestf "expected one outcome, got %d" (List.length other)
          }

          test "the same submission twice is the same fit, addressed identically" {
              // §4.3 consequence 1 — re-fitting with the same five values is the same
              // fit, so the registry holds one outcome and not two.
              let port = executor ()
              let s = wireSubmission "{\"family\":\"linear\"}" []

              Port.submitOne port "batch-a" s |> ignore
              Port.submitOne port "batch-b" s |> ignore

              match
                  port.GetOutcomes
                      { SpecHashes = []
                        Vintages = []
                        Statuses = []
                        BatchId = None
                        Page = Page.first 10 }
              with
              | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)
              | Ok page -> Expect.equal (List.length page.Outcomes) 1 "one fit, recorded once"
          }

          test "changing any component of the key is a different fit" {
              let port = executor ()
              let s = wireSubmission "{\"family\":\"linear\"}" []

              Port.submitOne port "batch-a" s |> ignore
              Port.submitOne port "batch-a" { s with Seed = 1L } |> ignore

              Port.submitOne
                  port
                  "batch-a"
                  { s with
                      Vintage = { holdout with ContentRef = None } }
              |> ignore

              match
                  port.GetOutcomes
                      { SpecHashes = []
                        Vintages = []
                        Statuses = []
                        BatchId = None
                        Page = Page.first 10 }
              with
              | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)
              | Ok page ->
                  Expect.equal (List.length page.Outcomes) 3 "three different fits"

                  Expect.equal
                      (page.Outcomes
                       |> List.map (fun o -> o.CompositeKeyHash)
                       |> List.distinct
                       |> List.length)
                      3
                      "with three distinct addresses"
          }

          test "paging is deterministic, ordered, and total" {
              let port = filled "batch-page" 7

              let query =
                  { SpecHashes = []
                    Vintages = []
                    Statuses = []
                    BatchId = None
                    Page = Page.first 3 }

              match Port.readAll port 10 query with
              | Error refusal -> failtestf "paging was refused: %s" (Refusal.describe refusal)
              | Ok outcomes ->
                  Expect.equal (List.length outcomes) 7 "every outcome was read"

                  Expect.equal
                      (outcomes |> List.map (fun o -> o.CompositeKeyHash))
                      (outcomes
                       |> List.map (fun o -> o.CompositeKeyHash)
                       |> List.sortWith (fun a b -> System.String.CompareOrdinal(a, b)))
                      "ordered by an address that exists before the outcome is stored"

                  Expect.equal
                      (outcomes |> List.distinctBy (fun o -> o.CompositeKeyHash) |> List.length)
                      7
                      "with nothing repeated across the page boundary"
          }

          test "an unusable cursor is refused, never restarted from the beginning" {
              // A silent restart turns a paging loop into an infinite one, and the caller
              // has no way to tell that it happened.
              let port = executor ()

              Port.submitOne port "batch-cursor" (wireSubmission "{\"family\":\"linear\"}" [])
              |> ignore

              let query =
                  { SpecHashes = []
                    Vintages = []
                    Statuses = []
                    BatchId = None
                    Page =
                      { Cursor = Some "not-a-cursor-this-executor-issued"
                        Limit = 10 } }

              match port.GetOutcomes query with
              | Ok _ -> failtest "an unrecognised cursor was silently accepted"
              | Error refusal -> Expect.equal (Refusal.wireClass refusal) "invalidQuery" "refused as an invalid query"
          }

          test "a cursor this executor would write is refused until the executor issues it" {
              // D68 — the text is exactly what this executor would write, so what refuses it
              // is that it was never handed out, and nothing about how it reads.
              let port = filled "batch-built" 3

              let query page =
                  { SpecHashes = []
                    Vintages = []
                    Statuses = []
                    BatchId = None
                    Page = page }

              let keys (page: OutcomePage) =
                  page.Outcomes |> List.map (fun o -> o.CompositeKeyHash)

              let all =
                  match port.GetOutcomes(query (Page.first 10)) with
                  | Ok page -> keys page
                  | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)

              // Another executor holding the same outcomes writes it.
              let built =
                  match (filled "batch-built" 3).GetOutcomes(query (Page.first 1)) with
                  | Ok { NextCursor = Some cursor } -> cursor
                  | other -> failtestf "expected a page with more to read, got %A" other

              let from cursor = { Cursor = Some cursor; Limit = 10 }

              let refused what answer =
                  match answer with
                  | Ok _ -> failtestf "%s paged from a cursor the executor never issued" what
                  | Error refusal -> Expect.equal (Refusal.wireClass refusal) "invalidQuery" what

              refused "outcomes" (port.GetOutcomes(query (from built)) |> Result.map ignore)

              refused
                  "artifacts"
                  (port.QueryArtifacts
                      { ArtifactKeyHashes = []
                        Page = from built }
                   |> Result.map ignore)

              match port.GetOutcomes(query (Page.first 1)) with
              | Error refusal -> failtestf "the first page was refused: %s" (Refusal.describe refusal)
              | Ok first -> Expect.equal first.NextCursor (Some built) "the executor issues that very text"

              // An issued cursor is good for as long as the executor is, not for one use.
              for _ in 1..2 do
                  match port.GetOutcomes(query (from built)) with
                  | Error refusal -> failtestf "an issued cursor was refused: %s" (Refusal.describe refusal)
                  | Ok rest -> Expect.equal (keys rest) (List.tail all) "and pages from where it left off"

              refused "another executor" ((executor ()).GetOutcomes(query (from built)) |> Result.map ignore)
          }

          test "an issued cursor pages the query it was issued for, at any limit, and no other" {
              // D73 — what moves is never the answer: every query here matches the position the
              // cursor names, so an executor that went by the position alone would page them all.
              let port = filled "batch-tied" 3

              let hashes, vintages =
                  match
                      port.GetOutcomes
                          { SpecHashes = []
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first 10 }
                  with
                  | Ok page ->
                      page.Outcomes |> List.map (fun o -> o.CompositeKey.SpecHash),
                      page.Outcomes |> List.map (fun o -> o.CompositeKey.Vintage) |> List.distinct
                  | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)

              let own =
                  { SpecHashes = hashes
                    Vintages = vintages
                    Statuses = [ "failed"; "registered" ]
                    BatchId = Some "batch-tied"
                    Page = Page.first 1 }

              let issued =
                  match port.GetOutcomes own with
                  | Ok { NextCursor = Some cursor } -> cursor
                  | other -> failtestf "expected a page with more to read, got %A" other

              let from limit (query: RegistryQuery) =
                  port.GetOutcomes
                      { query with
                          Page = { Cursor = Some issued; Limit = limit } }

              for name, same in
                  [ "itself", own
                    "itself, authored in another order",
                    { own with
                        SpecHashes = List.rev own.SpecHashes
                        Statuses = List.rev own.Statuses } ] do
                  for limit in [ 1; 2; Page.maxLimit ] do
                      match from limit same with
                      | Ok page -> Expect.equal page.Outcomes.Length (min limit 2) (name + " pages on")
                      | Error refusal -> failtestf "%s at %d: %s" name limit (Refusal.describe refusal)

              for name, other in
                  [ "specHashes", { own with SpecHashes = [] }
                    "vintages", { own with Vintages = [] }
                    "a vintage's contentRef",
                    { own with
                        Vintages = own.Vintages |> List.map (fun v -> { v with ContentRef = None }) }
                    "statuses", { own with Statuses = [] }
                    "batchId", { own with BatchId = None } ] do
                  Expect.isOk (port.GetOutcomes other) (name + ": the other query is sound")

                  match from 10 other with
                  | Ok _ -> failtestf "a cursor paged a query that differs from its own in %s" name
                  | Error refusal -> Expect.equal (Refusal.wireClass refusal) "invalidQuery" name
          }

          test "an artifact cursor is tied to its query too, and is never an outcome cursor" {
              // D73 — `ArtifactQuery` is this port's own, so the specification does not ask this.
              let port = filled "batch-tied" 3

              let artifacts hashes page =
                  port.QueryArtifacts
                      { ArtifactKeyHashes = hashes
                        Page = page }

              let hashes, issued =
                  match artifacts [] (Page.first 10), artifacts [] (Page.first 1) with
                  | Ok all, Ok { NextCursor = Some cursor } ->
                      all.Artifacts |> List.map (fun a -> a.ArtifactKeyHash), cursor
                  | other -> failtestf "expected three artifacts and a cursor, got %A" other

              let from limit = { Cursor = Some issued; Limit = limit }

              for limit in [ 1; 10 ] do
                  Expect.isOk (artifacts [] (from limit)) "its own query pages on, at any limit"

              Expect.isError (artifacts hashes (from 10)) "every artifact by name is another query than any artifact"

              Expect.isError
                  (port.GetOutcomes
                      { SpecHashes = []
                        Vintages = []
                        Statuses = []
                        BatchId = None
                        Page = from 10 })
                  "and a query for outcomes is another query again"
          }

          test "an out-of-range page limit is refused" {
              let port = executor ()

              let query =
                  { SpecHashes = []
                    Vintages = []
                    Statuses = []
                    BatchId = None
                    Page = { Cursor = None; Limit = 0 } }

              match port.GetOutcomes query with
              | Ok _ -> failtest "a zero limit was accepted"
              | Error refusal -> Expect.equal (Refusal.wireClass refusal) "invalidQuery" "refused as an invalid query"
          }

          test "resolving a vintage answers with its bytes, or says there is no such thing" {
              let port = executor ()

              match
                  port.ResolveVintage
                      { DatasetId = "quarterly-panel"
                        Version = 7
                        ContentRef = None }
              with
              | Error refusal -> failtestf "refused: %s" (Refusal.describe refusal)
              | Ok resolved ->
                  Expect.isSome resolved.Ref.ContentRef "a resolution that resolves nothing is not an answer"
                  Expect.isTrue resolved.IsLatest "and it is the highest version of that dataset"

              match
                  port.ResolveVintage
                      { DatasetId = "quarterly-panel"
                        Version = 99
                        ContentRef = None }
              with
              | Ok _ -> failtest "an unknown vintage resolved"
              | Error refusal -> Expect.equal (Refusal.wireClass refusal) "notFound" "refused as not found"
          }

          test "a content ref that is not the executor's own is refused wherever a vintage is carried" {
              // §5.2 — preferring either side silently would fit, or score, bytes the
              // caller did not pin. The item is refused on the receipt, and the sound
              // item beside it is still taken.
              let port = executor ()
              let own = panel.ContentRef.Value
              let carrying c = { panel with ContentRef = Some c }

              let elsewhere =
                  carrying
                      { own with
                          Hash = Digest.sha256 "other bytes" }

              let expectRefused what answer =
                  match answer with
                  | Ok _ -> failtestf "%s: a mismatched content ref was accepted" what
                  | Error refusal -> Expect.equal (Refusal.wireClass refusal) "invalidSubmission" what

              port.ResolveVintage elsewhere |> expectRefused "resolving"

              port.ResolveVintage(carrying { own with Format = "arrow-ipc" })
              |> expectRefused "resolving another format"

              port.ResolveVintage(
                  carrying
                      { own with
                          RowCount = own.RowCount |> Option.map ((+) 1L) }
              )
              |> expectRefused "resolving another row count"

              Expect.isOk (port.ResolveVintage panel) "the executor's own content ref resolves"

              Expect.isOk
                  (port.ResolveVintage(carrying { own with RowCount = None }))
                  "a row count its holder does not know contradicts nothing"

              let s = wireSubmission "{\"family\":\"linear\"}" []

              match
                  port.SubmitFits
                      { BatchId = "batch-pinned"
                        Submissions = [ { s with Vintage = elsewhere }; { s with Vintage = panel } ] }
              with
              | Error refusal -> failtestf "the batch was refused whole: %s" (Refusal.describe refusal)
              | Ok receipt ->
                  Expect.equal (receipt.Accepted |> List.map (fun a -> a.Index)) [ 1 ] "the sound item was taken"

                  Expect.equal
                      (receipt.Rejected |> List.map (fun r -> r.Index, Refusal.wireClass r.Reason))
                      [ 0, "invalidSubmission" ]
                      "and the mismatched one refused on the receipt"

              match
                  port.QueryArtifacts
                      { ArtifactKeyHashes = []
                        Page = Page.first 1 }
              with
              | Ok { Artifacts = [ a ] } ->
                  port.Score
                      { ArtifactKeyHash = a.ArtifactKeyHash
                        Input = elsewhere
                        OutputDatasetId = "predictions" }
                  |> expectRefused "scoring"
              | other -> failtestf "expected the one artifact, got %A" other
          }

          test "a row count is compared only where the caller and the executor both state one" {
              // D69 — §5.2. The bytes are the same throughout, so the count alone decides.
              let own = panel.ContentRef.Value

              let resolve held carried =
                  let known count =
                      { panel with
                          ContentRef = Some { own with RowCount = count } }

                  (ReferenceExecutor.create
                      { config with
                          Vintages = [ known held; holdout ] })
                      .ResolveVintage(known carried)

              for held, carried in [ Some 10L, Some 10L; Some 10L, None; None, Some 10L; None, None ] do
                  match resolve held carried with
                  | Error refusal -> failtestf "%A against %A: %s" carried held (Refusal.describe refusal)
                  | Ok resolved ->
                      Expect.equal
                          resolved.Ref.ContentRef
                          (Some { own with RowCount = held })
                          "the answer is the executor's own resolution, never the caller's count"

              match resolve (Some 10L) (Some 11L) with
              | Ok _ -> failtest "two row counts for the same bytes were both believed"
              | Error refusal ->
                  Expect.equal (Refusal.wireClass refusal) "invalidSubmission" "refused as a mismatch"

                  for stated in [ "of 10 rows"; "of 11 rows" ] do
                      Expect.stringContains (Refusal.describe refusal) stated "and says what each side states"
          }

          test "a fit is keyed by the executor's own resolution, whatever content ref it was submitted with" {
              // D74 — §4.3. Every one of these matches the resolution under §5.2 and would be
              // given another hash by the count it states, or by carrying no content ref at all.
              let stating count =
                  { panel with
                      ContentRef =
                          Some
                              { panel.ContentRef.Value with
                                  RowCount = count } }

              let s = wireSubmission "{\"family\":\"linear\"}" []

              for held in [ Some 10L; None ] do
                  let port =
                      ReferenceExecutor.create
                          { config with
                              Vintages = [ stating held ] }

                  for carried in [ stating (Some 10L); stating None; { panel with ContentRef = None } ] do
                      match Port.submitOne port "batch-keyed" { s with Vintage = carried } with
                      | Ok { Accepted = [ _ ] } -> ()
                      | other -> failtestf "%A against %A: %A" carried held other

                  match
                      port.GetOutcomes
                          { SpecHashes = [ s.SpecHash ]
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first Page.maxLimit }
                  with
                  | Ok { Outcomes = [ only ] } ->
                      Expect.equal only.CompositeKey.Vintage (stating held) "the vintage in the key is the resolution"

                      Expect.equal
                          only.CompositeKeyHash
                          (Codec.compositeKeyHash
                              { SpecHash = s.SpecHash
                                Vintage = stating held
                                Seed = s.Seed
                                ProviderId = config.ProviderId
                                ProviderVersion = config.ProviderVersion })
                          "and the fit is named by it"
                  | other -> failtestf "one fit was given other than one name: %A" other
          }

          test "scoring lands predictions as a new vintage, and refuses to overwrite its own input" {
              let port = executor ()
              let payload = minted "{\"family\":\"linear\",\"terms\":[\"price\"]}"

              let submission =
                  { wireSubmission payload.Body [] with
                      SpecHash = payload.SpecHash }

              Port.submitOne port "batch-score" submission |> ignore

              let keyHash =
                  match
                      port.GetOutcomes
                          { SpecHashes = [ payload.SpecHash ]
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first 10 }
                  with
                  | Ok page -> (List.head page.Outcomes).CompositeKeyHash
                  | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)

              match
                  port.Score
                      { ArtifactKeyHash = keyHash
                        Input = { holdout with ContentRef = None }
                        OutputDatasetId = "quarterly-holdout-predictions" }
              with
              | Error refusal -> failtestf "scoring was refused: %s" (Refusal.describe refusal)
              | Ok resolved ->
                  Expect.equal resolved.Ref.DatasetId "quarterly-holdout-predictions" "predictions land as data"
                  Expect.isSome resolved.Ref.ContentRef "with an identity and a content hash"

              match
                  port.Score
                      { ArtifactKeyHash = keyHash
                        Input = { holdout with ContentRef = None }
                        OutputDatasetId = "quarterly-holdout" }
              with
              | Ok _ -> failtest "predictions were written back over their own input"
              | Error refusal ->
                  Expect.equal (Refusal.wireClass refusal) "invalidSubmission" "refused as an invalid submission"
          }

          test "artifacts can be queried, a page at a time" {
              let port = filled "batch-art" 3

              match
                  port.QueryArtifacts
                      { ArtifactKeyHashes = []
                        Page = Page.first 2 }
              with
              | Error refusal -> failtestf "refused: %s" (Refusal.describe refusal)
              | Ok page ->
                  Expect.equal (List.length page.Artifacts) 2 "the page is the size asked for"
                  Expect.isSome page.NextCursor "and there is more to read"
          }

          test "a re-vintage request is an opaque trigger that produces a new version" {
              let port = executor ()

              match
                  port.RequestRevintage
                      { DatasetId = "quarterly-panel"
                        AssemblyRef = "assembly-17" }
              with
              | Error refusal -> failtestf "refused: %s" (Refusal.describe refusal)
              | Ok resolved ->
                  Expect.equal resolved.Ref.Version 8 "the next version of that dataset"
                  Expect.isTrue resolved.IsLatest "and it is now the latest"
          }

          test "a budget that is spent refuses the work before it runs" {
              let port = ReferenceExecutor.create { config with Quota = Some 0.0 }

              match Port.submitOne port "batch-budget" (wireSubmission "{\"family\":\"linear\"}" []) with
              | Error refusal -> failtestf "the batch was refused whole: %s" (Refusal.describe refusal)
              | Ok receipt ->
                  match receipt.Rejected with
                  | [ { Reason = BudgetDenied _ } ] -> ()
                  | other -> failtestf "expected a budget refusal, got %A" other
          }

          test "an executor starts from what it is given to hold, spend and missing scoring included" {
              let submission = wireSubmission "{\"family\":\"linear\"}" []
              let quota = { config with Quota = Some 5000.0 }

              let holding spent notComposed =
                  ReferenceExecutor.createHolding
                      quota
                      { Outcomes = []
                        Spent = spent
                        NotComposed = notComposed }

              let submitted spent =
                  match Port.submitOne (holding spent []) "batch-held" submission with
                  | Ok receipt -> receipt.Rejected |> List.map (fun r -> r.Reason)
                  | Error refusal -> failtestf "the batch was refused whole: %s" (Refusal.describe refusal)

              Expect.isEmpty (submitted 0.0) "an unspent quota covers the work"

              Expect.equal
                  (submitted 5127.25)
                  [ BudgetDenied(5000.0, 5127.25, "core-seconds") ]
                  "a spend it started with counts against the quota"

              let score (port: IModelExecutionBackend) =
                  port.Score
                      { ArtifactKeyHash = Digest.sha256 "unregistered"
                        Input = panel
                        OutputDatasetId = "predictions" }

              Expect.equal
                  (score (holding 0.0 [ "scoring" ]))
                  (Error(SubstrateUnavailable "scoring"))
                  "a capability that is not offered is said to be so before anything is looked for"

              Expect.equal
                  (score (holding 0.0 []))
                  (Error(NotFound("artifact", Digest.sha256 "unregistered")))
                  "and an executor that scores looks for the artifact"
          }

          test "a backend that offers nothing refuses every operation by name" {
              // Not a test double: a deployment that composes some of the interface needs
              // a shape for "not offered here" that is distinguishable from "absent".
              let port = Port.unavailable "none" "0"

              let surfaces =
                  [ (match port.SubmitFits { BatchId = "b"; Submissions = [] } with
                     | Error r -> Refusal.wireClass r
                     | Ok _ -> "accepted")
                    (match
                        port.ResolveVintage
                            { DatasetId = "d"
                              Version = 1
                              ContentRef = None }
                     with
                     | Error r -> Refusal.wireClass r
                     | Ok _ -> "accepted")
                    (match port.RequestRevintage { DatasetId = "d"; AssemblyRef = "a" } with
                     | Error r -> Refusal.wireClass r
                     | Ok _ -> "accepted") ]

              for cls in surfaces do
                  Expect.equal cls "substrateUnavailable" "every operation refuses with the surface it does not offer"
          }

          test "the executor is deterministic — two builds agree on every byte" {
              let run () =
                  let port = executor ()

                  Port.submitOne port "batch-det" (wireSubmission "{\"family\":\"linear\"}" [])
                  |> ignore

                  match
                      port.GetOutcomes
                          { SpecHashes = []
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first 10 }
                  with
                  | Ok page -> Codec.render (OutcomePageDoc page)
                  | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)

              Expect.equal (run ()) (run ()) "the same submission yields the same record, byte for byte"
          }

          test "everything the executor emits is itself conformant" {
              // The strongest single statement available about a reference
              // implementation: what it produces is not merely plausible, it round-trips
              // through the reader that certifies against the specification's corpus.
              let port = executor ()
              let payload = minted "{\"family\":\"linear\",\"terms\":[\"price\"]}"

              let submission =
                  { wireSubmission payload.Body [ alwaysPasses payload.SpecHash "coverage" ] with
                      SpecHash = payload.SpecHash }

              let receipt =
                  match Port.submitOne port "batch-conformant" submission with
                  | Ok r -> r
                  | Error refusal -> failtestf "refused: %s" (Refusal.describe refusal)

              let page =
                  match
                      port.GetOutcomes
                          { SpecHashes = []
                            Vintages = []
                            Statuses = []
                            BatchId = None
                            Page = Page.first 10 }
                  with
                  | Ok p -> p
                  | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)

              let resolved =
                  match
                      port.ResolveVintage
                          { DatasetId = "quarterly-panel"
                            Version = 7
                            ContentRef = None }
                  with
                  | Ok r -> r
                  | Error refusal -> failtestf "refused: %s" (Refusal.describe refusal)

              let documents =
                  [ FitSubmissionDoc submission
                    FitSubmissionBatchDoc
                        { BatchId = "batch-conformant"
                          Submissions = [ submission ] }
                    SubmissionReceiptDoc receipt
                    OutcomePageDoc page
                    ResolvedVintageDoc resolved
                    CompositeKeyDoc (List.head page.Outcomes).CompositeKey
                    FitOutcomeDoc(List.head page.Outcomes) ]

              for document in documents do
                  let bytes = Codec.render document

                  match Codec.read bytes with
                  | Error refusal ->
                      failtestf
                          "the executor emitted a %s the reader refuses as '%s': %s"
                          (Document.kindOf document)
                          refusal.RejectClass
                          refusal.Detail
                  | Ok back ->
                      Expect.equal
                          (Codec.render back)
                          bytes
                          ("the emitted " + Document.kindOf document + " round-trips")

              // And the submission it built satisfies the one obligation nothing
              // downstream is permitted to check.
              match Submitter.checkMinting submission with
              | Ok() -> ()
              | Error refusal ->
                  failtestf "the submission this suite built is not conformantly minted: %s" refusal.Detail
          } ]

[<Tests>]
let unitTests =
    testList
        "Execution / a diagnostic states its unit"
        [ test "a gate in the diagnostic's unit is evaluated, and the outcome states the unit" {
              let payload = minted "{\"family\":\"linear\",\"units\":1}"

              let gate =
                  { alwaysPasses payload.SpecHash "rmse" with
                      Unit = Some "kg" }

              let port = unitExecutor ()

              match
                  port.SubmitFits
                      { BatchId = "units-1"
                        Submissions = [ wireSubmission payload.Body [ gate ] ] }
              with
              | Ok receipt when List.isEmpty receipt.Rejected ->
                  match
                      port.GetOutcomes
                          { SpecHashes = []
                            Vintages = []
                            Statuses = []
                            BatchId = Some "units-1"
                            Page = Page.first Page.maxLimit }
                  with
                  | Ok page ->
                      let o = List.exactlyOne page.Outcomes
                      Expect.equal o.DiagnosticUnits (Map.ofList [ "rmse", "kg" ]) "the outcome says what rmse measures"
                      Expect.equal (List.exactlyOne o.GateVerdicts).Unit (Some "kg") "and the verdict carries its unit"

                      match Codec.read (Codec.render (FitOutcomeDoc o)) with
                      | Ok(FitOutcomeDoc back) -> Expect.equal back o "and it round-trips through the codec"
                      | other -> failtestf "the outcome did not read back: %A" other
                  | Error r -> failtestf "the registry refused: %s" (Refusal.describe r)
              | other -> failtestf "the submission was not taken: %A" other
          }

          test "a gate in grams against a diagnostic in kilograms is refused by name, never converted" {
              let payload = minted "{\"family\":\"linear\",\"units\":2}"

              let inGrams =
                  { alwaysPasses payload.SpecHash "rmse" with
                      Unit = Some "g" }

              let unstated = alwaysPasses payload.SpecHash "rmse"

              match
                  (unitExecutor ()).SubmitFits
                      { BatchId = "units-2"
                        Submissions =
                          [ wireSubmission payload.Body [ inGrams ]
                            wireSubmission payload.Body [ unstated ] ] }
              with
              | Ok receipt ->
                  Expect.isEmpty receipt.Accepted "neither comparison may be made"

                  match receipt.Rejected |> List.map (fun r -> r.Reason) with
                  | [ GateUnitMismatch("rmse", Some "g", Some "kg"); GateUnitMismatch("rmse", None, Some "kg") ] -> ()
                  | other -> failtestf "expected two gate-unit mismatches naming the gate, got %A" other
              | Error r -> failtestf "the batch was refused whole: %s" (Refusal.describe r)
          }

          test "the unit reader agrees with the specification's worked examples of canonical text (§3.5)" {
              for canonical in [ "kg.m/s2"; "/min"; "c[GBP]"; "mg/dL"; "1"; "kg"; "k[GBP]"; "[in_i]2"; "N.m" ] do
                  Expect.isOk (UnitText.check canonical) (canonical + " is canonical")

              for text, written in [ "s-1", "/s"; "m.kg", "kg.m"; "m.m", "m2"; "ml", "mL"; "kg/(m.s2)", "kg/m/s2" ] do
                  match UnitText.check text with
                  | Error detail -> Expect.stringContains detail ("'" + written + "'") (text + " is written " + written)
                  | Ok() -> failtestf "%s was accepted as canonical" text

              for refused in [ "kg m"; "kilogram"; "kmin"; "10*3"; "Cel"; "[CFU]"; "{beats}/min"; "" ] do
                  Expect.isError (UnitText.check refused) (refused + " is not unit text")
          }

          test "a gate whose unit is not unit text is refused before anything is scheduled" {
              let payload = minted "{\"family\":\"linear\",\"units\":3}"

              let s =
                  wireSubmission
                      payload.Body
                      [ { alwaysPasses payload.SpecHash "rmse" with
                            Unit = Some "kilogram" } ]

              match Codec.validateSubmission s with
              | Error r -> Expect.equal r.RejectClass RejectClass.submissionGateUnitInvalid "the class names the rule"
              | Ok() -> failtest "a unit nobody can read was accepted"
          }

          test "the bridge carries a unit across and maps the mismatch onto the manager's own refusal" {
              let payload = minted "{\"family\":\"linear\",\"units\":4}"
              let backend = Bridge.asExecutionBackend bridgeConfig (unitExecutor ())

              let kg =
                  match Fuaran.Modelling.UnitText.tryParse "kg" with
                  | Ok u -> u
                  | Error e -> failtest e

              let submit (stated: UnitOfMeasure option) =
                  backend.Submit
                      { StateId = "s-units"
                        Payload = payload
                        DatasetVersion = "quarterly-panel@7"
                        Seed = "20260720"
                        Gates =
                          [ { Name = "rmse"
                              Threshold = ReferenceExecutor.diagnostic payload.SpecHash "rmse"
                              Unit = stated
                              Direction = Fuaran.Modelling.AtLeast } ]
                        SubmittedBy = Fuaran.Modelling.SubmitHuman }

              match submit (Some kg) with
              | Ok snapshot ->
                  Expect.equal snapshot.DiagnosticUnits (Map.ofList [ "rmse", kg ]) "the snapshot holds the unit"
              | Error r -> failtestf "refused: %s" (Fuaran.Modelling.BackendRefusal.describe r)

              match submit None with
              | Error(Fuaran.Modelling.GateUnitMismatch m) ->
                  Expect.equal m.Gate "rmse" "the manager's refusal names the gate"
                  Expect.equal m.Reported (Some kg) "and the unit the diagnostic is reported in"
              | other -> failtestf "expected the manager's gate-unit refusal, got %A" other
          } ]

[<Tests>]
let bridgeTests =
    testList
        "Execution / the bridge into the decision record"
        [ test "a dataset version survives the round trip between the two namings" {
              let name = VintageName.encode panel
              Expect.equal name "quarterly-panel@7" "the manager's one-string form"

              match VintageName.tryParse name with
              | Error detail -> failtest detail
              | Ok back ->
                  Expect.equal back.DatasetId panel.DatasetId "the dataset survives"
                  Expect.equal back.Version panel.Version "and the ordinal"
                  Expect.isNone back.ContentRef "read back unpinned — the ordinary shape a submitter emits"

              Expect.isError (VintageName.tryParse "no-version-here") "a name with no ordinal names no vintage"
          }

          test "a seed that is not an integer is refused rather than invented" {
              let payload = minted "{\"family\":\"linear\"}"

              let submission: Fuaran.Modelling.FitSubmission =
                  { StateId = "s1"
                    Payload = payload
                    DatasetVersion = "quarterly-panel@7"
                    Seed = "not-a-number"
                    Gates = []
                    SubmittedBy = SubmitHuman }

              Expect.isError
                  (Bridge.toWireSubmission bridgeConfig submission)
                  "the seed is part of the composite key, so inventing one re-keys somebody else's fit"
          }

          test "an outcome reaches a branch through the port, and only through the port" {
              let port = executor ()
              let backend = Bridge.asExecutionBackend bridgeConfig port
              let payload = minted "{\"family\":\"linear\",\"terms\":[\"price\"]}"
              let policy = Sample.fullPolicy "curator"

              let session =
                  Sample.sessionOrFail
                      [ Seed
                            { StateId = "base"
                              Label = "baseline"
                              Payload = payload } ]

              let submission: Fuaran.Modelling.FitSubmission =
                  { StateId = "base"
                    Payload = payload
                    DatasetVersion = "quarterly-panel@7"
                    Seed = "20260720"
                    Gates =
                      [ { Name = "coverage"
                          Threshold = ReferenceExecutor.diagnostic payload.SpecHash "coverage"
                          Unit = None
                          Direction = Fuaran.Modelling.AtLeast } ]
                    SubmittedBy = SubmitHuman }

              match Session.submitFit Sample.hashFn policy "curator" Sample.curator backend submission session with
              | Error failure -> failtestf "the governed fit did not land: %A" failure
              | Ok(snapshot, _, session') ->
                  Expect.equal
                      snapshot.Key.SpecHash
                      payload.SpecHash
                      "the snapshot names the specification it came from"

                  Expect.equal snapshot.Key.DatasetVersion "quarterly-panel@7" "and the vintage"
                  Expect.equal snapshot.Key.Seed "+20260720" "carrying the seed in the wire's own form"
                  Expect.equal snapshot.Key.ProviderId "reference-linear" "and which provider ran it"
                  Expect.isTrue (OutcomeSnapshot.gatesPassed snapshot) "the gate at the observed value held"

                  match Map.tryFind "base" session'.Record.States with
                  | None -> failtest "the seeded state vanished"
                  | Some state ->
                      Expect.equal (List.length state.Outcomes) 1 "the branch carries exactly one outcome"
                      Expect.equal (List.head state.Outcomes) snapshot "and it is the one the port produced"

                  // The evidence base is self-contained: replaying the line reproduces
                  // the annotation with no backend present at all.
                  match Session.replayState "base" session' with
                  | Error detail -> failtest detail
                  | Ok replayed ->
                      let outcomes = (Map.find "base" replayed.States).Outcomes
                      Expect.equal outcomes [ snapshot ] "the record replays offline, identically"
          }

          test "policy refuses before the port is ever asked" {
              // Three gates, and they are not interchangeable. This one is the manager's:
              // an unauthorised subject never reaches the executor, so an unauthorised
              // fit spends nothing and leaves no trace.
              let port = executor ()
              let backend = Bridge.asExecutionBackend bridgeConfig port
              let payload = minted "{\"family\":\"linear\"}"

              let session =
                  Sample.sessionOrFail
                      [ Seed
                            { StateId = "base"
                              Label = "baseline"
                              Payload = payload } ]

              let submission: Fuaran.Modelling.FitSubmission =
                  { StateId = "base"
                    Payload = payload
                    DatasetVersion = "quarterly-panel@7"
                    Seed = "1"
                    Gates = []
                    SubmittedBy = SubmitAgent }

              match
                  Session.submitFit Sample.hashFn Policy.empty "explorer" Sample.explorer backend submission session
              with
              | Ok _ -> failtest "the empty policy authorised a fit"
              | Error(FitPolicyBlocked refusal) ->
                  Expect.equal refusal.Attempted "submitFit" "the refusal names what was attempted"
              | Error other -> failtestf "expected a policy refusal, got %A" other

              match
                  port.GetOutcomes
                      { SpecHashes = []
                        Vintages = []
                        Statuses = []
                        BatchId = None
                        Page = Page.first 10 }
              with
              | Error refusal -> failtestf "the query was refused: %s" (Refusal.describe refusal)
              | Ok page -> Expect.isEmpty page.Outcomes "and nothing reached the executor"
          }

          test "a backend refusal arrives as the manager's own, naming the wire class it came from" {
              let backend =
                  Bridge.asExecutionBackend
                      { bridgeConfig with
                          ProviderKind = "hierarchical-bayes" }
                      (executor ())

              let payload = minted "{\"family\":\"linear\"}"

              let submission: Fuaran.Modelling.FitSubmission =
                  { StateId = "base"
                    Payload = payload
                    DatasetVersion = "quarterly-panel@7"
                    Seed = "1"
                    Gates = []
                    SubmittedBy = SubmitHuman }

              match backend.Submit submission with
              | Ok _ -> failtest "a fit aimed at a provider this deployment does not offer succeeded"
              | Error(Fuaran.Modelling.UnknownProvider known) ->
                  Expect.contains known "reference-linear" "the manager's refusal still enumerates the alternatives"
              | Error other -> failtestf "expected an unknown-provider refusal, got %A" other
          }

          test "a full scripted exploration runs against the in-memory backend" {
              // The phase's acceptance, end to end: seed, fork twice, fit every branch
              // through the port, curate on the evidence, and replay one line offline.
              let port = executor ()
              let backend = Bridge.asExecutionBackend bridgeConfig port
              let policy = Sample.fullPolicy "curator"

              let payloadFor (terms: string) =
                  minted ("{\"family\":\"linear\",\"terms\":[" + terms + "]}")

              let basePayload = payloadFor "\"price\""
              let leftPayload = payloadFor "\"price\",\"promotion\""
              let rightPayload = payloadFor "\"price\",\"seasonality\""

              let session =
                  Sample.sessionOrFail
                      [ Seed
                            { StateId = "base"
                              Label = "baseline"
                              Payload = basePayload }
                        Fork
                            { StateId = "left"
                              From = "base"
                              Label = "with promotion"
                              Payload = leftPayload }
                        Fork
                            { StateId = "right"
                              From = "base"
                              Label = "with seasonality"
                              Payload = rightPayload } ]

              let fit
                  (stateId: string)
                  (payload: Fuaran.Modelling.SpecPayload)
                  (gate: Fuaran.Modelling.GateRequest)
                  session
                  =
                  let submission: Fuaran.Modelling.FitSubmission =
                      { StateId = stateId
                        Payload = payload
                        DatasetVersion = "quarterly-panel@7"
                        Seed = "20260720"
                        Gates = [ gate ]
                        SubmittedBy = SubmitHuman }

                  match Session.submitFit Sample.hashFn policy "curator" Sample.curator backend submission session with
                  | Error failure -> failtestf "the fit on '%s' did not land: %A" stateId failure
                  | Ok(snapshot, _, session') -> snapshot, session'

              let passing (payload: Fuaran.Modelling.SpecPayload) : Fuaran.Modelling.GateRequest =
                  { Name = "coverage"
                    Threshold = ReferenceExecutor.diagnostic payload.SpecHash "coverage"
                    Unit = None
                    Direction = Fuaran.Modelling.AtLeast }

              let failing (payload: Fuaran.Modelling.SpecPayload) : Fuaran.Modelling.GateRequest =
                  { Name = "coverage"
                    Threshold = ReferenceExecutor.diagnostic payload.SpecHash "coverage" + 0.5
                    Unit = None
                    Direction = Fuaran.Modelling.AtLeast }

              let _, session = fit "base" basePayload (passing basePayload) session
              let leftOutcome, session = fit "left" leftPayload (passing leftPayload) session
              let rightOutcome, session = fit "right" rightPayload (failing rightPayload) session

              Expect.isTrue (OutcomeSnapshot.gatesPassed leftOutcome) "the left branch cleared its gate"
              Expect.isFalse (OutcomeSnapshot.gatesPassed rightOutcome) "the right branch did not"

              // Curate on the evidence. Kill is a VERDICT: the branch stays, and the
              // reason recorded against it is the most reusable thing about it.
              let session =
                  match
                      Session.submitGoverned
                          Sample.hashFn
                          policy
                          "curator"
                          Sample.curator
                          (Sample.curateOp "right" Kill "coverage below the declared threshold")
                          session
                  with
                  | Error failure -> failtestf "the curation did not land: %A" failure
                  | Ok(_, s) -> s

              Expect.equal (List.length session.Record.Order) 3 "nothing was removed by abandoning a branch"

              // Line-local replay: the left line sees itself and its ancestor, and not
              // the branch beside it.
              match Session.replayState "left" session with
              | Error detail -> failtest detail
              | Ok replayed ->
                  Expect.equal replayed.Order [ "base"; "left" ] "the left line is its own lineage"
                  Expect.isFalse (replayed.States.ContainsKey "right") "and does not see its sibling"

                  let outcomes = (Map.find "left" replayed.States).Outcomes
                  Expect.equal outcomes [ leftOutcome ] "with the outcome the port produced, replayed offline"

              // Every fit is in the executor's registry too, addressed by the same
              // composite key the decision record carries.
              match
                  Port.readAll
                      port
                      10
                      { SpecHashes = []
                        Vintages = []
                        Statuses = []
                        BatchId = None
                        Page = Page.first 10 }
              with
              | Error refusal -> failtestf "the registry query was refused: %s" (Refusal.describe refusal)
              | Ok registered ->
                  Expect.equal (List.length registered) 3 "three fits ran"

                  let managerKeys =
                      session.Record.States
                      |> Map.toList
                      |> List.collect (fun (_, s) -> s.Outcomes |> List.map (fun o -> o.Key))
                      |> List.sort

                  let executorKeys =
                      registered
                      |> List.map (fun o -> Bridge.toManagerKey o.CompositeKey)
                      |> List.sort

                  Expect.equal
                      managerKeys
                      executorKeys
                      "the decision record and the execution record name the same fits, sharing no type"
          } ]

// ---- the output record projected onto the wire (D49) -----------------------

/// The wire key of a pinned fit: the content reference is part of its address, and the
/// manager's one-string dataset version is not.
let private pinnedKey: CompositeKey =
    { SpecHash = (minted "{\"family\":\"linear\"}").SpecHash
      Vintage = panel
      Seed = 20260720L
      ProviderId = "reference-linear"
      ProviderVersion = "1.4.0" }

let private managerUnit (text: string) : UnitOfMeasure =
    match Fuaran.Modelling.UnitText.tryParse text with
    | Ok u -> u
    | Error e -> failwith e

let private quantity name scope unit value : Fuaran.Modelling.Quantity =
    { Name = name
      Scope = scope
      Unit = unit |> Option.map managerUnit
      Value = value
      Routine = None }

let private row id verdict margin : Fuaran.Modelling.ScoreRow =
    { CriterionId = id
      Force = Fuaran.Modelling.Soft 0.5
      Source = Fuaran.Modelling.SourceRef "modeller"
      Strength = Fuaran.Modelling.Typical
      Verdict = verdict
      Value = Some(Fuaran.Modelling.Scalar 1.25)
      Margin = margin
      Routines = []
      Quantity = None }

/// A record about `pinnedKey`'s fit, in the dialect's order rather than the wire's.
let private outputRecord: Fuaran.Modelling.OutputRecord =
    { Key = Bridge.toManagerKey pinnedKey
      Snapshot =
        { Quantities =
            [ quantity "uplift" "promotion" (Some "c[GBP]") (Fuaran.Modelling.Interval(1.5, 4.25))
              quantity "elasticity" "price" (Some "1") (Fuaran.Modelling.Scalar -0.42)
              quantity "seasonality" "" None (Fuaran.Modelling.Categorical "weekly")
              quantity "elasticity" "" (Some "1") (Fuaran.Modelling.Scalar 0.1)
              quantity
                  "forecast-error"
                  ""
                  (Some "kg")
                  (Fuaran.Modelling.Distribution(Map.ofList [ "p10", -0.8; "p90", 0.9 ])) ] }
      Scorecard =
        Some
            { CriteriaHash = "97932203695c7207b7d6b1848dc81bfc6178342fe6aeabaeac1d326947728a09"
              Rows =
                [ row "uplift-band" Fuaran.Modelling.Fail (Some -0.75)
                  { row "intercept-band" (Fuaran.Modelling.Unevaluated "the units differ") None with
                      Force = Fuaran.Modelling.Hard
                      Strength = Fuaran.Modelling.Firm
                      Value = None }
                  { row "seasonality-shape" Fuaran.Modelling.Pass None with
                      Force = Fuaran.Modelling.Report
                      Strength = Fuaran.Modelling.Weak } ] }
      RecordedAt = "2026-10-13T08:07:02+00:00"
      Rescored = None }

let private snapshotOf record =
    match Bridge.toWireOutputSnapshot pinnedKey record with
    | Ok s -> s
    | Error refusal -> failtestf "the snapshot was refused: %A" refusal

let private scorecardOf record =
    match Bridge.toWireScorecard pinnedKey record with
    | Ok(Some c) -> c
    | other -> failtestf "expected a scorecard, got %A" other

let private uncarriable (expected: string) (result: Result<'T, OutputProjectionRefusal>) =
    match result with
    | Error(OutputUncarriable refusal) ->
        Expect.equal refusal.RejectClass expected "refused under the reader's own class"
    | other -> failtestf "expected %s, got %A" expected other

let private withQuantities quantities =
    { outputRecord with
        Snapshot = { Quantities = quantities } }

let private withRows rows =
    { outputRecord with
        Scorecard = outputRecord.Scorecard |> Option.map (fun c -> { c with Rows = rows }) }

[<Tests>]
let outputProjectionTests =
    testList
        "Execution / the output record projected onto the wire"
        [ test "a snapshot projects, validates as its family and round-trips through the codec" {
              let s = snapshotOf outputRecord

              Expect.equal s.CompositeKeyHash (Codec.compositeKeyHash pinnedKey) "addressed by the fit's own key"
              Expect.isOk (Codec.validateOutputSnapshot s) "it validates as an output snapshot"

              Expect.equal
                  (s.Quantities |> List.map (fun q -> q.Name, q.Scope))
                  [ "elasticity", None
                    "elasticity", Some "price"
                    "forecast-error", None
                    "seasonality", None
                    "uplift", Some "promotion" ]
                  "sorted by name, then scope, the whole model first"

              Expect.equal
                  (s.Quantities |> List.map (fun q -> q.Unit))
                  [ Some "1"; Some "1"; Some "kg"; None; Some "c[GBP]" ]
                  "each unit as its canonical text, an absent one omitted"

              Expect.equal
                  (Codec.read (Codec.render (OutputSnapshotDoc s)))
                  (Ok(OutputSnapshotDoc s))
                  "the bytes read back as the value projected"
          }

          test "a scorecard projects, validates as its family and round-trips through the codec" {
              let c = scorecardOf outputRecord

              Expect.equal c.CompositeKeyHash (Codec.compositeKeyHash pinnedKey) "addressed as the snapshot is"
              Expect.equal c.CriteriaHash outputRecord.Scorecard.Value.CriteriaHash "the set's hash, carried opaque"
              Expect.equal c.RecordedAt outputRecord.RecordedAt "the record's time, the card having none of its own"
              Expect.isOk (Codec.validateScorecard c) "it validates as a scorecard"

              Expect.equal
                  (c.Rows |> List.map (fun r -> r.CriterionId))
                  [ "intercept-band"; "seasonality-shape"; "uplift-band" ]
                  "rows sorted by criterion"

              let byId id =
                  c.Rows |> List.find (fun r -> r.CriterionId = id)

              Expect.equal (byId "uplift-band").Verdict VerdictFail "a verdict is carried, not reached"
              Expect.equal (byId "uplift-band").Force (ForceSoft 0.5) "a soft force keeps its weight"
              Expect.equal (byId "intercept-band").Strength StrengthFirm "and every row its strength"
              Expect.equal (byId "seasonality-shape").Source "modeller" "and its source, opaque"

              Expect.equal
                  (Codec.read (Codec.render (ScorecardDoc c)))
                  (Ok(ScorecardDoc c))
                  "the bytes read back as the value projected"
          }

          test "a record no set judged projects no scorecard, and its snapshot still crosses" {
              let unjudged = { outputRecord with Scorecard = None }
              Expect.equal (Bridge.toWireScorecard pinnedKey unjudged) (Ok None) "no card, not an empty one"
              Expect.isOk (Bridge.toWireOutputSnapshot pinnedKey unjudged) "the snapshot is its own fact"
          }

          test "an empty snapshot crosses as an empty list" {
              Expect.isEmpty (snapshotOf (withQuantities [])).Quantities "reports nothing, which is not no snapshot"
          }

          test "a wire key that is not the record's fit is refused, never used to re-address it" {
              let other = { pinnedKey with Seed = 1L }

              match Bridge.toWireOutputSnapshot other outputRecord, Bridge.toWireScorecard other outputRecord with
              | Error(OutputKeyDisagrees(wire, record)), Error(OutputKeyDisagrees _) ->
                  Expect.equal record outputRecord.Key "names the record's key"
                  Expect.equal wire (Bridge.toManagerKey other) "beside the one it was handed"
              | s, c -> failtestf "expected two key refusals, got %A and %A" s c
          }

          test "a non-finite number is refused by where it stands, never written" {
              match
                  Bridge.toWireOutputSnapshot
                      pinnedKey
                      (withQuantities [ quantity "intercept" "" None (Fuaran.Modelling.Scalar nan) ])
              with
              | Error(OutputNonFinite where) -> Expect.stringContains where "intercept" "names the quantity"
              | other -> failtestf "expected a non-finite refusal, got %A" other

              match
                  Bridge.toWireScorecard pinnedKey (withRows [ row "band" Fuaran.Modelling.Fail (Some infinity) ])
              with
              | Error(OutputNonFinite where) -> Expect.stringContains where "band" "names the criterion"
              | other -> failtestf "expected a non-finite refusal, got %A" other
          }

          test "an inverted interval is refused under its reader's class" {
              Bridge.toWireOutputSnapshot
                  pinnedKey
                  (withQuantities [ quantity "uplift" "" None (Fuaran.Modelling.Interval(4.0, 1.0)) ])
              |> uncarriable RejectClass.snapshotIntervalInverted
          }

          test "an empty distribution is refused under its reader's class" {
              Bridge.toWireOutputSnapshot
                  pinnedKey
                  (withQuantities [ quantity "error" "" None (Fuaran.Modelling.Distribution Map.empty) ])
              |> uncarriable RejectClass.snapshotDistributionEmpty
          }

          test "a quantity twice in one scope is refused, never resolved" {
              Bridge.toWireOutputSnapshot
                  pinnedKey
                  (withQuantities
                      [ quantity "elasticity" "price" None (Fuaran.Modelling.Scalar 1.0)
                        quantity "elasticity" "price" None (Fuaran.Modelling.Scalar 2.0) ])
              |> uncarriable RejectClass.snapshotQuantityDuplicate
          }

          test "a criterion with two rows is refused" {
              Bridge.toWireScorecard
                  pinnedKey
                  (withRows
                      [ row "band" Fuaran.Modelling.Pass (Some 0.1)
                        row "band" Fuaran.Modelling.Fail (Some -0.1) ])
              |> uncarriable RejectClass.scorecardCriterionDuplicate
          }

          test "a margin on an unevaluated row is refused" {
              Bridge.toWireScorecard
                  pinnedKey
                  (withRows [ row "band" (Fuaran.Modelling.Unevaluated "no baseline") (Some 0.1) ])
              |> uncarriable RejectClass.scorecardUnevaluatedMargin
          }

          test "a routine the wire cannot cite is refused, never carried without its citation" {
              // No new registration states one (D70), but a record made before that rule may still
              // cite a routine by a bare digest, and the wire's is a content address (D65).
              let cited: Fuaran.Modelling.RoutineRef =
                  { Id = "additive-decomposition"
                    Version = "1"
                    DefinitionHash = Digest.sha256 "a definition" }

              let bare =
                  { cited with
                      DefinitionHash = cited.DefinitionHash.Substring 7 }

              let share (r: Fuaran.Modelling.RoutineRef) =
                  withQuantities
                      [ { quantity "share" "price" (Some "1") (Fuaran.Modelling.Scalar 0.75) with
                            Routine = Some r } ]

              let through routines =
                  withRows
                      [ { row "share-band" Fuaran.Modelling.Pass (Some 0.25) with
                            Routines =
                                routines
                                |> List.map (fun r ->
                                    { Routine = r
                                      Status = Fuaran.Modelling.RoutineValidated }) } ]

              Expect.isOk (Bridge.toWireOutputSnapshot pinnedKey (share cited)) "the control: an address crosses"
              Expect.isOk (Bridge.toWireScorecard pinnedKey (through [ cited ])) "and crosses on a row"

              Bridge.toWireOutputSnapshot pinnedKey (share bare)
              |> uncarriable RejectClass.snapshotRoutineInvalid

              Bridge.toWireScorecard pinnedKey (through [ bare ])
              |> uncarriable RejectClass.scorecardRoutineInvalid

              Bridge.toWireScorecard
                  pinnedKey
                  (through
                      [ cited
                        { cited with
                            DefinitionHash = Digest.sha256 "another definition" } ])
              |> uncarriable RejectClass.scorecardRoutineDuplicate
          }

          test
              "a definition hash is registered exactly where the wire carries it, and the specification's pattern agrees" {
              // The rule is stated twice, once in the manager and once in the mirror, because the
              // manager takes no reference on this package (D70). The specification's schema is what
              // both must agree with, so its pattern is read and put to the same probes. `\z` for
              // `$`, because .NET's `$` also matches before a final newline and the schema's does not.
              let pattern = SpecCorpus.contentAddressPattern ()
              Expect.stringEnds pattern "$" "the pattern is anchored at its end"

              let specified (hash: string) =
                  System.Text.RegularExpressions.Regex.IsMatch(hash, pattern.Substring(0, pattern.Length - 1) + "\\z")

              let address = Digest.sha256 "a definition"
              let hex = address.Substring 7

              let probes =
                  [ address
                    ""
                    ":"
                    hex
                    "sha256"
                    "sha256:"
                    ":" + hex
                    "sha256:" + hex.Substring 1
                    address + "0"
                    address + "\n"
                    " " + address
                    "sha256:" + hex.ToUpperInvariant()
                    "SHA256:" + hex
                    "sha256:" + String.replicate 64 "g"
                    "sha256:sha256:" + hex.Substring 7
                    "sha512:" + hex + hex
                    "sha512:" + hex
                    "md5:" + hex.Substring 32 ]

              for hash in probes do
                  let r: Fuaran.Modelling.RoutineRef =
                      { Id = "additive-decomposition"
                        Version = "1"
                        DefinitionHash = hash }

                  let registered =
                      Fuaran.Modelling.Routines.register
                          { Routine = r
                            Dialects = [ "reference" ]
                            Outputs = [ { Quantity = "share"; Unit = None } ]
                            Derivation = None
                            Reason = "decompose each fit into term shares"
                            RegisteredBy = "curator"
                            RegisteredAt = "2026-01-01T00:00:00Z" }
                          Fuaran.Modelling.Routines.empty
                      |> Result.isOk

                  let crosses =
                      Bridge.toWireOutputSnapshot
                          pinnedKey
                          (withQuantities
                              [ { quantity "share" "price" (Some "1") (Fuaran.Modelling.Scalar 0.75) with
                                    Routine = Some r } ])
                      |> Result.isOk

                  Expect.equal registered (hash = address) (sprintf "registered: %A" hash)
                  Expect.equal registered (specified hash) (sprintf "the schema: %A" hash)
                  Expect.equal crosses registered (sprintf "crosses where it registers: %A" hash)
                  Expect.equal (Registry.isContentAddress hash) registered (sprintf "the mirror: %A" hash)
          } ]
