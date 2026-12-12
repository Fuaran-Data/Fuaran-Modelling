// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.PromotionTests

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.Tests.Sample

// ============================================================================
//  The promotion procedure (D50): candidate, shadow, promote, roll back, every
//  step an op the vocabulary already has, and a line read off the record.
// ============================================================================

let private unitOf (text: string) : UnitOfMeasure =
    match UnitText.tryParse text with
    | Ok u -> u
    | Error e -> failwith e

let private kg = unitOf "kg"
let private g = unitOf "g"

let private line: ModelLine = { Name = "headline"; Party = "owner" }

let private subject = "refresh-loop"

let private policy: Policy =
    { Policy.empty with
        Objectives =
            [ Policy.objective
                  "promote"
                  "run the promotion procedure"
                  subject
                  (Promotion.capabilities line @ [ MayEmit SeedKind ]) ] }
    |> Policy.declaring
        [ { Id = "owner"
            Description = "the line's owner" } ]

let private spec = payload "{\"v\":1}" "h-spec"
let private respec = payload "{\"v\":2}" "h-respec"

let private key (specHash: string) (vintage: string) : CompositeKey =
    { compositeKey specHash with
        DatasetVersion = vintage }

let private fit (specHash: string) (vintage: string) (readings: (string * float * UnitOfMeasure option) list) =
    { outcome specHash with
        Key = key specHash vintage
        Diagnostics = readings |> List.map (fun (m, v, _) -> m, v) |> Map.ofList
        DiagnosticUnits =
            readings
            |> List.choose (fun (m, _, u) -> u |> Option.map (fun u -> m, u))
            |> Map.ofList
        Gates = [] }

let private band (metric: string) (unit: UnitOfMeasure option) (comparator: BandComparator) : PromotionBand =
    { Metric = metric
      Unit = unit
      Prefer = PreferHigher
      Comparator = comparator }

let private rule (bands: PromotionBand list) : PromotionRule =
    { RuleId = "refit-within-bands"
      Version = 3
      DeclaredBy = "line-owner"
      Bands = bands }

let private stable =
    [ band "fit" (Some kg) (BandComparator.NoWorseThanIncumbentBy 0.05) ]

