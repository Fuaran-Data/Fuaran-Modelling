// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.GuidanceTests

// The guided-modelling record (D52): the provenance chain op → mandate → turn, grants held to
// their terms, the fixed never-delegable floor, the application's grant policy, decision cards
// with their answers and batches, the agreement rate, the wire and replay.

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.Tests.Sample

let private turn: Turn =
    { TurnId = "turn-1"
      Cause = Instructed }

let private terms (acts: GrantAct list) : GrantTerms =
    { Kind = "explore"
      Scope = Within [ "s1" ]
      Acts = acts
      Budget = { Fits = 2; ComputeClass = "standard" }
      Expiry = WhenSpent
      Confirmation = None }

let private grantOf (id: MandateId) (t: GrantTerms) : MandateRecord =
    { MandateId = id
      Turn = turn
      Terms = Grant t
      IssuedBy = "practitioner"
      IssuedAt = "2026-01-02T00:00:00Z" }

let private runOf (id: MandateId) : MandateRecord =
    { MandateId = id
      Turn =
        { TurnId = "turn-2"
          Cause = ProposedByAgent "the residuals look seasonal" }
      Terms = Run
      IssuedBy = "practitioner"
      IssuedAt = "2026-01-02T00:00:00Z" }

let private acts = [ MakeMove "add-term"; Fit; Prune PruneSetAside ]

let private mandate (m: MandateRecord) = Mandate { Mandate = m }

let private under (m: MandateId) (move: string option) (op: ExplorationOp) =
    Under { Mandate = m; Move = move; Op = op }

let private annotate (id: StateId) (hash: string) =
    Annotate
        { StateId = id
          Snapshot = outcome hash }

/// A seeded record with one branch in the usual scope (`s1`) and one outside it (`x`).
let private baseOps = [ seedOp "s0"; forkOp "s1" "s0"; forkOp "x" "s0" ]

let private fold (ops: ExplorationOp list) = Reducer.applyAll ops Exploration.empty

let private refuses (ops: ExplorationOp list) (expected: Rejection) =
    match fold ops with
    | Error(_, r) -> Expect.equal r expected (Rejection.describe r)
    | Ok _ -> failtestf "expected %A" expected

let private option (id: string) (choice: CardChoice) : CardOption =
    { OptionId = id
      Choice = choice
      Scorecard = None
      Cost = None }

let private cardOf
    (id: CardId)
    (kind: string)
    (options: CardOption list)
    (recommendation: string option)
    : DecisionCard =
    { CardId = id
      Kind = kind
      Question = "Which way?"
      About = Some "s1"
      Options = options
      Recommendation = recommendation
      Reasoning = "the agent's reasoning"
      NotTried = []
      PosedBy = "explorer"
      PosedAt = "2026-01-02T00:00:00Z" }

let private keepOrPrune (id: CardId) =
    cardOf
        id
        "keep-or-prune"
        [ option "keep" (TakeBranch "s1")
          option "prune" (PruneBranch("s1", PruneSetAside)) ]
        (Some "keep")

let private answerOf (id: CardId) (chosen: string) : CardAnswer =
    { CardId = id
      Chosen = chosen
      Reason = "in my words"
      AnsweredBy = "practitioner"
      AnsweredAt = "2026-01-02T01:00:00Z"
      Batch = None }

let private card (c: DecisionCard) = Card { Card = c }
let private answer (a: CardAnswer) = Answer { Answer = a }

let private setAside (id: StateId) =
    Curate
        { StateId = id
          Record =
            curation
                (SetAside
                    { DominatedBy = "x"
                      Axes = [ "fit" ]
                      CriteriaHash = ""
                      DatasetVersion = "ds-1" })
                "dominated" }

let private budgetExhausted (id: StateId) =
    Curate
        { StateId = id
          Record =
            curation
                (BudgetExhausted
                    { Budget = "fits"
                      Limit = 2.0
                      Spent = 2.0 })
                "out of budget" }

/// Every op that performs a never-delegable act, with the act it performs.
let private floorOps: (FloorAct * ExplorationOp) list =
    [ Assenting,
      Assent
          { StateId = "s1"
            Record =
              { Party = "author"
                Verdict = Endorse
                Reason = "r"
                AssentedBy = "a"
                AssentedAt = "t" } }
      ChangingCriteria,
      Register
          { Registration =
              { Hash = Criteria.hash []
                Criteria = []
                Reason = ""
                RegisteredBy = "a"
                RegisteredAt = "t" } }
      Publishing,
      Declare
          { StateId = "s1"
            Declaration =
              { InvariantId = "line:main"
                Justification = "j"
                DeclaredBy = "a"
                DeclaredAt = "t" } }
      Approving,
      Resolve
          { ProposalId = "p1"
            Outcome = Accepted
            ResolvedBy = "a" }
      Approving, answer (answerOf "k1" "keep")
      Approving, curateOp "s1" Keep "kept"
      Approving, curateOp "s1" Kill "killed"
      ValidatingRoutine,
      ValidateRoutine
          { Routine =
              { Id = "r"
                Version = "1"
                DefinitionHash = "h" }
            VectorSetHash = "v"
            AcceptedBy = PersonActor "a"
            AcceptedAt = "t"
            Reason = "r" } ]

/// Every grant act that is not a floor act, as the most permissive kind declares them.
let private everyGrantable =
    [ MakeMove "add-term"
      MakeMove "drop-term"
      Fit
      Prune PruneByCriterion
      Prune PruneSetAside
      Prune PruneBudgetExhausted ]

