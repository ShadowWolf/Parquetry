using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;

namespace Parquetry.Format;

/// <summary>
/// The part of a column chunk writer that does not depend on the type of the
/// column's values.
/// </summary>
internal abstract class ColumnChunkWriter(ColumnSchema column)
{
    /// <summary>The column the pages belong to.</summary>
    public ColumnSchema Column { get; } = column ?? throw new ArgumentNullException(nameof(column));

    /// <summary>
    /// The number the format gives the encoding of the column's values.
    /// </summary>
    public abstract int EncodingId { get; }

    /// <summary>The number of values written.</summary>
    public long ValueCount { get; protected set; }

    /// <summary>The number of pages written.</summary>
    public int PageCount { get; protected set; }

    /// <summary>The size of the pages written, headers included.</summary>
    public long ByteCount { get; protected set; }
}

/// <summary>
/// Turns the values of one column into data pages. The encoder it is given
/// turns the values into bytes.
/// </summary>
internal sealed class ColumnChunkWriter<TValue> : ColumnChunkWriter
    where TValue : unmanaged
{
    private readonly SegmentedBuffer _pages;
    private readonly IParquetEncoder<TValue> _encoder;

    /// <summary>
    /// Creates a writer whose pages go to <paramref name="pages"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The column does not store values of <typeparamref name="TValue"/>.
    /// </exception>
    public ColumnChunkWriter(ColumnSchema column, SegmentedBuffer pages, IParquetEncoder<TValue> encoder)
        : base(column)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(encoder);
        if (PhysicalTypes.Of<TValue>() != column.Type)
        {
            throw new ArgumentException(
                $"Column {column.Describe()} stores {column.Type} values, not {typeof(TValue).Name} values.",
                nameof(column));
        }

        _pages = pages;
        _encoder = encoder;
    }

    /// <inheritdoc />
    public override int EncodingId => _encoder.EncodingId;

    /// <summary>
    /// Writes the values as one data page: the header, then the encoded
    /// values.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The encoder wrote a different number of bytes than it said it would.
    /// </exception>
    public void WritePage(ReadOnlySpan<TValue> values)
    {
        var start = _pages.Length;
        var bodySize = _encoder.ByteCount(values.Length);
        WriteHeader(values.Length, bodySize);

        var bodyStart = _pages.Length;
        _encoder.Write(values, _pages);
        if (_pages.Length - bodyStart != bodySize)
        {
            throw new InvalidOperationException(
                $"The encoder of column {Column.Describe()} wrote {_pages.Length - bodyStart} bytes for a page " +
                $"and said it would write {bodySize}.");
        }

        ValueCount += values.Length;
        PageCount++;
        ByteCount += _pages.Length - start;
    }

    private void WriteHeader(int valueCount, int bodySize)
    {
        var thrift = new ThriftCompactWriter(_pages);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, FormatValues.DataPage);

        // The size before and after compression. Nothing is compressed.
        thrift.WriteI32Field(2, bodySize);
        thrift.WriteI32Field(3, bodySize);

        // The header of a version 1 data page.
        thrift.BeginStructField(5);
        thrift.WriteI32Field(1, valueCount);
        thrift.WriteI32Field(2, _encoder.EncodingId);

        // The format requires an encoding for the two kinds of level. A
        // required column that is not in a list has no levels.
        thrift.WriteI32Field(3, EncodingIds.Rle);
        thrift.WriteI32Field(4, EncodingIds.Rle);
        thrift.EndStruct();
        thrift.EndStruct();
    }
}
