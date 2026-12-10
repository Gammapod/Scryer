---
purpose: "Maintained architectural and behavioral invariants with their test traces."
when_to_read: "Before changing behavior, architecture, tests, or trust boundaries."
when_to_update: "When an invariant, implementation, test, or verification status changes."
---

# Invariants and test trace

This is the maintained trace for current behavior and explicitly identified
gaps. The [draft specifications](design_spec/01-product-architecture.md)
describe broader product intent; an unchecked requirement there is not proven
by a prototype check. Resolve conflicts explicitly rather than silently changing
either document.

Run `dotnet run --project tests/Scryer.Tests` from the workspace root. Unless
otherwise stated, test names below refer to named checks in
[`tests/Scryer.Tests/Program.cs`](../tests/Scryer.Tests/Program.cs). These use
fixtures, scripted adapters, mocked HTTP or offline child processes—not live
model evaluation. A check is evidence only for the behavior it actually tests.

## Commands and session

### CMD-01 — Explicit commands bypass semantic parsing
Recognized shell commands execute through the dispatcher without a model parse.
Invalid explicit options are not reinterpreted as natural language.
Without an opt-in parser, other nonempty input is a literal scry inquiry; it
cannot inject scry options.

**Tests:** `direct help bypasses parser`; `invalid explicit option is not
reinterpreted`; `default input is a scry without parsing`; `default inquiry
cannot become a scry option`; `default inquiry preserves quotation marks`;
`default routing rejects invalid explicit scry options`; `default routing rejects
invalid explicit speculation options`;
`default routing preserves explicit exit`;
`HOST-01 interactive host routes explicit commands and stops at exit`.

### CMD-02 — Model proposals are validated before dispatch
Inferred commands are traced and run through the public dispatcher; an
indeterminate proposal returns control. Only the public `help`, `scry` and
`speculate` operations are accepted from the parser.

**Tests:** `inferred command is nested`; `provider proposal runs through
dispatcher`; `indeterminate input returns control`. The allowlist rejection
itself has **no dedicated direct test**.

### CMD-03 — Scry dispatch validates the inquiry
`scry` requires an inquiry. Explicit `--one-call`, `--two-call`, `--graph-view` and `--alias`
select experimental per-command behavior; the two call-count options are
mutually exclusive, graph-view requires two-call, and inferred and literal inquiries do
not activate them. Retired explicit `--deep`, `--edge-walk` and
`--select-starts` options are rejected; they cannot select a different workflow.
Literal and inferred inquiries remain data.

**Tests:** `lookup receives validated inquiry`; `invalid explicit option is not
reinterpreted`; `START-11 explicit scry rejects retired option --deep`;
`START-11 explicit scry rejects retired option --edge-walk`;
`START-11 explicit scry rejects retired option --select-starts`;
`START-13 explicit scry rejects trailing retired option --deep`;
`START-13 explicit scry rejects trailing retired option --edge-walk`;
`START-13 explicit scry rejects trailing retired option --select-starts`;
`START-14 explicit scry rejects unknown trailing option`;
`OPTIONS shell forwards combined flags`;
`OPTIONS duplicate and empty options do not invoke provider`;
`TWO-05 shell combines alias and rejects conflicting call modes`;
`GRAPHVIEW-05 shell requires explicit two-call option`. See the
explicit, literal and inferred checks under START-01.
Missing-inquiry handling with an experimental flag is covered by the latter
check; a separate bare-`scry` missing-inquiry check is not identified.

### CMD-04 — Speculation uses recent exchanges and evidence
The experimental command has no default heading; it uses the user's optional
`--start-label` inline opening, and sends up to eight
recent scry/speculation/apocrypha exchanges and deduplicated projected evidence
from the last eight validated scrys (a separate window) to the selected composer
by default. `--past-searches` is
retired and rejected; `--new-search` requires a question and adds up to three
projected results. An undirected request requires a previous exchange.
Factual composition does not receive history. The current speculation prompt
requests hypothetical inferences but does not explicitly instruct the model
not to treat prior hypotheses as fact; semantic compliance is not guaranteed.
Heading-free presentation deliberately differs from the draft F-09/F-14
requirement for visibly labeled speculation.

**Tests:** `speculation uses recent inquiry without a heading`; `directed
speculation receives prior speculation`; `speculation requires active inquiry`;
`speculation without question uses history without searching`; `directed
speculation searches and projects evidence`; `past evidence can be supplied
without a new search`; `speculation options pass prior scry evidence and request
new search`; `speculation defaults to recent scry evidence without new search`;
`speculation deduplicates identical past evidence`; `retired past-searches
option is rejected`; `SESSION speculation uses last eight validated scrys independently of exchange history`;
`SESSION validated evidence survives creative exchanges no-match and rejected entry`; `new
search requires a query`; `unknown speculation options are rejected`; `inferred
speculation preserves original question and receives past evidence`; `custom
speculation opening shares the response line`; `missing speculation opening rejected`;
`OpenRouter speculation sends
history and question`; `ChatGPT speculation request includes session history`.
A limited [live evaluation](search-experiments/seven-questions-live-2026-12-09.md)
tested four undirected speculations immediately after one Trust scry each.
General speculation quality and history isolation in a full mixed session remain
unverified.

### APO-01 — Explicit apocrypha uses creative session context
`apocrypha [question] [--new-search] [--start-label <label>]` bypasses semantic
parsing and shares speculation's last-eight exchange window, optional bounded
fresh search, deduplication, validation and failure recovery. Within the separate
last-eight-validated-scry evidence window, it requires evidence from the latest
validated scry; earlier evidence is included when its article is the same as, or
has a direct semantic relationship in either direction to, a latest-evidence
article. Identities and edges remain local and graph failure stops composition.
Missing validated-scry evidence stops even fresh search.
An undirected request requires prior history. Successful output is
recorded as `apocrypha`, not source evidence; factual scry does not receive it
as history. There is no default heading; automatic invocation is covered under
COLOR-02. The selected
provider receives `contract.md`, `entry-output.md` and `apocrypha.md`; no
provider fallback is introduced. An optional local intent parser cannot infer
this command. There is no aggregate evidence context cap or access policy.
Prompting and record kinds do not prove semantic separation from fact.

