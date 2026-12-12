// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open Fuaran.Core

// ============================================================================
//  Output criteria (D46).
//
//  What a model SAYS is part of its quality, and the manager carries it without
//  ever interpreting a quantity. A dialect computes an OUTPUT SNAPSHOT from a
//  fitted artifact: named, unit-carrying, scoped values. A CRITERION is data: a
//  quantity, an expectation of it, a force, an opaque source and a strength.
//  Evaluating a criteria set against a snapshot is a pure function, and its
//  answer is a SCORECARD: one row per criterion, each showing its verdict, the
//  value read, the margin to the expectation, and where the expectation came
//  from and how firmly.
//
//  The manager's numerical work here is what it is everywhere else: comparisons.
//  A sign, a band, an order, a distance against a stated maximum. Nothing is
//  converted between units (D39, D40), nothing is normalised across criteria,
//  and nothing folds a scorecard into one number.
//
//  This file comes first in the build because the folded record carries
//  snapshots and scorecards, and it needs nothing but the substrate's units and
//  its canonical JSON to say what they are.
// ============================================================================

/// A quantity's value, in the shapes the Fact kernel gives a fact's value: one number, the
/// bounds of a range, named buckets, or a label. Mirrored by shape rather than shared by
/// type: the manager takes no dependency on a fact library, and a consumer that asserts a
/// snapshot as facts maps each case onto its namesake without reinterpreting anything.
type QuantityValue =
    | Scalar of float
    /// `low` <= `high`. The bounds of a range, not a probabilistic claim.
    | Interval of low: float * high: float
    /// Named buckets or quantiles. Carried, never compared: what a bucket name means is the
    /// dialect's, and the manager would have to know it to compare two of them.
    | Distribution of buckets: Map<string, float>
    /// A label from the dialect's own declared vocabulary — the value a `Shape` expectation
    /// reads.
    | Categorical of string

/// One named value a dialect reads off a fitted artifact.
///
/// `Scope` qualifies the name — the part of the model the value is about — and is opaque
/// here exactly as the name is. The empty scope is the whole model. `Unit` is the value's
/// unit as canonical text admits it (D39); `None` states none.
type Quantity =
    {
        Name: string
        Scope: string
        Unit: UnitOfMeasure option
        Value: QuantityValue
        /// The routine that computed the value (D53), where one did. Omitted on the wire when
        /// absent, so a snapshot read before routines existed keeps its bytes.
        Routine: RoutineRef option
    }

/// What a dialect read off one fitted artifact: deterministic from the artifact and the
/// vintage it was fitted on, and recorded beside the statistical outcome under the same
/// composite key.
type OutputSnapshot = { Quantities: Quantity list }

/// The kinds of expectation a criterion may state. A dialect's quantity catalogue says
/// which of them apply to each quantity it reports.
type ExpectationKind =
    | SignKind
    | BandKind
    | OrderingKind
    | ShapeKind
    | StabilityKind
    | ConcordanceKind

[<RequireQualifiedAccess>]
module ExpectationKind =

    let all =
        [ SignKind; BandKind; OrderingKind; ShapeKind; StabilityKind; ConcordanceKind ]

    let encode (k: ExpectationKind) : string =
        match k with
        | SignKind -> "sign"
        | BandKind -> "band"
        | OrderingKind -> "ordering"
        | ShapeKind -> "shape"
        | StabilityKind -> "stability"
        | ConcordanceKind -> "concordance"

    let tryParse (s: string) : Result<ExpectationKind, string> =
        match all |> List.tryFind (fun k -> encode k = s) with
        | Some k -> Ok k
        | None ->
            Error(
                "unknown expectation kind '"
                + s
                + "' (expected one of "
                + (all |> List.map encode |> String.concat " | ")
                + ")"
            )

/// One entry of a dialect's quantity catalogue: a quantity it reports, the unit it reports
/// it in, the expectation kinds that apply to it, and — where `Shape` applies — the shape
/// labels it can report. The catalogue is how a criteria set is checked BEFORE a run rather
/// than discovered to be meaningless during one.
type QuantityDeclaration =
    { Name: string
      Unit: UnitOfMeasure option
      Admits: ExpectationKind list
      Shapes: string list
      Description: string }

