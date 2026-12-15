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

## Facts, inferences and confirmation

For an investigation, distinguish:

- **Discoverable facts:** what sources establish and what the user can
  reasonably learn independently.
- **Handles:** names, phrases, identifiers or other details that invite a
  follow-up. A shared handle can suggest a connection; its presence alone does
  not establish one.
- **Inferences:** conclusions a user might draw by combining evidence. Check
  whether the evidence makes the intended inference compelling, rather than
  requiring the user to guess the author's intention.
- **Confirmation:** an authored source or other deliberately designed means of
  establishing a conclusion. Identify exactly what it confirms; a source may
  establish one part of a hypothesis without establishing another. A
  diegetic record can have a perspective and need not be automatically reliable.

Keep source evidence, user hypotheses and generated speculation distinct.
Speculation can help a user explore an inference but is not authoritative
confirmation. Do not rely on an LLM's judgment of whether an inference is
correct as the default confirmation mechanism.

The current exploration favors search trails and authored records: clues offer
handles for finding further material, and an exact record might corroborate
what the user suspects. An exact-text protocol and using a discovered record as
evidence in later scrys are possibilities, not implemented guarantees. Where a
record is intended as definitive, explain its authority and scope. Consult the
author on lore, wording and source reliability.

## Designing and evaluating a pathway

1. Identify starting interests, independently accessible facts and the insight
   the user might reach. Separate established lore from user intent and proposed
   additions.
2. Record existing and proposed handles, with exact source locations. Consider
   multiple starting points and alternate routes; do not assume that a link or
   shared phrase will be noticed or retrieved.
3. Identify plausible inquiries, evidence and confirmation, including what
   happens when the user is right, wrong, uncertain, stuck or encounters the
   answer early. Decide which early disclosures are welcome, tolerable or
   undesirable.
4. Consider whether Scryer answers the actual question without needlessly making
   the user's inference. Direct questions and broad inquiries may reasonably
   call for different responses; neither prompts nor ranking guarantee this.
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

## Recording pathways

Keep setting-specific records outside the compiled vault unless an explicit
author-only exclusion mechanism is designed and verified. Markdown inside
`Contents` can be compiled and searched; relationship sidecars have their own
schema and disclosure behavior. Confirm publication authorization before
adding setting details to a shared document.

Record intent and starting points; facts, handles and their locations; possible
inferences, inquiries and confirmation; alternatives and risks; and evaluation
conditions and outcomes. Label material **proposed**, **authored** or
**evaluated**, and distinguish user-stated intent from established lore.

## Pilot: the Trust and Cilvor

**Status:** discovery problem under discussion, not an implemented or
end-to-end-validated pathway. Existing accessible accounts describe the
Trust's philanthropic origin (`event.trust-origin`) and the theft of electrum
(`event.theft-of-cilvor`). The connecting article
`event.stolen-electrum-and-trust` explicitly connects them and describes the
Trust inheriting dragon sickness.

The desired experience is for independently discoverable facts to support the
user's inference, with confirmation available without routinely volunteering
the connection in broad answers. Whether the existing clues are sufficient,
what confirmation should look like, and what early discovery is acceptable
remain open. User-stated setting intent and any new mechanism or shared
identifier require author coordination before vault changes.

An offline comparison found the connecting article readily ranked for broad
queries as well as a direct question; stronger uniform downweighting also
demoted the direct answer. In an authorized live pilot, a scope-prompt variant
did not reliably prevent disclosure, and selection differed between paired
calls. These limited observations do not establish rates or a solution.
Existing `requires` and `unlisted` metadata must not be assumed to enforce
prerequisites. Evaluate alternative routes and disclosure separately.
