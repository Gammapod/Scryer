using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scryer;

public interface IEditorialExportSession
{
    EditorialExportSnapshot ExportSnapshot { get; }
}

// Packet objects are detached JSON values constructed by the engine. Their
// content is sensitive, untrusted, and is not an exact provider wire capture.
public sealed record EditorialExportSnapshot(int Schema, EditorialMetricsSnapshot Metrics,
    ImmutableArray<JsonElement> Packets);

// Create-only: the destination is never overwritten. A crash can leave the
// private temporary file behind; neither file system durability nor local-only
// behavior of mounted/synchronized directories can be guaranteed.
public static class EditorialExportFile
{
    public static void SaveNew(string path, EditorialExportSnapshot snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(snapshot);
        var destination = Path.GetFullPath(path);
        if (destination.StartsWith(@"\\", StringComparison.Ordinal))
            throw new IOException("Network paths are not supported.");
        if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(destination)!).DriveType == DriveType.Network)
            throw new IOException("Network paths are not supported.");
        var directory = Path.GetDirectoryName(destination)!;
        var temporary = Path.Combine(directory, $".scryer-export-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temporary, options))
            {
                created = true;
                JsonSerializer.Serialize(stream, snapshot, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Converters = { new JsonStringEnumConverter() }
                });
                stream.Flush(true);
            }
            File.Move(temporary, destination, false);
        }
        finally
        {
            if (created) try { File.Delete(temporary); } catch { }
        }
    }
}
