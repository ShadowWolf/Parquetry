using System.Buffers.Binary;
using Parquetry.Shredding;
using Xunit;

namespace Parquetry.Tests.Support;

/// <summary>
/// A data page as it is in a file.
/// </summary>
/// <param name="Offset">Where the page's header starts in the file.</param>
/// <param name="Header">The page header, keyed by Thrift field id.</param>
/// <param name="Body">The bytes after the header.</param>
internal sealed record ParsedPage(int Offset, Dictionary<short, object> Header, byte[] Body);

/// <summary>
/// A Parquet file taken apart by test code that does not use the library.
/// The field ids are those in parquet.thrift in the apache/parquet-format
/// repository.
/// </summary>
internal sealed class ParsedFile
{
    private ParsedFile(byte[] bytes, int footerStart, Dictionary<short, object> footer)
    {
        Bytes = bytes;
        FooterStart = footerStart;
        Footer = footer;
    }

    /// <summary>The whole file.</summary>
    public byte[] Bytes { get; }

    /// <summary>Where the footer starts in the file.</summary>
    public int FooterStart { get; }

    /// <summary>The footer, keyed by Thrift field id.</summary>
    public Dictionary<short, object> Footer { get; }

    /// <summary>The row groups listed in the footer.</summary>
    public List<object> RowGroups => (List<object>)Footer[4];

    /// <summary>
    /// Checks the bytes around the footer and reads it.
    /// </summary>
    public static ParsedFile Parse(byte[] bytes)
    {
        Assert.True(bytes.Length >= 12, "The file is too short to hold the magic bytes and a footer length.");
        Assert.Equal("PAR1"u8.ToArray(), bytes[..4]);
        Assert.Equal("PAR1"u8.ToArray(), bytes[^4..]);

        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 8));
        var footerStart = bytes.Length - 8 - footerLength;
        Assert.True(footerStart >= 4, "The footer length points to before the start of the file.");

        var position = footerStart;
        var footer = ThriftCompactReader.ReadStruct(bytes, ref position);
        Assert.Equal(bytes.Length - 8, position);
        return new ParsedFile(bytes, footerStart, footer);
    }

    /// <summary>
    /// Returns the column metadata of one column chunk.
    /// </summary>
    public Dictionary<short, object> ColumnMetadata(int rowGroup, int column)
    {
        var chunks = (List<object>)((Dictionary<short, object>)RowGroups[rowGroup])[1];
        return (Dictionary<short, object>)((Dictionary<short, object>)chunks[column])[3];
    }

    /// <summary>
    /// Reads the pages of one column chunk, from the offset and size the
    /// footer gives for it.
    /// </summary>
    public List<ParsedPage> Pages(int rowGroup, int column)
    {
        var metadata = ColumnMetadata(rowGroup, column);
        var position = checked((int)(long)metadata[9]);
        var end = position + checked((int)(long)metadata[7]);
        var pages = new List<ParsedPage>();
        while (position < end)
        {
            var offset = position;
            var header = ThriftCompactReader.ReadStruct(Bytes, ref position);
            var size = checked((int)(long)header[3]);
            pages.Add(new ParsedPage(offset, header, Bytes.AsSpan(position, size).ToArray()));
            position += size;
        }

        Assert.Equal(end, position);
        return pages;
    }

    /// <summary>
    /// Writes rows to a file in memory with the library and returns the
    /// file.
    /// </summary>
    public static async Task<byte[]> WriteAsync<T>(RowTypeInfo<T> rowType, IEnumerable<T> rows, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        await using (var writer = ParquetWriter.Create(stream, rowType))
        {
            foreach (var row in rows)
            {
                writer.Write(in row);
            }

            await writer.CompleteAsync(cancellationToken);
        }

        return stream.ToArray();
    }
}