/// The policy shapes the floor is tested against: none declared, grantors with no kinds, a
/// permissive kind, a kind requiring confirmation, and a kind that tries to declare each floor
/// act.
let private policyShapes: (string * GrantPolicy) list =
    let kind (id: string) (kindActs: GrantAct list) (confirm: bool) =
        { Id = id
          Acts = kindActs
          ConfirmationRequired = confirm
          DefaultFits = 5
          MaxFits = 100 }

    [ "none", GrantPolicy.none
      "grantors only",
      { Kinds = []
        Grantors = [ "practitioner" ] }
      "permissive",
      { Kinds = [ kind "explore" everyGrantable false ]
        Grantors = [ "practitioner" ] }
      "confirmation",
      { Kinds = [ kind "explore" everyGrantable true ]
        Grantors = [ "practitioner" ] } ]
    @ (FloorAct.all
       |> List.map (fun f ->
           "declares " + FloorAct.encode f,
           { Kinds = [ kind "explore" (everyGrantable @ [ Delegate f ]) false ]
             Grantors = [ "practitioner" ] }))

[<Tests>]
let provenanceTests =
    testList
        "Guidance / provenance"
        [ test "every op under a grant traces through its grant to the turn that opened it" {
              let e =
                  match
                      fold (
                          baseOps
                          @ [ mandate (grantOf "g1" (terms acts))
                              under "g1" (Some "add-term") (forkOp "s2" "s1")
                              under "g1" None (annotate "s2" "h-a") ]
                      )
                  with
                  | Ok e -> e
                  | Error(i, r) -> failtestf "op %d: %s" i (Rejection.describe r)

              match Provenance.behind "s2" e with
              | Some step ->
                  Expect.equal step.Mandate.MandateId "g1" "the branch traces to its grant"
                  Expect.equal step.Turn turn "and the grant to its turn"
                  Expect.equal step.Attribution.Move (Some "add-term") "naming the move it made"
              | None -> failtest "the branch has no provenance"

              let steps = Provenance.ofBranch "s2" e
              Expect.equal (steps |> List.map (fun s -> s.Attribution.OpKind)) [ "fork"; "annotate" ] "every op on it"
              Expect.isTrue (steps |> List.forall (fun s -> s.Turn = turn)) "each through the grant to the turn"
          }

          test "a branch made under no mandate has none, and a run records why without widening" {
              let e =
                  foldOrFail (baseOps @ [ mandate (runOf "r1"); under "r1" None (forkOp "s2" "x") ])

              Expect.isNone (Provenance.behind "s1" e) "made directly"

              match Provenance.behind "s2" e with
              | Some step ->
                  Expect.equal step.Mandate.Terms Run "a run"

                  Expect.equal
                      step.Turn.Cause
                      (ProposedByAgent "the residuals look seasonal")
                      "the agent's stated reason"
              | None -> failtest "the run's branch has no provenance"

              // A run widens nothing: under a run the capability table still answers.
              let s = sessionOrFail (baseOps @ [ mandate (runOf "r1") ])

              let proposeOnly =
                  { Policy.empty with
                      Objectives = [ Policy.objective "o" "propose" "explorer" Policy.proposeOnlyCapabilities ] }

              match
                  Session.submitUnder
                      hashFn
                      proposeOnly
                      "explorer"
                      explorer
                      "2026-01-02T00:00:00Z"
                      { Mandate = "r1"
                        Move = None
                        Op = forkOp "s2" "s1" }
                      s
              with
              | Error(UnderPolicyBlocked _) -> ()
              | other -> failtestf "a run widened the table: %A" other
          }

          test "the history chains every op under a grant through the grant's node" {
              let s =
                  match
                      Session.submitAll
                          hashFn
                          explorer
                          (baseOps
                           @ [ mandate (grantOf "g1" (terms acts))
                               under "g1" (Some "add-term") (forkOp "s2" "s1")
                               under "g1" (Some "add-term") (forkOp "s3" "s1") ])
                          Session.empty
                  with
                  | Ok s -> s
                  | Error(i, r) -> failtestf "op %d: %s" i (Rejection.describe r)

              let nodes = s.Dag.Nodes |> Map.toList |> List.map snd

              let nodeOf (p: ExplorationOp -> bool) = nodes |> List.find (fun n -> p n.Op)

              let grantNode =
                  nodeOf (function
                      | Mandate _ -> true
                      | _ -> false)

              let first =
                  nodeOf (function
                      | Under { Op = Fork { StateId = "s2" } } -> true
                      | _ -> false)

              let second =
                  nodeOf (function
                      | Under { Op = Fork { StateId = "s3" } } -> true
                      | _ -> false)

              Expect.contains first.Parents grantNode.Id "the first op under the grant descends from it"
              Expect.contains second.Parents first.Id "the next descends from the last op under the grant"
              Expect.equal second.Actor explorer "and the actor is on every node, as always"
          } ]