/// Which side of zero a value is expected on.
type Polarity =
    | Positive
    | Negative

/// What a `Stability` expectation measures movement against.
type StabilityBaseline =
    /// The model currently in use.
    | LiveModel
    /// The same branch on the previous vintage.
    | PreviousVintage
    /// Every sibling supplied, each within the maximum move.
    | SiblingSet

/// Where an expectation came from: an opaque reference the manager carries and never
/// resolves — a norm, an experiment, a document, a person's judgement.
type SourceRef = SourceRef of string

[<RequireQualifiedAccess>]
module SourceRef =

    let value (SourceRef s) : string = s

/// What a criterion expects of its quantity. Every number is in the criterion's `Unit`.
type Expectation =
    /// Strictly on the stated side of zero. For an interval, the whole interval.
    | Sign of Polarity
    /// Inside `[low, high]`, inclusive. For an interval, the whole interval.
    | Band of low: float * high: float
    /// The quantity, read in each listed scope, does not increase down the list.
    | Ordering of scopes: string list
    /// The dialect reports this shape label for the quantity.
    | Shape of shapeId: string
    /// Within `maxMove` of the same quantity on the baseline.
    | Stability of maxMove: float * against: StabilityBaseline
    /// Within `tolerance` of the value the evidence states.
    | Concordance of evidence: SourceRef * value: float * tolerance: float

/// What a criterion does with its verdict.
type Force =
    /// A failure removes the branch from what is compared (indistinguishability today; the
    /// front and pruning in data#13).
    | Hard
    /// Scored: the verdict and margin count, weighted, and decide nothing alone.
    | Soft of weight: float
    /// Shown, and never acts.
    | Report

/// How much evidence stands behind an expectation. Shown on every row of every scorecard
/// and gating nothing (M5): any criterion may be hard, whatever its strength.
type Strength =
    | Firm
    | Typical
    | Weak

/// One declared output criterion.
type Criterion =
    {
        /// Stable, author-minted, distinct within a set.
        Id: string
        /// The quantity's name, as the dialect's catalogue spells it.
        Quantity: string
        /// The scope it is read in; empty for the whole model. An `Ordering` names its own
        /// scopes and reads this one not at all.
        Scope: string
        /// The unit the expectation's numbers are stated in. A quantity reported in another
        /// unit is not compared (D39).
        Unit: UnitOfMeasure option
        Expectation: Expectation
        Force: Force
        Source: SourceRef
        Strength: Strength
        /// The routine whose quantity the criterion reads (D53), where it names one. Part of the
        /// set's hash, so the routine a run is judged through is pre-registered with the set,
        /// and swapping it is a change of rules. Omitted when absent, so a set naming none keeps
        /// its hash.
        Routine: RoutineRef option
    }

/// One criterion's answer.
type Verdict =
    | Pass
    | Fail
    /// The comparison could not be made, and why: the quantity is absent, is in another unit,
    /// has a shape the expectation cannot read, or the baseline was not supplied. Never read
    /// as a pass or as a failure.
    | Unevaluated of reason: string

/// The quantity a scorecard row read (D56): its name and scope, which address it in the output
/// snapshot, and the unit it is stated in, which is the unit of the row's value and margin.
type QuantityRef =
    { Name: string
      Scope: string
      Unit: UnitOfMeasure option }

[<RequireQualifiedAccess>]
module QuantityRef =

    /// The reference to a quantity a snapshot reports.
    let ofQuantity (q: Quantity) : QuantityRef =
        { Name = q.Name
          Scope = q.Scope
          Unit = q.Unit }

/// One row of a scorecard. Every row shows the criterion's source and strength, so a
/// reader of a hard criterion's verdict can see what the verdict rests on (M5).
type ScoreRow =
    {
        CriterionId: string
        Force: Force
        Source: SourceRef
        Strength: Strength
        Verdict: Verdict
        /// The value read, where one quantity was read.
        Value: QuantityValue option
        /// The signed distance to the expectation's boundary, in the criterion's unit:
        /// non-negative inside, negative outside. Graded rather than binary (D46): a verdict
        /// is the sign of this number, and dominance compares it criterion by criterion.
        Margin: float option
        /// The routines behind the quantities the row read, each with its status when the row was
        /// judged (D53). Empty where the quantities cite none, or the card was judged without the
        /// routine register.
        Routines: RoutineCitation list
        /// The quantity the row read, where it read one: present exactly where `Value` is, so a
        /// reader joins the row to its quantity without the criteria set (D56). Omitted on the
        /// wire when absent, so a row scored before it existed keeps its bytes.
        Quantity: QuantityRef option
    }

