// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open Fuaran.Core

// ============================================================================
//  Promotion — one procedure for changing what a model line resolves to (D50).
//
//  A changed model is proposed, run in shadow beside the live one, promoted by
//  a declared rule or by a person, and rolled back by promoting the version it
//  replaced. Every step is an op the vocabulary already has:
//
//    * the candidate is a `Fork` of the live version;
//    * the shadow run is an `Annotate` of the candidate, and the diff is a pure
//      function of that outcome and the live version's, so it is re-derived
//      from the record rather than stored beside it;
//    * a promotion is a `Declare` against the line's invariant, then an
//      endorsing `Assent` by the line's declared party, at one instant, with
//      the rule or the person named;
//    * a rollback is a promotion of the version the current one replaced.
//
//  Nothing here is a threshold. A band is a declared rule over the diff; a rule
//  that declares no band promotes nothing, a rule nobody declared promotes
//  nothing, and a re-specification is never promoted by a rule. The metrics a
//  band reads are whatever names the dialect put in its diagnostics, read as
//  declared quantities and compared in their own unit, by canonical text.
// ============================================================================

/// A model line as a consumer declares it: a stable name, and the declared party class whose
/// endorsement moves it.
///
/// The party is declared policy data (`Policy.Parties`), so who may move a line is answered by
/// the same default-deny table that answers every other "who may".
type ModelLine = { Name: string; Party: PartyClassId }

/// Who authorised one promotion.
type PromotionAuthority =
    /// A declared rule: its id, the version of its declared bands, and the person who declared
    /// them. A rule acts in its declarer's name, and the record says whose.
    | ByRule of rule: string * version: int * declaredBy: string
    /// A person, by id.
    | ByPerson of person: string

/// Whether a candidate changes the specification or only what it was fitted on.
type SpecChange =
    /// The same specification as the version it would replace — the same dialect and the same
    /// spec hash. The data, the seed or the provider moved; the decision did not.
    | Refit
    /// A different specification. A person decides it, always.
    | Respecification

/// One metric both sides of a shadow run report, in one unit.
type ShadowReading =
    { Metric: string
      Unit: UnitOfMeasure option
      Live: float
      Candidate: float }

/// One metric both sides report in DIFFERENT units. Never compared, never converted (D39).
type ShadowUnitMismatch =
    { Metric: string
      Live: UnitOfMeasure option
      Candidate: UnitOfMeasure option }

/// The candidate against the live version, metric by metric: a pure function of the two outcome
/// snapshots it names, so two hosts reading one record derive the same diff to the byte.
type ShadowDiff =
    {
        Live: StateId
        LiveKey: CompositeKey
        Candidate: StateId
        CandidateKey: CompositeKey
        Change: SpecChange
        /// Metrics both sides report in one unit with finite values, by metric name, Ordinal.
        Readings: ShadowReading list
        /// Metrics both sides report in two different units.
        UnitMismatches: ShadowUnitMismatch list
        /// Metrics with a non-finite value on either side.
        NonFinite: string list
        /// Metrics only the live version reports.
        OnlyLive: string list
        /// Metrics only the candidate reports.
        OnlyCandidate: string list
    }

/// How a band judges a metric. The labels are the ones a refresh loop declares its tolerances
/// in; "incumbent" is the live version.
[<RequireQualifiedAccess>]
type BandComparator =
    /// The candidate's value is at least `threshold`.
    | ValueAtLeast of threshold: float
    /// The candidate's value is at most `threshold`.
    | ValueAtMost of threshold: float
    /// The candidate beats the live version, in the band's preferred direction, by more than
    /// `margin`.
    | ImprovesOnIncumbentBy of margin: float
    /// The candidate is worse than the live version, in the preferred direction, by at most
    /// `tolerance`. An improvement always holds.
    | NoWorseThanIncumbentBy of tolerance: float
    /// `|candidate - live|` is at most `|live| * fraction`, in either direction: a sharp move the
    /// favourable way is as much a reason to look as one the other way.
    | WithinFractionOfIncumbent of fraction: float