[<Tests>]
let grantTests =
    testList
        "Guidance / grants"
        [ test "an op outside the grant's scope is refused, and a descendant of the scope is inside it" {
              let g = mandate (grantOf "g1" (terms acts))

              refuses
                  (baseOps @ [ g; under "g1" (Some "add-term") (forkOp "y" "x") ])
                  (OutsideGrant("g1", OutOfScope "x"))

              let e =
                  foldOrFail (
                      baseOps
                      @ [ g
                          under "g1" (Some "add-term") (forkOp "s2" "s1")
                          under "g1" (Some "add-term") (forkOp "s3" "s2") ]
                  )

              Expect.isTrue (Map.containsKey "s3" e.States) "a grandchild of the scope is in it"
          }

          test "a move must name its kind, and the kind must be granted" {
              let g = mandate (grantOf "g1" (terms acts))
              refuses (baseOps @ [ g; under "g1" None (forkOp "s2" "s1") ]) (OutsideGrant("g1", MoveUnnamed))

              refuses
                  (baseOps @ [ g; under "g1" (Some "drop-term") (forkOp "s2" "s1") ])
                  (OutsideGrant("g1", NotGranted(MakeMove "drop-term")))
          }

          test "fits need the fit act, and stop when the budget is spent rather than extend" {
              refuses
                  (baseOps
                   @ [ mandate (grantOf "g1" (terms [ MakeMove "add-term" ]))
                       under "g1" None (annotate "s1" "h1") ])
                  (OutsideGrant("g1", NotGranted Fit))

              let spent =
                  baseOps
                  @ [ mandate (grantOf "g1" (terms acts))
                      under "g1" None (annotate "s1" "h1")
                      under "g1" None (annotate "s1" "h2") ]

              refuses (spent @ [ under "g1" None (annotate "s1" "h3") ]) (OutsideGrant("g1", BudgetSpent 2))

              match Grants.progress None "g1" (foldOrFail spent) with
              | Some p ->
                  Expect.equal (p.FitsUsed, p.FitsLeft, p.OpsUnder, p.Status) (2, 0, 2, GrantSpent) "spent, and says so"
              | None -> failtest "no progress for the grant"
          }

          test "a grant prunes only by the kinds it carries; a note is not delegable under a grant" {
              let g = mandate (grantOf "g1" (terms acts))

              let e = foldOrFail (baseOps @ [ g; under "g1" None (setAside "s1") ])

              Expect.equal (Grants.under "g1" e |> List.length) 1 "set-aside recorded under the grant"

              refuses
                  (baseOps @ [ g; under "g1" None (curateOp "s1" Note "n") ])
                  (OutsideGrant("g1", NotDelegable "curate"))

              refuses
                  (baseOps @ [ g; under "g1" None (budgetExhausted "s1") ])
                  (OutsideGrant("g1", NotGranted(Prune PruneBudgetExhausted)))
          }

          test "a grant that ends at the next card stops at the card posed under it" {
              let g = mandate (grantOf "g1" { terms acts with Expiry = AtNextCard })

              let ops = baseOps @ [ g; under "g1" None (card (keepOrPrune "k1")) ]
              let e = foldOrFail ops

              Expect.equal
                  (Grants.progress None "g1" e |> Option.map (fun p -> p.Status))
                  (Some GrantEndedAtCard)
                  "ended"

              refuses (ops @ [ under "g1" (Some "add-term") (forkOp "s2" "s1") ]) (OutsideGrant("g1", EndedAtCard))
              // A card posed under nothing ends nothing.
              let other = foldOrFail (baseOps @ [ g; card (keepOrPrune "k1") ])
              Expect.equal (Grants.progress None "g1" other |> Option.map (fun p -> p.Status)) (Some GrantOpen) "open"
          }

          test "a grant past its instant is refused where the op is submitted" {
              let g =
                  grantOf
                      "g1"
                      { terms acts with
                          Expiry = AtInstant "2026-01-03T00:00:00Z" }

              let s = sessionOrFail (baseOps @ [ mandate g ])

              let op: UnderOp =
                  { Mandate = "g1"
                    Move = Some "add-term"
                    Op = forkOp "s2" "s1" }

              match Session.submitUnder hashFn Policy.empty "explorer" explorer "2026-01-02T12:00:00Z" op s with
              | Ok _ -> ()
              | Error f -> failtestf "refused before its instant: %A" f

              match Session.submitUnder hashFn Policy.empty "explorer" explorer "2026-01-03T00:00:00Z" op s with
              | Error(UnderLapsed("g1", GrantBreach.Lapsed "2026-01-03T00:00:00Z")) -> ()
              | other -> failtestf "not lapsed: %A" other

              Expect.equal
                  (Grants.progress (Some "2026-01-04T00:00:00Z") "g1" s.Record
                   |> Option.map (fun p -> p.Status))
                  (Some GrantLapsed)
                  "and progress says so"
          }

          test "mandates are permanent, named, and never nested" {
              let g = mandate (grantOf "g1" (terms acts))
              refuses [ g ] NotSeeded
              refuses (baseOps @ [ g; g ]) (DuplicateMandate "g1")
              refuses (baseOps @ [ under "nope" None (forkOp "s2" "s1") ]) (UnknownMandate "nope")

              refuses
                  (baseOps
                   @ [ g; under "g1" None (under "g1" (Some "add-term") (forkOp "s2" "s1")) ])
                  (OutsideGrant("g1", NestedMandate))

              refuses (baseOps @ [ g; under "g1" None (mandate (runOf "r1")) ]) (OutsideGrant("g1", NestedMandate))
          } ]

[<Tests>]
let floorTests =
    testList
        "Guidance / the floor"
        [ test "every never-delegable act is refused by name under a grant and under a run" {
              let everything =
                  mandate (
                      grantOf
                          "g1"
                          { terms everyGrantable with
                              Scope = WholeRecord }
                  )

              let setup = baseOps @ [ everything; mandate (runOf "r1"); card (keepOrPrune "k1") ]

              for act, op in floorOps do
                  for m in [ "g1"; "r1" ] do
                      refuses (setup @ [ under m None op ]) (NeverDelegable(act, m))
          }

          test "a grant carrying a floor act is refused by the fold, whatever any policy says" {
              for f in FloorAct.all do
                  refuses (baseOps @ [ mandate (grantOf "g1" (terms [ Fit; Delegate f ])) ]) (NeverDelegable(f, "g1"))
          }

          test "under every declared policy shape, a grant that delegates a floor act is refused by name" {
              for name, policy in policyShapes do
                  for f in FloorAct.all do
                      let g = grantOf "g1" (terms [ Fit; Delegate f ])

                      match GrantPolicy.authorise policy "practitioner" g with
                      | Error(FloorInGrant act) -> Expect.equal act f name
                      | Error(FloorInPolicy(_, _)) -> ()
                      | other -> failtestf "%s let %s through: %A" name (FloorAct.encode f) other

                      let s = sessionOrFail baseOps

                      match Session.submitMandate hashFn policy "practitioner" curator g s with
                      | Error(MandatePolicyRefused _) -> ()
                      | other -> failtestf "%s recorded a floor grant: %A" name other

                      // And with the policy gate stepped around, the fold refuses it anyway.
                      match Session.submit hashFn curator (mandate g) s with
                      | Error(NeverDelegable(act, "g1")) -> Expect.equal act f name
                      | other -> failtestf "the fold took a floor grant: %A" other
          }

          test "a policy that declares a floor act is refused for every grant, harmless or not" {
              for name, policy in policyShapes |> List.filter (fun (n, _) -> n.StartsWith "declares") do
                  match GrantPolicy.authorise policy "practitioner" (grantOf "g1" (terms [ Fit ])) with
                  | Error(FloorInPolicy("explore", _)) -> ()
                  | other -> failtestf "%s: %A" name other

                  Expect.isNonEmpty (GrantPolicy.floorBreaches policy) name
          } ]

