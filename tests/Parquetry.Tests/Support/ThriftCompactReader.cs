using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Parquetry.Tests.Support;

/// <summary>
/// Reads Thrift's compact protocol, so that tests can check what the
/// library wrote without using the library's own writer.
/// </summary>
/// <remarks>
/// A struct is returned as a dictionary keyed by field id. An integer is a
/// <see cref="long"/>, bytes and text are a <see cref="T:byte[]"/>, and a
/// list is a <see cref="List{T}"/> of objects.
/// </remarks>
internal static class ThriftCompactReader
{
    /// <summary>
    /// Reads the struct that starts at <paramref name="position"/>, and
    /// moves <paramref name="position"/> to the byte after it.
    /// </summary>
    public static Dictionary<short, object> ReadStruct(ReadOnlySpan<byte> data, ref int position)
    {
        var fields = new Dictionary<short, object>();
        short lastId = 0;
        while (true)
        {
            var header = data[position++];
            if (header == 0)
            {
                return fields;
            }

            var type = header & 0x0F;
            var delta = header >> 4;
            var id = delta == 0 ? checked((short)ReadZigZag(data, ref position)) : (short)(lastId + delta);
            fields.Add(id, ReadValue(data, ref position, type, inList: false));
            lastId = id;
        }
    }

    /// <summary>
    /// Renders a value from <see cref="ReadStruct"/> as text, for use in an
    /// assertion. Bytes are shown as the text they hold.
    /// </summary>
    public static string Describe(object value) => value switch
    {
        Dictionary<short, object> fields =>
            "{" + string.Join(", ", fields.OrderBy(field => field.Key).Select(field => $"{field.Key}: {Describe(field.Value)}")) + "}",
        List<object> items => "[" + string.Join(", ", items.Select(Describe)) + "]",
        byte[] bytes => "\"" + Encoding.UTF8.GetString(bytes) + "\"",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };

    private static object ReadValue(ReadOnlySpan<byte> data, ref int position, int type, bool inList)
    {
        switch (type)
        {
            case 1 or 2:
                // In a struct the field header holds the value. In a list
                // each value is a byte.
                return inList ? data[position++] == 1 : type == 1;
            case 3:
                return (long)(sbyte)data[position++];
            case 4 or 5 or 6:
                return ReadZigZag(data, ref position);
            case 7:
                var number = BinaryPrimitives.ReadDoubleLittleEndian(data[position..]);
                position += 8;
                return number;
            case 8:
                var length = checked((int)ReadVarint(data, ref position));
                var bytes = data.Slice(position, length).ToArray();
                position += length;
                return bytes;
            case 9 or 10:
                var listHeader = data[position++];
                var count = listHeader >> 4;
                if (count == 15)
                {
                    count = checked((int)ReadVarint(data, ref position));
                }

                var items = new List<object>(count);
                for (var index = 0; index < count; index++)
                {
                    items.Add(ReadValue(data, ref position, listHeader & 0x0F, inList: true));
                }

                return items;
            case 12:
                return ReadStruct(data, ref position);
            default:
                throw new FormatException($"Thrift type {type} is not supported.");
        }
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> data, ref int position)
    {
        ulong result = 0;
        var shift = 0;
        while (true)
        {
            var value = data[position++];
            result |= (ulong)(value & 0x7F) << shift;
            if ((value & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
        }
    }

    private static long ReadZigZag(ReadOnlySpan<byte> data, ref int position)
    {
        var value = ReadVarint(data, ref position);
        return (long)(value >> 1) ^ -(long)(value & 1);
    }
}
