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
            throw new ArgumentException($"{type} is not a Parquet type.", nameof(type));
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

    /// <summary>The column's name.</summary>
    public string Name { get; }

    /// <summary>The type the column's values are stored as.</summary>
    public PhysicalType Type { get; }

    /// <summary>The column's name in UTF-8, as the footer holds it.</summary>
    public ReadOnlySpan<byte> NameUtf8 => _nameUtf8;
}

/// <summary>
/// The columns of a file, in order.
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
        _columns = [.. columns];
        if (_columns.Length == 0)
        {
            throw new ArgumentException("A schema needs at least one column.", nameof(columns));
        }

        if (Array.IndexOf(_columns, null) >= 0)
        {
            throw new ArgumentException("A column is null.", nameof(columns));
        }

        if (allowDuplicateNames)
        {
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in _columns)
        {
            if (!names.Add(column.Name))
            {
                throw new ArgumentException(
                    $"Two columns are named '{column.Name}'. Most readers cannot read a file with such columns. " +
                    $"A schema created with {nameof(allowDuplicateNames)} set to true accepts them.",
                    nameof(columns));
            }
        }
    }

    /// <summary>The columns, in the order they have in the file.</summary>
    public IReadOnlyList<ColumnSchema> Columns => _columns;
}
