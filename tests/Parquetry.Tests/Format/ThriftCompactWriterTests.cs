using System.Buffers;
using Parquetry.Format;
using Xunit;

namespace Parquetry.Tests.Format;

/// <summary>
/// Checks the Thrift writer against bytes worked out by hand from the
/// description of the compact protocol.
/// </summary>
public class ThriftCompactWriterTests
{
    /// <summary>
    /// An integer is written with the sign in the lowest bit, seven bits to
    /// a byte, lowest bits first.
    /// </summary>
    [Theory]
    [InlineData(0, "15 00 00")]
    [InlineData(1, "15 02 00")]
    [InlineData(-1, "15 01 00")]
    [InlineData(63, "15 7E 00")]
    [InlineData(64, "15 80 01 00")]
    [InlineData(150, "15 AC 02 00")]
    [InlineData(int.MaxValue, "15 FE FF FF FF 0F 00")]
    [InlineData(int.MinValue, "15 FF FF FF FF 0F 00")]
    public void Writes_a_32_bit_field(int value, string expected)
    {
        var output = new ArrayBufferWriter<byte>();
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, value);
        thrift.EndStruct();

        Assert.Equal(expected, Convert.ToHexString(output.WrittenSpan).Chunked());
    }

    /// <summary>
    /// A 64-bit field has its own type code and holds values a 32-bit field
    /// cannot.
    /// </summary>
    [Theory]
    [InlineData(1L << 40, "36 80 80 80 80 80 40 00")]
    [InlineData(long.MaxValue, "36 FE FF FF FF FF FF FF FF FF 01 00")]
    [InlineData(long.MinValue, "36 FF FF FF FF FF FF FF FF FF 01 00")]
    public void Writes_a_64_bit_field(long value, string expected)
    {
        var output = new ArrayBufferWriter<byte>();
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();
        thrift.WriteI64Field(3, value);
        thrift.EndStruct();

        Assert.Equal(expected, Convert.ToHexString(output.WrittenSpan).Chunked());
    }

    /// <summary>
    /// A field id up to 15 above the one before it shares a byte with the
    /// type. A larger step, or a step backwards, writes the id in full.
    /// </summary>
    [Fact]
    public void Writes_a_field_id_as_a_step_or_in_full()
    {
        var output = new ArrayBufferWriter<byte>();
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, 0);
        thrift.WriteI32Field(16, 0);
        thrift.WriteI32Field(32, 0);
        thrift.WriteI32Field(2, 0);
        thrift.EndStruct();

        // Field 1: step 1. Field 16: step 15. Field 32: step 16, so the id
        // 32 in full, which is 0x40 with the sign bit. Field 2: a step
        // backwards, so the id 2 in full.
        Assert.Equal("15 00 F5 00 05 40 00 05 04 00 00", Convert.ToHexString(output.WrittenSpan).Chunked());
    }

    /// <summary>
    /// Bytes and text are written as a length and then the bytes, and text
    /// is written as UTF-8.
    /// </summary>
    [Fact]
    public void Writes_bytes_and_text()
    {
        var output = new ArrayBufferWriter<byte>();
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();
        thrift.WriteBinaryField(4, "ab"u8);
        thrift.WriteStringField(6, "é");
        thrift.WriteBinaryField(7, []);
        thrift.EndStruct();

        Assert.Equal("48 02 61 62 28 02 C3 A9 18 00 00", Convert.ToHexString(output.WrittenSpan).Chunked());
    }

    /// <summary>
    /// A field after a nested struct steps from the nested struct's own
    /// field id, and not from the last field inside it.
    /// </summary>
    [Fact]
    public void Returns_to_the_outer_field_id_after_a_nested_struct()
    {
        var output = new ArrayBufferWriter<byte>();
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();
        thrift.BeginStructField(5);
        thrift.WriteI32Field(1, 7);
        thrift.BeginStructField(9);
        thrift.EndStruct();
        thrift.WriteI32Field(10, 0);
        thrift.EndStruct();
        thrift.WriteI32Field(6, 1);
        thrift.EndStruct();

        Assert.Equal("5C 15 0E 8C 00 15 00 00 15 02 00", Convert.ToHexString(output.WrittenSpan).Chunked());
    }

    /// <summary>
    /// A list of fewer than 15 elements puts its count in the header byte.
    /// A longer list writes the count after it.
    /// </summary>
    [Fact]
    public void Writes_lists_of_each_element_type()
    {
        var output = new ArrayBufferWriter<byte>();
        var thrift = new ThriftCompactWriter(output);
        thrift.BeginStruct();

        thrift.BeginListField(1, ThriftType.I32, 2);
        thrift.WriteI32(3);
        thrift.WriteI32(-2);

        thrift.BeginListField(2, ThriftType.Binary, 1);
        thrift.WriteBinary("id"u8);

        thrift.BeginListField(3, ThriftType.Struct, 2);
        thrift.BeginStruct();
        thrift.WriteI32Field(1, 1);
        thrift.EndStruct();
        thrift.BeginStruct();
        thrift.EndStruct();

        thrift.BeginListField(4, ThriftType.I32, 0);

        thrift.BeginListField(5, ThriftType.I32, 15);
        for (var element = 0; element < 15; element++)
        {
            thrift.WriteI32(0);
        }

        thrift.WriteI32Field(6, 1);
        thrift.EndStruct();

        Assert.Equal(
            "19 25 06 03 " +
            "19 18 02 69 64 " +
            "19 2C 15 02 00 00 " +
            "19 05 " +
            "19 F5 0F " + string.Join(' ', Enumerable.Repeat("00", 15)) + " " +
            "15 02 00",
            Convert.ToHexString(output.WrittenSpan).Chunked());
    }

    /// <summary>
    /// Nesting deeper than the writer allows raises an error and does not
    /// write past the end of its record of outer structs.
    /// </summary>
    [Fact]
    public void Rejects_nesting_deeper_than_it_supports()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
        {
            var thrift = new ThriftCompactWriter(new ArrayBufferWriter<byte>());
            for (var depth = 0; depth < 9; depth++)
            {
                thrift.BeginStruct();
            }
        });

        Assert.Contains("nested", error.Message, StringComparison.Ordinal);
    }
}

/// <summary>
/// Formatting for the hexadecimal text in assertions.
/// </summary>
internal static class HexText
{
    /// <summary>Puts a space between each pair of digits.</summary>
    public static string Chunked(this string hex) =>
        string.Join(' ', Enumerable.Range(0, hex.Length / 2).Select(index => hex.Substring(index * 2, 2)));
}
