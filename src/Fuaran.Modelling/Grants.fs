// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open System
open System.Globalization
open Fuaran.Core

// ============================================================================
//  Runs, grants and the provenance chain (D52).
//
//  An op records its actor (on the history node, as every op always has) and,
//  when it was made under one, the run or grant it ran under; a run or grant
//  records the turn that opened it. So any op traces op → mandate → turn.
//
//  A grant is delegated authority within its terms: a scope, the acts it
//  carries, a fit budget and an expiry. The fold holds every op made under it
//  to those terms and stops it when it is used up, never extending it. Beneath
//  every grant sits a FIXED floor — approval, assent, publication and a change
//  of criteria are never delegable — which is not policy data, so no policy an
//  application declares can reach it.
//
//  The grant policy is the application's: which grant kinds exist, what each
//  may carry, whether it needs a confirmation card, its default and maximum fit
//  ceilings, and who may grant. This library enforces the declared policy and
//  ships none of its own beyond default deny.
// ============================================================================

/// Where a grant stands.
type GrantStatus =
    /// Usable within its terms.
    | GrantOpen
    /// Its fits are spent.
    | GrantSpent
    /// It ended at the decision card posed under it.
    | GrantEndedAtCard
    /// Its instant has passed, against the instant the caller supplied.
    | GrantLapsed

/// How far a grant has run.
type GrantProgress =
    { Mandate: MandateId
      FitsUsed: int
      FitsLeft: int
      OpsUnder: int
      Status: GrantStatus }

/// The provenance behind one op: the mandate it ran under and the turn that opened it.
type ProvenanceStep =
    { Attribution: Attribution
      Mandate: MandateRecord
      Turn: Turn }

/// One grant kind an application declares (D52).
type GrantKindDeclaration =
    {
        Id: string
        /// What a grant of this kind may carry. A kind that names a never-delegable act makes the
        /// whole policy unusable, and every grant under it is refused by name.
        Acts: GrantAct list
        /// Whether a grant of this kind needs a confirmation card answered before it is recorded.
        ConfirmationRequired: bool
        /// The fit ceiling a grant of this kind takes when its issuer states none.
        DefaultFits: int
        /// The most fits a grant of this kind may carry.
        MaxFits: int
    }

/// An application's grant policy: the kinds it declares and who may grant. Absent kinds and
/// absent grantors are not defaults: `GrantPolicy.none` grants nothing to anybody.
type GrantPolicy =
    { Kinds: GrantKindDeclaration list
      Grantors: string list }

/// Why a grant policy refused a grant, or refused itself.
type GrantRefusal =
    /// A declared grant kind names a never-delegable act. The floor is fixed, so the policy is
    /// refused rather than honoured.
    | FloorInPolicy of kind: string * act: FloorAct
    /// The grant itself carries a never-delegable act.
    | FloorInGrant of FloorAct
    | NotAGrantor of issuer: string * grantors: string list
    | UndeclaredKind of kind: string * declared: string list
    | ActOutsideKind of kind: string * act: GrantAct
    | OverCeiling of kind: string * asked: int * ceiling: int
    | InvalidBudget of kind: string * fits: int
    | InvalidExpiry of kind: string * expiry: string
    | ConfirmationMissing of kind: string

[<RequireQualifiedAccess>]
module GrantRefusal =

    let describe (r: GrantRefusal) : string =
        match r with
        | FloorInPolicy(kind, act) ->
            "the grant kind '"
            + kind
            + "' declares "
            + FloorAct.encode act
            + ", which is never delegable — no policy can override the floor"
        | FloorInGrant act -> FloorAct.encode act + " is never delegable — no grant may carry it"
        | NotAGrantor(issuer, grantors) ->
            "'"
            + issuer
            + "' may not grant (grantors: "
            + (if List.isEmpty grantors then
                   "none"
               else
                   String.concat ", " grantors)
            + ")"
        | UndeclaredKind(kind, declared) ->
            "no grant kind '"
            + kind
            + "' is declared (declared: "
            + (if List.isEmpty declared then
                   "none"
               else
                   String.concat ", " declared)
            + ")"
        | ActOutsideKind(kind, act) -> "the grant kind '" + kind + "' does not carry '" + GrantAct.encode act + "'"
        | OverCeiling(kind, asked, ceiling) ->
            "the grant asks "
            + string asked
            + " fit(s); kind '"
            + kind
            + "' allows at most "
            + string ceiling
        | InvalidBudget(kind, fits) -> "the grant for kind '" + kind + "' has negative fit budget " + string fits
        | InvalidExpiry(kind, expiry) ->
            "the grant for kind '"
            + kind
            + "' has non-UTC or malformed expiry instant '"
            + expiry
            + "'"
        | ConfirmationMissing kind -> "a grant of kind '" + kind + "' needs a confirmation card"

