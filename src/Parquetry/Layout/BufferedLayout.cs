using System.Buffers;
using Parquetry.IO;
using Parquetry.Memory;

namespace Parquetry.Layout;

/// <summary>
/// Holds the pages of the open row group in memory, and sends them to a
/// sequential destination one column after another when the row group
/// closes.
/// </summary>
internal sealed class BufferedLayout : IDisposable
{
    private readonly ISequentialDestination _destination;
    private readonly SegmentedBuffer[] _columns;

    /// <summary>Creates a layout for a file with <paramref name="columnCount"/> columns.</summary>
    public BufferedLayout(ISequentialDestination destination, int columnCount, BufferPool pool)
    {
        _destination = destination;
        _columns = new SegmentedBuffer[columnCount];
        for (var column = 0; column < columnCount; column++)
        {
            _columns[column] = new SegmentedBuffer(pool);
        }
    }

    /// <summary>The number of bytes sent to the destination so far.</summary>
    public long Position { get; private set; }

    /// <summary>Returns the memory that holds a column's pages.</summary>
    public SegmentedBuffer PagesOf(int column) => _columns[column];

    /// <summary>
    /// Sends bytes that are not pages, such as the footer, to the
    /// destination.
    /// </summary>
    public async ValueTask WriteAsync(ReadOnlySequence<byte> data, CancellationToken cancellationToken)
    {
        await _destination.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        Position += data.Length;
    }

    /// <summary>
    /// Sends each column's pages to the destination, in column order, and
    /// releases their memory.
    /// </summary>
    /// <returns>Where each column's first page starts in the file.</returns>
    public async ValueTask<long[]> WriteRowGroupAsync(CancellationToken cancellationToken)
    {
        var offsets = new long[_columns.Length];
        for (var column = 0; column < _columns.Length; column++)
        {
            offsets[column] = Position;
            await WriteAsync(_columns[column].AsSequence(), cancellationToken).ConfigureAwait(false);
            _columns[column].Dispose();
        }

        return offsets;
    }

    /// <summary>Returns the page memory to the pool.</summary>
    public void Dispose()
    {
        foreach (var column in _columns)
        {
            column.Dispose();
        }
    }
}
