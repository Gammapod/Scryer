---
hidden: true
---

# Discovery guide

Design guidance, not a runtime specification or guarantee. For implemented behavior see
[`manual.md`](manual.md); for current work and earlier direction see [`backlog.md`](backlog.md).

## Purpose

Scryer should reward curiosity and let people make connections for themselves,
without routinely giving them every related conclusion. Discovery can involve
finding a fact, recognizing a clue, forming an inference, finding corroboration,
or choosing a new question. Not every investigation needs a mystery or a single
intended answer.

A pathway describes opportunities for those experiences, not a required
sequence or a prediction of what a user will do. People may start at either
end, take another route, encounter confirmation early, or choose not to follow
the trail. Design for agency and recovery as well as the hoped-for insight.

## Authoring for discovery

Knowledge articles and diegetic records have different jobs:

- **Knowledge articles** provide an authoritative synthesis of established,
  broadly accessible knowledge, including specialist knowledge where
  appropriate. They can say that a belief, interpretation or disagreement
  exists without asserting that it is true. Omniscient editorial voice is not
  permission to disclose a truth that nobody in the setting knows definitively.
- **Diegetic records** are situated primary sources: documents or other
  authored material made from an in-world perspective. They can show
  observations, decisions, experiences, beliefs and minority or private
  knowledge. Consider who made each record, for whom, what they could know,
  and what they might omit or misunderstand. A record can be accurate without
  being comprehensive; its existence alone does not make its claims true.
- **Author-only notes** preserve definitive setting truths where established,
  as well as unresolved questions, authorial decisions and discovery pathways.
  They are not evidence available to Scryer or its users.

The rule of thumb is: **if nobody in the setting knows definitively whether a claim is
true, do not state it as a definitive fact in Scryer-accessible files**. Instead,
make an appropriate belief or uncertainty explicit, and let accessible
evidence support a reader's inference. A direct question does not make hidden
authorial truth available. If someone does know, that permits consideration of
a plausible source; it does not require an article to reveal the conclusion.
Consult the author when who knows what, a claim's truth, or a source's scope is
unclear. Do not invent a definitive answer for a deliberately unresolved mystery.

Records offer a concrete alternative to assigning different truth values to
knowledge articles. This does not remove the need to track authorial truth,
uncertainty and source reliability privately. Familiarity and prevalence are
not measures of truth; a widely held belief may be mistaken and an obscure
source may be accurate.

### Finding opportunities

Look for articles that:

- describe what people believe, dispute or misunderstand, or what remains
  unexplained;
- summarize private motives, privileged knowledge or connections no single
  person may know, especially when the conclusion could emerge from evidence;
- state a specialist interpretation without distinguishing observations from
  conclusions, or compress competing perspectives into one account;
- describe consequential events or institutions where a firsthand account,
  artifact or everyday document could make a human perspective tangible.

For each candidate, ask what should remain accessible orientation, what might
be shown through one or more situated records, what belongs in author-only
notes, and what is genuinely unresolved. Do not force every uncertainty into a
record: an attributed sentence or an ordinary factual article may serve the
reader better. Preserve established lore and consult the author before
proposing specific wording or changing vault material.

## Facts, inferences and confirmation

For an investigation, distinguish:

- **Discoverable facts:** what accessible sources establish within their scope
  and what the user can reasonably learn independently. A record may establish
  that its sender made a claim without establishing the claim itself.
- **Handles:** names, phrases, identifiers or other details that invite a
  follow-up. A shared handle can suggest a connection; its presence alone does
  not establish one.
- **Inferences:** conclusions a user might draw by combining evidence. Check
  whether the evidence makes the intended inference compelling, rather than
  requiring the user to guess the author's intention.
- **Corroboration and confirmation:** independent evidence may make an
  inference compelling without a source declaring it true. Where a credible
  source can definitively establish a claim, identify its authority and exactly
  what it confirms; it may establish only part of a hypothesis. Do not require
  an accessible final answer when nobody in the setting knows it definitively.

Keep source evidence, user hypotheses and generated speculation distinct.
Speculation can help a user explore an inference but is not authoritative
confirmation. Do not rely on an LLM's judgment of whether an inference is
correct as the default confirmation mechanism.

Clues can offer handles for finding further material, and an authored record
might corroborate a suspicion. The current prototype supports direct record
reading and can use opened records as evidence in later scrys; availability,
selection and accurate attribution are not guaranteed. See the manual for the
current protocol and limitations.

## Designing and evaluating a pathway

1. Identify starting interests, independently accessible facts and the insight
   the user might reach. Separate established lore from user intent and proposed
   additions.
2. Record existing and proposed handles, with exact source locations. Consider
   multiple starting points and alternate routes; do not assume that a link or
   shared phrase will be noticed or retrieved.