[<Tests>]
let policySeamTests =
    testList
        "Guidance / the grant policy"
        [ test "with no declared policy nothing is granted, and a run still passes" {
              let g = grantOf "g1" (terms [ Fit ])

              Expect.equal
                  (GrantPolicy.authorise GrantPolicy.none "practitioner" g)
                  (Error(NotAGrantor("practitioner", [])))
                  "default deny"

              Expect.equal
                  (GrantPolicy.authorise GrantPolicy.none "practitioner" (runOf "r1"))
                  (Ok())
                  "a run widens nothing"
          }

          test "the declared policy is enforced: grantors, kinds, acts, ceilings and confirmation" {
              let policy =
                  { Kinds =
                      [ { Id = "explore"
                          Acts = [ MakeMove "add-term"; Fit ]
                          ConfirmationRequired = false
                          DefaultFits = 4
                          MaxFits = 10 }
                        { Id = "sweep"
                          Acts = [ Fit ]
                          ConfirmationRequired = true
                          DefaultFits = 20
                          MaxFits = 50 } ]
                    Grantors = [ "practitioner" ] }

              let ask t =
                  GrantPolicy.authorise policy "practitioner" (grantOf "g1" t)

              Expect.equal (ask (terms [ Fit ])) (Ok()) "within the policy"

              Expect.equal
                  (GrantPolicy.authorise policy "someone-else" (grantOf "g1" (terms [ Fit ])))
                  (Error(NotAGrantor("someone-else", [ "practitioner" ])))
                  "who may grant"

              Expect.equal
                  (ask { terms [ Fit ] with Kind = "anything" })
                  (Error(UndeclaredKind("anything", [ "explore"; "sweep" ])))
                  "which kinds exist"

              Expect.equal
                  (ask (terms [ Prune PruneSetAside ]))
                  (Error(ActOutsideKind("explore", Prune PruneSetAside)))
                  "acts"

              Expect.equal
                  (ask
                      { terms [ Fit ] with
                          Budget = { Fits = 11; ComputeClass = "standard" } })
                  (Error(OverCeiling("explore", 11, 10)))
                  "the ceiling"

              Expect.equal
                  (ask { terms [ Fit ] with Kind = "sweep" })
                  (Error(ConfirmationMissing "sweep"))
                  "confirmation"

              Expect.equal
                  (GrantPolicy.defaultBudget "sweep" "standard" policy)
                  (Some { Fits = 20; ComputeClass = "standard" })
                  "the default ceiling"

              let s = sessionOrFail baseOps

              match Session.submitMandate hashFn policy "practitioner" curator (grantOf "g1" (terms [ Fit ])) s with
              | Ok(_, s') -> Expect.isSome (Grants.tryMandate "g1" s'.Record) "recorded"
              | Error f -> failtestf "refused: %A" f
          }

          test "a grant naming a confirmation card follows its terms-bound answer" {
              let gTerms =
                  { terms acts with
                      Confirmation = Some "k0" }

              let g = mandate (grantOf "g1" gTerms)

              let confirmCard =
                  cardOf
                      "k0"
                      "confirm-grant"
                      [ option Grants.confirmOption (TakeAction(Grants.confirmationAction gTerms))
                        option "decline" (TakeAction "do not") ]
                      None

              refuses (baseOps @ [ g ]) (UnknownCard "k0")
              refuses (baseOps @ [ card confirmCard; g ]) (Unconfirmed("g1", "k0"))
              refuses (baseOps @ [ card confirmCard; answer (answerOf "k0" "decline"); g ]) (Unconfirmed("g1", "k0"))

              let ops =
                  baseOps @ [ card confirmCard; answer (answerOf "k0" Grants.confirmOption); g ]

              let s = sessionOrFail ops
              Expect.isSome (Grants.tryMandate "g1" s.Record) "confirmed, then recorded"

              let nodes = s.Dag.Nodes |> Map.toList |> List.map snd

              let answerNode =
                  nodes
                  |> List.find (fun n ->
                      match n.Op with
                      | Answer _ -> true
                      | _ -> false)

              let grantNode =
                  nodes
                  |> List.find (fun n ->
                      match n.Op with
                      | Mandate _ -> true
                      | _ -> false)

              Expect.contains grantNode.Parents answerNode.Id "the grant descends from the answer that allowed it"
          } ]

