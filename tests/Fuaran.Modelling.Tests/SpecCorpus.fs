// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.Modelling.Tests.SpecCorpus

open System.Text.Json.Nodes
open Fuaran.Modelling.Execution

// ============================================================================
//  Locating the model-execution wire specification's conformance corpus.
//
//  The corpus is the SPECIFICATION's, not this repository's. `FUARAN_MODEL_EXECUTION_SPEC`
//  names a checkout of the specification; without it the corpus is reached by the
//  relative path below, the layout this repository is developed in. Either way the
//  specification is checked out, never copied here: a copy would be a second corpus,
//  and the mirror would be certified against whichever one nobody updated.
//
//  ABSENCE IS A FAILURE, LOUDLY. There is no skip here and there must never be
//  one. A drift check that quietly does nothing when it cannot find what it is
//  checking against is worse than absent, because the build stays green and
//  everybody reads that as "the mirror is current" — which is exactly the
//  statement it is no longer making.
// ============================================================================

/// The environment variable naming a checkout of the specification.
let specVariable = "FUARAN_MODEL_EXECUTION_SPEC"

/// The corpus, relative to the repository root, when the variable is not set.
let corpusPath = "../../Fuaran-UI/fuaran-model-execution-spec/wire-fixtures"

/// The repository root, found by walking up from the running binary.
let repoRoot () =
    let rec up (dir: System.IO.DirectoryInfo) =
        if isNull (box dir) then
            failwith "could not locate the repository root (no Fuaran.Modelling.slnx above the running binary)"
        elif System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "Fuaran.Modelling.slnx")) then
            dir.FullName
        else
            up dir.Parent

    up (System.IO.DirectoryInfo System.AppContext.BaseDirectory)

let corpusRoot () =
    match System.Environment.GetEnvironmentVariable specVariable with
    | null
    | "" -> System.IO.Path.GetFullPath(System.IO.Path.Combine(repoRoot (), corpusPath))
    | spec -> System.IO.Path.GetFullPath(System.IO.Path.Combine(spec, "wire-fixtures"))

let private missing (what: string) (path: string) : 'a =
    failwith (
        "the model-execution wire corpus is not present: "
        + what
        + " was expected at '"
        + path
        + "'. This suite certifies the execution mirror against the specification's own fixtures, so it "
        + "CANNOT pass without them. Check the specification out and name the checkout in "
        + specVariable
        + " (or place it at '"
        + corpusPath
        + "') — do not disable this suite, which would leave the mirror unpinned while the build stayed green."
    )

/// The manifest's bytes. The authoritative enumeration of the corpus.
let manifestText () =
    let path = System.IO.Path.Combine(corpusRoot (), "manifest.json")

    if not (System.IO.File.Exists path) then
        missing "manifest.json" path
    else
        System.IO.File.ReadAllText path

let manifest () =
    match Conformance.parseManifest (manifestText ()) with
    | Ok m -> m
    | Error detail -> failwith ("the corpus manifest does not parse: " + detail)

/// The specification's shared schema definitions. The manifest's pin covers the vectors and not
/// the schemas, so what a schema says is read here, never copied.
let private definitions () : JsonNode =
    let path =
        System.IO.Path.Combine(corpusRoot (), "..", "schemas", "v1", "common.schema.json")

    if not (System.IO.File.Exists path) then
        missing "the common schema" path
    else
        let schema = JsonNode.Parse(System.IO.File.ReadAllText path)
        schema["$defs"]

/// The pattern the specification's schema gives a content address (its `contentAddress`).
let contentAddressPattern () : string =
    let address = (definitions ())["contentAddress"]
    let pattern = address["pattern"]
    pattern.GetValue<string>()

/// The definition a schema refers to, where it is a reference.
let private referent (schema: JsonNode) : string option =
    match schema["$ref"] with
    | null -> None
    | reference -> (reference.GetValue<string>()).Split('/') |> Array.last |> Some

/// Every member the specification's schemas type as a content address, alone or as the items of
/// a list, each as `definition.member`.
let contentAddressMembers () : Set<string> =
    let isAddress (schema: JsonNode) =
        referent schema = Some "contentAddress"
        || (match schema["items"] with
            | null -> false
            | items -> referent items = Some "contentAddress")

    let definitions = definitions ()

    let members =
        set
            [ for KeyValue(definition, schema) in definitions.AsObject() do
                  match schema["properties"] with
                  | null -> ()
                  | properties ->
                      for KeyValue(name, typed) in properties.AsObject() do
                          if isAddress typed then
                              definition + "." + name ]

    // A reference in a place this does not look would be a member nobody asks about.
    let references =
        definitions.ToJsonString().Split("#/$defs/contentAddress\"").Length - 1

    if references <> members.Count then
        failwithf "the schema refers to a content address %d times and %d members were found" references members.Count

    members

/// Every content address a document carries, where the specification's schema for its kind puts
/// one: the member, as `contentAddressMembers` names it, and the value itself.
let contentAddressesOf (document: JsonNode) : (string * JsonNode) list =
    let definitions = definitions ()

    let rec visit (place: string) (schema: JsonNode) (value: JsonNode) =
        match value, referent schema with
        | null, _ -> []
        | _, Some "contentAddress" -> [ place, value ]
        | _, Some definition -> visit definition definitions[definition] value
        | _, None ->
            [ match schema["oneOf"] with
              | null -> ()
              | branches ->
                  for branch in branches.AsArray() do
                      yield! visit place branch value

              match value, schema["properties"], schema["items"] with
              | :? JsonObject as fields, properties, _ when not (isNull properties) ->
                  for KeyValue(name, field) in fields do
                      match properties[name] with
                      | null -> ()
                      | typed -> yield! visit (place + "." + name) typed field
              | :? JsonArray as entries, _, items when not (isNull items) ->
                  for entry in entries do
                      yield! visit place items entry
              | _ -> () ]

    let kind = document["kind"]
    let kind = kind.GetValue<string>()
    visit kind definitions[kind] document["body"]

/// One vector's bytes, exactly as committed.
let load (v: Vector) : string =
    let path = System.IO.Path.Combine(corpusRoot (), v.File)

    if not (System.IO.File.Exists path) then
        missing ("the fixture '" + v.Id + "'") path
    else
        System.IO.File.ReadAllText path

/// Load a vector's bytes with one substitution applied — the go-red probe. A harness
/// that has only ever been seen to pass certifies nothing.
let loadMutated (find: string) (replaceWith: string) (v: Vector) : string = (load v).Replace(find, replaceWith)
