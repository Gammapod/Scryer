using Scryer;
using Scryer.Editorial;

var checks = 0;
void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    checks++;
    Console.WriteLine($"PASS {name}");
}
void Reject(Action action)
{
    try { action(); }
    catch (InvalidOperationException) { return; }
    throw new Exception("Expected missing exact selection rejection.");
}

var healthyChecks = 0;
var config = new DurableProviderConfiguration("openrouter", null, "fixture/exact-model");
var binding = OpenRouterEditorialBinding.Create(config, "synthetic-binding-key", () => healthyChecks++);
Check(binding.Provider == "openrouter" && binding.Model == "fixture/exact-model",
    "BIND exact saved provider/model captured without default");
Check(healthyChecks == 0, "BIND construction does not call health or provider");
Reject(() => OpenRouterEditorialBinding.Create(new("chatgpt", "gpt-fixture", "fixture/model"),
    "synthetic-binding-key", () => { }));
Reject(() => OpenRouterEditorialBinding.Create(new("openrouter", null, null),
    "synthetic-binding-key", () => { }));
Check(healthyChecks == 0, "BIND mismatched provider rejected before activity");
var generation = binding.Generation;
binding.Dispose();
binding.Dispose();
try
{
    await generation.SelectAsync(new("question", [], [], []), default);
    throw new Exception("Disposed binding should fail closed.");
}
catch (EditorialException e) when (e.Failure == EditorialFailure.Recovery)
{
    Check(binding.Model == "fixture/exact-model", "BIND disposal rejects generation and retains no alternate selection");
}
Console.WriteLine($"{checks} editorial binding checks passed.");
