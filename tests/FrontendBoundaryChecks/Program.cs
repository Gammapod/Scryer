using AvaloniaProbe;

var references = typeof(ProbeWindow).Assembly.GetReferencedAssemblies();
if (!references.Any(r => r.Name == "Scryer.Contracts") || references.Any(r => r.Name == "Scryer"))
    throw new Exception("View must reference the contract, not the engine.");
Console.WriteLine("CONTRACT frontend view excludes engine passed");
