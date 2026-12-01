using System.Buffers;
using System.Runtime.CompilerServices;

namespace Parquetry.Memory;

/// <summary>
/// Rents arrays from .NET's shared pool for one writer and counts the bytes
/// it has rented and not returned.
/// </summary>
internal sealed class BufferPool
{
    private long _rentedBytes;

    /// <summary>The size of the arrays rented and not yet returned.</summary>
    public long RentedBytes => Interlocked.Read(ref _rentedBytes);

    /// <summary>
    /// Rents an array of at least <paramref name="minimumLength"/> elements.
    /// </summary>
    public T[] Rent<T>(int minimumLength)
        where T : unmanaged
    {
        var array = ArrayPool<T>.Shared.Rent(minimumLength);
        Interlocked.Add(ref _rentedBytes, (long)array.Length * Unsafe.SizeOf<T>());
        return array;
    }

    /// <summary>Returns an array that <see cref="Rent"/> gave out.</summary>
    public void Return<T>(T[] array)
        where T : unmanaged
    {
        Interlocked.Add(ref _rentedBytes, -(long)array.Length * Unsafe.SizeOf<T>());
        ArrayPool<T>.Shared.Return(array);
    }
}
