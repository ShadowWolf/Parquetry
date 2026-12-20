using Parquetry.Format;
using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;

namespace Parquetry.Shredding;

/// <summary>
/// Creates the buffer of each column, together with the writer that turns
/// the buffer's values into pages.
/// </summary>
internal interface IColumnBufferFactory
{
    /// <summary>
    /// Creates the buffer for <paramref name="column"/>. Its pages must go
    /// to <paramref name="pages"/>.
    /// </summary>
    ColumnBuffer Create(ColumnSchema column, SegmentedBuffer pages, BufferPool pool);
}

/// <summary>
/// Creates a buffer typed by the column's Parquet type, with the encoder
/// the encoder factory chooses for the column.
/// </summary>
internal sealed class ColumnBufferFactory : IColumnBufferFactory
{
    private readonly IParquetEncoderFactory _encoders;

    /// <summary>
    /// Creates a factory that takes each column's encoder from
    /// <paramref name="encoders"/>.
    /// </summary>
    public ColumnBufferFactory(IParquetEncoderFactory encoders)
    {
        ArgumentNullException.ThrowIfNull(encoders);
        _encoders = encoders;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">
    /// Columns of the column's type cannot be written.
    /// </exception>
    public ColumnBuffer Create(ColumnSchema column, SegmentedBuffer pages, BufferPool pool)
    {
        ArgumentNullException.ThrowIfNull(column);
        return column.Type switch
        {
            PhysicalType.Boolean => Create<bool>(column, pages, pool),
            PhysicalType.Int32 => Create<int>(column, pages, pool),
            PhysicalType.Int64 => Create<long>(column, pages, pool),
            PhysicalType.Float => Create<float>(column, pages, pool),
            PhysicalType.Double => Create<double>(column, pages, pool),
            _ => throw new NotSupportedException(
                $"Column {column.Describe()} has type {column.Type}, and columns of that type cannot be written."),
        };
    }

    private ColumnBuffer<TValue> Create<TValue>(ColumnSchema column, SegmentedBuffer pages, BufferPool pool)
        where TValue : unmanaged
    {
        var writer = new ColumnChunkWriter<TValue>(column, pages, _encoders.Create<TValue>(column));
        return new ColumnBuffer<TValue>(writer, pool);
    }
}
