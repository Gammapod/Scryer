---
purpose: "Platform feasibility, implementation status, and verification evidence."
primary_audience: [scryer-dev, scryer-ux]
when_to_read: "When planning platform work or assessing a release."
when_to_update: "When platform implementation, evidence, dependencies, or priorities change."
---

# Cross-platform compatibility

This is a planning and evidence matrix, not a support or release promise.
The current focus is exploring macOS and Linux desktop and Android and iPhone
possibilities. Web/itch is de-prioritized, not abandoned. Platform order, OS
versions, architectures, devices and release commitments are not yet decided.
This updates the [archived matrix](archive/cross-platform.md); current behavior
and test boundaries are described in [operations](operations.md),
[frontend](frontend.md) and [invariants](invariants.md).

**Reading the matrix:** Shared code or an existing code path is not evidence
that an app builds, runs, or is safe on a particular platform. “Unverified”
does not mean broken. No macOS, Linux, Android or iOS execution is established
by the evidence recorded here. Checks using synthetic sessions or mocked HTTP
do not verify native UI, live providers or release readiness.

| Capability | Windows | macOS | Linux | Android / iPhone (iOS) |
| --- | --- | --- | --- | --- |
| Core, CLI and local compilation | Shared implementation; offline synthetic checks | Shared implementation; platform execution unverified | Shared implementation; platform execution unverified | No mobile host established; CLI is not a mobile product |
| Avalonia frontend and desktop host | Experimental desktop application; native interaction and rendering not comprehensively verified | Shared desktop/view code; native execution and host behavior unverified | Shared desktop/view code; native execution and host behavior unverified | No Android or iOS application project or mobile host established; shared view is not a mobile UI |
| Offline desktop and bundled package | Explicit offline path exists; one user reports the synthetic packaged app opened offline | Shared path; execution and packaging unverified | Shared path; execution and packaging unverified | Mobile package access, storage and lifecycle not implemented or verified |
| Desktop provider settings, setup and recovery | Windows saved-provider host exists; consent and recovery boundaries apply; synthetic checks and limited user-reported live experience | Experimental OpenRouter-only host and Keychain path implemented; synthetic checks only, actual Mac, browser, Keychain and live provider unverified; ChatGPT unsupported | Windows credential adapter does not support this platform; alternative host not implemented | Mobile provider host, credential storage and recovery not implemented |
| CLI OpenRouter | Guided login and environment key paths exist; live compatibility not comprehensively verified | Experimental guided Keychain path and shared environment-key path; platform and live behavior unverified | Environment-key path shared; guided login not implemented; platform and live behavior unverified | No mobile CLI/provider integration established |
| CLI ChatGPT | Windows credential and login path exists; limited user-reported live desktop use is not general CLI verification | CLI credential/login path requires Windows | CLI credential/login path requires Windows | No mobile provider integration established |
| Native distribution and accessibility | One unsigned synthetic Windows x64 ZIP tested by the user; clean-machine operation, runtime remediation, accessibility and release process remain open | Packaging, signing/notarization, input, accessibility and installation unverified | Packaging, native dependencies, desktop environments, input and accessibility unverified | Device UI, touch, keyboard, accessibility, lifecycle, signing, store rules and distribution unverified |

The desktop project targets `net10.0` and uses Avalonia.Desktop 12.2.2;
the view is separately referenced. The current `SessionWindow` is a desktop
window with a 1100×720 initial size and 700×450 minimum; mobile presentation
would need adaptation. Neither that separation nor Avalonia's cross-platform
infrastructure establishes an Android/iOS port. The macOS OpenRouter settings
host uses the experimental Keychain store; Linux, mobile and macOS ChatGPT
alternatives need their own design and verification. Existing
desktop editorial provisional streaming is distinct from disabled legacy
desktop ChatGPT streaming. Removing an OpenRouter key locally does not revoke
it remotely. Temporary plaintext packages may survive abnormal termination.

## Evidence and next experiments

- **Windows baseline:** the user reports a synthetic packaged app opening
  offline and a successful ChatGPT inquiry and follow-ups in one session.
  This does not establish clean-machine behavior, fresh setup, other providers,
  or release readiness. The runtime pack requires independent verification
  and packaging remediation before distribution; see [backlog](backlog.md).
- **Desktop feasibility:** Windows cross-publish produced synthetic,
  self-contained multi-file desktop ZIPs for both macOS architectures, with
  selected runtime files compared to local 10.0.16 packs. They have not run on
  a Mac. See [operations](operations.md#macos-synthetic-desktop-cross-publish-experiment).
  Choose representative macOS and Linux machines,
  architectures and, for Linux, desktop/display environments. First build and
  run focused offline checks with synthetic fixtures, then exercise an offline
  packaged app, SQLite, window lifecycle, input, rendering and accessibility.
  Record versions, commands, results and failures; do not infer a successful
  provider host from an offline launch.
- **Mobile feasibility:** separately investigate Android and iOS host projects,
  SDK/workload and device requirements, package/SQLite access, app lifecycle,
  touch and small-screen UX, OS credential stores and authentication callbacks.
  A minimal offline synthetic prototype would precede any provider integration.
  These are questions and proposed experiments, not implemented features or a
  commitment to ship.
- **Provider and release checks:** design each platform's explicit provider
  selection, consent, credential storage, cancellation and recovery before
  testing it. Live OAuth, content disclosure and potentially paid inference
  require separate user authorization. Check current .NET, Avalonia, OS and
  provider requirements at implementation time; test real devices, packaging,
  signing, privacy and distribution independently. Compiled packages are not
  access control.

The browser experiments and their limited evidence remain in the
[backlog](backlog.md#distribution-experiment); they do not establish a web
product, secure credentials or inference compatibility.
