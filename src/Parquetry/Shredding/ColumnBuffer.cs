using System.Runtime.CompilerServices;
using Parquetry.Format;
using Parquetry.Memory;
using Parquetry.Schema;

namespace Parquetry.Shredding;

/// <summary>
/// The limit that ends a data page.
/// </summary>
internal static class PageLimits
{
    /// <summary>The most rows a page holds. pyarrow uses the same number.</summary>
    public const int MaxRows = 20_000;
}

/// <summary>
/// The values of one column that have not been written as a page yet.
/// </summary>
internal abstract class ColumnBuffer : IDisposable
{
    /// <summary>
    /// Creates the buffer for a column, typed by the column's Parquet type.
    /// </summary>
    public static ColumnBuffer Create(ColumnChunkWriter writer, BufferPool pool) => writer.Column.Type switch
    {
        PhysicalType.Boolean => new ColumnBuffer<bool>(writer, pool),
        PhysicalType.Int32 => new ColumnBuffer<int>(writer, pool),
        PhysicalType.Int64 => new ColumnBuffer<long>(writer, pool),
        PhysicalType.Float => new ColumnBuffer<float>(writer, pool),
        PhysicalType.Double => new ColumnBuffer<double>(writer, pool),
        _ => throw new NotSupportedException($"Columns of type {writer.Column.Type} cannot be written."),
    };

    /// <summary>
    /// Writes the buffered values as a page. Does nothing if there are
    /// none.
    /// </summary>
    public abstract void FlushPage();

    /// <summary>Returns the buffer's memory to the pool.</summary>
    public abstract void Dispose();
}

/// <summary>
/// The buffer a shredder appends one column's values to.
/// </summary>
internal sealed class ColumnBuffer<TValue> : ColumnBuffer
    where TValue : unmanaged
{
    /// <summary>The number of values the buffer has room for at first.</summary>
    internal const int InitialCapacity = 256;

    private readonly ColumnChunkWriter _writer;
    private readonly BufferPool _pool;
    private TValue[] _values;
    private int _count;

    // The count at which the buffer has to grow or be written as a page.
    private int _limit;

    /// <summary>Creates a buffer that writes its pages to <paramref name="writer"/>.</summary>
    public ColumnBuffer(ColumnChunkWriter writer, BufferPool pool)
    {
        _writer = writer;
        _pool = pool;
        _values = pool.Rent<TValue>(InitialCapacity);
        _limit = Math.Min(_values.Length, PageLimits.MaxRows);
    }

    /// <summary>
    /// Appends the value of a required column that is not in a list.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(TValue value)
    {
        if (_count == _limit)
        {
            MakeRoom();
        }

        _values[_count++] = value;
    }

    /// <inheritdoc />
    public override void FlushPage()
    {
        if (_count > 0)
        {
            _writer.WritePage<TValue>(_values.AsSpan(0, _count));
            _count = 0;
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        if (_values.Length > 0)
        {
            _pool.Return(_values);
            _values = [];
            _count = 0;
            _limit = 0;
        }
    }

    /// <summary>
    /// Writes a page if the buffer holds a full one. Otherwise moves the
    /// values to an array twice the size.
    /// </summary>
    private void MakeRoom()
    {
        if (_count == PageLimits.MaxRows)
        {
            FlushPage();
            return;
        }

        var larger = _pool.Rent<TValue>(_values.Length * 2);
        _values.AsSpan(0, _count).CopyTo(larger);
        _pool.Return(_values);
        _values = larger;
        _limit = Math.Min(larger.Length, PageLimits.MaxRows);
    }
}
