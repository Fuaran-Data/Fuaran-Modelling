// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open Fuaran.Core

// ============================================================================
//  Branch and bound, honestly (D51): a front over statistics and output scores,
//  and pruning as three recorded curation kinds.
//
//  In model space a true bound rarely exists — adding a control can repair a
//  wrong sign, so a failing branch does not prove its subtree fails — so the
//  search prunes in three recorded ways, never by deleting:
//
//    * a KILL by a hard criterion, its grounds the criterion and the value its
//      row read; the killed branch is reached afterwards only through a move a
//      remedy for that criterion names;
//    * SET ASIDE, when an explored alternative dominates it on every declared
//      axis; it stays in the record and returns once the domination is gone;
//    * BUDGET EXHAUSTED, naming the branches left unexpanded, never presented as
//      rejected.
//
//  The FRONT is what the record cannot separate under the declared criteria:
//  the branches no eligible alternative dominates. A declared tie-break may
//  PROPOSE one of them; a person chooses, through assent. Nothing here changes a
//  record: the builders return ops for a caller to submit, and the reads take a
//  folded exploration and return an answer.
// ============================================================================

/// One statistical axis of a front: a diagnostic the outcomes carry, the direction in which it
/// improves, and the one unit it is compared in (D40). The manager enumerates no diagnostic, so
/// all three are declared with the question.
type StatisticAxis =
    { Metric: string
      Direction: MetricPreference
      Unit: UnitOfMeasure option }

/// A declared tie-break over a front's members. It PROPOSES one member and resolves nothing: the
/// choice between members is a person's, recorded through assent (D51).
type TieBreak =
    /// Compare members axis by axis in this order, each in its improving direction; the first axis
    /// that separates two members decides between them.
    | Lexicographic of axes: string list
    /// A weighted sum of each member's readings, each read in its axis's improving direction. The
    /// weights are the declarer's judgement, units and all.
    | Weighted of weights: (string * float) list

/// What a front is asked over: the vintage read, the statistical axes, and an optional tie-break.
/// The other axes are the current registration's soft criteria, one each, read as the row margin.
type FrontDeclaration =
    { DatasetVersion: string
      Statistics: StatisticAxis list
      TieBreak: TieBreak option }

/// One axis read on one branch. A statistic is its reading; a criterion is its row's margin.
type AxisReading = { Axis: string; Value: float }

/// A branch no eligible alternative dominates under the declared criteria, with the fit it was
/// read on, its readings, and its scorecard under the current registration.
type FrontMember =
    { State: StateId
      Fit: CompositeKey
      Readings: AxisReading list
      Scorecard: Scorecard option }

/// An eligible branch some other eligible branch dominates, and every branch that does.
type DominatedBranch =
    { State: StateId
      Readings: AxisReading list
      DominatedBy: StateId list }

/// Why a branch was not compared at all. Each case is named, never dropped: a front that silently
/// narrowed to what happened to be comparable would read as a front of everything.
type FrontExclusion =
    /// No outcome on the vintage read.
    | NotFitted
    /// The vintage read is the branch's first fitted vintage — in-sample (D32). The out-of-time
    /// validation is mandatory, so an in-sample reading is not compared.
    | InSample
    /// A gate on the out-of-time fit did not hold, by name.
    | GatesFailed of gates: string list
    /// Its fit carries no scorecard judged by the current registration (D51, after data#47's
    /// rule): the hash that did judge it, if any. One set judges a comparison.
    | NotJudgedUnderCurrentRules of judgedBy: string option
    /// Hard criteria its scorecard records as failed, by id.
    | FailsHardCriteria of criteria: string list
    /// Axes that could not be read on it: absent, non-finite, in another unit, or unevaluated.
    | UnreadableAxes of axes: string list

/// A branch the front did not compare, and why.
type ExcludedBranch =
    { State: StateId
      Exclusion: FrontExclusion }

/// The front over one run on one vintage.
type Front =
    {
        DatasetVersion: string
        /// The registration whose scorecards were read; `None` where no set is registered, and
        /// then only statistics are compared.
        CriteriaHash: string option
        /// Every axis, by id, in the order compared: the declared statistics, then the soft
        /// criteria in the set's canonical order.
        Axes: string list
        /// Not dominated under the declared criteria, in exploration order. Never "the best
        /// models": the evidence and the criteria cannot separate these.
        Members: FrontMember list
        Dominated: DominatedBranch list
        Excluded: ExcludedBranch list
        /// The member the declared tie-break proposes, if it declares one and it separates one
        /// member from the rest. A proposal, never a choice.
        Proposed: StateId option
    }

