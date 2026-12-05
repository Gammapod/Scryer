namespace Scryer;

public static class ChatGptLogoutCommand
{
    public static async Task<int> RunAsync(TextWriter output, TextWriter error)
    {
        if (!OperatingSystem.IsWindows())
        {
            error.WriteLine("ChatGPT sign-out currently supports Windows only.");
            return 1;
        }
        try
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException();
            var store = new ChatGptWindowsCredentialStore(Path.Combine(root, "Scryer"));
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            await ChatGptSignOut.RevokeAsync(store, client, CancellationToken.None);
            output.WriteLine("ChatGPT signed out. The account registration and host ID were retained.");
            return 0;
        }
        catch (Exception e) when (e is ScryException or IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        {
            error.WriteLine(e is ScryException ? e.Message : "ChatGPT sign-out is unavailable. Check the saved login.");
            return 1;
        }
    }
}
