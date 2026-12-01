using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Parquetry.Schema;

namespace Parquetry.Encoding;

/// <summary>
/// Parquet's PLAIN encoding: numbers as little-endian bytes one after
/// another, and booleans as one bit each.
/// </summary>
internal static class PlainEncoder
{
    /// <summary>
    /// Returns the number of bytes <paramref name="valueCount"/> values
    /// take.
    /// </summary>
    public static int ByteCount<TValue>(int valueCount)
        where TValue : unmanaged
    {
        return PhysicalTypes.Of<TValue>() switch
        {
            PhysicalType.Boolean => (valueCount + 7) / 8,
            PhysicalType.Int32 or PhysicalType.Float => checked(valueCount * 4),
            _ => checked(valueCount * 8),
        };
    }

    /// <summary>Appends the values to <paramref name="output"/>.</summary>
    public static void Write<TValue>(ReadOnlySpan<TValue> values, IBufferWriter<byte> output)
        where TValue : unmanaged
    {
        if (PhysicalTypes.Of<TValue>() == PhysicalType.Boolean)
        {
            WriteBooleans(MemoryMarshal.Cast<TValue, bool>(values), output);
        }
        else if (BitConverter.IsLittleEndian)
        {
            // The values are already laid out in memory as the file needs
            // them.
            output.Write(MemoryMarshal.AsBytes(values));
        }
        else
        {
            WriteNumbersOneByOne(values, output);
        }
    }

    /// <summary>
    /// Appends numbers one value at a time. This gives the same bytes as
    /// <see cref="Write"/> on any processor.
    /// </summary>
    internal static void WriteNumbersOneByOne<TValue>(ReadOnlySpan<TValue> values, IBufferWriter<byte> output)
        where TValue : unmanaged
    {
        switch (PhysicalTypes.Of<TValue>())
        {
            case PhysicalType.Int32:
                foreach (var value in MemoryMarshal.Cast<TValue, int>(values))
                {
                    BinaryPrimitives.WriteInt32LittleEndian(output.GetSpan(4), value);
                    output.Advance(4);
                }

                break;

            case PhysicalType.Int64:
                foreach (var value in MemoryMarshal.Cast<TValue, long>(values))
                {
                    BinaryPrimitives.WriteInt64LittleEndian(output.GetSpan(8), value);
                    output.Advance(8);
                }

                break;

            case PhysicalType.Float:
                foreach (var value in MemoryMarshal.Cast<TValue, float>(values))
                {
                    BinaryPrimitives.WriteSingleLittleEndian(output.GetSpan(4), value);
                    output.Advance(4);
                }

                break;

            case PhysicalType.Double:
                foreach (var value in MemoryMarshal.Cast<TValue, double>(values))
                {
                    BinaryPrimitives.WriteDoubleLittleEndian(output.GetSpan(8), value);
                    output.Advance(8);
                }

                break;

            default:
                throw new NotSupportedException($"Values of type {typeof(TValue)} are not numbers.");
        }
    }

    private static void WriteBooleans(ReadOnlySpan<bool> values, IBufferWriter<byte> output)
    {
        while (!values.IsEmpty)
        {
            var span = output.GetSpan(1);
            var byteCount = Math.Min(span.Length, (values.Length + 7) / 8);
            for (var index = 0; index < byteCount; index++)
            {
                // The first value goes in the lowest bit.
                var bits = values[..Math.Min(8, values.Length)];
                var packed = 0;
                for (var bit = 0; bit < bits.Length; bit++)
                {
                    if (bits[bit])
                    {
                        packed |= 1 << bit;
                    }
                }

                span[index] = (byte)packed;
                values = values[bits.Length..];
            }

            output.Advance(byteCount);
        }
    }
}
