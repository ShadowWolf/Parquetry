using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Parquetry.Schema;

namespace Parquetry.ParquetEncoding;

/// <summary>
/// Parquet's PLAIN encoding: numbers as little-endian bytes one after
/// another, and booleans as one bit each.
/// </summary>
internal sealed class PlainEncoder<TValue> : IParquetEncoder<TValue>
    where TValue : unmanaged
{
    private readonly PhysicalType _type;

    /// <summary>Creates the encoder.</summary>
    /// <exception cref="NotSupportedException">
    /// <typeparamref name="TValue"/> is not the type of any column's values.
    /// </exception>
    public PlainEncoder()
    {
        _type = PhysicalTypes.Of<TValue>();
    }

    /// <inheritdoc />
    public int EncodingId => EncodingIds.Plain;

    /// <inheritdoc />
    public int ByteCount(int valueCount)
    {
        return _type switch
        {
            PhysicalType.Boolean => (valueCount + 7) / 8,
            PhysicalType.Int32 or PhysicalType.Float => checked(valueCount * 4),
            _ => checked(valueCount * 8),
        };
    }

    /// <inheritdoc />
    public void Write(ReadOnlySpan<TValue> values, IBufferWriter<byte> output)
    {
        if (_type == PhysicalType.Boolean)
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
    /// Appends numbers, converting one value at a time. This gives the same
    /// bytes as <see cref="Write"/> on any processor.
    /// </summary>
    internal static void WriteNumbersOneByOne(ReadOnlySpan<TValue> values, IBufferWriter<byte> output)
    {
        // A floating-point number is written as the integer that has the
        // same bits.
        switch (PhysicalTypes.Of<TValue>())
        {
            case PhysicalType.Int32 or PhysicalType.Float:
                WriteLittleEndian(MemoryMarshal.Cast<TValue, int>(values), output);
                break;

            case PhysicalType.Int64 or PhysicalType.Double:
                WriteLittleEndian(MemoryMarshal.Cast<TValue, long>(values), output);
                break;

            default:
                throw new NotSupportedException($"Values of type {typeof(TValue)} are not numbers.");
        }
    }

    private static void WriteLittleEndian(ReadOnlySpan<int> values, IBufferWriter<byte> output)
    {
        while (!values.IsEmpty)
        {
            // Fills each piece of memory the output hands out with as many
            // whole values as it holds.
            var span = output.GetSpan(sizeof(int));
            var count = Math.Min(values.Length, span.Length / sizeof(int));
            ThrowIfNoRoom(count);
            for (var index = 0; index < count; index++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(span[(index * sizeof(int))..], values[index]);
            }

            output.Advance(count * sizeof(int));
            values = values[count..];
        }
    }

    private static void WriteLittleEndian(ReadOnlySpan<long> values, IBufferWriter<byte> output)
    {
        while (!values.IsEmpty)
        {
            var span = output.GetSpan(sizeof(long));
            var count = Math.Min(values.Length, span.Length / sizeof(long));
            ThrowIfNoRoom(count);
            for (var index = 0; index < count; index++)
            {
                BinaryPrimitives.WriteInt64LittleEndian(span[(index * sizeof(long))..], values[index]);
            }

            output.Advance(count * sizeof(long));
            values = values[count..];
        }
    }

    private static void ThrowIfNoRoom(int valueCount)
    {
        if (valueCount == 0)
        {
            throw new InvalidOperationException("The output gave less memory than one value takes.");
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
