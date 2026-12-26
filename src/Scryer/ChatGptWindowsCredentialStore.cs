using System.Security.Cryptography;
using System.Text.Json;

namespace Scryer;

public sealed class ChatGptSavedCredentials
{
    public required string ClientId { get; init; }
    public required string Subject { get; init; }
    public required string AccessToken { get; init; }
    public required string IdToken { get; init; }
    public required string RefreshToken { get; init; }
    public required int ExpiresIn { get; init; }
    public required DateTimeOffset SavedAt { get; init; }
    public required string[] Scopes { get; init; }
    public DateTimeOffset? EarliestRefreshAt { get; init; }
}

// Windows-only, single-account first-login storage. The caller must verify the
// ID token before calling SaveNew. Existing files are never replaced.
public sealed class ChatGptWindowsCredentialStore(string directory)
{
    internal string DirectoryPath => Path.GetFullPath(directory);
    private string CredentialPath => Path.Combine(directory, "chatgpt-credentials.bin");
    public bool HasCredentials => File.Exists(CredentialPath);

    public FileStream AcquireRefreshLock()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Directory.CreateDirectory(directory);
        return new FileStream(Path.Combine(directory, "chatgpt-refresh.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    // Caller must hold the refresh lock throughout load, refresh and replacement.
    public void ReplaceAfterRefresh(ChatGptSavedCredentials record)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(record);
        string? temporary = null;
        try
        {
            var ciphertext = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
            temporary = Path.Combine(directory, $"chatgpt-{Guid.NewGuid():N}.tmp");
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(ciphertext);
                file.Flush(true);
            }
            File.Move(temporary, CredentialPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (temporary is not null && File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public string GetOrCreateHostId()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "chatgpt-host-id.txt");
        if (!File.Exists(path))
        {
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(file);
                writer.Write("urn:uuid:" + Guid.NewGuid().ToString("D"));
            }
            catch (IOException) when (File.Exists(path)) { }
        }
        var hostId = File.ReadAllText(path);
        if (!hostId.StartsWith("urn:uuid:", StringComparison.Ordinal) ||
            !Guid.TryParseExact(hostId["urn:uuid:".Length..], "D", out var id) || id.ToString("D")[14] != '4')
            throw new InvalidOperationException("Saved ChatGPT host identity is invalid.");
        return hostId;
    }

    public void SaveNew(string clientId, string subject, UnvalidatedChatGptTokens tokens)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        var record = new ChatGptSavedCredentials
        {
            ClientId = clientId, Subject = subject, AccessToken = tokens.AccessToken,
            IdToken = tokens.IdToken, RefreshToken = tokens.RefreshToken,
            ExpiresIn = tokens.ExpiresIn, SavedAt = DateTimeOffset.UtcNow,
            Scopes = tokens.GrantedScopes.ToArray(), EarliestRefreshAt = tokens.EarliestRefreshAt
        };
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(record);
        try
        {
            var ciphertext = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, $"chatgpt-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(ciphertext);
                    file.Flush(true);
                }
                File.Move(temporary, CredentialPath, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    public ChatGptSavedCredentials Load()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var ciphertext = File.ReadAllBytes(CredentialPath);
        if (ciphertext.Length > 262144) throw new InvalidOperationException("Credential file is too large.");
        var plaintext = ProtectedData.Unprotect(ciphertext, null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<ChatGptSavedCredentials>(plaintext) ?? throw new JsonException(); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    // Only delete a signed-out file while holding the refresh lock. Never delete
    // a reauthorized or otherwise nonempty credential, even after revocation.
    public bool DeleteCleared()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var heldLock = AcquireRefreshLock();
        if (!File.Exists(CredentialPath)) return false;
        var record = Load();
        if (!string.IsNullOrEmpty(record.AccessToken) || !string.IsNullOrEmpty(record.IdToken) ||
            !string.IsNullOrEmpty(record.RefreshToken))
            throw new InvalidOperationException("Credentials are not cleared.");
        File.Delete(CredentialPath);
        return true;
    }
}