**Tests:** `APO-01 explicit apocrypha bypasses parser and receives scry context`;
`APO-02 apocrypha history retains its distinct kind`; `APO-03 invalid apocrypha
options do not invoke composer`; `APO-04 undirected apocrypha requires a previous
exchange`; `APO-05 apocrypha combines deduplicated prior and new evidence`;
`APO-06 apocrypha rejects complete evidence reproduction`; `APO-07 provider
failure returns control`; `APO-08 later factual scry retrieves evidence without
apocrypha output`; `APO-09 disconnected apocrypha does not fall back`;
`PROMPT-01 OpenRouter apocrypha request assembles contract and task`;
`PROMPT-01 ChatGPT apocrypha request assembles contract and task`;
`apocrypha includes same article and direct incoming and outgoing edges, not transitive`;
`apocrypha anchors prior validated scry after empty attempt`;
`apocrypha graph checks directional endpoints without requiring authored IDs`;
`apocrypha permits a real self-edge`;
`apocrypha graph errors fail safely before generation`;
`apocrypha empty prior evidence stops before fresh search and composer`;
`APO-01 typed outcome wrapper composes independent relationship capability`;
`APO-INTEGRATION SQLite shell captures starting and walked evidence across bidirectional edges beyond 17`;
`APO-INTEGRATION provider request excludes paths relationships and retrieval metadata`;
`APO-INTEGRATION validated scry survives eight creative exchanges and permits fresh search`;
`APO-INTEGRATION SQLite relationship selection batches distinct paths once`;
`APO-INTEGRATION SQLite automatic dispatch batches once and reuses selected evidence`. These are
offline scripted or mocked checks, not live narrative quality or grounding.

## Inquiry workflow and evidence

### SW-QWEN — Explicit local two-call selector
Only explicit `--qwen-selector <trusted-model.gguf>` replaces the selection
decision for `--two-call`; other workflows and the selected synthesis provider
remain independent. The application validates the returned handles using the
same two-call protocol; local failure or invalid output does not fall back to a
provider selector. A model input is bounded by a token budget and selection
uses a fresh inference context. GGUF model files and native inference are
trusted local dependencies, not an access-control or injection guarantee.

**Tests:** `QWEN local selector replaces only two-call selection including graph view`;
`QWEN invalid local handles fail without fallback and shell recovers`;
`QWEN inference failure does not fall back and shell recovers`;
`QWEN selector has no impact on no-match and one-call`;
`QWEN missing model fails explicitly`;
`QWEN CLI enables local selector independently of provider`;
`QWEN CLI rejects missing invalid and duplicate model options`.
The following conditional tests ran successfully with the downloaded
Qwen3-1.7B Q8 model when `SCRYER_TEST_QWEN_MODEL` was explicitly supplied:
`QWEN real model generates parseable offered handles locally`;
`QWEN repeated inference does not retain prior request history`;
`QWEN real tokenizer rejects over-budget prompt before inference`.
This single smoke and mocks do not establish general model behavior, selection
quality, representative performance or native safety.

### SW-RERANK — Explicit local search reranking
Only the explicit host option `--local-reranker <model.onnx> <vocab.txt>`
wraps session search in a local in-process ONNX scorer. It scores at most the
first 20 lexical hits and returns only those hits, in score order with stable
lexical tie-breaking. The model and vocabulary are supplied locally; missing
assets, malformed inputs, non-finite scores and inference failures do not
silently fall back. This session-wide option affects fresh searches, while
provider choice and evidence validation remain independent. Scores are not
probabilities, access-control decisions, or proof of relevance.

**Tests:** `RERANK local scoring reorders existing lexical candidates`;
`RERANK missing local assets fail safely`;
`RERANK oversized query fails before scoring`;
`RERANK equal scores retain lexical order`;
`RERANK invalid score fails without lexical fallback`;
`RERANK scores and retains only first 20 lexical hits`;
`RERANK inference failure does not fall back and shell remains usable`;
`RERANK WordPiece handles accents whitespace punctuation CJK special tokens and unknown words`;
`RERANK tokenizer rejects unpaired UTF-16 surrogates`;
`RERANK provider selection and sourced context remain bounded after reranking`;
`RERANK CLI explicit local model starts and announces active reranking independently of provider`;
`RERANK CLI rejects missing invalid and duplicate local options before startup`;
`RERANK CLI missing model fails closed and later default startup recovers`;
`RERANK synthetic ONNX scores locally and rejects invalid UTF-16 safely`;
`RERANK truncation preserves valid pairs and does not hide malformed UTF-16`.
`RERANK real local ONNX model orders Berlin above unrelated text` runs only
when explicit model and vocabulary test environment variables are supplied.
These checks do not establish full tokenizer parity, ranking quality, secrecy,
performance, or grounding. The initial
[local retrieval smoke](search-experiments/minilm-local-smoke-2026-12-09.md)
showed both promotions and evidence displacement.

### SW-02 — Search-entry failure returns before the workflow
A search adapter's entry-validation failure prevents search and composition.
Vault metadata warnings do not currently block package creation.

**Test:** `SW-02 search validation failure stops workflow`.

### SW-03 — Composition context is bounded
Default composition starts with at most three provider-selected projected sections and
may add two full endpoint articles; each body is capped at 24,000 UTF-16
characters and combined context at 80,000. Factual scry does not include
session history. These bounds do not prove grounding or an access policy.

**Tests:** `START-04 workflow selects starts before existing edge walk`;
`EW-14 two requests follow newly retrieved offers within hop limit`;
`SW-07 SQLite scry composes from ranked bounded package evidence`.

The experimental `--one-call` path instead sends up to three ranked sections
directly to one synthesis decision; it retains evidence and context limits. The
`OPTIONS one-call bypasses selection and hides aliases by default` check
covers routing, not every limit.

### SW-ONE — Explicit one-call synthesis
An explicit `--one-call` scry bypasses model starting selection and graph walks,
uses at most three lexical sections, validates returned evidence IDs and entry,
and reports model-assessed sufficiency. No match skips synthesis. Provider
selection remains explicit and there is no fallback. This is one synthesis
decision, not a limit on credential/catalog requests or later automatic color.

**Tests:** `OPTIONS one-call bypasses selection and hides aliases by default`;
`OPTIONS one-call supplies authored aliases when requested`;
`OPTIONS one-call rejects unavailable evidence IDs`;
`OPTIONS ChatGPT one-call request contains aliases and no handle schema`;
`OPTIONS OpenRouter one-call omits aliases by default`. These mocked checks do
not establish live grounding, completeness, or provider reliability. One-call
no-match, entry rejection, and its context bounds lack dedicated named checks.

### SW-TWO — Explicit two-call selection and synthesis
An explicit `--two-call` scry deterministically assembles at most 20 candidate
sections, exposes bounded excerpts and any available level-one introductory
context for one model-selection decision, validates zero to three distinct
offered handles, then makes one synthesis decision with only selected sections
and their available sourced introductions. A no-match or empty selection
skips synthesis; invalid handles and provider failures return control without
fallback. Introductory text is untrusted context, not proof that it qualifies
all descendants. No disclosure or epistemic eligibility policy is implemented.
`--alias` adds aliases to selected section evidence. These are two model
decisions, not a guarantee about catalog, credential, or later color requests.

