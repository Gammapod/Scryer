---
purpose: "Feature-by-platform support and verification matrix for the CLI and desktop application."
when_to_read: "When planning platform work, assessing support, or preparing a release."
when_to_update: "When implementation, platform verification, dependencies, or support commitments change."
---

# Cross-platform support matrix

**Provider coordination:** Interactive CLI, standalone provider login/logout,
`--chatgpt-models`, and the live ChatGPT decision experiment use an exclusive
cooperative provider lease. Offline checks do not establish live provider behavior.
Normal desktop startup uses a session lease and the desktop selection store.
Explicit desktop offline and local CLI development paths remain available.

The intended desktop targets are Windows, macOS and Linux, with the CLI also
supported. Avalonia provides cross-platform UI infrastructure, but that does not
establish Scryer support. This matrix tracks repository capabilities and evidence,
not a release promise. Exact OS versions, CPU architectures, desktop environments
and release targets remain to be chosen and tested.

**Legend:** **Implemented** = code path exists, not necessarily tested on the
platform or live; **Experimental** = deliberately limited or exploratory;
**Not implemented** = known missing capability; **Unverified** = no sufficient
platform evidence; **N/A** = not applicable. A slash denotes both implementation
status and a verification caveat. Absence of evidence is not evidence of failure.

| Feature | Windows | macOS | Linux |
| --- | --- | --- | --- |
| CLI and core workflows | Implemented; offline checks exist, release/platform coverage unverified | Implemented shared code; platform operation unverified | Implemented shared code; platform operation unverified |
| Avalonia view with synthetic session | Experimental; desktop checks require a usable session and do not prove visual fidelity | Shared view; platform execution unverified | Shared view; platform execution unverified |
| Real desktop session host | Experimental normal startup restores approved exact ChatGPT or OpenRouter selection, or starts offline with settings; synthetic checks only | Not implemented as a supported host | Not implemented as a supported host |
| Desktop provider/model setup and consent UI | Normal startup retains two approvals and enables settings; one-time legacy ChatGPT import has separate confirmation. `--settings` is retired. UI interaction and live behavior remain under verification | Not implemented | Not implemented |
| Desktop live OpenRouter | Exact saved selection can be approved at normal startup; live compatibility unverified | Not implemented by supported host | Not implemented by supported host |
| Desktop offline and in-session provider switching | Explicit `--offline` is local-only without settings; normal offline startup has settings, with separate approval for switching; synthetic checks only | Shared offline path; host and platform execution unverified | Shared offline path; host and platform execution unverified |
| Saved-provider settings host adapter | Normal service supports saved selection, credential-only connection, separately approved model changes and authorized discovery. ChatGPT refresh can retain a recovery marker; cooperative lease and directory power-loss durability have limits. | Windows credential adapter unsupported | Windows credential adapter unsupported |
| Desktop OAuth setup, cancellation and local removal | Service and panel implemented; synthetic service checks only; frontend lifecycle, visuals and live OAuth unproven | Not implemented | Not implemented |
| OpenRouter remote key deletion | Not implemented; documented API requires a separate management key; use OpenRouter key management | Same | Same |
| CLI ChatGPT authentication/model selection | Implemented; live refresh, reauthorization and sign-out unverified | Not implemented credential storage | Not implemented credential storage |
| CLI guided OpenRouter credential management | Implemented; live operation unverified | Experimental Keychain flow; not verified on a real Mac | Not implemented |
| CLI OpenRouter environment key | Implemented; live compatibility unverified | Shared code; platform and live compatibility unverified | Shared code; platform and live compatibility unverified |
| Local package compilation and record catalog | Implemented shared workflow; offline synthetic checks, packaged-build coverage incomplete | Shared code; platform and packaged-build behavior unverified | Shared code; platform and packaged-build behavior unverified |
| Desktop development source mode | `--dev-compile` resolves launch working directory's `Contents`; synthetic offline checks, real compilation unverified | Shared code; desktop host unsupported and platform behavior unverified | Shared code; desktop host unsupported and platform behavior unverified |
| Desktop bundled production mode | No-argument embedded precompiled package path implemented; published executable verification outstanding | Shared code; host unsupported and packaged behavior unverified | Shared code; host unsupported and packaged behavior unverified |
| Desktop shutdown and temporary-package cleanup | Experimental drain and normal disposal; cancellation and crash cleanup not implemented | Product lifecycle not implemented or verified | Product lifecycle not implemented or verified |
| Native distribution, installation and updates | Release process and packaged-build verification not established | Release process, signing/notarization and packaged-build verification not established | Release process, native dependencies and packaged-build verification not established |
| Accessibility, input, rendering and scaling | Product validation not established | Unverified | Unverified |

The experimental desktop host disables provisional streaming even when saved
ChatGPT settings enable it. CLI OpenRouter output is buffered; provider behavior
and model quality require separate live evaluation. See
[provider-setup.md](provider-setup.md), [desktop-host.md](desktop-host.md), and
[frontend-adoption.md](frontend-adoption.md) for operational detail.

## Work needed before claiming a platform

1. Pick supported OS versions, architectures and Linux desktop/display targets;
   review the relevant Avalonia and .NET support matrices for the versions shipped.
2. Inventory authentication, OS credential stores, paths, permissions, native
   dependencies, temporary files and concurrent settings on that platform.
3. Run offline unit and integration checks and test actual GUI input, rendering,
   accessibility, lifecycle and packaged installation on the target OS. Record
   hardware/OS, versions, commands, results and limitations.
4. Evaluate each provider and model separately, only with explicit authorization
   for live calls, data disclosure and any cost. Do not mark a provider supported
   solely because a mock or GUI launch passed.
5. Establish release packaging and recovery, including macOS signing/notarization
   and Linux dependencies where applicable. Update individual cells as evidence
   changes; do not infer support across platforms from shared source.
