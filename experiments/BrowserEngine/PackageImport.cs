using System.Text;

// Bounded copy to the browser runtime's virtual filesystem; caller owns successful file.
internal static class PackageImport
{
    internal const int MaxBytes = 32 * 1024 * 1024;
    private static readonly byte[] Header = Encoding.ASCII.GetBytes("SQLite format 3\0");

    internal static async Task CopyAsync(Stream input, string destination, CancellationToken token, int maxBytes = MaxBytes)
    {
        if (maxBytes < Header.Length) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        var created = false;
        try
        {
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            var buffer = new byte[64 * 1024];
            var header = new byte[Header.Length];
            var headerCount = 0;
            long total = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var read = await input.ReadAsync(buffer.AsMemory(), token);
                if (read == 0) break;
                total += read;
                if (total > maxBytes) throw new InvalidDataException("Package exceeds limit.");
                var collect = Math.Min(read, Header.Length - headerCount);
                if (collect > 0)
                {
                    Array.Copy(buffer, 0, header, headerCount, collect);
                    headerCount += collect;
                }
                await output.WriteAsync(buffer.AsMemory(0, read), token);
            }
            if (headerCount != Header.Length || !header.AsSpan().SequenceEqual(Header))
                throw new InvalidDataException("Invalid SQLite header.");
            token.ThrowIfCancellationRequested();
        }
        catch
        {
            if (created) TryDelete(destination);
            throw;
        }
    }

    internal static void TryDelete(string? path)
    {
        if (path is null) return;
        try { File.Delete(path); } catch { /* Best effort; not secure erasure. */ }
    }
    internal static string NewPath() =>
        Path.Combine(Path.GetTempPath(), $"scryer-local-{Guid.NewGuid():N}.sqlite");
}