**Tests:** `TWO-01 selects bounded excerpts then composes selected evidence with
context`; `TWO-02 rejects unoffered handles before composition`; `TWO-03 empty
selection skips synthesis`; `TWO-04 rejects duplicate handles before
composition`; `TWO-05 shell combines alias and rejects conflicting call modes`;
`TWO-06 provider mocks receive bounded projected snippets and context`;
`TWO-07 excerpt bound preserves UTF-16 surrogate pairs`; `TWO-08 SQLite
retrieves scoped introduction and graph source evidence`; `TWO-09 no match
skips both provider decisions`; `TWO-10 oversized introduction stops before
provider`; `TWO-11 candidate assembly bounds lexical and graph additions`;
`TWO-12 equal labels remain distinct and expose different snippets`;
`TWO-13 diagnostic trace omits snippets and introduction text`;
`TWO-14 introduction scope stops at the nearest level-one heading`;
`TWO-15 SQLite end-to-end selects snippets and keeps only selected source evidence`;
`TWO-16 one top-level heading never inherits a prior top-level introduction`. These are
offline checks; live retrieval, grounding, selection quality and provider
compatibility are not established.

### SW-GRAPH — Optional graph selection presentation
Explicit `--two-call --graph-view` presents the same bounded candidate sections,
excerpts and introductions as the flat two-call path, grouped into request-local
article nodes with bounded typed semantic/wiki navigation edges. Only candidate
article endpoints are offered; source pointers refer only to uniquely matched
offered section handles. Local paths, authored IDs, sidecar paths and unoffered
source metadata are not sent. The model may select only offered section handles,
which are validated by the application; graph edges are not synthesis evidence.
Graph input is bounded, metadata is untrusted, and invalid metadata fails closed.
Explicit `--alias` supplies candidate aliases to both selection presentations;
without it aliases are not projected. There is no access or disclosure policy,
and this mode does not guarantee relevance, grounding or provider compatibility.

**Tests:** `GRAPHVIEW-01 same section candidates gain graph navigation but edges
are not evidence`; `GRAPHVIEW-02 projection uses local handles and omits private
paths`; `GRAPHVIEW-03 graph and flat modes offer identical section candidates`;
`GRAPHVIEW-04 node handles cannot be selected as evidence`;
`GRAPHVIEW-05 shell requires explicit two-call option`;
`GRAPHVIEW-06 alias opt-in supplies matching metadata in both presentations`;
`GRAPHVIEW-07 graph projection limits offered edges`;
`GRAPHVIEW-08 SQLite graph distinguishes wiki links and authored source pointers`;
`GRAPHVIEW-09 provider mocks send graph as untrusted navigation without paths`;
`GRAPHVIEW-10 oversized graph metadata fails before provider`;
`GRAPHVIEW-11 diagnostics expose graph structure without paths or excerpt text`;
`GRAPHVIEW-12 ambiguous heading pointers are omitted while exact wiki sources resolve`;
`GRAPHVIEW-13 SQLite graph excludes edges to unoffered articles`.
These synthetic and mocked checks do not establish live selection quality. A
user-authorized [seven-question paired ChatGPT comparison](search-experiments/graph-presentation-live-2026-12-09.md)
observed no reliable graph-presentation benefit; broad provider compatibility,
relevance and grounding remain unverified.

### SW-04 — Composition uses the editorial research prompt
Default scry uses a shared contract, factual instructions and the edge-walk
protocol; the experimental one-call path uses a dedicated structured synthesis
protocol.
**Tests:** `PROMPT-01 OpenRouter edge-walk request assembles contract and task`;
`PROMPT-01 ChatGPT edge-walk request assembles contract and task`.

### PROMPT-01 — Shared composition instructions
OpenRouter and ChatGPT prepend `contract.md` to scry, speculation and apocrypha
text-composition requests. Scry receives the evidence-only grounding instruction;
edge offers are navigation clues, not evidence. Speculation and apocrypha
receive the entry/evidence-ID output instruction, including a request not to place numeric
evidence IDs in the entry; scry uses the handle-or-entry protocol. This is not
an enforced output guarantee. Speculation asks for hypothetical inferences but
does not explicitly instruct the model not to treat prior hypotheses as fact,
invent factual premises, or imply an unsupported in-world attribution; nor
does it explicitly instruct it to acknowledge insufficient context or continue
a supplied opening. Semantic compliance is not guaranteed.
Inquiry, evidence, history, opening and offers are untrusted data. These are
prompt instructions, not enforced semantic guarantees. Intent parsers are
separate structured command requests, not text composition.

**Tests:** `PROMPT-01 OpenRouter edge-walk request assembles contract and task`;
`PROMPT-01 OpenRouter speculate request assembles contract and task`;
`PROMPT-01 OpenRouter apocrypha request assembles contract and task`;
`PROMPT-01 ChatGPT edge-walk request assembles contract and task`;
`PROMPT-01 ChatGPT speculate request assembles contract and task`;
`PROMPT-01 ChatGPT apocrypha request assembles contract and task`.
These mocked requests establish assembly, not provider compliance or grounding.

### SW-05 — No-match and trace reflect actual execution
No candidates skips composition and reports no match in the experimental
corpus. Workflow trace does not include selected section text.

**Tests:** `F-07 K-13: no match does not invoke composition or claim
nonexistence`; `SW-05 no-match trace`; `SW-07 SQLite no-match skips composition`.

### SW-06 — Failure and response validation return safely
Provider failure returns control; empty, oversized or complete verbatim-section
responses are rejected. The provider adapter rejects fabricated evidence IDs.

**Tests:** `SW-06 provider failure returns control`; `K-10: reject direct
complete evidence reproduction`; `V-17: fabricated evidence identifiers
rejected`. Empty/oversized rejection has **no dedicated test**. These checks do
not establish semantic grounding, prevent paraphrased leakage, or prove every
error path safe.

### SW-07 — SQLite retrieval is used by interactive scry
The application ranks package sections, allows selection of up to three
projected sections and permits bounded endpoint reads. No-match does not invoke
the composer.

**Tests:** `SW-07 SQLite scry composes from ranked bounded package evidence`;
`SW-07 SQLite no-match skips composition`.

### SW-08 — Unavailable packages fail without composition
Missing or incompatible packages return an error and leave the shell usable.

**Tests:** `SW-08 missing package returns control without composition`;
`SW-08 incompatible package fails even for stopword-only inquiry`.

### SW-09 — Search is an application boundary
The workflow consumes ranked results through `IKnowledgeSearch`; application
assembly selects the storage adapter.

