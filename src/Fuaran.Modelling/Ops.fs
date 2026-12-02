// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

// ============================================================================
//  The exploration op vocabulary — the closed set of moves that can change a
//  decision record. Model building is a branching exploratory search: from a
//  state you fork, each branch is informative even when abandoned, you return
//  to an earlier state and fork again, and a good idea found on one branch is
//  re-landed on another. Four moves (seed and fork, return, cherry-pick) carry the
//  search itself; curate and annotate tend and label it. The rest are the
//  record's governance: declare, assent, replay, propose and resolve cover
//  declared intent, agreement, re-running a branch and settling a proposal;
//  register pre-registers a set of output criteria, and score records an
//  output snapshot and scorecard against a fit the state already carries.
//  Mandate, card and answer record the guided half (D52): the run or grant work
//  ran under and the turn behind it, the questions put to a practitioner and
//  the answers given; `Under` attributes any op to the mandate it ran under.
//
//  It is closed on purpose. An exhaustive match over these cases is how a
//  policy table, a wire codec and a projection all stay total.
// ============================================================================

/// Start an exploration at its first state.
type SeedOp =
    { StateId: StateId
      Label: string
      Payload: SpecPayload }

/// Fork a new state from an existing one. The parent is untouched — forking is
/// additive, always.
type ForkOp =
    { StateId: StateId
      From: StateId
      Label: string
      Payload: SpecPayload }

/// Move the working head back to an ancestor (or to any existing state). Records the
/// intent to resume from there; destroys nothing.
type ReturnOp = { To: StateId }

/// Re-land `Source`'s payload as a new child of `Onto`. The manager copies the payload
/// verbatim — deciding what "the price control from that branch" means inside a payload
/// is dialect knowledge, so the caller supplies the rendered result.
type CherryPickOp =
    { StateId: StateId
      Source: StateId
      Onto: StateId
      Label: string
      Payload: SpecPayload }

/// Record a curation verdict — keep, kill, or note — with its reason.
type CurateOp =
    { StateId: StateId
      Record: CurationRecord }

/// Annotate a state with what an execution backend reported.
type AnnotateOp =
    { StateId: StateId
      Snapshot: OutcomeSnapshot }

/// Record a justified departure from a cross-sibling invariant, on the branch that departs.
///
/// It attaches to a STATE rather than to a forest, and that placement is the whole design.
/// A declaration recorded forest-side would be a cross-sibling op — a second place a
/// sibling's record can be changed from, and the one place per-sibling independence would
/// leak. Recorded here it is an ordinary op on one exploration: it hangs off that state's
/// own line, replays with it, and is attributable and unrewritable like every other op.
///
/// There is deliberately NO op that names two siblings. Coherence across a forest lives at
/// the process layer — one policy applied independently — and every act that changes a
/// record is an act within one sibling.
type DeclareOp =
    { StateId: StateId
      Declaration: DivergenceDeclaration }

/// Record one party class's position on a spec state: an endorsement, a challenge, or a
/// withdrawal, each with its reason.
///
/// The SECOND quality axis, recorded in the same op-DAG as the first. Statistical evidence
/// reaches a state through `Annotate`; whether the people who have to live with the state
/// stand behind it reaches it through here, and neither is derivable from the other. What
/// makes the pair worth having is precisely that they can DISAGREE — gates that hold under a
/// standing challenge, gates that fail under full endorsement — and a record that carried
/// only the first would leave the disagreement in somebody's head.
///
/// It attaches to a STATE, like a curation and like a declaration, and for the same reason: a
/// position recorded anywhere else would be a second place a branch can be spoken for from,
/// and this one replays with the branch it is about.
///
/// A challenge downgrades nothing, blocks nothing and deletes nothing. It is recorded,
/// justified and priced, exactly as a divergence declaration is — the mechanism's job is to
/// make an objection cheap to record and impossible to record invisibly, not to stop work.
type AssentOp =
    { StateId: StateId
      Record: AssentRecord }

/// Record that a replay campaign happened: which vintage, which branches, what landed,
/// what was refused, by whom and when.
///
/// A replay is an ACT and is recorded as one. The evidence it gathers is not recorded here:
/// each landed outcome reached its branch through the ordinary `Annotate` op, so there is
/// still exactly one route by which an outcome enters a decision record, and this op is the
/// receipt for the campaign that drove it. An op that carried the snapshots itself would be
/// that second route, and the second route is always the one that skips a rule — here the
/// duplicate-outcome guard, which is the only thing standing between a replay run twice and
/// a doubled evidence base.
///
/// It names one exploration, like every other op. A replay spans BRANCHES, which is ordinary;
/// nothing here spans siblings, which is the line that matters.
type ReplayOp = { Receipt: ReplayReceipt }