/// Whether a set-aside branch is still dominated by the alternative its grounds name.
type SetAsideStatus =
    {
        State: StateId
        Grounds: DominanceGrounds
        /// `false` once the domination is gone — the rules changed, or the evidence did — and the
        /// branch has returned to the comparison (it is on the front again, or dominated by
        /// something else).
        Stands: bool
    }

/// How much of a result one criterion made, for a run (M6): the branches its kills record and the
/// branches it demoted from the front. A branch is demoted by a criterion when it is on the front
/// read without that criterion and is not on the front read with it.
type CriterionCount =
    { CriterionId: string
      Force: Force
      Killed: StateId list
      Demoted: StateId list }

/// One way a remedy repairs: a failed expectation of this kind on this quantity.
type FailurePattern =
    { Quantity: string
      Expectation: ExpectationKind }

/// One move a remedy names: an id the dialect owns, the op it is made with, and a description.
type RemedyMove =
    { Id: string
      Kind: MoveKind
      Description: string }

/// One entry of a dialect's remedy catalogue (the seam's optional tenth obligation, D51): the
/// failure patterns it is expected to repair, and the typed moves that make the repair.
type RemedyDeclaration =
    { Id: string
      Repairs: FailurePattern list
      Moves: RemedyMove list
      Description: string }

/// Why a prune or a re-entry op was not built. Enumerable data naming the alternatives (D8).
type PruneRefusal =
    | NoSuchState of StateId
    | NoCriteriaRegistered
    | UnknownCriterion of criterion: string * registered: string list
    | NotHardCriterion of criterion: string
    /// The state carries no scorecard on the vintage judged by the current registration.
    | NotJudged of state: StateId * datasetVersion: string
    /// The criterion's row on the state's scorecard does not record a failure.
    | CriterionHeld of state: StateId * criterion: string
    /// One of the two branches is not compared on the front at all.
    | NotComparable of state: StateId * exclusion: FrontExclusion
    | NotAlternatives of state: StateId * dominatedBy: StateId
    /// The named alternative does not dominate the branch on every declared axis.
    | NotDominated of state: StateId * dominatedBy: StateId
    | UnnamedBudget
    /// A budget that has not run out is not exhausted.
    | BudgetNotSpent of budget: string * limit: float * spent: float
    | NotKilledByCriterion of StateId
    | UnknownRemedy of remedy: string * known: string list
    /// The remedy repairs no failure of the kind the criterion that killed the branch expects.
    | RemedyDoesNotTarget of remedy: string * criterion: string
    | UnknownMove of remedy: string * move: string * known: string list

[<RequireQualifiedAccess>]
module PruneRefusal =

    let private list (xs: string list) =
        if List.isEmpty xs then "none" else String.concat ", " xs

    let describe (r: PruneRefusal) : string =
        match r with
        | NoSuchState id -> "no such state: '" + id + "'"
        | NoCriteriaRegistered -> "no criteria set is registered, so no criterion can kill a branch"
        | UnknownCriterion(c, registered) ->
            "the current set has no criterion '" + c + "' (it has: " + list registered + ")"
        | NotHardCriterion c -> "criterion '" + c + "' is not hard, and only a hard criterion kills"
        | NotJudged(id, v) ->
            "state '"
            + id
            + "' carries no scorecard on vintage '"
            + v
            + "' judged by the current registration"
        | CriterionHeld(id, c) -> "criterion '" + c + "' did not fail on state '" + id + "'"
        | NotComparable(id, _) -> "state '" + id + "' is not compared on the front"
        | NotAlternatives(id, by) -> "'" + by + "' and '" + id + "' were never alternatives"
        | NotDominated(id, by) -> "'" + by + "' does not dominate '" + id + "' on every declared axis"
        | UnnamedBudget -> "the budget has no name"
        | BudgetNotSpent(b, limit, spent) ->
            "budget '"
            + b
            + "' has spent "
            + string spent
            + " of "
            + string limit
            + " — it has not run out"
        | NotKilledByCriterion id -> "state '" + id + "' was not killed by a hard criterion"
        | UnknownRemedy(remedy, known) -> "the catalogue has no remedy '" + remedy + "' (it has: " + list known + ")"
        | RemedyDoesNotTarget(remedy, c) ->
            "remedy '"
            + remedy
            + "' repairs no failure of the kind criterion '"
            + c
            + "' expects"
        | UnknownMove(remedy, move, known) ->
            "remedy '"
            + remedy
            + "' names no move '"
            + move
            + "' (it names: "
            + list known
            + ")"

