# Versioning

`Fuaran.Modelling`, `Fuaran.Modelling.DialectSeam`, `Fuaran.Modelling.Execution` and, from 0.8.0,
`Fuaran.Modelling.Compute` ship as four packages at **one version**, set once in
[`Directory.Build.props`](Directory.Build.props).

## One version for four packages

They are one contract cut three ways — the manager spine, the extension point in front of it, the
port behind it — and the seam takes a reference on the execution tier so that the registered
`canonical-json-sha256-v1` minting rule has exactly one implementation. Versioning them
independently would produce combinations nobody built or tested, and the failure mode of a wrong
combination is a spec hash that means two different things to two parties who cannot check it.
So they move together, always.

The fourth package, the Compute dialect, joins the same version for the same reason: it implements the
seam, and a dialect certified against one build of the seam's conformance pack and published beside
another is a combination nobody tested. It is the only package here with producers beyond Core
behind it, so its Compute pins are separate properties and move on their own terms
([D45](DECISIONS.md#d45--the-compute-dialect-ships-here-compute-enters-through-it-alone-and-its-spec-hash-is-the-pipeline-hash)):
one per producing repository ([D62](DECISIONS.md#d62--the-compute-pins-are-one-property-per-producing-repository-and-there-are-three)).
`FuaranComputeVersion` carries `Fuaran.Compute.DataFrame`; `FuaranComputeMathVersion` carries the
pinned mathematics (`Fuaran.Compute.Solvers`, `Elementary`, `Distributions`, `LinearAlgebra` and
`Regression`); `FuaranComputeGeometricAlgebraVersion` carries `Fuaran.Compute.GeometricAlgebra` and
`GeometricAlgebraOps`, which only the Fable scope check reads.

## 0.x posture

Pre-1.0, the public surface may still move. What 0.x does **not** license is a silent move:

- **A change to a package's public contract advances `<Version>` in the same commit.** Adding a
  required field to a record, retyping a member, renaming a case, changing what a function refuses
  — each stops a consumer compiling, or worse, changes what it computes.
- **A folder feed keys packages by id and version.** Re-packing an unchanged version overwrites the
  slot in place, so a consumer pinned to it gets one contract or the other depending only on when
  its NuGet cache was last populated — which is not a version at all. Re-packing an unchanged
  version is fine while iterating on an unpublished one; it is never how a contract change ships.
- **Deliberate lag is legitimate, silence is not.** A consumer holding an older pin across a
  breaking change should say why in a comment beside the pin, so the next reader can tell a
  decision from an oversight.

## What counts as a contract change

Everything reachable from a consumer: the op vocabulary and its refusal enumerations, the session
and policy surfaces, the dialect seam's six obligations and its version tag, the execution port's
methods and refusal vocabulary, the mirrored wire records and their canonical encoding, and the
conformance corpora's stable failure codes. The wire mirror and the minting rule are the sharpest
of these — they are what two parties agree on without sharing types.

The seam carries its own version tag alongside the package version, and seam skew is a typed
refusal rather than a load failure. That tag says which seam contract a dialect binds; the package
version says which build it binds against. They are separate questions and both are answered.

They can move differently, and 0.2.0 was the first time they did. The seam went 1.0 → 1.1 — a minor,
because the cross-sibling invariant obligation arrived as a **separate interface** a 1.0 dialect
declines by simply not implementing it, so no conforming dialect broke. The package went 0.1.0 →
0.2.0 for a different reason entirely: the manager's own surface widened in ways a consumer feels
immediately (a new `ExplorationOp` case, a new field on `SpecState`). A dialect author reading only
the seam tag would conclude nothing changed for them, and they would be right; a consumer of the
manager reading only the seam tag would conclude the same, and be wrong. That is why both numbers
exist.

0.3.0 is the same shape read the other way. The package moved — a new `ExplorationOp` case, two new
`Rejection` cases, a new field on `Exploration` and one on `Forest`, each of which stops some
consumer compiling — and the seam did **not**, because nothing in the release asks a dialect for
anything at all. The vintage axis reads diagnostics an executor already carries, under a metric name
supplied as data; there is no seventh obligation and no new interface. A dialect author reading only
the seam tag would conclude nothing changed for them, and this time they would be right.

Two things in 0.3.0 are worth naming because they look like contract changes and are not. A file
move (`BackendRefusal` from `Backend.fs`, `Rejection` from `Ops.fs`, both into `Types.fs`) changes no
name, no namespace and no signature — F# consumers see nothing. And both wire additions are
byte-additive by construction: a record with no replay campaigns, and a forest with no declared
thresholds, encode to exactly the bytes they did at 0.2.0, which the contract pack's byte pins assert
rather than assume.

0.4.0 is 0.3.0's shape a third time, and the reading is the same both ways round. The package
moved — a new `ExplorationOp` case and a new `OpKind`, a new field on `SpecState`, a new field on
`Policy`, a new `Capability` case — and every one of those stops some consumer compiling, which is
the cost a closed algebra charges for growing. The seam did **not** move, because assent asks a
dialect for nothing: a party class is an opaque declared string, exactly as an invariant id is,
and there is no seventh obligation and no new interface. A dialect author reading only the seam tag
would conclude nothing changed for them, and would be right.

The additions to the wire are byte-additive by construction, like the two before them: a state with
no assents, and a policy declaring no party class, encode to exactly the bytes they did at 0.3.1.
The contract pack's byte pins assert it rather than assume it, including the pin on a forest — whose
encoding contains a policy, and which is therefore the place a non-additive policy change would have
surfaced.

0.5.0 breaks the pattern of the three before it, and the way it breaks it is the interesting part.
The package moved a great deal — eight new public types, a new module, thirteen new codec pairs,
five new reads, two new laws — and **nothing existing changed shape at all**: no type gained a case,
no record gained a field, no signature moved. An exhaustive match written against 0.4.0 still
compiles. So the size of a release and its cost to a consumer are independent, which is exactly what
a version number is supposed to distinguish and exactly what "additive" is supposed to mean.

The op vocabulary is untouched, and that is a design statement rather than a coincidence: an
indistinguishability set is a derived read over the folded record, and a derived read is not an act.
Storing one would be a second truth waiting to drift from the evidence it was derived from, and the
declaration that produced it is a question somebody asked rather than something that happened to the
record. Nothing in this release goes into a history.

`Vintage.wereAlternatives` moved from private to public and is the one existing name that changed at
all — a widening, so no consumer breaks. It is deliberate: the new surface is restricted by exactly
that rule, and reaching it through the same function rather than copying it is what keeps one
discipline from silently becoming two. The seam tag is unchanged at 1.1 for the third release
running, because a metric name is an opaque declared string exactly as an invariant id and a party
class are, and no obligation was added.

0.7.0 is the other kind again, and it is worth saying which kind precisely, because its wire change
is the smallest yet and its type change is not small. A diagnostic can now state its unit, and a
gate the unit of its threshold ([D39](DECISIONS.md#d39--a-diagnostic-states-its-unit-beside-its-value-and-a-gate-never-compares-across-units)).
On the wire every addition is omitted when it carries nothing, so every byte 0.6.0 wrote is a byte
0.7.0 writes, which the contract pack's byte pins assert. In the types it is the 0.2.0–0.4.0 shape:
records gained fields (`OutcomeSnapshot.DiagnosticUnits`, `GateRequest.Unit`, `GateVerdict.Unit`, and
their mirrors) and closed unions gained cases (`BackendRefusal.GateUnitMismatch`, the mirror's
`Refusal.GateUnitMismatch`, `Rejection.HistoryCollision`), so a full-literal construction and an
exhaustive match each stop compiling until they are told about them. 0.6.0 is tagged, so this
advances to a minor rather than riding a draft. The seam tag is unchanged at 1.1 for a fourth
release: a unit attaches to a name a dialect already chose, and nothing is asked of a dialect.

The same draft carries the step D39 left open ([D40](DECISIONS.md#d40--a-metric-series-is-compared-in-one-unit-and-a-margin-states-which)):
a margin states its unit, and the vintage axis and indistinguishability compare a metric only in it.
It is the same class of change — fields on `CorrectionThresholds`, `IndistinguishabilityDeclaration`,
`VintageSeries` and `DecisionRecord`, and a case on `IndistinguishabilityReport` — so it rides 0.7.0,
which was not yet tagged, rather than advancing it. Every wire addition is omitted when it carries
nothing, so a record with no units still encodes to the bytes 0.6.0 wrote.

The same release moved the `Fuaran.Core` pins from 0.20.0 to 0.37.0, because the unit algebra first
ships there and the family moves as one version. That raise crossed Core's 0.37.0 removals; each cost
one row of Core's migration table, and none moved a byte the manager writes.

0.8.0 is a draft, opened for a fourth package and for widenings of the manager tier, and the first of
its additions is the package itself: `Fuaran.Modelling.Compute`, the Compute dialect
([D45](DECISIONS.md#d45--the-compute-dialect-ships-here-compute-enters-through-it-alone-and-its-spec-hash-is-the-pipeline-hash)).
It is a new package id, so nothing existing changes shape: no type of the three existing packages
gained a case or a field, no signature moved, and no byte any of them writes changed. What a consumer
of the other three feels is nothing; what a consumer of the new one takes on is the `Fuaran.Compute.*`
packages at `FuaranComputeVersion`, which none of the other three references. The seam tag is
unchanged at 1.1: the Compute dialect implements the six obligations as they stand and declines the
optional seventh. The new corpus, `conformance/compute-fit.json`, is a second document in the existing
format at the existing `corpusVersion`.

The same draft then carries output criteria
([D46](DECISIONS.md#d46--output-criteria-are-recorded-beside-the-fit-pre-registered-with-the-run-and-respected-by-the-set)),
and that change is of the other kind. On the wire it is additive in the now familiar way: every
addition is omitted when it carries nothing, so a record with no output snapshot, no registered
criteria and no removal encodes to the bytes 0.7.0 wrote, which the byte pins assert. In the types it
is not: records gained fields (`SpecState.Outputs`, `Exploration.Criteria`,
`IndistinguishabilitySet.RemovedByCriteria` and `.ReferenceFailures`,
`IndistinguishabilityRecurrence.RemovedByCriteriaIn`) and closed unions gained cases (`ExplorationOp`
and `OpKind` the `Register` and `Score` ops, `Rejection` three refusals), so a full-literal construction
and an exhaustive match each stop compiling until they are told about them. 0.8.0 is not tagged and no
public consumer pins it, so the change rides the draft and does not advance it, exactly as D40 rode
0.7.0. The seam tag moves 1.1 → 1.2, a minor on D14's test: the eighth obligation, output projection,
is a separate optional interface (D28), so every 1.1 dialect — the Compute dialect included, which
declines it — keeps compiling and conforming. Both corpora re-emit with the new tag, and the reference
dialect's gains an `outputs` family.

The same draft then carries the model specification document
([D47](DECISIONS.md#d47--a-model-specification-document-records-what-a-model-needs-and-its-address-is-a-fourth-digest)).
It adds types and functions and changes none: the document, its members and its refusals are new types
in a new file, the contract pack gains a corpus and a law, and no record the decision record writes moves
a byte. Two existing types do change shape: `ReferenceDialect`'s `Mutation` gains a case
(`UnrequiredHostReference`), a closed union an exhaustive match outside this repository would have to be
told about, and the conformance harness reports a new `describe` family. Both ride the draft on the
reasoning above. The seam tag moves 1.2 → 1.3, a minor on D14's test: the ninth obligation, model
description, is a separate optional interface (D28), so every earlier dialect — the Compute dialect
included, which declines it — keeps compiling and conforming. Both dialect corpora re-emit with the new
tag and nothing else, and the document's own corpus, `conformance/specification-document.json`, is new.

The same draft then carries output snapshots and scorecards across the execution wire
([D48](DECISIONS.md#d48--output-snapshots-and-scorecards-cross-the-execution-wire-as-two-observer-families-carried-and-never-judged)),
and in the types that change is breaking. `Fuaran.Modelling.Execution`'s `Document` is a closed union,
and it gained two cases (`OutputSnapshotDoc` and `ScorecardDoc`), so an exhaustive match over it outside
this repository stops compiling until it is told about them. Everything else is new: the mirror types the
two cases carry, their two registered kinds, their encoders and decoders, the four closed output
vocabularies, and ten new reject classes, each a name a reader may now see in a refusal. No existing
record gained a field and no existing wire kind moved a byte; the decision record the manager writes is
untouched. The execution tier's manifest pin (`Conformance.pinnedManifestDigest`) moved in the same
commit, because the specification it snapshots registered the two families. It rides the draft on the
reasoning above. The seam tag is unchanged at 1.3: the execution wire is the port behind the manager, not
the seam in front of it, and nothing is asked of a dialect.

The same draft then carries the bridge's projection of an output record onto those two families
([D49](DECISIONS.md#d49--the-bridge-projects-an-output-record-onto-the-wire-addressed-by-the-fits-wire-key-and-refuses-what-the-wire-cannot-carry)).
It adds and changes nothing else: `Bridge.toWireOutputSnapshot` and `Bridge.toWireScorecard` are new
functions, and `OutputProjectionRefusal`, the closed union they refuse with, is a new type, so no
existing type gained a case or a field, no signature moved, and no byte any writer writes changed. The
execution corpus and its manifest pin are untouched: the projection reproduces the existing output
vectors, it does not add to them. It rides the draft as an addition. The seam tag is unchanged at 1.3.

The same draft then carries the promotion procedure
([D50](DECISIONS.md#d50--promotion-is-a-fork-a-shadow-annotate-and-a-declare-then-assent-and-a-rollback-is-one-more-promotion)).
It adds and changes nothing else: `Promotion`, `ModelLine`, `PromotionRule`, `ShadowDiff` and their records
and refusals are new types in a new file, and the contract pack gains one law, `promotion`. No op kind was
added, so `ExplorationOp`, `OpKind` and every exhaustive match over them are untouched; no existing type
gained a case or a field, no signature moved, and no byte any writer writes changed, because every step of
the procedure is an op the record already encodes. The surface guard reads the change as a contract that
grew. It rides the draft as an addition. The seam tag is unchanged at 1.3: a band reads a dialect's
diagnostics by the names the dialect chose, and nothing is asked of a dialect.

The same draft then carries the front and the recorded pruning
([D51](DECISIONS.md#d51--branch-and-bound-honestly-a-front-over-statistics-and-outputs-and-pruning-as-three-recorded-curation-kinds)),
and in the types that change is breaking. Two closed unions gained cases: `CurationVerdict` four
(`KillByCriterion`, `SetAside`, `BudgetExhausted` and `RemedyReentry`, each carrying its grounds) and
`Rejection` two (`KilledByCriterion` and `RemedyMisdirected`), so an exhaustive match over either outside
this repository stops compiling until it is told about them. `DialectCorpus` gained a field (`Remedies`), so
a full-literal construction of a corpus stops compiling too. `Query.isKilled` now also answers true for a
branch a hard criterion killed, and the fold refuses a move into one that no remedy granted. Everything else
is new: `Selection`, `Pruning`, `Remedies` and their records and refusals in a new file, the grounds records,
`MoveKind`, `PartyAssent.outputTension` and its records, `IRemedyCatalogue`, `RemedyCase`, `Seam.remedies`
and `Seam.remediesFor`, and seven conformance codes. No op kind was added, so `ExplorationOp`, `OpKind` and
the fold order are untouched; on the wire the grounds and the two refusals are new keys and tags, and a
record that carries none of them encodes to the bytes it did. The surface guard reads both packages' change
as breaking: union cases added to `CurationVerdict` and `Rejection`, and a record field added to
`DialectCorpus`. It rides the draft on the reasoning above. The seam tag moves 1.3 → 1.4, a minor on D14's
test: the tenth obligation, the remedy catalogue, is a separate optional interface (D28), so every earlier
dialect — the reference dialect and the Compute dialect included, both of which decline it — keeps compiling
and conforming. Both dialect corpora re-emit with the new tag and nothing else, and the corpus format gains
an optional `remedies` family, omitted when empty.

The same draft then carries the guided record
([D52](DECISIONS.md#d52--the-guided-record-provenance-from-op-to-mandate-to-turn-grants-under-a-fixed-floor-decision-cards-and-the-agreement-rate-by-kind)),
and it is breaking in the types and additive on the wire. Three closed unions gained cases: `ExplorationOp`
four (`Mandate`, `Card`, `Answer` and `Under`), `OpKind` three (`MandateKind`, `CardKind` and `AnswerKind`)
and `Rejection` eleven (`UnknownMandate`, `DuplicateMandate`, `NeverDelegable`, `OutsideGrant`, `Unconfirmed`,
`UnknownCard`, `DuplicateCard`, `MalformedCard`, `CardAlreadyAnswered`, `UnknownOption` and
`UnreasonedAnswer`), so an exhaustive match over any of them outside this repository stops compiling until it
is told about them. `Exploration` gained a field (`Guidance`), so a full-literal construction of a folded
record stops compiling too. Everything else is new: `Grants`, `Provenance`, `GrantPolicy` and `Decisions` and
their records and refusals in two new files, the mandate, card and answer records in the type file,
`Op.actsOn` and `Op.subject`, `Session.submitMandate` and `Session.submitUnder` with their failure unions,
and `Forest.grantEach`, `Forest.cardGroups`, `Forest.batchAnswer` and `Forest.agreement`. `Session.submit`
now appends every node on its parent list; for every op that existed before, that list is the one parent (or
a cherry-pick's two) it always took, so no node id moved, which a byte pin holds beside the pins on an op's
bytes and a folded record's. On the wire the new ops, the `under` key, the four guidance keys on a folded
record and the new refusals are new keys and tags, and a record that carries none of them encodes to the
bytes it did. The surface guard reads the change as breaking: the union cases added to `ExplorationOp`,
`OpKind` and `Rejection`, and the record field added to `Exploration`. It rides the draft on the reasoning
above. The seam tag is unchanged at 1.4: nothing is asked of a dialect, whose move kinds a grant names as
opaque strings. The execution and dialect-seam packages are unchanged.

The same draft then carries registered, validated routines
([D53](DECISIONS.md#d53--a-post-fit-routine-is-a-registered-validated-versioned-entry-in-the-record-and-every-quantity-it-computes-cites-it)),
and it is breaking in the types and additive on the wire. Records gained fields: `Quantity.Routine`,
`Criterion.Routine`, `ScoreRow.Routines`, `OutputRecord.Rescored`, `Exploration.Routines`,
`ModelDescription.Routines` and `SpecificationDocument.Routines`, and in the dialect-seam package
`DialectCorpus.Routines`, so a full-literal construction of any of them stops compiling. Closed unions gained
cases: `ExplorationOp` five (`RegisterRoutine`, `RecordValidation`, `ValidateRoutine`, `RetireRoutine` and
`Rescore`), `OpKind` the five matching kinds, `Rejection` three (`RoutineRefused`, `NothingToRescore` and
`UnreasonedRescore`), `FloorAct` one (`ValidatingRoutine`), `ScoringRefusal` one (`RoutineFindings`),
`DocumentRefusal` two (`RoutineNotRecorded` and `RoutineDisagrees`) and `ReferenceDialect`'s `Mutation` one
(`StrayRoutineOutput`), so an exhaustive match over any of them outside this repository stops compiling until
it is told about them. Everything else is new: `Routines.fs` with the routine types, the register and its
refusals; `Criteria.evaluateUnder` and its readers; `Scoring.routineFindings`, `Scoring.recordFindings` and
`Scoring.rescore`; `DocumentRoutine`; `IRoutineCatalogue`, `RoutineDeclaration` and the `Seam` functions over
it; the routine fixture types and six conformance codes; and the codecs. Two behaviours moved:
`Session.submit` refuses a routine validation submitted by an agent node, and the front and party assent's
output tension read a fit's latest output record rather than its first, which differ only once a fit is
re-scored. On the wire every addition is a new key or tag omitted when it carries nothing, so a record, a
snapshot, a criteria set and a document that cite no routine encode to the bytes they did and a set keeps
its hash, which the byte pins assert. The surface guard is expected to read both packages' change as
breaking: record fields and union cases added. It rides the draft on the reasoning above. The seam tag moves
1.4 → 1.5, a minor on D14's test: the eleventh obligation, the routine catalogue, is a separate optional
interface (D28) refining the eighth without changing it, so every earlier dialect — the Compute dialect
included, which declines it — keeps compiling and conforming. Both dialect corpora re-emit with the new tag;
the reference dialect's gains a `routines` family and its catalogue a `share` quantity, and the document
corpus gains three vectors over a record that now registers one routine. The execution package is
unchanged.

The same draft then carries the recreate check and the readable view
([D54](DECISIONS.md#d54--the-recreate-check-names-every-missing-piece-re-mints-through-the-dialect-and-records-a-format-migration-the-readable-view-is-a-projection-that-judges-nothing)),
and it is additive: no existing record gains a field and no existing union gains a case. Everything is new:
`Recreate.fs` with `RecreateFinding`, `RecreateResult`, `FormatMigration`, `FormatReading`,
`DialectBinding`, `EvaluatorStanding`, `RecreateHost`, `HeldEvaluator`, `InMemoryHost`, `Portability` and
their modules; `ReadableView.fs` with `ViewSection`, `BodyView` and `ReadableView`; and in the dialect-seam
package `IReadableBody`, `Seam.recreating`, `Seam.renderBody`, `Seam.view`, `ReferenceDialect.readable` and
`ReferenceDialect.recreateBinding`, the reference dialect implementing the new interface, `RecreateCase`,
`RecreateCorpus`, the recreate corpus's codec and runner, and eight conformance codes. On the wire nothing
moves: the document keeps version 1 and every member it had, and portability is derived rather than
written. The surface guard is expected to read both packages' change as additive. It rides the draft on
the reasoning above. The seam tag moves 1.5 → 1.6, a minor on D14's test: the twelfth obligation, the
readable body, is a separate optional interface (D28), so every earlier dialect — the Compute dialect
included, which declines it — keeps compiling and conforming. Both dialect corpora re-emit with the new tag
and nothing else, and a fourth corpus, `recreate.json`, joins them. The execution package is unchanged.

The same draft then carries the quantity a scorecard row read
([D56](DECISIONS.md#d56--a-scorecard-row-names-the-quantity-it-read-by-its-address-in-the-snapshot-and-its-unit-as-a-late-member)),
and it is breaking in the types and additive on the wire. `ScoreRow` gained a field (`Quantity`) in both
the manager and the execution package, so a full-literal construction of a row stops compiling; each
package gained a `QuantityRef` record, and `Codec.RejectClass` one class (`scorecardUnitInvalid`), a name a
reader may now see in a refusal. One behaviour moved: `Criteria.evaluate` and `evaluateUnder` now fill the
member wherever a row shows a value, so a card scored by this build writes a `quantity` key a card scored
before it did not, which is why the contract pack's two pins on a scored card moved and the
specification-document corpus re-emits. A row that names nothing encodes to the bytes it did, which a byte
pin asserts. The execution tier's manifest pin moved in the same commit, because the specification it
snapshots added the late member, a vector and a reject class, and no existing vector moved. The surface
guard is expected to read both packages' change as breaking: a record field added. It rides the draft on
the reasoning above. The seam tag is unchanged at 1.6: nothing is asked of a dialect.

The draft closes with the `Fuaran.Core` 0.41.0 → 0.46.0 / `Fuaran.Compute` 0.44.0 → 0.50.1 floor
raise and the execution mirror's `providerRefused` case
([D57](DECISIONS.md#d57--the-080-floor-moves-to-core-0460--compute-0501-as-one-pair-and-the-mirror-carries-providerrefused)).
Raising Core and Compute together lifts the D45 hold so every package here resolves a single
`Fuaran.Core 0.46.0` graph; `Fuaran.Modelling.Compute` replaces its direct
`Fuaran.Compute.LinearAlgebra` reference with `Fuaran.Compute.Regression` (`GlmControl` moved there
in Compute 0.50.1), and no public type or wire byte of `Fuaran.Modelling`, `Fuaran.Modelling.DialectSeam`
or `Fuaran.Modelling.Compute` changes. In `Fuaran.Modelling.Execution`, following the specification's
`providerRefused` case is breaking in the types (`FitOutcome` gained `Refusal: Refusal option`, and
`Refusal` gained `ProviderRefused of reason: string * detail: string`; `Registry.outcomeStatuses`
gained `"refused"`, and `RejectClass` gained `outcomeRefusalMismatch` and
`refusalProviderRefusedMalformed`) and additive on the wire (`refusal` is a late member omitted when
`None`, so every existing outcome and refusal vector keeps its bytes). `Conformance.pinnedManifestDigest`
moves in the same commit. The seam tag stays at 1.6. `0.8.0` is ready to tag.

### `0.9.0` (draft)

The `0.9.0` draft opens past tagged `v0.8.0` with breaking grant-authorization tightening and replay/numerical
soundness hardening
([D58](DECISIONS.md#d58--default-deny-grant-admission-single-use-terms-bound-confirmation-cards-reload-validation-and-numerical-soundness-guards)).
In the types it is breaking: `GrantBreach` gains `NotDelegable of opKind: string`, `Rejection` gains
`MalformedGrant of mandate: MandateId * reason: string`, and `GrantRefusal` gains `InvalidBudget` and
`InvalidExpiry` (with matching wire codecs for `GrantBreach` and `Rejection`). In behaviour it is breaking:
`Grants.needs` is default-deny, confirmation cards are single-use and bound to `Grants.termsDigest` via
`Grants.confirmationAction`, `Replay`/`Score`/`Rescore` are metered against `Budget.Fits`, negative budgets
and non-UTC `AtInstant` expiries are refused, `Session.submitGoverned` refuses `Assent`/`Declare`/`Mandate`/
`Under` in favour of their dedicated entry points, `Session.ofJsonl` enforces `agentValidation`, `Mandate`
anchors to the seed node, and `Criteria`/`Selection`/`Promotion`/`Routines`/`ComputeDialect` guard against
`NaN`/`Infinity`, empty lists, blank fields, unvalidated baseline routines, and non-monotonic timestamps.
The seam tag stays at 1.6. The draft also raises the dependency floor to `Fuaran.Core 0.47.1` and
`Fuaran.Compute 0.51.0` so every package resolves the latest published pair, and moves per-version
changelog prose out of `Directory.Build.props` into this file.

The same draft then carries the execution tier's alignment with the specification's minting and parsing
rules
([D59](DECISIONS.md#d59--align-canonical-json-sha256-v1-253---1-strict-rfc-8259-parsing-64-level-depth-cap-and-fitoutcomerefusal-rules)):
the safe-integer domain is `±(2^53 - 1)`, `Canonical.parse` is strict RFC 8259 with a 64-level depth cap,
`"-0"` is not a canonical `int64`, and an outcome's `refusal` must be `providerRefused`. It is breaking in
behaviour: each tightens what `Fuaran.Modelling.Execution` accepts. It rides the draft on the reasoning
above.

The draft closes with Fable and the `Fuaran.Core 0.48.0` / `Fuaran.Compute 0.53.0` floor
([D60](DECISIONS.md#d60--the-manager-compiles-under-fable-and-the-floor-moves-to-core-0480--compute-0530)).
`Fuaran.Modelling` ships its sources under `fable/`, and its digests go through the substrate's portable
SHA-256, which is byte for byte the platform's; the other three packages stay .NET-only, for the reasons
D60 gives. The Compute dialect refuses an `int64` response, as Compute's `Fit` does. For a consumer of
this repository the change is additive: no type gains a case or a field, no signature moves and no byte
or hash moves. The seam tag stays at 1.6.

Taken together `0.9.0` is a **breaking** release, the minor after `0.8.0`: D58 and D59 each tighten what a
public function accepts, and D58 adds cases to `GrantBreach`, `Rejection` and `GrantRefusal`. `0.9.0` is
ready to tag.

### `0.9.1`

A patch past tagged `v0.9.0`
([D61](DECISIONS.md#d61--a-name-the-manager-means-as-its-own-is-qualified-where-a-substrate-namespace-could-shadow-it-and-a-build-checks-the-fable-scope)).
`0.9.0`'s `fable/` sources did not compile in a Fable project that also referenced `Fuaran.Core.Function`,
because a bare `Capability` resolved to the substrate's type of that name. The manager now names its own
`Capability` in full wherever a file opens `Fuaran.Core`, and a build-only project compiles the sources
against every `Fuaran.Core.*` and `Fuaran.Compute.*` package that ships `fable/`, so the gate catches that
class on .NET. No public type, signature, byte or hash moves; the seam tag stays at 1.6. `0.9.1` is ready
to tag.

### `0.10.0` (draft)

The `0.10.0` draft opens past tagged `v0.9.1` with the refusals an executor decides against its own state
([D64](DECISIONS.md#d64--a-refusal-decided-against-executor-state-is-certified-at-the-executor-with-a-control-beside-it)).
In the types it is additive, and all of it in `Fuaran.Modelling.Execution`: `StatefulVector` and
`ExecutorState` are new, `Conformance` gains `statefulVectors`, `runStateful` and `referenceIn`,
`ReferenceExecutor` gains `createHolding`, `RejectClass` gains `vintageContentRefMismatch` and
`ExecutionCodes` four codes. No existing type gains a case or a field and no signature moves. In behaviour
one thing tightens, which is why this is a minor and not a patch: the reference executor refuses a carried
content ref that is not its own resolution, where it used to prefer its own silently. A consumer that hands
it one now gets `invalidSubmission`. `Conformance.pinnedManifestDigest` moves in the same commit, for two
added vectors; no existing vector, byte or hash moves, and the seam tag stays at 1.6.

The same draft then carries the routine reference across the execution wire
([D65](DECISIONS.md#d65--a-routine-reference-crosses-the-wire-and-its-status-does-not-and-a-row-cites-a-list)),
and in the types that change is breaking. In `Fuaran.Modelling.Execution`, `Quantity` gains `Routine` and
`ScoreRow` gains `Routines`, so a full-literal construction of either stops compiling until it states one:
`None` and `[]` are what every document before it meant. `RoutineRef` is a new type, `Codec` gains
`encodeRoutineRef`, and `RejectClass` gains three classes. On the wire it is additive: both members are
omitted when they carry nothing, so a document that cites no routine keeps its bytes. Two behaviours follow
in the bridge. A record that cites a routine now projects to a document that cites it, and one whose cited
definition hash is not a content address is refused where the citation used to be dropped. `0.10.0` is not
tagged and no public consumer pins it, so the change rides the draft and does not advance it, exactly as
D46 rode 0.8.0. `Conformance.pinnedManifestDigest` moves again, for seven added vectors; no existing
vector, byte or hash moves, and the seam tag stays at 1.6.

The same draft then carries the quantity a criterion kill rests on
([D66](DECISIONS.md#d66--a-kill-by-a-hard-criterion-names-the-quantity-its-row-read-taken-from-the-row-and-never-worked-out)),
and in the types that change is breaking. `CriterionKillGrounds` gains `Quantity: QuantityRef option`, so a
full-literal construction of the grounds stops compiling until it states one, and `None` is what every kill
recorded before it meant. `Contract` gains `criterionKillLaw`, and `Contract.laws` one entry. On the wire it is
additive: `quantity` is a late member of the grounds, omitted when `None`, so a kill already recorded keeps its
bytes and its hash. One behaviour follows: `Pruning.killByCriterion` now fills the member wherever the row
names a quantity, so the op it builds for such a row has a key, and so a content hash, that the same call did
not give before. It rides the draft on the reasoning above. Only `Fuaran.Modelling` changes, and the seam tag
stays at 1.6.

The same draft then certifies every refusal decided against executor state
([D67](DECISIONS.md#d67--every-refusal-decided-against-executor-state-is-certified-and-a-state-may-list-what-the-executor-said-it-held)),
and against `v0.9.1` that is additive, all of it in `Fuaran.Modelling.Execution`. `RejectClass` gains seven
classes and `ReferenceHolding` is a new type. Two shapes this draft introduced change before any tag carries
them: `ExecutorState` gains `Outcomes` and `Refusals`, and `ReferenceExecutor.createHolding` takes a
`ReferenceHolding` where it took a list of outcomes. `0.10.0` is not tagged and no public consumer pins it, so
neither advances it. The reference executor behaves as it did unless it is composed without scoring, which only
`createHolding` can ask for. `Conformance.pinnedManifestDigest` moves again, for seven added vectors; no
existing vector, byte or hash moves, and the seam tag stays at 1.6. A backend certified through
`Conformance.runStateful` is now asked to submit and to score, so one that passed the two earlier vectors may
fail the new ones.

The same draft then has the reference executor refuse a cursor it did not issue
([D68](DECISIONS.md#d68--the-reference-executor-keeps-the-cursors-it-issued-and-reads-a-cursor-by-nothing-else)).
No type or signature changes. In behaviour one thing tightens, in `Fuaran.Modelling.Execution` alone: a cursor a
caller built over a key it knew was paged from, and is now refused as `invalidQuery`. A cursor the executor
issued pages as it did, and only there: one kept from an earlier instance is refused until the new one issues it.
`Conformance.pinnedManifestDigest` moves again, for one added vector; no existing vector, byte or hash moves, and the seam tag stays at 1.6. A
backend that pages from any cursor it can decode passed `Conformance.runStateful` before, and fails it now.

The same draft then follows the specification's rule for an unknown row count
([D69](DECISIONS.md#d69--an-unknown-row-count-contradicts-nothing-and-the-specification-says-so)). It is
additive, and all of it in `Fuaran.Modelling.Execution`: no type or signature changes, and the reference executor
accepts and refuses what it did. Only the wording of its content-ref refusal changes, which now gives each side's
format, hash and row count. `Conformance.pinnedManifestDigest` moves again, for one added vector; no existing
vector, byte or hash moves, and the seam tag stays at 1.6. A backend that compares the hash alone, or that refuses
a `null` row count beside a known one, passed `Conformance.runStateful` before, and fails it now.

The same draft then holds a routine's definition hash to a content address from registration
([D70](DECISIONS.md#d70--a-routines-definition-hash-is-a-content-address-from-registration-and-an-older-record-still-replays)),
and in behaviour that is breaking. In `Fuaran.Modelling`, `Routines.register` and `Session.submit` refuse a new
registration whose hash is not `sha256:` and 64 lowercase hex digits, as `MalformedRoutine`, where any hash that
was not blank passed. In `Fuaran.Modelling.Execution`, `Registry.isContentAddress` accepts that form alone, so
`Codec` refuses a `specHash` or a cited `definitionHash` that names another algorithm or is not 64 digits long.
In the types it is additive: `Routines` gains `isContentAddress`, `Contract` gains `routineAddressLaw`, and
`Contract.laws` one entry. A record that already holds another form loads, folds and replays to the same bytes
and hashes, and its routine may be the predecessor of a new version. A host that rebuilds a session by submitting
such a record's ops again is refused, and loads it with `Session.ofJsonl` instead. `0.10.0` is not tagged and no
public consumer pins it, so the change rides the draft. `Conformance.pinnedManifestDigest` does not move, and the
seam tag stays at 1.6.

The same draft then refuses a hash that is not a content address in every member the specification types as one
([D71](DECISIONS.md#d71--every-member-the-schemas-type-as-a-content-address-is-refused-in-any-other-form-under-a-class-of-its-own)),
and in behaviour that is breaking, all of it in `Fuaran.Modelling.Execution`. `Codec` read any string as a
`contentRef.hash`, a composite key's `specHash`, an `artifactRef.contentHash`, an entry of a query's `specHashes`
and a score request's `artifactKeyHash`, and now refuses each unless it is `sha256:` and 64 lowercase hex digits.
A query and a score request also hold a carried `contentRef` to the rules it has elsewhere, its `format` included.
`ReferenceExecutor` and `Bridge` ask the codec, so they refuse the same: a score request with a malformed key is
`invalidSubmission` where it was `notFound`. In the types it is additive: `RejectClass` gains five classes and
`Codec` gains `validateCompositeKey`. A document that validates against the schemas reads as it did. `0.10.0` is
not tagged and no public consumer pins it, so the change rides the draft. `Conformance.pinnedManifestDigest` moves
again, for eight added vectors; no existing vector, byte or hash moves, and the seam tag stays at 1.6.

The same draft then has the dialect conformance pack hold a declared routine to the rule registration has
([D72](DECISIONS.md#d72--the-conformance-pack-asks-registrations-rule-of-every-declared-routine-and-the-seam-leaves-it-to-the-session)).
It is additive, and all of it in `Fuaran.Modelling.DialectSeam`: `Codes` gains `routineUnaddressed`
(`DIALECT-ROUTINE-UNADDRESSED`), no existing code changes meaning, and no signature moves. A run over a dialect
that declares routines reports one check more. A dialect that declares a routine under a bare digest, and ships no
routine fixture, passed `Conformance.certify` before, and fails it now; a host refuses the same routine at
registration already (D70). `Seam.registerRoutine` behaves as it did. No corpus, byte or hash moves, and the seam
tag stays at 1.6.

The same draft then ties a cursor to the query it was issued for
([D73](DECISIONS.md#d73--a-cursor-belongs-to-the-query-it-was-issued-for-and-the-limit-is-not-part-of-the-query)),
all of it in `Fuaran.Modelling.Execution`. In behaviour one thing tightens: the reference executor paged any query
from any cursor it had issued, and now refuses one issued for another query as `invalidQuery`, for outcomes and for
artifacts. Another `limit` is not another query. The text of its cursors changes, which a caller never reads. In the
types, `ExecutorState` gains `Queries`, a shape this draft introduced, so against `v0.9.1` no type changes. `0.10.0`
is not tagged and no public consumer pins it, so the change rides the draft. `Conformance.pinnedManifestDigest` moves
again, for one added vector and one corrected fixture, `registry-query/page-units`; no other vector, byte or hash
moves, and the seam tag stays at 1.6. A backend that pages any query from a cursor it issued passed
`Conformance.runStateful` before, and fails it now.

The same draft then follows the specification's rule for whose content ref enters a fit's key
([D74](DECISIONS.md#d74--a-fit-is-keyed-by-the-executors-own-resolution-of-its-vintage-and-a-vector-can-ask-for-a-key)),
all of it in `Fuaran.Modelling.Execution`. No key the reference executor produces changes: it already keyed a fit by
its own resolution. Against `v0.9.1` the types are additive: `StatefulAnswer` is new and `ExecutionCodes` gains
`stateKeyDrift` (`EXEC-STATE-KEY-DRIFT`). One shape this draft introduced changes before any tag carries it:
`StatefulVector` states the `Answer` it requires, a refusal or a key, where it stated a `Refusal`. `0.10.0` is not
tagged and no public consumer pins it, so the change rides the draft. `Conformance.pinnedManifestDigest` moves again,
for four added entries; no existing vector, byte or hash moves, and the seam tag stays at 1.6. A backend that keys a
fit by the ref it was handed passed `Conformance.runStateful` before, and fails it now.

## 1.0

1.0 is a statement that the surfaces above will only grow within a major version. It is not implied
by the library working.

## Publishing

`pwsh ./pack-all.ps1` packs all four at the current version into a local folder feed
(`-Feed <path>` to choose one). Release publication is a separate, deliberate act: a `v*` tag that
names the `<Version>` in `Directory.Build.props`. The publish workflow refuses a tag that disagrees,
sweeps the publication boundary over the head and the history, runs the gate, packs the four
packages as one version and pushes them to nuget.org. A push to a branch publishes nothing.

A new package id is a new registry entry. Trusted Publishing's policy names a package glob, so the
fourth id is covered by the policy that covers the other three only if that glob is
`Fuaran.Modelling.*`; confirm it before the first tag that carries it.
