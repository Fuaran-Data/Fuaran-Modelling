// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open System
open System.Globalization
open Fuaran.Core

// ============================================================================
//  Registered, validated routines (D53).
//
//  A ROUTINE is a post-fit computation over an artifact that yields output
//  quantities: a decomposition, a response curve, an elasticity table. Its body
//  is opaque here exactly as a spec payload is: a dialect binds the routine's
//  identity to an implementation, and the manager stores and checks the
//  identity, the contract and the validation record, never the computation.
//
//  A routine's identity is (id, version, definition hash). Its lifecycle is
//  Registered -> Validated -> Retired, every transition an op with an actor and
//  a reason, and validation is a person's act: passing the vectors is
//  necessary, not sufficient. Only a Validated routine's quantities may act
//  (a hard or soft criterion, and so the set and the front); an unvalidated
//  routine's quantities are shown, marked, and read by report criteria only.
//
//  This file comes first in the build because a snapshot quantity and a
//  criterion each name the routine behind them, and both are declared next.
// ============================================================================

/// A routine's identity: its id, its version and the hash of its definition, which the dialect
/// states (for a dialect whose routines are pipelines, the pipeline's hash), as a content address
/// (`Routines.isContentAddress`, D70). The hash is the identity; the id and version are how a
/// person names it.
type RoutineRef =
    { Id: string
      Version: string
      DefinitionHash: string }

/// Where a routine stands. `Registered` on registration; `Validated` once a person accepted a
/// passing vector run; `Retired` when withdrawn. A new version starts `Registered` whatever its
/// predecessor's standing.
type RoutineStatus =
    | RoutineRegistered
    | RoutineValidated
    | RoutineRetired

/// A routine as a scorecard row cites it: its identity and its status when the row was judged.
type RoutineCitation =
    { Routine: RoutineRef
      Status: RoutineStatus }

/// One quantity a routine produces, and the unit it is produced in.
type RoutineOutput =
    { Quantity: string
      Unit: UnitOfMeasure option }

/// How a version was derived from its predecessor: the predecessor's identity and the edit that
/// produced this version, as an opaque payload the dialect supplies and alone can apply. The
/// definition hash stays the identity; the derivation is the explanation.
type RoutineDerivation =
    { Predecessor: RoutineRef
      Payload: string }

/// A routine registration: a decision-record entry, not a host registry.
type RoutineRegistration =
    {
        Routine: RoutineRef
        /// The dialects the routine applies to, by id.
        Dialects: string list
        Outputs: RoutineOutput list
        Derivation: RoutineDerivation option
        Reason: string
        RegisteredBy: string
        RegisteredAt: string
    }

/// One reference vector's result.
type VectorResult =
    { Vector: string
      Passed: bool
      Detail: string }

/// The result of running a routine against its reference-vector set, as recorded.
type VectorRun =
    { Routine: RoutineRef
      VectorSetHash: string
      Results: VectorResult list
      RunBy: string
      RunAt: string }

/// Who accepts a vector run. Only a person may: a rule that accepted on its own, and another
/// automated party standing in for a person, are refused by name.
type RoutineActor =
    | PersonActor of string
    | PolicyActor of string
    | PeerActor of string

/// The validation record: the vector-set hash, each vector's result, the derivation the version
/// came by (shown beside the results), and the person who accepted them, when and why.
type ValidationRecord =
    { Routine: RoutineRef
      VectorSetHash: string
      Results: VectorResult list
      Derivation: RoutineDerivation option
      AcceptedBy: string
      AcceptedAt: string
      Reason: string }

/// One lifecycle transition, as the record holds it.
type RoutineTransition =
    { Status: RoutineStatus
      By: string
      At: string
      Reason: string }

/// Everything the record holds about one routine version.
type RoutineEntry =
    {
        Registration: RoutineRegistration
        /// Every vector run recorded, in order.
        Runs: VectorRun list
        Validation: ValidationRecord option
        /// The transitions, in order: `Registered` first.
        Transitions: RoutineTransition list
    }

/// The routines a record registers, in registration order — the reducer state.
type RoutineBook = { Entries: RoutineEntry list }

