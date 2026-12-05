using System.Buffers;
using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Xunit;

namespace Parquetry.Tests.ParquetEncoding;

/// <summary>
/// Checks the PLAIN encoding. In the tests whose names end in
/// "match_pyarrow", the expected bytes are the pages pyarrow wrote for the
/// same values, saved in docs/research/pyarrow-parity/flat_file_output.txt.
/// </summary>
public class PlainEncoderTests
{
    /// <summary>The encoder gives the number the format has for PLAIN.</summary>
    [Fact]
    public void Encoding_number_is_the_one_for_plain()
    {
        Assert.Equal(0, new PlainEncoder<int>().EncodingId);
        Assert.Equal(0, new PlainEncoder<bool>().EncodingId);
    }

    /// <summary>Booleans take one bit each, the first in the lowest bit.</summary>
    [Fact]
    public void Booleans_match_pyarrow()
    {
        bool[] values = [true, false, true, true, false, false, false, false, true, true];

        Assert.Equal("0D03", Encode<bool>(values));
        Assert.Equal(2, new PlainEncoder<bool>().ByteCount(values.Length));
    }

    /// <summary>32-bit integers take four bytes each, lowest byte first.</summary>
    [Fact]
    public void Int32_values_match_pyarrow()
    {
        int[] values = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

        Assert.Equal(
            "00000000010000000200000003000000040000000500000006000000070000000800000009000000",
            Encode<int>(values));
        Assert.Equal(40, new PlainEncoder<int>().ByteCount(values.Length));
    }

    /// <summary>64-bit integers take eight bytes each, lowest byte first.</summary>
    [Fact]
    public void Int64_values_match_pyarrow()
    {
        long[] values = [100, 101, 102, 103, 104, 105, 106, 107, 108, 109];

        Assert.Equal(
            "6400000000000000650000000000000066000000000000006700000000000000680000000000000069000000000000006A000000000000006B000000000000006C000000000000006D00000000000000",
            Encode<long>(values));
        Assert.Equal(80, new PlainEncoder<long>().ByteCount(values.Length));
    }

    /// <summary>32-bit floating-point numbers take four bytes each.</summary>
    [Fact]
    public void Float_values_match_pyarrow()
    {
        float[] values = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

        Assert.Equal(
            "000000000000803F0000004000004040000080400000A0400000C0400000E0400000004100001041",
            Encode<float>(values));
        Assert.Equal(40, new PlainEncoder<float>().ByteCount(values.Length));
    }

    /// <summary>64-bit floating-point numbers take eight bytes each.</summary>
    [Fact]
    public void Double_values_match_pyarrow()
    {
        double[] values = [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5];

        Assert.Equal(
            "0000000000000000000000000000E03F000000000000F03F000000000000F83F0000000000000040000000000000044000000000000008400000000000000C4000000000000010400000000000001240",
            Encode<double>(values));
        Assert.Equal(80, new PlainEncoder<double>().ByteCount(values.Length));
    }

    /// <summary>
    /// A last byte that is not full has zeros in its unused bits, and a
    /// count that is a multiple of eight adds no extra byte.
    /// </summary>
    [Theory]
    [InlineData(1, "01")]
    [InlineData(7, "7F")]
    [InlineData(8, "FF")]
    [InlineData(9, "FF01")]
    [InlineData(16, "FFFF")]
    public void Booleans_fill_whole_bytes(int count, string expected)
    {
        var values = Enumerable.Repeat(true, count).ToArray();

        Assert.Equal(expected, Encode<bool>(values));
        Assert.Equal(expected.Length / 2, new PlainEncoder<bool>().ByteCount(count));
    }

    /// <summary>
    /// A bool that holds a byte other than 1 for true is still written as
    /// one bit.
    /// </summary>
    [Fact]
    public void Boolean_with_an_unusual_byte_is_one_bit()
    {
        byte[] raw = [2, 0, 255];
        var values = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, bool>(raw);

        var output = new ArrayBufferWriter<byte>();
        new PlainEncoder<bool>().Write(values, output);

        Assert.Equal("05", Convert.ToHexString(output.WrittenSpan));
    }

    /// <summary>
    /// The path used on a big-endian processor gives the same bytes as the
    /// path used on a little-endian one.
    /// </summary>
    [Fact]
    public void Writing_numbers_one_by_one_gives_the_same_bytes()
    {
        int[] ints = [0, 1, -1, int.MinValue, int.MaxValue, 0x01020304];
        long[] longs = [0, 1, -1, long.MinValue, long.MaxValue, 0x0102030405060708];
        float[] floats = [0f, -0f, 1.5f, float.NaN, float.NegativeInfinity, float.Epsilon];
        double[] doubles = [0d, -0d, 1.5, double.NaN, double.NegativeInfinity, double.Epsilon];

        Assert.Equal(Encode<int>(ints), EncodeOneByOne<int>(ints));
        Assert.Equal(Encode<long>(longs), EncodeOneByOne<long>(longs));
        Assert.Equal(Encode<float>(floats), EncodeOneByOne<float>(floats));
        Assert.Equal(Encode<double>(doubles), EncodeOneByOne<double>(doubles));
        Assert.Equal("04030201", EncodeOneByOne<int>([0x01020304]));
        Assert.Equal("0807060504030201", EncodeOneByOne<long>([0x0102030405060708]));

        // One value of each type shows that it is written at its own size.
        Assert.Equal("0000C03F", EncodeOneByOne<float>([1.5f]));
        Assert.Equal("000000000000F83F", EncodeOneByOne<double>([1.5]));
    }

