using System.Globalization;
using Xunit;

namespace Parquetry.Interop.Tests.Readers;

/// <summary>
/// Comparisons between what was written to a file and what a reader saw.
/// </summary>
public static class ReaderAssert
{
    /// <summary>
    /// Checks that a reader returned a table with the expected columns and
    /// rows.
    /// </summary>
    /// <remarks>
    /// Rows are compared in order. "Row order" in
    /// docs/architecture/testing.md says when a reader keeps the file's
    /// order. Whether a column can hold nulls is compared only for a reader
    /// that reports it.
    /// </remarks>
    /// <param name="expectedColumns">The columns the file declares.</param>
    /// <param name="expectedRows">The rows, with values of the .NET types described on <see cref="ReaderTable"/>.</param>
    /// <param name="result">What the reader returned.</param>
    public static void TableEquals(
        IReadOnlyList<ExpectedColumn> expectedColumns,
        IReadOnlyList<IReadOnlyList<object?>> expectedRows,
        ReadResult result)
    {
        if (result.Table is not { } table)
        {
            Assert.Fail($"The reader could not read the file: {result.Error}");
            return;
        }

        Assert.Equal(
            expectedColumns.Select(column => $"{column.Name}: {column.Kind}"),
            table.Columns.Select(column => $"{column.Name}: {column.Kind}"));

        for (var column = 0; column < expectedColumns.Count; column++)
        {
            if (table.Columns[column].Nullable is { } nullable && nullable != expectedColumns[column].Nullable)
            {
                Assert.Fail(
                    $"Column '{expectedColumns[column].Name}': expected nullable to be {expectedColumns[column].Nullable}, " +
                    $"and the reader reported {nullable}.");
            }
        }

        Assert.Equal(expectedRows.Count, table.Rows.Count);
        for (var row = 0; row < expectedRows.Count; row++)
        {
            for (var column = 0; column < expectedColumns.Count; column++)
            {
                var expected = expectedRows[row][column];
                var actual = table.Rows[row][column];
                if (!ValueEquals(expected, actual))
                {
                    Assert.Fail(
                        $"Row {row}, column '{expectedColumns[column].Name}': expected {Describe(expected)}, " +
                        $"and the reader returned {Describe(actual)}.");
                }
            }
        }
    }

    /// <summary>
    /// Compares two values. NaN equals NaN, and positive zero does not
    /// equal negative zero.
    /// </summary>
    private static bool ValueEquals(object? expected, object? actual)
    {
        if (expected is double left && actual is double right)
        {
            return (double.IsNaN(left) && double.IsNaN(right))
                || BitConverter.DoubleToInt64Bits(left) == BitConverter.DoubleToInt64Bits(right);
        }

        if (expected is float narrowLeft && actual is float narrowRight)
        {
            return (float.IsNaN(narrowLeft) && float.IsNaN(narrowRight))
                || BitConverter.SingleToInt32Bits(narrowLeft) == BitConverter.SingleToInt32Bits(narrowRight);
        }

        return Equals(expected, actual);
    }

    private static string Describe(object? value) => value switch
    {
        null => "null",
        string text => $"\"{text}\"",
        // The default text for negative zero is "-0", which is easy to misread.
        double number when number == 0 => double.IsNegative(number) ? "-0.0 (Double)" : "0.0 (Double)",
        float number when number == 0 => float.IsNegative(number) ? "-0.0 (Single)" : "0.0 (Single)",
        IFormattable number => $"{number.ToString(null, CultureInfo.InvariantCulture)} ({value.GetType().Name})",
        _ => $"{value} ({value.GetType().Name})",
    };
}
