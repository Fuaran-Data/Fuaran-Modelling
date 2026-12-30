// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

// ============================================================================
//  The fold: one exploration op applied to one decision record.
//
//  Total and pure — every refusal is a typed `Rejection`, nothing throws, and no
//  clock, id generator or ambient state is read. That is what makes replay
//  deterministic: two hosts folding the same ops from the same start reach the
//  same record, byte for byte.
// ============================================================================

/// Derived reads over a folded exploration. Nothing here is stored — a stored
/// derivation is a second truth waiting to drift.
[<RequireQualifiedAccess>]
module Query =

    let tryState (id: StateId) (e: Exploration) : SpecState option = Map.tryFind id e.States

    /// States in the order they entered the exploration.
    let states (e: Exploration) : SpecState list =
        e.Order |> List.choose (fun id -> Map.tryFind id e.States)

    /// The current verdict on a state — the most recent curation, if any. Curation is a
    /// LOG, not a field: a state that was killed and later revived carries both acts, and
    /// the sequence is the interesting part.
    let currentVerdict (s: SpecState) : CurationVerdict option =
        match List.rev s.Curations with
        | latest :: _ -> Some latest.Verdict
        | [] -> None

    /// The hard-criterion kill standing on a state (D51): the most recent one recorded, if any.
    ///
    /// It stands for good. A criterion kill is a fact about a fit that failed a criterion somebody
    /// pre-registered as hard, so no later curation lifts it; what it allows is a way IN, through a
    /// move a remedy for that criterion names (`reentries`), which mints a new child and leaves the
    /// killed branch exactly as killed as it was.
    let criterionKill (s: SpecState) : CriterionKillGrounds option =
        s.Curations
        |> List.choose (fun c ->
            match c.Verdict with
            | KillByCriterion g -> Some g
            | _ -> None)
        |> List.tryLast

    /// The remedy-targeted re-entries recorded on a state, in the order recorded (D51).
    let reentries (s: SpecState) : RemedyGrounds list =
        s.Curations
        |> List.choose (fun c ->
            match c.Verdict with
            | RemedyReentry g -> Some g
            | _ -> None)

    /// Is this state killed — by a curator's `Kill` that is its current verdict, or by a hard
    /// criterion that stands on it? An uncurated state is live — silence is not abandonment — and
    /// a branch set aside or left unexpanded is not killed either (D51).
    let isKilled (s: SpecState) : bool =
        currentVerdict s = Some Kill || (criterionKill s).IsSome

    /// The live declaration per invariant — the most recent one for each id.
    ///
    /// Declaration is a LOG (D3's argument, applied again): a branch whose justification was
    /// restated carries both acts, and which one is current is a cheap derivation. Ordered by
    /// invariant id so two hosts reading one record enumerate it identically.
    let currentDeclarations (s: SpecState) : DivergenceDeclaration list =
        s.Divergences
        |> List.fold (fun acc d -> Map.add d.InvariantId d acc) Map.empty
        |> Map.toList
        |> List.map snd

    /// Has this state declared a divergence from `invariantId`?
    let hasDeclared (invariantId: string) (s: SpecState) : bool =
        s.Divergences |> List.exists (fun d -> d.InvariantId = invariantId)

    /// The live declaration for one invariant on one state, if there is one.
    let tryDeclaration (invariantId: string) (s: SpecState) : DivergenceDeclaration option =
        currentDeclarations s |> List.tryFind (fun d -> d.InvariantId = invariantId)

    /// Where each party that has spoken currently stands — the most recent record from each
    /// party class, ordered by party id so two hosts reading one record enumerate it
    /// identically.
    ///
    /// Assent is a LOG (D3's argument, applied a third time), so the live position is a cheap
    /// derivation off it and the sequence that produced it is not recoverable once discarded.
    /// A party that endorsed, challenged and then stood down appears here once, standing down,
    /// with the other two acts still on the record above.
    let currentAssents (s: SpecState) : AssentRecord list =
        s.Assents
        |> List.fold (fun acc a -> Map.add a.Party a acc) Map.empty
        |> Map.toList
        |> List.map snd

    /// Where one party currently stands on one state. `None` means it has said nothing —
    /// which is neither an endorsement nor a challenge, and must not be read as either.
    let tryAssent (party: PartyClassId) (s: SpecState) : AssentRecord option =
        currentAssents s |> List.tryFind (fun a -> a.Party = party)

    /// Parties whose live position on this state is a challenge.
    let challengedBy (s: SpecState) : PartyClassId list =
        currentAssents s
        |> List.filter (fun a -> a.Verdict = Challenge)
        |> List.map (fun a -> a.Party)

    /// The lineage from the root down to `id`, inclusive. Empty when `id` is unknown.
    /// Total on a well-founded record; the visited set makes it total unconditionally.
    let path (id: StateId) (e: Exploration) : StateId list =
        let rec walk (seen: Set<StateId>) (acc: StateId list) (cur: StateId) =
            if Set.contains cur seen then
                acc
            else
                match Map.tryFind cur e.States with
                | None -> acc
                | Some s ->
                    let acc = cur :: acc

                    match s.Parent with
                    | Some p -> walk (Set.add cur seen) acc p
                    | None -> acc

        match Map.tryFind id e.States with
        | None -> []
        | Some _ -> walk Set.empty [] id

    /// The direct children of `id`, in exploration order.
    let children (id: StateId) (e: Exploration) : StateId list =
        states e
        |> List.filter (fun s -> s.Parent = Some id)
        |> List.map (fun s -> s.Id)

    /// States with no children — the frontier of the exploration.
    let leaves (e: Exploration) : StateId list =
        let parents = states e |> List.choose (fun s -> s.Parent) |> Set.ofList
        e.Order |> List.filter (fun id -> not (Set.contains id parents))

    /// States whose current verdict is `Keep` — what a curator settled on, in exploration
    /// order. Note the asymmetry with `isKilled`: silence is not abandonment, but silence is
    /// not endorsement either, so an uncurated state is neither kept nor killed.
    let keptStates (e: Exploration) : StateId list =
        states e
        |> List.filter (fun s -> currentVerdict s = Some Keep)
        |> List.map (fun s -> s.Id)

    /// States carrying an explicit `Kill`.
    let killedStates (e: Exploration) : StateId list =
        states e |> List.filter isKilled |> List.map (fun s -> s.Id)

    /// States nobody has curated either way.
    let uncuratedStates (e: Exploration) : StateId list =
        states e
        |> List.filter (fun s -> (currentVerdict s).IsNone)
        |> List.map (fun s -> s.Id)

    /// Every outcome recorded anywhere in the exploration, paired with its state, in
    /// exploration order. The self-contained evidence base, read offline.
    let outcomes (e: Exploration) : (StateId * OutcomeSnapshot) list =
        states e |> List.collect (fun s -> s.Outcomes |> List.map (fun o -> s.Id, o))

    /// Every outcome one state carries on ONE dataset vintage, in the order they were
    /// recorded.
    ///
    /// A branch can carry more than one fit on one vintage — a different seed, a different
    /// provider, a re-fit after a fix — and all of them are evidence, so this returns the list
    /// rather than picking. WHICH of them a question reads is that question's business and is
    /// stated where the question is asked: a comparison "on this vintage" takes the most
    /// recent, because where a branch stands now is what it is asking, and a reader who wanted
    /// the whole series would be asking the vintage axis's other question instead.
    let outcomesOn (datasetVersion: string) (s: SpecState) : OutcomeSnapshot list =
        s.Outcomes |> List.filter (fun o -> o.Key.DatasetVersion = datasetVersion)

    /// States carrying at least one outcome — the branches that have actually been fitted,
    /// in exploration order.
    ///
    /// Deliberately blind to curation: a killed branch that was fitted is fitted, and it is
    /// precisely the branch a replay exists to re-test. Filtering by verdict here would be
    /// the quiet way to lose the counterfactuals the whole design keeps.
    let fittedStates (e: Exploration) : StateId list =
        states e
        |> List.filter (fun s -> not (List.isEmpty s.Outcomes))
        |> List.map (fun s -> s.Id)

    /// Every replay campaign recorded on this exploration, in the order they were recorded.
    let replays (e: Exploration) : ReplayReceipt list = e.Replays

    /// Proposals that have been tabled and not yet resolved.
    let openProposals (e: Exploration) : BranchProposal list =
        e.Proposals
        |> Map.toList
        |> List.filter (fun (id, _) -> not (Map.containsKey id e.Resolutions))
        |> List.map snd

