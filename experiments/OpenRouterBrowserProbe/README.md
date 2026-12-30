# OpenRouter browser authorization probe

Disposable, static experiment, not Scryer's provider implementation. The user
must explicitly initiate OpenRouter authorization and separately approve the
code exchange. A third action sends one synthetic streaming inference using the
exact model ID supplied by the user; this may incur charges. The exchange may
issue a real spend-capable key. It is not saved or displayed; the user must independently
review and revoke the key remotely, including after an ambiguous failure.

The probe requests a one-hour expiry and $1 limit, but the user's OpenRouter
authorization UI determines the actual settings. Check them there. It retains
the verifier, callback code and returned key only in memory; JavaScript memory
cannot be securely erased. The callback URL can be observed by browser or
hosting infrastructure before it is cleaned. Browser extensions and scripts
on the same origin are in the trust boundary; itch paths are not origin
isolation. No privacy or security guarantee is made.

`node experiments/OpenRouterBrowserProbe/probe-checks.cjs` runs synthetic
message-routing, exchange and inference checks with a fake fetch, not live OAuth, actual
browser behavior, credential security or provider compatibility. The static
ZIP should contain only the two HTML files, CSS and the two JavaScript files.