**Test:** `SW-09 workflow consumes knowledge search through an
implementation-independent contract`.

### AUTO-01 — No automatic depth or full-article substitution
Salience and repeated section matches do not select a profile or replace
selected sections with a full article. Endpoint reads remain explicitly requested
through the research loop and bounded separately.

**Test:** `AUTO-01 repeated matches and high salience do not expand starting
evidence to full article`.

### EVID-01 — Model-facing evidence must be narrowly projected
The workflow projects search candidates into `CompositionEvidence` before
invoking the composer. The default projection contains only title, heading and
text; explicit `--alias` additionally includes parsed authored aliases for
starting and walked articles. In `--two-call`, explicit `--alias` also exposes
candidate aliases during selection. In `--two-call`, bounded excerpts and
introductions of up to 20 candidates are transmitted to the selection provider;
only selected full sections and sourced introductions are used for synthesis
and retained as evidence. Record IDs, source paths, links, raw frontmatter,
scores and match reasons remain outside that contract. The provider adapter assigns
request-local evidence IDs.

**Tests:** `EVID-01 composer receives only projected evidence fields`;
`EVID-01 serialized composition excludes retrieval-only metadata`;
`OPTIONS one-call supplies authored aliases when requested`;
`OPTIONS alias works independently with iterative research`;
`OPTIONS iterative aliases include followed article metadata`;
`OPTIONS ChatGPT one-call request contains aliases and no handle schema`;
`OPTIONS OpenRouter one-call omits aliases by default`. The tests
cover the composition boundary and mocked provider request, not whether the
selected text or its title and heading are eligible for disclosure. No general
access policy is implemented.

## Knowledge compilation and search

### EW-01 — Bounded provider research
Scry begins with provider-selected sections without match-count-driven full-body
substitution. It offers
directed semantic relationships from every selected and subsequently visited
article. A current request-local handle selects an unvisited other endpoint;
at most two hops and three calls are allowed. Offers carry only handle, subject
title, predicate, object title and optional authored time (a safety-motivated
addition to the minimal fields); IDs, paths and source metadata stay local.
Time, evidence and relationship text are untrusted, and edges are navigation
clues, not evidence. Inquiry, fields, article and combined context are bounded.
The ordinary trace identifies the edge-walk prompt and each retrieved article's authored
ID, not its handle or path; dotted IDs with nonempty safe segments are supported.
Missing, ambiguous or unsafe-to-print IDs are `unavailable`. It excludes source
text and relationship metadata. The selected provider is used without fallback.
An authorized [live ChatGPT comparison](search-experiments/seven-questions-live-2026-12-09.md)
observed both useful answers and grounding failures. Broad provider
compatibility, eligibility, model quality and grounding are not established.

**Tests:** `EW-01 package preserves authored time in edge offers`; `EW-02
requested other endpoint adds evidence and offers incoming edges`; `EW-03 stale
handles fail closed`; `EW-04 OpenRouter mock uses selected model and projected
timed offers`; `EW-05 ChatGPT mock uses projected timed offers`; `EW-06 malformed
provider response fails safely`; `EW-07 evidence IDs and inquiry budget are
enforced`; `EW-08 no match skips edge walk provider`;
`EW-10 followed edge trace contains retrieved authored ID only`;
`EW-14 two requests follow newly retrieved offers
within hop limit`; `EW-15 missing or ambiguous authored ID is unavailable`;
`EW-16 dotted authored ID is traced locally but not exposed in offers`;
`EW-17 unsafe trace IDs fail closed`; `EW-24 oversized endpoint stops before
another decision`; `EW-25 unterminated endpoint frontmatter stops before another
decision`.
These checks do not cover every limit or error path.

### EVAL-01 — Model-reported evidence sufficiency
The final edge-walk response must include `sufficient_evidence` as a boolean.
Intermediate handle requests use null for that required field. The runtime
rejects missing, incorrectly typed or incompatible values; the selected
provider's assessment is reported in the opt-in research trace before entry
validation and is not stored in session history. After successful entry
validation, either assessment contributes to the session's color unlock. It does
not establish actual grounding. Automatic speculation and no-match handling are
covered separately under COLOR-01.

**Tests:** `EW-26 OpenRouter accepts navigation null and finished true or false`;
`EW-26 ChatGPT accepts navigation null and finished true or false`;
`EW-27 OpenRouter rejects missing sufficiency response`;
`EW-27 ChatGPT rejects missing sufficiency response`;
`EW-27 OpenRouter rejects string sufficiency response`;
`EW-27 ChatGPT rejects string sufficiency response`;
`EW-27 OpenRouter rejects finished null sufficiency response`;
`EW-27 ChatGPT rejects finished null sufficiency response`;
`EW-27 OpenRouter rejects navigation true sufficiency response`;
`EW-27 ChatGPT rejects navigation true sufficiency response`;
`EW-28 finished true propagates to result and trace`;
`EW-28 finished false propagates to result and trace`;
`EW-21 no-match trace makes no provider decision`;
`START-05 no selected starts or no candidates skips edge walk`.
These validate protocol behavior with mocks and do not establish model judgment
quality.

### COLOR-01 — Session-gated probabilistic color
After four validated scrys, whether assessed `true` or `false`, subsequent scrys enter color;
the fourth does not. A no-match or validated `false` gets a speculation check.
The session chance begins at 5%, rises by five percentage points after each
failed check up to 100%, and resets after a successfully completed speculation,
automatic or user-initiated. Failed speculation does not reset it. Automatic
speculation uses normal no-argument dispatch after the scry is recorded, with no
fresh search; failure returns control with the scry preserved. Empty selection,
rejected entries and provider failures do not trigger speculation. The following
apocrypha check is covered under COLOR-02.
The production lookup reports validation explicitly. Legacy lookup adapters
without a typed outcome infer acceptance from their available assessment or
evidence and cannot establish that validation actually occurred.
The ordinary color-entry trace displays both stored percentages before checks,
including when a check is ineligible; it does not change the decisions.

**Tests:** `COLOR-01 insufficient and no-match before unlock neither roll nor enter color`;
`COLOR-02 fourth validated scry including insufficient does not enter color`;
`COLOR-03 later sufficient scry enters color without rolling`;
`COLOR-04 no-match after unlock rolls and can speculate`;
`COLOR-05 insufficient scry after unlock rolls and can speculate`;
`COLOR-06 rejected and empty-selection scrys enter color without rolling`;
`COLOR-07 provider failure returns control without entering color`;
`COLOR-08 failed rolls increase and automatic and explicit success reset chance`;
`COLOR-09 failed speculation provider does not reset chance`;
`COLOR-10 nineteen failed rolls remain below 100 percent`;
`COLOR-11 twentieth roll succeeds at 100 percent`;
`COLOR-12 chance stays capped at 100 percent after failed speculation`;
`COLOR-13 failed speculation validation does not reset chance`;
`COLOR-14 rejected sufficient response does not count toward unlock`;
`COLOR-TRACE entry displays pre-roll independent chances including ineligible growth and reset`;
`COLOR-TRACE entry precedes speculation and apocrypha checks`.
These are offline scripted checks, not an evaluation of model judgments.