[<RequireQualifiedAccess>]
module BandComparator =

    let label (c: BandComparator) : string =
        match c with
        | BandComparator.ValueAtLeast _ -> "at-least"
        | BandComparator.ValueAtMost _ -> "at-most"
        | BandComparator.ImprovesOnIncumbentBy _ -> "improves-on-incumbent-by"
        | BandComparator.NoWorseThanIncumbentBy _ -> "no-worse-than-incumbent-by"
        | BandComparator.WithinFractionOfIncumbent _ -> "within-fraction-of-incumbent"

/// One declared band: which metric, in which unit, which way it improves, and how it is judged.
type PromotionBand =
    {
        Metric: string
        /// The unit the band is stated in. It reads a metric only where both sides state exactly
        /// this unit, by canonical text; `None` reads only readings that state none (D40).
        Unit: UnitOfMeasure option
        Prefer: MetricPreference
        Comparator: BandComparator
    }

/// A declared promotion rule: the bands a refit must hold for the rule to promote it.
type PromotionRule =
    {
        RuleId: string
        /// The declarer's version of the bands. A changed band under an unchanged version makes
        /// two different rules read as one in the record.
        Version: int
        /// Who declared the bands. A rule nobody declared promotes nothing.
        DeclaredBy: string
        /// Every band must hold. EMPTY PROMOTES NOTHING — a rule that asks no question has not
        /// said yes.
        Bands: PromotionBand list
    }

/// What one band said about one diff.
type BandVerdict =
    | Holds
    | Breaks
    /// The band could not be read: a side lacks the metric, a reading is non-finite, or a unit is
    /// not the band's. Never read as holding.
    | Unreadable of reason: string

type BandCheck =
    { Band: PromotionBand
      Verdict: BandVerdict }

/// Why a rule may not promote a candidate. A person still may.
type RuleRefusal =
    /// The rule declares no band.
    | NoBands of rule: string
    /// The rule names no declarer.
    | NoDeclarer of rule: string
    /// The candidate changes the specification.
    | NotARefit
    /// A band was read and did not hold.
    | BandBroken of metric: string * comparator: string
    /// A band could not be read.
    | BandUnreadable of metric: string * reason: string

/// The rule's judgement of one diff: every band's verdict, and every reason it may not promote.
type RuleJudgement =
    { Rule: string
      Version: int
      Checks: BandCheck list
      Refusals: RuleRefusal list }

/// One promotion as the record holds it.
type LinePromotion =
    {
        Line: string
        Version: StateId
        /// What the line resolved to just before; `None` for its first promotion.
        Prior: StateId option
        /// When the promotion took effect: the declaration's and the assent's shared instant.
        At: string
        Authority: PromotionAuthority
        /// Against the prior version; `None` for the first promotion.
        Change: SpecChange option
        Justification: string
    }

/// A line read off a record: the promotions it honours, in order, and the ones it does not.
type LineReading =
    {
        Line: string
        Promotions: LinePromotion list
        /// Promotions the record holds and the line does not honour, each with why: a rule
        /// promotion of a re-specification, or of a line's first version. A builder that could not
        /// write one does not stop a record from carrying one, so the read holds the rule too.
        Disregarded: (LinePromotion * string) list
    }

/// Why a promotion step was not built.
type PromotionRefusal =
    | UnnamedLine
    | UnknownVersion of StateId
    /// A killed version is a decision; promoting it is re-curating it as kept first.
    | KilledVersion of StateId
    /// The line has no promoted version, so there is nothing to fork from or to compare with.
    | NoLiveVersion of line: string
    | AlreadyCurrent of StateId
    /// A rule promotes only a candidate forked from the version the line resolves to now.
    | NotForkedFromLive of candidate: StateId * live: StateId
    | NoOutcome of StateId * CompositeKey
    | RuleDeclined of RuleJudgement
    | UnreasonedPromotion
    /// A person's id is empty, or reads as a rule's.
    | InvalidPerson of string
    /// A promotion takes effect strictly after the line's latest, so the order is the record's.
    | NotAfterLatest of at: string * latest: string
    /// The line has had one version and no other, so there is none to return to.
    | NothingToRollBack of line: string