/// What the manager refuses about a routine, in one vocabulary for the fold, the scoring gates
/// and the seam.
type RoutineRefusal =
    /// A blank id, version or definition hash, a new registration whose definition hash is not a
    /// content address (D70), a registration with no output, or a run with no vector-set hash or
    /// no result.
    | MalformedRoutine of id: string * version: string * reason: string
    | DuplicateRoutine of id: string * version: string
    | UnknownRoutine of id: string * version: string
    /// The definition hash stated disagrees with the one the record registered.
    | RoutineHashMismatch of id: string * version: string * stated: string * recorded: string
    /// A derivation's predecessor is not registered, or is another routine.
    | UnknownPredecessor of id: string * version: string
    | ForeignPredecessor of id: string * predecessor: string
    /// The dialect's application of the derivation to the predecessor does not reproduce the
    /// new definition hash.
    | DerivationDisagrees of id: string * version: string * derived: string * stated: string
    | RoutineIsRetired of id: string * version: string
    | AlreadyValidated of id: string * version: string
    /// Validation by anything but a person — `kind` is `policy` or `peer`.
    | ValidationNotByPerson of id: string * version: string * kind: string * actor: string
    /// No vector run with this vector-set hash is recorded.
    | NoVectorRun of id: string * version: string * vectorSetHash: string
    | VectorsFailed of id: string * version: string * failed: string list
    | UnreasonedTransition of id: string * version: string
    /// A snapshot quantity with no routine reference, once the run declares routines.
    | UnattributedQuantity of quantity: string * scope: string
    /// A quantity the cited routine does not declare as an output.
    | QuantityNotProduced of quantity: string * id: string * version: string
    /// A hard or soft criterion reads a routine that is not validated.
    | UnvalidatedRoutineActs of criterion: string * id: string * version: string * status: RoutineStatus
    /// The dialect binds no implementation to this routine.
    | NotBound of id: string * version: string
    /// The dialect's binding states another definition hash than the one cited.
    | BindingHashMismatch of id: string * version: string * bound: string * cited: string
    /// The binding ran and could not compute.
    | RoutineFailed of id: string * version: string * reason: string

[<RequireQualifiedAccess>]
module RoutineStatus =

    let all = [ RoutineRegistered; RoutineValidated; RoutineRetired ]

    let encode (s: RoutineStatus) : string =
        match s with
        | RoutineRegistered -> "registered"
        | RoutineValidated -> "validated"
        | RoutineRetired -> "retired"

    let tryParse (s: string) : Result<RoutineStatus, string> =
        match all |> List.tryFind (fun x -> encode x = s) with
        | Some x -> Ok x
        | None -> Error("unknown routine status '" + s + "' (expected registered | validated | retired)")

[<RequireQualifiedAccess>]
module RoutineRef =

    /// `id@version`, as a person reads it.
    let label (r: RoutineRef) : string = r.Id + "@" + r.Version

    let encode (r: RoutineRef) : JVal =
        JObj
            [ "definitionHash", JStr r.DefinitionHash
              "id", JStr r.Id
              "version", JStr r.Version ]