### COLOR-02 — Evidence-gated automatic apocrypha
After the speculation check in unlocked color, the current scry must be validated and have
evidence and the deduplicated evidence selected for no-argument apocrypha must
contain more than six items. Selection uses the last eight validated scrys,
independent of the exchange-history window. An eligible check uses an independent 5%
chance, rising five percentage points per failed roll to 100%; successful
apocrypha resets it, while failed generation does not. The normal no-argument
command performs no fresh search, and failures preserve the scry and return
control.

**Tests:** `AUTO-APO unshifted window includes seven related evidence items`;
`AUTO-APO speculation does not displace validated scry evidence`;
`AUTO-APO automatic dispatch reuses selected evidence after speculation`;
`AUTO-APO automatic dispatch reuses selected evidence`;
`AUTO-APO graph failure preserves scry and shell without roll or provider call`;
`AUTO-APO eligibility counts deduplicated evidence before rolling`;
`AUTO-APO empty current scry skips roll despite earlier evidence`;
`AUTO-APO rejected typed scry with seven evidence items neither rolls nor displaces validated evidence`;
`AUTO-APO eligibility, failure and success reset`;
`AUTO-APO chance caps at 100 after failed generation`;
`AUTO-APO independent roll follows automatic speculation in history`;
`AUTO-APO explicit success resets chance`;
`AUTO-APO validation failure preserves chance and shell without search`.
These are offline synthetic checks, not live model or provider evaluation.

### EW-18 — Offline scripted research trace
The development trace runs the production `EdgeWalk.Run` against the exact top
three search sections, choosing the first offered handle until no offer or the
two-hop limit. It reports starting section metadata, offered relationships,
scripted requests, successful safe-ID reads, budgets and stop reason, but not
article bodies. It requires a v5 package, performs no provider call and does
not change interactive trace or decisions. Relationship metadata is untrusted
and its inclusion can expose setting information. It is not a model evaluation.

**Tests:** `research trace follows production edge walk offline without evidence
text`; `research trace handles no match and missing package`; `research trace
stops when no relationship offers are available`. These synthetic tests do not
establish relevance, live-provider behavior, or disclosure eligibility.

### EW-19 — Opt-in interactive research diagnostics
The explicit startup option `--dev-research-trace` routes a separate diagnostic
callback to scrys. It shows actual offered handles and
JSON-escaped relationship fields, budget counts, validated handle requests,
successful safe-ID reads, and model finish or fixed failure. No-match is
reported without a provider decision. It does not emit article bodies, raw
provider responses or invalid handle text, change the ordinary trace or alter
requests, budgets or provider selection. Relationship metadata is sensitive;
diagnostics go to standard error, outside session-log output. It is off by
default and does not prove provider compatibility, grounding or disclosure.

**Tests:** `EW-18 opt-in research trace escapes offers and records validated walk
without evidence or answer`; `EW-19 rejected handles produce a fixed research
failure without untrusted response`; `EW-20 shell forwards opt-in research trace
to the actual edge walk separately from normal output`; `EW-21 no-match trace
makes no provider decision`; `EW-22 research diagnostics require explicit startup
option`; `EW-23 failed reads do not trace a successful read or exception text`.
These use offline synthetic fixtures and scripted decisions; live behavior is
untested.

### START-01 — Provider-selected starting sections
Explicit, literal and inferred scrys use this workflow.
Up to 20 ranked section candidates are projected to request-local handles,
titles and headings, with no paths, body text, scores or aliases. The selected
provider receives the original inquiry and returns zero to three distinct
currently offered handles; the application rejects unknown, duplicate and excess
handles without fallback. The inquiry is bounded to 2,000 and each label to 256
UTF-16 characters before the selector call. No candidates skip the selector;
empty selection skips edge walk. Selected sections become initial evidence and
their paths seed the existing edge walk and validation checks their text.
One selection call is additional to the
existing edge-walk budget. Optional development diagnostics expose candidate
labels and selected handles. There is no publication or eligibility policy.

**Tests:** `START-01 selector receives bounded projected candidates and selects
original sections`; `START-02 selector rejects unknown duplicate and excess
handles but allows no selection`; `START-03 oversized labels stop before
provider selection`; `START-04 workflow selects starts before existing edge
walk`; `START-05 no selected starts or no candidates skips edge walk`;
`START-06 both provider mocks send scoped candidate labels with selected model`;
`START-07 malformed provider selection fails closed`; `START-08 explicit and
literal scry select starts and walk edges`; `START-09 inferred scry selects starts
and walks edges`; `START-10 selection can supply a section below the original
top three`; `START-12 invalid selected handle fails closed and shell recovers`.
These offline synthetic and mocked checks do not establish
live provider compatibility, selection relevance, grounding or disclosure.

### NAV-01 — Offline synthetic navigation experiment
The standalone experiment starts at a built-in synthetic article, offers
semantic relationships with per-decision handles, and follows at most two edges. A
scripted decision can finish earlier. The application rejects unoffered or stale
handles and revisiting an article. It permits at most three article bodies,
24,000 UTF-16 characters per body, 16 offers with each projected field at most
256 characters, and 30,000 UTF-16 characters total across evidence and offer
fields in a decision. Offers project predicate, direction, current and other
endpoint title and ID, and optional time; selecting one reads the other endpoint
for either incoming or outgoing edges. A self-edge is offered as self and rejected
as a cycle if selected. Sources are not offered or automatically added as evidence;
wiki links are ignored. The evidence count is also bounded by the two-hop limit.
Trace reports reads, structured offers, requests and stop reasons, not article text.
There is no provider protocol, real-vault input, search, answer generation or
eligibility filtering in this experiment.

**Tests:** `NAV-01 synthetic navigation follows two relationships without source evidence`;
`NAV-01 offers project structured outgoing and incoming relationships`;
`NAV-01 navigation ignores wiki links`;
`NAV-01 scripted model can finish after one hop`; `NAV-02 navigation rejects
stale and unoffered handles`; `NAV-02 navigation rejects fabricated handle`;
`NAV-03 navigation stops cycles before rereading`; `NAV-04 navigation rejects
oversized article before decision`; `NAV-04 navigation bounds cumulative
evidence context`; `NAV-04 navigation bounds offers before decision`; `NAV-05
navigation experiment runs offline as standalone command`; `NAV-04 navigation bounds
relationship fields before decision`; `NAV-05 navigation
experiment rejects arguments`. These do not prove model quality or provider support.