/// Why a governed submission of promotion ops did not land.
type PromotionSubmitFailure =
    | PromotionPolicyBlocked of PolicyRefusal
    | PromotionPartyRefused of AssentRefusal
    | PromotionFoldRejected of index: int * Rejection

[<RequireQualifiedAccess>]
module RuleRefusal =

    let describe (r: RuleRefusal) : string =
        match r with
        | NoBands rule ->
            "rule '"
            + rule
            + "' declares no band, and a rule that asks nothing promotes nothing"
        | NoDeclarer rule -> "rule '" + rule + "' names nobody as its declarer"
        | NotARefit -> "the candidate changes the specification, and only a person promotes that"
        | BandBroken(metric, comparator) -> "the " + comparator + " band on '" + metric + "' does not hold"
        | BandUnreadable(metric, reason) -> "the band on '" + metric + "' could not be read: " + reason

[<RequireQualifiedAccess>]
module PromotionRefusal =

    let describe (r: PromotionRefusal) : string =
        match r with
        | UnnamedLine -> "the line has no name"
        | UnknownVersion id -> "no such state: '" + id + "'"
        | KilledVersion id -> "state '" + id + "' is killed — re-curate it as kept before promoting it"
        | NoLiveVersion line -> "line '" + line + "' has no promoted version yet"
        | AlreadyCurrent id -> "line already resolves to '" + id + "'"
        | NotForkedFromLive(candidate, live) ->
            "candidate '" + candidate + "' is not a fork of the live version '" + live + "'"
        | NoOutcome(id, key) ->
            "state '"
            + id
            + "' carries no outcome for spec hash "
            + key.SpecHash
            + " on vintage '"
            + key.DatasetVersion
            + "'"
        | RuleDeclined j ->
            "rule '"
            + j.Rule
            + "' may not promote: "
            + (j.Refusals |> List.map RuleRefusal.describe |> String.concat "; ")
        | UnreasonedPromotion -> "a promotion by a person carries a reason"
        | InvalidPerson p -> "'" + p + "' is not a person's id"
        | NotAfterLatest(at, latest) -> "a promotion at " + at + " is not after the line's latest, at " + latest
        | NothingToRollBack line -> "line '" + line + "' has no earlier version to return to"