/// The remedy catalogue, read: which remedies are expected to repair which criterion's failure.
[<RequireQualifiedAccess>]
module Remedies =

    /// The failure pattern a criterion's failure is: its quantity and its expectation's kind.
    let patternOf (c: Criterion) : FailurePattern =
        { Quantity = c.Quantity
          Expectation = Criteria.kindOf c.Expectation }

    /// The remedies in a catalogue expected to repair this criterion's failure, in catalogue order.
    let forCriterion (catalogue: RemedyDeclaration list) (c: Criterion) : RemedyDeclaration list =
        let pattern = patternOf c
        catalogue |> List.filter (fun r -> List.contains pattern r.Repairs)

/// The reads: the front, the set-aside review, the budget's unexpanded branches and the counts.
[<RequireQualifiedAccess>]
module Selection =

    /// Which criteria a comparison reads: the registration's hash, and its hard and soft ids.
    type private View =
        { Hash: string option
          Hard: string list
          Soft: string list }

    let private viewOf (e: Exploration) : View =
        match Scoring.current e with
        | None -> { Hash = None; Hard = []; Soft = [] }
        | Some r ->
            let ids p =
                r.Criteria |> List.filter (fun c -> p c.Force) |> List.map (fun c -> c.Id)

            { Hash = Some r.Hash
              Hard = ids (fun f -> f = Hard)
              Soft =
                ids (function
                    | Soft _ -> true
                    | _ -> false) }

    /// The same view with one criterion taken out — what the front would be without it.
    let private without (criterion: string) (v: View) : View =
        { v with
            Hard = v.Hard |> List.filter ((<>) criterion)
            Soft = v.Soft |> List.filter ((<>) criterion) }

    let statisticAxisId (a: StatisticAxis) : string = "statistic:" + a.Metric
    let criterionAxisId (criterionId: string) : string = "criterion:" + criterionId

    let private axesOf (decl: FrontDeclaration) (v: View) : string list =
        (decl.Statistics |> List.map statisticAxisId)
        @ (v.Soft |> List.map criterionAxisId)

    let private finite (x: float) =
        not (System.Double.IsNaN x || System.Double.IsInfinity x)

    /// One branch read for comparison, or why it is not compared.
    let private read
        (decl: FrontDeclaration)
        (v: View)
        (s: SpecState)
        : Result<CompositeKey * AxisReading list * Scorecard option, FrontExclusion> =
        match Query.outcomesOn decl.DatasetVersion s |> List.tryLast with
        | None -> Error NotFitted
        | Some _ when
            (s.Outcomes |> List.tryHead |> Option.map (fun o -> o.Key.DatasetVersion)) = Some decl.DatasetVersion
            ->
            Error InSample
        | Some o ->
            match OutcomeSnapshot.failedGates o |> List.map (fun g -> g.Name) with
            | _ :: _ as failed -> Error(GatesFailed failed)
            | [] ->
                let card =
                    s.Outputs
                    |> List.tryFindBack (fun r -> r.Key = o.Key)
                    |> Option.bind (fun r -> r.Scorecard)

                let judged =
                    match v.Hash, card with
                    | None, _ -> Ok None
                    | Some h, Some c when c.CriteriaHash = h -> Ok(Some c)
                    | Some _, other -> Error(NotJudgedUnderCurrentRules(other |> Option.map (fun c -> c.CriteriaHash)))

                match judged with
                | Error x -> Error x
                | Ok card ->
                    let rows = card |> Option.map (fun c -> c.Rows) |> Option.defaultValue []

                    match
                        rows
                        |> List.filter (fun r -> List.contains r.CriterionId v.Hard && r.Verdict = Fail)
                        |> List.map (fun r -> r.CriterionId)
                    with
                    | _ :: _ as failed -> Error(FailsHardCriteria failed)
                    | [] ->
                        let statistic (a: StatisticAxis) =
                            match Map.tryFind a.Metric o.Diagnostics with
                            | Some x when finite x && SeriesUnits.agree (Map.tryFind a.Metric o.DiagnosticUnits) a.Unit ->
                                Ok { Axis = statisticAxisId a; Value = x }
                            | _ -> Error(statisticAxisId a)

                        let criterion (id: string) =
                            match rows |> List.tryFind (fun r -> r.CriterionId = id) with
                            | Some { Verdict = verdict; Margin = Some m } when
                                finite m
                                && (match verdict with
                                    | Unevaluated _ -> false
                                    | _ -> true)
                                ->
                                Ok { Axis = criterionAxisId id; Value = m }
                            | _ -> Error(criterionAxisId id)

                        let readings =
                            (decl.Statistics |> List.map statistic) @ (v.Soft |> List.map criterion)

                        match
                            readings
                            |> List.choose (function
                                | Error a -> Some a
                                | Ok _ -> None)
                        with
                        | _ :: _ as unreadable -> Error(UnreadableAxes unreadable)
                        | [] ->
                            Ok(
                                o.Key,
                                readings
                                |> List.choose (function
                                    | Ok r -> Some r
                                    | Error _ -> None),
                                card
                            )

    /// Each reading in its axis's improving direction, so larger is always further inside.
    let private oriented (decl: FrontDeclaration) (r: AxisReading) : float =
        match decl.Statistics |> List.tryFind (fun a -> statisticAxisId a = r.Axis) with
        | Some { Direction = PreferLower } -> -r.Value
        | _ -> r.Value

    /// Does `a` dominate `b`: at least as far inside on every axis, and further on one? Over no
    /// axes nothing dominates anything.
    let private dominates (decl: FrontDeclaration) (a: AxisReading list) (b: AxisReading list) : bool =
        let pairs = List.zip (a |> List.map (oriented decl)) (b |> List.map (oriented decl))

        not (List.isEmpty pairs)
        && pairs |> List.forall (fun (x, y) -> x >= y)
        && pairs |> List.exists (fun (x, y) -> x > y)

    let private eligible (e: Exploration) (decl: FrontDeclaration) (v: View) =
        Query.states e |> List.map (fun s -> s.Id, read decl v s)

    let private propose (decl: FrontDeclaration) (members: FrontMember list) : StateId option =
        let valueOn (m: FrontMember) (axis: string) =
            m.Readings
            |> List.tryFind (fun r -> r.Axis = axis)
            |> Option.map (oriented decl)

        let unique (scored: (StateId * float list) list) =
            match scored |> List.sortWith (fun (_, a) (_, b) -> compare b a) with
            | [ (id, _) ] -> Some id
            | (id, top) :: (_, next) :: _ when top <> next -> Some id
            | _ -> None

        match decl.TieBreak, members with
        | None, _
        | _, [] -> None
        | Some(Lexicographic []), _ -> None
        | Some(Lexicographic axes), _ ->
            let scored = members |> List.map (fun m -> m.State, axes |> List.map (valueOn m))

            if
                scored
                |> List.forall (fun (_, xs) ->
                    xs
                    |> List.forall (function
                        | Some v -> finite v
                        | None -> false))
            then
                unique (scored |> List.map (fun (id, xs) -> id, xs |> List.map Option.get))
            else
                None
        | Some(Weighted []), _ -> None
        | Some(Weighted weights), _ ->
            if weights |> List.exists (fun (_, w) -> not (finite w)) then
                None
            else
                let scored =
                    members
                    |> List.map (fun m ->
                        m.State, weights |> List.map (fun (axis, w) -> valueOn m axis |> Option.map ((*) w)))

                if
                    scored
                    |> List.forall (fun (_, xs) ->
                        xs
                        |> List.forall (function
                            | Some v -> finite v
                            | None -> false))
                then
                    let totals = scored |> List.map (fun (id, xs) -> id, xs |> List.sumBy Option.get)

                    if totals |> List.forall (fun (_, total) -> finite total) then
                        unique (totals |> List.map (fun (id, total) -> id, [ total ]))
                    else
                        None
                else
                    None

    let private frontUnder (e: Exploration) (decl: FrontDeclaration) (v: View) : Front =
        let read' = eligible e decl v

        let compared =
            read'
            |> List.choose (fun (id, r) ->
                match r with
                | Ok(key, readings, card) -> Some(id, key, readings, card)
                | Error _ -> None)

        let dominatorsOf (readings: AxisReading list) (self: StateId) =
            compared
            |> List.filter (fun (id, _, other, _) -> id <> self && dominates decl other readings)
            |> List.map (fun (id, _, _, _) -> id)

        let members =
            compared
            |> List.filter (fun (id, _, readings, _) -> List.isEmpty (dominatorsOf readings id))
            |> List.map (fun (id, key, readings, card) ->
                { State = id
                  Fit = key
                  Readings = readings
                  Scorecard = card })

        { DatasetVersion = decl.DatasetVersion
          CriteriaHash = v.Hash
          Axes = axesOf decl v
          Members = members
          Dominated =
            compared
            |> List.choose (fun (id, _, readings, _) ->
                match dominatorsOf readings id with
                | [] -> None
                | by ->
                    Some
                        { State = id
                          Readings = readings
                          DominatedBy = by })
          Excluded =
            read'
            |> List.choose (fun (id, r) ->
                match r with
                | Error x -> Some { State = id; Exclusion = x }
                | Ok _ -> None)
          Proposed = propose decl members }

    /// The front of a run on the declared vintage: the branches that pass the hard criteria and
    /// the out-of-time validation and that no other such branch dominates, under the current
    /// registration's scorecards only. Blind to curation, so a set-aside branch whose domination
    /// is gone is on it again, and a replay reproduces it exactly.
    let front (e: Exploration) (decl: FrontDeclaration) : Front = frontUnder e decl (viewOf e)

    /// The front read for each sibling of a forest, one front per sibling (D51): a front never
    /// spans siblings, and a cross-sibling invariant is not one of its axes.
    let forestFronts
        (f: Forest)
        (records: Map<SiblingId, Exploration>)
        (decl: FrontDeclaration)
        : (SiblingId * Front) list =
        f.Siblings
        |> List.choose (fun r -> Map.tryFind r.Sibling records |> Option.map (fun e -> r.Sibling, front e decl))

    /// Does `dominator` dominate `state` on the declared vintage under the current registration?
    /// `Error` names the branch that is not compared at all.
    let private dominance
        (e: Exploration)
        (decl: FrontDeclaration)
        (state: StateId)
        (dominator: StateId)
        : Result<bool, PruneRefusal> =
        let v = viewOf e

        let readOf id =
            match Query.tryState id e with
            | None -> Error(NoSuchState id)
            | Some s ->
                read decl v s
                |> Result.map (fun (_, readings, _) -> readings)
                |> Result.mapError (fun x -> NotComparable(id, x))

        match readOf state, readOf dominator with
        | Error r, _
        | _, Error r -> Error r
        | Ok b, Ok a -> Ok(dominates decl a b)

    /// Every branch whose current verdict is a set-aside, and whether its domination stands on
    /// the vintage its grounds name. A branch whose domination is gone has returned.
    let setAsideReview (e: Exploration) (decl: FrontDeclaration) : SetAsideStatus list =
        Query.states e
        |> List.choose (fun s ->
            match Query.currentVerdict s with
            | Some(SetAside g) ->
                let stands =
                    match
                        dominance
                            e
                            { decl with
                                DatasetVersion = g.DatasetVersion }
                            s.Id
                            g.DominatedBy
                    with
                    | Ok d -> d
                    | Error _ -> false

                Some
                    { State = s.Id
                      Grounds = g
                      Stands = stands }
            | _ -> None)

    /// The set-aside branches that have returned: their recorded domination no longer holds.
    let returned (e: Exploration) (decl: FrontDeclaration) : StateId list =
        setAsideReview e decl
        |> List.filter (fun r -> not r.Stands)
        |> List.map (fun r -> r.State)

    /// The branches left unexpanded when a budget ran out, with the budget — never a rejection.
    let unexpanded (e: Exploration) : (StateId * BudgetGrounds) list =
        Query.states e
        |> List.choose (fun s ->
            match Query.currentVerdict s with
            | Some(BudgetExhausted g) -> Some(s.Id, g)
            | _ -> None)

    /// Per criterion of the current registration, the branches its recorded kills name and the
    /// branches it demoted from the front (M6). A replay of the record reproduces them exactly.
    let counts (e: Exploration) (decl: FrontDeclaration) : CriterionCount list =
        match Scoring.current e with
        | None -> []
        | Some r ->
            let v = viewOf e

            let onFront (f: Front) =
                f.Members |> List.map (fun m -> m.State)

            let actual = onFront (frontUnder e decl v) |> Set.ofList

            r.Criteria
            |> List.map (fun c ->
                { CriterionId = c.Id
                  Force = c.Force
                  Killed =
                    Query.states e
                    |> List.filter (fun s ->
                        match Query.criterionKill s with
                        | Some k -> k.CriterionId = c.Id && k.CriteriaHash = r.Hash
                        | None -> false)
                    |> List.map (fun s -> s.Id)
                  Demoted =
                    onFront (frontUnder e decl (without c.Id v))
                    |> List.filter (fun id -> not (Set.contains id actual)) })

    /// The one sentence a front may be rendered as. It says what the front is — branches the
    /// evidence and the declared criteria cannot separate — and that nothing is chosen.
    let describeFront (f: Front) : string =
        string (List.length f.Members)
        + " branch(es) are not dominated under the declared criteria on vintage '"
        + f.DatasetVersion
        + "' ("
        + string (List.length f.Dominated)
        + " dominated, "
        + string (List.length f.Excluded)
        + " not compared)"
        + (match f.Proposed with
           | Some id -> "; the declared tie-break proposes '" + id + "'"
           | None -> "")
        + ". Nothing here chooses between them; a person does, through assent."

