using System.Net;

// Compiled only into the test executable, never the production CLI.
internal static class CliOfflineTestRuntime
{
    public static string Root { get; private set; } = "";
    public static string[] Initialize(string[] args)
    {
        if (args.Length == 0 || !Path.IsPathFullyQualified(args[0]) || !Directory.Exists(args[0]))
            throw new ArgumentException("The offline test host requires an existing absolute synthetic root.");
        Root = Path.GetFullPath(args[0]);
        return args[1..];
    }

    public static HttpClient CreateClient() => new(new DenyNetwork());

    private sealed class DenyNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Console.Error.WriteLine("OFFLINE TEST FAILURE: provider request attempted.");
            throw new InvalidOperationException("Network is prohibited in the offline CLI test host.");
        }
    }
}