let private ok (r: Result<'a, PromotionRefusal>) : 'a =
    match r with
    | Ok x -> x
    | Error refusal -> failtestf "refused: %s" (PromotionRefusal.describe refusal)

let private submit (ops: ExplorationOp list) (s: Session) : Session =
    match Promotion.submit hashFn policy subject curator ops s with
    | Ok s -> s
    | Error f -> failtestf "not submitted: %A" f

/// A line whose first version, `v1`, a person promoted, with its fit on `ds-1` recorded.
let private live () : Session =
    let s =
        submit
            [ Seed
                  { StateId = "v1"
                    Label = "v1"
                    Payload = spec }
              Annotate
                  { StateId = "v1"
                    Snapshot = fit "h-spec" "ds-1" [ "fit", 0.80, Some kg; "spread", 2.0, None ] } ]
            Session.empty

    submit (ok (Promotion.promoteByPerson line "v1" "ana" "the first version" "2026-01-01T00:00:00Z" s.Record)) s

/// Propose `id` with `payload` and shadow-run it on `vintage` against the live outcome `liveKey`.
let private candidateOn liveKey vintage id (payload: SpecPayload) readings (s: Session) : Session =
    let s = submit [ ok (Promotion.propose line id id payload s.Record) ] s

    let op, _ =
        ok (Promotion.shadow line liveKey id (fit payload.SpecHash vintage readings) s.Record)

    submit [ op ] s

/// Propose `id` against `v1` and shadow-run it on `ds-2`.
let private candidate id payload readings (s: Session) : Session =
    candidateOn (key "h-spec" "ds-1") "ds-2" id payload readings s

let private byRule (bands: PromotionBand list) (id: StateId) (specHash: string) (at: string) (s: Session) =
    Promotion.promoteByRule line (rule bands) id (key "h-spec" "ds-1") (key specHash "ds-2") at s.Record

let private refitted () : Session =
    let s = live () |> candidate "v2" spec [ "fit", 0.78, Some kg; "spread", 2.5, None ]
    submit (ok (byRule stable "v2" "h-spec" "2026-02-01T00:00:00Z" s)) s

[<Tests>]
let tests =
    testList
        "Promotion"
        [ test "a rule that declares no band promotes nothing" {
              let s = live () |> candidate "v2" spec [ "fit", 0.80, Some kg ]

              match byRule [] "v2" "h-spec" "2026-02-01T00:00:00Z" s with
              | Error(RuleDeclined j) -> Expect.contains j.Refusals (NoBands "refit-within-bands") "no band, no yes"
              | other -> failtestf "expected a declined rule, got %A" other

              Expect.equal (ModelLine.current line s.Record) (Some "v1") "and the line has not moved"
          }

          test "a rule nobody declared promotes nothing" {
              let s = live () |> candidate "v2" spec [ "fit", 0.80, Some kg ]

              match
                  Promotion.promoteByRule
                      line
                      { (rule stable) with DeclaredBy = " " }
                      "v2"
                      (key "h-spec" "ds-1")
                      (key "h-spec" "ds-2")
                      "2026-02-01T00:00:00Z"
                      s.Record
              with
              | Error(RuleDeclined j) -> Expect.contains j.Refusals (NoDeclarer "refit-within-bands") "named nobody"
              | other -> failtestf "expected a declined rule, got %A" other
          }

          test "an empty policy may not submit any step of the procedure" {
              match
                  Promotion.submit
                      hashFn
                      Policy.empty
                      subject
                      curator
                      [ Seed
                            { StateId = "v1"
                              Label = "v1"
                              Payload = spec } ]
                      Session.empty
              with
              | Error(PromotionPolicyBlocked r) -> Expect.stringContains r.Reason "default-deny" "default-deny"
              | other -> failtestf "expected a policy refusal, got %A" other
          }

          test "a refit inside its bands is promoted by the rule, which the record names with its declarer" {
              let s = refitted ()
              let history = ModelLine.history line s.Record

              Expect.equal (history |> List.map (fun p -> p.Version)) [ "v1"; "v2" ] "two promotions"
              Expect.equal (ModelLine.current line s.Record) (Some "v2") "the line resolves to the refit"

              let promoted = List.last history

              Expect.equal
                  promoted.Authority
                  (ByRule("refit-within-bands", 3, "line-owner"))
                  "the rule and its declarer"

              Expect.equal promoted.Prior (Some "v1") "over the version it replaced"
              Expect.equal promoted.Change (Some Refit) "a refit"
              Expect.equal (List.head history).Authority (ByPerson "ana") "the first version was a person's"
          }

          test "a refit outside its bands is declined, band by band, and the line does not move" {
              let s = live () |> candidate "v2" spec [ "fit", 0.60, Some kg ]

              match byRule stable "v2" "h-spec" "2026-02-01T00:00:00Z" s with
              | Error(RuleDeclined j) ->
                  Expect.equal j.Refusals [ BandBroken("fit", "no-worse-than-incumbent-by") ] "the broken band"
              | other -> failtestf "expected a declined rule, got %A" other

              Expect.equal (ModelLine.current line s.Record) (Some "v1") "unchanged"
          }

          test "a re-specification is never promoted by rule, and a person may promote it" {
              let s = live () |> candidate "v2" respec [ "fit", 0.95, Some kg ]

              match byRule stable "v2" "h-respec" "2026-02-01T00:00:00Z" s with
              | Error(RuleDeclined j) -> Expect.contains j.Refusals NotARefit "a rule cannot"
              | other -> failtestf "expected a declined rule, got %A" other

              let s =
                  submit
                      (ok (Promotion.promoteByPerson line "v2" "ana" "a better form" "2026-02-01T00:00:00Z" s.Record))
                      s

              let p = ModelLine.history line s.Record |> List.last
              Expect.equal p.Change (Some Respecification) "a re-specification"
              Expect.equal p.Authority (ByPerson "ana") "by a person"
          }

          test "a rule promotion of a re-specification written by hand is disregarded by the read" {
              let s = live () |> candidate "v2" respec [ "fit", 0.95, Some kg ]

              let forged =
                  [ Declare
                        { StateId = "v2"
                          Declaration =
                            { InvariantId = ModelLine.invariant line
                              Justification = "by hand"
                              DeclaredBy = "line-owner"
                              DeclaredAt = "2026-02-01T00:00:00Z" } }
                    Assent
                        { StateId = "v2"
                          Record =
                            { Party = "owner"
                              Verdict = Endorse
                              Reason = "by hand"
                              AssentedBy = ModelLine.ruleSignature "refit-within-bands" 3
                              AssentedAt = "2026-02-01T00:00:00Z" } } ]

              let s = submit forged s
              let reading = ModelLine.read line s.Record

              Expect.equal (ModelLine.current line s.Record) (Some "v1") "not honoured"
              Expect.equal (reading.Disregarded |> List.map (fun (p, _) -> p.Version)) [ "v2" ] "and named"
          }

          test "a rollback re-promotes the prior version and every earlier resolution stands" {
              let s = refitted ()

              let s =
                  submit (ok (Promotion.rollback line "ana" "the refit misbehaved" "2026-03-01T00:00:00Z" s.Record)) s

              Expect.equal (ModelLine.current line s.Record) (Some "v1") "back to the prior version"

              Expect.equal
                  (ModelLine.history line s.Record |> List.map (fun p -> p.Version))
                  [ "v1"; "v2"; "v1" ]
                  "nothing removed: the rollback is one more promotion"

              Expect.equal (ModelLine.resolveAt line "2026-01-15T00:00:00Z" s.Record) (Some "v1") "before the refit"
              Expect.equal (ModelLine.resolveAt line "2026-02-15T00:00:00Z" s.Record) (Some "v2") "while it was live"
              Expect.equal (ModelLine.resolveAt line "2026-03-01T00:00:00Z" s.Record) (Some "v1") "after the rollback"
              Expect.equal (ModelLine.resolveAt line "2025-12-31T00:00:00Z" s.Record) None "before the line began"
          }

          test "a line with one version has nothing to roll back to" {
              match Promotion.rollback line "ana" "why" "2026-03-01T00:00:00Z" (live ()).Record with
              | Error(NothingToRollBack "headline") -> ()
              | other -> failtestf "expected nothing to roll back, got %A" other
          }

          test "a promotion is refused at or before the line's latest instant" {
              let s = refitted ()

              match Promotion.promoteByPerson line "v1" "ana" "again" "2026-02-01T00:00:00Z" s.Record with
              | Error(NotAfterLatest _) -> ()
              | other -> failtestf "expected a refused instant, got %A" other
          }

          test "a rule promotes only a fork of the version the line resolves to" {
              let s =
                  refitted ()
                  |> candidateOn (key "h-spec" "ds-2") "ds-3" "v3" spec [ "fit", 0.80, Some kg ]

              // v3 is a fork of v2; the line rolls back to v1 before the rule is asked.
              let s =
                  submit (ok (Promotion.rollback line "ana" "why" "2026-03-01T00:00:00Z" s.Record)) s

              match
                  Promotion.promoteByRule
                      line
                      (rule stable)
                      "v3"
                      (key "h-spec" "ds-2")
                      (key "h-spec" "ds-3")
                      "2026-04-01T00:00:00Z"
                      s.Record
              with
              | Error(NotForkedFromLive("v3", "v1")) -> ()
              | other -> failtestf "expected a stale candidate, got %A" other
          }

          test "the shadow diff is byte-stable across a replay of the history" {
              let s =
                  live ()
                  |> candidate "v2" spec [ "fit", 0.78, Some kg; "spread", 2.5, None; "extra", 1.0, None ]

              let diffOf (e: Exploration) =
                  ok (Promotion.diff "v1" (key "h-spec" "ds-1") "v2" (key "h-spec" "ds-2") e)

              let replayed =
                  match Session.ofJsonl hashFn (Session.toJsonl s) with
                  | Ok r -> r
                  | Error e -> failtestf "replay: %s" e

              let a, b = diffOf s.Record, diffOf replayed.Record
              Expect.equal (ShadowDiff.render a) (ShadowDiff.render b) "the same bytes"
              Expect.equal (ShadowDiff.hash a) (ShadowDiff.hash b) "the same hash"
              Expect.equal a.OnlyCandidate [ "extra" ] "a metric one side reports is named, not compared"
              Expect.equal (a.Readings |> List.map (fun r -> r.Metric)) [ "fit"; "spread" ] "in Ordinal order"
          }

          test "a replay of the history reproduces every line resolution" {
              let s = refitted ()

              let s =
                  submit (ok (Promotion.rollback line "ana" "why" "2026-03-01T00:00:00Z" s.Record)) s

              let replayed =
                  match Session.ofJsonl hashFn (Session.toJsonl s) with
                  | Ok r -> r
                  | Error e -> failtestf "replay: %s" e

              Expect.equal (ModelLine.history line replayed.Record) (ModelLine.history line s.Record) "the same line"
          }

          test "units are compared by canonical text, never converted" {
              // The candidate reads `fit` in g, the live version in kg: a mismatch, never a reading.
              let s = live () |> candidate "v2" spec [ "fit", 780.0, Some g ]

              let d =
                  ok (Promotion.diff "v1" (key "h-spec" "ds-1") "v2" (key "h-spec" "ds-2") s.Record)

              Expect.equal (d.UnitMismatches |> List.map (fun u -> u.Metric)) [ "fit" ] "named as a mismatch"

              match PromotionRule.check d (List.head stable) with
              | Unreadable _ -> ()
              | other -> failtestf "expected unreadable, got %A" other

              // Both sides in kg, the band stated in g: unreadable again, for the band's own unit.
              let s = live () |> candidate "v2" spec [ "fit", 0.80, Some kg ]

              let d =
                  ok (Promotion.diff "v1" (key "h-spec" "ds-1") "v2" (key "h-spec" "ds-2") s.Record)

              match PromotionRule.check d (band "fit" (Some g) (BandComparator.NoWorseThanIncumbentBy 1.0)) with
              | Unreadable _ -> ()
              | other -> failtestf "expected unreadable, got %A" other
          }

          test "each comparator reads the declared direction and bound" {
              let s = live () |> candidate "v2" spec [ "fit", 0.90, Some kg ]

              let d =
                  ok (Promotion.diff "v1" (key "h-spec" "ds-1") "v2" (key "h-spec" "ds-2") s.Record)

              let verdict prefer c =
                  PromotionRule.check
                      d
                      { (band "fit" (Some kg) c) with
                          Prefer = prefer }

              Expect.equal (verdict PreferHigher (BandComparator.ValueAtLeast 0.9)) Holds "at least"
              Expect.equal (verdict PreferHigher (BandComparator.ValueAtMost 0.85)) Breaks "at most"
              Expect.equal (verdict PreferHigher (BandComparator.ImprovesOnIncumbentBy 0.05)) Holds "improves"
              Expect.equal (verdict PreferLower (BandComparator.ImprovesOnIncumbentBy 0.0)) Breaks "lower is better"
              Expect.equal (verdict PreferLower (BandComparator.NoWorseThanIncumbentBy 0.05)) Breaks "drifted too far"
              Expect.equal (verdict PreferHigher (BandComparator.WithinFractionOfIncumbent 0.2)) Holds "within 20%"
              Expect.equal (verdict PreferHigher (BandComparator.WithinFractionOfIncumbent 0.1)) Breaks "not within 10%"
          }

          test "the procedure's source names no domain statistic, consumer or product" {
              let source =
                  System.IO.File.ReadAllText(
                      System.IO.Path.Combine(CorpusFixtures.repoRoot (), "src", "Fuaran.Modelling", "Promotion.fs")
                  )

              let lowered = source.ToLowerInvariant()

              let named =
                  [ "forecast"
                    "coefficient"
                    "accuracy"
                    "rmse"
                    "mape"
                    "r-squared"
                    "holdout"
                    "elasticity"
                    "revenue" ]
                  // A word, not a substring: `mapError` is not a statistic.
                  |> List.filter (fun w -> System.Text.RegularExpressions.Regex.IsMatch(lowered, "\\b" + w + "s?\\b"))

              Expect.isEmpty named "the procedure reads declared quantities only"
          }

          test "PromotionRule.check returns Unreadable on NaN, Infinity, or negative tolerance/fraction" {
              let d: ShadowDiff =
                  { Live = "live"
                    LiveKey =
                      { SpecHash = "h"
                        DatasetVersion = "v1"
                        Seed = "1"
                        ProviderId = "p"
                        ProviderVersion = "1" }
                    Candidate = "cand"
                    CandidateKey =
                      { SpecHash = "h"
                        DatasetVersion = "v2"
                        Seed = "1"
                        ProviderId = "p"
                        ProviderVersion = "1" }
                    Change = Refit
                    Readings =
                      [ { Metric = "m"
                          Unit = None
                          Live = 1.0
                          Candidate = 1.0 } ]
                    UnitMismatches = []
                    NonFinite = []
                    OnlyLive = []
                    OnlyCandidate = [] }

              let mkBand comp : PromotionBand =
                  { Metric = "m"
                    Unit = None
                    Prefer = PreferHigher
                    Comparator = comp }

              for label, comp in
                  [ "ValueAtLeast nan", BandComparator.ValueAtLeast nan
                    "ValueAtMost infinity", BandComparator.ValueAtMost infinity
                    "ImprovesOnIncumbentBy nan", BandComparator.ImprovesOnIncumbentBy nan
                    "NoWorseThanIncumbentBy -0.1", BandComparator.NoWorseThanIncumbentBy -0.1
                    "WithinFractionOfIncumbent -0.5", BandComparator.WithinFractionOfIncumbent -0.5
                    "WithinFractionOfIncumbent infinity", BandComparator.WithinFractionOfIncumbent infinity ] do
                  match PromotionRule.check d (mkBand comp) with
                  | Unreadable _ -> ()
                  | other -> failtestf "%s expected Unreadable, got %A" label other
          } ]
