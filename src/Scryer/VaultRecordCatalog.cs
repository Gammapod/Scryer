using Microsoft.Data.Sqlite;
using ScourStore;
using YamlDotNet.RepresentationModel;

namespace Scryer;

// Catalog version is independent of the existing v5 knowledge schema.
public static class VaultRecordCatalog
{
    private static readonly HashSet<string> ProtectionKeys = new(StringComparer.OrdinalIgnoreCase)
        { "key", "password", "encrypted", "encryption", "decrypt", "locked" };

    public static bool TryInput(VaultRecord record, out RecordInput? input)
    {
        input = null;
        try
        {
            var yaml = new YamlStream();
            yaml.Load(new StringReader(record.Frontmatter));
            if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode map ||
                map.Children.Keys.OfType<YamlScalarNode>().Any(k => k.Value is not null && ProtectionKeys.Contains(k.Value)))
                return false;
            string? Field(string key)
            {
                if (!map.Children.TryGetValue(new YamlScalarNode(key), out var node) ||
                    node is not YamlScalarNode scalar || string.IsNullOrWhiteSpace(scalar.Value) ||
                    (!scalar.Tag.IsEmpty && scalar.Tag.Value != "tag:yaml.org,2002:str") ||
                    (scalar.Style == YamlDotNet.Core.ScalarStyle.Plain &&
                     (scalar.Value.Equals("null", StringComparison.OrdinalIgnoreCase) || scalar.Value == "~" ||
                      scalar.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                      scalar.Value.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                      double.TryParse(scalar.Value, System.Globalization.NumberStyles.Float,
                          System.Globalization.CultureInfo.InvariantCulture, out _))))
                    return null;
                return scalar.Value;
            }
            var name = Field("name");
            var type = Field("type");
            var sender = Field("sender");
            if (name is null || type is null || sender is null) return false;
            var candidate = new RecordInput(record.RecordId, name, type, sender, record.Body);
            _ = RecordStore.FromPlaintext([candidate]);
            input = candidate;
            return true;
        }
        catch (Exception e) when (e is YamlDotNet.Core.YamlException or ArgumentException or InvalidDataException)
        {
            return false;
        }
    }

    public static RecordStore? Load(string path)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            var packageVersion = Convert.ToInt32(version.ExecuteScalar());
            if (packageVersion is >= 1 and <= 4) return null; // Older searchable packages have no record catalog.
            if (packageVersion != 5)
                throw new ScryException("Unsupported knowledge package.");
            using var tables = db.CreateCommand();
            tables.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name IN ('scryer_record_catalog', 'scryer_records')";
            using var tableReader = tables.ExecuteReader();
            var names = new HashSet<string>(StringComparer.Ordinal);
            while (tableReader.Read()) names.Add(tableReader.GetString(0));
            tableReader.Close();
            if (names.Count == 0) return null; // Legacy v5: never infer records from knowledge.
            if (names.Count != 2) throw new ScryException("Incomplete record catalog.");
            using var marker = db.CreateCommand();
            marker.CommandText = "SELECT version FROM scryer_record_catalog";
            using var markerReader = marker.ExecuteReader();
            if (!markerReader.Read() || markerReader.GetInt64(0) != 1 || markerReader.Read())
                throw new ScryException("Unsupported record catalog.");
            markerReader.Close();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT id, name, type, sender, body FROM scryer_records ORDER BY id";
            using var reader = command.ExecuteReader();
            var inputs = new List<RecordInput>();
            while (reader.Read())
                inputs.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
            if (inputs.Any(x => string.IsNullOrWhiteSpace(x.Name) || string.IsNullOrWhiteSpace(x.Type) || string.IsNullOrWhiteSpace(x.Sender)) ||
                inputs.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != inputs.Count)
                throw new ScryException("Invalid record catalog.");
            return RecordStore.FromPlaintext(inputs);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or ArgumentException or InvalidCastException or OverflowException)
        {
            throw new ScryException("Could not load record catalog from knowledge package.");
        }
    }
}
