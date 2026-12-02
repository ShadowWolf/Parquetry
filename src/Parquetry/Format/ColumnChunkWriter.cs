using Parquetry.Encoding;
using Parquetry.Memory;
using Parquetry.Schema;

namespace Parquetry.Format;

/// <summary>
/// Turns the values of one column into data pages and records what the
/// footer needs to know about them.
/// </summary>
internal sealed class ColumnChunkWriter(ColumnSchema column, SegmentedBuffer pages)
{
    /// <summary>The column the pages belong to.</summary>
    public ColumnSchema Column { get; } = column;

    /// <summary>The number of values written.</summary>
    public long ValueCount { get; private set; }

    /// <summary>The number of pages written.</summary>
    public int PageCount { get; private set; }

    /// <summary>The size of the pages written, headers included.</summary>
    public long ByteCount { get; private set; }

    /// <summary>
    /// Writes the values as one data page: the header, then the values in
    /// PLAIN encoding.
    /// </summary>
    public void WritePage<TValue>(ReadOnlySpan<TValue> values)
        where TValue : unmanaged
    {
        var start = pages.Length;
        WriteHeader(values.Length, PlainEncoder.ByteCount<TValue>(values.Length));
        PlainEncoder.Write(values, pages);

        ValueCount += values.Length;
        PageCount++;
        ByteCount += pages.Length - start;
    }

    private void WriteHeader(int valueCount, int bodySize)
    {
        var thrift = new ThriftCompactWriter(pages);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, FormatValues.DataPage);

        // The size before and after compression. Nothing is compressed.
        thrift.WriteI32Field(2, bodySize);
        thrift.WriteI32Field(3, bodySize);

        // The header of a version 1 data page.
        thrift.BeginStructField(5);
        thrift.WriteI32Field(1, valueCount);
        thrift.WriteI32Field(2, FormatValues.PlainEncoding);

        // The format requires an encoding for the two kinds of level. A
        // required column that is not in a list has no levels.
        thrift.WriteI32Field(3, FormatValues.RleEncoding);
        thrift.WriteI32Field(4, FormatValues.RleEncoding);
        thrift.EndStruct();
        thrift.EndStruct();
    }
}
