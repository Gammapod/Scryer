namespace Scryer;

// Application-owned defaults: change the limit or column order here.
// Only fields already present in the record descriptor can be displayed.
public enum ScourColumn { Id, Title, Type, Sender }

public sealed class ScourDisplayPolicy
{
    public static ScourDisplayPolicy Default { get; } = new(10,
        [ScourColumn.Id, ScourColumn.Title, ScourColumn.Type, ScourColumn.Sender]);

    public int RowLimit { get; }
    public IReadOnlyList<ScourColumn> Columns { get; }

    public ScourDisplayPolicy(int rowLimit, IEnumerable<ScourColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var selected = columns.ToArray();
        if (rowLimit is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(rowLimit));
        if (selected.Length == 0 || selected.Distinct().Count() != selected.Length ||
            selected.Any(c => !Enum.IsDefined(c)))
            throw new ArgumentException("Select distinct supported columns.", nameof(columns));
        RowLimit = rowLimit;
        Columns = Array.AsReadOnly(selected);
    }

    internal static string Heading(ScourColumn column) => column switch {
        ScourColumn.Id => "ID", ScourColumn.Title => "Title",
        ScourColumn.Type => "Type", ScourColumn.Sender => "From",
        _ => throw new ArgumentOutOfRangeException(nameof(column))
    };

    internal static string Value(ScourStore.RecordDescriptor item, ScourColumn column) => column switch {
        ScourColumn.Id => item.Id, ScourColumn.Title => item.Name,
        ScourColumn.Type => item.Type, ScourColumn.Sender => item.Sender,
        _ => throw new ArgumentOutOfRangeException(nameof(column))
    };
}
