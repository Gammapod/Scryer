using System.Diagnostics;
using System.Net;

namespace Scryer;

public static class ChatGptLoginCommand
{
    public static async Task<int> RunAsync(TextWriter output, TextWriter error)
    {
        if (!OperatingSystem.IsWindows())
        {
            error.WriteLine("ChatGPT login currently supports Windows only.");
            return 1;
        }
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            error.WriteLine("Could not locate the local application-data directory.");
            return 1;
        }
        try
        {
            var store = new ChatGptWindowsCredentialStore(Path.Combine(root, "Scryer"));
            using var heldLock = store.AcquireRefreshLock();
            var previous = store.HasCredentials ? store.Load() : null;
            var hostId = store.GetOrCreateHostId();
            ChatGptCallbackListener? listener = null;
            for (var port = 1455; port <= 1474 && listener is null; port++)
            {
                try { listener = ChatGptCallbackListener.Start(hostId, port, previous?.ClientId, previous?.IdToken); }
                catch (HttpListenerException) { }
            }
            if (listener is null) throw new InvalidOperationException("No local sign-in callback port was available.");
            using (listener)
            using (var tokenClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
            using (var keyClient = ChatGptIdentityKeys.CreateClient())
            {
                output.WriteLine("Continue with ChatGPT in your browser. This requests permission to use your ChatGPT plan.");
                Process.Start(new ProcessStartInfo(listener.Attempt.AuthorizationUri.AbsoluteUri) { UseShellExecute = true });
                var callback = await listener.WaitAsync(CancellationToken.None);
                await ChatGptLoginFlow.CompleteAsync(listener.Attempt, callback, tokenClient, keyClient, store, CancellationToken.None, previous);
                output.WriteLine("ChatGPT login saved for this Windows user.");
                return 0;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or
            HttpListenerException or System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or
            HttpRequestException or OperationCanceledException)
        {
            error.WriteLine(e is ChatGptAuthorizationException ? e.Message :
                "ChatGPT login could not be completed. Check browser consent and network access, then try again.");
            return 1;
        }
    }
}
