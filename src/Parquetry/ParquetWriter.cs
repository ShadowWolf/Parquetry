using System.Buffers;
using System.Buffers.Binary;
using Parquetry.Format;
using Parquetry.IO;
using Parquetry.Layout;
using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;
using Parquetry.Shredding;

namespace Parquetry;

/// <summary>
/// Creates writers.
/// </summary>
internal static class ParquetWriter
{
    /// <summary>
    /// Creates a writer that writes a file to a stream. The writer leaves
    /// the stream open.
    /// </summary>
    /// <exception cref="ArgumentException">The stream cannot be written to.</exception>
    public static ParquetWriter<T> Create<T>(Stream stream, RowTypeInfo<T> rowType)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(rowType);
        if (!stream.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written to.", nameof(stream));
        }

        return new ParquetWriter<T>(new StreamDestination(stream), rowType);
    }
}

/// <summary>
/// Writes rows of <typeparamref name="T"/> to a Parquet file. The rows are
/// held in memory as one row group until <see cref="CompleteAsync"/>.
/// </summary>
/// <remarks>
/// A writer must not be used from several threads at once, and a call must
/// finish before the next one starts.
/// </remarks>
internal sealed class ParquetWriter<T> : IAsyncDisposable
{
    // The four bytes that start and end a Parquet file.
    private static readonly byte[] Magic = "PAR1"u8.ToArray();

    private readonly ISequentialDestination _destination;
    private readonly ParquetSchema _schema;
    private readonly BufferPool _pool;
    private readonly BufferedLayout _layout;
    private readonly ColumnBuffer[] _buffers;
    private readonly RowShredder<T> _shredder;
    private long _rowCount;
    private State _state;
    private bool _disposed;

    // Completed when CompleteAsync ends, whether or not it succeeded.
    private TaskCompletionSource? _completionEnded;

    internal ParquetWriter(ISequentialDestination destination, RowTypeInfo<T> rowType)
        : this(destination, rowType, new BufferPool())
    {
    }

    internal ParquetWriter(ISequentialDestination destination, RowTypeInfo<T> rowType, BufferPool pool)
        : this(destination, rowType, pool, new ColumnBufferFactory(new ParquetEncoderFactory()))
    {
    }