/// What a criteria set said about one output snapshot, stamped with the hash of the set
/// that judged it.
type Scorecard =
    { CriteriaHash: string
      Rows: ScoreRow list }

/// The snapshots a `Stability` expectation compares against, supplied by the caller. An
/// absent baseline makes its rows `Unevaluated`, never passing.
type Baselines =
    { Live: OutputSnapshot option
      Previous: OutputSnapshot option
      Siblings: OutputSnapshot list }

/// A criteria set registered against an exploration: the set itself (so the record is
/// self-contained, D7), its hash, and why it was registered.
///
/// The first registration is the run's pre-registration. Every later one is a change of
/// rules mid-run, and the gate in `Scoring.register` refuses one that gives no reason.
type CriteriaRegistration =
    { Hash: string
      Criteria: Criterion list
      Reason: string
      RegisteredBy: string
      RegisteredAt: string }

/// How a refusal or a verdict names a unit, in one place for this file.
module internal CriteriaText =

    let unitText (u: UnitOfMeasure option) : string =
        match u with
        | Some u -> "'" + Unit.render u + "'"
        | None -> "no unit"

/// Why a criterion, or a set, was refused — on its own terms, or against a dialect's
/// quantity catalogue. Enumerable data, naming what is declarable where there is a list.
type CriterionRefusal =
    | BlankCriterionId
    | DuplicateCriterion of id: string
    | BlankQuantity of id: string
    | NonFiniteNumber of id: string
    | InvertedBand of id: string * low: float * high: float
    | NegativeMove of id: string * maxMove: float
    | NegativeTolerance of id: string * tolerance: float
    | NegativeWeight of id: string * weight: float
    /// An ordering needs at least two distinct scopes to say anything.
    | DegenerateOrdering of id: string
    | UndeclaredQuantity of id: string * quantity: string * declared: string list
    | InadmissibleExpectation of id: string * quantity: string * kind: ExpectationKind * admits: ExpectationKind list
    | UnitDisagrees of id: string * quantity: string * stated: UnitOfMeasure option * declared: UnitOfMeasure option
    | UndeclaredShape of id: string * quantity: string * shape: string * declared: string list

[<RequireQualifiedAccess>]
module CriterionRefusal =

    let private list (xs: string list) =
        if List.isEmpty xs then "none" else String.concat ", " xs

    let describe (r: CriterionRefusal) : string =
        match r with
        | BlankCriterionId -> "a criterion has no id"
        | DuplicateCriterion id -> "the id '" + id + "' names more than one criterion"
        | BlankQuantity id -> "criterion '" + id + "' names no quantity"
        | NonFiniteNumber id -> "criterion '" + id + "' states a number that is not finite"
        | InvertedBand(id, low, high) ->
            sprintf "criterion '%s' states a band whose low %g is above its high %g" id low high
        | NegativeMove(id, m) -> sprintf "criterion '%s' states a maximum move of %g, below zero" id m
        | NegativeTolerance(id, t) -> sprintf "criterion '%s' states a tolerance of %g, below zero" id t
        | NegativeWeight(id, w) -> sprintf "criterion '%s' states a soft weight of %g, below zero" id w
        | DegenerateOrdering id -> "criterion '" + id + "' orders fewer than two distinct scopes"
        | UndeclaredQuantity(id, q, declared) ->
            "criterion '"
            + id
            + "' names '"
            + q
            + "', which the dialect does not report (it reports: "
            + list declared
            + ")"
        | InadmissibleExpectation(id, q, kind, admits) ->
            "criterion '"
            + id
            + "' states a "
            + ExpectationKind.encode kind
            + " expectation of '"
            + q
            + "', which admits: "
            + list (admits |> List.map ExpectationKind.encode)
        | UnitDisagrees(id, q, stated, declared) ->
            "criterion '"
            + id
            + "' is stated in "
            + CriteriaText.unitText stated
            + " but '"
            + q
            + "' is reported in "
            + CriteriaText.unitText declared
        | UndeclaredShape(id, q, shape, declared) ->
            "criterion '"
            + id
            + "' expects the shape '"
            + shape
            + "' of '"
            + q
            + "', which reports: "
            + list declared