[<Tests>]
let cardTests =
    testList
        "Guidance / decision cards"
        [ test "a malformed card is refused by name" {
              let k = keepOrPrune "k1"

              for bad, why in
                  [ { k with Question = " " }, "it asks no question"
                    { k with Options = [] }, "it offers no option"
                    { k with
                        Options = k.Options @ [ option "keep" (TakeAction "again") ] },
                    "an option id is repeated"
                    { k with
                        Recommendation = Some "nothing" },
                    "the recommendation 'nothing' names no option" ] do
                  refuses (baseOps @ [ card bad ]) (MalformedCard("k1", why))

              refuses (baseOps @ [ card k; card k ]) (DuplicateCard "k1")
          }

          test "an answer is to a posed card, once, with an option it offers and a reason" {
              let posed = baseOps @ [ card (keepOrPrune "k1") ]
              refuses (baseOps @ [ answer (answerOf "k1" "keep") ]) (UnknownCard "k1")
              refuses (posed @ [ answer (answerOf "k1" "other") ]) (UnknownOption("k1", "other"))

              refuses
                  (posed
                   @ [ answer
                           { answerOf "k1" "keep" with
                               Reason = "" } ])
                  (UnreasonedAnswer "k1")

              refuses
                  (posed @ [ answer (answerOf "k1" "keep"); answer (answerOf "k1" "prune") ])
                  (CardAlreadyAnswered "k1")

              let e = foldOrFail posed
              Expect.equal (Decisions.pending e |> List.map (fun c -> c.CardId)) [ "k1" ] "pending until answered"
          }

          test "no decision by default: an unanswered card blocks nothing its options name" {
              let e =
                  foldOrFail (
                      baseOps
                      @ [ card (keepOrPrune "k1")
                          forkOp "s2" "s1"
                          curateOp "s1" Note "still working" ]
                  )

              Expect.isTrue (Map.containsKey "s2" e.States) "the branch it asks about stays open"
          }

          test "the answer becomes the curation reason, in the practitioner's words" {
              let k = keepOrPrune "k1"
              let a = answerOf "k1" "keep"

              match Decisions.curation k a Keep with
              | Ok op ->
                  Expect.equal op.StateId "s1" "the chosen branch"
                  Expect.equal op.Record.Reason "in my words" "the practitioner's words"
                  Expect.equal op.Record.CuratedBy "practitioner" "the practitioner's act"
              | Error m -> failtest m

              let prune = answerOf "k1" "prune"
              Expect.isError (Decisions.curation k prune Kill) "a prune option takes only its prune kind"

              match
                  Decisions.curation
                      k
                      prune
                      (SetAside
                          { DominatedBy = "x"
                            Axes = []
                            CriteriaHash = ""
                            DatasetVersion = "ds-1" })
              with
              | Ok op -> Expect.equal op.StateId "s1" "the pruned branch"
              | Error m -> failtest m

              let action =
                  cardOf "k2" "next-step" [ option "a" (TakeAction "widen the search") ] None

              Expect.isError (Decisions.curation action (answerOf "k2" "a") Keep) "an action leads to no curation"
          } ]

[<Tests>]
let agreementTests =
    let forest: Forest =
        { Forest.empty "f1" "a forest" with
            Siblings =
                [ for s in [ "a"; "b"; "c" ] ->
                      { Sibling = s
                        Label = s
                        ExplorationRef = "ref:" + s } ] }

    let posed (k: DecisionCard) = foldOrFail (baseOps @ [ card k ])

    testList
        "Guidance / batching and the agreement rate"
        [ test "a batch answer is recorded against every sibling it covers, and exceptions stay individual" {
              let onlyKeep =
                  { keepOrPrune "k1" with
                      Options = [ option "keep" (TakeBranch "s1") ] }

              let records =
                  Map.ofList
                      [ "a", posed (keepOrPrune "k1")
                        "b", posed (keepOrPrune "k1")
                        "c", posed onlyKeep ]

              let groups = Forest.cardGroups forest records

              Expect.equal
                  groups
                  [ { Kind = "keep-or-prune"
                      Members = [ "a", "k1"; "b", "k1"; "c", "k1" ] } ]
                  "one kind across the forest"

              let batch =
                  Forest.batchAnswer
                      groups.Head
                      "batch-1"
                      "prune"
                      "they all trail the alternative"
                      "practitioner"
                      "2026-01-03T00:00:00Z"
                      [ "b", "k1" ]
                      records

              Expect.equal (batch.Answers |> List.map fst) [ "a" ] "the covered sibling"

              Expect.equal
                  batch.Exceptions
                  [ "b", "k1", "excepted"; "c", "k1", "the card offers no option 'prune'" ]
                  "each exception listed"

              let answered =
                  batch.Answers
                  |> List.fold
                      (fun acc (s, op) ->
                          match Reducer.apply op (Map.find s acc) with
                          | Ok e -> Map.add s e acc
                          | Error r -> failtest (Rejection.describe r))
                      records

              match Decisions.tryAnswer "k1" (Map.find "a" answered) with
              | Some a -> Expect.equal a.Batch (Some "batch-1") "the answer names its batch"
              | None -> failtest "the covered sibling recorded no answer"

              Expect.equal
                  (Forest.agreement forest answered)
                  [ { Kind = "keep-or-prune"
                      Accepted = 0
                      Overridden = 1
                      Unrecommended = 0
                      Batched = 1 } ]
                  "the override is counted once, for the sibling it covered"
          }

          test "the agreement rate is per kind, counts a batch per sibling, and leaves out the unrecommended" {
              let records =
                  Map.ofList
                      [ "a", posed (keepOrPrune "k1")
                        "b", posed (keepOrPrune "k1")
                        "c", posed (keepOrPrune "k1") ]

              let group = (Forest.cardGroups forest records).Head

              let batch =
                  Forest.batchAnswer group "batch-2" "keep" "agreed" "practitioner" "t" [ "c", "k1" ] records

              let apply (e: Exploration) (ops: ExplorationOp list) =
                  match Reducer.applyAll ops e with
                  | Ok e -> e
                  | Error(_, r) -> failtest (Rejection.describe r)

              let answered =
                  batch.Answers
                  |> List.fold (fun acc (s, op) -> Map.add s (apply (Map.find s acc) [ op ]) acc) records
                  |> Map.add "c" (apply (Map.find "c" records) [ answer (answerOf "k1" "prune") ])
                  |> Map.add
                      "a"
                      (apply
                          (Map.find "a" records)
                          [ answer
                                { answerOf "k1" "keep" with
                                    Batch = Some "batch-2" }
                            card (cardOf "k9" "next-step" [ option "x" (TakeAction "widen") ] None)
                            answer (answerOf "k9" "x") ])

              let rows = Forest.agreement forest answered

              Expect.equal
                  rows
                  [ { Kind = "keep-or-prune"
                      Accepted = 2
                      Overridden = 1
                      Unrecommended = 0
                      Batched = 2 }
                    { Kind = "next-step"
                      Accepted = 0
                      Overridden = 0
                      Unrecommended = 1
                      Batched = 0 } ]
                  "per kind"

              Expect.equal (rows |> List.map AgreementRow.rate) [ Some(2.0 / 3.0); None ] "the rate, where there is one"
          }

          test "a grant over a forest is the same grant recorded once per sibling" {
              let ops = Forest.grantEach forest (grantOf "g1" (terms acts))
              Expect.equal (ops |> List.map fst) [ "a"; "b"; "c" ] "one per sibling"
              Expect.equal (ops |> List.map snd |> List.distinct |> List.length) 1 "the same grant in each"
          } ]