[<RequireQualifiedAccess>]
module RoutineRefusal =

    /// The stable code of a refusal.
    let code (r: RoutineRefusal) : string =
        match r with
        | MalformedRoutine _ -> "malformedRoutine"
        | DuplicateRoutine _ -> "duplicateRoutine"
        | UnknownRoutine _ -> "unknownRoutine"
        | RoutineHashMismatch _ -> "routineHashMismatch"
        | UnknownPredecessor _ -> "unknownPredecessor"
        | ForeignPredecessor _ -> "foreignPredecessor"
        | DerivationDisagrees _ -> "derivationDisagrees"
        | RoutineIsRetired _ -> "routineRetired"
        | AlreadyValidated _ -> "alreadyValidated"
        | ValidationNotByPerson _ -> "validationNotByPerson"
        | NoVectorRun _ -> "noVectorRun"
        | VectorsFailed _ -> "vectorsFailed"
        | UnreasonedTransition _ -> "unreasonedTransition"
        | UnattributedQuantity _ -> "unattributedQuantity"
        | QuantityNotProduced _ -> "quantityNotProduced"
        | UnvalidatedRoutineActs _ -> "unvalidatedRoutineActs"
        | NotBound _ -> "notBound"
        | BindingHashMismatch _ -> "bindingHashMismatch"
        | RoutineFailed _ -> "routineFailed"

    let describe (r: RoutineRefusal) : string =
        let at id version = "routine '" + id + "@" + version + "'"

        match r with
        | MalformedRoutine(id, version, reason) -> at id version + " is malformed: " + reason
        | DuplicateRoutine(id, version) -> at id version + " is already registered — a version is permanent"
        | UnknownRoutine(id, version) -> at id version + " is not registered in this record"
        | RoutineHashMismatch(id, version, stated, recorded) ->
            at id version
            + " is cited with definition hash "
            + stated
            + " but the record registered "
            + recorded
        | UnknownPredecessor(id, version) -> "the predecessor " + at id version + " is not registered"
        | ForeignPredecessor(id, predecessor) ->
            "routine '"
            + id
            + "' names '"
            + predecessor
            + "' as its predecessor — a version derives from an earlier version of itself"
        | DerivationDisagrees(id, version, derived, stated) ->
            "applying the derivation of "
            + at id version
            + " to its predecessor yields definition hash "
            + derived
            + ", not the stated "
            + stated
        | RoutineIsRetired(id, version) -> at id version + " is retired"
        | AlreadyValidated(id, version) -> at id version + " is already validated"
        | ValidationNotByPerson(id, version, kind, actor) ->
            "validating "
            + at id version
            + " is a person's act — refused from the "
            + kind
            + " actor '"
            + actor
            + "'"
        | NoVectorRun(id, version, hash) ->
            at id version
            + " has no recorded run of the vector set "
            + hash
            + " — a validation accepts a run, it does not replace one"
        | VectorsFailed(id, version, failed) ->
            at id version
            + " failed vectors "
            + String.concat ", " failed
            + " — passing vectors is necessary to validate"
        | UnreasonedTransition(id, version) -> "a transition of " + at id version + " needs a reason"
        | UnattributedQuantity(name, scope) ->
            "quantity '"
            + name
            + "'"
            + (if scope = "" then "" else " in scope '" + scope + "'")
            + " cites no routine, and this run declares routines"
        | QuantityNotProduced(name, id, version) -> "quantity '" + name + "' is not an output of " + at id version
        | UnvalidatedRoutineActs(criterion, id, version, status) ->
            "criterion '"
            + criterion
            + "' acts on a quantity of "
            + at id version
            + ", which is "
            + RoutineStatus.encode status
            + " — only a validated routine's quantities may feed a hard or soft criterion"
        | NotBound(id, version) -> "the dialect binds no implementation to " + at id version
        | BindingHashMismatch(id, version, bound, cited) ->
            "the dialect's binding of "
            + at id version
            + " has definition hash "
            + bound
            + ", not the cited "
            + cited
        | RoutineFailed(id, version, reason) -> at id version + " could not compute: " + reason

[<RequireQualifiedAccess>]
module RoutineActor =

    let kind (a: RoutineActor) : string =
        match a with
        | PersonActor _ -> "person"
        | PolicyActor _ -> "policy"
        | PeerActor _ -> "peer"

    let id (a: RoutineActor) : string =
        match a with
        | PersonActor s
        | PolicyActor s
        | PeerActor s -> s

    let tryParse (kind: string) (id: string) : Result<RoutineActor, string> =
        match kind with
        | "person" -> Ok(PersonActor id)
        | "policy" -> Ok(PolicyActor id)
        | "peer" -> Ok(PeerActor id)
        | other -> Error("unknown routine actor kind '" + other + "' (expected person | policy | peer)")