/// Register a criteria set against the exploration (D46): its pre-registration at run start,
/// or a recorded change of rules mid-run.
///
/// It concerns the RUN rather than any branch, so it hangs off the cursor and claims no
/// state's line, as a replay receipt does. That is also why the fold does not ask whether a
/// scorecard's set was registered first: a path replay along one line does not carry the
/// registration, and a fold that required it would refuse a line that was valid when it was
/// written. The question is asked one layer out, in `Scoring.score`, against the whole record.
type RegisterOp = { Registration: CriteriaRegistration }

/// Record what a dialect read off one of a state's fits, and — where a registered set judged
/// it — the scorecard (D46). Keyed by the fit's composite key, and on the state's own line.
type ScoreOp =
    { StateId: StateId
      Record: OutputRecord }

/// Table a branch proposal for review.
type ProposeOp = { Proposal: BranchProposal }

/// Resolve a tabled proposal. `Accepted` materialises the proposed state.
type ResolveOp =
    { ProposalId: ProposalId
      Outcome: ProposalOutcome
      ResolvedBy: string }

/// Open a run or record a grant, with the turn behind it (D52). It concerns the run rather than
/// any branch, as a criteria registration does.
type MandateOp = { Mandate: MandateRecord }

/// Pose a decision card (D52).
type CardOp = { Card: DecisionCard }

/// Answer a decision card (D52). Never delegable: an answer is the practitioner's.
type AnswerOp = { Answer: CardAnswer }

/// Register a routine version (D53). It concerns the run, as a criteria registration does; a
/// version derived from a predecessor descends from the predecessor's last op.
type RegisterRoutineOp = { Registration: RoutineRegistration }

/// Record the result of running a routine against its reference-vector set (D53). Evidence a
/// person may later accept; not a transition.
type RecordValidationOp = { Run: VectorRun }

/// Validate a routine version: a person accepts a recorded, passing vector run (D53). Never
/// delegable, and refused from a policy or peer actor by name.
type ValidateRoutineOp =
    { Routine: RoutineRef
      VectorSetHash: string
      AcceptedBy: RoutineActor
      AcceptedAt: string
      Reason: string }

/// Retire a routine version, with a reason (D53).
type RetireRoutineOp =
    { Routine: RoutineRef
      RetiredBy: string
      RetiredAt: string
      Reason: string }

/// Score a fit again (D53): an explicit act with a reason, appended beside the record it
/// follows, which stays.
type RescoreOp =
    { StateId: StateId
      Record: OutputRecord }

/// The closed exploration op vocabulary.
type ExplorationOp =
    | Seed of SeedOp
    | Fork of ForkOp
    | ReturnTo of ReturnOp
    | CherryPick of CherryPickOp
    | Curate of CurateOp
    | Annotate of AnnotateOp
    | Declare of DeclareOp
    | Assent of AssentOp
    | Replay of ReplayOp
    | Propose of ProposeOp
    | Resolve of ResolveOp
    | Register of RegisterOp
    | Score of ScoreOp
    | Mandate of MandateOp
    | Card of CardOp
    | Answer of AnswerOp
    | RegisterRoutine of RegisterRoutineOp
    | RecordValidation of RecordValidationOp
    | ValidateRoutine of ValidateRoutineOp
    | RetireRoutine of RetireRoutineOp
    | Rescore of RescoreOp
    /// An op made under a run or a grant (D52): the provenance an op carries. Not a kind of its
    /// own — it is the op it wraps, attributed — so on the wire it is one `under` key on that
    /// op's object, and an op made under nothing encodes to the bytes it always did.
    | Under of UnderOp

/// The op, the mandate it ran under, and the dialect move it makes, where it makes one.
and UnderOp =
    { Mandate: MandateId
      Move: string option
      Op: ExplorationOp }

/// The op vocabulary as a flat enumeration — the axis a policy table, a coverage gate
/// and an introspection surface all quantify over.
type OpKind =
    | SeedKind
    | ForkKind
    | ReturnKind
    | CherryPickKind
    | CurateKind
    | AnnotateKind
    | DeclareKind
    | AssentKind
    | ReplayKind
    | ProposeKind
    | ResolveKind
    | RegisterKind
    | ScoreKind
    | MandateKind
    | CardKind
    | AnswerKind
    | RegisterRoutineKind
    | RecordValidationKind
    | ValidateRoutineKind
    | RetireRoutineKind
    | RescoreKind

// `Rejection` used to live here, beside the vocabulary whose refusals it enumerates. It
// moved to `Types.fs` when a replay receipt began carrying one per branch that did not
// land: the receipt is part of the folded record, so its refusal vocabulary has to be
// declared before the record is. Same name, same namespace, same cases plus two.

