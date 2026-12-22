---
purpose: "Index of maintained references for implemented commands, workflows, and limitations."
when_to_read: "When looking for a starting point on using, testing, or changing Scryer."
when_to_update: "When reference locations change; update linked guides when their behavior changes."
---

# Command and workflow reference index

This document describes **implemented prototype behavior**, not the planned
product. For required behavior and test coverage see
[invariants](invariants.md); for future work see [backlog](backlog.md).
For launch options and interactive commands at a glance, see the
[CLI guide](cli.md).
For vault formats, authoring metadata and compilation, see the
[vault and compilation manual](vault-compile.md).
For provider setup, model selection, authentication, and provider-specific
limitations see the [provider setup guide](provider-setup.md).
For frontend adoption plans and platform gaps, see the
[Windows checklist](frontend-adoption.md) and
[cross-platform matrix](cross-platform.md); these describe planned work,
not released capabilities.

## Launch

See the [CLI launch guide](cli.md#launch) for startup, options and logging;
[vault and compilation](vault-compile.md) for package contents, warnings and
privacy limitations; and [provider setup](provider-setup.md) for configuration.
The [experimental desktop host](desktop-host.md) has a separate saved-ChatGPT
startup and consent flow.

## Interactive commands

See the [CLI guide](cli.md#session-commands) for commands, choices and privacy,
the [state machine](state-machine.md) for transitions, and
[invariants](invariants.md#commands-and-session) for implementation details and
test traces.

### Records

The draft design specifications use “record” in an older, broader sense for
encyclopedia source material (for example A-06 and K-10). The current product
distinguishes knowledge, which is synthesized, from diegetic records, which are
read directly after the record protocol. The prototype does not expose raw
knowledge articles through `scour` or `read`. See [record commands](cli.md#records-and-choices)
and [record compilation](vault-compile.md#records).

## Current scry workflow

See the [state-machine reference](state-machine.md) for stages and transitions,
and [invariants](invariants.md#inquiry-workflow-and-evidence) for implementation
notes, limits and test traces. For interactive options and provider behavior, see
the [CLI guide](cli.md) and [provider setup guide](provider-setup.md).

## In-process inquiry display (experimental)

See [In-process inquiry display](inquiry-display.md).

## Offline development commands

See [Offline development commands](development-tools.md#offline-development-commands).

## Diagnostics and testing

See [Diagnostics and testing](development-tools.md#diagnostics-and-testing).