/// The routine register's rules and reads: the fold's transitions over a `RoutineBook`, and the
/// as-of lookup. Pure; every failure a typed `RoutineRefusal`.
[<RequireQualifiedAccess>]
module Routines =

    let empty: RoutineBook = { Entries = [] }

    let private sameVersion (r: RoutineRef) (e: RoutineEntry) =
        e.Registration.Routine.Id = r.Id && e.Registration.Routine.Version = r.Version

    /// The entry registered under this id and version, if any.
    let tryEntry (r: RoutineRef) (book: RoutineBook) : RoutineEntry option =
        book.Entries |> List.tryFind (sameVersion r)

    /// The entry, refusing an unregistered version and a definition hash the record disagrees with.
    let resolve (r: RoutineRef) (book: RoutineBook) : Result<RoutineEntry, RoutineRefusal> =
        match tryEntry r book with
        | None -> Error(UnknownRoutine(r.Id, r.Version))
        | Some e when e.Registration.Routine.DefinitionHash <> r.DefinitionHash ->
            Error(RoutineHashMismatch(r.Id, r.Version, r.DefinitionHash, e.Registration.Routine.DefinitionHash))
        | Some e -> Ok e

    /// The current status of an entry: the last transition's.
    let statusOf (e: RoutineEntry) : RoutineStatus =
        e.Transitions
        |> List.tryLast
        |> Option.map (fun t -> t.Status)
        |> Option.defaultValue RoutineRegistered

    /// The current status of a routine the record registers under this exact identity.
    let status (r: RoutineRef) (book: RoutineBook) : RoutineStatus option =
        resolve r book |> Result.toOption |> Option.map statusOf

    /// A parsed instant that was written in UTC. Under Fable the parse reads the instant of an
    /// explicit `Z` or `+00:00` correctly but reports the host's local offset in place of the
    /// written one, so the offset test would make a grant's expiry depend on the machine's time
    /// zone and season; the designator was already checked, so the instant is taken in UTC.
    let private writtenInUtc (dto: DateTimeOffset) : DateTimeOffset option =
#if FABLE_COMPILER
        Some(dto.ToUniversalTime())
#else
        if dto.Offset = TimeSpan.Zero then Some dto else None
