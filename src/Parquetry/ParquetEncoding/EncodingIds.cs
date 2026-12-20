namespace Parquetry.ParquetEncoding;

/// <summary>
/// Numbers the Parquet format assigns to the encodings this library writes.
/// </summary>
internal static class EncodingIds
{
    /// <summary>The PLAIN encoding.</summary>
    public const int Plain = 0;

    /// <summary>The RLE encoding, which levels use.</summary>
    public const int Rle = 3;
}
