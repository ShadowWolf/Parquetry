using Parquetry.Interop.Tests.Readers;
using Parquetry.Tests.Shared;
using Xunit;

namespace Parquetry.Interop.Tests;

/// <summary>
/// Sends files the library wrote to each reader and compares what the
/// reader returns with the rows that were written.
/// </summary>
public class FlatFileTests(ReaderContainers readers)
{
    private static readonly ExpectedColumn[] Columns =
    [
        new("flag", ColumnKind.Bool, Nullable: false),
        new("count", ColumnKind.Int32, Nullable: false),
        new("id", ColumnKind.Int64, Nullable: false),
        new("ratio32", ColumnKind.Float32, Nullable: false),
        new("ratio", ColumnKind.Float64, Nullable: false),
    ];

    /// <summary>
    /// Every reader returns the values that are easiest to get wrong: the
    /// smallest and largest numbers, NaN, the infinities, and negative
    /// zero.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReaderNames.All), MemberType = typeof(ReaderNames))]
    public async Task Reader_returns_the_edge_values(string reader)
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
            new(false, 4, 4, 0.1f, 0.1),
        ];

        await AssertReaderReturns(reader, rows);
    }

    /// <summary>
    /// Every reader returns every row, in order, of a file in which each
    /// column has three pages.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReaderNames.All), MemberType = typeof(ReaderNames))]
    public async Task Reader_returns_every_row_of_a_file_with_several_pages(string reader)
    {
        var rows = Enumerable.Range(0, 50_000)
            .Select(index => new FlatRow(
                Flag: index % 3 == 0,
                Count: index - 25_000,
                Id: index * 1_000_000_007L,
                Ratio32: index / 8f,
                Ratio: index / 3.0))
            .ToArray();

        await AssertReaderReturns(reader, rows);
    }

    /// <summary>
    /// Every reader returns the columns and no rows for a file with no
    /// rows.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReaderNames.All), MemberType = typeof(ReaderNames))]
    public async Task Reader_returns_no_rows_for_a_file_with_no_rows(string reader)
    {
        await AssertReaderReturns(reader, []);
    }

    /// <summary>
    /// Every reader returns every column of a file with 40 columns.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReaderNames.All), MemberType = typeof(ReaderNames))]
    public async Task Reader_returns_every_column_of_a_file_with_many_columns(string reader)
    {
        const int ColumnCount = 40;
        long[] rows = [0, 1_000, -5, long.MaxValue - ColumnCount];
        var cancellationToken = TestContext.Current.CancellationToken;
        using var stream = new MemoryStream();
        await using (var writer = ParquetWriter.Create(stream, WideRowShredder.TypeInfo(ColumnCount)))
        {
            foreach (var row in rows)
            {
                writer.Write(in row);
            }

            await writer.CompleteAsync(cancellationToken);
        }

        var result = await readers.ReadAsync(reader, stream.ToArray(), cancellationToken);

        var expectedColumns = Enumerable.Range(0, ColumnCount)
            .Select(column => new ExpectedColumn($"c{column}", ColumnKind.Int64, Nullable: false))
            .ToArray();
        var expectedRows = rows
            .Select(row => (IReadOnlyList<object?>)[.. Enumerable.Range(0, ColumnCount).Select(column => (object?)(row + column))])
            .ToArray();
        ReaderAssert.TableEquals(expectedColumns, expectedRows, result);
    }

    private async Task AssertReaderReturns(string reader, FlatRow[] rows)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var stream = new MemoryStream();
        await using (var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo))
        {
            foreach (var row in rows)
            {
                writer.Write(in row);
            }

            await writer.CompleteAsync(cancellationToken);
        }

        var result = await readers.ReadAsync(reader, stream.ToArray(), cancellationToken);

        var expectedRows = rows
            .Select(row => (IReadOnlyList<object?>)[row.Flag, row.Count, row.Id, row.Ratio32, row.Ratio])
            .ToArray();
        ReaderAssert.TableEquals(Columns, expectedRows, result);
    }
}