### NAV-06 — Offline package navigation experiment
The separate package command validates v5 and relationship tables even for
empty searches, uses the existing bounded ranked section search, and starts at
the first hit's article. A deterministic script chooses the first compiled
relationship in ID order or finishes when none exists; it does not assess
relevance. The existing navigation limits, handle validation and cycle checks
apply. The trace identifies the policy, budgets, rank, reads, offers and stop;
selected edges retain directed endpoints, qualifier, sidecar and ordered source
metadata, which is not evidence. Only visited article bodies become evidence;
wiki links and source articles are not automatically followed. The command is
offline, reads the compiled package rather than the vault, and does not change
scry. This is not an access-control boundary or a provider integration.

**Tests:** `NAV-06 package navigation searches and follows deterministic compiled
edges offline`; `NAV-06 package navigation handles no matches`; `NAV-06 package
navigation follows incoming edges without reading sources`; `NAV-06 package
navigation rejects missing package without creating it`; `NAV-06 package
navigation validates version before empty search`; `NAV-06 package navigation
rejects malformed schema before empty search`.

### KB-01 — Vault compilation preserves discovered Markdown
The compiler discovers Markdown recursively, retains original Markdown, and
reports missing/duplicate IDs and malformed metadata without dropping those
files. Relationship sidecars are additionally read as described in KB-08;
other non-Markdown files and filesystem reparse points are excluded.

**Tests:** `vault compiler includes nested Markdown and preserves complete
source`; `vault compiler reports duplicate, malformed and missing IDs without
dropping files`; `vault package retains the original Markdown and frontmatter`.
Reparse-point exclusion has **no dedicated test**.

### KB-02 — Compiler preserves useful structure
The compiler retains recognized aliases and authored links, includes preambles
and does not treat fenced-code headings as section headings.

**Tests:** `vault compiler retains aliases and authored links`; `vault compiler
preserves preambles and ignores headings in fenced code`; `example corpus
compiles with aliases and authored links`.

### KB-06 — Experimental authored-link graph
The compiler resolves uniquely matched wiki links to document paths and,
when specified and unique, headings. Ambiguous or unresolved links produce
warnings and no edge. The v3/v4 package stores directed edges with source section
and authored link; development inspection reads the graph and reports weak
connectivity. Paths distinguish documents even when authored IDs collide.
The regex extractor is not a complete Obsidian parser and may include code or
embeds; resolution and access eligibility are not guaranteed.

**Tests:** `graph resolves paths aliases headings and same-note links`; `graph
reports unresolved and ambiguous links`; `SQLite graph preserves directed links
and heading targets`; `graph inspection reports connectivity and links`.

### KB-08 — Experimental semantic relationships
Distributed version 1 relationship sidecars resolve subject, object
and source IDs uniquely against authored IDs. Predicates are lowercase
snake_case type strings, not article IDs; their vocabulary is not checked.
Optional source headings require
an exact unique heading. Invalid files and entries warn and add no invalid edge.
The v5 package retains ordered sources, time and sidecar provenance separately
from wiki links; search ranking, inquiry link counts and ordinary scry do not consume these edges.
Offline relationship inspection attaches incoming and outgoing edges to each
existing ranked section hit, including time, ordered sources and sidecar
provenance, without section bodies or provider calls. It requires v5 even for
queries with no searchable terms; it is not an access-control boundary.
Files are size and nesting bounded and aliases rejected. This does not establish
semantic correctness, access eligibility or provenance truth.

**Tests:** `relationships resolve IDs and sources and warn on invalid files and
edges`; `relationships persist separately from authored graph and search`;
`relationship inspection reports search hits directions qualifiers and sources offline`;
`relationship inspection reports no matches`; `relationship inspection rejects older packages even without search terms`;
`relationship inspection rejects missing package`.
These are offline synthetic checks, including formatted heading matching,
`located_in` without a predicate article, and missing endpoints. An offline
compilation of `Contents` also resolved all eight Vega sidecar records and
their eight sources, with no warnings for that sidecar. This is not a semantic
validation of those assertions.

### KB-07 — Offline inquiry signal report
Compilation preserves scalar salience as authored; missing and non-scalar values
remain distinct, with a warning for invalid values. The v4 package report groups
the existing bounded section search by source path and shows each article's
best score, salience and distinct incoming/outgoing linked-document counts,
excluding self-links. It is diagnostic only; it also shows the top three ranked
sections but does not predict provider-selected starting evidence.

**Tests:** `inquiry report combines best matching section with distinct topic
links and salience`; `inquiry report preserves unfamiliar salience and marks
invalid metadata`; `inquiry report runs offline without source text`; `inquiry
report distinguishes no matches`; `inquiry report rejects unavailable package`.
Relevance and completeness of graph connectivity are not established.

### KB-03 — Package construction does not overwrite existing files
A package is created at a new destination; attempting to recreate it does not
replace the existing package.

**Test:** `SQLite compilation never overwrites a package`.

### KB-04 — SQLite search is bounded input, not executable FTS syntax
The application searches indexed section text and metadata, handles no-match
and stopword-only inputs, and treats punctuation as ordinary input.

**Tests:** `SQLite package indexes selected headings and handles plural terms`;
`SQLite search handles no matches and stop words`; `SQLite search handles FTS
punctuation as ordinary input`; `vault package searches unheaded text, sections
and frontmatter`; `SQLite search finds distinctive body terms`.

### KB-05 — Current weak-match heuristics are observable, not guarantees
Title/alias-only siblings are filtered when their note has direct section
matches; frontmatter-only matching is a fallback. Common question words are
ignored. Scores are ranking signals, not probabilities.

**Tests:** `SQLite filters alias-only sibling sections when a section directly
matches`; `SQLite ignores common question words when ranking candidates`;
`SQLite falls back to searchable frontmatter when no content matches`.
Relevance and recall across the vault are **not established**.

### KB-09 — Offline search comparison
The development command independently runs two to eight explicitly supplied
queries through the existing package search and prints up to three ranked
sections per query, or a no-match message. It prints queries, paths, headings
and scores but not section bodies, makes no provider call and does not change
interactive scry. It does not explain match reasons or establish relevance.

**Tests:** `search comparison shows independent ranked results offline without
source text`; `search comparison rejects invalid arguments and missing package`.
These are offline synthetic checks, not retrieval-quality evaluation.

## Models and provider boundaries

