namespace Scryer;

public static class ChatGptModelsCommand
{
    public static async Task<int> RunAsync(TextWriter output, TextWriter error)
    {
        if (!OperatingSystem.IsWindows())
        {
            error.WriteLine("ChatGPT credentials currently support Windows only.");
            return 1;
        }
        try
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException();
            var store = new ChatGptWindowsCredentialStore(Path.Combine(root, "Scryer"));
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            var credentials = await ChatGptTokenRefresh.EnsureFreshAsync(store, client, DateTimeOffset.UtcNow, CancellationToken.None);
            var models = await new ChatGptModelCatalog(client).ListAsync(credentials.AccessToken, CancellationToken.None);
            foreach (var model in models)
                output.WriteLine($"{Clean(model.Slug)} — {Clean(model.DisplayName)}");
            if (models.Count == 0) output.WriteLine("No visible ChatGPT models are available to this account.");
            return 0;
        }
        catch (Exception e) when (e is ScryException or IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        {
            error.WriteLine(e is ScryException ? e.Message : "ChatGPT model listing is unavailable. Check the saved login.");
            return 1;
        }
    }

    private static string Clean(string value) => new(value.Where(c => !char.IsControl(c)).ToArray());
}
