using System.Buffers.Binary;
using Parquetry.Format;
using Parquetry.Schema;
using Parquetry.Shredding;
using Parquetry.Tests.Shared;
using Parquetry.Tests.Support;
using Xunit;

namespace Parquetry.Tests;

/// <summary>
/// Checks the bytes of the files the library writes: the footer field by
/// field, and the pages. The numbers in braces are Thrift field ids from
/// parquet.thrift in the apache/parquet-format repository.
/// </summary>
public class FlatFileStructureTests
{
    /// <summary>
    /// The ten rows that docs/research/pyarrow-parity/flat_file.py writes
    /// with pyarrow.
    /// </summary>
    private static readonly FlatRow[] TenRows =
    [
        .. Enumerable.Range(0, 10).Select(index => new FlatRow(
            Flag: index is 0 or 2 or 3 or 8 or 9,
            Count: index,
            Id: 100 + index,
            Ratio32: index,
            Ratio: index / 2.0)),
    ];

    /// <summary>
    /// The footer of a small file has every field pyarrow writes for the
    /// same rows with statistics off, apart from the differences listed on
    /// the pyarrow parity page.
    /// </summary>
    [Fact]
    public async Task Footer_of_a_small_file_has_the_expected_fields()
    {
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, TenRows, TestContext.Current.CancellationToken));

        // A page is a 17-byte header and the values, or 19 bytes when the
        // size of the values needs two bytes.
        string[] expectedChunks =
        [
            Chunk(type: 0, name: "flag", size: 17 + 2, offset: 4),
            Chunk(type: 1, name: "count", size: 17 + 40, offset: 23),
            Chunk(type: 2, name: "id", size: 19 + 80, offset: 80),
            Chunk(type: 4, name: "ratio32", size: 17 + 40, offset: 179),
            Chunk(type: 5, name: "ratio", size: 19 + 80, offset: 236),
        ];
        var expected =
            "{1: 2, " +
            "2: [{4: \"schema\", 5: 5}, " +
            "{1: 0, 3: 0, 4: \"flag\"}, {1: 1, 3: 0, 4: \"count\"}, {1: 2, 3: 0, 4: \"id\"}, " +
            "{1: 4, 3: 0, 4: \"ratio32\"}, {1: 5, 3: 0, 4: \"ratio\"}], " +
            "3: 10, " +
            "4: [{1: [" + string.Join(", ", expectedChunks) + "], 2: 331, 3: 10, 5: 4, 6: 331}], " +
            $"6: \"{CreatedBy.Value}\", " +
            "7: [{1: {}}, {1: {}}, {1: {}}, {1: {}}, {1: {}}]}";

        Assert.Equal(expected, ThriftCompactReader.Describe(file.Footer));
        Assert.Equal(4 + 331, file.FooterStart);

        static string Chunk(int type, string name, int size, int offset) =>
            $"{{2: 0, 3: {{1: {type}, 2: [3, 0], 3: [\"{name}\"], 4: 0, 5: 10, 6: {size}, 7: {size}, 9: {offset}, " +
            "13: [{1: 0, 2: 0, 3: 1}]}}";
    }

    /// <summary>
    /// Each page of a small file has the header fields of a version 1 data
    /// page and the PLAIN bytes pyarrow wrote for the same values.
    /// </summary>
    [Fact]
    public async Task Pages_of_a_small_file_have_the_expected_header_and_bytes()
    {
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, TenRows, TestContext.Current.CancellationToken));

        string[] expectedBodies =
        [
            "0D03",
            "00000000010000000200000003000000040000000500000006000000070000000800000009000000",
            "6400000000000000650000000000000066000000000000006700000000000000680000000000000069000000000000006A000000000000006B000000000000006C000000000000006D00000000000000",
            "000000000000803F0000004000004040000080400000A0400000C0400000E0400000004100001041",
            "0000000000000000000000000000E03F000000000000F03F000000000000F83F0000000000000040000000000000044000000000000008400000000000000C4000000000000010400000000000001240",
        ];
        for (var column = 0; column < expectedBodies.Length; column++)
        {
            var page = Assert.Single(file.Pages(rowGroup: 0, column));
            var size = expectedBodies[column].Length / 2;

            // {1} page type 0 is a data page. {2} and {3} are the size
            // before and after compression. {5} is the data page header:
            // {1} the number of values, {2} encoding 0 is PLAIN, {3} and
            // {4} encoding 3 is RLE, for the levels.
            Assert.Equal(
                $"{{1: 0, 2: {size}, 3: {size}, 5: {{1: 10, 2: 0, 3: 3, 4: 3}}}}",
                ThriftCompactReader.Describe(page.Header));
            Assert.Equal(expectedBodies[column], Convert.ToHexString(page.Body));
        }
    }

    /// <summary>
    /// A column starts a new page every 20,000 rows, as pyarrow does, and
    /// the footer's counts, sizes, and offsets agree with the pages.
    /// </summary>
    [Fact]
    public async Task Large_file_is_split_into_pages_of_20000_rows()
    {
        var rows = Enumerable.Range(0, 50_000).Select(RowAt).ToArray();
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken));

        var rowGroup = (Dictionary<short, object>)Assert.Single(file.RowGroups);
        Assert.Equal(50_000L, file.Footer[3]);
        Assert.Equal(50_000L, rowGroup[3]);

        long nextOffset = 4;
        for (var column = 0; column < 5; column++)
        {
            var metadata = file.ColumnMetadata(rowGroup: 0, column);
            var pages = file.Pages(rowGroup: 0, column);

            Assert.Equal(nextOffset, metadata[9]);
            Assert.Equal([20_000L, 20_000L, 10_000L], pages.Select(page => ((Dictionary<short, object>)page.Header[5])[1]));
            Assert.Equal(50_000L, metadata[5]);
            Assert.Equal("[{1: 0, 2: 0, 3: 3}]", ThriftCompactReader.Describe(metadata[13]));
            Assert.All(pages, page => Assert.Equal((long)page.Body.Length, page.Header[2]));

            var size = (long)metadata[7];
            Assert.Equal(size, metadata[6]);
            Assert.Equal(size, pages[^1].Offset + HeaderSize(file, pages[^1]) + pages[^1].Body.Length - pages[0].Offset);
            nextOffset += size;
        }

        // The row group starts at the first page, and its size is the sum
        // of its columns' sizes.
        Assert.Equal(4L, rowGroup[5]);
        Assert.Equal(nextOffset - 4, rowGroup[2]);
        Assert.Equal(nextOffset - 4, rowGroup[6]);
        Assert.Equal(nextOffset, file.FooterStart);

        Assert.Equal(rows, ReadRows(file));
    }

    /// <summary>
    /// Every row is in the file, and each page but the last holds 20,000
    /// rows, for row counts just below, at, and just above the sizes at
    /// which a column buffer grows and a page ends.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(512)]
    [InlineData(513)]
    [InlineData(16_385)]
    [InlineData(19_999)]
    [InlineData(20_000)]
    [InlineData(20_001)]
    [InlineData(40_000)]
    [InlineData(40_001)]
    public async Task Rows_are_whole_around_the_buffer_and_page_sizes(int rowCount)
    {
        var rows = Enumerable.Range(0, rowCount).Select(RowAt).ToArray();
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken));

        var expectedPages = Enumerable.Repeat(20_000L, rowCount / 20_000).ToList();
        if (rowCount % 20_000 != 0)
        {
            expectedPages.Add(rowCount % 20_000);
        }

        for (var column = 0; column < 5; column++)
        {
            Assert.Equal(expectedPages, file.Pages(rowGroup: 0, column).Select(page => (long)((Dictionary<short, object>)page.Header[5])[1]));
        }

        Assert.Equal(rows, ReadRows(file));
    }

    /// <summary>
    /// A file with 15 or more columns, where Thrift writes the length of a
    /// list in a longer form, has every column in the schema, the row
    /// group, and the column orders, and every value.
    /// </summary>
    [Theory]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(200)]
    public async Task File_with_many_columns_lists_every_column(int columnCount)
    {
        long[] rows = [0, 1_000, -5];
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(WideRowShredder.TypeInfo(columnCount), rows, TestContext.Current.CancellationToken));

        var schema = (List<object>)file.Footer[2];
        Assert.Equal($"{{4: \"schema\", 5: {columnCount}}}", ThriftCompactReader.Describe(schema[0]));
        Assert.Equal(
            Enumerable.Range(0, columnCount).Select(column => $"{{1: 2, 3: 0, 4: \"c{column}\"}}"),
            schema.Skip(1).Select(ThriftCompactReader.Describe));
        Assert.Equal(columnCount, ((List<object>)file.Footer[7]).Count);

        var rowGroup = (Dictionary<short, object>)Assert.Single(file.RowGroups);
        Assert.Equal(columnCount, ((List<object>)rowGroup[1]).Count);
        for (var column = 0; column < columnCount; column++)
        {
            Assert.Equal($"[\"c{column}\"]", ThriftCompactReader.Describe(file.ColumnMetadata(0, column)[3]));
            Assert.Equal(rows.Select(row => row + column), Values(file, column, 8, BinaryPrimitives.ReadInt64LittleEndian));
        }
    }

    /// <summary>
    /// A file whose schema allows two columns with the same name has both
    /// columns under that name, each with its own values. The rows are the
    /// ones flat_file.py writes with pyarrow for this case.
    /// </summary>
    [Fact]
    public async Task File_with_two_columns_of_the_same_name_has_both()
    {
        long[] rows = [1, 50];
        var rowType = WideRowShredder.TypeInfo(["same", "same"], allowDuplicateNames: true);
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(rowType, rows, TestContext.Current.CancellationToken));

        var schema = (List<object>)file.Footer[2];
        Assert.Equal(
            ["{4: \"schema\", 5: 2}", "{1: 2, 3: 0, 4: \"same\"}", "{1: 2, 3: 0, 4: \"same\"}"],
            schema.Select(ThriftCompactReader.Describe));
        for (var column = 0; column < 2; column++)
        {
            Assert.Equal("[\"same\"]", ThriftCompactReader.Describe(file.ColumnMetadata(0, column)[3]));
            Assert.Equal(rows.Select(row => row + column), Values(file, column, 8, BinaryPrimitives.ReadInt64LittleEndian));
        }
    }

    /// <summary>
    /// Columns with the same name keep their own types and values when
    /// their types differ and another column is between them.
    /// </summary>
    [Fact]
    public async Task File_with_same_named_columns_of_different_types_keeps_each_type()
    {
        long[] rows = [1, 50];
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(SameNameShredder.TypeInfo, rows, TestContext.Current.CancellationToken));

        var schema = (List<object>)file.Footer[2];
        Assert.Equal(
            [
                "{4: \"schema\", 5: 4}",
                "{1: 1, 3: 0, 4: \"same\"}",
                "{1: 2, 3: 0, 4: \"other\"}",
                "{1: 2, 3: 0, 4: \"same\"}",
                "{1: 5, 3: 0, 4: \"same\"}",
            ],
            schema.Select(ThriftCompactReader.Describe));

        long[] types = [1, 2, 2, 5];
        string[] paths = ["[\"same\"]", "[\"other\"]", "[\"same\"]", "[\"same\"]"];
        for (var column = 0; column < 4; column++)
        {
            Assert.Equal(types[column], file.ColumnMetadata(0, column)[1]);
            Assert.Equal(paths[column], ThriftCompactReader.Describe(file.ColumnMetadata(0, column)[3]));
        }

        Assert.Equal([1, 50], Values(file, 0, 4, BinaryPrimitives.ReadInt32LittleEndian));
        Assert.Equal([2L, 51L], Values(file, 1, 8, BinaryPrimitives.ReadInt64LittleEndian));
        Assert.Equal([3L, 52L], Values(file, 2, 8, BinaryPrimitives.ReadInt64LittleEndian));
        Assert.Equal([1.5, 50.5], Values(file, 3, 8, BinaryPrimitives.ReadDoubleLittleEndian));
    }

    /// <summary>
    /// A file with no rows has a footer with the schema and no row groups,
    /// which is what pyarrow's writer gives when it is closed with nothing
    /// written.
    /// </summary>
    [Fact]
    public async Task File_with_no_rows_has_no_row_groups()
    {
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, [], TestContext.Current.CancellationToken));

        Assert.Equal(4, file.FooterStart);
        Assert.Equal(
            "{1: 2, " +
            "2: [{4: \"schema\", 5: 5}, " +
            "{1: 0, 3: 0, 4: \"flag\"}, {1: 1, 3: 0, 4: \"count\"}, {1: 2, 3: 0, 4: \"id\"}, " +
            "{1: 4, 3: 0, 4: \"ratio32\"}, {1: 5, 3: 0, 4: \"ratio\"}], " +
            "3: 0, " +
            "4: [], " +
            $"6: \"{CreatedBy.Value}\", " +
            "7: [{1: {}}, {1: {}}, {1: {}}, {1: {}}, {1: {}}]}",
            ThriftCompactReader.Describe(file.Footer));
    }

    /// <summary>
    /// The values that are easiest to get wrong are stored bit for bit:
    /// the smallest and largest numbers, NaN, the infinities, and negative
    /// zero.
    /// </summary>
    [Fact]
    public async Task Edge_values_are_stored_bit_for_bit()
    {
        FlatRow[] rows =
        [
            new(true, int.MinValue, long.MinValue, float.NaN, double.NaN),
            new(false, int.MaxValue, long.MaxValue, -0f, -0d),
            new(true, -1, -1, float.NegativeInfinity, double.NegativeInfinity),
            new(false, 0, 9007199254740993, float.PositiveInfinity, double.PositiveInfinity),
            new(true, 1, 1, float.Epsilon, double.Epsilon),
            new(false, 2, 2, float.MaxValue, double.MaxValue),
            new(true, 3, 3, float.MinValue, double.MinValue),
        ];
        var file = ParsedFile.Parse(await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken));

        var read = ReadRows(file);

        Assert.Equal(rows.Length, read.Length);
        for (var row = 0; row < rows.Length; row++)
        {
            Assert.Equal(rows[row].Flag, read[row].Flag);
            Assert.Equal(rows[row].Count, read[row].Count);
            Assert.Equal(rows[row].Id, read[row].Id);
            Assert.Equal(BitConverter.SingleToInt32Bits(rows[row].Ratio32), BitConverter.SingleToInt32Bits(read[row].Ratio32));
            Assert.Equal(BitConverter.DoubleToInt64Bits(rows[row].Ratio), BitConverter.DoubleToInt64Bits(read[row].Ratio));
        }
    }

    /// <summary>
    /// The same rows give the same bytes every time.
    /// </summary>
    [Fact]
    public async Task Same_rows_give_the_same_file()
    {
        var rows = Enumerable.Range(0, 25_000).Select(RowAt).ToArray();

        var first = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);
        var second = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);

        Assert.Equal(first, second);
    }

    private static FlatRow RowAt(int index) => new(
        Flag: index % 3 == 0,
        Count: index - 25_000,
        Id: index * 1_000_000_007L,
        Ratio32: index / 8f,
        Ratio: index / 3.0);

    private static int HeaderSize(ParsedFile file, ParsedPage page)
    {
        var position = page.Offset;
        ThriftCompactReader.ReadStruct(file.Bytes, ref position);
        return position - page.Offset;
    }

    /// <summary>
    /// Decodes the PLAIN values of every page of the five columns back into
    /// rows.
    /// </summary>
    private static FlatRow[] ReadRows(ParsedFile file)
    {
        var flags = new List<bool>();
        foreach (var page in file.Pages(0, 0))
        {
            var count = checked((int)(long)((Dictionary<short, object>)page.Header[5])[1]);
            for (var index = 0; index < count; index++)
            {
                flags.Add((page.Body[index / 8] >> (index % 8) & 1) == 1);
            }
        }

        var counts = Values(file, 1, 4, BinaryPrimitives.ReadInt32LittleEndian);
        var ids = Values(file, 2, 8, BinaryPrimitives.ReadInt64LittleEndian);
        var ratios32 = Values(file, 3, 4, BinaryPrimitives.ReadSingleLittleEndian);
        var ratios = Values(file, 4, 8, BinaryPrimitives.ReadDoubleLittleEndian);

        return [.. flags.Select((flag, index) => new FlatRow(flag, counts[index], ids[index], ratios32[index], ratios[index]))];
    }

    private delegate TValue ReadValue<TValue>(ReadOnlySpan<byte> source);

    private static List<TValue> Values<TValue>(ParsedFile file, int column, int size, ReadValue<TValue> read)
    {
        var values = new List<TValue>();
        foreach (var page in file.Pages(0, column))
        {
            Assert.Equal(0, page.Body.Length % size);
            for (var offset = 0; offset < page.Body.Length; offset += size)
            {
                values.Add(read(page.Body.AsSpan(offset, size)));
            }
        }

        return values;
    }

    /// <summary>
    /// A shredder for three columns named "same" that store 32-bit integers,
    /// 64-bit integers, and doubles, with a column named "other" after the
    /// first. A row is one number. The columns receive that number, the
    /// number plus 1, plus 2, and plus one half.
    /// </summary>
    private sealed class SameNameShredder : RowShredder<long>
    {
        /// <summary>The schema of the four columns and its shredder.</summary>
        public static readonly RowTypeInfo<long> TypeInfo = new(
            new ParquetSchema(
                [
                    new ColumnSchema("same", PhysicalType.Int32),
                    new ColumnSchema("other", PhysicalType.Int64),
                    new ColumnSchema("same", PhysicalType.Int64),
                    new ColumnSchema("same", PhysicalType.Double),
                ],
                allowDuplicateNames: true),
            buffers => new SameNameShredder(buffers));

        private readonly ColumnBuffer<int> _first;
        private readonly ColumnBuffer<long> _other;
        private readonly ColumnBuffer<long> _second;
        private readonly ColumnBuffer<double> _third;

        private SameNameShredder(ColumnBuffers buffers)
        {
            _first = buffers.Get<int>(0);
            _other = buffers.Get<long>(1);
            _second = buffers.Get<long>(2);
            _third = buffers.Get<double>(3);
        }

        /// <inheritdoc />
        public override void Shred(in long row)
        {
            _first.Append((int)row);
            _other.Append(row + 1);
            _second.Append(row + 2);
            _third.Append(row + 0.5);
        }
    }
}