[<Tests>]
let wireTests =
    let roundTrip (op: ExplorationOp) =
        match Wire.parseOp (Wire.renderOp op) with
        | Ok back -> Expect.equal back op (Wire.renderOp op)
        | Error m -> failtestf "%s: %s" (Wire.renderOp op) m

    testList
        "Guidance / wire and replay"
        [ test "an op made under nothing keeps its bytes, and the history keeps its node ids (byte pins)" {
              // Pinned from the release before the guided record existed: the op bytes, the
              // folded record's bytes and the history's node ids, a cherry-pick's merge included.
              Expect.equal
                  (Wire.renderOp (forkOp "s1" "s0"))
                  "{\"$type\":\"fork\",\"from\":\"s0\",\"label\":\"branch s1\",\"payload\":{\"body\":\"{\\\"v\\\":\\\"s1\\\"}\",\"dialect\":\"reference\",\"format\":\"json\",\"specHash\":\"h-s1\"},\"stateId\":\"s1\"}"
                  "a fork's bytes"

              let ops = [ seedOp "s0"; forkOp "s1" "s0"; curateOp "s1" Kill "r" ]

              Expect.equal
                  (Wire.renderExploration (foldOrFail ops))
                  "{\"head\":\"s1\",\"proposals\":[],\"resolutions\":[],\"root\":\"s0\",\"states\":[{\"curations\":[],\"id\":\"s0\",\"label\":\"root\",\"origin\":{\"$type\":\"seeded\"},\"outcomes\":[],\"payload\":{\"body\":\"{\\\"v\\\":0}\",\"dialect\":\"reference\",\"format\":\"json\",\"specHash\":\"h-s0\"}},{\"curations\":[{\"curatedAt\":\"2026-01-01T00:00:00Z\",\"curatedBy\":\"curator\",\"reason\":\"r\",\"verdict\":\"kill\"}],\"id\":\"s1\",\"label\":\"branch s1\",\"origin\":{\"$type\":\"forked\",\"from\":\"s0\"},\"outcomes\":[],\"parent\":\"s0\",\"payload\":{\"body\":\"{\\\"v\\\":\\\"s1\\\"}\",\"dialect\":\"reference\",\"format\":\"json\",\"specHash\":\"h-s1\"}}]}"
                  "a record nobody guided"

              Expect.equal (sessionOrFail ops).Cursor "a52e9751" "a line's node id"

              let picked =
                  sessionOrFail
                      [ seedOp "s0"
                        forkOp "s1" "s0"
                        forkOp "s2" "s0"
                        CherryPick
                            { StateId = "s3"
                              Source = "s2"
                              Onto = "s1"
                              Label = "pick"
                              Payload = payload "{\"v\":\"s2\"}" "h-s2" }
                        ReturnTo { To = "s0" } ]

              Expect.equal (Session.heads picked |> List.sort) [ "89c84edc"; "f2f1fd4d" ] "a merge's node id"
          }

          test "provenance is one under key on the op's own object" {
              let plain = forkOp "s2" "s1"
              let attributed = under "g1" (Some "add-term") plain
              let bytes = Wire.renderOp attributed

              Expect.equal
                  bytes
                  ((Wire.renderOp plain).TrimEnd('}')
                   + ",\"under\":{\"mandate\":\"g1\",\"move\":\"add-term\"}}")
                  "the wrapped op's bytes, plus one key"

              roundTrip attributed
              roundTrip (under "r1" None (annotate "s1" "h1"))
          }

          test "mandates, cards and answers round-trip in every shape" {
              for t in
                  [ terms acts
                    { terms acts with
                        Scope = WholeRecord
                        Expiry = AtInstant "2026-01-03T00:00:00Z"
                        Confirmation = Some "k0" }
                    { terms (everyGrantable @ [ Delegate Approving ]) with
                        Expiry = AtNextCard } ] do
                  roundTrip (mandate (grantOf "g1" t))

              roundTrip (mandate (runOf "r1"))

              roundTrip (
                  card
                      { keepOrPrune "k1" with
                          About = None
                          NotTried = [ "a third way" ]
                          Options =
                              [ { option "keep" (TakeBranch "s1") with
                                    Scorecard = Some(compositeKey "h-s1")
                                    Cost = Some "two fits" }
                                option "act" (TakeAction "widen") ] }
              )

              roundTrip (
                  answer
                      { answerOf "k1" "keep" with
                          Batch = Some "b1" }
              )
          }

          test "every new refusal and grant breach round-trips" {
              for r in
                  [ UnknownMandate "g"
                    DuplicateMandate "g"
                    NeverDelegable(Publishing, "g")
                    Unconfirmed("g", "k")
                    MalformedGrant("g", "bad terms")
                    UnknownCard "k"
                    DuplicateCard "k"
                    MalformedCard("k", "why")
                    CardAlreadyAnswered "k"
                    UnknownOption("k", "o")
                    UnreasonedAnswer "k" ]
                  @ ([ OutOfScope "s"
                       MoveUnnamed
                       NotGranted(Prune PruneByCriterion)
                       BudgetSpent 3
                       EndedAtCard
                       GrantBreach.Lapsed "t"
                       NestedMandate
                       NotDelegable "retireRoutine" ]
                     |> List.map (fun b -> OutsideGrant("g", b))) do
                  match
                      Json.parse (Canonical.write Rendering.CrossHost (Wire.encodeRejection r))
                      |> Result.bind Wire.decodeRejection
                  with
                  | Ok back -> Expect.equal back r (Rejection.describe r)
                  | Error m -> failtest m
          }

          test "a guided record round-trips whole, and replays to the same record on every load" {
              let gTerms =
                  { terms acts with
                      Confirmation = Some "k0" }

              let ops =
                  baseOps
                  @ [ card (
                          cardOf
                              "k0"
                              "confirm-grant"
                              [ option Grants.confirmOption (TakeAction(Grants.confirmationAction gTerms)) ]
                              None
                      )
                      answer (answerOf "k0" Grants.confirmOption)
                      mandate (grantOf "g1" gTerms)
                      under "g1" (Some "add-term") (forkOp "s2" "s1")
                      under "g1" None (annotate "s2" "h-a")
                      forkOp "x2" "x"
                      card (keepOrPrune "k1")
                      under "g1" None (annotate "s1" "h-b")
                      answer (answerOf "k1" "prune") ]

              let live =
                  match Session.submitAll hashFn explorer ops Session.empty with
                  | Ok s -> s
                  | Error(i, r) -> failtestf "op %d: %s" i (Rejection.describe r)

              match Wire.parseExploration (Wire.renderExploration live.Record) with
              | Ok back -> Expect.equal back live.Record "the record round-trips"
              | Error m -> failtest m

              let load () =
                  match Session.ofJsonl hashFn (Session.toJsonl live) with
                  | Ok s -> s
                  | Error m -> failtest m

              let first, second = load (), load ()
              Expect.equal first.Record second.Record "two loads, one record"

              for id in [ "s1"; "s2"; "x2" ] do
                  Expect.equal (Session.replayState id first) (Session.replayState id live) ("the line of " + id)

              Expect.equal
                  (Grants.progress None "g1" first.Record)
                  (Grants.progress None "g1" live.Record)
                  "the grant's progress replays"

              Expect.equal
                  (Decisions.agreement [ first.Record ])
                  (Decisions.agreement [ live.Record ])
                  "and so does the agreement rate"

              Expect.equal
                  (Provenance.ofBranch "s2" first.Record |> List.map (fun p -> p.Attribution))
                  (Provenance.ofBranch "s2" live.Record |> List.map (fun p -> p.Attribution))
                  "and the provenance"
          } ]