[<RequireQualifiedAccess>]
module ShadowDiff =

    let private unitText (u: UnitOfMeasure option) : string option = u |> Option.map Unit.render

    let private finite (x: float) =
        not (System.Double.IsNaN x || System.Double.IsInfinity x)

    let private ordinal (xs: string list) =
        xs |> List.sortWith (fun a b -> System.String.CompareOrdinal(a, b))

    /// The change a candidate makes against the version it would replace.
    let change (live: SpecPayload) (candidate: SpecPayload) : SpecChange =
        if live.Dialect = candidate.Dialect && live.SpecHash = candidate.SpecHash then
            Refit
        else
            Respecification

    /// The diff of two outcome snapshots. Pure: the same two snapshots give the same diff.
    let between
        (live: StateId * SpecPayload * OutcomeSnapshot)
        (candidate: StateId * SpecPayload * OutcomeSnapshot)
        : ShadowDiff =
        let liveId, livePayload, liveSnap = live
        let candId, candPayload, candSnap = candidate

        let names (o: OutcomeSnapshot) =
            o.Diagnostics |> Map.toList |> List.map fst |> Set.ofList

        let both = Set.intersect (names liveSnap) (names candSnap) |> Set.toList |> ordinal

        let classified =
            both
            |> List.map (fun m ->
                let lv, cv = liveSnap.Diagnostics.[m], candSnap.Diagnostics.[m]

                let lu, cu =
                    Map.tryFind m liveSnap.DiagnosticUnits, Map.tryFind m candSnap.DiagnosticUnits

                if not (finite lv && finite cv) then
                    m, Choice3Of3()
                elif SeriesUnits.agree lu cu then
                    m,
                    Choice1Of3
                        { ShadowReading.Metric = m
                          Unit = lu
                          Live = lv
                          Candidate = cv }
                else
                    m,
                    Choice2Of3
                        { ShadowUnitMismatch.Metric = m
                          Live = lu
                          Candidate = cu })

        { ShadowDiff.Live = liveId
          LiveKey = liveSnap.Key
          Candidate = candId
          CandidateKey = candSnap.Key
          Change = change livePayload candPayload
          Readings =
            classified
            |> List.choose (fun (_, c) ->
                match c with
                | Choice1Of3 r -> Some r
                | _ -> None)
          UnitMismatches =
            classified
            |> List.choose (fun (_, c) ->
                match c with
                | Choice2Of3 u -> Some u
                | _ -> None)
          NonFinite =
            classified
            |> List.choose (fun (m, c) ->
                match c with
                | Choice3Of3() -> Some m
                | _ -> None)
          OnlyLive = Set.difference (names liveSnap) (names candSnap) |> Set.toList |> ordinal
          OnlyCandidate = Set.difference (names candSnap) (names liveSnap) |> Set.toList |> ordinal }

    let private unitJ (u: UnitOfMeasure option) : (string * JVal) list =
        match unitText u with
        | Some t -> [ "unit", JStr t ]
        | None -> []

    /// The diff as canonical JSON. Every list is already in a canonical order, an absent unit is
    /// an absent key, and every number is finite, so the bytes are a function of the diff alone.
    let encode (d: ShadowDiff) : JVal =
        JObj
            [ "live", JObj [ "state", JStr d.Live; "key", Wire.encodeCompositeKey d.LiveKey ]
              "candidate", JObj [ "state", JStr d.Candidate; "key", Wire.encodeCompositeKey d.CandidateKey ]
              "change",
              JStr(
                  match d.Change with
                  | Refit -> "refit"
                  | Respecification -> "respecification"
              )
              "readings",
              JArr(
                  d.Readings
                  |> List.map (fun r ->
                      JObj(
                          [ "metric", JStr r.Metric
                            "live", JFloat r.Live
                            "candidate", JFloat r.Candidate ]
                          @ unitJ r.Unit
                      ))
              )
              "unitMismatches",
              JArr(
                  d.UnitMismatches
                  |> List.map (fun u ->
                      JObj(
                          [ "metric", JStr u.Metric ]
                          @ (unitText u.Live |> Option.map (fun t -> "live", JStr t) |> Option.toList)
                          @ (unitText u.Candidate
                             |> Option.map (fun t -> "candidate", JStr t)
                             |> Option.toList)
                      ))
              )
              "nonFinite", JArr(d.NonFinite |> List.map JStr)
              "onlyLive", JArr(d.OnlyLive |> List.map JStr)
              "onlyCandidate", JArr(d.OnlyCandidate |> List.map JStr) ]

    let render (d: ShadowDiff) : string =
        Canonical.write Rendering.CrossHost (encode d)

    /// SHA-256 over the canonical bytes, `sha256:`-prefixed lowercase hex.
    let hash (d: ShadowDiff) : string =
        "sha256:"
        + (System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(render d))
           |> Array.map (fun b -> b.ToString "x2")
           |> String.concat "")