[<RequireQualifiedAccess>]
module Grants =

    /// The option id a confirmation card offers, and the answer that confirms its grant.
    let confirmOption = "confirm"

    /// Parse an ISO 8601 UTC timestamp with explicit UTC designator (`Z` or `+00:00`).
    let tryParseUtc (s: string) : DateTimeOffset option =
        if String.IsNullOrWhiteSpace s then
            None
        else
            let trimmed = s.Trim()
            let hasUtcDesignator = trimmed.EndsWith "Z" || trimmed.EndsWith "+00:00"

            if not hasUtcDesignator then
                None
            else
                match DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) with
                | true, dto when dto.Offset = TimeSpan.Zero -> Some dto
                | _ -> None

    /// Canonical SHA-256 digest of a grant's terms (excluding its confirmation card id), used to
    /// bind a confirmation card single-use to one grant's exact terms.
    let termsDigest (t: GrantTerms) : string =
        let scopeJ =
            match t.Scope with
            | WholeRecord -> Canonical.typed "wholeRecord" []
            | Within roots -> Canonical.typed "within" [ "roots", JArr(roots |> List.map JStr) ]

        let expiryJ =
            match t.Expiry with
            | WhenSpent -> Canonical.typed "whenSpent" []
            | AtInstant at -> Canonical.typed "atInstant" [ "at", JStr at ]
            | AtNextCard -> Canonical.typed "atNextCard" []

        let payload =
            JObj
                [ "kind", JStr t.Kind
                  "scope", scopeJ
                  "acts", JArr(t.Acts |> List.map (GrantAct.encode >> JStr))
                  "budget", JObj [ "fits", JInt t.Budget.Fits; "computeClass", JStr t.Budget.ComputeClass ]
                  "expiry", expiryJ ]

        let bytes =
            Canonical.write Rendering.CrossHost payload
            |> System.Text.Encoding.UTF8.GetBytes

        "sha256:"
        + (System.Security.Cryptography.SHA256.HashData bytes
           |> Array.map (fun b -> b.ToString "x2")
           |> String.concat "")

    /// The `TakeAction` payload a confirmation card's `confirm` option must carry to bind it to
    /// these grant terms.
    let confirmationAction (t: GrantTerms) : string = "confirm-grant:" + termsDigest t

    let tryMandate (id: MandateId) (e: Exploration) : MandateRecord option =
        e.Guidance.Mandates |> List.tryFind (fun m -> m.MandateId = id)

    /// The never-delegable act an op performs, if it performs one. A plain `Kill` is a person's
    /// verdict (D51) and settles a branch as a `Keep` does; the recorded prune kinds do not.
    let rec floorAct (op: ExplorationOp) : FloorAct option =
        match op with
        | Assent _ -> Some Assenting
        | Register _ -> Some ChangingCriteria
        | Declare _ -> Some Publishing
        | Resolve _
        | Answer _ -> Some Approving
        | Curate c ->
            match c.Record.Verdict with
            | Keep
            | Kill -> Some Approving
            | _ -> None
        | ValidateRoutine _ -> Some ValidatingRoutine
        | Under u -> floorAct u.Op
        | RegisterRoutine _
        | RecordValidation _
        | RetireRoutine _
        | Rescore _
        | Seed _
        | Fork _
        | ReturnTo _
        | CherryPick _
        | Annotate _
        | Replay _
        | Propose _
        | Score _
        | Mandate _
        | Card _ -> None

    /// The never-delegable acts a grant's terms ask for.
    let floorOf (t: GrantTerms) : FloorAct list =
        t.Acts
        |> List.choose (function
            | Delegate a -> Some a
            | _ -> None)
        |> List.distinct

    /// The grant act an op under a grant needs, or the breach of naming none where it must.
    /// Default-deny: every operation not explicitly delegable is refused under a grant.
    let private needs (t: GrantTerms) (u: UnderOp) : Result<GrantAct option, GrantBreach> =
        let move () =
            match u.Move with
            | Some m -> Ok(Some(MakeMove m))
            | None -> Error MoveUnnamed

        match u.Op with
        | Fork _
        | CherryPick _ -> move ()
        | Curate c ->
            match c.Record.Verdict with
            | RemedyReentry g -> Ok(Some(MakeMove g.Move))
            | v ->
                match PruneKind.ofVerdict v with
                | Some pk -> Ok(Some(Prune pk))
                | None -> Error(NotDelegable(Op.kindName u.Op))
        | Annotate _
        | Score _
        | Rescore _
        | Replay _ -> Ok(Some Fit)
        | Card _ when t.Expiry = AtNextCard && not (List.isEmpty t.Acts) -> Ok None
        | _ -> Error(NotDelegable(Op.kindName u.Op))

    /// Every op recorded under a mandate, in the order folded.
    let under (id: MandateId) (e: Exploration) : Attribution list =
        e.Guidance.Attributions |> List.filter (fun a -> a.Mandate = id)

    let private isFitMeteredKind (opKind: string) : bool =
        opKind = OpKind.encode AnnotateKind
        || opKind = OpKind.encode ReplayKind
        || opKind = OpKind.encode ScoreKind
        || opKind = OpKind.encode RescoreKind

    let private fitsUsed (id: MandateId) (e: Exploration) : int =
        under id e |> List.filter (fun a -> isFitMeteredKind a.OpKind) |> List.length

    /// A grant that ends at the next card has ended once a card was posed under it.
    let private endedAtCard (t: GrantTerms) (id: MandateId) (e: Exploration) : bool =
        t.Expiry = AtNextCard
        && under id e |> List.exists (fun a -> a.OpKind = OpKind.encode CardKind)

    /// Is the state inside the scope? `Within` reaches the named branches and every branch
    /// descended from them. A state the record does not hold is the inner fold's to refuse.
    let inScope (scope: GrantScope) (id: StateId) (e: Exploration) : bool =
        match scope with
        | WholeRecord -> true
        | Within roots ->
            let rec up (cur: StateId) (seen: Set<StateId>) =
                if List.contains cur roots then
                    true
                elif Set.contains cur seen then
                    false
                else
                    match Map.tryFind cur e.States with
                    | Some { Parent = Some p } -> up p (Set.add cur seen)
                    | _ -> false

            not (Map.containsKey id e.States) || up id Set.empty

    /// The fold's rule for a `Mandate` op: the record is seeded, the id is fresh, a grant carries
    /// no never-delegable act, its budget is non-negative, any instant expiry is valid UTC, and a
    /// grant that names a confirmation card follows its single-use, terms-bound answer.
    let record (m: MandateRecord) (e: Exploration) : Result<Exploration, Rejection> =
        let confirmed (t: GrantTerms) (card: CardId) =
            match e.Guidance.Cards |> List.tryFind (fun c -> c.CardId = card) with
            | None -> Error(UnknownCard card)
            | Some c ->
                let alreadyUsed =
                    e.Guidance.Mandates
                    |> List.exists (fun existing ->
                        match existing.Terms with
                        | Grant et -> et.Confirmation = Some card
                        | Run -> false)

                let expectedAction = confirmationAction t

                let optionBound =
                    c.Options
                    |> List.exists (fun o ->
                        o.OptionId = confirmOption
                        && match o.Choice with
                           | TakeAction action -> action = expectedAction
                           | _ -> false)

                if alreadyUsed then
                    Error(
                        MalformedGrant(
                            m.MandateId,
                            "confirmation card '" + card + "' was already used by another grant"
                        )
                    )
                elif not optionBound then
                    Error(
                        MalformedGrant(
                            m.MandateId,
                            "confirmation card '"
                            + card
                            + "' is not bound to this grant's terms digest ("
                            + termsDigest t
                            + ")"
                        )
                    )
                else
                    match e.Guidance.Answers |> List.tryFind (fun a -> a.CardId = card) with
                    | Some a when a.Chosen = confirmOption -> Ok()
                    | _ -> Error(Unconfirmed(m.MandateId, card))

        if Option.isNone e.Root then
            Error NotSeeded
        elif tryMandate m.MandateId e |> Option.isSome then
            Error(DuplicateMandate m.MandateId)
        else
            match m.Terms with
            | Run -> Ok()
            | Grant t ->
                match floorOf t with
                | act :: _ -> Error(NeverDelegable(act, m.MandateId))
                | [] when t.Budget.Fits < 0 ->
                    Error(MalformedGrant(m.MandateId, "fit budget cannot be negative: " + string t.Budget.Fits))
                | [] ->
                    let expiryOk =
                        match t.Expiry with
                        | AtInstant at when (tryParseUtc at).IsNone ->
                            Error(
                                MalformedGrant(
                                    m.MandateId,
                                    "expiry instant '" + at + "' is not a valid ISO 8601 UTC timestamp"
                                )
                            )
                        | _ -> Ok()

                    expiryOk
                    |> Result.bind (fun () ->
                        match t.Confirmation with
                        | Some card -> confirmed t card
                        | None -> Ok())
            |> Result.map (fun () ->
                { e with
                    Guidance =
                        { e.Guidance with
                            Mandates = e.Guidance.Mandates @ [ m ] } })

    /// The fold's admission of an op under a mandate, before the op itself folds. Under any
    /// mandate: never nested, never a floor act. Under a grant, also inside its scope, carrying
    /// the act the op needs, within its budget and not ended at a card.
    let admit (u: UnderOp) (e: Exploration) : Result<unit, Rejection> =
        let outside b = Error(OutsideGrant(u.Mandate, b))

        match u.Op, tryMandate u.Mandate e with
        | (Under _ | Mandate _), _ -> outside NestedMandate
        | _, None -> Error(UnknownMandate u.Mandate)
        | op, Some m ->
            match floorAct op, m.Terms with
            | Some act, _ -> Error(NeverDelegable(act, m.MandateId))
            | None, Run -> Ok()
            | None, Grant t ->
                let outOfScope = Op.actsOn op |> List.tryFind (fun id -> not (inScope t.Scope id e))

                if endedAtCard t m.MandateId e then
                    outside EndedAtCard
                else
                    match outOfScope, needs t u with
                    | Some id, _ -> outside (OutOfScope id)
                    | None, Error b -> outside b
                    | None, Ok(Some act) when not (List.contains act t.Acts) -> outside (NotGranted act)
                    | None, Ok _ ->
                        match op with
                        | Annotate _
                        | Replay _
                        | Score _
                        | Rescore _ when fitsUsed m.MandateId e >= t.Budget.Fits -> outside (BudgetSpent t.Budget.Fits)
                        | _ -> Ok()

    /// Record the attribution of an op that folded under a mandate.
    let attribute (u: UnderOp) (e: Exploration) : Exploration =
        let a: Attribution =
            { Mandate = u.Mandate
              OpKind = Op.kindName u.Op
              Subject = Op.subject u.Op
              Move = u.Move }

        { e with
            Guidance =
                { e.Guidance with
                    Attributions = e.Guidance.Attributions @ [ a ] } }

    /// How far a grant has run, read at `now` (ISO 8601 UTC) where an instant expiry needs one.
    /// `None` for an id the record does not hold, or one naming a run.
    let progress (now: string option) (id: MandateId) (e: Exploration) : GrantProgress option =
        match tryMandate id e with
        | Some { Terms = Grant t } ->
            let used = fitsUsed id e

            let isLapsedAt (at: string) (n: string) : bool =
                match tryParseUtc n, tryParseUtc at with
                | Some nDto, Some atDto -> nDto >= atDto
                | _ -> true

            let status =
                match t.Expiry, now with
                | _ when endedAtCard t id e -> GrantEndedAtCard
                | AtInstant at, Some n when isLapsedAt at n -> GrantLapsed
                | _ when used >= t.Budget.Fits && List.contains Fit t.Acts -> GrantSpent
                | _ -> GrantOpen

            Some
                { GrantProgress.Mandate = id
                  FitsUsed = used
                  FitsLeft = max 0 (t.Budget.Fits - used)
                  OpsUnder = under id e |> List.length
                  Status = status }
        | _ -> None

    /// The breach a host meets submitting under a grant at `now`: the fold has no clock, so an
    /// instant expiry is checked here. `Ok` for a run, and for a mandate the record does not hold
    /// (the fold refuses that one by name).
    let liveAt (now: string) (id: MandateId) (e: Exploration) : Result<unit, GrantBreach> =
        match tryMandate id e with
        | Some { Terms = Grant { Expiry = AtInstant at } } ->
            match tryParseUtc now, tryParseUtc at with
            | Some nowDto, Some atDto when nowDto < atDto -> Ok()
            | _ -> Error(GrantBreach.Lapsed at)
        | _ -> Ok()