#endif

    /// Parse an ISO 8601 UTC timestamp with an explicit UTC designator (`Z` or `+00:00`). The one
    /// reading of an instant the routine register and the grant rules share.
    let internal tryParseUtc (s: string) : DateTimeOffset option =
        if String.IsNullOrWhiteSpace s then
            None
        else
            let trimmed = s.Trim()
            let hasUtcDesignator = trimmed.EndsWith "Z" || trimmed.EndsWith "+00:00"

            if not hasUtcDesignator then
                None
            else
                match DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) with
                | true, dto -> writtenInUtc dto
                | _ -> None

    let private compareInstant (a: string) (b: string) : int =
        match tryParseUtc a, tryParseUtc b with
        | Some da, Some db -> DateTimeOffset.Compare(da, db)
        | _ -> System.String.CompareOrdinal(a, b)

    /// The status at an instant (ISO 8601 UTC): the last transition made at or before it.
    /// `None` before the registration, or for a routine the record does not hold.
    let statusAt (at: string) (r: RoutineRef) (book: RoutineBook) : RoutineStatus option =
        resolve r book
        |> Result.toOption
        |> Option.bind (fun e ->
            e.Transitions
            |> List.filter (fun t -> compareInstant t.At at <= 0)
            |> List.sortWith (fun a b -> compareInstant a.At b.At)
            |> List.tryLast
            |> Option.map (fun t -> t.Status))

    /// Which version of a routine was valid at an instant: of the versions validated at or before
    /// it and not retired by then, the one validated most recently. `None` when no version was.
    let validAt (at: string) (id: string) (book: RoutineBook) : RoutineRef option =
        book.Entries
        |> List.filter (fun e -> e.Registration.Routine.Id = id)
        |> List.choose (fun e ->
            let upTo =
                e.Transitions
                |> List.filter (fun t -> compareInstant t.At at <= 0)
                |> List.sortWith (fun a b -> compareInstant a.At b.At)

            match List.tryLast upTo with
            | Some t when t.Status = RoutineValidated -> Some(t.At, e.Registration.Routine)
            | _ -> None)
        |> List.sortWith (fun (a, _) (b, _) -> compareInstant a b)
        |> List.tryLast
        |> Option.map snd

    /// Is a later version of this routine registered? A superseded version keeps its standing and
    /// its scorecards; it is a fact a reader is shown, not a transition.
    let supersededBy (r: RoutineRef) (book: RoutineBook) : RoutineRef list =
        match book.Entries |> List.tryFindIndex (sameVersion r) with
        | None -> []
        | Some i ->
            book.Entries
            |> List.skip (i + 1)
            |> List.filter (fun e -> e.Registration.Routine.Id = r.Id)
            |> List.map (fun e -> e.Registration.Routine)

    let private blank (s: string) = s.Trim() = ""

    let private malformed (r: RoutineRef) reason =
        Error(MalformedRoutine(r.Id, r.Version, reason))

    let private replace (e: RoutineEntry) (book: RoutineBook) : RoutineBook =
        { Entries =
            book.Entries
            |> List.map (fun x -> if sameVersion e.Registration.Routine x then e else x) }

    let private live (r: RoutineRef) (book: RoutineBook) : Result<RoutineEntry, RoutineRefusal> =
        resolve r book
        |> Result.bind (fun e ->
            if statusOf e = RoutineRetired then
                Error(RoutineIsRetired(r.Id, r.Version))
            else
                Ok e)

    /// Is this a content address: `sha256:` and 64 lowercase hex digits? The model-execution
    /// specification's `contentAddress`, stated here because the manager takes no reference on the
    /// execution package (D70); a test holds the two statements equal.
    let isContentAddress (s: string) : bool =
        let algorithm = "sha256:"

        s.Length = algorithm.Length + 64
        && s.Substring(0, algorithm.Length) = algorithm
        && s.Substring algorithm.Length
           |> Seq.forall (fun c -> (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))

    /// Why this identity may not be newly registered (D70), or `None` where it may: a definition
    /// hash that is not a content address could never be cited across the execution wire.
    let internal unaddressed (r: RoutineRef) : RoutineRefusal option =
        if isContentAddress r.DefinitionHash then
            None
        else
            Some(
                MalformedRoutine(
                    r.Id,
                    r.Version,
                    "the definition hash '"
                    + r.DefinitionHash
                    + "' is not a content address — 'sha256:' and 64 lowercase hex digits are required"
                )
            )

    /// Fold a registration the record already holds: every rule of `register` but the form of the
    /// definition hash, which a record made before that rule may not meet (D70).
    let internal replayRegistration (g: RoutineRegistration) (book: RoutineBook) : Result<RoutineBook, RoutineRefusal> =
        let r = g.Routine

        if blank r.Id || blank r.Version || blank r.DefinitionHash then
            malformed r "an id, a version and a definition hash are all required"
        elif List.isEmpty g.Outputs then
            malformed r "a routine produces at least one quantity"
        elif g.Outputs |> List.exists (fun o -> blank o.Quantity) then
            malformed r "every routine output names a quantity"
        elif blank g.RegisteredBy then
            malformed r "a routine registration names who registered it"
        elif blank g.RegisteredAt then
            malformed r "a routine registration carries a timestamp"
        elif blank g.Reason then
            Error(UnreasonedTransition(r.Id, r.Version))
        elif (tryEntry r book).IsSome then
            Error(DuplicateRoutine(r.Id, r.Version))
        else
            let predecessor =
                match g.Derivation with
                | None -> Ok()
                | Some d when d.Predecessor.Id <> r.Id ->
                    Error(ForeignPredecessor(r.Id, RoutineRef.label d.Predecessor))
                | Some d when d.Predecessor.Version = r.Version ->
                    Error(ForeignPredecessor(r.Id, RoutineRef.label d.Predecessor))
                | Some d ->
                    match resolve d.Predecessor book with
                    | Error(UnknownRoutine(id, version)) -> Error(UnknownPredecessor(id, version))
                    | Error other -> Error other
                    | Ok _ -> Ok()

            predecessor
            |> Result.map (fun () ->
                { Entries =
                    book.Entries
                    @ [ { Registration = g
                          Runs = []
                          Validation = None
                          Transitions =
                            [ { Status = RoutineRegistered
                                By = g.RegisteredBy
                                At = g.RegisteredAt
                                Reason = g.Reason } ] } ] })

    /// Register a new version. Its definition hash must be a content address, its identity must be
    /// whole and new, it must produce something, and a derivation must name an earlier registered
    /// version of the same routine. Whether the derivation reproduces the definition hash is the
    /// dialect's to answer, so it is checked where the dialect is in reach
    /// (`Seam.registerRoutine`), not here.
    let register (g: RoutineRegistration) (book: RoutineBook) : Result<RoutineBook, RoutineRefusal> =
        match unaddressed g.Routine with
        | Some refusal -> Error refusal
        | None -> replayRegistration g book

    /// Record a vector run. Not a transition: a run is evidence a person may later accept.
    let recordRun (run: VectorRun) (book: RoutineBook) : Result<RoutineBook, RoutineRefusal> =
        let r = run.Routine

        if blank run.VectorSetHash then
            malformed r "a vector run names the vector set it ran"
        elif List.isEmpty run.Results then
            malformed r "a vector run records at least one result"
        else
            live r book
            |> Result.map (fun e -> replace { e with Runs = e.Runs @ [ run ] } book)

    /// Validate a version: a person accepts a recorded run of a vector set in which every vector
    /// passed, and says why.
    let validate
        (r: RoutineRef)
        (vectorSetHash: string)
        (actor: RoutineActor)
        (at: string)
        (reason: string)
        (book: RoutineBook)
        : Result<RoutineBook, RoutineRefusal> =
        live r book
        |> Result.bind (fun e ->
            match actor with
            | PolicyActor _
            | PeerActor _ ->
                Error(ValidationNotByPerson(r.Id, r.Version, RoutineActor.kind actor, RoutineActor.id actor))
            | PersonActor person ->
                if blank person then
                    malformed r "a routine validation names who validated it"
                elif blank at then
                    malformed r "a routine validation carries a timestamp"
                elif statusOf e = RoutineValidated then
                    Error(AlreadyValidated(r.Id, r.Version))
                elif blank reason then
                    Error(UnreasonedTransition(r.Id, r.Version))
                else
                    match e.Transitions |> List.tryLast with
                    | Some last when compareInstant at last.At < 0 ->
                        malformed r ("transition timestamp '" + at + "' precedes '" + last.At + "'")
                    | _ ->
                        match e.Runs |> List.tryFindBack (fun run -> run.VectorSetHash = vectorSetHash) with
                        | None -> Error(NoVectorRun(r.Id, r.Version, vectorSetHash))
                        | Some run ->
                            match run.Results |> List.filter (fun v -> not v.Passed) with
                            | _ :: _ as failed ->
                                Error(VectorsFailed(r.Id, r.Version, failed |> List.map (fun v -> v.Vector)))
                            | [] ->
                                Ok(
                                    replace
                                        { e with
                                            Validation =
                                                Some
                                                    { Routine = r
                                                      VectorSetHash = vectorSetHash
                                                      Results = run.Results
                                                      Derivation = e.Registration.Derivation
                                                      AcceptedBy = person
                                                      AcceptedAt = at
                                                      Reason = reason }
                                            Transitions =
                                                e.Transitions
                                                @ [ { Status = RoutineValidated
                                                      By = person
                                                      At = at
                                                      Reason = reason } ] }
                                        book
                                ))

    /// Retire a version, with a reason. Its quantities stay where they were recorded, naming it.
    let retire (r: RoutineRef) (by: string) (at: string) (reason: string) (book: RoutineBook) =
        live r book
        |> Result.bind (fun e ->
            if blank by then
                malformed r "a routine retirement names who retired it"
            elif blank at then
                malformed r "a routine retirement carries a timestamp"
            elif blank reason then
                Error(UnreasonedTransition(r.Id, r.Version))
            else
                match e.Transitions |> List.tryLast with
                | Some last when compareInstant at last.At < 0 ->
                    malformed r ("transition timestamp '" + at + "' precedes '" + last.At + "'")
                | _ ->
                    Ok(
                        replace
                            { e with
                                Transitions =
                                    e.Transitions
                                    @ [ { Status = RoutineRetired
                                          By = by
                                          At = at
                                          Reason = reason } ] }
                            book
                    ))