[<RequireQualifiedAccess>]
module PromotionRule =

    let private finite (x: float) =
        not (System.Double.IsNaN x || System.Double.IsInfinity x)

    /// How far the candidate leads the live version, in the preferred direction.
    let private lead (prefer: MetricPreference) (live: float) (candidate: float) : float =
        match prefer with
        | PreferHigher -> candidate - live
        | PreferLower -> live - candidate

    /// One band against one diff. A band whose metric the diff cannot compare in the band's unit
    /// is unreadable, never held.
    let check (diff: ShadowDiff) (band: PromotionBand) : BandVerdict =
        let reading = diff.Readings |> List.tryFind (fun r -> r.Metric = band.Metric)

        let orNone (u: UnitOfMeasure option) =
            u |> Option.map Unit.render |> Option.defaultValue "no unit"

        let invalidComparator =
            match band.Comparator with
            | BandComparator.ValueAtLeast t
            | BandComparator.ValueAtMost t when not (finite t) -> Some "the band threshold is not finite"
            | BandComparator.ImprovesOnIncumbentBy m when not (finite m) -> Some "the band margin is not finite"
            | BandComparator.NoWorseThanIncumbentBy t when not (finite t) || t < 0.0 ->
                Some "the band tolerance must be finite and non-negative"
            | BandComparator.WithinFractionOfIncumbent f when not (finite f) || f < 0.0 ->
                Some "the band fraction must be finite and non-negative"
            | _ -> None

        match invalidComparator, reading with
        | Some reason, _ -> Unreadable reason
        | None, Some r when not (SeriesUnits.agree band.Unit r.Unit) ->
            Unreadable(
                "the band is stated in "
                + orNone band.Unit
                + " and both sides read "
                + orNone r.Unit
            )
        | None, Some r when not (finite r.Live && finite r.Candidate) ->
            Unreadable "a side reads it as a non-finite number"
        | None, Some r ->
            match band.Comparator with
            | BandComparator.ValueAtLeast t -> if r.Candidate >= t then Holds else Breaks
            | BandComparator.ValueAtMost t -> if r.Candidate <= t then Holds else Breaks
            | BandComparator.ImprovesOnIncumbentBy m ->
                let d = lead band.Prefer r.Live r.Candidate

                if not (finite d) then
                    Unreadable "the lead over the incumbent is not finite"
                elif d > m then
                    Holds
                else
                    Breaks
            | BandComparator.NoWorseThanIncumbentBy t ->
                let d = lead band.Prefer r.Live r.Candidate

                if not (finite d) then
                    Unreadable "the lead over the incumbent is not finite"
                elif d >= -t then
                    Holds
                else
                    Breaks
            | BandComparator.WithinFractionOfIncumbent f ->
                let delta = abs (r.Candidate - r.Live)
                let bound = abs r.Live * f

                if not (finite delta && finite bound) then
                    Unreadable "the fractional band comparison is not finite"
                elif delta <= bound then
                    Holds
                else
                    Breaks
        | None, None ->
            if diff.UnitMismatches |> List.exists (fun u -> u.Metric = band.Metric) then
                Unreadable "the two sides read it in different units"
            elif List.contains band.Metric diff.NonFinite then
                Unreadable "a side reads it as a non-finite number"
            else
                Unreadable "not both sides report it"

    /// The rule's judgement of one diff. Default-deny: no band, no declarer or a
    /// re-specification each refuse, whatever the bands say.
    let judge (rule: PromotionRule) (diff: ShadowDiff) : RuleJudgement =
        let checks =
            rule.Bands
            |> List.map (fun b ->
                { BandCheck.Band = b
                  Verdict = check diff b })

        let refusals =
            [ if List.isEmpty rule.Bands then
                  NoBands rule.RuleId
              if rule.DeclaredBy.Trim() = "" then
                  NoDeclarer rule.RuleId
              if diff.Change = Respecification then
                  NotARefit
              for c in checks do
                  match c.Verdict with
                  | Holds -> ()
                  | Breaks -> BandBroken(c.Band.Metric, BandComparator.label c.Band.Comparator)
                  | Unreadable reason -> BandUnreadable(c.Band.Metric, reason) ]

        { Rule = rule.RuleId
          Version = rule.Version
          Checks = checks
          Refusals = refusals }

