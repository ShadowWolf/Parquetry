using System.Buffers;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;

namespace Parquetry.Format;

/// <summary>
/// What the footer records about one column chunk.
/// </summary>
/// <param name="Offset">Where the chunk's first page starts in the file.</param>
/// <param name="ValueCount">The number of values in the chunk.</param>
/// <param name="ByteCount">The size of the chunk's pages, headers included.</param>
/// <param name="PageCount">The number of data pages in the chunk.</param>
/// <param name="EncodingId">
/// The number the format gives the encoding of the chunk's values.
/// </param>
internal readonly record struct ColumnChunkMetadata(long Offset, long ValueCount, long ByteCount, int PageCount, int EncodingId);

/// <summary>
/// What the footer records about one row group.
/// </summary>
/// <param name="RowCount">The number of rows in the row group.</param>
/// <param name="Columns">The column chunks, in the order of the schema.</param>
internal sealed record RowGroupMetadata(long RowCount, ColumnChunkMetadata[] Columns);

/// <summary>
/// Writes the footer, which the format calls FileMetaData. The field numbers
/// are those in parquet.thrift in the apache/parquet-format repository.
/// </summary>
internal static class FileFooter
{
    /// <summary>The value of the footer's version field.</summary>
    private const int FormatVersion = 2;

    /// <summary>Appends the footer to <paramref name="output"/>.</summary>
    public static void Write(
        IBufferWriter<byte> output,
        ParquetSchema schema,
        long rowCount,
        ReadOnlySpan<RowGroupMetadata> rowGroups,
        string createdBy)
    {
        var columns = schema.Columns;
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, FormatVersion);

        // The schema: a root element, then one element for each column.
        thrift.BeginListField(2, ThriftType.Struct, columns.Count + 1);
        thrift.BeginStruct();
        thrift.WriteBinaryField(4, "schema"u8);
        thrift.WriteI32Field(5, columns.Count);
        thrift.EndStruct();
        foreach (var column in columns)
        {
            thrift.BeginStruct();
            thrift.WriteI32Field(1, (int)column.Type);
            thrift.WriteI32Field(3, FormatValues.Required);
            thrift.WriteBinaryField(4, column.NameUtf8);
            thrift.EndStruct();
        }

        thrift.WriteI64Field(3, rowCount);

        thrift.BeginListField(4, ThriftType.Struct, rowGroups.Length);
        foreach (var rowGroup in rowGroups)
        {
            WriteRowGroup(ref thrift, columns, rowGroup);
        }

        thrift.WriteStringField(6, createdBy);

        // The ordering that minimum and maximum statistics use, for each
        // column. Each entry chooses the ordering the format defines for
        // the column's type.
        thrift.BeginListField(7, ThriftType.Struct, columns.Count);
        for (var column = 0; column < columns.Count; column++)
        {
            thrift.BeginStruct();
            thrift.BeginStructField(1);
            thrift.EndStruct();
            thrift.EndStruct();
        }

        thrift.EndStruct();
    }

    private static void WriteRowGroup(ref ThriftCompactWriter thrift, IReadOnlyList<ColumnSchema> columns, RowGroupMetadata rowGroup)
    {
        long byteCount = 0;
        thrift.BeginStruct();
        thrift.BeginListField(1, ThriftType.Struct, columns.Count);
        for (var index = 0; index < columns.Count; index++)
        {
            var chunk = rowGroup.Columns[index];
            byteCount += chunk.ByteCount;
            WriteColumnChunk(ref thrift, columns[index], chunk);
        }

        // The size before compression, the row count, where the row group
        // starts, and the size after compression.
        thrift.WriteI64Field(2, byteCount);
        thrift.WriteI64Field(3, rowGroup.RowCount);
        thrift.WriteI64Field(5, rowGroup.Columns[0].Offset);
        thrift.WriteI64Field(6, byteCount);
        thrift.EndStruct();
    }

    private static void WriteColumnChunk(ref ThriftCompactWriter thrift, ColumnSchema column, ColumnChunkMetadata chunk)
    {
        thrift.BeginStruct();

        // A required field that the format no longer uses.
        thrift.WriteI64Field(2, 0);

        thrift.BeginStructField(3);
        thrift.WriteI32Field(1, (int)column.Type);

        // Every encoding used in the chunk.
        thrift.BeginListField(2, ThriftType.I32, 2);
        thrift.WriteI32(EncodingIds.Rle);
        thrift.WriteI32(chunk.EncodingId);

        // The path to the column from the root of the schema.
        thrift.BeginListField(3, ThriftType.Binary, 1);
        thrift.WriteBinary(column.NameUtf8);

        thrift.WriteI32Field(4, FormatValues.Uncompressed);
        thrift.WriteI64Field(5, chunk.ValueCount);

        // The size before and after compression.
        thrift.WriteI64Field(6, chunk.ByteCount);
        thrift.WriteI64Field(7, chunk.ByteCount);
        thrift.WriteI64Field(9, chunk.Offset);

        // The number of pages for each page type and encoding.
        thrift.BeginListField(13, ThriftType.Struct, 1);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, FormatValues.DataPage);
        thrift.WriteI32Field(2, chunk.EncodingId);
        thrift.WriteI32Field(3, chunk.PageCount);
        thrift.EndStruct();

        thrift.EndStruct();
        thrift.EndStruct();
    }
}