    internal ParquetWriter(
        ISequentialDestination destination,
        RowTypeInfo<T> rowType,
        BufferPool pool,
        IColumnBufferFactory columnBuffers)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(rowType);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(columnBuffers);
        _destination = destination;
        _schema = rowType.Schema;
        _pool = pool;
        var columns = _schema.Columns;
        _layout = new BufferedLayout(destination, columns.Count, pool);
        _buffers = new ColumnBuffer[columns.Count];
        try
        {
            for (var column = 0; column < columns.Count; column++)
            {
                var buffer = columnBuffers.Create(columns[column], _layout.PagesOf(column), pool);
                _buffers[column] = buffer;
                if (buffer is null)
                {
                    throw new InvalidOperationException(
                        $"The column buffer factory returned no buffer for column {columns[column].Describe()}.");
                }

                if (buffer.Writer.Column != columns[column])
                {
                    throw new InvalidOperationException(
                        $"The column buffer factory returned a buffer of column {buffer.Writer.Column.Describe()} " +
                        $"for column {columns[column].Describe()}. " +
                        "A buffer must be created for the column object the factory is given, which is the schema's copy.");
                }
            }

            _shredder = rowType.CreateShredder(new ColumnBuffers(_schema, _buffers));
        }
        catch
        {
            ReleaseMemory();
            throw;
        }
    }

    private enum State
    {
        Open,
        Completing,
        Completed,
        Failed,
    }

    /// <summary>
    /// Adds a row to the file. Does no I/O.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The writer was completed or is being completed, an earlier call
    /// failed, or an encoder wrote a page of the wrong size.
    /// </exception>
    public void Write(in T row)
    {
        ThrowIfNotOpen();
        try
        {
            _shredder.Shred(in row);
        }
        catch
        {
            // Some columns may have the row's value and others not.
            _state = State.Failed;
            throw;
        }

        _rowCount++;
    }

    /// <summary>
    /// Writes the file to the destination: the rows, then the footer. The
    /// file is valid only after this.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The writer was completed or is being completed, an earlier call
    /// failed, a column does not have as many values as there are rows, or
    /// a part the writer was given is faulty.
    /// </exception>
    public async ValueTask CompleteAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfNotOpen();
        _completionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _state = State.Completing;
        var completed = false;
        try
        {
            foreach (var buffer in _buffers)
            {
                buffer.FlushPage();
            }

            for (var column = 0; column < _buffers.Length; column++)
            {
                var chunk = _buffers[column].Writer;
                if (chunk.ValueCount != _rowCount)
                {
                    throw new InvalidOperationException(
                        $"Column {chunk.Column.Describe()} has {chunk.ValueCount} values for {_rowCount} rows. " +
                        "The shredder must append one value to every column for each row.");
                }

                var held = _layout.PagesOf(column).Length;
                if (chunk.ByteCount != held)
                {
                    throw new InvalidOperationException(
                        $"Column {chunk.Column.Describe()} has {chunk.ByteCount} bytes of pages, and the writer holds {held}. " +
                        "The column buffer factory must send a column's pages to the memory it is given.");
                }
            }

            await _layout.WriteAsync(new ReadOnlySequence<byte>(Magic), cancellationToken).ConfigureAwait(false);

            // A file with no rows has no row groups.
            RowGroupMetadata[] rowGroups = [];
            if (_rowCount > 0)
            {
                rowGroups = [await WriteRowGroupAsync(cancellationToken).ConfigureAwait(false)];
            }

            // The footer is followed by its length and the magic bytes.
            using var footer = new SegmentedBuffer(_pool);
            FileFooter.Write(footer, _schema, _rowCount, rowGroups, CreatedBy.Value);
            BinaryPrimitives.WriteInt32LittleEndian(footer.GetSpan(sizeof(int)), checked((int)footer.Length));
            footer.Advance(sizeof(int));
            footer.Write(Magic);
            await _layout.WriteAsync(footer.AsSequence(), cancellationToken).ConfigureAwait(false);

            await _destination.CompleteAsync(cancellationToken).ConfigureAwait(false);
            completed = true;
        }
        finally
        {
            _state = completed ? State.Completed : State.Failed;
            _completionEnded.SetResult();
        }
    }

    /// <summary>
    /// Releases the writer's memory. If the writer was not completed, the
    /// destination is told to give up on the file.
    /// </summary>
    /// <remarks>
    /// If <see cref="CompleteAsync"/> is still running, this waits for it to
    /// end, because it is writing from that memory.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_state == State.Completing)
        {
            await _completionEnded!.Task.ConfigureAwait(false);
        }

        ReleaseMemory();
        try
        {
            if (_state != State.Completed)
            {
                await _destination.AbortAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            await _destination.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask<RowGroupMetadata> WriteRowGroupAsync(CancellationToken cancellationToken)
    {
        var offsets = await _layout.WriteRowGroupAsync(cancellationToken).ConfigureAwait(false);
        var columns = new ColumnChunkMetadata[_buffers.Length];
        for (var column = 0; column < columns.Length; column++)
        {
            var chunk = _buffers[column].Writer;
            columns[column] = new ColumnChunkMetadata(
                offsets[column], chunk.ValueCount, chunk.ByteCount, chunk.PageCount, chunk.EncodingId);
        }

        return new RowGroupMetadata(_rowCount, columns);
    }

    private void ReleaseMemory()
    {
        foreach (var buffer in _buffers)
        {
            buffer?.Dispose();
        }

        _layout.Dispose();
    }

    private void ThrowIfNotOpen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        switch (_state)
        {
            case State.Completing:
                throw new InvalidOperationException("The writer is being completed.");
            case State.Completed:
                throw new InvalidOperationException("The writer has been completed.");
            case State.Failed:
                throw new InvalidOperationException("The writer cannot be used after an earlier call failed. Dispose it.");
        }
    }
}