[<RequireQualifiedAccess>]
module ModelLine =

    let private rulePrefix = "rule:"

    /// The invariant a promotion declares against: `line:<name>`. Reserved — a dialect that named
    /// one of its own invariants this way would have its declarations read as promotions.
    let invariant (line: ModelLine) : string = "line:" + line.Name

    /// How a rule signs the assent it records: `rule:<id>@v<version>`.
    let ruleSignature (ruleId: string) (version: int) : string =
        rulePrefix + ruleId + "@v" + string version

    let private authorityOf (d: DivergenceDeclaration) (a: AssentRecord) : PromotionAuthority =
        let signer = a.AssentedBy

        if signer.StartsWith rulePrefix then
            let body = signer.Substring rulePrefix.Length
            let at = body.LastIndexOf "@v"

            match
                (if at > 0 then
                     System.Int32.TryParse(body.Substring(at + 2))
                 else
                     false, 0)
            with
            | true, v -> ByRule(body.Substring(0, at), v, d.DeclaredBy)
            | _ -> ByRule(body, 0, d.DeclaredBy)
        else
            ByPerson signer

    /// Read a line off a record.
    ///
    /// A promotion is a declaration against the line's invariant on a state, paired with an
    /// endorsement of that state by the line's party at the same instant. They are taken in time
    /// order (Ordinal over the recorded instants, ties in exploration order), each one's prior is
    /// the version honoured before it, and a rule promotion that is not a refit of its prior is
    /// disregarded rather than honoured.
    let read (line: ModelLine) (e: Exploration) : LineReading =
        let key = invariant line

        let raw =
            Query.states e
            |> List.collect (fun s ->
                s.Divergences
                |> List.filter (fun d -> d.InvariantId = key)
                |> List.choose (fun d ->
                    s.Assents
                    |> List.tryFind (fun a ->
                        a.Party = line.Party && a.Verdict = Endorse && a.AssentedAt = d.DeclaredAt)
                    |> Option.map (fun a -> s, d, a)))
            |> List.sortWith (fun (_, d1, _) (_, d2, _) -> System.String.CompareOrdinal(d1.DeclaredAt, d2.DeclaredAt))

        let step (honoured: LinePromotion list, disregarded) (s: SpecState, d: DivergenceDeclaration, a) =
            let prior = List.tryLast honoured |> Option.map (fun p -> p.Version)

            let change =
                prior
                |> Option.bind (fun p -> Query.tryState p e)
                |> Option.map (fun p -> ShadowDiff.change p.Payload s.Payload)

            let p =
                { LinePromotion.Line = line.Name
                  Version = s.Id
                  Prior = prior
                  At = d.DeclaredAt
                  Authority = authorityOf d a
                  Change = change
                  Justification = d.Justification }

            match p.Authority, change with
            | ByRule _, None -> honoured, disregarded @ [ p, "a rule cannot promote a line's first version" ]
            | ByRule _, Some Respecification ->
                honoured, disregarded @ [ p, "a rule cannot promote a re-specification" ]
            | _ -> honoured @ [ p ], disregarded

        let honoured, disregarded = raw |> List.fold step ([], [])

        { LineReading.Line = line.Name
          Promotions = honoured
          Disregarded = disregarded }

    /// The line's promotion history, in order.
    let history (line: ModelLine) (e: Exploration) : LinePromotion list = (read line e).Promotions

    /// What the line resolves to now.
    let current (line: ModelLine) (e: Exploration) : StateId option =
        history line e |> List.tryLast |> Option.map (fun p -> p.Version)

    /// What the line resolved to at `asOf`: the latest promotion whose instant is at or before it,
    /// compared Ordinal — so instants are written in one canonical form (ISO 8601, UTC).
    let resolveAt (line: ModelLine) (asOf: string) (e: Exploration) : StateId option =
        history line e
        |> List.filter (fun p -> System.String.CompareOrdinal(p.At, asOf) <= 0)
        |> List.tryLast
        |> Option.map (fun p -> p.Version)

