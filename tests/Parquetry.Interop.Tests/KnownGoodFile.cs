using Parquetry.Interop.Tests.Readers;

namespace Parquetry.Interop.Tests;

/// <summary>
/// The contents of the known-good file. pyarrow writes the file in
/// <c>known_good_file</c> in Containers/python_readers.py, and the values
/// there must match the values here.
/// </summary>
public static class KnownGoodFile
{
    /// <summary>The name the Python container serves the file under.</summary>
    public const string Name = "known-good.parquet";

    /// <summary>The columns of the file.</summary>
    public static readonly ExpectedColumn[] Columns =
    [
        new("id", ColumnKind.Int64, Nullable: false),
        new("flag", ColumnKind.Bool, Nullable: true),
        new("count", ColumnKind.Int32, Nullable: true),
        new("ratio", ColumnKind.Float64, Nullable: true),
        new("ratio32", ColumnKind.Float32, Nullable: true),
        new("name", ColumnKind.String, Nullable: true),
    ];

    /// <summary>The rows of the file.</summary>
    public static readonly object?[][] Rows =
    [
        [1L, true, 10, 1.5, 0.1f, "alpha"],
        [2L, false, null, double.NaN, float.NaN, ""],
        [3L, null, int.MinValue, null, null, "Zoë 東京 \U0001f40e"],
        [9007199254740993L, true, int.MaxValue, -0.0, -0f, null],
        [long.MinValue, false, 0, double.PositiveInfinity, float.PositiveInfinity, "two\nlines"],
        [long.MaxValue, null, -1, double.NegativeInfinity, float.NegativeInfinity, "beta"],
    ];
}
