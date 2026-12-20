namespace Parquetry.Format;

/// <summary>
/// Numbers the Parquet format assigns to the choices this library writes.
/// </summary>
internal static class FormatValues
{
    /// <summary>The page type of a version 1 data page.</summary>
    public const int DataPage = 0;

    /// <summary>The codec of a column that is not compressed.</summary>
    public const int Uncompressed = 0;

    /// <summary>The repetition of a column that cannot hold a null.</summary>
    public const int Required = 0;
}
