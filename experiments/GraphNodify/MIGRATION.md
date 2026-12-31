# Isolated Avalonia 12 production-copy build

This was a compile experiment, not a production upgrade. A copy of `src` and
`global.json` was made under
`%LOCALAPPDATA%\Temp\opencode\scryer-avalonia12-copy`, excluding bin and obj.
Only the copy's desktop and desktop-view package versions were changed from
11.3.7 to 12.2.2. No application code was changed.

The initial `dotnet build src/Scryer.Desktop/Scryer.Desktop.csproj` in that
copy failed NU1605: production's explicit Tmds.DBus.Protocol 0.21.3 pin
conflicts with Avalonia 12.2.2's Avalonia.FreeDesktop minimum of 0.94.1.
Changing that pin in the copy to 0.94.1 allowed build to succeed with two
CS0618 warnings: `TextBox.Watermark` in `SessionWindow.cs:20` and
`ProviderSettingsWindow.cs:128` is obsolete; use `PlaceholderText`.
No other compilation breaks were observed in this one build. That is not
evidence of behavioral compatibility, package safety or release readiness.

The projects already target net10.0. Migration still requires dependency and
license/advisory review, isolated frontend and host tests, native startup,
text/input/focus/selection and rendering checks, and packaged checks across
supported operating systems. Avalonia 12 changes touch/pen selection timing;
verify this and accessibility rather than assuming the compile suffices.
No runtime or test suite was run against the copied production host.