[<RequireQualifiedAccess>]
module OpKind =

    /// Every kind. Exhaustive by construction — the conformance suite pins that this
    /// list and the `ExplorationOp` cases stay in step.
    let all =
        [ SeedKind
          ForkKind
          ReturnKind
          CherryPickKind
          CurateKind
          AnnotateKind
          DeclareKind
          AssentKind
          ReplayKind
          ProposeKind
          ResolveKind
          RegisterKind
          ScoreKind
          MandateKind
          CardKind
          AnswerKind
          RegisterRoutineKind
          RecordValidationKind
          ValidateRoutineKind
          RetireRoutineKind
          RescoreKind ]

    let encode (k: OpKind) : string =
        match k with
        | SeedKind -> "seed"
        | ForkKind -> "fork"
        | ReturnKind -> "return"
        | CherryPickKind -> "cherryPick"
        | CurateKind -> "curate"
        | AnnotateKind -> "annotate"
        | DeclareKind -> "declare"
        | AssentKind -> "assent"
        | ReplayKind -> "replay"
        | RegisterKind -> "register"
        | ScoreKind -> "score"
        | ProposeKind -> "propose"
        | ResolveKind -> "resolve"
        | MandateKind -> "mandate"
        | CardKind -> "card"
        | AnswerKind -> "answer"
        | RegisterRoutineKind -> "registerRoutine"
        | RecordValidationKind -> "recordValidation"
        | ValidateRoutineKind -> "validateRoutine"
        | RetireRoutineKind -> "retireRoutine"
        | RescoreKind -> "rescore"

    let tryParse (s: string) : Result<OpKind, string> =
        match all |> List.tryFind (fun k -> encode k = s) with
        | Some k -> Ok k
        | None ->
            Error(
                "unknown op kind '"
                + s
                + "' (expected one of "
                + (all |> List.map encode |> String.concat " | ")
                + ")"
            )

[<RequireQualifiedAccess>]
module Op =

    /// An op's kind. An op under a mandate is the kind it wraps: provenance is not a move.
    let rec kind (op: ExplorationOp) : OpKind =
        match op with
        | Seed _ -> SeedKind
        | Fork _ -> ForkKind
        | ReturnTo _ -> ReturnKind
        | CherryPick _ -> CherryPickKind
        | Curate _ -> CurateKind
        | Annotate _ -> AnnotateKind
        | Declare _ -> DeclareKind
        | Assent _ -> AssentKind
        | Replay _ -> ReplayKind
        | Register _ -> RegisterKind
        | Score _ -> ScoreKind
        | Propose _ -> ProposeKind
        | Resolve _ -> ResolveKind
        | Mandate _ -> MandateKind
        | Card _ -> CardKind
        | Answer _ -> AnswerKind
        | RegisterRoutine _ -> RegisterRoutineKind
        | RecordValidation _ -> RecordValidationKind
        | ValidateRoutine _ -> ValidateRoutineKind
        | RetireRoutine _ -> RetireRoutineKind
        | Rescore _ -> RescoreKind
        | Under u -> kind u.Op

    let kindName (op: ExplorationOp) : string = kind op |> OpKind.encode

    /// The branches an op acts on — what a grant's scope must reach (D52). A fork acts on the
    /// branch it forks from, a cherry-pick on the branch it lands on, a proposal on the branch it
    /// proposes from; the run-level ops act on none.
    let rec actsOn (op: ExplorationOp) : StateId list =
        match op with
        | Seed _
        | Register _
        | Resolve _
        | Mandate _
        | Answer _
        | RegisterRoutine _
        | RecordValidation _
        | ValidateRoutine _
        | RetireRoutine _ -> []
        | Fork f -> [ f.From ]
        | ReturnTo r -> [ r.To ]
        | CherryPick c -> [ c.Onto ]
        | Curate c -> [ c.StateId ]
        | Annotate a -> [ a.StateId ]
        | Declare d -> [ d.StateId ]
        | Assent a -> [ a.StateId ]
        | Score s -> [ s.StateId ]
        | Rescore s -> [ s.StateId ]
        | Replay r -> r.Receipt.Requested
        | Propose p -> [ p.Proposal.From ]
        | Card c -> Option.toList c.Card.About
        | Under u -> actsOn u.Op

    /// The branch an op makes or acts on, as provenance names it: the state a fork or a
    /// cherry-pick mints, otherwise the branch it acts on.
    let rec subject (op: ExplorationOp) : StateId option =
        match op with
        | Seed s -> Some s.StateId
        | Fork f -> Some f.StateId
        | CherryPick c -> Some c.StateId
        | Under u -> subject u.Op
        | other -> actsOn other |> List.tryHead