[<RequireQualifiedAccess>]
module Promotion =

    let private requireLine (line: ModelLine) =
        if line.Name.Trim() = "" then Error UnnamedLine else Ok()

    let private requireVersion (id: StateId) (e: Exploration) : Result<SpecState, PromotionRefusal> =
        match Query.tryState id e with
        | None -> Error(UnknownVersion id)
        | Some s when Query.isKilled s -> Error(KilledVersion id)
        | Some s -> Ok s

    let private requireLive (line: ModelLine) (e: Exploration) : Result<StateId, PromotionRefusal> =
        match ModelLine.current line e with
        | Some live -> Ok live
        | None -> Error(NoLiveVersion line.Name)

    let private requireOutcome (s: SpecState) (key: CompositeKey) : Result<OutcomeSnapshot, PromotionRefusal> =
        match s.Outcomes |> List.tryFind (fun o -> o.Key = key) with
        | Some o -> Ok o
        | None -> Error(NoOutcome(s.Id, key))

    let private requireAfterLatest (line: ModelLine) (at: string) (e: Exploration) =
        match ModelLine.history line e |> List.tryLast with
        | Some p when System.String.CompareOrdinal(at, p.At) <= 0 -> Error(NotAfterLatest(at, p.At))
        | _ -> Ok()

    let private requirePerson (person: string) =
        if person.Trim() = "" || person.StartsWith "rule:" then
            Error(InvalidPerson person)
        else
            Ok()

    /// Propose a candidate: a fork of the version the line resolves to now.
    let propose
        (line: ModelLine)
        (candidate: StateId)
        (label: string)
        (payload: SpecPayload)
        (e: Exploration)
        : Result<ExplorationOp, PromotionRefusal> =
        requireLine line
        |> Result.bind (fun () -> requireLive line e)
        |> Result.map (fun live ->
            Fork
                { StateId = candidate
                  From = live
                  Label = label
                  Payload = payload })

    /// The diff of two outcomes the record already carries, named by their composite keys.
    let diff
        (live: StateId)
        (liveKey: CompositeKey)
        (candidate: StateId)
        (candidateKey: CompositeKey)
        (e: Exploration)
        : Result<ShadowDiff, PromotionRefusal> =
        match Query.tryState live e, Query.tryState candidate e with
        | None, _ -> Error(UnknownVersion live)
        | _, None -> Error(UnknownVersion candidate)
        | Some l, Some c ->
            requireOutcome l liveKey
            |> Result.bind (fun lo ->
                requireOutcome c candidateKey
                |> Result.map (fun co -> ShadowDiff.between (l.Id, l.Payload, lo) (c.Id, c.Payload, co)))

    /// Record a shadow run: the candidate's outcome as an `Annotate`, and the diff against the
    /// live version's outcome named by `liveKey`. The diff is the one `diff` derives from the record
    /// once the op is folded.
    let shadow
        (line: ModelLine)
        (liveKey: CompositeKey)
        (candidate: StateId)
        (outcome: OutcomeSnapshot)
        (e: Exploration)
        : Result<ExplorationOp * ShadowDiff, PromotionRefusal> =
        requireLine line
        |> Result.bind (fun () -> requireLive line e)
        |> Result.bind (fun live ->
            match Query.tryState live e, Query.tryState candidate e with
            | Some l, Some c ->
                requireOutcome l liveKey
                |> Result.map (fun lo ->
                    Annotate
                        { StateId = candidate
                          Snapshot = outcome },
                    ShadowDiff.between (l.Id, l.Payload, lo) (c.Id, c.Payload, outcome))
            | _, None -> Error(UnknownVersion candidate)
            | None, _ -> Error(UnknownVersion live))

    let private promotionOps
        (line: ModelLine)
        (version: StateId)
        (justification: string)
        (declaredBy: string)
        (signedBy: string)
        (reason: string)
        (at: string)
        : ExplorationOp list =
        [ Declare
              { StateId = version
                Declaration =
                  { InvariantId = ModelLine.invariant line
                    Justification = justification
                    DeclaredBy = declaredBy
                    DeclaredAt = at } }
          Assent
              { StateId = version
                Record =
                  { Party = line.Party
                    Verdict = Endorse
                    Reason = reason
                    AssentedBy = signedBy
                    AssentedAt = at } } ]

    /// Promote by rule: the candidate is a fork of the live version, both outcomes named are on the
    /// record, the candidate is a refit, and every declared band holds over the diff the record
    /// derives. Otherwise refused, with the rule's whole judgement — and nothing moves.
    let promoteByRule
        (line: ModelLine)
        (rule: PromotionRule)
        (candidate: StateId)
        (liveKey: CompositeKey)
        (candidateKey: CompositeKey)
        (at: string)
        (e: Exploration)
        : Result<ExplorationOp list, PromotionRefusal> =
        requireLine line
        |> Result.bind (fun () -> requireLive line e)
        |> Result.bind (fun live ->
            requireVersion candidate e
            |> Result.bind (fun c ->
                if c.Origin <> ForkedFrom live then
                    Error(NotForkedFromLive(candidate, live))
                else
                    diff live liveKey candidate candidateKey e)
            |> Result.bind (fun d ->
                let judgement = PromotionRule.judge rule d

                if not (List.isEmpty judgement.Refusals) then
                    Error(RuleDeclined judgement)
                else
                    requireAfterLatest line at e
                    |> Result.map (fun () ->
                        let reason =
                            "rule '"
                            + rule.RuleId
                            + "' v"
                            + string rule.Version
                            + ": a refit of '"
                            + live
                            + "' holding "
                            + string (List.length rule.Bands)
                            + " declared band(s) over shadow diff "
                            + ShadowDiff.hash d

                        promotionOps
                            line
                            candidate
                            reason
                            rule.DeclaredBy
                            (ModelLine.ruleSignature rule.RuleId rule.Version)
                            reason
                            at)))

    /// Promote by a person: any kept or uncurated version, a refit or a re-specification, with the
    /// person's reason.
    let promoteByPerson
        (line: ModelLine)
        (version: StateId)
        (person: string)
        (reason: string)
        (at: string)
        (e: Exploration)
        : Result<ExplorationOp list, PromotionRefusal> =
        requireLine line
        |> Result.bind (fun () -> requirePerson person)
        |> Result.bind (fun () ->
            if reason.Trim() = "" then
                Error UnreasonedPromotion
            else
                Ok())
        |> Result.bind (fun () -> requireVersion version e)
        |> Result.bind (fun _ ->
            if ModelLine.current line e = Some version then
                Error(AlreadyCurrent version)
            else
                requireAfterLatest line at e)
        |> Result.map (fun () -> promotionOps line version reason person person reason at)

    /// Roll back: promote, by a person, the version the current one replaced. Nothing is removed;
    /// the rollback is one more promotion on the record.
    let rollback
        (line: ModelLine)
        (person: string)
        (reason: string)
        (at: string)
        (e: Exploration)
        : Result<ExplorationOp list, PromotionRefusal> =
        match ModelLine.history line e |> List.tryLast with
        | Some { Prior = Some prior } -> promoteByPerson line prior person reason at e
        | _ -> Error(NothingToRollBack line.Name)

    /// The capabilities a subject needs to run the whole procedure on one line: fork, annotate,
    /// declare, assent, and speak as the line's party.
    let capabilities (line: ModelLine) : Capability list =
        [ MayEmit ForkKind
          MayEmit AnnotateKind
          MayEmit DeclareKind
          MayEmit AssentKind
          MayAssentAs line.Party ]

    /// Submit promotion ops through the policy, all or none: every op kind granted, every assent's
    /// party declared and granted, and the whole sequence folded against the record, before any
    /// op is appended.
    let submit
        (hashFn: HashFn)
        (policy: Policy)
        (subject: string)
        (actor: Actor)
        (ops: ExplorationOp list)
        (s: Session)
        : Result<Session, PromotionSubmitFailure> =
        let gate op =
            Policy.authoriseOp policy subject op
            |> Result.mapError PromotionPolicyBlocked
            |> Result.bind (fun () ->
                match op with
                | Assent a ->
                    PartyAssent.record (Policy.parties policy) a.StateId a.Record
                    |> Result.mapError PromotionPartyRefused
                    |> Result.bind (fun _ ->
                        Policy.authoriseAssent policy subject a.Record.Party
                        |> Result.mapError PromotionPolicyBlocked)
                | _ -> Ok())

        let gated =
            ops |> List.fold (fun acc op -> acc |> Result.bind (fun () -> gate op)) (Ok())

        gated
        |> Result.bind (fun () ->
            Reducer.applyAll ops s.Record
            |> Result.mapError PromotionFoldRejected
            |> Result.bind (fun _ -> Session.submitAll hashFn actor ops s |> Result.mapError PromotionFoldRejected))