### MOD-01 — Default model requests are free-only and scoped
The default composer receives the task and selected evidence using
`openrouter/free`; there is no automatic paid fallback. By default there is no
model parser. The inactive OpenRouter parser adapter receives current input
rather than session history and uses `openrouter/free`. Explicitly selected
Ollama intent parsing, ChatGPT composition and OpenRouter composition models
are covered separately below.

**Tests:** `provider receives current input and free-only routing`; `A-07 K-05:
composition sends bounded task and evidence via free router`.

### MOD-02 — Provider failures are actionable and diagnostics are opt-in
Missing parser credentials and invalid provider output return errors. Raw
composition provider responses are not logged by default.

**Tests:** `missing provider key returns actionable error`; `truncated model
response reports token limit with opt-in diagnostics`; `provider response is
not logged by default`; `SW-06 provider failure returns control`.

### MOD-03 — Experimental decision parser does not execute decisions
The inactive adapter accepts only explicit free model IDs, preserves inquiry
text, rejects refusals/unknown choices, and prevents inquiry text from becoming
a shell option.

**Tests:** `DP-01 decision selects intent and preserves inquiry without inventing
arguments`; `DP-01 decision output cannot turn an inquiry into a shell option`;
`DP-02 refusal does not dispatch`; `DP-02 unrecognized decision does not
dispatch`; `DP-02 malformed decision response returns a safe parser error`;
`DP-03 experimental decision adapter rejects paid models`. No live quality or
provider-compatibility evaluation has been performed.

### MOD-04 — Ollama decision parsing is explicit and local
The opt-in parser selects among fixed intents through a loopback Ollama
endpoint. A scry preserves the input as its inquiry; an inquiry cannot become a
shell option. Unsupported or refused choices do not dispatch, and an unavailable
or malformed response returns control without a remote fallback. This does not
assess model accuracy or change the OpenRouter composition provider.

**Tests:** `OL-01 local decision selects intent and preserves inquiry`;
`OL-02 decision inquiry cannot become a shell option`; `OL-03 unsupported
decision is not dispatched`; `OL-03 decision refusal is not dispatched`;
`OL-04 malformed decision returns a safe error`; `OL-04 missing Ollama model or
API returns actionable error`; `OL-04 unavailable Ollama
returns control without remote fallback`; `CLI-07 Ollama selection is explicit
and independent of composition`; `CLI-08 local decision option rejects Ollama
cloud models`. Live model quality remains to be evaluated.

### GPT-01 — ChatGPT stream reader fails closed
The experimental stream reader accepts text deltas only when a completion
event arrives. Failed or interrupted streams and oversized event lines are
rejected. It is used by the opt-in ChatGPT composer.

**Tests:** `GPT-01 streamed text is accepted only on completion`; `GPT-02
interrupted streams fail closed`; `GPT-02 failed streams fail closed`;
`GPT-03 streamed events are bounded`; `GPT-37 plan usage limit points to account
usage`; `GPT-38 provider error codes give distinct recovery guidance`; `GPT-38
unknown provider errors do not echo raw data`; `GPT-39 HTTP provider errors use
safe eligibility guidance`; `GPT-40 provider errors retain safe diagnostic
details`; `GPT-40 provider errors exclude untrusted diagnostic values`;
`GPT-41 streamed errors retain safe request context`. These mocked inputs do not establish
live API compatibility, credential security or complete SSE conformance.

### GPT-02 — ChatGPT composition request is scoped
The experimental request builder takes an explicit model and projected evidence,
requests streamed non-stored output and omits `max_output_tokens`. It requests a
structured entry; the builder itself sends no HTTP. Two user-recorded sessions
exercised live composition, but broad compatibility remains unverified.

**Tests:** `GPT-04 request uses preview fields and projected evidence`;
`GPT-04 request requires an explicit model`.

### GPT-03 — ChatGPT composer validates provider output
The experimental composer uses the Responses endpoint with bounded streaming,
rejects out-of-range evidence IDs and reports HTTP errors without exposing its
access token. For composition errors it includes HTTP status, known error
codes, selected safe parameter names and bounded request IDs when present;
arbitrary provider messages are not exposed. It is selectable explicitly and
uses saved login credentials.

**Tests:** `GPT-05 composer sends scoped request and validates completed
response`; `GPT-06 composer rejects fabricated evidence IDs`; `GPT-06 composer
handles provider errors without exposing credentials`. These use mocked HTTP;
live compatibility and complete error handling are unverified.

### GPT-04 — Registration authorization preparation
The experimental helper generates fresh PKCE, state and nonce values, accepts a
UUIDv4 host ID and validates callback state and required registration fields.
Returning sign-in uses the existing client ID, and a mismatched returned ID is
rejected.

**Tests:** `GPT-07 authorization creates isolated PKCE attempt`; `GPT-07
authorization secrets are fresh per attempt`; `GPT-08 authorization rejects
invalid host identity`; `GPT-09 callback requires matching state and
registration`; `GPT-09 callback rejects mismatched state`; `GPT-31 returning
authorization reuses client with fresh attempt`; `GPT-32 returning callback
retains registered client`; `GPT-32 returning callback rejects changed client`.
These tests do not establish security of a complete login flow.

### GPT-05 — Code exchange does not imply authenticated identity
The experimental exchange sends the issued client ID, authorization code,
attempt verifier and callback URI to the token endpoint, and rejects missing
plan scope. Its result is explicitly unvalidated until the login flow verifies
the ID token before credential persistence.

**Tests:** `GPT-10 code exchange binds attempt and keeps credentials
unvalidated`; `GPT-11 code exchange rejects missing plan scope without
secrets`; `GPT-11 code exchange rejects provider failure without secrets`;
`GPT-42 token exchange retains safe error context`.
These use mocked HTTP and do not establish authentication security.

### GPT-06 — Identity validation uses trusted signing keys
The experimental verifier accepts RS256 tokens only and checks signature,
issuer, audience, expiration, nonce and subject against a caller-supplied
JWKS. The retrieval helper uses OpenAI's fixed JWKS endpoint, limits
response size and rejects redirects; production callers must use its
redirect-disabled client. The login flow uses that helper.

**Tests:** `GPT-12 identity validates signature issuer audience expiry and
nonce`; `GPT-13 identity rejects forged or mismatched tokens`; `GPT-14 identity
uses fixed OpenAI signing-key endpoint`; `GPT-15 signing-key retrieval rejects
redirects`; `GPT-15 signing-key retrieval bounds response`. These use locally
generated keys and mocked HTTP, not OpenAI, and do not establish complete OAuth
security or credential storage.

### GPT-07 — Local callback is single-use
The experimental listener binds to IPv4 loopback, checks the callback path and
state, and returns a generic browser message without the authorization code.
The attempt is single-use and cancellable. The experimental login command
connects it to browser launch, code exchange and a saved login.

