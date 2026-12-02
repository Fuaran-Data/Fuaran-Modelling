// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

// ============================================================================
//  Decision cards (D52).
//
//  A card is a question the agent puts to the practitioner, as a record: one
//  sentence, its options (branches or actions, each with the fit whose
//  scorecard it rests on and its cost), the agent's recommendation and its
//  reasoning, and what was not tried. The answer is the practitioner's — never
//  delegable — and its reason, in the practitioner's words, becomes the reason
//  of any curation it leads to.
//
//  No decision by default: an unanswered card blocks only what depends on it —
//  a grant that names it as its confirmation — and nothing else. The branches
//  its options name stay open to work.
//
//  The agreement rate is a read: per decision kind, how often an answered
//  card's recommendation was taken. Evidence for widening autonomy, which only
//  the practitioner can do; nothing here widens anything.
// ============================================================================

/// The agreement rate's row for one decision kind.
type AgreementRow =
    {
        Kind: string
        /// Answered cards that carried a recommendation and whose answer took it.
        Accepted: int
        /// Answered cards that carried a recommendation and whose answer took another option.
        Overridden: int
        /// Answered cards that carried no recommendation — no agreement to count.
        Unrecommended: int
        /// Of the answers counted above, how many were given in a batch. A batch answer counts once
        /// per sibling it covered, because each sibling recorded its own answer.
        Batched: int
    }

[<RequireQualifiedAccess>]
module AgreementRow =

    /// Accepted over recommended answers; `None` where no recommended card was answered.
    let rate (r: AgreementRow) : float option =
        match r.Accepted + r.Overridden with
        | 0 -> None
        | n -> Some(float r.Accepted / float n)

[<RequireQualifiedAccess>]
module Decisions =

    let tryCard (id: CardId) (e: Exploration) : DecisionCard option =
        e.Guidance.Cards |> List.tryFind (fun c -> c.CardId = id)

    let tryAnswer (id: CardId) (e: Exploration) : CardAnswer option =
        e.Guidance.Answers |> List.tryFind (fun a -> a.CardId = id)

    /// Why a card is malformed, if it is: no question, no options, an option id repeated, or a
    /// recommendation that names no option.
    let malformed (c: DecisionCard) : string option =
        let ids = c.Options |> List.map (fun o -> o.OptionId)

        if System.String.IsNullOrWhiteSpace c.Question then
            Some "it asks no question"
        elif List.isEmpty ids then
            Some "it offers no option"
        elif List.length (List.distinct ids) <> List.length ids then
            Some "an option id is repeated"
        else
            match c.Recommendation with
            | Some r when not (List.contains r ids) -> Some("the recommendation '" + r + "' names no option")
            | _ -> None

    /// The fold's rule for a `Card` op: the record is seeded, the id is fresh, the card is well
    /// formed. Nothing about the branches its options name is checked: a card refers to them, and
    /// a card that refused to record until they existed on its own line would replay differently
    /// on another.
    let pose (c: DecisionCard) (e: Exploration) : Result<Exploration, Rejection> =
        if Option.isNone e.Root then
            Error NotSeeded
        elif tryCard c.CardId e |> Option.isSome then
            Error(DuplicateCard c.CardId)
        else
            match malformed c with
            | Some reason -> Error(MalformedCard(c.CardId, reason))
            | None ->
                Ok
                    { e with
                        Guidance =
                            { e.Guidance with
                                Cards = e.Guidance.Cards @ [ c ] } }

    /// The fold's rule for an `Answer` op: the card exists and is unanswered, the option is one it
    /// offers, and the answer gives its reason.
    let answer (a: CardAnswer) (e: Exploration) : Result<Exploration, Rejection> =
        match tryCard a.CardId e with
        | None -> Error(UnknownCard a.CardId)
        | Some _ when tryAnswer a.CardId e |> Option.isSome -> Error(CardAlreadyAnswered a.CardId)
        | Some c when not (c.Options |> List.exists (fun o -> o.OptionId = a.Chosen)) ->
            Error(UnknownOption(a.CardId, a.Chosen))
        | Some _ when System.String.IsNullOrWhiteSpace a.Reason -> Error(UnreasonedAnswer a.CardId)
        | Some _ ->
            Ok
                { e with
                    Guidance =
                        { e.Guidance with
                            Answers = e.Guidance.Answers @ [ a ] } }

    /// The cards no answer has reached yet, in the order posed.
    let pending (e: Exploration) : DecisionCard list =
        e.Guidance.Cards |> List.filter (fun c -> tryAnswer c.CardId e |> Option.isNone)

    /// The option an answer chose.
    let chosen (c: DecisionCard) (a: CardAnswer) : CardOption option =
        c.Options |> List.tryFind (fun o -> o.OptionId = a.Chosen)

    /// The curation an answer leads to, with the practitioner's reason as its reason. The chosen
    /// option must name a branch; a `PruneBranch` option takes only a verdict of its prune kind,
    /// whose grounds the caller builds (D51's builders check them against the record). Answering
    /// is the practitioner's act, and so is this curation: it is made under no mandate.
    let curation (c: DecisionCard) (a: CardAnswer) (verdict: CurationVerdict) : Result<CurateOp, string> =
        let curate (state: StateId) : CurateOp =
            { StateId = state
              Record =
                { Verdict = verdict
                  Reason = a.Reason
                  CuratedBy = a.AnsweredBy
                  CuratedAt = a.AnsweredAt } }

        if a.CardId <> c.CardId then
            Error("the answer is to card '" + a.CardId + "', not '" + c.CardId + "'")
        else
            match chosen c a |> Option.map (fun o -> o.Choice) with
            | None -> Error("card '" + c.CardId + "' offers no option '" + a.Chosen + "'")
            | Some(TakeAction _) -> Error("the chosen option is an action, not a branch: it leads to no curation")
            | Some(TakeBranch state) -> Ok(curate state)
            | Some(PruneBranch(state, kind)) when PruneKind.ofVerdict verdict = Some kind -> Ok(curate state)
            | Some(PruneBranch(_, kind)) ->
                Error(
                    "the chosen option prunes by "
                    + PruneKind.encode kind
                    + "; the verdict given is "
                    + CurationVerdict.encode verdict
                )

    /// The agreement rate by decision kind, over the answered cards of any number of records — one
    /// exploration, or every sibling of a forest. Rows are in kind order.
    let agreement (records: Exploration list) : AgreementRow list =
        records
        |> List.collect (fun e ->
            e.Guidance.Answers
            |> List.choose (fun a -> tryCard a.CardId e |> Option.map (fun c -> c, a)))
        |> List.groupBy (fun (c, _) -> c.Kind)
        |> List.sortBy fst
        |> List.map (fun (kind, answered) ->
            let count p =
                answered |> List.filter p |> List.length

            { Kind = kind
              Accepted = count (fun (c, a) -> c.Recommendation = Some a.Chosen)
              Overridden =
                count (fun (c, a) ->
                    match c.Recommendation with
                    | Some r -> r <> a.Chosen
                    | None -> false)
              Unrecommended = count (fun (c, _) -> Option.isNone c.Recommendation)
              Batched = count (fun (_, a) -> Option.isSome a.Batch) })