    /// <summary>
    /// The path used on a big-endian processor fills each piece of memory
    /// the output hands out with whole values, and asks for a piece once.
    /// </summary>
    [Fact]
    public void Writing_numbers_one_by_one_fills_each_piece_of_the_output()
    {
        var ints = Enumerable.Range(0, 100).Select(index => index * 1_000_003).ToArray();
        var doubles = Enumerable.Range(0, 100).Select(index => index / 7d).ToArray();

        // A piece of 30 bytes holds 7 int values or 3 double values, with
        // bytes left over.
        var intOutput = new PieceWriter(pieceSize: 30);
        PlainEncoder<int>.WriteNumbersOneByOne(ints, intOutput);
        var doubleOutput = new PieceWriter(pieceSize: 30);
        PlainEncoder<double>.WriteNumbersOneByOne(doubles, doubleOutput);

        Assert.Equal(Encode<int>(ints), Convert.ToHexString(intOutput.Written));
        Assert.Equal(15, intOutput.PieceCount);
        Assert.Equal(Encode<double>(doubles), Convert.ToHexString(doubleOutput.Written));
        Assert.Equal(34, doubleOutput.PieceCount);
    }

    /// <summary>
    /// An output that hands out less memory than one value takes is refused.
    /// </summary>
    [Fact]
    public void Writing_numbers_one_by_one_refuses_a_piece_smaller_than_a_value()
    {
        Assert.Throws<InvalidOperationException>(
            () => PlainEncoder<int>.WriteNumbersOneByOne([1], new PieceWriter(pieceSize: 3)));
        Assert.Throws<InvalidOperationException>(
            () => PlainEncoder<double>.WriteNumbersOneByOne([1], new PieceWriter(pieceSize: 7)));
    }

    /// <summary>
    /// Values are written whole when the output hands out memory in pieces
    /// that end in the middle of a value.
    /// </summary>
    [Fact]
    public void Values_cross_the_pieces_of_the_output()
    {
        var longs = Enumerable.Range(0, 5000).Select(index => index * 1_000_003L).ToArray();
        var bools = Enumerable.Range(0, 100_000).Select(index => index % 3 == 0).ToArray();

        using var longOutput = new SegmentedBuffer(new BufferPool());
        longOutput.GetSpan(3);
        longOutput.Advance(3);
        new PlainEncoder<long>().Write(longs, longOutput);

        using var boolOutput = new SegmentedBuffer(new BufferPool());
        new PlainEncoder<bool>().Write(bools, boolOutput);

        Assert.False(longOutput.AsSequence().IsSingleSegment);
        Assert.Equal(Encode<long>(longs), Convert.ToHexString(longOutput.AsSequence().Slice(3).ToArray()));
        Assert.False(boolOutput.AsSequence().IsSingleSegment);
        Assert.Equal(Encode<bool>(bools), Convert.ToHexString(boolOutput.AsSequence().ToArray()));
    }

    /// <summary>A type that is not a column type is refused.</summary>
    [Fact]
    public void Type_that_is_not_a_column_type_is_refused()
    {
        Assert.Throws<NotSupportedException>(() => new PlainEncoder<short>());
    }

    /// <summary>
    /// The path that converts numbers on a big-endian processor refuses
    /// booleans, which are not numbers.
    /// </summary>
    [Fact]
    public void Writing_booleans_one_by_one_is_refused()
    {
        Assert.Throws<NotSupportedException>(() => PlainEncoder<bool>.WriteNumbersOneByOne([true], new ArrayBufferWriter<byte>()));
    }

    /// <summary>
    /// A count of values whose size does not fit in 32 bits is reported.
    /// </summary>
    [Fact]
    public void Size_that_does_not_fit_is_reported()
    {
        Assert.Throws<OverflowException>(() => new PlainEncoder<int>().ByteCount(int.MaxValue));
        Assert.Throws<OverflowException>(() => new PlainEncoder<double>().ByteCount(int.MaxValue));
    }

    /// <summary>
    /// An output that hands out memory in pieces of one size, whatever size
    /// is asked for.
    /// </summary>
    private sealed class PieceWriter(int pieceSize) : IBufferWriter<byte>
    {
        private readonly byte[] _piece = new byte[pieceSize];
        private readonly MemoryStream _written = new();

        /// <summary>The number of times a piece was asked for.</summary>
        public int PieceCount { get; private set; }

        /// <summary>The bytes written so far.</summary>
        public byte[] Written => _written.ToArray();

        public void Advance(int count) => _written.Write(_piece, 0, count);

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            PieceCount++;
            return _piece;
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            PieceCount++;
            return _piece;
        }
    }

    private static string Encode<TValue>(ReadOnlySpan<TValue> values)
        where TValue : unmanaged
    {
        var output = new ArrayBufferWriter<byte>();
        new PlainEncoder<TValue>().Write(values, output);
        return Convert.ToHexString(output.WrittenSpan);
    }

    private static string EncodeOneByOne<TValue>(ReadOnlySpan<TValue> values)
        where TValue : unmanaged
    {
        var output = new ArrayBufferWriter<byte>();
        PlainEncoder<TValue>.WriteNumbersOneByOne(values, output);
        return Convert.ToHexString(output.WrittenSpan);
    }
}