/// Declaring, hashing and evaluating criteria.
[<RequireQualifiedAccess>]
module Criteria =

    // ---- the canonical form, and the hash ------------------------------------

    let private polarityText =
        function
        | Positive -> "positive"
        | Negative -> "negative"

    let private baselineText =
        function
        | LiveModel -> "liveModel"
        | PreviousVintage -> "previousVintage"
        | SiblingSet -> "siblingSet"


    let encodeStrength (s: Strength) : string =
        match s with
        | Firm -> "firm"
        | Typical -> "typical"
        | Weak -> "weak"

    let encodeExpectation (x: Expectation) : JVal =
        match x with
        | Sign p -> Canonical.typed "sign" [ "polarity", JStr(polarityText p) ]
        | Band(low, high) -> Canonical.typed "band" [ "low", JFloat low; "high", JFloat high ]
        | Ordering scopes -> Canonical.typed "ordering" [ "scopes", JArr(scopes |> List.map JStr) ]
        | Shape shapeId -> Canonical.typed "shape" [ "shapeId", JStr shapeId ]
        | Stability(maxMove, against) ->
            Canonical.typed "stability" [ "maxMove", JFloat maxMove; "against", JStr(baselineText against) ]
        | Concordance(evidence, value, tolerance) ->
            Canonical.typed
                "concordance"
                [ "evidence", JStr(SourceRef.value evidence)
                  "value", JFloat value
                  "tolerance", JFloat tolerance ]

    let encodeForce (f: Force) : JVal =
        match f with
        | Hard -> Canonical.typed "hard" []
        | Soft weight -> Canonical.typed "soft" [ "weight", JFloat weight ]
        | Report -> Canonical.typed "report" []

    /// A criterion as canonical JSON. The ONE encoder: the wire codec uses it, and so does the
    /// hash, so the bytes a set is identified by are the bytes it is stored as. An empty scope
    /// and an absent unit are absent keys.
    let encodeCriterion (c: Criterion) : JVal =
        JObj(
            [ "id", JStr c.Id; "quantity", JStr c.Quantity ]
            @ (if c.Scope = "" then [] else [ "scope", JStr c.Scope ])
            @ (match c.Unit with
               | Some u -> [ "unit", JStr(Unit.render u) ]
               | None -> [])
            @ [ "expectation", encodeExpectation c.Expectation
                "force", encodeForce c.Force
                "source", JStr(SourceRef.value c.Source)
                "strength", JStr(encodeStrength c.Strength) ]
            @ (match c.Routine with
               | Some r -> [ "routine", RoutineRef.encode r ]
               | None -> [])
        )

    /// The set in its canonical order — by id, Ordinal — which is the order it is hashed in.
    /// Two authors declaring one set in two orders have declared one set.
    let canonicalOrder (criteria: Criterion list) : Criterion list =
        criteria |> List.sortWith (fun a b -> System.String.CompareOrdinal(a.Id, b.Id))

    /// The identity of a criteria set: SHA-256, lowercase hex, over the canonical JSON of the
    /// set in canonical order. Deterministic, order-blind, and changed by any change to any
    /// criterion — its force and its source included, because a set that judges differently
    /// is a different set.
    let hash (criteria: Criterion list) : string =
        let bytes =
            Canonical.write Rendering.CrossHost (JArr(canonicalOrder criteria |> List.map encodeCriterion))
            |> System.Text.Encoding.UTF8.GetBytes

        System.Security.Cryptography.SHA256.HashData bytes
        |> Array.map (fun b -> b.ToString "x2")
        |> String.concat ""

    // ---- declaration checks --------------------------------------------------

    let private finite (x: float) =
        not (System.Double.IsNaN x || System.Double.IsInfinity x)

    let private own (c: Criterion) : CriterionRefusal list =
        let stated =
            match c.Expectation with
            | Band(low, high) -> [ low; high ]
            | Stability(maxMove, _) -> [ maxMove ]
            | Concordance(_, value, tolerance) -> [ value; tolerance ]
            | Sign _
            | Ordering _
            | Shape _ -> []

        let weighted =
            match c.Force with
            | Soft weight -> [ weight ]
            | Hard
            | Report -> []

        let numbers = stated @ weighted

        [ if c.Id.Trim() = "" then
              yield BlankCriterionId
          if c.Quantity.Trim() = "" then
              yield BlankQuantity c.Id
          if not (List.forall finite numbers) then
              yield NonFiniteNumber c.Id
          else
              match c.Expectation with
              | Band(low, high) when low > high -> yield InvertedBand(c.Id, low, high)
              | Stability(maxMove, _) when maxMove < 0.0 -> yield NegativeMove(c.Id, maxMove)
              | Concordance(_, _, tolerance) when tolerance < 0.0 -> yield NegativeTolerance(c.Id, tolerance)
              | _ -> ()

              match c.Force with
              | Soft weight when weight < 0.0 -> yield NegativeWeight(c.Id, weight)
              | _ -> ()
          match c.Expectation with
          | Ordering scopes when List.length (List.distinct scopes) < 2 -> yield DegenerateOrdering c.Id
          | _ -> () ]

    /// Everything wrong with a set on its own terms, in set order. Empty means well-formed.
    ///
    /// No strength rule (M5): a `Weak` criterion may be `Hard`. What keeps that honest is that
    /// the set is fixed with the run and every row shows its source and strength.
    let validate (criteria: Criterion list) : CriterionRefusal list =
        let duplicates =
            criteria
            |> List.countBy (fun c -> c.Id)
            |> List.filter (fun (id, n) -> n > 1 && id.Trim() <> "")
            |> List.map (fst >> DuplicateCriterion)

        (criteria |> List.collect own) @ duplicates

    let kindOf (x: Expectation) : ExpectationKind =
        match x with
        | Sign _ -> SignKind
        | Band _ -> BandKind
        | Ordering _ -> OrderingKind
        | Shape _ -> ShapeKind
        | Stability _ -> StabilityKind
        | Concordance _ -> ConcordanceKind

    /// Everything a dialect's catalogue says is wrong with a set: a quantity it does not
    /// report, an expectation that does not apply to it, a unit it is not reported in, a shape
    /// it cannot report. Checked before a run, so a set nobody can evaluate is refused rather
    /// than registered and then read as a column of `Unevaluated`.
    let checkAgainst (catalogue: QuantityDeclaration list) (criteria: Criterion list) : CriterionRefusal list =
        let names = catalogue |> List.map (fun q -> q.Name)

        criteria
        |> List.collect (fun c ->
            match catalogue |> List.tryFind (fun q -> q.Name = c.Quantity) with
            | None -> [ UndeclaredQuantity(c.Id, c.Quantity, names) ]
            | Some q ->
                let kind = kindOf c.Expectation

                [ if not (List.contains kind q.Admits) then
                      yield InadmissibleExpectation(c.Id, c.Quantity, kind, q.Admits)
                  match c.Expectation with
                  | Shape shapeId ->
                      if not (List.contains shapeId q.Shapes) then
                          yield UndeclaredShape(c.Id, c.Quantity, shapeId, q.Shapes)
                  | _ ->
                      if c.Unit <> q.Unit then
                          yield UnitDisagrees(c.Id, c.Quantity, c.Unit, q.Unit) ])

    // ---- evaluation ----------------------------------------------------------

    /// No baselines at all: every `Stability` row is `Unevaluated`.
    let noBaselines: Baselines =
        { Live = None
          Previous = None
          Siblings = [] }

    let private find (snapshot: OutputSnapshot) (name: string) (scope: string) : Result<Quantity, string> =
        match snapshot.Quantities |> List.filter (fun q -> q.Name = name && q.Scope = scope) with
        | [ q ] -> Ok q
        | [] ->
            Error(
                "the snapshot reports no '"
                + name
                + "'"
                + (if scope = "" then "" else " in scope '" + scope + "'")
            )
        | _ -> Error("the snapshot reports '" + name + "' more than once in one scope")

    /// The quantity, in the criterion's unit, or why it cannot be compared.
    let private read (c: Criterion) (snapshot: OutputSnapshot) (scope: string) : Result<Quantity, string> =
        find snapshot c.Quantity scope
        |> Result.bind (fun q ->
            if q.Unit = c.Unit then
                Ok q
            else
                Error(
                    "the criterion is stated in "
                    + CriteriaText.unitText c.Unit
                    + " but the quantity is reported in "
                    + CriteriaText.unitText q.Unit
                ))

    let private scalar (q: Quantity) : Result<float, string> =
        match q.Value with
        | Scalar v -> Ok v
        | Interval _ -> Error "this expectation reads one number, and the quantity is an interval"
        | Distribution _ -> Error "a distribution is carried, never compared"
        | Categorical _ -> Error "this expectation reads a number, and the quantity is a label"

    let private baselineSnapshots (b: Baselines) (against: StabilityBaseline) : Result<OutputSnapshot list, string> =
        match against with
        | LiveModel ->
            match b.Live with
            | Some s -> Ok [ s ]
            | None -> Error "no live model was supplied to compare against"
        | PreviousVintage ->
            match b.Previous with
            | Some s -> Ok [ s ]
            | None -> Error "no previous vintage was supplied to compare against"
        | SiblingSet ->
            match b.Siblings with
            | [] -> Error "no sibling was supplied to compare against"
            | xs -> Ok xs

    /// A row over the one quantity it read, where it read one: the row shows that quantity's value
    /// and names it (D56), both from the same read, so neither appears without the other.
    let private row (c: Criterion) (verdict: Verdict) (read: Quantity option) (margin: float option) : ScoreRow =
        { CriterionId = c.Id
          Force = c.Force
          Source = c.Source
          Strength = c.Strength
          Verdict = verdict
          Value = read |> Option.map (fun q -> q.Value)
          Margin = margin
          Routines = []
          Quantity = read |> Option.map QuantityRef.ofQuantity }

    let private judged (c: Criterion) (read: Quantity option) (margin: float) (passes: bool) : ScoreRow =
        row c (if passes then Pass else Fail) read (Some margin)

    let private unevaluated (c: Criterion) (read: Quantity option) (reason: string) : ScoreRow =
        row c (Unevaluated reason) read None

    /// One criterion against one snapshot.
    let evaluateOne (baselines: Baselines) (snapshot: OutputSnapshot) (c: Criterion) : ScoreRow =
        match c.Expectation with
        | Ordering scopes when List.length scopes < 2 ->
            unevaluated c None "an ordering expectation needs at least two scopes"
        | Ordering scopes ->
            let reads = scopes |> List.map (fun s -> read c snapshot s |> Result.bind scalar)

            match
                reads
                |> List.tryPick (fun r ->
                    (match r with
                     | Error e -> Some e
                     | Ok _ -> None))
            with
            | Some reason -> unevaluated c None reason
            | None ->
                let values =
                    reads
                    |> List.choose (fun r ->
                        (match r with
                         | Ok v -> Some v
                         | Error _ -> None))

                if not (List.forall finite values) then
                    unevaluated c None "the quantity has a non-finite value"
                else
                    let diffs = values |> List.pairwise |> List.map (fun (a, b) -> a - b)

                    if List.isEmpty diffs || not (List.forall finite diffs) then
                        unevaluated c None "the ordering margin is not finite"
                    else
                        let margin = List.min diffs
                        judged c None margin (margin >= 0.0)
        | Shape shapeId ->
            match find snapshot c.Quantity c.Scope with
            | Error reason -> unevaluated c None reason
            | Ok q ->
                match q.Value with
                | Categorical label -> row c (if label = shapeId then Pass else Fail) (Some q) None
                | _ -> unevaluated c (Some q) "a shape expectation reads a label, and the quantity is a number"
        | expectation ->
            match read c snapshot c.Scope with
            | Error reason -> unevaluated c None reason
            | Ok q ->
                let quantity = Some q

                match expectation, q.Value with
                | Sign Positive, Scalar v ->
                    if finite v then
                        judged c quantity v (v > 0.0)
                    else
                        unevaluated c quantity "the quantity has a non-finite value"
                | Sign Negative, Scalar v ->
                    if finite v then
                        judged c quantity (-v) (v < 0.0)
                    else
                        unevaluated c quantity "the quantity has a non-finite value"
                | Sign Positive, Interval(low, high) ->
                    if not (finite low && finite high) then
                        unevaluated c quantity "the interval has a non-finite bound"
                    elif low > high then
                        unevaluated c quantity "the interval is inverted (low > high)"
                    else
                        judged c quantity low (low > 0.0)
                | Sign Negative, Interval(low, high) ->
                    if not (finite low && finite high) then
                        unevaluated c quantity "the interval has a non-finite bound"
                    elif low > high then
                        unevaluated c quantity "the interval is inverted (low > high)"
                    else
                        judged c quantity (-high) (high < 0.0)
                | Band(low, high), Scalar v ->
                    if not (finite low && finite high) || low > high then
                        unevaluated c quantity "the band expectation has invalid bounds"
                    elif not (finite v) then
                        unevaluated c quantity "the quantity has a non-finite value"
                    else
                        let m = min (v - low) (high - v)

                        if finite m then
                            judged c quantity m (m >= 0.0)
                        else
                            unevaluated c quantity "the band margin is not finite"
                | Band(low, high), Interval(l, h) ->
                    if not (finite low && finite high) || low > high then
                        unevaluated c quantity "the band expectation has invalid bounds"
                    elif not (finite l && finite h) then
                        unevaluated c quantity "the interval has a non-finite bound"
                    elif l > h then
                        unevaluated c quantity "the interval is inverted (low > high)"
                    else
                        let m = min (l - low) (high - h)

                        if finite m then
                            judged c quantity m (m >= 0.0)
                        else
                            unevaluated c quantity "the band margin is not finite"
                | Stability(maxMove, against), Scalar v ->
                    if not (finite maxMove) || maxMove < 0.0 then
                        unevaluated c quantity "the stability expectation has an invalid maxMove"
                    elif not (finite v) then
                        unevaluated c quantity "the quantity has a non-finite value"
                    else
                        match baselineSnapshots baselines against with
                        | Error reason -> unevaluated c quantity reason
                        | Ok baselineSet ->
                            let others =
                                baselineSet |> List.map (fun b -> read c b c.Scope |> Result.bind scalar)

                            match
                                others
                                |> List.tryPick (fun r ->
                                    (match r with
                                     | Error e -> Some e
                                     | Ok _ -> None))
                            with
                            | Some reason -> unevaluated c quantity ("on the baseline, " + reason)
                            | None ->
                                let bVals =
                                    others
                                    |> List.choose (fun r ->
                                        (match r with
                                         | Ok b -> Some b
                                         | Error _ -> None))

                                if List.isEmpty bVals || not (List.forall finite bVals) then
                                    unevaluated c quantity "on the baseline, the quantity has a non-finite value"
                                else
                                    let moves = bVals |> List.map (fun b -> abs (v - b))

                                    if not (List.forall finite moves) then
                                        unevaluated c quantity "the stability margin is not finite"
                                    else
                                        let moved = List.max moves
                                        let m = maxMove - moved

                                        if finite m then
                                            judged c quantity m (m >= 0.0)
                                        else
                                            unevaluated c quantity "the stability margin is not finite"
                | Concordance(_, target, tolerance), Scalar v ->
                    if not (finite target && finite tolerance) || tolerance < 0.0 then
                        unevaluated c quantity "the concordance expectation has an invalid target or tolerance"
                    elif not (finite v) then
                        unevaluated c quantity "the quantity has a non-finite value"
                    else
                        let m = tolerance - abs (v - target)

                        if finite m then
                            judged c quantity m (m >= 0.0)
                        else
                            unevaluated c quantity "the concordance margin is not finite"
                | _, _ ->
                    match scalar q with
                    | Error reason -> unevaluated c quantity reason
                    | Ok _ -> unevaluated c quantity "this expectation cannot read this quantity"

    /// The scopes a criterion reads its quantity in: an `Ordering` its listed scopes, every other
    /// expectation its own scope.
    let scopesRead (c: Criterion) : string list =
        match c.Expectation with
        | Ordering scopes -> scopes
        | _ -> [ c.Scope ]

    /// The quantities a criterion reads off a snapshot, in every scope it reads.
    let quantitiesRead (c: Criterion) (snapshot: OutputSnapshot) : Quantity list =
        let scopes = scopesRead c

        snapshot.Quantities
        |> List.filter (fun q -> q.Name = c.Quantity && List.contains q.Scope scopes)

    /// The routines behind the quantities a criterion reads, distinct, in snapshot order.
    let routinesRead (c: Criterion) (snapshot: OutputSnapshot) : RoutineRef list =
        quantitiesRead c snapshot |> List.choose (fun q -> q.Routine) |> List.distinct

    /// One criterion against one snapshot, under the routine register's standing (D53).
    ///
    /// The row cites each routine behind what it read, with its status. A criterion that names a
    /// routine reads only that routine's quantities: a quantity another routine (or none)
    /// computed is not compared. And a hard or soft row acts only on a VALIDATED routine's
    /// quantities: over an unvalidated or retired one it is `Unevaluated`, saying why, with the
    /// value shown, so it removes nothing and is no axis. A report row is judged as ever.
    let evaluateOneUnder
        (standing: RoutineRef -> RoutineStatus option)
        (baselines: Baselines)
        (snapshot: OutputSnapshot)
        (c: Criterion)
        : ScoreRow =
        let judgedRow = evaluateOne baselines snapshot c
        let read = quantitiesRead c snapshot

        let baselineRead =
            match c.Expectation with
            | Stability(_, against) ->
                match baselineSnapshots baselines against with
                | Ok bSnaps -> bSnaps |> List.collect (quantitiesRead c)
                | Error _ -> []
            | _ -> []

        let allRead = read @ baselineRead
        let refs = allRead |> List.choose (fun q -> q.Routine) |> List.distinct

        let citations =
            refs
            |> List.choose (fun r -> standing r |> Option.map (fun s -> { Routine = r; Status = s }))

        let cited = { judgedRow with Routines = citations }

        let notThrough =
            match c.Routine with
            | Some wanted when
                not (List.isEmpty allRead)
                && allRead |> List.exists (fun q -> q.Routine <> Some wanted)
                ->
                Some(
                    "the criterion reads '"
                    + c.Quantity
                    + "' through routine "
                    + RoutineRef.label wanted
                    + ", and the snapshot's value was computed otherwise"
                )
            | _ -> None

        let unvalidated =
            match c.Force with
            | Report -> None
            | Hard
            | Soft _ ->
                refs
                |> List.tryPick (fun r ->
                    match standing r with
                    | Some RoutineValidated -> None
                    | Some s ->
                        Some(
                            "routine "
                            + RoutineRef.label r
                            + " is "
                            + RoutineStatus.encode s
                            + ", and only a validated routine's quantities act"
                        )
                    | None -> Some("routine " + RoutineRef.label r + " is not registered in this record"))

        match notThrough |> Option.orElse unvalidated with
        | Some reason ->
            { cited with
                Verdict = Unevaluated reason
                Margin = None }
        | None -> cited

    /// A criteria set against one snapshot: a pure function of the two, and of the baselines a
    /// `Stability` row compares against. Rows are in the set's canonical order, and the card
    /// carries the hash of the set that judged it. Routines play no part: a card judged this way
    /// cites none (`evaluateUnder` judges under the routine register).
    let evaluate (baselines: Baselines) (criteria: Criterion list) (snapshot: OutputSnapshot) : Scorecard =
        { CriteriaHash = hash criteria
          Rows = canonicalOrder criteria |> List.map (evaluateOne baselines snapshot) }

    /// `evaluate` under the routine register's standing (D53): each row cites the routines behind
    /// what it read, and a hard or soft row over an unvalidated routine's quantity is unevaluated.
    let evaluateUnder
        (standing: RoutineRef -> RoutineStatus option)
        (baselines: Baselines)
        (criteria: Criterion list)
        (snapshot: OutputSnapshot)
        : Scorecard =
        { CriteriaHash = hash criteria
          Rows =
            canonicalOrder criteria
            |> List.map (evaluateOneUnder standing baselines snapshot) }

    /// The hard criteria a scorecard records as failed, by id, in row order.
    ///
    /// `Unevaluated` is not failure: a hard criterion nobody could compare removes nothing,
    /// and its row says why it could not be compared.
    let hardFailures (card: Scorecard) : string list =
        card.Rows
        |> List.filter (fun r -> r.Force = Hard && r.Verdict = Fail)
        |> List.map (fun r -> r.CriterionId)