[<Tests>]
let hardeningTests =
    testList
        "Guidance / Phase 69 grant hardening"
        [ test "empty-acts zero-fit grant refuses non-delegable ops via Session.submitUnder" {
              let routineRef: RoutineRef =
                  { Id = "decomp"
                    Version = "1.0"
                    DefinitionHash = "sha256:" + String.replicate 64 "1" }

              let reg: RoutineRegistration =
                  { Routine = routineRef
                    Dialects = [ "test" ]
                    Outputs = [ { Quantity = "lift"; Unit = None } ]
                    Derivation = None
                    Reason = "initial"
                    RegisteredBy = "curator"
                    RegisteredAt = "2026-01-01T00:00:00Z" }

              let emptyGrant =
                  grantOf
                      "g-empty"
                      { Kind = "empty"
                        Scope = WholeRecord
                        Acts = []
                        Budget = { Fits = 0; ComputeClass = "standard" }
                        Expiry = WhenSpent
                        Confirmation = None }

              let s =
                  sessionOrFail (baseOps @ [ RegisterRoutine { Registration = reg }; mandate emptyGrant ])

              let forbiddenOps: (string * ExplorationOp) list =
                  [ "RetireRoutine",
                    RetireRoutine
                        { Routine = routineRef
                          RetiredBy = "explorer"
                          RetiredAt = "2026-01-02T00:00:00Z"
                          Reason = "unauthorized" }
                    "RegisterRoutine",
                    RegisterRoutine
                        { Registration =
                            { reg with
                                Routine = { routineRef with Version = "2.0" } } }
                    "RecordValidation",
                    RecordValidation
                        { Run =
                            { Routine = routineRef
                              VectorSetHash = "sha256:vs1"
                              Results =
                                [ { Vector = "v1"
                                    Passed = true
                                    Detail = "ok" } ]
                              RunBy = "explorer"
                              RunAt = "2026-01-02T00:00:00Z" } }
                    "Propose",
                    Propose
                        { Proposal =
                            { ProposalId = "p1"
                              From = "s1"
                              ProposedId = "s2"
                              Label = "proposed"
                              Payload = payload "{}" "h2"
                              Rationale = "try"
                              ProposedBy = "explorer" } }
                    "Card", card (keepOrPrune "k1")
                    "ReturnTo", ReturnTo { To = "s1" }
                    "Curate Note", curateOp "s1" Note "sneaky note" ]

              for label, op in forbiddenOps do
                  let u: UnderOp =
                      { Mandate = "g-empty"
                        Move = None
                        Op = op }

                  match Session.submitUnder hashFn Policy.empty "explorer" explorer "2026-01-02T00:00:00Z" u s with
                  | Error(UnderFoldRejected(OutsideGrant("g-empty", _))) -> ()
                  | other -> failtestf "%s was not refused under empty-acts grant: %A" label other
          }

          test "confirmation card cannot be reused across two grants and must bind to terms digest" {
              let gTerms =
                  { terms acts with
                      Confirmation = Some "k-reuse" }

              let confirmCard =
                  cardOf
                      "k-reuse"
                      "confirm-grant"
                      [ option Grants.confirmOption (TakeAction(Grants.confirmationAction gTerms))
                        option "decline" (TakeAction "do not") ]
                      None

              let g1 = grantOf "g1" gTerms
              let g2 = grantOf "g2" gTerms

              let s =
                  sessionOrFail (
                      baseOps
                      @ [ card confirmCard
                          answer (answerOf "k-reuse" Grants.confirmOption)
                          mandate g1 ]
                  )

              match Session.submit hashFn curator (mandate g2) s with
              | Error(MalformedGrant("g2", msg)) -> Expect.stringContains msg "already used" "single-use card refused"
              | other -> failtestf "expected MalformedGrant for reused confirmation card, got %A" other

              // A card bound to different terms (e.g. different budget) is refused for another grant.
              let otherTerms =
                  { gTerms with
                      Budget = { Fits = 99; ComputeClass = "standard" }
                      Confirmation = Some "k-other" }

              let wrongCard =
                  cardOf
                      "k-other"
                      "confirm-grant"
                      [ option Grants.confirmOption (TakeAction(Grants.confirmationAction gTerms)) ]
                      None

              let s2 =
                  sessionOrFail (baseOps @ [ card wrongCard; answer (answerOf "k-other" Grants.confirmOption) ])

              match Session.submit hashFn curator (mandate (grantOf "g-mismatch" otherTerms)) s2 with
              | Error(MalformedGrant("g-mismatch", msg)) ->
                  Expect.stringContains msg "terms digest" "terms digest mismatch refused"
              | other -> failtestf "expected MalformedGrant for terms mismatch, got %A" other
          }

          test "Replay, Score, and Rescore are metered against Budget.Fits and negative Budget.Fits is refused" {
              let negGrant =
                  grantOf
                      "g-neg"
                      { terms [ Fit ] with
                          Budget = { Fits = -1; ComputeClass = "standard" } }

              match Session.submit hashFn curator (mandate negGrant) (sessionOrFail baseOps) with
              | Error _ -> ()
              | Ok _ -> failtest "negative Budget.Fits was accepted"

              let oneFitGrant =
                  grantOf
                      "g-one"
                      { terms [ Fit ] with
                          Scope = WholeRecord
                          Budget = { Fits = 1; ComputeClass = "standard" } }

              let key = (outcome "h1").Key

              let scoreOp =
                  Score
                      { StateId = "s1"
                        Record =
                          { Key = key
                            Snapshot = { Quantities = [] }
                            Scorecard = None
                            RecordedAt = "2026-01-02T00:00:00Z"
                            Rescored = None } }

              let rescoreOp =
                  Rescore
                      { StateId = "s1"
                        Record =
                          { Key = key
                            Snapshot = { Quantities = [] }
                            Scorecard = None
                            RecordedAt = "2026-01-02T00:00:00Z"
                            Rescored = Some "rescore" } }

              let replayOp =
                  Replay
                      { Receipt =
                          { ReplayId = "rp1"
                            DatasetVersion = "v2"
                            Requested = [ "s1" ]
                            Landed = [ "s1", key ]
                            Refused = []
                            ReplayedBy = "explorer"
                            ReplayedAt = "2026-01-02T00:00:00Z" } }

              // 1 annotate spends the 1-fit budget; Score/Rescore/Replay must then be refused as BudgetSpent.
              let spent =
                  sessionOrFail (baseOps @ [ mandate oneFitGrant; under "g-one" None (annotate "s1" "h1") ])

              for label, op in [ "Score", scoreOp; "Rescore", rescoreOp; "Replay", replayOp ] do
                  let u: UnderOp =
                      { Mandate = "g-one"
                        Move = None
                        Op = op }

                  match Session.submitUnder hashFn Policy.empty "explorer" explorer "2026-01-02T00:00:00Z" u spent with
                  | Error(UnderFoldRejected(OutsideGrant("g-one", BudgetSpent 1))) -> ()
                  | other -> failtestf "%s exceeded Budget.Fits without BudgetSpent: %A" label other
          }

          test "AtInstant expiry validates UTC DateTimeOffset and handles fractional seconds accurately" {
              // Non-UTC offset must be refused when recording a grant.
              let nonUtc =
                  grantOf
                      "g-nonutc"
                      { terms acts with
                          Expiry = AtInstant "2026-01-03T00:00:00+02:00" }

              match Session.submit hashFn curator (mandate nonUtc) (sessionOrFail baseOps) with
              | Error _ -> ()
              | Ok _ -> failtest "non-UTC AtInstant expiry was accepted"

              // Fractional second after expiry must be treated as lapsed (ordinal compare gets '.' < 'Z' wrong!).
              let g =
                  grantOf
                      "g-frac"
                      { terms acts with
                          Expiry = AtInstant "2026-01-03T00:00:00Z" }

              let s = sessionOrFail (baseOps @ [ mandate g ])

              let u: UnderOp =
                  { Mandate = "g-frac"
                    Move = Some "add-term"
                    Op = forkOp "s2" "s1" }

              match Session.submitUnder hashFn Policy.empty "explorer" explorer "2026-01-03T00:00:00.500Z" u s with
              | Error(UnderLapsed("g-frac", _)) -> ()
              | other -> failtestf "fractional-second instant past expiry was not lapsed: %A" other
          } ]