[<RequireQualifiedAccess>]
module Provenance =

    let private step (e: Exploration) (a: Attribution) : ProvenanceStep option =
        Grants.tryMandate a.Mandate e
        |> Option.map (fun m ->
            { ProvenanceStep.Attribution = a
              Mandate = m
              Turn = m.Turn })

    /// The run or grant behind a branch, and the turn that opened it: the mandate the op that
    /// made the branch ran under. `None` for a branch made under no mandate.
    let behind (id: StateId) (e: Exploration) : ProvenanceStep option =
        let minting = [ ForkKind; CherryPickKind; SeedKind ] |> List.map OpKind.encode

        e.Guidance.Attributions
        |> List.tryFind (fun a -> a.Subject = Some id && List.contains a.OpKind minting)
        |> Option.bind (step e)

    /// Every op attributed to a mandate that made or acted on a branch, with the mandate and the
    /// turn behind each, in the order folded.
    let ofBranch (id: StateId) (e: Exploration) : ProvenanceStep list =
        e.Guidance.Attributions
        |> List.filter (fun a -> a.Subject = Some id)
        |> List.choose (step e)

[<RequireQualifiedAccess>]
module GrantPolicy =

    /// No kinds, no grantors: nothing beyond what the capability table already allows — answer,
    /// explain, show and propose — is ever delegated.
    let none: GrantPolicy = { Kinds = []; Grantors = [] }

    /// The floor breaches a policy declares, one per kind and act. Any one makes the policy
    /// unusable: a grant under it is refused by name, whatever it asks for.
    let floorBreaches (p: GrantPolicy) : GrantRefusal list =
        p.Kinds
        |> List.collect (fun k ->
            k.Acts
            |> List.choose (function
                | Delegate a -> Some(FloorInPolicy(k.Id, a))
                | _ -> None))
        |> List.distinct

    let tryKind (kind: string) (p: GrantPolicy) : GrantKindDeclaration option =
        p.Kinds |> List.tryFind (fun k -> k.Id = kind)

    /// The fit budget a grant of a kind takes when its issuer states none.
    let defaultBudget (kind: string) (computeClass: string) (p: GrantPolicy) : FitBudget option =
        tryKind kind p
        |> Option.map (fun k ->
            { Fits = k.DefaultFits
              ComputeClass = computeClass })

    /// The policy gate for a mandate. A run widens nothing and passes; a grant passes only when
    /// the policy itself respects the floor, the grant carries no floor act, the issuer may
    /// grant, the kind is declared and carries every act asked for, the fits are within the
    /// kind's ceiling, and a confirmation card is named where the kind requires one.
    let authorise (p: GrantPolicy) (issuer: string) (m: MandateRecord) : Result<unit, GrantRefusal> =
        match m.Terms with
        | Run -> Ok()
        | Grant t ->
            match floorBreaches p, Grants.floorOf t with
            | breach :: _, _ -> Error breach
            | [], act :: _ -> Error(FloorInGrant act)
            | [], [] ->
                if not (List.contains issuer p.Grantors) then
                    Error(NotAGrantor(issuer, p.Grantors))
                else
                    match tryKind t.Kind p with
                    | None -> Error(UndeclaredKind(t.Kind, p.Kinds |> List.map (fun k -> k.Id)))
                    | Some k ->
                        match t.Acts |> List.tryFind (fun a -> not (List.contains a k.Acts)) with
                        | Some act -> Error(ActOutsideKind(k.Id, act))
                        | None when t.Budget.Fits < 0 -> Error(InvalidBudget(k.Id, t.Budget.Fits))
                        | None when t.Budget.Fits > k.MaxFits -> Error(OverCeiling(k.Id, t.Budget.Fits, k.MaxFits))
                        | None ->
                            match t.Expiry with
                            | AtInstant at when (Grants.tryParseUtc at).IsNone -> Error(InvalidExpiry(k.Id, at))
                            | _ when k.ConfirmationRequired && Option.isNone t.Confirmation ->
                                Error(ConfirmationMissing k.Id)
                            | _ -> Ok()
