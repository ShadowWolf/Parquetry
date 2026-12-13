using Parquetry.Schema;
using Parquetry.Shredding;

namespace Parquetry.Tests.Shared;

/// <summary>
/// A hand-written shredder for a file with any number of
/// <see cref="long"/> columns, named c0, c1, and so on unless names are
/// given. A row is one number, and column n receives that number plus n.
/// </summary>
internal sealed class WideRowShredder : RowShredder<long>
{
    private readonly ColumnBuffer<long>[] _columns;

    private WideRowShredder(ColumnBuffers buffers, int columnCount)
    {
        _columns = new ColumnBuffer<long>[columnCount];
        for (var column = 0; column < columnCount; column++)
        {
            _columns[column] = buffers.Get<long>(column);
        }
    }

    /// <summary>
    /// Returns the schema and shredder for <paramref name="columnCount"/>
    /// columns.
    /// </summary>
    public static RowTypeInfo<long> TypeInfo(int columnCount) => new(
        new ParquetSchema(Enumerable.Range(0, columnCount).Select(column => new ColumnSchema($"c{column}", PhysicalType.Int64))),
        buffers => new WideRowShredder(buffers, columnCount));

    /// <summary>
    /// Returns the schema and shredder for columns with the given names.
    /// </summary>
    public static RowTypeInfo<long> TypeInfo(IReadOnlyList<string> names, bool allowDuplicateNames) => new(
        new ParquetSchema(names.Select(name => new ColumnSchema(name, PhysicalType.Int64)), allowDuplicateNames),
        buffers => new WideRowShredder(buffers, names.Count));

    /// <inheritdoc />
    public override void Shred(in long row)
    {
        for (var column = 0; column < _columns.Length; column++)
        {
            _columns[column].Append(row + column);
        }
    }
}