**Tests:** `GPT-16 loopback callback accepts pending attempt without echoing
code`; `GPT-17 loopback callback attempt is single-use`; `GPT-17 loopback
callback rejects mismatched state`; `GPT-17 loopback callback can be
cancelled`. These use local HTTP, not an OpenAI account.

### GPT-08 — Experimental Windows login saves only after validation
The first-login flow exchanges the callback and verifies identity and plan
scope before saving. The Windows-only store encrypts credentials with
current-user DPAPI and does not replace an existing credential file. A stable
host ID is kept separately; first save uses a temporary file and a non-replacing
move. Reauthorization verifies the saved client and subject before replacement.
This does not prove live eligibility, secure
refresh, sign-out, cross-platform storage or complete OAuth security.

**Tests:** `GPT-18 Windows credential store encrypts and restores tokens`;
`GPT-19 Windows credential store does not replace existing login`; `GPT-20
verified login is saved after code exchange`; `GPT-21 invalid identity is not
saved`; `GPT-22 local host identity persists between sign-ins`; `CLI-09 ChatGPT
login rejects extra arguments without starting shell`; `GPT-33 reauthorization
replaces matching identity`; `GPT-33 reauthorization cannot replace a different
identity`. The flow tests use mock
HTTP and the Windows-only checks are skipped on other platforms.
One user-reported live first login succeeded; the automated checks do not
establish continued account eligibility or end-to-end composition.

### GPT-09 — Model catalog is account-scoped
The experimental catalog requests models with the supplied access token and
returns only entries marked for display, preserving provider order. Errors do
not include the token. The model-listing command uses saved credentials; the
composer requires an explicitly supplied slug.

**Tests:** `GPT-23 catalog lists visible account models in provider order`;
`GPT-24 catalog failure does not expose token`; `CLI-11 ChatGPT model listing
rejects extra arguments`; `GPT-42 catalog retains safe error context`. These
use mocked HTTP or offline child processes.

### GPT-10 — Refresh serializes token rotation
The Windows refresh helper holds an exclusive local file lock while checking
expiry, refreshing and replacing encrypted credentials with a same-directory
move. It rejects a concurrent refresh and does not expose tokens in provider
failure messages. A successful remote rotation followed by local save failure
can require reauthorization; live refresh remains unverified.
The helper honours a recognized `earliest_refresh_at` and waits until expiry
when it is absent or unrecognized. Previously saved logins lack this field.

**Tests:** `GPT-25 unexpired access token does not trigger refresh`; `GPT-25
refresh persists rotating tokens with issued client`; `GPT-28 unknown refresh
time waits until expiration`; `GPT-28 stored earliest refresh time prevents early
rotation`; `GPT-28 refresh parses earliest allowed Unix timestamp`; `GPT-26 refresh failure
preserves stored credentials without exposing secrets`; `GPT-27 concurrent
refresh cannot reuse rotating token`; `GPT-36 terminal refresh errors direct
user to reauthorize` (including safe status and request ID). These use mocked
HTTP and Windows DPAPI.

### GPT-12 — Sign-out preserves registration
Sign-out retrieves OpenAI's revocation endpoint, attempts refresh-token
revocation and clears tokens locally only on confirmed success. The client and
subject mapping remain for later reauthorization. Unconfirmed revocation
retains credentials for retry; local-only sign-out is not implemented.

**Tests:** `GPT-34 sign-out revokes tokens and retains registration`; `GPT-35
failed revocation retains tokens for retry`; `CLI-12 ChatGPT sign-out rejects
extra arguments`. These use mocked HTTP and Windows DPAPI.

### MOD-05 — Explicit OpenRouter model selection requires paid consent
The free router remains the default. An explicit non-free OpenRouter model
requires `--allow-paid`, provider selections cannot be combined, and explicit
requests for models other than `openrouter/free` disable provider fallback.
This does not validate current model prices or account spending limits.

**Tests:** `CLI-13 paid OpenRouter model requires explicit consent`; `CLI-14
paid OpenRouter model announces selection`; `CLI-15 explicit free OpenRouter
model needs no paid consent`; `CLI-15 composition provider options cannot be
combined`; `OR-01 explicit model disables routing fallback`. These use offline
processes and mocked HTTP.

### GPT-11 — ChatGPT composition is explicit and independently selected
The opt-in composer loads and refreshes saved credentials, checks the selected
slug against the visible account catalog and uses that model for composition.
It does not silently fall back to OpenRouter. The default remains unchanged.

**Tests:** `CLI-10 ChatGPT composition is independently selected`; `GPT-29
saved login composes using visible selected model`; `GPT-30 unavailable model
does not trigger composition`. These use mocked HTTP or offline processes;
Two user-recorded live sessions exercised composition, but broad provider
compatibility and grounding remain unverified.

## Hosting and operational tools

### HOST-01 — Interactive control returns to the shell
The host dispatches commands until exit or end of input.

**Tests:** `HOST-01 interactive host routes explicit commands and stops at
exit`; `exit ends session`.

### HOST-02/03 — Package ownership controls cleanup
An owned temporary package is searchable and deleted on disposal; a supplied
existing package is not deleted.

**Tests:** `HOST-02 compiled session package is searchable`; `HOST-02 owned
session package is removed on disposal`; `HOST-03 external packages are never
deleted`. Forced process termination may leave a temporary package behind.

### CLI-01 — Development commands do not start a shell
Vault compilation and SQLite inspection run as separate offline processes;
inspection displays metadata rather than section text.

**Tests:** `CLI-01 vault compilation runs without starting an interactive
session`; `CLI-02 SQLite inspection reports matching metadata without raw text
or a shell`; `CLI-03 missing package fails inspection without starting a shell`;
`CLI-04 retired in-memory inspection does not start a shell`; `CLI-06 retired
selected-section compiler does not create a package`.

### CLI-02 — Interactive startup accepts a vault
The host can compile a selected vault and enter the shell.

**Test:** `CLI-05 interactive options still start the shell with a compiled
vault`.

### LOG-01 — Opt-in logging records the interaction
When enabled, the session log records entered text and normal output without
printing a second input echo to the terminal.

**Test:** `session log records user input and shell output without echoing input
twice`. The full file-lifecycle and redaction behavior has **no process test**.

## Release and future policy gaps

**Not yet established:** strict eligibility filtering, restricted metadata and
history tests, claim-level grounding, semantic spoiler prevention, speculation
provenance, navigation identities, cancellation, long-session consistency and a
verified single-executable package. See the [backlog](backlog.md) and the
[verification specification](design_spec/04-verification.md).
