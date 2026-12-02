using System.Buffers;
using System.Runtime.CompilerServices;

namespace Parquetry.Format;

/// <summary>
/// The type codes of Thrift's compact protocol.
/// </summary>
internal enum ThriftType : byte
{
    /// <summary>A 32-bit integer. Thrift enums are written as this.</summary>
    I32 = 5,

    /// <summary>A 64-bit integer.</summary>
    I64 = 6,

    /// <summary>Bytes or text.</summary>
    Binary = 8,

    /// <summary>A list.</summary>
    List = 9,

    /// <summary>A struct.</summary>
    Struct = 12,
}

/// <summary>
/// Writes Thrift's compact protocol, which Parquet uses for page headers and
/// the footer. It covers only the types the library writes so far.
/// </summary>
internal ref struct ThriftCompactWriter(IBufferWriter<byte> output)
{
    // The footer, the deepest structure the library writes, nests five deep.
    private const int MaxDepth = 8;

    private readonly IBufferWriter<byte> _output = output;

    // The last field id written in each struct that encloses the current one.
    private ParentFieldIds _parents;
    private int _depth;
    private short _lastFieldId;

    /// <summary>
    /// Starts a struct: the top-level one, or an element of a list.
    /// </summary>
    public void BeginStruct()
    {
        if (_depth == MaxDepth)
        {
            throw new InvalidOperationException($"Structs are nested more than {MaxDepth} deep.");
        }

        _parents[_depth] = _lastFieldId;
        _depth++;
        _lastFieldId = 0;
    }

    /// <summary>Ends the current struct.</summary>
    public void EndStruct()
    {
        WriteByte(0);
        _depth--;
        _lastFieldId = _parents[_depth];
    }

    /// <summary>Writes a field that holds a 32-bit integer or an enum.</summary>
    public void WriteI32Field(short id, int value)
    {
        WriteFieldHeader(id, ThriftType.I32);
        WriteI32(value);
    }

    /// <summary>Writes a field that holds a 64-bit integer.</summary>
    public void WriteI64Field(short id, long value)
    {
        WriteFieldHeader(id, ThriftType.I64);
        WriteVarint((ulong)((value << 1) ^ (value >> 63)));
    }

    /// <summary>Writes a field that holds bytes, or text already in UTF-8.</summary>
    public void WriteBinaryField(short id, ReadOnlySpan<byte> value)
    {
        WriteFieldHeader(id, ThriftType.Binary);
        WriteBinary(value);
    }

    /// <summary>Writes a field that holds text.</summary>
    public void WriteStringField(short id, string value)
    {
        WriteFieldHeader(id, ThriftType.Binary);
        var length = System.Text.Encoding.UTF8.GetByteCount(value);
        WriteVarint((uint)length);
        var span = _output.GetSpan(length);
        _output.Advance(System.Text.Encoding.UTF8.GetBytes(value, span));
    }

    /// <summary>
    /// Starts a field that holds a struct. <see cref="EndStruct"/> ends it.
    /// </summary>
    public void BeginStructField(short id)
    {
        WriteFieldHeader(id, ThriftType.Struct);
        BeginStruct();
    }

    /// <summary>
    /// Starts a field that holds a list. The caller then writes
    /// <paramref name="count"/> elements. A list has no end marker.
    /// </summary>
    public void BeginListField(short id, ThriftType elementType, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        WriteFieldHeader(id, ThriftType.List);
        if (count < 15)
        {
            WriteByte((byte)((count << 4) | (byte)elementType));
        }
        else
        {
            WriteByte((byte)(0xF0 | (byte)elementType));
            WriteVarint((uint)count);
        }
    }

    /// <summary>Writes a 32-bit integer or an enum as a list element.</summary>
    public void WriteI32(int value) => WriteVarint((uint)((value << 1) ^ (value >> 31)));

    /// <summary>Writes bytes, or text already in UTF-8, as a list element.</summary>
    public void WriteBinary(ReadOnlySpan<byte> value)
    {
        WriteVarint((uint)value.Length);
        _output.Write(value);
    }

    private void WriteFieldHeader(short id, ThriftType type)
    {
        // A field whose id is 1 to 15 above the one before it takes one
        // byte. Any other id is written in full after the type.
        var delta = id - _lastFieldId;
        if (delta is > 0 and <= 15)
        {
            WriteByte((byte)((delta << 4) | (byte)type));
        }
        else
        {
            WriteByte((byte)type);
            WriteI32(id);
        }

        _lastFieldId = id;
    }

    private void WriteByte(byte value)
    {
        _output.GetSpan(1)[0] = value;
        _output.Advance(1);
    }

    // A varint, the protocol's name for a variable-length integer, is written
    // seven bits to a byte, lowest bits first. Every byte but the last has
    // its top bit set.
    private void WriteVarint(ulong value)
    {
        var span = _output.GetSpan(10);
        var count = 0;
        while (value >= 0x80)
        {
            span[count++] = (byte)(value | 0x80);
            value >>= 7;
        }

        span[count++] = (byte)value;
        _output.Advance(count);
    }

    [InlineArray(MaxDepth)]
    private struct ParentFieldIds
    {
        private short _first;
    }
}