/// The builders for the three recorded prunes and the remedy re-entry (D51). Each checks its
/// grounds against the record before it builds the op, and the op carries them.
[<RequireQualifiedAccess>]
module Pruning =

    let private curate (state: StateId) (verdict: CurationVerdict) (reason: string) by at : ExplorationOp =
        Curate
            { StateId = state
              Record =
                { Verdict = verdict
                  Reason = reason
                  CuratedBy = by
                  CuratedAt = at } }

    /// Kill a branch by a hard criterion of the current registration, whose row on the branch's
    /// most recent scorecard on the vintage records a failure.
    let killByCriterion
        (e: Exploration)
        (datasetVersion: string)
        (state: StateId)
        (criterionId: string)
        (curatedBy: string)
        (curatedAt: string)
        : Result<ExplorationOp, PruneRefusal> =
        match Scoring.current e, Query.tryState state e with
        | None, _ -> Error NoCriteriaRegistered
        | _, None -> Error(NoSuchState state)
        | Some r, Some s ->
            match r.Criteria |> List.tryFind (fun c -> c.Id = criterionId) with
            | None -> Error(UnknownCriterion(criterionId, r.Criteria |> List.map (fun c -> c.Id)))
            | Some c when c.Force <> Hard -> Error(NotHardCriterion criterionId)
            | Some _ ->
                match Scoring.outputOn datasetVersion s with
                | Some({ Scorecard = Some card } as o) when card.CriteriaHash = r.Hash ->
                    match card.Rows |> List.tryFind (fun row -> row.CriterionId = criterionId) with
                    | Some row when row.Verdict = Fail ->
                        let grounds =
                            { CriterionId = criterionId
                              CriteriaHash = r.Hash
                              Fit = o.Key
                              Value = row.Value
                              Margin = row.Margin
                              Quantity = row.Quantity }

                        Ok(
                            curate
                                state
                                (KillByCriterion grounds)
                                ("killed by the hard criterion '"
                                 + criterionId
                                 + "'; reachable through a remedy for it")
                                curatedBy
                                curatedAt
                        )
                    | _ -> Error(CriterionHeld(state, criterionId))
                | _ -> Error(NotJudged(state, datasetVersion))

    /// Set a branch aside because an explored alternative dominates it on every declared axis,
    /// on the declared vintage, under the current registration's scorecards.
    let setAside
        (e: Exploration)
        (decl: FrontDeclaration)
        (state: StateId)
        (dominatedBy: StateId)
        (curatedBy: string)
        (curatedAt: string)
        : Result<ExplorationOp, PruneRefusal> =
        match Query.tryState state e, Query.tryState dominatedBy e with
        | None, _ -> Error(NoSuchState state)
        | _, None -> Error(NoSuchState dominatedBy)
        | Some _, Some _ when not (Vintage.wereAlternatives state dominatedBy e) ->
            Error(NotAlternatives(state, dominatedBy))
        | Some _, Some _ ->
            let check = Selection.front e decl

            let comparedOn (id: StateId) =
                check.Excluded
                |> List.tryFind (fun x -> x.State = id)
                |> Option.map (fun x -> NotComparable(id, x.Exclusion))

            match comparedOn state, comparedOn dominatedBy with
            | Some r, _
            | _, Some r -> Error r
            | None, None ->
                let dominated =
                    check.Dominated
                    |> List.exists (fun d -> d.State = state && List.contains dominatedBy d.DominatedBy)

                if not dominated then
                    Error(NotDominated(state, dominatedBy))
                else
                    let grounds =
                        { DominatedBy = dominatedBy
                          Axes = check.Axes
                          CriteriaHash = check.CriteriaHash |> Option.defaultValue ""
                          DatasetVersion = decl.DatasetVersion }

                    Ok(
                        curate
                            state
                            (SetAside grounds)
                            ("set aside: '"
                             + dominatedBy
                             + "' dominates it on every declared axis; it returns if that changes")
                            curatedBy
                            curatedAt
                    )

    /// Record that a budget ran out with these branches unexpanded: one curation per branch, each
    /// naming the budget. Left unexpanded, never rejected.
    let budgetExhausted
        (e: Exploration)
        (budget: BudgetGrounds)
        (states: StateId list)
        (curatedBy: string)
        (curatedAt: string)
        : Result<ExplorationOp list, PruneRefusal> =
        if budget.Budget.Trim() = "" then
            Error UnnamedBudget
        elif budget.Spent < budget.Limit then
            Error(BudgetNotSpent(budget.Budget, budget.Limit, budget.Spent))
        else
            match states |> List.tryFind (fun id -> (Query.tryState id e).IsNone) with
            | Some id -> Error(NoSuchState id)
            | None ->
                Ok(
                    states
                    |> List.map (fun id ->
                        curate
                            id
                            (BudgetExhausted budget)
                            ("left unexpanded when the budget '" + budget.Budget + "' ran out; not rejected")
                            curatedBy
                            curatedAt)
                )

    /// Re-enter a branch a hard criterion killed, through a move a remedy for that criterion
    /// names. The op grants one child, `child`, made with the move's op; the fold admits that
    /// move and no other into the killed branch, which stays killed.
    let reenter
        (catalogue: RemedyDeclaration list)
        (e: Exploration)
        (state: StateId)
        (remedyId: string)
        (moveId: string)
        (child: StateId)
        (curatedBy: string)
        (curatedAt: string)
        : Result<ExplorationOp, PruneRefusal> =
        match Query.tryState state e with
        | None -> Error(NoSuchState state)
        | Some s ->
            match Query.criterionKill s with
            | None -> Error(NotKilledByCriterion state)
            | Some k ->
                match catalogue |> List.tryFind (fun r -> r.Id = remedyId) with
                | None -> Error(UnknownRemedy(remedyId, catalogue |> List.map (fun r -> r.Id)))
                | Some remedy ->
                    let criterion =
                        Scoring.registration k.CriteriaHash e
                        |> Option.bind (fun r -> r.Criteria |> List.tryFind (fun c -> c.Id = k.CriterionId))

                    let targets =
                        match criterion with
                        | Some c -> List.contains (Remedies.patternOf c) remedy.Repairs
                        | None -> false

                    if not targets then
                        Error(RemedyDoesNotTarget(remedyId, k.CriterionId))
                    else
                        match remedy.Moves |> List.tryFind (fun m -> m.Id = moveId) with
                        | None -> Error(UnknownMove(remedyId, moveId, remedy.Moves |> List.map (fun m -> m.Id)))
                        | Some move ->
                            Ok(
                                curate
                                    state
                                    (RemedyReentry
                                        { Remedy = remedyId
                                          Move = moveId
                                          Kind = move.Kind
                                          Criterion = k.CriterionId
                                          Child = child })
                                    ("re-entered through remedy '"
                                     + remedyId
                                     + "', move '"
                                     + moveId
                                     + "', for the criterion '"
                                     + k.CriterionId
                                     + "'")
                                    curatedBy
                                    curatedAt
                            )