/// The op fold.
[<RequireQualifiedAccess>]
module Reducer =

    let private snoc (appendReverse: bool) (x: 'a) (xs: 'a list) : 'a list =
        if appendReverse then x :: xs else xs @ [ x ]

    let private addState (appendReverse: bool) (s: SpecState) (e: Exploration) : Exploration =
        { e with
            States = Map.add s.Id s e.States
            Order = snoc appendReverse s.Id e.Order
            Head = Some s.Id }

    let private currentVerdictOf (appendReverse: bool) (s: SpecState) : CurationVerdict option =
        if appendReverse then
            match s.Curations with
            | latest :: _ -> Some latest.Verdict
            | [] -> None
        else
            Query.currentVerdict s

    let private criterionKillOf (appendReverse: bool) (s: SpecState) : CriterionKillGrounds option =
        if appendReverse then
            s.Curations
            |> List.tryPick (fun c ->
                match c.Verdict with
                | KillByCriterion g -> Some g
                | _ -> None)
        else
            Query.criterionKill s

    /// The state must exist AND be extendable by this move: a killed branch is a decision, and
    /// silently growing one would erase it.
    ///
    /// A branch a hard criterion killed admits exactly the moves a remedy re-entry on it names
    /// (D51): the child id the re-entry names, made with the op its move kind names, for the
    /// criterion that killed it. Anything else into it is `KilledByCriterion`.
    let private requireLive
        (appendReverse: bool)
        (id: StateId)
        (child: StateId)
        (move: MoveKind)
        (e: Exploration)
        : Result<SpecState, Rejection> =
        match Map.tryFind id e.States with
        | None -> Error(UnknownState id)
        | Some s when currentVerdictOf appendReverse s = Some Kill -> Error(KilledState id)
        | Some s ->
            match criterionKillOf appendReverse s with
            | None -> Ok s
            | Some k when
                Query.reentries s
                |> List.exists (fun r -> r.Child = child && r.Kind = move && r.Criterion = k.CriterionId)
                ->
                Ok s
            | Some k -> Error(KilledByCriterion(id, k.CriterionId))

    /// What the fold refuses about a curation, beyond the state existing (D51): a `Keep` of a
    /// branch a hard criterion killed, a re-entry whose criterion is not the one that killed the
    /// branch, and a re-entry naming a child id already taken.
    let private prunable
        (appendReverse: bool)
        (st: SpecState)
        (verdict: CurationVerdict)
        (e: Exploration)
        : Rejection option =
        let killedBy =
            criterionKillOf appendReverse st |> Option.map (fun k -> k.CriterionId)

        match verdict, killedBy with
        | Keep, Some criterion -> Some(KilledByCriterion(st.Id, criterion))
        | RemedyReentry g, _ when killedBy <> Some g.Criterion -> Some(RemedyMisdirected(st.Id, g.Criterion, killedBy))
        | RemedyReentry g, _ when Map.containsKey g.Child e.States -> Some(DuplicateState g.Child)
        | _ -> None

    let private requireFresh (id: StateId) (e: Exploration) : Result<unit, Rejection> =
        if Map.containsKey id e.States then
            Error(DuplicateState id)
        else
            Ok()

    let private requireSeeded (e: Exploration) : Result<unit, Rejection> =
        match e.Root with
        | Some _ -> Ok()
        | None -> Error NotSeeded

    let private reverseLists (e: Exploration) : Exploration =
        { e with
            Order = List.rev e.Order
            Replays = List.rev e.Replays
            Criteria = List.rev e.Criteria
            States =
                e.States
                |> Map.map (fun _ st ->
                    { st with
                        Curations = List.rev st.Curations
                        Outcomes = List.rev st.Outcomes
                        Divergences = List.rev st.Divergences
                        Assents = List.rev st.Assents
                        Outputs = List.rev st.Outputs }) }

    /// Apply one op. Total: every failure is a typed `Rejection`.
    let rec private applyCore
        (appendReverse: bool)
        (op: ExplorationOp)
        (e: Exploration)
        : Result<Exploration, Rejection> =
        match op with
        | Seed s ->
            match e.Root with
            | Some existing -> Error(AlreadySeeded existing)
            | None ->
                let st =
                    { Id = s.StateId
                      Label = s.Label
                      Parent = None
                      Origin = Seeded
                      Payload = s.Payload
                      Curations = []
                      Outcomes = []
                      Divergences = []
                      Assents = []
                      Outputs = [] }

                Ok
                    { addState appendReverse st e with
                        Root = Some s.StateId }

        | Fork f ->
            requireSeeded e
            |> Result.bind (fun () -> requireFresh f.StateId e)
            |> Result.bind (fun () -> requireLive appendReverse f.From f.StateId ForkMove e)
            |> Result.map (fun _ ->
                let st =
                    { Id = f.StateId
                      Label = f.Label
                      Parent = Some f.From
                      Origin = ForkedFrom f.From
                      Payload = f.Payload
                      Curations = []
                      Outcomes = []
                      Divergences = []
                      Assents = []
                      Outputs = [] }

                addState appendReverse st e)

        | ReturnTo r ->
            requireSeeded e
            |> Result.bind (fun () ->
                if Map.containsKey r.To e.States then
                    Ok { e with Head = Some r.To }
                else
                    Error(UnknownState r.To))

        | CherryPick c ->
            requireSeeded e
            |> Result.bind (fun () -> requireFresh c.StateId e)
            |> Result.bind (fun () ->
                match Map.tryFind c.Source e.States with
                | None -> Error(UnknownState c.Source)
                | Some _ -> Ok())
            |> Result.bind (fun () -> requireLive appendReverse c.Onto c.StateId CherryPickMove e)
            |> Result.map (fun _ ->
                let st =
                    { Id = c.StateId
                      Label = c.Label
                      Parent = Some c.Onto
                      Origin = CherryPickedFrom(c.Source, c.Onto)
                      Payload = c.Payload
                      Curations = []
                      Outcomes = []
                      Divergences = []
                      Assents = []
                      Outputs = [] }

                addState appendReverse st e)

        // Two checks belong to the recorded pruning (D51), and both are about the record's own
        // shape, so both replay on every line that carries the state. A criterion kill stands,
        // so a `Keep` cannot quietly lift it; and a re-entry must target the criterion that
        // killed the branch and name a child id nobody has taken. Whether a kill's scorecard,
        // a dominance or a budget is TRUE of the evidence is asked one layer out, in `Pruning`.
        | Curate c ->
            match Map.tryFind c.StateId e.States with
            | None -> Error(UnknownState c.StateId)
            | Some st ->
                match prunable appendReverse st c.Record.Verdict e with
                | Some refusal -> Error refusal
                | None ->
                    let st' =
                        { st with
                            Curations = snoc appendReverse c.Record st.Curations }

                    Ok
                        { e with
                            States = Map.add st.Id st' e.States }

        | Annotate a ->
            match Map.tryFind a.StateId e.States with
            | None -> Error(UnknownState a.StateId)
            | Some st ->
                if st.Outcomes |> List.exists (fun o -> o.Key = a.Snapshot.Key) then
                    Error(DuplicateOutcome(a.StateId, a.Snapshot.Key))
                else
                    let st' =
                        { st with
                            Outcomes = snoc appendReverse a.Snapshot st.Outcomes }

                    Ok
                        { e with
                            States = Map.add st.Id st' e.States }

        // A declaration is appended, never replaced, and no duplicate guard stands over it.
        // Re-declaring one invariant on one branch is a legitimate act — the argument was
        // restated, or restated differently — and the sequence is the interesting part, so
        // this follows `Curate` rather than `Annotate`. `Query.currentDeclarations` derives
        // the live position off the log.
        //
        // The fold does NOT check the invariant id. It cannot: the invariant vocabulary is
        // declared by a dialect and is exactly as opaque here as a spec payload's interior.
        // That gate lives one layer out, in `Forest.declareDivergence`, which has the
        // comparator set to check against — gate before fold, as everywhere else.
        | Declare d ->
            match Map.tryFind d.StateId e.States with
            | None -> Error(UnknownState d.StateId)
            | Some st ->
                let st' =
                    { st with
                        Divergences = snoc appendReverse d.Declaration st.Divergences }

                Ok
                    { e with
                        States = Map.add st.Id st' e.States }

        // An assent is appended, never replaced, and no duplicate guard stands over it —
        // this follows `Curate` and `Declare` rather than `Annotate`. A party that endorses,
        // later challenges, and later stands down has said three things, and every one of
        // them is a legitimate act; `Query.currentAssents` derives the live position off the
        // log. Nothing here removes a record, including the record a withdrawal withdraws:
        // "withdrawn" is a position a party now holds, not a hole where one used to be.
        //
        // The fold does NOT check the party class, for exactly the reason it does not check
        // an invariant id: the declared set is policy data the fold cannot see. That gate
        // lives one layer out, in `PartyAssent.record`, which is handed the declared classes
        // — gate before fold, as everywhere else.
        //
        // A challenge is recordable on any state that exists, killed or live. An objection to
        // a branch somebody already abandoned is still worth having on the record, and
        // refusing it would be the one shape in which a challenge could be silenced by acting
        // first.
        | Assent a ->
            match Map.tryFind a.StateId e.States with
            | None -> Error(UnknownState a.StateId)
            | Some st ->
                let st' =
                    { st with
                        Assents = snoc appendReverse a.Record st.Assents }

                Ok
                    { e with
                        States = Map.add st.Id st' e.States }

        // A replay receipt is the record of an act, so the fold checks the act's account
        // rather than its evidence. Three things, and the third is the one worth having:
        // the exploration must be seeded, every branch it names must exist, and the receipt
        // must ACCOUNT for every branch it says it requested. A receipt that lost a branch
        // between requesting and answering is the failure the execution port's own receipt
        // is shaped to prevent — a submission the submitter believes was taken and nothing
        // has a record of — and here, one layer up, the fold can simply refuse it.
        //
        // Nothing about the outcomes is checked, because none of them are here. They
        // arrived by `Annotate`, each through the duplicate-outcome guard, which is the
        // whole reason a replay does not carry its own evidence.
        | Replay r ->
            let receipt = r.Receipt

            let unknown =
                receipt.Requested |> List.tryFind (fun id -> not (Map.containsKey id e.States))

            requireSeeded e
            |> Result.bind (fun () ->
                if e.Replays |> List.exists (fun x -> x.ReplayId = receipt.ReplayId) then
                    Error(DuplicateReplay receipt.ReplayId)
                else
                    Ok())
            |> Result.bind (fun () ->
                match unknown with
                | Some id -> Error(UnknownState id)
                | None -> Ok())
            |> Result.bind (fun () ->
                if ReplayReceipt.isTotal receipt then
                    Ok()
                else
                    Error(IncompleteReplay receipt.ReplayId))
            |> Result.map (fun () ->
                { e with
                    Replays = snoc appendReverse receipt e.Replays })

        // A registration is appended, never replaced (D46): the log is how a reader tells which
        // set judged which branch once the rules have moved. The fold checks the one thing it can
        // check from the op alone — that the stated hash is the set's — and nothing about the
        // run's history, so a registration replays identically on every line that carries it.
        // Whether a change of rules gave its reason is asked one layer out, in
        // `Scoring.register`, against the record as a whole.
        | Register r ->
            let minted = Criteria.hash r.Registration.Criteria

            requireSeeded e
            |> Result.bind (fun () ->
                if r.Registration.Hash = minted then
                    Ok()
                else
                    Error(CriteriaHashMismatch(r.Registration.Hash, minted)))
            |> Result.map (fun () ->
                { e with
                    Criteria = snoc appendReverse r.Registration e.Criteria })

        // An output record joins a fit the state already carries, under that fit's own key, and
        // once (D46). It is on the state's line, after the annotation it reads, so both checks
        // replay on every line that carries it.
        | Score s ->
            match Map.tryFind s.StateId e.States with
            | None -> Error(UnknownState s.StateId)
            | Some st ->
                let key = s.Record.Key

                if not (st.Outcomes |> List.exists (fun o -> o.Key = key)) then
                    Error(UnknownOutcome(s.StateId, key))
                elif st.Outputs |> List.exists (fun o -> o.Key = key) then
                    Error(DuplicateOutput(s.StateId, key))
                else
                    Ok
                        { e with
                            States =
                                Map.add
                                    st.Id
                                    { st with
                                        Outputs = snoc appendReverse s.Record st.Outputs }
                                    e.States }

        | Propose p ->
            let pr = p.Proposal

            if Map.containsKey pr.ProposalId e.Proposals then
                Error(ProposalAlreadyTabled pr.ProposalId)
            else
                requireSeeded e
                |> Result.bind (fun () -> requireFresh pr.ProposedId e)
                |> Result.bind (fun () -> requireLive appendReverse pr.From pr.ProposedId ForkMove e)
                |> Result.map (fun _ ->
                    { e with
                        Proposals = Map.add pr.ProposalId pr e.Proposals })

        | Resolve r ->
            match Map.tryFind r.ProposalId e.Proposals with
            | None -> Error(UnknownProposal r.ProposalId)
            | Some pr ->
                if Map.containsKey r.ProposalId e.Resolutions then
                    Error(ProposalAlreadyResolved r.ProposalId)
                else
                    let recorded =
                        { e with
                            Resolutions = Map.add r.ProposalId r.Outcome e.Resolutions }

                    match r.Outcome with
                    | Declined _ -> Ok recorded
                    | Accepted ->
                        requireFresh pr.ProposedId recorded
                        |> Result.bind (fun () -> requireLive appendReverse pr.From pr.ProposedId ForkMove recorded)
                        |> Result.map (fun _ ->
                            let st =
                                { Id = pr.ProposedId
                                  Label = pr.Label
                                  Parent = Some pr.From
                                  Origin = FromProposal(pr.ProposalId, pr.From)
                                  Payload = pr.Payload
                                  Curations = []
                                  Outcomes = []
                                  Divergences = []
                                  Assents = []
                                  Outputs = [] }

                            addState appendReverse st recorded)

        // A re-score is explicit (D53): it follows a record the fit already carries, says why, and
        // is appended beside it, so the earlier card stays and keeps naming the routine versions
        // it was judged through. A score of a fit already scored is still `DuplicateOutput`.
        | Rescore s ->
            match Map.tryFind s.StateId e.States with
            | None -> Error(UnknownState s.StateId)
            | Some st ->
                let key = s.Record.Key

                if not (st.Outputs |> List.exists (fun o -> o.Key = key)) then
                    Error(NothingToRescore(s.StateId, key))
                else
                    match s.Record.Rescored with
                    | Some reason when reason.Trim() <> "" ->
                        Ok
                            { e with
                                States =
                                    Map.add
                                        st.Id
                                        { st with
                                            Outputs = snoc appendReverse s.Record st.Outputs }
                                        e.States }
                    | _ -> Error(UnreasonedRescore(s.StateId, key))

        // The routine register (D53). Each op is the register's own transition, refused by name;
        // none reads a branch, so each replays identically on every line that carries it. A
        // registration's definition hash is not held to its form here: `Session.submit` does that,
        // so a record made before the rule still folds (D70).
        | RegisterRoutine r ->
            requireSeeded e
            |> Result.bind (fun () ->
                Routines.replayRegistration r.Registration e.Routines
                |> Result.mapError RoutineRefused)
            |> Result.map (fun book -> { e with Routines = book })
        | RecordValidation r ->
            Routines.recordRun r.Run e.Routines
            |> Result.mapError RoutineRefused
            |> Result.map (fun book -> { e with Routines = book })
        | ValidateRoutine v ->
            Routines.validate v.Routine v.VectorSetHash v.AcceptedBy v.AcceptedAt v.Reason e.Routines
            |> Result.mapError RoutineRefused
            |> Result.map (fun book -> { e with Routines = book })
        | RetireRoutine r ->
            Routines.retire r.Routine r.RetiredBy r.RetiredAt r.Reason e.Routines
            |> Result.mapError RoutineRefused
            |> Result.map (fun book -> { e with Routines = book })

        // The guided-modelling record (D52). A mandate, a card and an answer are recorded by
        // their own rules; an op under a mandate is admitted against the mandate first, then
        // folds as the op it wraps, then is attributed to the mandate.
        | Mandate m -> Grants.record m.Mandate e
        | Card c -> Decisions.pose c.Card e
        | Answer a -> Decisions.answer a.Answer e
        | Under u ->
            Grants.admit u e
            |> Result.bind (fun () -> applyCore appendReverse u.Op e)
            |> Result.map (Grants.attribute u)

    /// Apply one op. Total: every failure is a typed `Rejection`.
    let apply (op: ExplorationOp) (e: Exploration) : Result<Exploration, Rejection> = applyCore false op e

    /// Fold a whole op sequence. Stops at the first rejection, naming its 0-based index —
    /// a partial fold with no position is not a diagnosis.
    let applyAll (ops: ExplorationOp list) (e: Exploration) : Result<Exploration, int * Rejection> =
        let rec go i st =
            function
            | [] -> Ok(reverseLists st)
            | op :: rest ->
                match applyCore true op st with
                | Ok st' -> go (i + 1) st' rest
                | Error r -> Error(i, r)

        go 0 (reverseLists e) ops