3. Identify plausible inquiries, evidence and possible corroboration, including what
   happens when the user is right, wrong, uncertain, stuck or encounters the
   answer early. Decide which early disclosures are welcome, tolerable or
   undesirable.
4. Consider whether Scryer answers the actual question without needlessly making
   the user's inference. Direct and broad questions may call for different
   responses, but a direct question does not justify presenting an unsupported
   inference or author-only truth as fact. Neither prompts nor ranking guarantee
   the desired response.
5. Evaluate retrieval, selection, response quality and disclosure separately.
   Record queries, conditions and observations, including session history and
   failures. Offline previews and mocked tests do not prove live behavior.

Semantic relationships describe connections between concepts; pathways
describe possible experiences. Do not create an edge merely to encode a
desired journey. Search, menus, oracle and other routes can expose different
information, so assess them separately.

Experimental `discoverability` affects ranking, not truth, access or guaranteed
discovery. The earlier direction rejected hard knowledge gates; stateful
confirmation or gating has since been raised as a possibility for discussion,
not approved or implemented. Local packaging, ranking, passwords and prompt
instructions are not secrecy guarantees.

## Creating new pathways from existing lore

1. Choose an existing topic and review what Scryer can currently see.
Start with an article or to-do item, then look at related knowledge, records, metadata, and relationships. Identify details presented as certain that might instead be secret, disputed, or simply not widely known.
2. Flesh out the underlying lore together.
Ask who knows what, what they believe, and what is actually true. Ask the user if the lore is not already clear. The answers may clarify existing lore, change an earlier draft, or leave a question deliberately unresolved—as with how much Vlaakith knows about the afterlife.
3. Separate author truth from accessible knowledge.
Preserve the underlying account in hidden author notes, then revise knowledge articles to describe what people in the setting could reasonably know or believe. Also, flag other articles, metadata, or relationships that might still disclose the connection.
4. Create situated records.
Turn pieces of the situation into documents with an in-world purpose and plausible route onto the Aethernet: a dispatch, teaching text, research note, or distress call. Each source has a limited perspective; what its creator claims isn’t automatically the whole truth.
5. Map the possible discoveries.
In the hidden notes, list the accessible sources, what each contributes, and directions a curious reader might follow between them. Allow multiple starting points rather than prescribing an order.
6. Assess the bridges and gaps.
Ask what the evidence actually supports: a fact, a plausible hypothesis, or only a question. Missing bridges may be opportunities for another record, or intentional limits on what can be discovered. Check for accidental early disclosure.
7. Test and revise separately from the design.
Compilation and local record searches can check some mechanics, but they don’t prove that a natural investigation works. Record what was tested and leave retrieval, response quality, and disclosure as separate questions.

## Recording pathways

Keep setting-specific author-only notes outside the compiled vault unless an explicit
author-only exclusion mechanism is designed and verified. Markdown inside
`Contents` can be compiled and searched; relationship sidecars have their own
schema and disclosure behavior. Confirm publication authorization before
adding setting details to a shared document.

Record definitive authorial truths where established, unresolved questions and
decisions, and the intended insight. Map starting points; accessible facts,
claims, handles and their locations; possible inferences, inquiries and
corroboration; alternate routes, premature disclosure and dead ends; and
evaluation conditions and outcomes. Distinguish what a source claims from what
the author knows. Label material **proposed**, **authored** or **evaluated**,
and distinguish user-stated intent from established lore. A pathway record is
an opportunity map, not a semantic relationship or a promise of discovery.

## Pilot: the Trust and Cilvor

**Status:** discovery problem under discussion, not an implemented or
end-to-end-validated pathway. Existing accessible accounts describe the
Trust's philanthropic origin (`event.trust-origin`) and the theft of electrum
(`event.theft-of-cilvor`). The connecting article
`event.stolen-electrum-and-trust` explicitly connects them and describes the
Trust inheriting dragon sickness.

The desired experience is for independently discoverable evidence to support
the user's inference rather than routinely stating the connection. First ask
the author who, if anyone, knows the connection definitively and what each
accessible source could plausibly establish. If nobody does, the definitive
explanation belongs in author-only notes, not an accessible connecting article;
corroboration need not take the form of an explicit answer. Whether the existing
clues are sufficient and what early discovery is acceptable remain open.
Any vault changes require user authorization and author coordination.

An offline comparison found the connecting article readily ranked for broad
queries as well as a direct question; stronger uniform downweighting also
demoted the direct answer. In an authorized live pilot, a scope-prompt variant
did not reliably prevent disclosure, and selection differed between paired
calls. These limited observations do not establish rates or a solution.
Existing `requires` and `unlisted` metadata must not be assumed to enforce
prerequisites. Evaluate alternative routes and disclosure separately.
