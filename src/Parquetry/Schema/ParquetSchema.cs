using System.Text;

namespace Parquetry.Schema;

/// <summary>
/// One column of a file. Every column is required: it cannot hold a null.
/// </summary>
internal sealed class ColumnSchema
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] _nameUtf8;

    /// <summary>Creates a column.</summary>
    /// <exception cref="ArgumentException">
    /// The name is not valid text, or the type is not a
    /// <see cref="PhysicalType"/>.
    /// </exception>
    public ColumnSchema(string name, PhysicalType type)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentException($"The type of column '{name}' is {type}, which is not a Parquet type.", nameof(type));
        }

        try
        {
            _nameUtf8 = StrictUtf8.GetBytes(name);
        }
        catch (EncoderFallbackException error)
        {
            throw new ArgumentException("The column name is not valid text, so it cannot be written as UTF-8.", nameof(name), error);
        }

        Name = name;
        Type = type;
    }

    private ColumnSchema(ColumnSchema column, int index)
    {
        _nameUtf8 = column._nameUtf8;
        Name = column.Name;
        Type = column.Type;
        Index = index;
    }

    /// <summary>The column's name.</summary>
    public string Name { get; }

    /// <summary>
    /// The column's position in its schema, counted from zero. Null for a
    /// column that is not in a schema.
    /// </summary>
    public int? Index { get; }

    /// <summary>The type the column's values are stored as.</summary>
    public PhysicalType Type { get; }

    /// <summary>The column's name in UTF-8, as the footer holds it.</summary>
    public ReadOnlySpan<byte> NameUtf8 => _nameUtf8;

    /// <summary>
    /// The column's name and index, as an error message gives them. A
    /// column that is not in a schema is described by its name alone.
    /// </summary>
    public string Describe() => Index is { } index ? $"'{Name}' at index {index}" : $"'{Name}'";

    /// <summary>A copy of the column with its index set.</summary>
    public ColumnSchema At(int index) => new(this, index);
}

/// <summary>
/// The columns of a file, in order. The schema keeps a copy of each column
/// it is given, with the column's index set.
/// </summary>
internal sealed class ParquetSchema
{
    private readonly ColumnSchema[] _columns;

    /// <summary>Creates a schema.</summary>
    /// <param name="columns">The columns, in order.</param>
    /// <param name="allowDuplicateNames">
    /// Whether two columns can have the same name. Most readers cannot read
    /// a file that has such columns.
    /// </param>
    /// <exception cref="ArgumentException">
    /// There are no columns, a column is null, or two columns have the same
    /// name and <paramref name="allowDuplicateNames"/> is false.
    /// </exception>
    public ParquetSchema(IEnumerable<ColumnSchema> columns, bool allowDuplicateNames = false)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ColumnSchema[] given = [.. columns];
        if (given.Length == 0)
        {
            throw new ArgumentException("A schema needs at least one column.", nameof(columns));
        }

        _columns = new ColumnSchema[given.Length];
        for (var index = 0; index < given.Length; index++)
        {
            if (given[index] is null)
            {
                throw new ArgumentException($"The column at index {index} is null.", nameof(columns));
            }

            _columns[index] = given[index].At(index);
        }

        if (allowDuplicateNames)
        {
            return;
        }

        var firstIndexOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < _columns.Length; index++)
        {
            var name = _columns[index].Name;
            if (!firstIndexOf.TryAdd(name, index))
            {
                throw new ArgumentException(
                    $"The columns at index {firstIndexOf[name]} and index {index} are both named " +
                    $"'{name}'. Most readers cannot read a file with such columns. " +
                    $"A schema created with {nameof(allowDuplicateNames)} set to true accepts them.",
                    nameof(columns));
            }
        }
    }

    /// <summary>The columns, in the order they have in the file.</summary>
    public IReadOnlyList<ColumnSchema> Columns => _columns;
}
