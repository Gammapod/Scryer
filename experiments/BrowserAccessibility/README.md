# Stock Avalonia browser accessibility comparison

An isolated offline UI fixture: a text heading, a visible label, a text box
with `AutomationProperties.Name` and `LabeledBy`, a button, and status text.
It uses stock Avalonia 11.3.7 controls and Fluent theme, no Scryer view, vault,
provider, credentials or application backend. Pressing the button only changes
the local status text. The named input is deliberately both visibly labeled and
given automation metadata; this does not assert browser support for either.

Prerequisites: pinned .NET 10 SDK, `wasm-tools` and restored packages. Build:

```powershell
dotnet publish experiments/BrowserAccessibility/BrowserAccessibility.csproj -c Release
cd experiments/BrowserAccessibility/bin/Release/net10.0-browser/publish/wwwroot
python -m http.server 8001 --bind 127.0.0.1
```

Open `http://127.0.0.1:8001/` over HTTP. After the controls visibly appear,
inspect the DOM and browser accessibility tree, including with the input focused.
Compare against BrowserSession in the same browser and device. Try Tab, typing,
button activation and a real screen reader separately. The loading text is static
HTML in the host, as in BrowserSession; its presence does not prove startup is
still underway. There are no custom `BrowserPlatformOptions`; Avalonia's defaults
apply. Publishing does not establish rendered behavior or accessibility.
