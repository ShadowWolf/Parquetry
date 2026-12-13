using System.Buffers;

namespace Parquetry.ParquetEncoding;

/// <summary>
/// Turns the values of a page into bytes, in one of the encodings the
/// Parquet format defines.
/// </summary>
internal interface IParquetEncoder<TValue>
    where TValue : unmanaged
{
    /// <summary>
    /// The number the format gives the encoding. It is written in page
    /// headers and in the footer.
    /// </summary>
    int EncodingId { get; }

    /// <summary>
    /// Returns the number of bytes <paramref name="valueCount"/> values
    /// take.
    /// </summary>
    int ByteCount(int valueCount);

    /// <summary>Appends the values to <paramref name="output"/>.</summary>
    void Write(ReadOnlySpan<TValue> values, IBufferWriter<byte> output);
}
