using System.Buffers;
using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;
using Parquetry.Shredding;

namespace Parquetry.Tests.Support;

/// <summary>
/// An encoder that writes <see cref="Filler"/> bytes in place of values, so
/// that a test can tell its pages from those of a real encoder.
/// </summary>
/// <param name="encodingId">The number the encoder gives for its encoding.</param>
/// <param name="bytesPerValue">The number of bytes it writes for a value.</param>
/// <param name="countedBytesPerValue">
/// The number of bytes it says a value takes.
/// </param>
internal sealed class FakeEncoder<TValue>(int encodingId, int bytesPerValue, int countedBytesPerValue) : IParquetEncoder<TValue>
    where TValue : unmanaged
{
    /// <summary>The byte the encoder writes.</summary>
    public const byte Filler = 0xEE;

    /// <inheritdoc />
    public int EncodingId => encodingId;

    /// <inheritdoc />
    public int ByteCount(int valueCount) => valueCount * countedBytesPerValue;

    /// <inheritdoc />
    public void Write(ReadOnlySpan<TValue> values, IBufferWriter<byte> output)
    {
        var length = values.Length * bytesPerValue;
        output.GetSpan(length)[..length].Fill(Filler);
        output.Advance(length);
    }
}

/// <summary>
/// An encoder factory that gives every column a <see cref="FakeEncoder{TValue}"/>
/// and records the columns it was asked about. The first column it is asked
/// about gets the encoding number <see cref="FirstEncodingId"/>, and each
/// column after it gets the next number, so that a test can tell the columns
/// apart.
/// </summary>
internal sealed class FakeEncoderFactory(int bytesPerValue) : IParquetEncoderFactory
{
    /// <summary>
    /// The first number given. The Parquet format gives no encoding this
    /// number or the ones that follow it.
    /// </summary>
    public const int FirstEncodingId = 90;

    /// <summary>The columns an encoder was created for, in order.</summary>
    public List<ColumnSchema> Columns { get; } = [];

    /// <inheritdoc />
    public IParquetEncoder<TValue> Create<TValue>(ColumnSchema column)
        where TValue : unmanaged
    {
        Columns.Add(column);
        return new FakeEncoder<TValue>(FirstEncodingId + Columns.Count - 1, bytesPerValue, bytesPerValue);
    }
}

/// <summary>
/// A column buffer factory that calls a function, so that a test can make a
/// faulty one.
/// </summary>
internal sealed class FakeColumnBufferFactory(Func<ColumnSchema, SegmentedBuffer, BufferPool, ColumnBuffer?> create)
    : IColumnBufferFactory
{
    /// <inheritdoc />
    public ColumnBuffer Create(ColumnSchema column, SegmentedBuffer pages, BufferPool pool) => create(column, pages, pool)!;
}
