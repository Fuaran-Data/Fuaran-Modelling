// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.Modelling

open Fuaran.Core

// ============================================================================
//  The readable view (D54).
//
//  A model specification document is wire, written for a machine. This is the
//  same document for a person: its content address in the header, every host
//  function a host must register flagged in the first lines, then the manifest,
//  the body, the sources, the reference tables, the routines, the criteria and
//  the provenance, each as lines of text.
//
//  It is a PROJECTION and is never stored: the document is the record, and
//  the view is recomputed from it. It carries no judgement — no verdict, no
//  score, nothing the document does not say — and the body is shown through
//  the dialect that wrote it, or as written where that dialect renders none.
// ============================================================================

/// One titled section of a view: lines of text.
type ViewSection = { Title: string; Lines: string list }

/// The body as a view shows it: the dialect's rendering, or the body as written with the reason
/// no rendering was available.
type BodyView =
    | BodyRendered of sections: ViewSection list
    | BodyAsWritten of reason: string

/// A document as a person reads it.
type ReadableView =
    {
        /// The document's content address.
        Address: string
        /// One line per host function a host must register, in the document's order.
        Requirements: string list
        Sections: ViewSection list
    }

[<RequireQualifiedAccess>]
module ReadableView =

    let private canonical (v: JVal) = Canonical.write Rendering.CrossHost v

    let private label (h: HostReference) = h.Host + "@" + h.HostVersion

    let private requirement (h: HostRequirement) =
        "requires host function "
        + label h.Reference
        + ": signature "
        + h.Signature
        + ", exactness "
        + h.Exactness
        + ", vector set "
        + h.VectorSetHash

    let private column (c: SchemaColumn) =
        "  "
        + c.ColumnName
        + ": "
        + c.ColumnType
        + (c.Unit
           |> Option.map (fun u -> " [" + Unit.render u + "]")
           |> Option.defaultValue "")

    let private vintage (v: SourceVintage) =
        match v with
        | VintageRef vintage -> "vintage " + vintage
        | ContentAddressed(address, format) -> "content address " + address + " (" + format + ")"

    let private size (name: string) (n: int64 option) =
        n
        |> Option.map (fun n -> ", " + string n + " " + name)
        |> Option.defaultValue ""

    let private section (title: string) (lines: string list) : ViewSection list =
        if List.isEmpty lines then
            []
        else
            [ { Title = title; Lines = lines } ]

    let private manifest (m: SpecificationManifest) : ViewSection =
        { Title = "Manifest"
          Lines =
            [ "document version " + m.DocumentVersion
              "dialect " + m.Dialect + " " + m.DialectVersion
              "format "
              + m.Format
              + (m.FormatVersion
                 |> Option.map (fun v -> ", version " + v)
                 |> Option.defaultValue ", no version stated")
              "spec hash " + m.SpecHash + " (" + m.SpecHashAlgorithm + ")" ]
            @ (m.Evaluator |> List.map (fun e -> "evaluator " + e.Package + " " + e.Range))
            @ [ "created " + m.CreatedAt + " by " + m.CreatedBy ] }

    let private body (b: BodyView) (text: string) : ViewSection list =
        match b with
        | BodyRendered sections -> sections |> List.map (fun s -> { s with Title = "Body: " + s.Title })
        | BodyAsWritten reason ->
            [ { Title = "Body"
                Lines = [ "as written (" + reason + ")"; text ] } ]

    let private provenance (p: DocumentProvenance) : ViewSection =
        { Title = "Provenance"
          Lines =
            [ "exploration " + p.ExplorationId + ", state " + p.StateId ]
            @ (p.Fit
               |> Option.map (fun k ->
                   "fit: spec hash "
                   + k.SpecHash
                   + ", dataset "
                   + k.DatasetVersion
                   + ", seed "
                   + k.Seed
                   + ", provider "
                   + k.ProviderId
                   + " "
                   + k.ProviderVersion)
               |> Option.toList)
            @ (p.ArtifactRef |> Option.map (fun a -> "artifact " + a) |> Option.toList) }

    /// Project a document into its view, with the body as the dialect rendered it.
    let project (b: BodyView) (d: SpecificationDocument) : ReadableView =
        let functions =
            d.Functions
            |> List.map (fun f -> f.Function + " " + f.Version + ": " + f.Definition)

        let hosts =
            d.HostFunctions
            |> List.map (fun h ->
                label h.Reference
                + ": signature "
                + h.Signature
                + ", exactness "
                + h.Exactness
                + ", vector set "
                + h.VectorSetHash)

        let sources =
            d.Sources
            |> List.collect (fun s ->
                (s.Role
                 + ": "
                 + vintage s.Vintage
                 + size "rows" s.DeclaredRows
                 + size "bytes" s.DeclaredBytes)
                :: (s.Schema |> List.map column))

        let tables =
            d.ReferenceTables
            |> List.collect (fun t ->
                (t.Included.TableName
                 + ": "
                 + string (List.length t.Included.TableRows)
                 + " rows, address "
                 + t.ContentAddress)
                :: (t.Included.Columns |> List.map column))

        let routines =
            d.Routines
            |> List.map (fun r ->
                RoutineRef.label r.Routine
                + ": "
                + RoutineStatus.encode r.Status
                + ", definition "
                + r.Routine.DefinitionHash
                + ", produces "
                + (r.Outputs |> List.map (fun o -> o.Quantity) |> String.concat ", ")
                + (r.VectorSetHash
                   |> Option.map (fun v -> ", vector set " + v)
                   |> Option.defaultValue ""))

        let criteria =
            match d.Criteria with
            | None -> []
            | Some c ->
                ("criteria set " + c.Hash)
                :: (c.Criteria
                    |> List.map (fun x -> x.Id + ": " + canonical (Wire.encodeCriterion x)))

        { Address = SpecificationDocument.address d
          Requirements = d.HostFunctions |> List.map requirement
          Sections =
            [ manifest d.Manifest
              { Title = "Portability"
                Lines = [ Portability.describe (Portability.ofDocument d) ] } ]
            @ body b d.Body
            @ section "Functions" functions
            @ section "Host functions" hosts
            @ section "Sources" sources
            @ section "Reference tables" tables
            @ section "Routines" routines
            @ section "Criteria" criteria
            @ [ provenance d.Provenance ] }

    /// The view as text: the content address, then the host-function requirements, then each
    /// section under its title.
    let toText (v: ReadableView) : string =
        [ yield "# modelSpecification " + v.Address
          for r in v.Requirements do
              yield "! " + r
          for s in v.Sections do
              yield ""
              yield "## " + s.Title
              yield! s.Lines ]
        |> String.concat "\n"
