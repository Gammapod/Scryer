# Browser callback probe

Static, credential-free experiment. This does not call OpenRouter or test OAuth.
`index.html` opens a same-origin popup, which sends back a fixed dummy code and
random state. The page accepts a message only from that popup and the same
origin, with matching state and the expected dummy code. This is not
production-ready authorization code.

`node experiments/BrowserProviderProbe/probe-checks.cjs` runs synthetic message
matching and cancellation checks, not a browser or real provider test.

For local testing, serve this directory over loopback HTTP:

```powershell
python -m http.server 8766 --bind 127.0.0.1 --directory experiments/BrowserProviderProbe
```

Open `http://127.0.0.1:8766/`. To test an actual itch iframe, zip the contents
of this directory, with `index.html` at the ZIP root, and upload as a private
HTML project. Do not upload credentials or private content. The same-origin
dummy callback does not establish behavior across the real provider's origin,
provider redirect acceptance, browser CORS, credential security, or inference.
