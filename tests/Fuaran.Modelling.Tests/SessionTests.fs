// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.SessionTests

open Expecto
open Fuaran.Core
open Fuaran.Modelling
open Fuaran.Modelling.Tests.Sample

[<Tests>]
let tests =
    testList
        "Session"
        [ test "two forks off one state fork the history, not just the record" {
              let s = sessionOrFail [ seedOp "a"; forkOp "b" "a"; forkOp "c" "a" ]
              Expect.equal (Session.heads s |> List.length) 2 "two lines, two heads"

              let nodeB = Session.headOf "b" s |> Option.get
              let nodeC = Session.headOf "c" s |> Option.get
              Expect.notEqual nodeB nodeC "the two forks are distinct nodes"

              let parents id = s.Dag.Nodes.[id].Parents
              Expect.equal (parents nodeB) (parents nodeC) "and they share one parent"
          }

          test "replaying to a line's head yields that line, not its siblings" {
              let s =
                  sessionOrFail [ seedOp "a"; forkOp "b" "a"; forkOp "c" "a"; curateOp "c" Kill "abandoned" ]

              match Session.replayState "b" s, Session.replayState "c" s with
              | Ok onB, Ok onC ->
                  Expect.equal onB.Order [ "a"; "b" ] "the b line knows nothing of c"
                  Expect.equal onC.Order [ "a"; "c" ] "and the c line nothing of b"
                  Expect.isTrue (Query.isKilled (Query.tryState "c" onC |> Option.get)) "c's curation is on c's line"
              | a, b -> failtestf "replay failed: %A / %A" a b
          }

          test "the working record is the union of every line" {
              let s = sessionOrFail [ seedOp "a"; forkOp "b" "a"; forkOp "c" "a" ]
              Expect.equal s.Record.Order [ "a"; "b"; "c" ] "everything tried is in the working view"
          }

          test "a refused op leaves no trace in the history" {
              let s = sessionOrFail [ seedOp "a"; forkOp "b" "a" ]
              let before = Map.count s.Dag.Nodes

              match Session.submit hashFn curator (forkOp "b" "a") s with
              | Error(DuplicateState "b") -> ()
              | other -> failtestf "expected DuplicateState, got %A" other

              Expect.equal (Map.count s.Dag.Nodes) before "the session is unchanged — submit is pure"
          }

          test "every node's content id verifies" {
              let s =
                  sessionOrFail [ seedOp "a"; forkOp "b" "a"; forkOp "c" "a"; curateOp "b" Keep "promising" ]

              Expect.isTrue (Session.verify hashFn s) "the history is intact"
          }

          test "a tampered node is detected on load" {
              let s = sessionOrFail [ seedOp "a"; forkOp "b" "a" ]
              let tampered = (Session.toJsonl s).Replace("branch b", "branch tampered")

              match Session.ofJsonl hashFn tampered with
              | Error m -> Expect.stringContains m "content-id mismatch" "the load names the fault"
              | Ok _ -> failtest "a tampered history loaded cleanly"
          }

          test "history survives a JSONL round-trip, and every line replays identically" {
              let s =
                  sessionOrFail
                      [ seedOp "a"
                        forkOp "b" "a"
                        forkOp "c" "a"
                        curateOp "c" Kill "abandoned"
                        Annotate
                            { StateId = "b"
                              Snapshot = outcome "h-b" } ]

              match Session.ofJsonl hashFn (Session.toJsonl s) with
              | Error m -> failtestf "reload failed: %s" m
              | Ok back ->
                  Expect.equal (Map.count back.Dag.Nodes) (Map.count s.Dag.Nodes) "same node count"

                  for id in [ "a"; "b"; "c" ] do
                      match Session.replayState id s, Session.replayState id back with
                      | Ok live, Ok reloaded -> Expect.equal reloaded live ("the " + id + " line is identical")
                      | x, y -> failtestf "replay of %s failed: %A / %A" id x y

                  Expect.equal (Session.toJsonl back) (Session.toJsonl s) "and re-serialises byte-identically"
          }

          test "identical histories converge on identical content ids" {
              let ops = [ seedOp "a"; forkOp "b" "a" ]
              let s1 = sessionOrFail ops
              let s2 = sessionOrFail ops
              Expect.equal (Session.toJsonl s1) (Session.toJsonl s2) "content addressing converges"
          }

          test "a different actor is a different history — attribution is in the content id" {
              let ops = [ seedOp "a" ]
              let s1 = sessionOrFail ops

              let s2 =
                  match Session.submitAll hashFn explorer ops Session.empty with
                  | Ok s -> s
                  | Error(i, r) -> failwithf "op %d rejected: %s" i (Rejection.describe r)

              Expect.notEqual (Session.heads s1) (Session.heads s2) "who acted is part of what happened"
          }

          test "the policy gate runs before the fold — an unauthorised op never lands" {
              let s = sessionOrFail [ seedOp "a" ]
              let before = Map.count s.Dag.Nodes

              match Session.submitGoverned hashFn Policy.empty "explorer" explorer (forkOp "b" "a") s with
              | Error(PolicyBlocked r) ->
                  Expect.equal r.Attempted "emit:fork" "the refusal names the op kind"
                  Expect.equal (Map.count s.Dag.Nodes) before "and nothing was written"
              | other -> failtestf "expected PolicyBlocked, got %A" other
          }

          test "a governed op lands once the subject is granted it" {
              let policy = fullPolicy "curator"
              let s = sessionOrFail [ seedOp "a" ]

              match Session.submitGoverned hashFn policy "curator" curator (forkOp "b" "a") s with
              | Ok(_, s') -> Expect.isTrue (Map.containsKey "b" s'.Record.States) "the fork landed"
              | Error e -> failtestf "expected the op to land, got %A" e
          }

          test "a governed op that the fold refuses reports the fold's reason, not the policy's" {
              let policy = fullPolicy "curator"
              let s = sessionOrFail [ seedOp "a"; forkOp "b" "a" ]

              match Session.submitGoverned hashFn policy "curator" curator (forkOp "b" "a") s with
              | Error(FoldRejected(DuplicateState "b")) -> ()
              | other -> failtestf "expected FoldRejected, got %A" other
          }

          test "replaying an unknown state names it rather than returning an empty record" {
              let s = sessionOrFail [ seedOp "a" ]

              match Session.replayState "nowhere" s with
              | Error m -> Expect.stringContains m "nowhere" "the error names the state"
              | Ok _ -> failtest "an unknown state replayed to something"
          }

          test "a cherry-pick joins both lines, and the landed payload is the source's" {
              let s =
                  sessionOrFail
                      [ seedOp "a"
                        forkOp "b" "a"
                        forkOp "c" "a"
                        CherryPick
                            { StateId = "d"
                              Source = "b"
                              Onto = "c"
                              Label = "b's idea on c"
                              Payload = payload "{\"v\":\"b\"}" "h-b" } ]

              match Session.replayState "d" s with
              | Ok line ->
                  Expect.equal
                      (Set.ofList line.Order)
                      (Set.ofList [ "a"; "b"; "c"; "d" ])
                      "the merge brings the source branch into the line's closure"

                  Expect.equal (List.last line.Order) "d" "and the cherry-pick is its head"
                  Expect.equal (Query.path "d" line) [ "a"; "c"; "d" ] "lineage still follows the target"

                  Expect.equal
                      (Query.tryState "d" line |> Option.get).Payload.SpecHash
                      "h-b"
                      "carrying the source payload"
              | Error m -> failtestf "replay failed: %s" m
          }

          test "Session.ofJsonl rejects an Agent-authored ValidateRoutine node" {
              let r: RoutineRef =
                  { Id = "decomp"
                    Version = "1.0"
                    DefinitionHash = "sha256:" + String.replicate 64 "1" }

              let reg: RoutineRegistration =
                  { Routine = r
                    Dialects = [ "test" ]
                    Outputs = [ { Quantity = "lift"; Unit = None } ]
                    Derivation = None
                    Reason = "initial"
                    RegisteredBy = "curator"
                    RegisteredAt = "2026-01-01T00:00:00Z" }

              let run: VectorRun =
                  { Routine = r
                    VectorSetHash = "sha256:vs1"
                    Results =
                      [ { Vector = "v1"
                          Passed = true
                          Detail = "ok" } ]
                    RunBy = "curator"
                    RunAt = "2026-01-02T00:00:00Z" }

              let valOp =
                  ValidateRoutine
                      { Routine = r
                        VectorSetHash = "sha256:vs1"
                        AcceptedBy = PersonActor "curator"
                        AcceptedAt = "2026-01-03T00:00:00Z"
                        Reason = "looks good" }

              let s =
                  sessionOrFail
                      [ seedOp "a"
                        RegisterRoutine { Registration = reg }
                        RecordValidation { Run = run } ]

              // Forge a valid DAG node with an Agent actor for ValidateRoutine (bypassing Session.submit).
              let stream = OpStream.canonical hashFn Session.witness
              let parent = s.Cursor

              match Dag.appendOn stream explorer valOp [ parent ] s.Dag with
              | Error fault -> failtestf "could not forge DAG: %s" (DagAppendFault.toString fault)
              | Ok written ->
                  let jsonl = Dag.toJsonl Wire.renderOp written.Dag

                  match Session.ofJsonl hashFn jsonl with
                  | Error msg -> Expect.stringContains msg "person" "refused as non-person validation"
                  | Ok _ -> failtest "Session.ofJsonl loaded an Agent-authored ValidateRoutine"
          }

          test "CherryPick with Source = Onto deduplicates its DAG parent" {
              let s =
                  sessionOrFail
                      [ seedOp "a"
                        CherryPick
                            { StateId = "b"
                              Source = "a"
                              Onto = "a"
                              Label = "self pick"
                              Payload = payload "{\"v\":\"a\"}" "h-a" } ]

              let nodeB = Session.headOf "b" s |> Option.get
              let parents = s.Dag.Nodes.[nodeB].Parents
              Expect.equal parents (List.distinct parents) "no duplicate parent in DAG node"
          }

          test
              "Session.submitGoverned refuses Assent, Declare, Mandate, and Under so dedicated gates cannot be bypassed" {
              let policy = fullPolicy "curator"
              let s = sessionOrFail [ seedOp "a" ]

              let m: MandateRecord =
                  { MandateId = "r1"
                    Turn = { TurnId = "t1"; Cause = Instructed }
                    Terms = Run
                    IssuedBy = "curator"
                    IssuedAt = "2026-01-01T00:00:00Z" }

              let bypassed: (string * ExplorationOp) list =
                  [ "Assent",
                    Assent
                        { StateId = "a"
                          Record =
                            { Party = "modeller"
                              Verdict = Endorse
                              Reason = "ok"
                              AssentedBy = "curator"
                              AssentedAt = "2026-01-01T00:00:00Z" } }
                    "Declare",
                    Declare
                        { StateId = "a"
                          Declaration =
                            { InvariantId = "inv"
                              Justification = "ok"
                              DeclaredBy = "curator"
                              DeclaredAt = "2026-01-01T00:00:00Z" } }
                    "Mandate", Mandate { Mandate = m }
                    "Under",
                    Under
                        { Mandate = "r1"
                          Move = None
                          Op = forkOp "b" "a" } ]

              for label, op in bypassed do
                  match Session.submitGoverned hashFn policy "curator" curator op s with
                  | Error(PolicyBlocked r) ->
                      Expect.stringContains
                          r.Reason
                          "not Session.submitGoverned"
                          (label + " directed to dedicated path")
                  | other -> failtestf "%s bypassed dedicated governed entry point: %A" label other
          }

          test
              "Mandate anchors to Seed rather than Cursor so unrelated branch history is not pulled into line-local replay" {
              let g: MandateRecord =
                  { MandateId = "g1"
                    Turn = { TurnId = "t1"; Cause = Instructed }
                    Terms =
                      Grant
                          { Kind = "explore"
                            Scope = WholeRecord
                            Acts = [ MakeMove "add-term" ]
                            Budget = { Fits = 2; ComputeClass = "standard" }
                            Expiry = WhenSpent
                            Confirmation = None }
                    IssuedBy = "curator"
                    IssuedAt = "2026-01-01T00:00:00Z" }

              // Cursor is on unrelated branch "c" when Mandate "g1" is recorded.
              let s =
                  sessionOrFail
                      [ seedOp "a"
                        forkOp "b" "a"
                        forkOp "c" "a"
                        Mandate { Mandate = g }
                        Under
                            { Mandate = "g1"
                              Move = Some "add-term"
                              Op = forkOp "b2" "b" } ]

              match Session.replayState "b2" s with
              | Ok onB2 ->
                  Expect.isFalse
                      (Map.containsKey "c" onB2.States)
                      "unrelated branch c must not be pulled into b2's line-local replay"

                  Expect.isTrue (Map.containsKey "b2" onB2.States) "b2 is present"
              | Error m -> failtestf "replay failed: %s" m
          } ]
