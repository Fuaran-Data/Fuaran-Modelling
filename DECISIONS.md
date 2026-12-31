# Decisions

Design decisions that shaped `Fuaran.Modelling`, and the reasoning that would have to change for
them to be revisited. A decision without its reason is a rule nobody can safely break.

## D1 — The spec payload is opaque, without exception

The manager stores `SpecPayload.Body` as text and never parses it. No validation, no
interpretation, no "just this once" peek to make an error message nicer.

The moment the manager can read a payload, it acquires an opinion about what a valid model is — and
then every dialect must satisfy that opinion, which is the coupling the seam exists to prevent. The
line is only load-bearing while it is absolute.

Consequence: `SpecHash` is carried, never re-derived. Re-deriving it would require knowing the
payload's canonical form, which is dialect knowledge by definition. The submitter mints it; the
manager compares it.

## D2 — Kill is a verdict, not a deletion

`CurationVerdict.Kill` marks a branch abandoned. Nothing in this library removes a state from an
exploration, and no operation is available that would.

An abandoned branch is informative *because* it was abandoned; the reason recorded against it is
the most reusable thing in the record. Deleting it throws away the finding and invites the next
person to rediscover it. This is also why `CurationRecord.Reason` is required by shape rather than
by validation — a verdict with no reason teaches nothing, and a field that can be omitted will be.

Consequence: a killed branch cannot be extended (`KilledState`). Reviving it is a deliberate
re-curation, which is itself recorded, so the sequence keep→kill→keep survives as history.

## D3 — Curation is a log, not a field

`SpecState.Curations` is an ordered list; `Query.currentVerdict` derives the current one.

A single mutable verdict field loses exactly the interesting part: that someone killed a branch and
then changed their mind. The current verdict is a cheap derivation; the sequence is not
recoverable once discarded.

## D4 — Outcome snapshots live in the decision record

A fit outcome is annotated onto the branch it belongs to, carrying its own composite key,
diagnostics and gate verdicts.

Two reasons, and the second is the one that matters. First: analysis is then offline — no path that
reads the evidence base needs a live execution backend, so meta-analysis over the exploration has
no runtime dependency on anything. Second: the record stays *re-derivable*. The snapshot is not the
authoritative execution record — whatever ran the fit still owns that — but the composite key names
it precisely, so the two can be reconciled at any later point without either side holding a
reference to the other's types.

Consequence: the same fit cannot be annotated twice onto one state (`DuplicateOutcome`). A silently
doubled outcome is a corrupted evidence base, and the composite key is exactly the thing that makes
the duplicate detectable.

## D5 — Every component of the composite key is a string

`CompositeKey` is five strings. None of them is typed to a producer's own model of a dataset, a
seed, or a provider.

The key exists so that two records on opposite sides of a wire can name the same fit with **zero
type sharing**. A typed component would import the producer's model into the manager and defeat
that in a single field.

## D6 — Policy is default-deny, with no wildcard

`Policy.granted` unions grants from active objectives whose directives name the subject *exactly*.
There is no pattern language, no `*` subject, and no "allow unless denied" branch.

A pattern is how a default-deny table quietly becomes a default-allow one — usually at the moment
someone is in a hurry. The expensive failure mode is an automated explorer doing something nobody
authorised, and the only structural defence is a table that must be extended to say yes.

Consequence: `Policy.empty` is the correct starting point, not a degenerate one; and the
`default-deny` law checks the *whole* capability space, not a sample, because the capability that
leaks is the one nobody thought to test.

## D7 — Submitting a fit is a separate capability from recording an outcome

`MaySubmitFit` is not `MayEmit AnnotateKind`.

Spending real compute and writing down a result someone else obtained are different acts with
different blast radii. Collapsing them means a subject trusted to file results is also trusted to
run them.

Process policy stops here. Cost and quota belong to whatever executes the fit, enforced on every
submitter alike — a governed automated exploration passes through both gates, and neither side
implements the other's.

## D8 — Refusals are enumerable data that name the alternatives

Every refusal in the library is a closed union: `Rejection`, `PolicyRefusal`, `BackendRefusal`.
`PolicyRefusal` additionally carries `Allowed` — everything the subject *may* do.

A caller deciding whether to wait, narrow its scope, or ask a human cannot branch on prose. A
refusal that does not enumerate alternatives leaves the caller with nothing but a retry, and that is
a bug in the refusal rather than in the caller.

## D9 — An op attaches to the node that last touched its target

Not to the session's cursor. This is what makes the history branch in the same shape the exploration
does: two forks off one state genuinely fork the DAG, and a curation on one branch extends that
branch's line and no other.

The payoff is line-local replay. Replaying to a line's head yields the exploration as it stood on
that line, so an abandoned branch costs the branch beside it nothing — which is the property that
makes exploration cheap, stated as a claim about replay, and therefore checkable as one.

Within a line every node has exactly one parent and one child, so the topological order is forced
and replay is deterministic without qualification.

## D10 — A cherry-pick is recorded as a merge

`CherryPick` appends a node with *two* parents: the target's line and the source's.

Recording it as a plain child of the target would leave the source a dangling label — the resulting
line could not see where the idea came from, and replaying it would fail on a state that is not in
its closure. A cherry-pick genuinely joins two lines, and the history should say so.

Consequence: `Query.path` still follows the parent lineage (target-ward), while the replayed line's
closure includes the source branch. Those are two different questions and they get two different
answers.

## D11 — The reducer is total, pure, and reads no clock

`Reducer.apply` returns `Result<Exploration, Rejection>`. It throws nothing, generates no ids, and
reads no ambient state. Timestamps and ids are supplied by the caller.

An ambient clock or id generator is the one thing that would make an otherwise-deterministic record
irreproducible — and a caller-supplied timestamp is also a timestamp a test can assert on. Every
determinism property in the contract pack rests on this.

## D12 — The conformance machinery ships in the library, not only in the tests

`Contract` is public: the codecs, the fixture corpus, the byte pins, the laws.

A conformance suite that lives in a repo's tests certifies that repo. This library is a substrate
other people build dialects and hosts on, so its contract has to be executable by *them* — which
means shipping it.

The byte pins are hand-written literals for the same reason. A round-trip test passes happily when
encoder and decoder move together; only a literal notices that the bytes on the wire are no longer
the bytes they were.

## D13 — The execution port is one method

`IExecutionBackend.Submit`, and nothing else, until something needs more.

The port's job at this stage is to prove the seam is real — that the manager can be developed,
tested and reasoned about with no executor present. A wider port speculatively shaped around one
imagined implementation would be harder to satisfy and no better understood. Batch submission is a
list of these; scoring, artifact query and dataset re-derivation grow behind the same seam.

`ReferenceBackend` is part of the decision, not a test fixture: a seam whose refusal path is never
exercised is a seam whose refusal path does not work, which is why `ReferenceBackend.refusing`
ships beside it.

## D14 — The dialect seam is versioned, and skew is a refusal rather than a bug

`DialectIdentity.TargetsSeam` declares the seam contract a dialect was written against.
`SeamVersion.check` admits the same major with a minor no newer than the host's, and refuses
anything else as `MajorSkew` or `NewerMinor`.

A seam only a handful of people implement can be iterated freely; a public one cannot be retrofitted
with a version after the fact, because the dialects that would need it are the ones already written.
The cost of declaring it on day one is one field.

Skew is deliberately not modelled as a failure: a dialect targeting a seam this build does not
implement is not broken, it is *not applicable*, and the caller's move is to obtain a different build
rather than to fix anything. That is why it is a separate refusal type from every validator finding,
and why `Seam.project` checks it before projecting — a dialect this host cannot run must never
produce a payload that is then stored under a contract nobody implements.

## D15 — A projector refuses exactly when validation blocks

Not less, not more. A spec with a blocking finding must not project; a spec with only advisory
findings must.

This equivalence is what everything downstream rests on. The manager cannot read a payload, so it
cannot check that the spec behind one was valid; what it can rely on is that a payload EXISTS only
where the dialect said the spec was valid. Weaken it in either direction and that inference is gone —
a lenient projector mints payloads for specs their own dialect rejects, and an over-strict one makes
"valid" mean something no caller can predict.

Consequence: `Severity` has two levels and will not gain a third. A third level would have no answer
to "does this project?", which is the only question the seam asks of a finding.

## D16 — Minting is a shared rule declared by identifier, not a per-dialect invention

`Minting` implements one canonicalisation — parse, re-serialise with every object's members ordered
ordinally ascending, digest with SHA-256 as a content address — and `DialectIdentity` records which
rule a dialect used.

The property that matters is not local: two submitters that agree on a specification must mint the
same hash, or the composite key joins two records that were never the same fit. Nothing downstream
can check that they did — a payload is opaque, so nobody else has a canonicalisation for its interior
— so agreement has to come from a shared rule rather than from verification. A dialect that invents
its own rule for no reason interoperates with nobody, and finds out much later.

The identifier is a field rather than an assumption so the rule can rotate: identities minted under
an earlier rule stay valid and stay distinguishable, because the identifier travels with the hash.

Consequence: `Mint` is a member of the interface in its own right, so the relationship between it and
`Project` is checkable. A hash that is not the minting rule applied to the payload bytes names
nothing.

## D17 — An importer reports residue; silence is the failure mode

`ImportOutcome` carries the typed spec AND everything the import did not bring across.

The residue report is the entire difference between an importer and a parser. A document written for
another tool contains terms a dialect does not model; dropping them silently produces a spec that
looks complete and is not, and the person who finds out is whoever compares the result to the
original months later. Model what you can, and name the rest.

Consequence: `Residue.Path` and `Residue.Term` are contract and are pinned by the corpus;
`Residue.Detail` is for a human and deliberately is not. And residue is distinguished from
`ImportFailure` by kind rather than degree — residue is a successful import that left something
behind, a failure is no import at all.

## D18 — The conformance corpus pins what a dialect PRODUCES, and ships mutants

Every fixture records an observed value. Where the expectation is a claim — which findings a document
produces, what an importer must report, what a pack must do — it is written by hand; where it is
transcription — canonical bytes, hashes — it is generated, and the committed file is compared against
a fresh emission byte for byte.

A corpus of intentions passes against an implementation doing something else entirely. A corpus
generated wholesale agrees with any implementation, including a wrong one. The split keeps each half
honest against the other's failure mode.

The mutants are the other half of the same argument. A harness that has only ever been seen to pass
certifies nothing — every check in it might be asking a question no implementation can fail. So
`ReferenceDialect.mutant` ships eight deliberate defects, each breaking one obligation and named for
the code that must catch it, and they ship in the library rather than in this repo's tests because
the people who most need to see a harness fail are the ones writing the next dialect.

Consequence: two checks are synthesised by the harness rather than taken from fixtures — the
undeclared-pack-kind probe and the hash-discrimination check over what the dialect actually produced.
A dialect must not be able to satisfy an obligation by declining to write the fixture that would have
caught it.

## D19 — The reference dialect must never become useful

It describes a linear form and computes nothing about data. There is no numerical method in it, and
there must never be one.

A reference implementation exists to keep a seam honest — to be the second dialect that proves the
first one is not the contract. The moment it becomes useful, people use it, and a contract fixture
acquires users, a compatibility surface, and a reason not to change when the seam should. Its
uselessness is the feature; a test asserts that nothing estimated crosses its wire.

## D20 — A pack of an undeclared kind is refused, never ignored

`ApplyPack` returns `UnknownPackKind`, enumerating the kinds the dialect does declare.

A pack that silently does nothing is indistinguishable from one that worked. The difference surfaces
much later, as a fit whose parameters nobody can account for — and by then the pack, the spec and the
outcome have all been recorded as if they agreed.

## D21 — The Layer-2 port absorbs the one-method backend; the narrow seam survives as its projection

`IModelExecutionBackend` is the manager's entire backend-facing surface: submit fits, read
outcomes, resolve a vintage, score, query artifacts, request a re-vintage. `IExecutionBackend`
(D13) is **not** deleted and **not** reimplemented beside it — it is DERIVED from the port by
`Bridge.asExecutionBackend`.

The alternative was a second submission path, and that is the thing worth refusing. Two ports
into one decision record means two places an outcome can be annotated from, and the second one
is always the one that skips a rule — here, the composite-key recomputation and the typed
refusal mapping. Deriving the narrow seam instead means there is exactly one route from a
manager fit to an execution record, and adding another would require deleting the sentence that
says so.

D13's reasoning is not overturned, it is completed. It said the port's job at that stage was to
prove the seam was real, and that a wider port shaped around one imagined implementation would
be harder to satisfy and no better understood. What changed is that the port is no longer
imagined: it is a pinned mirror of a published wire specification with an executable corpus, so
its width is a fact to be matched rather than a guess to be made.

Consequence: the projection requires an executor that registers synchronously, because the
manager's seam answers a submission with an outcome and the wire's answers it with a receipt. An
asynchronous executor is consumed through the wide port directly, where the receipt IS the
answer and outcomes are collected by querying. That is stated at the projection rather than
worked around, because submission is not completion and a seam that pretended otherwise would
make long-running work unrecoverable across a restart.

`ReferenceBackend` (D13) and `ReferenceExecutor` are likewise not rivals: the first is the
manager-tier fixture the contract pack certifies against, the second is the wire-tier executor.
They answer different questions, and only the second is reachable from a manager fit.

## D22 — The mirror tier is FSharp.Core and the BCL, and carries its own codec

Nothing above `Bridge.fs` opens the substrate's own wire model, and a test asserts it.

This looks like duplication and is not. The interface's canonical encoding differs from the
substrate's in four ways, each of which would have been a silent, hash-changing divergence: a
record's members are in DECLARATION order rather than sorted; JSON's short escapes are used
where they exist rather than `\u00xx` for every control character; real numbers follow the
ECMAScript `Number::toString` layout rather than the .NET round-trip one (`1e-7` against
`1E-07`); and an absent optional is REQUIRED to be `null`, which the substrate's model cannot
express at all.

Every one of those is invisible until a digest disagrees across two parties, at which point
nothing in either record says why. A mirror that borrows another wire model's conventions is not
a mirror, it is a translation, and translations drift silently. The cost is one small codec; the
alternative is a class of failure with no diagnosis.

