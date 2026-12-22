# Package session desktop probe

This independent experiment opens the actual `AvaloniaProbe.View` window with a
`HostedInquirySession`. It writes a synthetic Markdown fixture to a temporary
directory, compiles it into an owned temporary package, and uses an in-process
scripted composer. It does not open a real vault or call a provider.

From the repository root:

```powershell
dotnet build experiments/PackageSessionProbe/PackageSessionProbe.csproj
dotnet run --project experiments/PackageSessionProbe/PackageSessionProbe.csproj
python -m unittest experiments/PackageSessionProbe/test_host.py -v
```

The application and process tests require a usable graphical desktop session.
The tests use the prebuilt Debug DLL. To run the scenario directly, pass
`--check`; `--check-startup-failure` intentionally reports an error and exits
nonzero after cleanup.

The normal process check asserts that the view applies the initial revision,
synthetic package evidence reaches the composer and a response reaches the
session, and the view applies the resulting revision. It then checks a
scripted composer failure produces an error projection, and that closing with a
gated action in flight does not release the package or fixture until work
drains. Finally it checks both resources are released. The startup failure
check injects a failure after host construction but before window construction
and checks that cleanup completes and the process reports failure.

Actions in the check are submitted through the session, not simulated UI
input; revision checks do not assert pixels or accessibility. Closing this
experiment drains asynchronously; it does not establish a product UI close
policy. The fixture is trusted executable code, not a network sandbox, and
this experiment does not establish provider selection or authorization
guarantees.

Restore currently reports advisory `GHSA-xrw6-gwf8-vvr9` for the transitive
`Tmds.DBus.Protocol` 0.21.2 dependency. Check the dependency's current status
before using this experiment beyond its intended scope.