Consequence: the minting rule of the interface is implemented here rather than reused from the
dialect seam. ~~and the two are certified independently — the dialect seam's against its own
corpus, this one's against the specification's `spec-hash` family. They implement the same
registered algorithm, and the corpus is the arbiter of whether they agree.~~ **Superseded by
[D25](#d25--one-implementation-of-a-registered-algorithm-and-a-gate-that-drives-both-tiers-over-it):
the second implementation is gone.** The struck sentence was right about the direction of reuse and
wrong about what followed from it — "certified independently against different corpora" is not a
statement that two implementations agree, and the two did not. Left visible rather than rewritten,
because the error is instructive: it reads as a plan and is actually an absence.

## D23 — Drift is a build gate, not a note

The mirror pins the digest of the corpus manifest it was taken against, and the pin is checked
on every run alongside the vectors themselves.

The two catch different things and neither subsumes the other. The vectors catch a mirror that
re-pinned without re-reading. The pin catches what the vectors structurally cannot: a
specification can move in ways this mirror still happens to satisfy, and "still passes" is not
the same statement as "still current". A new family, a new vector, a changed description — the
pin fires, and a human decides what it means.

The remedy is never to advance the constant on its own. Read what changed, bring the mirror to
it, re-run the vectors, re-pin in the same commit. A pin advanced by itself is a snapshot that
has stopped being one.

Consequence: the corpus is reached by relative path and its ABSENCE IS A FAILURE, loudly. There
is no skip and there must never be one — a drift check that quietly does nothing when it cannot
find what it is checking against leaves the build green, and everybody reads that as "the mirror
is current", which is exactly the statement it is no longer making.

## D24 — The manager's refusal vocabulary is narrowed at the bridge, not widened at the core

Four wire refusal classes map onto the manager's closed union exactly; the rest arrive as a
policy refusal whose rule NAMES the wire class they came from.

Widening `BackendRefusal` to cover all fifteen would be a breaking change to a contract that
ships, and would import the wire's vocabulary into a type whose whole purpose is to be
independent of it. Narrowing at the bridge keeps the class as data — in a string a caller can
still branch on — and keeps the loss visible at the one place that performed it.

The honest cost: a caller of the manager's seam cannot distinguish `forbidden` from `notFound`
without reading the rule string. A caller that needs to consumes the port directly, which is
where the full vocabulary lives and always was.

## D25 — One implementation of a registered algorithm, and a gate that drives both tiers over it

`canonical-json-sha256-v1` is implemented ONCE, in `Fuaran.Modelling.Execution.Minting`. The dialect
seam reaches it (`DialectSeam` takes a project reference on `Execution`) rather than carrying a rule
of its own; what remains seam-side is `Seam.mintTotal`, the totalisation that makes `IDialect.Mint`
answerable for arbitrary bytes, which the wire specification has no shape for.

The direction is one-way and deliberate. The mirror knows nothing of the seam, so the tier that owns
the wire's rules stays the tier that states them, and a dialect author who mints is reading the same
bytes the specification's own `spec-hash` vectors certify.

[D22](#d22--the-mirror-tier-is-fsharpcore-and-the-bcl-and-carries-its-own-codec) had left two
implementations standing and expected the corpus to arbitrate between them. It could not: they were
certified against *different* corpora, so nothing ever compared them, and they disagreed on three
whole classes of document. The seam's rule was built on the substrate's own canonical-JSON discipline,
which agrees with the registered one on flat documents of strings and small integers — which is
exactly what the seam's own corpus contains — and diverges on:

* **control characters** — §3.1 rule 6 uses JSON's short escapes where they exist, so a tab is
  written backslash-t; the substrate's rule writes every control character in the six-character u00xx
  form instead;
* **real numbers** — the ECMAScript `Number::toString` layout against .NET's round-trip one, so
  `1e-7` against `1E-07`, and every hash containing a real number differed;
* **`null`** — the substrate's value model cannot represent it at all, so a specification carrying a
  null member fell out of the rule's domain entirely and minted under the `raw:` fallback while
  still declaring `canonical-json-sha256-v1`.

None of that is detectable downstream. §4.2 rule 2 forbids every party that receives a `specHash`
from checking it, so a divergence between two minters does not fail anywhere — it surfaces, much
later, as a composite-key join that silently misses, with nothing in either record saying why. Two
implementations of a *registered identifier* are therefore not a redundancy to be reconciled at
leisure; the identifier is a promise that anyone declaring it mints the same bytes, and a second
implementation is a second promise nobody is watching.

Consequence: a gate, because deleting the second implementation is only true today. The tests drive
BOTH entry points — the mirror's `Minting`, and the seam's obligation reached through `IDialect.Mint`
exactly as a dialect author reaches it — over every `spec-hash` vector (canonical intermediate byte
for byte, digest hash for hash, the submitter-profile reject included) and over several hundred
randomly generated documents that reach the corners the rule is written about. The generated half
earns its place: it is what found the `null` divergence, which no fixture in either corpus contained.

Consequence: the reject vector's obligation stays where §4.2 rule 2 puts it. The gate asserts both
that `Submitter.checkMinting` catches it AND that `Codec.read` does *not* — a reader that quietly
started checking a hash it was handed would be a conformance defect that looks like diligence.

## D26 — A forest shares a process, never a position, so there is no cross-sibling op

`Forest` names sibling explorations and holds one `Policy`. It holds no exploration, and no op in
the vocabulary carries a sibling id or a forest id.

Statistical pooling shares strength through the parameter space, which entangles the units it
pools; the substitute here shares it through the *decision* space — every sibling keeps its own
DAG, its own branches and its own curation, and what is common is the process applied to each of
them independently. That distinction only survives if it is structural. A forest-level op would be
the one construct able to change two records from one place, and once it exists every later feature
has an obvious home in it; the guarantee then rests on nobody using it that way, which is not a
guarantee.

Consequence: every forest function takes the folded records as an argument and returns an answer,
never a changed record. Consequence: a divergence declaration is an ordinary op on ONE sibling
(D27). Consequence: a forest is *declared* rather than folded — there is no forest op stream,
because there is no forest op, so changing a forest is re-declaring it and the artefact a host
stores is `Wire.renderForest`.

A test pins it directly rather than trusting the prose: a sibling's history folded alone is
byte-identical to the same sibling's history folded beside two others, and no op field's name
mentions a sibling or a forest.

## D27 — A divergence is declared on the branch that departs, and downgrades a finding rather than deleting it

`Declare` attaches a `DivergenceDeclaration` to a `StateId`. `Forest.assess` reads the declarations
standing on the siblings a finding names, and marks the finding `Downgraded` — still present, still
listed, with the justification and the declarer attached.

Two halves, and each is load-bearing.

**Why on a state.** A declaration recorded forest-side would be a second place a sibling's position
can be changed from, which D26 exists to prevent. Recorded as an op it is line-local: it hangs off
that branch's own history, replays with it, is attributed to whoever emitted it, and cannot be
edited away without the op stream saying so. Consistency here is *governed, not dogmatic* — the
mechanism has to make a justified departure cheap to record and impossible to record invisibly.

**Why downgrade rather than delete.** The attractive bug is to filter a justified finding out of the
report: it makes the report shorter and every reviewer happier, and it sets the price of a
divergence to zero. "Permitted but priced" means the finding stays on the books with the argument
beside it, so a reader sees both what diverged and what was said for it, and so a forest with twenty
justified divergences reads as twenty priced divergences rather than as a coherent forest.
`Contract.divergenceDowngradeLaw` checks it executably for exactly that reason.

Consequence: `Standing` has two levels and will not gain a third. Either something accounts for a
divergence or nothing does; a "partly accounted" level would describe the ordinary case — the
divergent sibling declares, the sibling it diverges *from* has nothing to declare — as a
half-failure. `AssessedFinding.Undeclared` carries the finer information without pretending it is a
verdict.

Consequence: declaration is a LOG, like curation (D3), not a field. A restated justification is two
acts and the sequence is the interesting part.

Consequence: the unknown-invariant refusal is a gate ahead of the fold, not a rule inside it. The
fold cannot know the invariant vocabulary — it is dialect knowledge, exactly as a payload's interior
is — so `Forest.declareDivergence` checks it against the comparator set the caller supplies. It
matters because a declaration against a misspelled id folds perfectly, reads in the record exactly
like one that works, and protects nothing.

## D28 — An optional seam obligation is a separate interface, or it is not optional

The invariant comparators are `IInvariantComparators`, discovered by type test, and NOT a member on
`IDialect`. `SeamVersion.current` moved to 1.1.

D14's only test for major-versus-minor is whether a change would break a conforming dialect. A new
member on `IDialect` breaks every one of them — an interface implementation is exhaustive, so the
size of the member is irrelevant and every existing dialect stops compiling. That would have made
the invariant obligation a MAJOR seam change, for a feature most dialects will never use.

A separate interface makes the same capability additive: a 1.0 dialect keeps compiling, keeps
conforming, and keeps honestly declaring `TargetsSeam = 1.0`. `Seam.invariants` returns the empty
list both for a dialect that declines the obligation and for one that implements it and declares
nothing, and those two cases are deliberately indistinguishable to a caller — an optional obligation
a host could tell had been *declined* invites the host to treat declining as a defect, at which
point it is not optional.

Consequence: the interface is not generic in `'Spec`. A comparator reads projected payloads and
imports them into its own trees on its own side of the seam, so the spec type is not needed, and a
non-generic interface is one a host can type-test without knowing which dialect it holds.

Consequence: the corpus's `invariants` family is optional in both directions — omitted from the
document when empty, decoded as empty when absent — so an existing corpus re-emits byte-identically
and a dialect declaring no invariants sees no change at all. The harness still emits a PASSING check
naming the family, because a silently-skipped family reads exactly like one nobody authored.

## D29 — Recurrence names what was chosen, and the naming is enforced

`ChosenRecurrence` counts `ChosenIn` / `SetAsideIn` / `UncuratedIn` / `AbsentIn`. No field is a
score, a rank, or a significance, and `Contract.recurrenceVocabularyLaw` fails the contract pack if
one becomes so.

A branch DAG is a human-guided walk, not a designed experiment. The branches that exist are the ones
somebody thought worth trying and the ones kept are the ones somebody preferred, so a count over
them is a record of choices and is biased by exactly the process it is measuring. It will not
support a claim about what is better no matter how many siblings it spans — what would license that
is an out-of-time record, which this is not.

The rule is enforced rather than described because the failure is a rename made in good faith. A
later reader tidying "ChosenIn" to something "clearer" is one edit away from a field a reader will
take as a verdict, and nothing else in the build would notice. The law is reflective over the
record's own fields, so a field added later is covered without anybody remembering to extend a list.

`Forest.describeRecurrence` is in the library for the same reason: the rendered sentence states what
the number is *and* what it is not, and a caller writing that line itself is where "best" appears.
The description is therefore the one place the banned vocabulary is allowed — it has to be able to
say "not what is better".

## D30 — A replay is an op-recorded act, and its evidence enters by the ordinary annotate path

`Replay` records a `ReplayReceipt` — which vintage, which branches, what landed under what key, what
was refused and why, by whom and when. It carries no outcome. Every snapshot a campaign gathers
reaches its branch through an ordinary `Annotate` op, one at a time.

The alternative shape — one op carrying the campaign's snapshots — was the obvious one and is the
one to refuse, for the reason [D21](#d21--the-layer-2-port-absorbs-the-one-method-backend-the-narrow-seam-survives-as-its-projection)
gives about ports. A second way for an outcome to enter a decision record is always the way that
eventually skips a rule, and here the rule is the duplicate-outcome guard — the only thing standing
between a campaign run twice and a doubled evidence base. Separating the act from the evidence means
running it twice is not an error at all: the second run's annotations are refused per branch, the
receipt records that honestly, and the record is unchanged.

**Why one op names many branches.** A campaign spans branches, which is ordinary; nothing here spans
siblings, which is the line [D26](#d26--a-forest-shares-a-process-never-a-position-so-there-is-no-cross-sibling-op)
draws. The receipt therefore anchors at the session cursor and claims no branch's mark, so replaying
a branch's line yields that branch's own evidence — line-local, because each annotation is — and not
the bookkeeping of the campaign that gathered it. Anchoring it into one participant's line would put
a fact about ten branches inside the closure of one and leave it out of the other nine.

Consequence: the fold checks the ACCOUNT rather than the evidence. Every branch a receipt names must
exist, the id must be fresh, and `Landed` and `Refused` must partition `Requested` exactly
(`IncompleteReplay`) — the same failure the execution port's own receipt is shaped to prevent, one
layer up, where the fold can simply refuse it.

Consequence: `BackendRefusal` and `Rejection` moved into `Types.fs`. A per-branch `ReplayRefusal`
names one or the other, and the receipt is part of the folded record, so both vocabularies have to be
declared before the record is. Same names, same namespace, no consumer difference — recorded because
a reader diffing the tree will see the move and should not have to guess why.

Consequence: there is no manager-tier replay loop over the narrow one-fit backend, and there must not
be one. The campaign runs through the port (`Bridge.replayOnto`), where the batch shape the interface
was widened for is finally the thing being used.

## D31 — A replay moves one component of the composite key, and the seed is the baseline's

`ReplayCampaign.expectedKey` is a one-field record update: the replayed fit's key is the baseline's
with `DatasetVersion` replaced. Same spec hash, same seed, same provider, same provider version.

Written as an update rather than as a construction of five components on purpose. The rule is
"everything but the vintage is held", and a rule expressed as a construction is one a later edit can
weaken without anybody noticing which component moved — while every plausible way of weakening it
produces a record that reads exactly like a replay and is a different fit, so the series it joins is
measuring something nobody asked about.

**The seed rule is: the baseline's, verbatim, where the baseline is the branch's FIRST recorded
outcome.** Not derived per vintage, and not taken from whichever replay ran last. Deriving one would
make each replay a different fit that merely shares a specification; taking the latest would let one
stray submission re-key everything after it.

Consequence: a branch with no prior fit cannot be replayed — there is no seed to carry and no key to
hold constant — so `EveryFittedBranch` does not select it, and a caller who names it explicitly gets
`NoBaselineFit` rather than silence.

Consequence: the default selection is every FITTED branch, kept or killed alike. The killed ones are
not an afterthought, they are the reason the campaign is worth running
([D2](#d2--kill-is-a-verdict-not-a-deletion) is what makes them available), and a default that
quietly re-fitted only the survivors would gather exactly the evidence that cannot answer the
question being asked.

## D32 — The baseline vintage is in-sample, and does not count

A `DecisionRecord`'s baseline is the first vintage on which both branches carried a reading — the
earliest the decision could have been taken on comparable evidence. Every comparison carries
`OutOfTime`, and only out-of-time comparisons count toward a question about the curation.

This is the one thing that makes the signal worth having. The whole approach is a rejection of
in-sample fitting, and a correction argued from the vintage the curation was MADE on is that same
failure wearing the label of the mechanism that avoids it: it says the curator read their own data
differently, not that later data disagreed. Counting it would also be free power — one extra vintage
per decision, always available, always agreeing with whatever the record already showed.

Consequence: a two-vintage exploration has exactly one out-of-time vintage, so it cannot clear a
threshold of two however large the lead is. That is the intended reading, not a limitation to be
worked around.

## D33 — Correction thresholds are declared data with no default, and a correction is a finding nothing acts on

`CorrectionThresholds` carries the metric, its preferred direction, and three gates: minimum
out-of-time vintages, minimum margin per vintage, minimum siblings. `Forest.Thresholds` is an
**option**, and a forest that declares none raises nothing, ever.

**Why no default.** A default would be a number this library invented for a judgement it cannot make
— how much history a unit has, how fast its regime moves, how expensive a wrong question is — and it
would apply silently to every forest that never thought about it. Declared or silent; there is no
third state. The same argument makes a declared threshold of zero read as one: a gate that opens
completely is not a gate, and honouring it literally is the one reading nobody can have intended.

**Why a finding and not an act.** There is no operation in this library that acts on a correction.
Nothing re-curates a branch, nothing proposes one; a caller that wants either emits the ordinary op
itself, under the ordinary policy, attributed to whoever decided. That is not caution for its own
sake — an agent re-curating on an early, low-powered run would be thrashing its own policy to chase
noise, which is the in-sample failure reached from the other direction. Slow accumulation across
both axes, with the human gate in the loop, is the design; making the gate structural rather than
procedural is how it survives contact with an agent that is trying to be helpful.

**Why the naming is enforced.** `Contract.correctionReviewVocabularyLaw` is reflective over
`CorrectionFinding`'s own field names against a banned ACT vocabulary — `correct`, `apply`,
`recurate`, `revert`, `should`, `resolve`, and the rest. It is a different ban from
[D29](#d29--recurrence-names-what-was-chosen-and-the-naming-is-enforced)'s and for a different
reason: recurrence must not claim a merit it cannot support, whereas an out-of-time record may
legitimately say one branch read ahead of another. What this surface must never do is read as
something DONE, or to be done, to a curation — a field called `Correction` or `ShouldRecurate` would
move the human gate into the machinery by naming alone, and nothing else in the build would notice.
`Vintage.describeCorrection` is in the library for the same reason `describeRecurrence` is: the
rendered sentence has to say both that it is raised for review and that no curation has been changed,
and a caller writing that line itself is where the other sentence appears.

Consequence: the sibling gate applies to a single exploration too, which counts as one sibling. It
would have been easy to skip it there as "not applicable", and that is exactly how a declared
threshold becomes a decorative one — the cheapest read bypassing the gate the expensive one enforces.

Consequence: a decision pair is one somebody was actually choosing between — one branch descends from
the other, or the two share a parent. Pairing every kept branch with every killed one would
manufacture decisions nobody took, hundreds of them in an exploration of any size, each able to raise
a question that no curator ever faced.

## D34 — The global fold order spends its freedom on the domain's precedence, never on a content hash

`Session.ofJsonl` re-folds a stored history into the working `Record`. That fold needs a total order
over a structure that only carries a partial one, and the order it used to take was assembled
head-major: every head's ancestor closure in turn, first occurrence wins, heads taken from
`Dag.heads` — which returns them **id-sorted**. A node id is a hash over content that includes
caller-chosen state ids, so which of two genuinely concurrent nodes folded first was decided by
hash luck. A stored decision record that replays differently depending on the ids its author
happened to mint is the negation of the line-local determinism law the whole design rests on.

It was not a theoretical hazard. Two shapes reproduce it, and on freshly-minted state ids each
failed well over half the time:

* **The kill that folds first.** `Curate` claims its state's mark; `Fork` does not claim its
  *source's*. So a fork off a state and a later kill of that state both hang off whatever last
  touched it — siblings, with nothing recording which came first. Fold the kill first and the fork
  it must precede is refused `KilledState`, and the load fails outright.
* **The receipt that folds before its branches exist.** A `Replay` receipt is deliberately anchored
  on the cursor and claims no mark ([D30](#d30--a-replay-is-an-op-recorded-act-and-its-evidence-enters-by-the-ordinary-annotate-path)),
  so the branches its `Requested` names are not its DAG ancestors. Fold it before a branch on
  another line and the fold reports `UnknownState`.

Both are the same defect: **the DAG's edges are an under-approximation of the domain's
dependencies, and the remaining freedom was being spent on a hash.** The fix does not touch the
edges. It replaces the head-major concatenation with one topological sort over all nodes, draining
the eligible frontier by `(foldRank, id)` — so a node still folds only after every one of its
parents (a rank can never reorder a causally-dependent pair), and the choice among genuinely
concurrent nodes becomes a stated rule instead of an accident.

`foldRank` is two rules, one per face. **Creation dominates**: every op that demands a *live* state
also creates one (`Fork`'s `From`, `CherryPick`'s `Onto`, `Propose`'s and `Resolve`'s `From`), and
`Curate` is the only op that can take liveness away — so a creator must never be left behind a
concurrent kill. **A receipt observes, so it folds last**: `Replay` is the one op whose references
are deliberately not its ancestors, and deferring it costs nothing because no other op reads
`e.Replays`. Both are sufficient rather than lucky: a `Curate` claims its state's mark, so any
still-valid creator off that state is a sibling of the curation or earlier, and is therefore
eligible no later than it.

**Why not record the submission order instead.** The obvious alternative — stamp each node with an
ordinal and fold by it — was rejected, and not only because it is a store-format change. The
submission order is one host's accident; the DAG is the history. A record that folded by arrival
would replay differently for two hosts that reached the same history by different routes, which is
the property content addressing exists to give up. What the fix owes is determinism plus
foldability, and a stated precedence over the causal order delivers both without adding a field
that would then have to be trusted.

Consequence: no node id moves, no stored byte changes, and no anchoring changes — only the order in
which stored nodes are folded. `tests/Fuaran.Modelling.Tests/fixtures/pre-fix-session.jsonl` is a
history written by the build that carried the defect and could not read its own output back; the
suite re-folds it and re-serialises it byte-for-byte, so a future change that quietly moved the DAG's
shape would fail that comparison rather than pass it.

Consequence: the fold order is still **not** the order a live session submitted in, and
`ofJsonl`'s docstring still says so. Where exactness matters the answer is unchanged — compare PATH
replays, because within one line the topological order is forced and `replayState` agrees between a
live session and a reloaded one, always.

Consequence: a truncated sort now names itself. If the emitted order is shorter than the DAG, a
cycle left nodes unreachable, and `ofJsonl` reports that instead of folding the prefix and returning
a confident, wrong `Ok`.

## D35 — Party classes are declared policy data, and an undeclared party is refused

`Policy.Parties` declares the classes a process recognises. `PartyAssent.record` refuses a record
naming a class no policy declares, enumerating the ones that are.

The declared set is the DENOMINATOR of every consensus question, and a denominator assembled from
whoever happened to speak is not one. A state endorsed by the single party that bothered to appear
would read exactly like a state every party stands behind, and nothing in either record would say
which it was. So the set has to exist before the first record rather than accumulate from it.

**Why on the policy rather than in the record.** A forest is one policy applied independently to
each sibling ([D26](#d26--a-forest-shares-a-process-never-a-position-so-there-is-no-cross-sibling-op)),
so declaring the classes there is what makes "every declared party" mean the same thing across a
whole forest. Declared per exploration they would drift, and a cross-sibling column would be
comparing counts taken over different sets — which is worse than having no column, because it looks
like one.

**Why the refusal rather than admission.** A record standing in the name of an undeclared class
folds perfectly and reads, in the record, exactly like one that counts. It counts toward nothing.
That is the same failure the unknown-invariant gate exists for
([D27](#d27--a-divergence-is-declared-on-the-branch-that-departs-and-downgrades-a-finding-rather-than-deleting-it)),
and it is caught the same way, at the same place: a gate ahead of the fold, holding the vocabulary
the fold cannot see.

Consequence: a class RETIRED after its records were made leaves live positions behind, and they are
reported as `AssentStanding.Unrecognised` rather than dropped or absorbed. Dropping them would hide
that somebody said something; absorbing them would answer a question nobody asked.

Consequence: speaking as a class is `MayAssentAs`, a capability distinct from `MayEmit AssentKind`,
on [D7](#d7--submitting-a-fit-is-a-separate-capability-from-recording-an-outcome)'s argument exactly.
Recording assent and recording the INDEPENDENT REVIEWER'S assent are different acts, and a subject
trusted to file one party's position is not thereby trusted to file another's. Collapsing them would
make the party scoping decorative — anybody who could speak could speak for everybody.

## D36 — Consensus is derived, silence is not endorsement, and a withdrawal is a recorded act

There is no stored consensus flag. `PartyAssent.consensus` reads a standing, which is derived from
the assent log against the declared set, and a policy that declares NO class reaches consensus on
nothing, ever.

**Why derived.** A stored flag is a second truth waiting to drift, and here it would drift in the
one direction that matters: declaring a fourth party would leave every previously-consensual state
still flagged. Derived, the same unchanged record simply falls short, which is the correct answer
and arrives without anybody re-running anything.

**Why the empty declaration reaches nothing.** "All of none endorse" is vacuously true and
completely wrong — it would report unanimous backing for every state in every record that never
thought about parties at all. Declared or silent; there is no third state. That is
[D33](#d33--correction-thresholds-are-declared-data-with-no-default-and-a-correction-is-a-finding-nothing-acts-on)'s
argument about a threshold of zero, met in a different surface: a gate that opens completely is not
a gate.

**Why a withdrawal is an act and not an erasure.** `Withdraw` is a third verdict in the same log,
not the removal of the record it supersedes. Nothing here deletes an assent, exactly as nothing
deletes a curation ([D2](#d2--kill-is-a-verdict-not-a-deletion)) — and the reason is the same one,
sharper: a consensus reached after a challenge was raised, argued and answered is a very different
thing from one nobody ever questioned, and the only place that difference lives is the log.

Consequence, and it is the one that surprises: a party that withdraws its challenge has NOT thereby
endorsed. Standing down and signing are different acts, and consensus needs the second. This is
`Query.keptStates`'s asymmetry a third time — silence is not abandonment, and silence is not
endorsement either — and it is why `AssentStanding` carries `Withdrawn` and `Silent` as separate
fields rather than as one absence.

Consequence: assent is a LOG per party, and the live position is the most recent record from each
class ([D3](#d3--curation-is-a-log-not-a-field)). Endorse, then challenge, then withdraw is three
legitimate acts by one party, and the sequence is the interesting part.

## D37 — The two axes are recorded separately and their disagreement is a query

`Annotate` carries what the data said; `Assent` carries who stands behind it. Neither is derivable
from the other, neither overrides the other, and `PartyAssent.tensions` names the states where they
disagree — in BOTH directions.

A model is good in two senses and only one of them is statistical. Collapsing them loses whichever
one is not being measured that day, and the usual collapse is into a single approval transition
owned by whoever holds the role — at which point "the gates pass" and "the client will live with it"
have one answer between them and no way to differ.

**Why the disagreements are the surface.** Agreement is the ordinary case and needs no report. The
pairs that disagree are the ones somebody has to look at, and without a query they are implicit in
two records nobody reads side by side. Gates green under an open challenge, and gates red under full
endorsement, are both ordinary situations and NEITHER IS AN ERROR: a challenge over green gates may
be the reading that is right, and a failed gate under full endorsement may be a gate asking about a
threshold nobody agreed to. `describeTension` is in the library for the reason `describeRecurrence`
and `describeCorrection` are — the rendered sentence has to say that nothing is resolved, because
the attractive next sentence is the one that picks a winner.

**Why a challenge blocks nothing.** It does not fail a fit, invalidate a gate, or re-curate a
branch. It is recorded, justified and priced, exactly as a divergence declaration is
([D27](#d27--a-divergence-is-declared-on-the-branch-that-departs-and-downgrades-a-finding-rather-than-deleting-it)),
and for the same reason: the mechanism's job is to make an objection cheap to record and impossible
to record invisibly, not to stop work. An objection that halted a branch would be filed less often,
which is the opposite of what the record needs.

Consequence: the gate reading is the state's MOST RECENT evidence, not all of it. "Do the gates
hold" is a question about where the branch stands now; how its readings moved across vintages is the
vintage axis's question and it answers it properly. Reading every outcome would leave a branch red
forever on the strength of its first fit.

Consequence: a state with no gate evidence — never fitted, or fitted with no gate requested — is
never in tension, however loudly the parties disagree. There is no statistical position to disagree
with, and the absence of a gate is the absence of a question. The challenge is still an ordinary
recorded challenge; calling it a tension would put it in the one report that exists to name pairs.

Consequence: the naming is enforced, by a THIRD ban and for a third reason.
[D29](#d29--recurrence-names-what-was-chosen-and-the-naming-is-enforced)'s ban keeps a count from
claiming a merit it cannot support;
[D33](#d33--correction-thresholds-are-declared-data-with-no-default-and-a-correction-is-a-finding-nothing-acts-on)'s
keeps a finding from reading as an act; `Contract.assentVocabularyLaw` keeps assent from reading as
a RANKING. A count of endorsements looks exactly like a quality score, and one field renamed in good
faith — `Approved`, `Grade`, `Score` — turns "three people signed this" into "this is the better
form", which is a claim no number of signatures can license.

## D38 — The modelling problem is under-determined, so the record answers with a set and never with a choice

The solution space over model specifications is unbounded and there is no calibration metric that
settles it, so there is no single right spec — a fact about the problem, not a shortfall in
anybody's process. `Indistinguishability` makes the honest response queryable: given a declared
`(metric, margin, scope)`, which branches does this record **fail to distinguish** from a reference?

**Why this is available at all.** Because a killed branch is retained ([D2](#d2--kill-is-a-verdict-not-a-deletion)).
A curation is a decision somebody took; it is not a claim that the alternatives stopped being
plausible, and a record that deleted them could only ever report a family of one. Curating the
alternatives away therefore does not shrink the set, which is checked rather than described.

**Why the declaration has no default.** The same argument [D33](#d33--correction-thresholds-are-declared-data-with-no-default-and-a-correction-is-a-finding-nothing-acts-on)
makes for thresholds, with one sharper consequence. How close is too close to call depends on the
metric, the domain, and what the answer will be used for — all house judgements — so an undeclared
margin yields `NoDeclaration` and a reference with no reading yields `NoReferenceReading`, each its
own case. An empty member list is a real and decisive finding about the evidence: nothing is close
to this specification. Returning one for a question nobody asked would report that finding to every
caller who forgot to declare anything, and nothing downstream could tell the two apart.

**Why membership is symmetric and unordered.** There is no `MetricPreference` on the declaration and
no sign on `IndistinguishabilityMember.Distance`. A branch reading further ahead of the reference is
exactly as far from it as one reading further behind, and both are outside the margin at the same
distance; a preferred direction would let the surface say which way a difference ran, which is the
first sentence of a ranking. For the same reason the forest recurrence is ordered by the record
rather than by how often a branch was indistinguishable — where
[D29](#d29--recurrence-names-what-was-chosen-and-the-naming-is-enforced)'s `chosenRecurrence` and
`AssentRecurrence` both sort by count, and where this one must not: a list ordered by a count is
read as a league table by everyone who did not write it.

**Why only genuine alternatives are eligible.** `Vintage.wereAlternatives`, the same rule the
decision pairs use and reached through the same function rather than a second copy of it. Two
branches on unrelated lines were never weighed against each other, so two readings that happen to
fall close together are not a choice anybody faced. The fixture is built so that the reading
*closest* to the reference belongs to a branch that was never an alternative — a membership rule
built on distance alone passes everything else and fails that one.

**Why the baseline is labelled and not excluded.** [D32](#d32--the-baseline-vintage-is-in-sample-and-does-not-count)
excludes the baseline from a question about a *curation*, and a set is not one. But a set read on
the evidence the branches were curated on cannot carry the weight of one read on data that arrived
afterwards, and a reader who cannot tell which they are holding will use them the same way — so
`OutOfTime` rides on the set and on its rendered sentence. Excluding it would be worse than
labelling it: a record with one vintage would then yield no set at all, which reads exactly like a
record with no near-equivalents.

Consequence: the naming is enforced by a FOURTH ban, and this is the sharpest of the four.
`Contract.indistinguishabilityVocabularyLaw` is reflective over the surface's own field names against
a banned RANKING vocabulary — `best`, `win`, `rank`, `prefer`, `ahead`, and the rest. The surface's
entire content is that the evidence cannot tell these branches apart, so a ranking here does not
merely overclaim, it contradicts the finding it would be attached to. One field renamed in good
faith turns "four specifications this data cannot separate" into a recommendation, which is the one
thing an under-determined problem cannot yield.

Consequence: an unread alternative is named, never dropped. A branch nobody fitted on the vintage
being read is not a branch that reads differently, and a set that silently narrowed to whatever
happened to be measured would report a smaller family than the record can account for. The same
reasoning keeps `unread` on the wire even when it is empty, where a state's additive list fields are
omitted: an absent key there would read as "every alternative was measured", which is a claim about
the evidence rather than the absence of one.

## D39 — A diagnostic states its unit beside its value, and a gate never compares across units

An outcome reports `Diagnostics: Map<string, float>`, deliberately open: every dialect has its own
names. What the map could not say is what each number measures. An RMSE is in the target's unit, an
R² is dimensionless, a coefficient is in the target's unit per the regressor's, and a gate that
compares an RMSE in pence with a threshold in pounds is wrong by a factor of a hundred while reading
as a pass. Phase 3 lets a backend state a unit per diagnostic, and lets a gate state the unit of its
threshold. The vocabulary stays open: a unit is attached to a value a dialect already names, and
nothing is enumerated.

**The wire shape is a separate map, and it is omitted when empty.** The model-execution
specification gains `diagnosticUnits` on `fitOutcome` — a map from a diagnostic's name to its unit
text, ordinal-sorted, beside `diagnostics` — and `unit` on `gate` and `gateVerdict`, beside
`threshold`. All three are omitted when they carry nothing. That is an exception to the
specification's own rule that every declared member is present (`null` when absent), and it is taken
deliberately and written into the rule: a member that arrives after version 1 and is emitted as `{}`
or `null` would make every document emitted before it non-canonical, which is the presence change
the specification's versioning section calls breaking. Omitted when empty, a snapshot with no units
encodes byte-identically to the one it encoded before, every existing fixture is unchanged, and an
older reader ignores the member by the specification's own extension rule.

The alternative was to make each diagnostic an object carrying `value` and `unit`. It was not taken:
it retypes an existing member, so it moves every outcome's bytes and every reader's decoder, and
under the specification's versioning section that is a new envelope version for a change whose
whole content is additive. Two maps keyed by the same names cost one rule (a unit names a diagnostic
the outcome carries) where the object form costs a version.

**The F# surface follows the wire: a separate map beside `Diagnostics`.**
`OutcomeSnapshot.DiagnosticUnits: Map<string, UnitOfMeasure>`, `GateRequest.Unit` and
`GateVerdict.Unit: UnitOfMeasure option`. A value type replacing `float` was the alternative, and it
would have retyped every reader of the evidence — the vintage axis and indistinguishability read
`Diagnostics` as numbers, and none of them needs to change for a unit to be carried. Either form
adds a field, so every full-literal construction stops compiling (FS0764) whichever is chosen; that
is why the package advances to 0.7.0 rather than riding 0.6.0, which is tagged (`VERSIONING.md`).
The mirror of the specification follows the specification's own types: strings holding canonical
unit text, `Map<string, string>` and `string option`.

**A unit is `Fuaran.Core.Unit`'s, and the codec checks it.** Modelling takes `Fuaran.Core.Unit`, the
small package that gives a consumer units without columns, so the dependency rule (Modelling takes
Core and nothing else) holds. A unit text on either wire is valid only when it is the canonical text
of an admitted unit: `Unit.parse` accepts it and `Unit.render` writes it back byte for byte. A
parseable but non-canonical spelling (`s-1` for `/s`, `m.kg` for `kg.m`) is refused, because two
texts for one unit would give one outcome two encodings. The check sits at the codec boundary on
both tiers, so nothing past a decoder holds an unchecked unit. The mirror tier still takes no wire
model from the substrate: the unit algebra is a value algebra with no wire of its own, and the test
that keeps the mirror a mirror now admits exactly that one qualified reference and still refuses an
`open Fuaran.Core`.

**A gate states its threshold's unit, and a mismatch is refused by name, never converted.** A gate
is evaluated only where its unit is the unit the backend reports for the diagnostic it reads — both
absent counts as agreement, which is the path every gate took before units existed. Otherwise the
backend refuses with `GateUnitMismatch` (the wire's new `gateUnitMismatch` refusal class), naming the
gate, the unit it stated and the unit reported. Conversion was available — `Unit.conversionFactor`
is exact — and was not taken: a gate is a submitter's declared threshold, and a threshold in grams
silently re-read as kilograms answers a question nobody asked, while a refusal tells the submitter
which of the two was wrong. A gate that states no unit against a diagnostic that has one is refused
too, for the same reason a direction is never defaulted: a guessed unit is a gate that can silently
pass. The check is `GateVerdict.evaluateIn`; the reference backends report the units they are
composed with and call it.

**Not in this decision.** The vintage axis and indistinguishability compare one metric across
outcomes, and their margins are "in the metric's own units". A series that mixes units for one
metric is now detectable; refusing it is a separate question about those reads and is left to the
phase that takes it, rather than decided here by the change that made it possible.

## D40 — A metric series is compared in one unit, and a margin states which

D39 let an outcome state the unit of each diagnostic, and left one question open: the vintage axis
and indistinguishability compare one metric across many outcomes, against a margin "in the metric's
own units", and nothing stopped that series from carrying grams on one outcome and kilograms on the
next. Read as alike, 500 g beside 0.3 kg is a lead of 499.7 — a correction question raised, or a
family split, on the strength of a unit nobody converted. This decision closes it.

**A margin states its unit.** `CorrectionThresholds.Unit` and `IndistinguishabilityDeclaration.Unit`
(`UnitOfMeasure option`) name the unit `MinMargin` and `Margin` are in, beside them, for the reason
D39 gave a gate's threshold one: a margin is a declared number, and a number with no unit is a
number a reader must guess at. `None` states none. `Indistinguishability.declare` keeps its
signature and declares none; `declareIn` takes the unit, as `GateVerdict.evaluateIn` sits beside
`evaluate`. The alternative was a margin with no unit, read in whatever unit the series happened to
share. It was not taken: across a forest each sibling's series can share a unit with itself and
not with its neighbour, and one margin read in grams in one unit and kilograms in the next makes the
sibling count — the breadth the accumulation is built on — a count of different questions.

**A reading is compared only where it states the margin's unit.** Units are compared by canonical
text and never converted (D39, and §3.5 of the model-execution specification); `None` agrees only
with `None`. So the two kinds of mixed series — two different unit texts, and a stated unit
beside an unstated one — need no rule of their own: a series in more than one unit always contains a
reading that is not in the declared one, whichever that is. The same rule refuses a series that
agrees with itself in a unit the margin does not state, which is a gate's mismatch made again. The
one comparison helper is `SeriesUnits.agree`, and everything below reads through it.

**Indistinguishability refuses the set; the vintage axis reports the vintage.** The two reads have
different shapes, and each takes the answer its shape can carry honestly.

- A set is ONE vintage and one family. When the readings it would be built from — the reference's
  and every scoped alternative's on that vintage — are not all in the declared unit, the report is
  `MismatchedUnits`, a fourth case beside `NoDeclaration` and `NoReferenceReading`, carrying the
  metric, the declared unit, every unit found (ordered by canonical text) and whether some reading
  stated none. Narrowing the set instead — dropping the alternatives read in another unit, as an
  unread one is listed apart — was rejected: an unread alternative is an absence of evidence, while
  one read in kilograms is evidence that cannot be placed, and a family with it dropped reads as a
  smaller family, which is the number a multiplicity report is built on. A reading outside the
  scope is not part of the series and refuses nothing.
- A decision record spans vintages, and already names the vintages it cannot compare
  (`Incomparable`). A vintage on which both branches have a reading and either is not in the
  thresholds' unit is named in `DecisionRecord.UnitMismatched` with both units, and is not compared;
  the record states its unit in `DecisionRecord.Unit`. Refusing the whole record was rejected: a
  backend that begins stating units part-way through a record would make every decision in it
  unreadable for good, when every vintage stated in one unit is still comparable evidence. The
  baseline stays a line in time — the first vintage with both readings, read before units are —
  because a first vintage in another unit is still the evidence the curation was taken on.
- A branch's series lists readings rather than comparing them, so it reports: `VintageSeries.Units`
  states each reading's unit beside it, keyed by vintage, as `DiagnosticUnits` sits beside
  `Diagnostics`.

**Nothing moves for a record with no units.** Thresholds and declarations that state none, over
outcomes that state none, compare exactly what they compared before, and every addition is omitted
on the wire when it carries nothing, so their bytes are unchanged; the contract pack's byte pins and
its `series-units` law assert both. The F# surface is the shape D39's was — records gained fields
and a closed union gained a case — and it rides the 0.7.0 draft that D39 opened (`VERSIONING.md`).

**Not in this decision.** The public model-execution specification states no cross-outcome read:
it carries one outcome's diagnostics and their units, and §6.3 keeps judgement off the wire. The
vintage axis and indistinguishability are this library's own reads over its own record, so nothing
here moves the specification or its corpus.

## D41 — The Core pin sits on a published line, named once, and restores from nuget.org alone

The four `Fuaran.Core.*` pins moved 0.37.0 → **0.41.0** and are now one property,
`FuaranCoreVersion`. Two things chose the number. It is tagged and published, so an outside clone
restores exactly what the gate restores; and it is the line the published compute packages build
on, so a package that pins this library beside them resolves one Core rather than two.

The package sources are nuget.org and nothing else (`nuget.config` clears the rest). A folder feed
listed first shadows a released package with whatever was last packed into it, which is useful in a
development loop and is exactly what a published library must not depend on: the pin would name a
version only one machine could serve.

Crossing 0.38.0 to 0.41.0 cost two changes, both at the substrate's edge:

- **A DAG write takes a `Stream` and answers a `Written` record.** The hash function and the
  witness are declared together (`OpStream.canonical hashFn witness`) where they were two
  arguments, and `Dag.append` / `merge` answer `{ Id; Dag }` where they answered a pair.
  `Session`'s own signatures are unchanged: it still takes the hash function, and builds the
  stream where it writes, verifies and loads.
- **`Canon.render` and `Canon.typed` are `Canonical.write Rendering.CrossHost` and
  `Canonical.typed`.** The byte rule has a name now; the bytes are the ones it always wrote.

A cyclic history is reported with every node the replay could not place, where it named one.
Nothing else a caller sees moved: no type gained a case, no record gained a field, and no stored
byte or node id changes, which the contract pack's byte pins and the conformance corpus assert. So
the raise rides the 0.7.0 draft (`VERSIONING.md`).

## D42 — The Core pin moves when this library needs it to, not whenever Core releases

This library is not raised with every Core release. Its consumers are dialects and hosts on their
own release rhythms, and the version that matters to each is the one whose seam and wire it
certified against; a raise it did not need would move that version for a reason none of them can
see in their own tree. It takes Core and nothing else at runtime, so it is never the reason
another package is behind.

What stays unconditional is the producer's rule: a change to the public surface advances
`<Version>` in the same commit, and a pin names a published version. A raise is taken when a
feature here needs a newer Core, or when a package built beside this one would otherwise restore
two.

## D43 — "Written to a public standard" is a gate, and the history is swept at a publication

`gates/check-publication-boundary.ps1` sweeps every tracked file for what a reader outside this
repository could not look up: private component and product names, the tools and scripts of the
tree it is developed in, machine and actor identifiers, absolute paths, and relative paths that
leave the repository. `run.ps1` runs it first, so it is part of the ordinary gate. A claim without
a check decays one convenient reference at a time, and nothing breaks when it does.

Three choices in it are deliberate:

- **A confidential name is held as a digest.** Banning a name by spelling it in a public file
  publishes it. Those terms are the SHA-256 of their lower-cased form, and every word of every
  line is hashed and compared.
- **The copyright line is recognised by its exact shape, not exempted by file.** Each source file
  opens with it; the same name in any other sentence is a hit.
- **Exceptions are itemised and printed on every run**, a green one included, each with its file,
  its count and its reason. A count that moves in either direction fails.

A publication carries its history, so `-History` sweeps every commit's message and every line any
commit added, and the publish workflow runs it before it packs. A recorded commit message cannot be
edited in an ordinary change: the remedies are to rewrite the history or to publish with it, and
that is a decision taken at a publication, not by whoever happens to run the sweep.

**The public history begins at a cut.** At the first publication the sweep found commit messages
that named things outside this repository, so the decision was taken once: the repository was
published as a single commit of its head, and the development history before it is kept apart,
unpublished. Nothing in the tree was changed by the cut. Version 0.6.0 and everything before it
were tagged in that earlier history and were never published to a registry.

The specification's corpus is reached through `FUARAN_MODEL_EXECUTION_SPEC` for the same reason:
a relative path to a neighbouring checkout assumes a layout nothing here enforces, so the layout
is the fallback and the variable is the interface.

## D44 — The mirror reads a minting rule from the submission, and digests a pipeline it does not encode

The model-execution specification registers a second `specHashAlgorithm`,
`compute-pipeline-sha256-v1`: the hash of a Compute pipeline's canonical document, defined by the
Compute pipeline wire specification and registered in the execution specification by citation. Its
`spec-hash` family now carries vectors under both rules.

Until then the family had one rule, and the mirror's corpus run recomputed every vector under it.
That was an assumption about the family rather than a reading of the vector, and a second rule
makes it wrong in a way that looks like a failed vector. So the run now reads the rule from each
submission's own `specHashAlgorithm`, and a vector under a rule the run has no recomputation for
fails by name instead of being run under another.

**The pipeline hash is digested here, not encoded.** Every payload the corpus carries under that
rule is one of the pipeline specification's canonical documents, imported byte for byte, so the
recomputation is the SHA-256 of the payload's bytes and the intermediate is the payload. The mirror
tier stays what D22 made it — `FSharp.Core` and the BCL — and takes no pipeline format. Whether a
payload is a canonical pipeline is certified against that specification's corpus by whoever encodes
one; what this run certifies is carriage.

**`Submitter.checkMinting` is unchanged, on purpose.** It checks a submission's hash against the
rule this library implements and passes one that names another. The pipeline hash stays in the
second class: a pre-emit check that digested the payload's bytes would accept any payload that was
not canonical, which is the one thing a pre-emit check exists to catch. A dialect that mints
pipeline hashes owns that check, with an encoder behind it.

`Registry.mintingAlgorithms` gains the identifier, and the manifest pin moves to the corpus that
carries the new vectors. No type gained a case, no record gained a field and no signature moved,
so this is a patch: 0.7.1, a draft, because 0.7.0 is released (`VERSIONING.md`).

## D45 — The Compute dialect ships here, Compute enters through it alone, and its spec hash is the pipeline hash

`Fuaran.Modelling.Compute` is a dialect whose specification is a Fuaran.Compute fit: the transform
pipeline that prepares the regressors, ending in one `Fit` step. It is the first dialect in this
repository that is not there to bind the seam, and four rulings shape it.

**Its home is this repository, as a fourth package.** This library owns the dialect seam and the
conformance pack a dialect is judged by, and Compute should not learn that a model manager exists.
Both are public substrate, so either direction of dependency was open; the one taken keeps the seam,
its pack and its first real dialect certified in one gate.

**Compute enters through this package and nowhere else.** `Fuaran.Modelling`, the seam and the
execution tier stay Core-only, so a consumer that never fits a Compute model never restores Compute.
The Compute pins are one property, `FuaranComputeVersion`, beside `FuaranCoreVersion` (one version
property per producing repository); the version named is a published release built on the Core line
this repository pins, so the two families resolve one Core. A test reads the built assemblies'
references rather than the project files, so a reference that arrives transitively is caught too.

**The projector is Compute's canonical pipeline document, so the spec hash IS the pipeline hash.**
The payload is `DataFrameCodec.encodePipeline` of the regressors followed by the fit, and the hash
is Compute's own `pipelineHash` of that pipeline in the wire's content-address form, minted under the
registered `compute-pipeline-sha256-v1` (D44). A registry that keys a fitted model by its pipeline hash
and a decision record that keys a branch state by its spec hash then name one object with one string.
A law test holds the equality byte for byte three ways: against Compute's function, against the
digests the model-execution specification's corpus records for the pipelines it imports, and through
the execution wire's composite-key codec. `Mint` is defined on canonical pipeline documents only and
gives anything else a `raw:` address, which is the pre-emit check D44 left to a dialect with an
encoder behind it. A pipeline the specification's corpus carries with steps newer than the pinned
Compute decodes nowhere here, and mints `raw:` rather than a hash this dialect cannot vouch for.

**Everything it knows about regression is Compute's.** Its validators are Compute's wire (a
specification its codec would not read back is refused), Compute's static schema walk (a column the
fit reads that the walk proves absent, a response it proves non-numeric) and the refusals Compute's
`Fit` states before reading a row. Its default gates are the fit's failure modes on the generic
triple: `notConverged`, which Compute refuses by name, and `rankDeficient`, which it does not — the
pinned Compute fits an aliased design, leaves the aliased term without an estimate and states the
rank it reached, so the gate reads that statement. An executor reports both from what Compute
answered (`ComputeDialect.Observe`).

Two inputs are a deployment's to declare and have no default here, on the reasoning D33 gives for
thresholds: the dataset's schema, which closes the walk, and a minimum history, which adds the `n` gate.
A number invented here would read as a standard.

The importer reads any Compute pipeline that contains a fit. The last fit is the model, and an earlier
one is regressor preparation. Steps after the model, and members the codec passed over, are residue.

**The indistinguishability-set query lives with the dialect** (`Multiplicity.memberKeys`). A party
re-scoring a declared set to show the range across it needs each member's composite key, and only a
member fitted under this dialect carries a pipeline hash. A member written in another dialect is
named, never dropped, because a range over only the re-scorable members would report a narrower
family than the record holds. With no declaration the answer is `None`, never an empty list.

What this does not do: the model-execution specification carries no branch-state reference, no
liveness, no assent record and no set membership, so a consumer reading a decision record over the
wire cannot yet resolve a composite key to a branch. That belongs to the specification and its
corpus, under their own rules, and is not moved here.

## D46 — Output criteria are recorded beside the fit, pre-registered with the run, and respected by the set

What a model says — its estimates, their spread, the shapes it reports, how far it moved — is as
much a part of its quality as its statistics, and until now none of it reached the record. Five
rulings bring it in without giving the manager an opinion about any quantity.

**The snapshot is the dialect's, computed after the fit from the artifact.** An output snapshot is a
list of `(name, scope, unit, value)`, the value a scalar, an interval, named buckets or a label — the
shapes the Fact kernel gives a fact's value, mirrored by shape so a consumer can assert a snapshot as
facts case for case, with no dependency on a fact library here. The execution backend fits and knows
nothing of the domain, so it does not compute the snapshot; the dialect reads it off the fitted
artifact through the seam's eighth obligation. That settles the plan's first open question for the
dialect side. Re-reading a large artifact is the cost, and it is the dialect's to manage (a tiered
snapshot, or one memoised by composite key); a provider that learned the domain would be the larger
one, paid by every provider.

**It is recorded beside the outcome, under the outcome's own key, by its own op.** `Score` joins an
`OutputRecord` (the snapshot, an optional scorecard, when it was recorded) to a fit the state already
carries, keyed by that fit's composite key; the fold refuses one for a fit the state does not carry
and a second one for the same fit. `OutcomeSnapshot` is untouched, so the composite key, the
execution mirror's outcome codec and the model-execution specification's corpus do not move. The
specification's annotation family for snapshots and scorecards is data#14's.

**A criterion is data, and evaluating a set is a pure function.** A criterion names a quantity and a
scope, states a unit, and carries an expectation (`Sign`, `Band`, `Ordering` across scopes, `Shape`
against a label the dialect declares, `Stability` against a live model, the previous vintage or a
sibling set, `Concordance` with an evidence value and a tolerance), a force (`Hard`, `Soft` with a
weight, `Report`), an opaque source and a strength (`Firm`, `Typical`, `Weak`). `Criteria.evaluate`
is a function of the set, the snapshot and the baselines a `Stability` row compares against, which
the caller supplies; an absent baseline leaves the row `Unevaluated`, never passing. Units are compared
as canonical text and never converted, on D39 and D40: a quantity in another unit than the criterion
states is `Unevaluated`, and a set naming a unit the dialect does not report the quantity in is
refused before the run by the dialect's catalogue. A distribution is carried and never compared.

**A verdict is graded, not binary, and nothing folds the card into one number.** Each row carries the
signed margin to the expectation's boundary in the criterion's own unit (non-negative inside), and the
verdict is its sign: `Sign` is strict, every other bound inclusive. That settles the plan's second open
question for the graded side. The margin is left unnormalised on purpose: a normalising scale is a
judgement only the criterion's author holds, and dominance (data#13) compares criterion by criterion,
which needs no common scale. Scores stay beside statistics; a weighted sum is a consumer's to compute
and to own.

**Any criterion may be hard (M5), and every row shows its source and strength.** There is no strength
rule at declaration. The honesty rests elsewhere: on pre-registration below, on the counts data#13
adds, and on every scorecard row carrying the criterion's source and strength beside its verdict, so a
reviewer reading a hard criterion's verdict can see whether it rests on a settled norm, an experiment
or the modeller's own judgement. Only a `Fail` on a hard row is a hard failure; a hard criterion that
could not be compared removes nothing, and its row says why.

**Pre-registration is an op in the record, and the objective of a run is the exploration.** The plan
speaks of hashing the criteria set "into the objective" at run start. In this library the run is an
exploration, and its criteria are decision data that must replay with it (D7), so they are recorded
there rather than on a policy `Objective`, which is process data shared across a forest and
changeable without an op. `Register` carries the whole set, its hash (SHA-256, lowercase hex, over the
canonical JSON of the set in id order — order-blind, and moved by any change to any criterion,
including its force and source), a reason, who and when; the fold refuses a hash that is not the
set's, and so does the decoder of a folded record. The first registration before any fit is the
pre-registration. Once the run has started — a set registered or a fit recorded — a registration is a
change of rules, and `Scoring.register` refuses one with no reason. Every scorecard carries the hash of
the set that judged it, `Scoring.score` refuses one citing a set the record never registered, and
`Scoring.scorecards` with `Scoring.registration` answer which set judged which branch and why it was
registered. A registration concerns the run, not a branch, so it hangs off the cursor and claims no
line, as a replay receipt does; the fold therefore asks nothing about registrations when it folds a
scorecard, and a path replay along one line stays valid without them.

**The set respects hard criteria.** Indistinguishability (D38) is now "within the declared margin on
the declared metric AND passing the declared hard criteria", read off each branch's most recent
scorecard on the vintage the set is read on. A branch within the margin that a hard criterion removed
is named with the criteria that removed it (`RemovedByCriteria`), never dropped; the reference stays
the anchor of its own set and its own failures are named beside it (`ReferenceFailures`); and the
forest roll-up gives a removed branch its own list, so it never reads as one the evidence separated.

**The obligation is the seam's eighth, and it is optional (seam 1.2).** On D28's pattern, as the
seventh is: `IOutputProjection`, a separate interface carrying the quantity catalogue (each quantity's
name, unit, admitted expectation kinds, shape labels and description) and the snapshot computation. A
dialect written against 1.0 or 1.1 keeps compiling and conforming, and a host sees an empty catalogue
for it, against which any criteria set is refused at registration. The reference dialect binds it
trivially, over an artifact document of estimates, intervals and shape labels per term; its corpus
gains an `outputs` family, omitted from a corpus that has none, and a `StrayQuantity` mutant goes red
against it. The Compute dialect (D45) declines it at this change: what it would add is a catalogue of
the fit's estimates and their intervals scoped by predictor, read off Compute's fit result, and that is
a change to the dialect, not to the seam. Its corpus moves by its seam tag alone.

Every addition to the wire is omitted when empty: a state with no output record, an exploration with
no registration, a set nothing removed from and a recurrence row with no removals all keep the bytes
they had, which the contract pack's byte pins assert, beside pins for a criteria set, its hash and a
scorecard.

## D47 — A model specification document records what a model needs, and its address is a fourth digest

A spec state carries an opaque body and the hash that proves its identity (D1, D16). Neither says what
the model depends on, so neither lets a second machine or a second person recreate it. The
`modelSpecification` document is that record: a projection of one state in the decision record, in this
library's own wire and corpus rather than in the model-execution specification's, whose execution wire
deliberately carries nothing that describes a specification. Six rulings shape it.

**The manager writes the envelope; the dialect supplies everything that needs vocabulary.** The manager
writes the manifest (document version, dialect and dialect version, format, `specHash` and its minting
rule, who wrote the document and when), the body as the state holds it, the criteria and the provenance
(the exploration, the state, the fit's composite key and its artifact reference). What the body
depends on can only be stated by the dialect that wrote it, through the seam's ninth obligation:
`describe`, from a projected payload to a `ModelDescription` — the format version of that body, the
evaluator range, named functions held outside the body, the host functions the body calls with their
requirements, the sources it reads by role and the reference tables it includes. The obligation is
optional and its own interface (`IModelDescription`), on D28's pattern, so it is minor on D14's test:
the seam moves to 1.3 and every earlier dialect keeps compiling and conforming. A dialect that declines
it describes the empty description; "declined" and "needs nothing" are one state to the manager, and
the conformance harness checks that a declining dialect's description is empty and that an implementing
one describes every payload it projects, deterministically, in a shape the manager's checks accept. It
returns a `Result`, where the plan wrote a total function: a dialect that cannot read a body must not
answer with an empty description, which would read as a body needing nothing. The reference dialect
binds it trivially (its format version and nothing else), and the Compute dialect declines it at this
change; its binding is a change to that dialect.

**Data is never carried, except small reference tables under a cap (F2).** A source is declared by role,
schema (columns, the dialect's type names, canonical unit text, D39), a vintage reference or a content
address of its bytes with their format, and declared row and byte counts; its data is not in the
document. A reference table — a small lookup a model cannot do without and another machine would not
have — is included whole, with a content address the manager mints over its columns and rows (not its
name, which is its role). The caps are 10,000 cells per table, counted as the cells its rows carry, and
1 MiB (1,048,576 bytes) of canonical UTF-8 per document; a document over either is refused at write and
never truncated. The caps are constants of this library, pinned by the corpus, and a parameter of
`writeWith` only so the corpus can exercise both refusals without shipping a megabyte.

**A host function is a requirement, never code (F3).** The document carries `(name, version,
signature, exactness, vectorSetHash)` for each host function, the exactness class being the dialect's
own word. The body's references are stated separately in the description and checked against the
requirements: a reference with no requirement is refused by name. A recreating host that has not
registered a requirement refuses it by name; that check is data#21's.

**Named functions travel in the body where the dialect holds them there (F5).** The `functions` member
exists for a dialect that holds a function library outside its bodies; for the Compute dialect it stays
empty, because its named functions are carried as copies in each pipeline.

**Two versions, and re-minting is a recorded act (F6).** `documentVersion` (`"1"`) versions this shape
and moves on any change to a member's bytes; an additive member omitted when empty does not move it.
`formatVersion` is the dialect's statement of the body's format, per body, so an old body is read by its
dialect under the version it was written in. The minting identifier is named per format major, and
re-minting a body under a newer format yields a new `specHash` and therefore a new composite key —
recorded, never a silent re-key.

**The document's identity is a fourth digest.** Its address is SHA-256 over the canonical bytes of the
whole document, as `sha256:<lowercase hex>`. The model-execution specification names three digests and
warns that conflating them is the most consequential error available; this is a fourth, and it is not
any of them. It is not the `specHash` (what was fitted), not the composite key's hash (which fit), and
not the artifact's content hash (what the fit produced). Two documents describing one specification with
different sources, criteria or provenance are two documents with two addresses.

The write refuses, each with a named finding and every finding at once: a state or a fit the record
does not carry; a manifest that disagrees with the record (the dialect's id or format against the
payload's tags, or the fit's spec hash against the state's); a source with no schema; a host reference
with no requirement; a reference table over the cell cap or with a row of the wrong width; two entries
in one member under one key; and a document over the byte cap. Through the seam, a payload in another
dialect's tags is never handed to the dialect, and a dialect that cannot describe a body is a named
refusal of its own. Every list is written in a canonical order, so a description given in another order
writes the same bytes, and every empty member is an absent key, so a document for a dialect with nothing
to declare keeps the bytes it would have had before the member existed. Existing records are untouched:
nothing in the decision record's wire moves.

**The criteria member is the set that judged the described fit (D46)**, as it was registered, with its
hash and reason; a fit no set judged carries none. The scorecard itself is not carried: the document
says what a model is and what it needs, and a verdict about it is the record's, not the document's.
**Routines are not a member yet.** The registered routines of data#17 have not shipped, so there is no
record for a routine's definition hash to disagree with; the `routines` member, its definitions in
`describe` and that refusal arrive with them, omitted when empty, so this document's bytes do not move.

The corpus is `conformance/specification-document.json`: one decision record and the writes against it
— a minimal document, every member family, each omission, the canonical order, and every write refusal —
run by `Contract.runDocumentCorpus` with a coverage gate over the member families and the refusal codes.

## D48 — Output snapshots and scorecards cross the execution wire as two observer families, carried and never judged

D46 records what a fitted model says (an output snapshot) and what a pre-registered criteria set
concluded about it (a scorecard) beside the fit, in this library's own record. Neither crossed the
model-execution wire, so a party that held only that wire could join a fit to its statistics and never to
its estimates or its verdicts. The specification now registers both, as the `outputSnapshot` (§5.8) and
`scorecard` (§5.9) document kinds in the observer profile, and this mirror models them. Five rulings
shape the encoding.

**The wire states the content of D46, in the specification's own grammar.** The core codec tags a
shape with `$type` and sorts every member; the specification tags with `kind`, first, and writes a
record's members in declaration order (§3.1, §3.4). The mirror follows the wire and the bridge maps,
never the reverse, so the families are new shapes there rather than this library's bytes re-exported.
A quantity value is one of four closed kinds (`scalar`, `interval` with `low` at most `high`,
`distribution` with at least one bucket, `categorical`); a row's force is `hard`, `soft` with a weight,
or `report`; its strength is `firm`, `typical` or `weak`; its verdict is `pass`, `fail`, or
`unevaluated` with a reason. Every one of the four vocabularies is closed (§7.10), and an unknown value
is refused under its own class, never defaulted, because a guessed verdict has been judged by its reader.

**Both are addressed by the fit they are about.** Each carries the fit's composite key in full and its
`compositeKeyHash`, and a stated address that a recomputation does not match is refused, as for a fit
outcome (§4.3), under the family's own class. The hash vectors of both families are recomputed from the
document's own key. The check is one function in the codec for all three families now that three carry
it, rather than a copy per family.

**Late members from the first day.** A family added after version 1 declares its optional members late
from the start (§3.1 rule 5): a quantity's `scope` and `unit`, and a row's `value` and `margin`, are
omitted when absent, never `null` and never the empty string. An empty scope is the whole model, which
an omitted scope already says, so the mirror writes `Some ""` as omitted and reads an empty scope as
malformed.

**The wire orders and deduplicates what the record preserves.** The record keeps a dialect's quantities
in the dialect's order; the wire sorts them by name, then scope (an omitted scope first), and refuses two
with one name and scope, because `(compositeKeyHash, name, scope)` names one value. Rows sort by criterion
and one criterion has one row. A scorecard's `criteriaHash` is the record's bare hex, carried as an
opaque string rather than a content address: the set does not cross, so no reader can recompute it.

**Verdicts are carried, never reached (§6.3).** Nothing in the mirror recomputes a verdict from a value
and a margin, or folds rows into one number. The one rule about units is the record's: a criterion
compares only where its unit is the quantity's, byte for byte, and where they differ the row is
`unevaluated` and carries no margin (`scorecard-unevaluated-margin`); a distribution is carried and never
compared. A row does not yet name the quantity it read; that is a later late member if a reader needs it.

The bridge does not yet project an output record to these families; the mirror reads, writes and
certifies them, and the projection is a change of its own. The manifest pin moves with the families, in
the same commit, as `Conformance.pinnedManifestDigest` requires.

## D49 — The bridge projects an output record onto the wire, addressed by the fit's wire key, and refuses what the wire cannot carry

D48 gave the execution wire its two observer families and left the projection from the decision record
as a change of its own. This is that change: `Bridge.toWireOutputSnapshot` and `Bridge.toWireScorecard`
take one `OutputRecord` (D46) to an output snapshot (§5.8) and, where a set judged it, a scorecard
(§5.9). Four rulings shape it.

**The address is the fit's wire key, handed in, never rebuilt from the manager's.** The manager's
composite key names a vintage as one string, `datasetId@version` (the bridge's own projection), and that
drops the vintage's content reference. The wire's address is a hash over the whole key, content
reference included (§4.3), so a key rebuilt from the manager's would address a different fit whenever
the vintage was pinned, which is the ordinary case for a registered outcome. The projection therefore
takes the wire composite key of the fit the record is about, the key that fit's outcome carries, and
checks it against the record by reading it back through `toManagerKey`. A key that does not read back as
the record's is refused (`OutputKeyDisagrees`, naming both), never used to re-address the record.

**The record's content is carried as D48 states it, and nothing is reached.** A quantity's empty scope is
the whole model and crosses as an omitted scope; a unit crosses as its canonical text; the four value
shapes, the three forces, the three strengths and the three verdicts map case for case onto their
namesakes; a source crosses as the opaque string the record holds, and so does `criteriaHash`, the
record's bare hex. Quantities are sorted by name, then scope, the whole model first, and rows by
criterion, so the value the projection returns is the value its bytes read back as. No verdict is
recomputed and no row is dropped.

**The card has no time of its own, so it carries the record's.** The record notes one `RecordedAt` for
its snapshot and its scorecard, recorded in one act; both documents carry it. The corpus's
`output-snapshot/snapshot` and `scorecard/scorecard` were written a second apart, so no one record
projects to both: each is reproduced byte for byte from the record at its own vector's time, and that is
what the tests assert, beside `output-snapshot/snapshot-empty`.

**What the wire cannot carry is a typed refusal (`OutputProjectionRefusal`).** Three classes, each
refusing the whole document: `OutputKeyDisagrees` above; `OutputNonFinite`, a NaN or infinite number
anywhere in a value, a weight or a margin, named by where it stands, because no document may carry one
(§3.1 rule 9) and the encoder would otherwise throw; and `OutputUncarriable`, which carries the reader's
own `ReadRefusal` when the projected document breaks a rule of its family. The projection runs the
family's validator from the codec rather than restating its rules, so an inverted interval, an empty
distribution, a quantity twice in one scope, a criterion with two rows and a margin on an unevaluated
row are each refused under the §7.9 class a reader would give them. The manager's types make the other
output classes unreachable from a record: a unit is always canonical text, every vocabulary is a closed
union, and the address is computed rather than stated.

Nothing else moves: no corpus byte, no manifest pin, no existing type or signature.

## D50 — Promotion is a fork, a shadow annotate, and a declare then assent, and a rollback is one more promotion

Several consumers describe one act in their own words: a changed model is proposed, run in shadow beside
the live one, promoted by a declared rule or by a person, and rolled back by promoting the version it
replaced. A refresh loop that refits on new data is one; a person replacing one specification with another
is another. `Promotion` is that procedure once, over the record, and every step is an op the vocabulary
already has. Seven rulings shape it.

**No new op kind.** A candidate is a `Fork` of the version the line resolves to now; the shadow run is an
`Annotate` of the candidate's outcome; a promotion is a `Declare` and then an `Assent`; a rollback is a
promotion. Each step therefore folds, persists, replays and is governed exactly as every other op is, and
the closed vocabulary (and every exhaustive match over it) is unchanged.

**The diff is derived, never stored.** The shadow run records the candidate's outcome and nothing else;
the diff against the live version is a pure function of the two outcome snapshots, named by their
composite keys, so `Promotion.diff` re-derives it from the record on any host and after any replay, to
the byte. An `Annotate` carrying a diff would have been a second route for evidence (D30's argument) and
a second copy of a fact the record already holds. The diff compares a metric only where both sides
report it, finite, in one unit by canonical text (D39, D40); a metric in two units, a non-finite reading
and a metric one side lacks are each named and none is compared. Its canonical JSON is hashed, and a
rule's promotion cites that hash.

**A band is a declared rule over the diff, never a threshold this library holds.** A `PromotionRule`
names its id, its version and who declared it, and lists bands: a metric, the unit it is stated in, which
way it improves, and a comparator — `at-least`, `at-most`, `improves-on-incumbent-by`,
`no-worse-than-incumbent-by` and `within-fraction-of-incumbent`, the labels a refresh loop already declares
its tolerances in, with the live version as the incumbent. Every band must hold. A rule with no band
promotes nothing, a rule that names no declarer promotes nothing, and a band that cannot be read (a side
lacks the metric, a reading is non-finite, a unit is not the band's) is unreadable, never held. The two
absolute comparators are `ValueAtLeast` and `ValueAtMost` in the type, because `AtLeast` and `AtMost`
already name a gate's direction here and a second pair would shadow them for every caller that opens the
namespace. A floor that rejects a candidate outright is the consumer's: this procedure decides only
whether a rule may promote, and a candidate it declines stays exactly where it is, for a person.

**Only a refit is promoted by rule.** A refit is a candidate with the live version's dialect and spec
hash: the data, the seed or the provider moved, the decision did not. Anything else is a
re-specification, and a person promotes it, always. A rule also promotes only a fork of the version the
line resolves to at the moment it is asked; a candidate forked from a version the line has since left is
a person's to judge. A line's first version is a person's too, since there is nothing for a rule to
compare it with.

**A promotion is a declaration against the line and an endorsement by the line's party, at one
instant.** The declaration names the reserved invariant `line:<name>`; the assent is an `Endorse` by the
party class the consumer declares for the line, which is policy data, so who may move a line is answered
by the default-deny table that answers every other "who may" (`Promotion.capabilities` is the grant, and
`Promotion.submit` checks it, the party's declaration and the fold, all or none, before anything is
appended). A rule signs the assent `rule:<id>@v<version>` and the declaration carries its declarer, so the
record names the rule and the person it acts for; a person signs both. Two consequences are deliberate. A
promotion's declaration appears wherever declarations are read, because it is one — a stated, signed
departure of a branch from what the line was — and the reserved prefix tells it from a dialect's. And the
endorsement counts toward consensus, because promoting a version is standing behind it.

**The line is a read over the record.** `ModelLine.read` pairs each line declaration with the line
party's endorsement of the same state at the same instant, orders the pairs by that instant (Ordinal, so
instants are written in one form, ISO 8601 UTC; ties in exploration order), and gives each its prior and
whether it was a refit. `history`, `current` and `resolveAt` follow from it. A new promotion must be
strictly later than the line's latest, so the order is the record's and never a tie-break. A rule
promotion that is not a refit of its prior is disregarded and named rather than honoured, so the rule
holds of any record and not only of what this builder writes.

**A rollback is one more promotion.** `Promotion.rollback` has a person promote the version the current
one replaced. Nothing is removed: the history reads `v1, v2, v1`, every earlier as-of still resolves as
it did, and rolling a rollback back is the same act again.

The contract pack gains one law, `promotion`, and the procedure names no domain statistic, which a test
over its source holds.

## D51 — Branch and bound, honestly: a front over statistics and outputs, and pruning as three recorded curation kinds

A search over model space wants to bound: to stop expanding a branch once it cannot lead anywhere. In this
space a true bound rarely exists. Adding a control can repair a wrong sign, so a branch that fails does not
prove that its subtree fails, and a search that deletes or silently skips a failing branch has thrown away
the one place the repair could have been made. So the search prunes in three recorded ways, never by
deleting (D2), and the comparison it prunes against is a front that names what the evidence cannot
separate, never a winner (D38). Ten rulings shape it.

**No new op kind.** Each prune is a `Curate` whose verdict carries its grounds: `CurationVerdict` gains
`KillByCriterion`, `SetAside`, `BudgetExhausted` and `RemedyReentry`, each with a record of what it rests on.
Curation is already a log (D3), already folded, persisted, replayed and governed, so every prune is too, and
`ExplorationOp`, `OpKind`, the fold order and the policy table are unchanged. On the wire the grounds are one
`grounds` object beside the verdict, omitted for the four bare verdicts, so every curation the library wrote
before encodes to the bytes it did. The builders (`Pruning`) check the grounds against the record and return
the op; they append nothing.

**A kill by a hard criterion names the criterion and the value, and it stands.** `killByCriterion` builds
the op only for a hard criterion of the current registration whose row on the branch's most recent scorecard
on the vintage records a failure; the grounds carry the criterion id, the set's hash, the fit, and the value
and margin the row read. The fold then holds two things of every replay. A `Keep` cannot lift it
(`KilledByCriterion`), because the kill is a judgement under rules that were registered before the fit, and
quietly reversing it would be the rule change D46 requires a reason for. And the branch refuses every move
into it — fork, cherry-pick, proposal — except the one a remedy grants. A plain `Kill` keeps its meaning: a
person's verdict, revivable as before.

**Re-entry is through a remedy for that criterion, and it grants one move.** `RemedyReentry` is recorded on
the killed branch and names the remedy, the move, the move's op kind, the criterion and the id of the one
child it admits. The fold refuses a re-entry whose criterion is not the kill's (`RemedyMisdirected`), and a
child id already in the record; it then admits exactly that child, made with exactly that kind of op, and no
other. The parent stays killed: the repair is a new branch, with its own fit and its own scorecard, and the
record keeps both. The builder (`reenter`) refuses a remedy the catalogue does not hold, one that repairs no
failure of the kind the criterion expects, and a move the remedy does not name. Which moves repair which
failures is model knowledge, so the manager does not hold it: the dialect declares it, and the manager checks
a re-entry against the declaration and never decides what a move does to a payload.

**The remedy catalogue is the seam's optional tenth obligation, at 1.4.** The phase text numbered it the
eighth; output projection and model description took the eighth and ninth (D46, D47) before it landed, and
the obligation is numbered in the order it arrived. `IRemedyCatalogue` is a separate interface (D28): each
remedy repairs failure patterns — an expectation kind on one of the dialect's output quantities, which the
quantity must admit — and names typed moves, each a fork or a cherry-pick with an id the dialect owns. A
dialect written against an earlier minor does not implement it, keeps compiling and keeps conforming; for it
`Seam.remedies` is empty, so a branch a hard criterion killed is reached by no remedy and stays killed, which
is what it was before the catalogue existed. The harness gains a `remedies` family: the catalogue's shape
(ids distinct, each described, each repairable, each naming distinct described moves) and, per corpus
fixture, the remedies the catalogue must name for a pattern, read three times. A corpus that carries remedy
fixtures for a dialect that declares none fails, so a declined obligation cannot read as a met one. The
reference dialect and the Compute dialect decline it and conform; both corpora re-emit with the new tag and
nothing else.

**Set aside by dominance names the alternative and the axes, and returns by derivation.** `setAside` builds
the op only for two branches that were alternatives (`Vintage.wereAlternatives`), both compared on the front,
where the named one dominates the other on every declared axis; the grounds carry the dominating branch, the
axes, the set's hash and the vintage. The front reads no curation, so a set-aside branch whose domination is
gone — the rules changed, or new evidence arrived — is on the front again without any op, and
`setAsideReview` and `returned` say which set-asides still stand. Return is a read, not an act, because the
condition it depends on is a read: an op recording it would be a second copy of a fact the record already
holds, and would go stale the moment the evidence moved again.

**Budget exhausted names the budget and the branches left unexpanded, and rejects none.** `budgetExhausted`
records one curation per branch, each carrying the budget's name, its limit and what was spent, and is
refused for a budget with no name or one that has not run out. Such a branch is not killed — `isKilled` is
false, and the front still compares it — because running out of budget is a fact about the search, not about
the branch. `unexpanded` lists them with their budget, so a report says what was not looked at.

**The front is what no eligible alternative dominates under the declared criteria, and is never called
best.** A `FrontDeclaration` names the vintage, the statistical axes (a diagnostic, the direction it improves
in, and its unit, D40) and an optional tie-break; the other axes are the current registration's soft
criteria, each read as its row's margin. A branch is compared only when it is fitted on the vintage, the
vintage is not its first (in-sample, D32), every gate on that fit held, its scorecard on that fit was judged
by the current registration, no hard criterion failed, and every axis reads finite and in its unit. Report
criteria inform and are not axes. Everything else is named with its reason in `Excluded`, never dropped. A
branch dominates another when it is at least as far inside on every axis and further on one; the members are
the compared branches nothing dominates, and the dominated name every branch that dominates them. The
vocabulary is the relation's: "not dominated under the declared criteria". A test over the front's own field
and case names, and over its one sentence, holds the indistinguishability ban list against it (D38), less
"score", which is D46's name for a judged output record. `counts` gives, per criterion, the branches its kills
name and the branches it demoted — on the front read without it and not on the front read with it — so a
result can say how much of it each criterion made.

**A tie-break proposes and resolves nothing.** A declared `Lexicographic` or `Weighted` tie-break fills
`Proposed` with the one member it separates from the rest, or with nothing when it separates none; the
members, the dominated and the excluded are exactly what they are without it. The choice between members is a
person's, recorded through assent (D36), and the front's sentence says so.

**One set judges a comparison, and a front is per sibling.** Comparing scorecards judged by different
criteria sets is not yet defined in this library (a later phase, data#47, defines it); until it is, dominance, the counts, the kills a count
reads and the third tension axis all read scorecards judged by the current registration only, and a card
judged by a superseded set is excluded as `NotJudgedUnderCurrentRules`, naming the set that did judge it. The
second ruling settles whether a forest's invariants are an axis. They are not: `forestFronts` reads one front
per sibling. A front whose membership depended on a finding about another sibling's record would let one
sibling's evidence move another's position, which D26 rules out; and an invariant finding is binary and is
downgraded by a declared divergence (D27), not graded, so it has no margin to compare along. The invariants
stay where they are read, beside the fronts.

**The tension surface gains a third axis, statistics against outputs.** `PartyAssent.outputTension` reads
one fit — the most recent gated outcome and the scorecard judged on that same fit by the current
registration — and reports when every gate held while a hard or soft criterion failed, or when a gate failed
while every acting criterion that could be compared passed. As with D37's two axes neither side is the
other's error, nothing is folded into the existing tensions, and a report row acts on neither.

## D52 — The guided record: provenance from op to mandate to turn, grants under a fixed floor, decision cards, and the agreement rate by kind

A practitioner and an agent can work on one decision record, with a dial between doing the work by hand and
delegating it. Whatever the conversation causes, the record holds, so closing the conversation loses no model
state. This library holds the record's half: what was done under whose authority and why, the questions put
to the practitioner, and the answers. The agent, its prompts and the policy an application chooses live in
the application. Eight rulings shape it.

**Four new op cases, and why the vocabulary had to move.** D50 and D51 each added nothing to the vocabulary,
and this decision does, for reasons the existing ops cannot carry. A grant is an act with an author and an
instant, and the ops made under it must be held to it on every replay, so it is recorded as an op (`Mandate`)
rather than held as policy data a replay cannot see. A card and its answer are acts too (`Card`, `Answer`):
an answer is the practitioner's verdict, and a grant can end at a card, so both have to sit in the history
in order. And an op's provenance has to travel in that op's bytes, which no existing op has room for. It is
`Under`, a wrapper rather than a field on thirteen records: it names the mandate and the dialect move and
holds the op unchanged, its kind is the kind of the op it wraps (`OpKind` gains `mandate`, `card` and
`answer`, not `under`), and on the wire it is one `under` key on the wrapped op's own object. So an op made
under nothing encodes to the bytes it always did, and the history mints the node ids it always minted: a byte
pin over an op, a folded record and two node ids (one a cherry-pick's merge) holds it. The exhaustive matches
in the fold, the session and the contract pack each gained the new cases; nothing else moved with them.

**Provenance is a chain: op → mandate → turn.** Every op already records its actor on its history node, and
an agent's actor names the model and the person it acts for. A mandate is a run or a grant, and records the
turn that opened it — an opaque reference the host supplies, and whether the practitioner instructed it or
the agent proposed it, with the agent's stated reason. The fold attributes each op made under a mandate to
it (`Guidance.Attributions`: the mandate, the op kind, the branch made or acted on, and the move), so
`Provenance.behind` answers, for any branch, the run or grant and the turn behind it, and `Provenance.ofBranch`
every attributed op on it. A run widens nothing: under a run the capability table answers as it does for
any op, and the run only records why the work happened. A grant is the authority for what it carries.

**A grant is held to its terms by the fold, and stops when used up.** Its terms are a scope (the whole
record, or named branches and every branch descended from them), the acts it carries (dialect move kinds,
which each move made under it must name; fitting; each of D51's prune kinds), a fit budget with its compute
class (opaque here), an expiry (when spent, at an instant, or at the next decision card posed under it), and
the confirmation card it follows where one is required. The fold refuses an op outside them by name
(`OutsideGrant` with the breach), and once the fits are spent the next fit is refused (`BudgetSpent`): a
grant is never extended silently, and a new grant is a new act by its issuer. A plain `Kill` is not a prune
(D51: it is a person's verdict), so a grant prunes only by the recorded kinds it carries. The fold has no
clock, so an instant expiry is checked where the op is submitted (`Session.submitUnder`, against the
instant the host supplies), and `Grants.progress` reports fits used and left and whether the grant is open,
spent, ended at a card or lapsed. Work done under a grant is ops, so undoing it is re-curation, never
deletion (D2).

**The history chains every grant.** An op under a mandate takes the mandate's last node as a parent beside
its own line, so a grant and the ops under it form one chain in the history. Any replay that folds an op
under a grant has already folded the grant and every earlier op under it, which is what makes the budget and
the card that ends a grant read the same on every line and on every reload, and a mandate that follows a
confirmation card descends from that card's answer for the same reason. The fold order ranks a mandate, a
card and an answer first, and an op under a mandate as the op it wraps.

**The floor is fixed: approval, assent, publication and a change of criteria are never delegable.** These
are the acts by which a person stands behind the record — a verdict that settles a branch or a question
(`Keep`, a plain `Kill`, resolving a proposal, answering a card), a party's position (`Assent`), a statement
in the record's name (`Declare`, of which a promotion is one, D50), and the rules a run is judged by
(`Register`, D46). Delegating any of them would let the record say a person stood behind something no person
looked at, which is the failure the whole record exists to prevent. So the floor is not policy data. The fold
refuses, by name (`NeverDelegable`), a grant whose acts ask for one (`Delegate` is a constructible act so
that asking can be refused) and any op under any mandate, run or grant, that performs one; the grant policy
refuses a grant that carries one, and refuses itself, for every grant, when a kind it declares names one. A
test drives every floor act against every declared policy shape, and through the fold with the policy gate
stepped around.

**The grant policy is the application's, enforced here, with default deny.** A `GrantPolicy` declares the
grant kinds that exist (the acts each may carry, whether it needs a confirmation card, its default and
maximum fit ceilings) and who may grant. `Session.submitMandate` records a mandate only through it.
`GrantPolicy.none` declares nothing, so with no declared policy nobody may grant and nothing beyond what the
capability table already allows — answer, explain, show and propose — is delegated. A confirmation is a card
the practitioner answers with `confirm` before the grant is recorded; the grant names it, and the fold
refuses the grant until that answer is in the record.

**A decision card is a record, and an answer is a curation reason.** A card has a decision kind, one
sentence, options (a branch, a prune of a branch by one of D51's kinds, or an action in the host's words),
each with the fit whose scorecard it rests on — by the fit's composite key, so the scorecard is the branch's
own output record for that fit (D46), referenced directly — and its cost, the recommended option, the
reasoning, and what was not tried. An answer chooses an option and gives a reason in the practitioner's words,
and `Decisions.curation` makes that reason the curation reason of the curation it leads to. No decision is
made by default: an unanswered card blocks only what depends on it — a grant that names it as its
confirmation, or one that ended at it — and the branches its options name stay open to work. Across a
forest, `Forest.cardGroups` groups pending cards of one kind, and `Forest.batchAnswer` builds one answer op
per covered sibling, each naming the batch and recorded in that sibling's own record (D26: no op names two
siblings), and lists every other member as an exception with why — excepted, already answered, or not
offering the option — for an individual answer. A grant over a forest is likewise the same grant recorded
once per sibling (`Forest.grantEach`).

**The agreement rate is a read, per decision kind.** Over answered cards: how many took the recommendation,
how many overrode it, and how many carried none (left out of the rate, since there was nothing to agree
with), with a batch answer counted once per sibling it covered, because each sibling recorded its own. It is
evidence for widening autonomy, and only the practitioner widens it: nothing here reads the rate to change
what a grant or a policy allows.

## D53 — A post-fit routine is a registered, validated, versioned entry in the record, and every quantity it computes cites it

Some quantities a criterion reads are not read off a fitted artifact; they are computed from it after the
fit — a decomposition into contributions, a response curve, an elasticity table. A quantity is only as
trustworthy as the computation that produced it, and a computation nobody named, versioned or checked
cannot be audited, compared across runs or held to a standard. So such a computation is a **routine**:
named, versioned, content-addressed, validated against reference vectors by a person, and cited by every
quantity it produces. Nine rulings shape it.

**A routine registration is a decision-record entry, not a host registry.** Its identity is the triple
`(id, version, definitionHash)`: the hash is the dialect's content address of the routine's definition,
and the id and version are how a person names it. The register is a fold over ops in the record
(`Exploration.Routines`, a `RoutineBook` of entries in registration order), so it replays, persists and is
governed exactly as every other part of the record is, and a host's own catalogue of routines is an input
to a registration, never a substitute for one. A registration states the dialects it applies to, the
output quantities it produces, a reason, and who registered it when.

**The lifecycle is `Registered` → `Validated` → `Retired`, and every transition is an op with an actor
and a reason.** `RegisterRoutine` starts a routine `Registered`. `RecordValidation` records a run against
a reference-vector set — the set's hash and each vector's result — and is refused by name where it cites
another definition hash than the record registered (`RoutineHashMismatch`). `ValidateRoutine` accepts a
recorded run: it names the run's vector-set hash, and is refused where no run with that hash is recorded or
any of its vectors failed. `RetireRoutine` withdraws the routine; a retired routine takes no further run,
validation or retirement. "Superseded" is not a status but a read (`Routines.supersededBy`): a later
version naming this one as its predecessor. `Routines.statusAt` and `Routines.validAt` answer which status a
version had, and which version of a routine was valid, at an instant, from the transitions' own times.

**Validation is a person's act, held in three places.** The op names who accepted the run, as a person, a
policy or a peer; the fold refuses a policy or a peer by name (`ValidationNotByPerson`). An agent node
submitting the op is refused by `Session.submit` whatever the op names, because the node's actor is the
record's statement of who acted. And validating a routine joins the never-delegable floor (D52) as
`ValidatingRoutine`, so no grant carries it and no op under any mandate performs it: passing the vectors is
necessary, and a person standing behind the result is what makes it sufficient.

**Only a validated routine's quantities act.** A hard or soft criterion — and so the indistinguishability
filter and the front, which read a scorecard's acting rows — may judge a quantity only where its routine
is `Validated`. Soft criteria are held to it as well as hard ones, because a soft criterion acts on the
front, and a front ordered by an unvalidated computation is the silent influence this decision exists to
prevent. An unvalidated or retired routine's quantities are still shown: the row carries the value, names
the routine and its status, and is `Unevaluated` with the reason and no margin, while a `Report` criterion
over the same quantity is judged as ever. `Criteria.evaluateUnder` takes the routine standing as a
function, so the evaluation stays pure; `Scoring.judge` evaluates under the record's register.
`Scoring.register` refuses a hard or soft criterion naming an unvalidated routine (`UnvalidatedRoutineActs`),
and `Scoring.score` refuses a scorecard any of whose acting rows was judged over one, so a caller that
computed a card by hand cannot record what the register forbids. These checks sit one layer out from the
fold, as D46's do: the fold checks nothing whose answer depends on what a different line of the record
registered, so every line replays identically.

**Every snapshot quantity cites its routine, and the set's hash covers the routine a criterion reads.** A
`Quantity` carries an optional `RoutineRef`; a `Criterion` names the routine it reads, and reads only that
routine's quantities. Once a record registers any routine, a recorded snapshot quantity with no routine
reference is refused (`UnattributedQuantity`); a record that registers none reads exactly as before. A
citation must resolve to the registration under that hash and to a routine that declares the quantity
(`QuantityNotProduced`). Because the routine is part of the criterion's canonical encoding, the set's hash
covers it (D46's pre-registration), so swapping a routine mid-run is a change of rules that needs a reason
and shows on every later scorecard; a criterion that names no routine encodes to the bytes it did, and a set
of them keeps its hash.

**The binding is an optional eleventh seam obligation, and the seam moves to 1.5.** The phase that asked
for this called it a refinement of the output-projection obligation; that obligation is the eighth
(`IOutputProjection`, D46), and changing its members would stop every dialect implementing it compiling — a
major change on D14's only test. So the refinement is a separate interface, `IRoutineCatalogue`, on D28's
pattern: a dialect declares its routines (each identity with a description and its output quantities, each
one its output catalogue declares) and binds each to an implementation (`Run`). `Seam.runRoutine` checks
the record's registration and the dialect's declaration before the run, refusing by name a routine the
record does not register under the cited hash, a retired routine, a routine the dialect does not bind
(`NotBound`) or binds under another hash (`BindingHashMismatch`), and a run that reports a quantity the
routine does not declare; it stamps every quantity the run reports with the routine. A dialect that does not
implement the interface declares no routine and keeps compiling and conforming, which makes the change a
minor one: 1.4 → 1.5. The conformance corpus gains a `routines` family whose vectors cover a registered
run, a binding hash mismatch, an unvalidated routine feeding a hard criterion (refused), a validated one
(admitted), retirement, and a derivation reproduced and refused; the reference dialect binds one trivial
routine, an additive decomposition of its estimates into each term's share, in two versions.

**A new version names its predecessor, and its derivation is checked, not trusted.** A registration may
carry a derivation: the predecessor's identity and the edit that produced the new version, as an opaque
payload the dialect supplies (for a dialect whose routines are pipelines, the pipeline edit). The definition
hash stays the identity, and the derivation is the explanation. The fold refuses a predecessor that is not
registered, or is another routine, or is the same version. `Seam.registerRoutine` asks the dialect to apply
the derivation to the predecessor (`ApplyDerivation`) and refuses a derivation whose result is not the new
version's hash (`DerivationDisagrees`). The validation record carries the registration's derivation beside
the new vectors' results, so the person validating a version sees what changed beside how it tested.

**Re-validation on change, and a re-score is an explicit op.** A new version starts `Registered`, whatever
its predecessor's standing. Scorecards judged through a retired or superseded version keep their bytes and
keep naming the version they were judged by. Recomputing one is `Rescore`: an output record for a fit
already scored, carrying the reason for the re-score (`OutputRecord.Rescored`), appended beside the record it
follows, which stays. The fold refuses a re-score of a fit never scored (`NothingToRescore`) and one with no
reason (`UnreasonedRescore`), and `Scoring.rescore` builds it under the same checks as a score. Every reader
of a fit's record reads the latest one for the fit's key — `Scoring.outputOn` and the document did already,
and the front and party assent's output tension now do — so a re-score is visible where it matters, and a
`Score` is still refused for a fit already scored. A re-score needs the same grant act as a score.

**The specification document names its routines, and refuses a routine whose hash disagrees with the
record.** D47's document gains a `routines` member: every routine the description states
(`ModelDescription.Routines`) and every routine a quantity on the described fit's latest record cites, each
resolved against the register, with its status, its outputs and the vector-set hash it was validated with.
A stated routine the record does not register is refused (`RoutineNotRecorded`), and one whose definition
hash disagrees with the record is refused naming both hashes (`RoutineDisagrees`) — the fifth write refusal
data#20 deferred to this decision. A document over a fit that cites no routine encodes to the bytes it did.

On the wire every addition is a new key or tag omitted when it carries nothing: the five ops, a quantity's
`routine`, a criterion's `routine`, a row's `routines`, an output record's `rescored`, the record's
`routines` register, the document's `routines` and the new refusals. Byte pins over a stamped snapshot, a
criterion naming a routine and the routine ops sit beside the existing pins, which do not move. Two seams
outside this repository do not yet carry the citation and are recorded as follow-ups rather than built
against an invented shape: the model-execution specification's output-snapshot family has no routine
reference member, and the bridge's projection onto it (D49) carries a quantity's value and not its routine.
(Both are closed by D65.)

## D54 — The recreate check names every missing piece, re-mints through the dialect, and records a format migration; the readable view is a projection that judges nothing

A model specification document (D47) states what a model is and what it needs. Two questions follow for
a person handed one, before anything is run: will it rebuild here with the same hash, and what does it
do? Both are answered in this library and through the dialect seam, and neither is stored. Seven rulings
shape them.

**The check is pure over ports, so a host brings its own environment.** `Recreate.check` takes a
`RecreateHost`: the dialects it holds (`DialectOf`, each a `DialectBinding` — the seam's answers as data,
which `Seam.recreating` builds from any dialect), its evaluators (`EvaluatorOf`), its host-function
registry (`HostFunctionOf`), its source resolution by role (`SourceOf`) and the derivation chains it can
replay (`DerivationsOf`; `Recreate.derivationsFrom` reads one from a decision record). The library reads no
file, no clock and no network. `InMemoryHost` with `RecreateHost.inMemory` is the reference implementation
of every port and the shape the corpus states a host in. The host-function registry is a port rather than
a dependency because the substrate's own host-function registration had not shipped when this was built:
the port asks only what a registry must answer (what is registered under a name and version, with its
signature, exactness class and vector-set hash), so the finding cases are fixed now and a real registry
binds the port without changing them.

**The answer is `Recreatable`, `Migrated` or `NotRecreatable`, and never "partly".** Fourteen findings,
one per piece, each naming the piece and the two values that disagreed (a held value is absent where the
host holds nothing): `DocumentVersionUnsupported`, `DialectMissing`, `SeamSkew`, `FormatUnreadable`,
`EvaluatorOutOfRange`, `HostFunctionAbsent`, `HostFunctionDiffers`, `SourceAbsent`, `SourceSchemaDiffers`,
`SourceVintageDiffers`, `ReferenceTableCorrupt`, `RoutineDefinitionDiffers`, `DerivationBroken` and
`SpecHashMismatch`. A document that fails one is not recreatable here; there is no score and no
"mostly".

**The order is eight steps, and a failing step does not report its consequences.** The
document version; the dialect, its seam and the format it reads; the evaluator ranges; each host function;
each source by role, schema then vintage; each reference table re-addressed; each routine's definition and
its derivation chain; the spec hash. Findings are reported in that order, all of them. Three gates keep a
removed or altered piece reported by the one finding that names it: an unsupported document version ends
the check, since none of its members can be trusted to mean what this reader means; a missing dialect, or
one targeting a seam this host does not implement, is asked nothing further (no format, routine or mint
finding follows from it); and a body the dialect cannot read is not minted. Within a routine, a definition
that differs is not also reported as a broken derivation.

**The check may recompute a hash, and it is the one place this library does.** The execution
specification's rule that nobody checks a hash they were handed binds an executor, which must take the
submitter's word. The party running this check is the minter's successor — about to depend on the model,
re-deriving what it will depend on — and it recomputes through the same dialect `Mint` the minter used,
over the body the document carries. The body is still read only through the dialect: the manager never
parses it. Reference-table addresses are the manager's own (D47) and are re-minted by the manager.

**A format migration is recorded, never reported as a match.** A body is read through the dialect's own
importer and projector — obligation 4 is already "the migration path" — and the dialect's description of
the projection names the format version it now writes. Where that is the version the document states, the
body is read as written and its hash re-minted; where it is another, the result is `Migrated` with both
format versions, the old hash, the new hash and the body as the current format writes it. The old hash is
still re-minted over the old body, so a migration of a corrupt document is a `SpecHashMismatch`, not a
migration. A body that does not import, imports with residue (a migration that drops something is not
one) or does not project is `FormatUnreadable`. No new seam member is needed for any of this.

**Portability is derived, not stored.** `Portability.ofDocument` reads the document's host-function
requirements: `Portable`, or `RequiresHostFunctions` naming each as `name@version`. A stored member would
be a second statement of what `hostFunctions` already says, free to disagree with it, and would move every
document's bytes for nothing; derived, the claim is on the document by construction, the readable view
prints it, and the check holds it to account (a portable document needs no registry at all).

**The readable view is a projection, judges nothing, and its body is the dialect's.** `ReadableView.project`
writes the content address in the header, one line per host-function requirement immediately after it,
then the manifest, the portability claim, the body, the functions, host functions, sources, reference
tables, routines, criteria and provenance, as titled sections of lines. It carries no verdict, no score and
nothing the document does not say, and it is recomputed rather than stored. The body is rendered by the
optional twelfth seam obligation, `IReadableBody.Render : SpecPayload -> Result<ViewSection list, string>`:
it reads the projected payload, as `IModelDescription` does, because a description has nothing of the body
to render. Where the dialect declines it, cannot run, or cannot read the body, the view shows the body as
written beside the reason. The seam tag moves 1.5 → 1.6, a minor on D14's test, by D28's construction: a
separate interface, so every earlier dialect keeps compiling and conforming. The reference dialect binds
it trivially; the Compute dialect declines it.

The conformance corpus `conformance/recreate.json` carries one vector per finding, a recreatable document
and a migration, run against the reference dialect, a stale-seam mutant and the `ConstantHash` mutant (the
dialect whose `Mint` disagrees). The dialect corpus gains the readable-body checks
(`DIALECT-RENDER-DECLINED`, `-FAILED`, `-NONDETERMINISTIC`) and re-emits with the new seam tag. Nothing on
the document's wire moves: the document version stays 1 and no member is added.

## D55 — Every reject class the specification tabulates has a vector; a class no document provokes is named, not tabulated

The specification's §5.3 and §5.5 named three reject classes this library's `Codec.RejectClass` carries,
`submission-gate-duplicate`, `query-status-unknown` and `query-cursor-invalid`, and §7.9 tabulated none
of them, so the corpus could not tell a reader that refused them under another name from one that refused
them correctly. Three rulings follow (data#51).

**Two of the three are document-detectable, and now have a row and a vector.** A submission with two gates
of one name and a query naming a status §7.7 does not register are each refused by rule, and this
library already refused both under their own class; the corpus run certifies them against the re-pinned
manifest. The status vector names a lexically sound status, so only the registry refuses it: §7.7 is open
for addition, and the schema enforces only the lexical rule.

**`query-cursor-invalid` and `vintage-content-ref-mismatch` have neither, by design.** A cursor is opaque
and is refused against the cursors the executor issued; a carried content ref is refused against the
executor's own resolution. A reject vector is one document, so neither can be one, and §7.9 says so rather
than leaving the absence to be rediscovered. This library's reader refuses neither, because neither is a
property of the document it reads: both belong to the executor behind the port. (Both have a row and a
vector since D64, of a kind that states the executor's side.)

**The specification now checks its own coverage.** Its validator refuses a §7.9 row with no vector and a
reject vector naming no row, so a class the text names and tabulates cannot again go unexercised. Nothing
moves on the wire: no vector, digest or fixture changed, and the manifest pin moved only for the two added
lines.

## D56 — A scorecard row names the quantity it read, by its address in the snapshot and its unit, as a late member

A row recorded a criterion's verdict, value and margin (D46) and not which quantity of the snapshot it read,
or in what unit. A reader holding a scorecard and a snapshot could join a row to its quantity only through
the criteria set the card cites, and a host that reads scorecards over the execution wire may not hold
that set (D48 left this open as a later late member). Four rulings (data#53).

**The row names the quantity it read, and only that.** `ScoreRow.Quantity` is a `QuantityRef`: the
quantity's `Name` and `Scope`, which address it in the snapshot, and its `Unit`, which is the unit of the
row's value and margin. Scoring fills it from the read itself, the same read that fills `Value`, so a row
names a quantity exactly where it shows a value: a row whose quantity was absent, was stated in another
unit than the criterion, or that read an ordering over several scopes names none. It is the snapshot's
quantity, not the criterion's restatement of it, so a shape row, which reads a label without comparing
units, names the unit the quantity states. Nothing reads the member to reach a verdict; it is a reference,
carried.

**On both wires it is optional and late.** The core codec writes a `quantity` key, `{name, scope, unit}`
with scope and unit omitted where a quantity's would be, and omits the key where the row names nothing, so
a row scored before this change keeps its bytes; tests pin both cases. The specification's §5.9 adds the
same member to `scoreRow` as a late `quantityRef`, last in the row, with a new round-trip vector,
`scorecard/scorecard-quantity`, emitted by the emitter, and one new reject class, `scorecard-unit-invalid`,
for a unit that is not canonical unit text: the unit is compared as text with the snapshot's, so two texts
for one unit would break the join the member exists for. No existing vector moved. The mirror reads and
writes it, the bridge projects it (the whole model's empty scope by omission, a unit by its canonical
text), and the bridge reproduces the new vector from a card `Criteria.evaluate` scored.

**A row without it names nothing, and a reader does not guess.** Such a row is joined to its quantity only
through the criteria set its card cites, by a reader that holds that set; it is never joined by its
criterion id, by a value that happens to match, or by another row. This library's reader keeps `None`, and
its projection writes nothing.

**The routine citation is not the same change, and is not made here.** D53 put a routine reference on each
quantity and routine citations on each row, and the bridge drops both, because the wire has no member for
either. They were weighed as one optional-member change with this one and are not: a citation carries a
routine reference and a status, and the wire has a shape for neither, so it needs a reference shape and a
closed status vocabulary of its own (§7.10, with its reject class); and what a row cites is the routine
behind the quantity it read, which the snapshot's own quantity would carry first, in the output-snapshot
family. That is one later change across both families, not a second member on the row. The bridge keeps
dropping both until it is made. (D65 makes it, and leaves the status behind rather than giving it a
vocabulary.)

In the types the change is breaking: `ScoreRow` gains a field in both the manager and the execution
package, and each gains a `QuantityRef` record. The contract pack's two pins on a scored card move to
carry the member, the specification-document corpus re-emits with it, and the execution tier's manifest
pin moves with the specification it snapshots.

## D57 — The 0.8.0 floor moves to Core 0.46.0 / Compute 0.50.1 as one pair, and the mirror carries `providerRefused`

Two changes close out the `0.8.0` draft (data#61).

**Core and Compute move together to `0.46.0` / `0.50.1`.** D45 held `FuaranCoreVersion` at `0.41.0`
while `FuaranComputeVersion` sat at `0.44.0`, because the Core and Compute families must resolve one
Core across every package here. `Fuaran.Compute.* 0.50.1` is published on `Fuaran.Core 0.46.0`, so
the hold lifts and both properties move in one commit: `FuaranCoreVersion` `0.41.0 -> 0.46.0` and
`FuaranComputeVersion` `0.44.0 -> 0.50.1`. Crossing Core `0.41.0 -> 0.46.0` required no source
change in any package. Crossing Compute `0.44.0 -> 0.50.1` moved `GlmControl` from
`Fuaran.Compute.LinearAlgebra` to `Fuaran.Compute.Regression`, so `Fuaran.Modelling.Compute` replaces
its direct `Fuaran.Compute.LinearAlgebra` reference with `Fuaran.Compute.Regression` and calls
`Regression.GlmControl.create`. The dependency rule of D45 is unchanged — `Fuaran.Modelling`,
`Fuaran.Modelling.DialectSeam`, and `Fuaran.Modelling.Execution` reference no Compute assembly — and
every project restores a single `Fuaran.Core 0.46.0` graph with zero version-downgrade or
nearest-match warnings. No byte any codec or conformance corpus writes moved.

**The execution mirror follows the specification's `providerRefused` case (D23).** The
model-execution specification registered the `providerRefused` refusal class (§5.7.1, carrying a
§7-lexical `reason` identifier and `detail`), the `refused` outcome lifecycle status (§7.7), the
late `refusal` member on `fitOutcome` (§5.4, carried when and only when `status` is `refused`), and
two reject classes (`outcome-refusal-mismatch` and `refusal-provider-refused-malformed`, §7.9). Per
D23, the manifest pin is never advanced without mirroring what moved: `Refusal` gains
`ProviderRefused of reason: string * detail: string`, `Registry.outcomeStatuses` gains `"refused"`,
`FitOutcome` gains `Refusal: Refusal option`, `Codec` encodes and decodes both (emitting `refusal`
as a late member after `status` and omitting it when `None`) and validates `outcome-refusal-mismatch`
on outcomes and `refusal-provider-refused-malformed` wherever a refusal rides (refusal document,
receipt, outcome, outcome page), and `Conformance.pinnedManifestDigest` advances to the corpus
carrying those vectors in the same commit. Per D24, `Fuaran.Modelling.BackendRefusal` is not widened:
`Bridge.toManagerRefusal` narrows `ProviderRefused` to `BackendPolicyRefused "wire:providerRefused"`.
In the types the mirror change is breaking (`FitOutcome` gains a field and `Refusal` gains a case),
and on the wire it is additive — every existing vector keeps its bytes.

## D58 — Default-deny grant admission, single-use terms-bound confirmation cards, reload validation, and numerical soundness guards

Phase 69 closes grant-authorization bypasses, replay gaps, and numerical/input-validation defects across the
manager and Compute dialect, opening the `0.9.0` draft past tagged `v0.8.0`.

**`Grants.needs` is default-deny, and fit budgets meter every fit-class op.** Previously `Grants.needs` ended
with a wildcard `_ -> Ok None`, admitting any operation not explicitly matched (`RetireRoutine`,
`RegisterRoutine`, `RecordValidation`, `Propose`, `Card`, `ReturnTo`, `Curate Note`, `Seed`) even under an
empty-acts, zero-fit grant. `Grants.needs` now returns `Error (NotDelegable (Op.kindName u.Op))` for every
operation outside the explicit delegable set (`Fork`, `CherryPick`, recorded prune `Curate` kinds,
`RemedyReentry`, `Annotate`, `Score`, `Rescore`, `Replay`, and one `Card` strictly when `Expiry = AtNextCard`
and `Acts` is non-empty). `Grants.fitsUsed` and `Grants.admit` now meter `Annotate`, `Replay`, `Score`, and
`Rescore` against `Budget.Fits`, and negative `Budget.Fits` is refused in both `Grants.record`
(`MalformedGrant`) and `GrantPolicy.authorise` (`InvalidBudget`).

**Confirmation cards are single-use and bound to `Grants.termsDigest`.** `Grants.termsDigest` computes the
canonical SHA-256 digest of a grant's terms (excluding `Confirmation`), and `Grants.confirmationAction`
formats `"confirm-grant:" + termsDigest t`. `Grants.record` refuses any grant whose confirmation card was
already used by a prior grant or whose `confirm` option does not carry `TakeAction (confirmationAction t)`
(`MalformedGrant`), closing confirmation-card replay and cross-grant substitution.

**`AtInstant` validates ISO 8601 UTC `DateTimeOffset`.** Ordinal string comparison misorders non-UTC offsets
and fractional seconds (`.` < `Z`). `Grants.tryParseUtc` requires an explicit UTC designator (`Z` or `+00:00`)
and parses via `DateTimeOffset.TryParse(..., RoundtripKind)`; non-UTC or malformed instants are refused at
grant creation (`MalformedGrant` / `InvalidExpiry`), and `Grants.liveAt` / `Grants.progress` compare parsed
UTC instants fail-closed.

**Dedicated governed entry points cannot be bypassed, and reload enforces `agentValidation`.**
`Session.submitGoverned` refuses `Assent`, `Declare`, `Mandate`, and `Under` with `PolicyBlocked` directing
callers to `submitAssent`, `submitDeclaration`, `submitMandate`, and `submitUnder`. `Session.ofJsonl` runs
the same `agentValidation` check as `Session.submit`, refusing any `Agent`-authored `ValidateRoutine` node
on reload. `Session.parentsOf` deduplicates parents on `CherryPick` when `Source = Onto`, and non-confirmed
`Mandate` ops anchor to the `Seed` root node rather than `s.Cursor` so unrelated branch history is not pulled
into line-local `replayState`.

**Numerical and structural guards across `Criteria`, `Selection`, `Promotion`, `Routines`, and `ComputeDialect`.**
`Criteria.evaluateOne` returns `Unevaluated` on non-finite scalars/intervals/margins/baselines, inverted
intervals, and `Ordering` lists with fewer than two scopes; `Criteria.evaluateOneUnder` also checks routine
standing on baseline snapshots read by `Stability` criteria. `Selection.propose` returns `None` on empty
tie-break lists or non-finite weights/scores (preventing `nan <> nan` arbitrary selection).
`PromotionRule.check` returns `Unreadable` on non-finite comparator parameters/readings or negative
tolerance/fraction bounds. `Routines.register`, `validate`, and `retire` refuse blank actor, quantity, or
timestamp fields and non-monotonic transition timestamps, and `statusAt`/`validAt` compare parsed UTC instants.
`ComputeDialect` validates partial-literal `GlmControl` bounds (when only `MaxIter` or `Tol` is a literal),
rejects non-finite ridge penalties in `applyRidge`, and reports residue in `unread` when JSON array lengths
differ or object shapes are dropped.

In the types the change is breaking: `GrantBreach` gains `NotDelegable`, `Rejection` gains `MalformedGrant`,
`GrantRefusal` gains `InvalidBudget` and `InvalidExpiry`, and `Grants.record` / `Grants.admit` /
`Session.submitGoverned` tighten admission rules. The seam tag stays at `1.6`.

## D59 — Align `canonical-json-sha256-v1` (`±2^53 - 1`), strict RFC 8259 parsing, 64-level depth cap, and `fitOutcome.refusal` rules

Phase 70 closes cross-host `canonical-json-sha256-v1` divergence and tightens wire parsing, rendering,
and refusal validation across `fuaran-model-execution-spec` and `Fuaran-Modelling`.

**Safe-integer domain aligned at `±(2^53 - 1)` (`±9007199254740991`).** Previously `Canonical.fs`
accepted `±9007199254740992` (`±2^53`) and any fixed-decimal literal such as `9007199254740993.0`,
while `emit.mjs` used ECMAScript `Number.isSafeInteger` (`±(2^53 - 1)`). `Minting.firstDomainRefusal`
now rejects any non-exponent integer or fixed-decimal literal whose integer digits or magnitude exceed
`9007199254740991` (`NumberNotRepresentable`), matching `emit.mjs` on `±9007199254740991` (accept),
`±9007199254740992` (reject), and `9007199254740993.0` (reject), while preserving scientific-notation
reals such as `1e21` and `1.5e300`.

**Strict RFC 8259 parsing and canonical `int64` strings.** `Canonical.parse` now rejects unescaped C0
control characters (`U+0000..U+001F`) inside strings (RFC 8259 §7) and enforces strict RFC 8259 §6
number grammar (rejecting leading zeros such as `01`/`-01`, trailing decimal points such as `1.`,
leading decimal points such as `-.5`, and empty exponents). `common.schema.json` (`^(\+0|[+-][1-9][0-9]*)$`)
and `Canonical.tryParseInt64Text` reject `"-0"` and leading zeros while accepting `"+0"`.

**Normative 64-level nesting depth cap and non-finite float guards.** `MODEL_EXECUTION_WIRE.md` (§3.1
rule 14, §4.5), `emit.mjs`, `validate.mjs`, and `Canonical.fs` (`Canonical.maxDepth = 64`) bound JSON
container nesting at 64 levels. Deeper inputs (e.g. 2,000 levels) return a typed refusal (`Error` /
`Minting.NotJson`) instead of `StackOverflowException`. `Canonical.tryRender` and `Codec.tryRender`
provide `Result`-returning rendering that refuses nesting deeper than 64 levels or non-finite `DReal`
values (`NaN`, `±Infinity`), while `Canonical.render` and `Codec.render` delegate to `tryRender` and
raise `ArgumentException` rather than emitting non-finite JSON or overflowing the stack.

**`fitOutcome.refusal` restricted to `providerRefused`.** Per §5.4 and §7.9, `emit.mjs`, `validate.mjs`,
`Codec.validateOutcomeRefusalRaw`, and `Codec.validateOutcome` reject any `fitOutcome.refusal` whose
class is not `providerRefused` with `outcome-refusal-mismatch`, pinned by the new corpus vector
`fit-outcome/reject-refusal-wrong-class.json` alongside `spec-hash/safe-integer-boundary.json`.

In the types and behaviour the change is breaking: `Canonical.parse`, `Canonical.tryParseInt64Text`,
`Minting.mint`/`canonicalise`, and `Codec.read`/`validateOutcome` tighten acceptance rules on non-RFC-8259
inputs, `±2^53`, `"-0"`, depth > 64, and non-`providerRefused` outcome refusals. The seam tag stays at `1.6`.

## D60 — The manager compiles under Fable, and the floor moves to Core 0.48.0 / Compute 0.53.0

Three changes ride the `0.9.0` draft.

**`Fuaran.Modelling` ships its sources under `fable/`.** A consumer compiled by Fable (to JavaScript,
for a browser or Node) compiles the manager from source, beside the `lib/` assembly, in the shape the
`Fuaran.Core.*` packages it references already ship. Two kinds of change made the sources compile and
answer as .NET does:

- **Every digest goes through the substrate's one portable SHA-256.** `Criteria.hash`,
  `Grants.termsDigest`, `ShadowDiff.hash` and the specification document's digests called
  `System.Security.Cryptography.SHA256`, which Fable does not have; they call `Hash.sha256Hex` from
  `Fuaran.Core.Text`, and the document's size cap counts with `Hash.utf8ByteCount`. Both are byte
  for byte the platform's answer on .NET, ill-formed surrogates included, so no hash moves, which the
  contract pack's byte pins and the conformance corpus assert. `Fuaran.Core.Text` was already a
  transitive dependency; it is named because this package now calls it.
- **An instant written in UTC is read in UTC on both hosts.** Fable's parse reads the instant of an
  explicit `Z` or `+00:00` correctly but reports the host's local offset, so the test that the offset
  is zero made a grant's `AtInstant` expiry and a routine's transition order depend on the machine's
  time zone and the season: on a host in British time, a summer instant was refused. Under Fable the
  instant is taken in UTC once the designator is checked; on .NET the rule is unchanged. The rule now
  has one implementation, `Routines.tryParseUtc`, which `Grants.tryParseUtc` delegates to, where it
  had two copies.

The other three packages stay .NET-only and ship no `fable/`. `Fuaran.Modelling.DialectSeam`
recognises a dialect's optional obligations (D28) with interface type tests, which Fable compiles to
`false`, so every optional obligation would silently read as declined; the remedy is a seam that asks
a dialect for its obligations rather than testing its type, a contract change of its own.
`Fuaran.Modelling.Execution`'s canonical number writer re-lays .NET's round-trip (`"R"`) rendering, and
its string scanner uses `SearchValues`, neither of which Fable has; replacing them is a rewrite of the
writer the corpus certifies, not a small fix. `Fuaran.Modelling.Compute` references both.

**The floor moves to `Fuaran.Core 0.48.0` / `Fuaran.Compute 0.53.0`**, one pair, which resolve one
Core. Crossing them cost one arm. Core 0.48.0 added `ColumnType.Int64Type`, and the Compute dialect's
response check matched `ColumnType` exhaustively. The check exists to state what Compute's `Fit`
refuses before a row is read (D45), and the pinned `Fit` refuses an `int64` response by name ("a
response is int, float or decimal"): Core's 64-bit integer never widens to `float`. So
`CMP-RESPONSE-TYPE` refuses an `int64` response too, and a test holds the dialect and Compute's own fit
to the same answer over one table. No other source changed, and no byte any writer writes moved.

**Stability.** Additive for a consumer of this repository: no public type gains a case or a field, no
signature moves, and no persisted byte or hash changes. The dependency floor is Core's to classify,
and a consumer matching `ColumnType` exhaustively meets Core 0.48.0's `Int64Type` through it. It rides
the `0.9.0` draft, which is untagged and which no public consumer pins. The seam tag stays at `1.6`.

## D61 — A name the manager means as its own is qualified where a substrate namespace could shadow it, and a build checks the Fable scope

`0.9.0` shipped its sources under `fable/` (D60), and they did not compile beside `Fuaran.Core.Function`.
Fable compiles every package's sources as one project, so after `open Fuaran.Core` the bare name
`Capability` in `Promotion.capabilities` resolved to `Fuaran.Core.Capability`, the function registry's
record, not the manager's own union, and the list below it failed with FS0001. The .NET build never saw
it, because this package references five `Fuaran.Core.*` packages and `Fuaran.Core.Function` is not one
of them; neither did the Fable proof of `0.9.0`, whose consumer referenced only this package.

**The fix qualifies the name.** `Promotion.capabilities` is annotated `Fuaran.Modelling.Capability list`,
and the three files that open `Fuaran.Core` and call the module (`Contract`, `Session`, `Wire`) call
`Fuaran.Modelling.Capability.encode` and `.tryParse`. Those calls resolved correctly, because no
substrate module named `Capability` has an `encode` or a `tryParse`, but a substrate release that added
one of the same type would take them silently. Nothing else moved: the signature is the type it always
was, and no byte or hash any writer produces changed.

**The check is a build.** `tests/Fuaran.Modelling.FableScope` compiles the manager's sources by link, in
the manager's order and with `FABLE_COMPILER` defined, against every `Fuaran.Core.*` and
`Fuaran.Compute.*` package that ships `fable/` at the pinned versions. It sits in the solution the gate
builds, so a shadowing that changes a type fails the gate on .NET, which is the class this defect
belonged to. It is not packed and never runs, and it refuses to build if its source list and the
manager's disagree, so a new file cannot go unchecked. A shadowing that resolves to a substrate member of
the same type is not a type error and this check cannot see it; the names this package shares with the
substrate namespace (`Capability`, `LawResult`, `Policy`, `Query`, `Rejection`) were read against the
substrate modules of the same names at `0.48.0`, and none of the members the manager calls exists there.

**Stability.** A patch: no public type, signature, persisted byte or hash changes, and the seam tag stays
at `1.6`. `0.9.1` is the first build whose `fable/` sources compile beside the whole substrate.

## D62 — The Compute pins are one property per producing repository, and there are three

D45 named the Compute pins as one property, `FuaranComputeVersion`, under the rule of one version property
per producing repository. The rule stands; the count changed. From `0.55.0` the pinned mathematics
(`Fuaran.Compute.Solvers`, `Elementary`, `Distributions`, `LinearAlgebra` and `Regression`) and the
geometric algebra (`Fuaran.Compute.GeometricAlgebra` and `GeometricAlgebraOps`) ship from repositories of
their own, under the same ids and on their own version lines, so a single property would name a version
one of the three producers never emits (Phase 806).

**Three properties, one per producer.** `FuaranComputeVersion` (`0.53.0`) carries `Fuaran.Compute.DataFrame`.
`FuaranComputeMathVersion` (`0.55.0`) carries the five mathematics ids; `Fuaran.Modelling.Compute` references
`Regression` through it. `FuaranComputeGeometricAlgebraVersion` (`0.55.0`) carries the two geometric algebra
ids, which only `tests/Fuaran.Modelling.FableScope` reads (D61). Every one of the three is built on the Core
line `FuaranCoreVersion` names, so the families still resolve one Core. The dependency rule of D45 is
unchanged: Compute enters through `Fuaran.Modelling.Compute` and nowhere else.

**Stability.** A dependency-pin move only: no public type, signature, persisted byte or hash changes, and
`<Version>` does not move. The seam tag stays at `1.6`.

## D63 — The Compute pin moves to 0.54.0, and one mathematics resolves

`FuaranComputeVersion` moves from `0.53.0` to `0.54.0`, the first Compute release that takes the pinned
mathematics by package. `0.53.0`'s `DataFrame` named `Regression` and `Distributions` at `0.53.0`, so under
the pins of D62 a consumer of `Fuaran.Modelling.Compute` resolved some of the mathematics at `0.53.0` and some
at `0.55.0`. `0.54.0` names both at `0.55.0`, so the whole chain is one version. The five packages Compute
still produces move no public surface from `0.53.0`, and no source here changed.

**Stability.** A dependency-pin move only: no public type, signature, persisted byte or hash changes, and
`<Version>` does not move. The seam tag stays at `1.6`.

## D64 — A refusal decided against executor state is certified at the executor, with a control beside it

D55 left two classes with no vector, `vintage-content-ref-mismatch` and `query-cursor-invalid`, because no
document provokes either. An executor could therefore pass the whole corpus and still restart a query on a
bad cursor, or silently prefer one side of a mismatched vintage. The specification now has a vector kind
for them, `stateful-reject` (its §9.1.1): a sound request, the documents the executor has already answered
with, and the refusal it must make (Phase 126).

**The gap was real here.** The in-memory reference executor matched a vintage on its dataset and version and
ignored a carried content ref, so `ResolveVintage`, `SubmitFits` and `Score` each took their own side of a
mismatch without saying so. All three now refuse it as `invalidSubmission`, on the receipt for a submitted
item. Nothing had asked, which is the argument for the vector. A row count is compared only where both sides
state one: `null` says its holder does not know, which contradicts nothing, and the hash already names the
bytes.

**The vectors run against an executor, not the mirror.** The reader must accept each request, since nothing
in it is wrong, so `Conformance.runStateful` takes a function that composes a backend in the stated state
and asks that backend. `Conformance.run` supplies the reference executor; another executor's author supplies
theirs. `ReferenceExecutor.createHolding` is what lets the reference start from stated outcomes.

**Each vector runs with a control.** An executor that refused every cursor would satisfy the cursor vector.
So the harness also makes a request the same state does not condemn, the executor's own resolution carried
back or a cursor it has just issued, and fails the vector if that is refused.

**`Vector` and `Manifest` do not grow.** The state and the refusal are read by `Conformance.statefulVectors`
into a type of their own, `StatefulVector`. A field on `Vector` would have broken every consumer that builds
one, for members only one kind of vector has.

**Stability.** Additive in the types and tighter in one behaviour, the reference executor's refusal above.
`0.9.1` is tagged, so `<Version>` moves to the `0.10.0` draft. The manifest pin moves once, for two added
entries; no existing vector, byte or hash moves. The seam tag stays at `1.6`.

## D65 — A routine reference crosses the wire and its status does not, and a row cites a list

D53 put a routine reference on each recorded quantity and a list of citations on each scorecard row. The
bridge dropped both, because the wire had no member for either, so a party holding only the wire could see
that a decomposition's share failed a band and not which decomposition had computed it. The specification
now has the member (its §5.8 and §5.9), and the mirror, the codec and the bridge carry it (Phase 127).

**One shape, used twice.** `RoutineRef` is a name, a version and the content address of the definition, and
no member of it is optional. A quantity carries at most one, as `Routine`. The record's `Id` is the wire's
`name`; nothing else is renamed.

**A row carries a list, as the record does.** One reference would have been the tidier member and would
have been wrong: a criterion that orders two scopes, or measures drift from a baseline, is judged through
every routine behind the values it read, and `Criteria.routinesRead` already names them all. The wire
sorts them by name, then version, and omits the member when there are none.

**The status does not cross.** The record holds a status beside each of a row's citations, and D56 supposed
the wire would need a vocabulary for it. It does not. A status is what one party's register said on the
day, it changes without the row changing, and a reader with no register could only mistake it for a
standing fact. What it did to the verdict is already visible: a row whose routine did not act is
`unevaluated`, with a reason. So the specification says that a citation is never evidence of validation,
and a reader that needs the validation record asks the party that holds it.

**One name and version, one definition, within a row.** Two entries that share both are refused
(`scorecard-routine-duplicate`), whatever their hashes, because a row that gives one version two
definitions has not said what it read. Across a snapshot's quantities there is no such rule: each quantity
cites its own, and `definitionHash` is the identity.

**What the wire cannot carry is refused, not dropped.** The record checks only that a definition hash is
stated (D53), and the wire's must be a content address. A record holding a bare digest therefore projects
to `OutputUncarriable` under the reader's own class. Leaving the citation off would have produced a
document that reads as citing no routine, which is a different statement. No statement the decision record
already holds is newly refused by the manager; the refusal is at the projection. (D70 refuses such a digest
at a new registration; the projection still refuses one an older record holds.)

**A malformed citation has its family's class.** §7.9 names a class for a `routine` that is not a
`routineRef`, so its shape is checked on the raw body before the decoder runs, which would otherwise answer
`envelope-malformed`.

**Stability.** Breaking in the types: `Quantity` and `ScoreRow` in `Fuaran.Modelling.Execution` each gain a
field. Additive on the wire: both members are late, so every document that cites nothing keeps its bytes.
A record that does cite a routine now projects to a document that says so, which is the point of the
change. It rides the untagged `0.10.0` draft. The manifest pin moves once, for seven added entries, and no
existing vector, byte or hash moves. The manager's record and the seam are untouched, and the seam tag
stays at `1.6`.

## D66 — A kill by a hard criterion names the quantity its row read, taken from the row and never worked out

D51 made a kill carry its grounds: the criterion, the set, the fit, and the value and margin the row read. D56
then gave the row the quantity it read, with its scope and unit, and the grounds did not follow. A reader of a
kill saw a bare number, and had to resolve the criterion in the registered set to learn what it measured,
which is the join D56 removed for scorecards (Phase 128).

**The grounds carry the row's own reference.** `CriterionKillGrounds.Quantity` is the `QuantityRef` D56
defined, copied from the row by `killByCriterion` as the value and the margin already are. There is no second
shape for the same three facts, and the unit it states is the unit of the value and margin beside it.

**It is absent exactly where the row's is.** An ordering criterion reads several scopes and names no one
quantity, and a row scored before D56 names none. Its kill names none either. The builder holds the
criterion and could fill the gap from it, and does not: the reference is what the row read, not the
criterion's restatement of what it should have read, and D56 forbids the guess to every reader.

**The member is late.** The codec writes `quantity` in the grounds only when it is present, so a kill recorded
before it decodes to grounds that name nothing and encodes to the bytes it had, and its content hash stands. A
session log written by the build before this change is kept as a fixture and must verify, replay and
re-serialise byte for byte, and the contract pack pins the same kill with the member and without it.

**The pack states the promise.** The pack had no law for a prune. `criterion-kill` now holds that the grounds
are the row's value, margin and quantity, on the wire and in the fold, for a row that names a quantity and for
one that does not. The fold itself is unchanged: it holds the grounds it is given, as it did.

**Stability.** Breaking in the types: `CriterionKillGrounds` gains a field. Additive on the wire. It rides the
untagged `0.10.0` draft. The execution wire carries no curation, so nothing there moves, and the seam tag
stays at `1.6`.

## D67 — Every refusal decided against executor state is certified, and a state may list what the executor said it held

D64 certified two refusals no document provokes. Four more were in the same position, and nothing said
whether that was all of them (Phase 129). The specification now places every refusal class it has (its
§5.7.3): the document decides some, the caller, a policy, the provider or a fault decides others, and eight
are decided against what the executor holds. Those eight are the refusals its nine `stateful-reject` vectors
ask for, seven of them new, and its validator fails when a class is added and not placed.

**The classification found more than was reported.** `substrateUnavailable` is the same kind of fact as
`unknownProvider`, a capability a deployment does not compose, and `scoreRefused` is decided by the vintages
the executor resolves when its reason is `input-unavailable`. `notFound` answers two different questions, a
vintage that is not resolved and an outcome that is not registered, and has a vector for each.

**A state is still only what the executor has answered with.** Its units are stated by an outcome, because
the outcome says what each diagnostic is in. Its provider kinds, its spend and a missing capability appear in
no answer except a refusal, so a state may list one: `unknownProvider` carries the kinds it does have,
`budgetDenied` its quota and spend, `substrateUnavailable` the capability. `ExecutorState` keeps both as they
were read, in `Outcomes` and `Refusals`, and a refusal of any other class says nothing and is reported as an
unusable state.

**The control changes only what the state condemned.** A submission is asked again with the unit reported or a
kind composed, and a score request with an artifact or an input that is there. A spent quota and a capability
not composed condemn every request of their kind, so no request in that state could be a control. There the
same request goes to an executor in the same state without that refusal, which is why `runStateful` may
compose twice.

**A batch refused whole is not the refusal.** A submission is answered by a receipt, and an executor that
returns the right class for the whole batch has left the submitter of several items not knowing which was
refused. The harness reports it as `EXEC-STATE-REFUSAL-DRIFT`.

**The reference executor already refused six of the seven.** It gains one behaviour, refusing to score where
it is composed without scoring, and `createHolding` takes what the executor starts from as a record,
`ReferenceHolding`, because a spend and a missing capability are held as much as outcomes are.

**Stability.** Additive against `v0.9.1`, on the wire and in behaviour. `ExecutorState` gains two fields and
`createHolding` a different second parameter, and both exist only in the untagged `0.10.0` draft, so the change
rides it. The manifest pin moves once, for seven added entries; no existing vector, byte or hash moves, and the
seam tag stays at `1.6`.

## D68 — The reference executor keeps the cursors it issued, and reads a cursor by nothing else

The execution specification has always refused a cursor the executor did not issue (its §5.5 and §7.9). The
reference executor read a cursor by decoding it: the text is the base64url of an outcome's key, so a caller
who knew a registered key could write one, and was given a page from it (Phase 130). The reference executor
is what another is compared with, and D64's vector did not catch it, because that vector's cursor decodes to
nothing the executor holds.

**It keeps a record of what it issued.** Each cursor it returns is entered with the position it names, and a
cursor not entered is refused as `query-cursor-invalid`. Nothing decodes a cursor any more. The record is as
long-lived as the outcomes are, and holds one entry for each position paged past, so never more than there
are outcomes.

**A cursor that proves its own issue was the alternative.** An executor that restarts, or runs as several
processes over one store, wants one, because it has nowhere to keep a record. It needs a secret, though, and
this executor could only draw one from an ambient source, which it does not read, or derive one from its
configuration, which any caller could do too. The interface asks for neither: the cursor stays opaque, and an
executor may recognise its own however it likes.

**The text is unchanged.** (It carries the query as well since D73.) A caller can therefore still write the text of a cursor before it is issued, and
is refused; once the executor has issued that text it is the executor's cursor, whoever holds it.

**A cursor is not bound to its query.** (Superseded by D73: it is.) The specification does not say whether a cursor is good only for the
query it was issued for, and it is left open there, since settling it either way could fail an executor that
conforms today. Here an issued cursor pages as it did before: it names a position in one order that every query
shares, so another filter or another limit continues from the same place, and a filter that leaves the position
out is refused.

**Stability.** Additive in the types: none changes. In behaviour one thing tightens, and only for a caller
that built its own cursor, which the interface already forbade. It rides the untagged `0.10.0` draft. The
manifest pin moves once, for one added entry; no existing vector, byte or hash moves, and the seam tag stays at
`1.6`.

## D69 — An unknown row count contradicts nothing, and the specification says so

The specification required a carried content ref to match the executor's own resolution and did not say what
matching meant for a row count that is `null`. D64 had this executor compare the count only where both sides
state one. That was one executor's reading, and another could refuse the same request and conform as well. It
is now the rule (the specification's §5.2; Phase 131): `null` on either side contradicts nothing, and two
stated counts that differ are a mismatch under one hash.

**The reference executor already read it so, and what it accepts and refuses is unchanged.** Its refusal now
names what differs. It printed the two hashes, so a mismatch in the count alone read as one hash against
itself; it prints the format, the hash and the count of each side.

**The vector's control is the other half of the rule.** The second vector for `vintage-content-ref-mismatch`
states one row more than the resolution, and must be refused. Its control is the same request with the count
`null`, and must be answered. The executor's own resolution, the control D64 gave a vintage, would have shown
nothing about `null`, so the harness leaves the count unstated where the count is all the state condemns. An
executor that compares only the hash fails the vector, and one that takes `null` for a difference fails the
control.

**The executor's own unknown count is tested here and not in the corpus.** No document of the corpus states a
resolution with a `null` count, so no vector can put an executor in that state. A test of the reference
executor covers it. *(D74 adds that document, and a vector over it.)*

**Stability.** Additive: no type or signature changes, and no request changes its answer but in the wording of
a refusal. It rides the untagged `0.10.0` draft. The manifest pin moves once, for one added entry; no existing
vector, byte or hash moves, and the seam tag stays at `1.6`.

## D70 — A routine's definition hash is a content address from registration, and an older record still replays

D65 made a routine citation cross the execution wire, which carries a definition hash only as a content
address: `sha256:` and 64 lowercase hex digits. Registration asked only that the hash not be blank (D53). A
routine could therefore be registered, validated and cited throughout a record that the bridge would later
refuse to project, and the only remedy was to register the routine again. Registration now refuses it
(Phase 132).

**The refusal is `MalformedRoutine`, and its reason states the form.** The case already means an identity that
is not whole, and its reason is text, so a new case would have broken every exhaustive match and told a
caller nothing more.

**The rule is asked of a new registration, and never of a record.** `Routines.register` asks it, and so does
`Session.submit`, which every session route reaches, an op under a mandate included. The fold does not, and
neither do `Session.ofJsonl` and the line replays, because each of them reads registrations somebody already
made. A rule in the fold would have made a sound history unreadable. This is not the split D58 drew for
`agentValidation`, which the loader does repeat: that rule held from the first record that could break it,
and this one did not. The alternative was a compatibility rule recorded in the history, and it was declined:
an op would have had to say which rule it was made under, and an op already recorded cannot.

**What that leaves open is stated here.** The loader cannot tell a record made before the rule from one
assembled by hand since, so it accepts both, and a host that folds ops through `Reducer.apply` without a
session is not refused either. Neither can reach the wire: the bridge refuses the citation as D65 has it. A
host that rebuilds a session by submitting old ops again is making new registrations, and is refused;
`Session.ofJsonl` is how a record is carried forward.

**The remedy for an old routine is a new version.** It may name the old one as its predecessor, because a
derivation resolves against what the record holds and not against the form. Nothing recorded is rewritten.

**The compatibility cases are bare digests and shortened labels.** No conformance document here registers a
routine under anything but a content address. Two test fixtures did, with a shortened `sha256:` label, and
now state an address. A test holds a four-node history, written by the build before this rule, that
registers, runs and validates a routine under a bare digest: it loads, every node keeps its id, and it
serialises to the bytes it was read from.

**The form is stated twice, and a test holds the statements to the specification.**
`Routines.isContentAddress` is the manager's, because the manager takes no reference on the execution
package. `Registry.isContentAddress` is the mirror's, because the mirror borrows nothing from the manager. A
test puts the same probes to both, to the bridge and to the pattern in the specification's own schema.

**The mirror was wider than the specification.** It took any well-formed algorithm name and any length of hex.
`sha256` is the only algorithm the specification registers at version 1, and its schema gives the address as
`^sha256:[0-9a-f]{64}$`. The mirror now agrees. It reads a submission's `specHash` and a citation's
`definitionHash` by this rule and nothing else, so what it newly refuses is another algorithm's address or a
truncated one in either place, under the classes both already had. No vector states one: the corpus passes
unchanged, and its manifest pin does not move. An algorithm registered later must be added to the mirror and
to the manager, and the schema's changed pattern fails the test until it is.

**Stability.** Breaking in behaviour: `Routines.register`, `Session.submit`, `Codec.read` and
`Codec.validateSubmission` refuse what they accepted. Additive in the types: `Routines.isContentAddress` and
`Contract.routineAddressLaw`. No byte, hash or wire form moves, and a byte pin holds an old registration to
the bytes it had. It rides the untagged `0.10.0` draft, and the seam tag stays at `1.6`.

## D71 — Every member the schemas type as a content address is refused in any other form, under a class of its own

The specification types ten members as a content address: `sha256:` and 64 lowercase hex digits. The codec
asked that form of two of them, a submission's `specHash` and a cited `definitionHash` (D70). Three more are
the `compositeKeyHash` of an outcome, a snapshot and a scorecard, which are recomputed, and no other form can
equal a recomputation. The other five were read whatever they held, and so was every hash inside a vintage
that a query or a score request carries, because neither document's rules looked inside the vintage. The codec
now refuses any other form in all ten, wherever the member rides (Phase 135).

**The form is a fault of the document, and is asked about before the value is used.** Addresses are compared
as text. A malformed one therefore matches nothing, and each place that used one gave a sound-looking wrong
answer: a query over it returned an empty page, a score request naming it was answered `notFound`, and an
outcome was registered under a key that named no specification.

**There is one new class for each member, and the five that were already refused keep theirs.** The two forms
already checked are refused under classes of their own member, so one shared class would have been a second
convention beside the first. `vintage-hash-invalid`, `composite-key-spec-hash-invalid`,
`outcome-artifact-hash-invalid`, `query-spec-hash-invalid` and `score-artifact-key-invalid` are new. A
malformed `compositeKeyHash` stays a mismatch, because that is what a recomputation finds.

**A composite key is checked in itself, and its hash cannot stand in for that.** A hash recomputed over a key
whose `specHash` is malformed agrees with the hash the document states. `Codec.validateCompositeKey` asks the
key's own members, and the key on its own, an outcome, a snapshot and a scorecard all go through it.

**A vintage is held to its own rules in a query and in a score request too.** A query is not narrowed by a
`contentRef` it carries, which says how the ref is matched and not that it may be malformed. The check that
reads the hash also reads the `format`, so a format that breaks the identifier rule is now refused in those
two places as it was in every other.

**The new checks come after the old ones in each record**, so a record that was refused before is refused
under the class it had. In a list, a batch or a page, the first record at fault is still the one reported, and
that may now be an earlier one.

**The specification moved in its prose and not in its schemas.** §4.1 described the string more widely than
the schemas did, and is narrowed to them. A test here reads the ten members from the schemas and rewrites
each hash of every sound corpus document in six other forms, so a member added there is asked about before
anybody remembers to.

**Stability.** Breaking in behaviour: `Codec.read`, `Codec.validateVintage`, `Codec.validateOutcome`,
`Codec.validateQuery`, `Codec.validateScoreRequest`, `Codec.validateOutputSnapshot` and
`Codec.validateScorecard` refuse what they accepted, and so do the reference executor and the bridge, which
ask them. Additive in the types: five classes in `RejectClass` and `Codec.validateCompositeKey`. It rides the
untagged `0.10.0` draft. The manifest pin moves once, for eight added reject vectors; no existing vector,
byte or hash moves, and the seam tag stays at `1.6`.

## D72 — The conformance pack asks registration's rule of every declared routine, and the seam leaves it to the session

D70 lets a routine be newly registered only under a content address. The dialect conformance pack was not moved
with it: it asked only that a declared routine's hash not be blank. A dialect that declared bare digests and
shipped no routine fixture therefore passed the pack, and every registration it made was then refused the first
time a host used it. A `run` fixture would have caught it, as an unexplained `unknownRoutine`; a `register`
fixture would have read `admitted`. The pack now asks (Phase 136), of the catalogue itself, so it needs no fixture.

**The pack asks `Routines.isContentAddress` and states no rule of its own.** The form is already stated twice
(D70), and the seam package references the manager, so it had no reason to state it again. A test gives the
pack and `Session.submit` the same hashes and requires one answer.

**It is a new code, `DIALECT-ROUTINE-UNADDRESSED`.** `DIALECT-ROUTINE-UNDESCRIBED` means that something is
missing, and here nothing is: the hash is present in a form no session accepts. Widening it would have changed
what an existing code says to whoever greps for it, and sent an author to look for an absent description. A blank
hash is both, and reports both.

**`Seam.registerRoutine` still builds the op, and says that the session will refuse it.** The seam checks what
takes the dialect to answer: skew, the binding, and what a derivation yields. The record's own rules it leaves to
the record, which already refuses a blank reason or an empty output list on an op the seam built. Asking one of
those rules in both places would suggest the seam asks them all, and would newly refuse a host that folds ops
without a session, which D70 left alone. The two do not disagree: a dialect that passes the pack declares no hash
the session refuses, and the seam registers only what the dialect declares, under the hash it declares.

**No fixture needed changing.** The reference dialect mints its definition hashes by a rule that yields content
addresses, the Compute dialect declares no routine, and every routine a dialect corpus here names is addressed.

**Stability.** Additive in the types: one code. A dialect with a malformed hash now fails a pack it passed, and a
report over a dialect with routines carries one check more. No behaviour outside the pack moves, and no corpus,
byte or hash does. It rides the untagged `0.10.0` draft, and the seam tag stays at `1.6`.

## D73 — A cursor belongs to the query it was issued for, and the limit is not part of the query

D68 left open whether a cursor is good only for the query it was issued for, because the specification did
not say. Two conformant executors could therefore answer the same two requests differently, and a caller
could not tell which it had. The specification now says (its §5.5; Phase 137): a cursor presented with any
other query is refused as `query-cursor-invalid`, and `page.limit` alone may differ. The reference executor
paged any query from any cursor it had issued, and now follows the rule. This supersedes what D68 says under
"A cursor is not bound to its query" and "The text is unchanged"; the rest of D68 stands.

**Two queries are the same when their canonical text is, with the cursor and the limit set aside.** What the
two would match is not asked: it changes as outcomes are registered, so an executor that compared it would
accept a cursor on one day and refuse it on the next. The codec already sorts the lists and already carries
any member a query gains later, so there is no second list of members here to keep.

**The text of a cursor now differs from one query to another.** It was the position alone, so two queries
paged to the same place were given one text, and a caller that mixed them up was refused or answered
according to whether the other query had been paged that far. It now carries the query's digest as well, and
each entry in the record belongs to one query. The digest is never read back: the record is still the only
thing a cursor is read by (D68). The record grows with the queries paged, no longer only with the outcomes.

**An artifact cursor follows the same rule, and is never an outcome cursor.** `ArtifactQuery` is this port's
own shape, so the specification asks nothing of it. One rule for both is what a caller would expect, and the
two share one record.

**A vector's state may list the query a cursor was issued for.** The text in a vector's file is not one the
executor under test would write, so `Conformance.runStateful` asks the executor for a cursor of the stated
query and puts that one with the vector's request. With the file's own text, any executor would refuse the
request for a cursor nobody issued, and would pass without the rule. The control of every cursor vector is
now asked at the limit the cursor was issued under and at another, so an executor that ties the limit too is
caught.

**Stability.** `ExecutorState` gains `Queries`, and exists only in the untagged `0.10.0` draft, so against
`v0.9.1` no type changes. In behaviour the reference executor refuses what it paged: a caller that moved a
cursor from one query to another gets `invalidQuery`. It rides the draft. The manifest pin moves once, for one
added vector and for `registry-query/page-units`, whose bytes the specification corrected; no other vector,
byte or hash moves, and the seam tag stays at `1.6`.

## D74 — A fit is keyed by the executor's own resolution of its vintage, and a vector can ask for a key

Since D69 a carried content ref and the executor's own can match and still hash differently: one states a row
count and the other says `null`. The specification did not say which of the two enters the composite key, so two
conformant executors could give one fit two names, and a registry query by key would find it on one and not on
the other. It now says (its §4.3; Phase 138): the key's `vintage` is the executor's own resolution, whole, and
never the ref the submission carried.

**The reference executor already did this, and no key it produces changes.** It built the key from what it
resolved. That was one executor's reading, and no vector held it there: with the key built from the submission's
ref instead, all of the corpus as it was still passed. A test now pins it for both counts, on both sides, and for a
submission that carries no content ref at all. All of them are one fit.

**Two vectors, because each passes an executor the other catches.** In one the resolution does not know the
count and in the other the submission does not. An executor that keys by the submission's ref fails both. One
that keys by whichever count is known fails only the first, and one that writes a count only where both sides
know it fails only the second.

**A vector may now ask for a key.** `stateful-reject` can only say that a request is refused, and these
requests must be accepted. The specification adds a kind for them, `stateful-accept`, which names the composite
key the fit must be registered under. `StatefulVector` therefore carries the answer its state requires, a
refusal or a key, and `Conformance.statefulVectors` and `runStateful` serve both kinds. A second list beside
the first would have let a backend's own suite go on running the refusals alone and report nothing missing.

**The provider in the vector's key is a stand-in.** An executor has a provider id and version of its own, so
the harness puts those in place of the file's before it compares. It reads the outcome as soon as the receipt
is back, because it has no way to wait; a backend that fits in its own time is composed in the harness so that
the fit is registered when the submission returns.

**What the rule does not settle.** Two executors that hold the same bytes, one knowing the row count and the
other not, resolve the vintage to different refs and so still give one fit two keys. So does one executor that
learns a count it did not have. The specification states the first and decides neither.

**Stability.** `StatefulVector.Refusal` becomes `Answer`, and `StatefulAnswer` is new. `StatefulVector` exists
only in the untagged `0.10.0` draft, so against `v0.9.1` the change is additive. `ExecutionCodes` gains
`stateKeyDrift`, and `acceptRefused` also reports a submission that had to be accepted. The manifest pin moves
once, for four added entries: the two vectors, the resolution with no row count, and the key it gives. No
existing vector, byte or hash moves, and the seam tag stays at `1.6`.
