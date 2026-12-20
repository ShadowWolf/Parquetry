using System.Buffers;
using Parquetry.Format;
using Parquetry.IO;
using Parquetry.Memory;
using Parquetry.ParquetEncoding;
using Parquetry.Schema;
using Parquetry.Shredding;
using Parquetry.Tests.Shared;
using Parquetry.Tests.Support;
using Xunit;

namespace Parquetry.Tests;

/// <summary>
/// Checks how the writer treats its stream and how it behaves when it is
/// used in the wrong order or its shredder is faulty.
/// </summary>
public class ParquetWriterTests
{
    private static readonly FlatRow Row = new(true, 1, 2, 3, 4);

    /// <summary>
    /// The writer sends nothing to the stream until it is completed. It
    /// then flushes the stream and leaves it open.
    /// </summary>
    [Fact]
    public async Task Stream_is_written_on_completion_flushed_and_left_open()
    {
        using var stream = new TrackingStream();
        await using (var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo))
        {
            for (var row = 0; row < 30_000; row++)
            {
                writer.Write(in Row);
            }

            Assert.Equal(0, stream.Length);
            Assert.Equal(0, stream.Flushes);

            await writer.CompleteAsync(TestContext.Current.CancellationToken);

            Assert.True(stream.Length > 0);
            Assert.Equal(1, stream.Flushes);
        }

        Assert.False(stream.Disposed);
        Assert.True(stream.CanWrite);
        ParsedFile.Parse(stream.ToArray());
    }

    /// <summary>
    /// A writer that is disposed before it is completed writes nothing and
    /// leaves the stream open.
    /// </summary>
    [Fact]
    public async Task Disposing_without_completing_writes_nothing()
    {
        using var stream = new TrackingStream();
        await using (var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo))
        {
            writer.Write(in Row);
        }

        Assert.Equal(0, stream.Length);
        Assert.Equal(0, stream.Flushes);
        Assert.False(stream.Disposed);
    }

    /// <summary>
    /// A completed writer accepts no more rows and cannot be completed a
    /// second time. Nothing more reaches the stream.
    /// </summary>
    [Fact]
    public async Task Completed_writer_refuses_further_calls()
    {
        using var stream = new MemoryStream();
        await using var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo);
        writer.Write(in Row);
        await writer.CompleteAsync(TestContext.Current.CancellationToken);
        var length = stream.Length;

        var writeError = Assert.Throws<InvalidOperationException>(() => writer.Write(in Row));
        var completeError = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));

        Assert.Contains("completed", writeError.Message, StringComparison.Ordinal);
        Assert.Contains("completed", completeError.Message, StringComparison.Ordinal);
        Assert.Equal(length, stream.Length);
    }

    /// <summary>
    /// A disposed writer refuses rows and completion, and disposing it
    /// again does nothing.
    /// </summary>
    [Fact]
    public async Task Disposed_writer_refuses_further_calls()
    {
        using var stream = new MemoryStream();
        var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo);
        await writer.DisposeAsync();
        await writer.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => writer.Write(in Row));
        await Assert.ThrowsAsync<ObjectDisposedException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, stream.Length);
    }

    /// <summary>
    /// After the shredder raises an error partway through a row, the writer
    /// refuses rows and completion, so a file with columns of different
    /// lengths cannot be written.
    /// </summary>
    [Fact]
    public async Task Error_in_the_shredder_ends_the_write()
    {
        using var stream = new MemoryStream();
        await using var writer = ParquetWriter.Create(stream, FaultyShredder.Throwing);
        writer.Write(1);

        Assert.Throws<FormatException>(() => writer.Write(FaultyShredder.BadValue));

        var writeError = Assert.Throws<InvalidOperationException>(() => writer.Write(2));
        var completeError = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));
        Assert.Contains("earlier call failed", writeError.Message, StringComparison.Ordinal);
        Assert.Contains("earlier call failed", completeError.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    /// <summary>
    /// A shredder that leaves a column without a value for some row is
    /// reported when the writer is completed, by column name, and nothing
    /// is written.
    /// </summary>
    [Fact]
    public async Task Column_with_a_missing_value_is_reported()
    {
        using var stream = new MemoryStream();
        await using var writer = ParquetWriter.Create(stream, FaultyShredder.SkippingSecondColumn);
        writer.Write(1);
        writer.Write(FaultyShredder.BadValue);
        writer.Write(3);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));

        Assert.Contains("Column 'second' at index 1 has 2 values for 3 rows", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
        Assert.Throws<InvalidOperationException>(() => writer.Write(4));
    }

    /// <summary>
    /// A shredder that asks for a buffer of the wrong type for a column is
    /// reported when the writer is created. The error gives that column's
    /// name, index, and type, not those of the column before it.
    /// </summary>
    [Fact]
    public void Buffer_of_the_wrong_type_is_reported()
    {
        var rowType = new RowTypeInfo<long>(
            new ParquetSchema([new ColumnSchema("flag", PhysicalType.Boolean), new ColumnSchema("id", PhysicalType.Int64)]),
            buffers =>
            {
                buffers.Get<bool>(0);
                buffers.Get<int>(1);
                return null!;
            });

        var error = Assert.Throws<InvalidOperationException>(() => ParquetWriter.Create(new MemoryStream(), rowType));

        Assert.Equal(
            "Column 'id' at index 1 stores Int64 values, and the shredder asked for a buffer of Int32 values.",
            error.Message);
    }

    /// <summary>
    /// A row type whose function returns no shredder is reported when the
    /// writer is created, and the arrays rented by then are returned.
    /// </summary>
    [Fact]
    public void Row_type_that_creates_no_shredder_is_reported()
    {
        var pool = new BufferPool();
        var rowType = new RowTypeInfo<long>(new ParquetSchema([new ColumnSchema("id", PhysicalType.Int64)]), _ => null!);

        var error = Assert.Throws<InvalidOperationException>(() => new ParquetWriter<long>(new RecordingDestination(), rowType, pool));

        Assert.Contains("did not create a shredder", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// A writer that is given a factory for its column buffers writes with
    /// the encoders that factory chooses. Each column's page headers and
    /// its entry in the footer have the number of that column's encoder,
    /// and each page holds the bytes the encoder wrote.
    /// </summary>
    [Fact]
    public async Task Writer_uses_the_column_buffer_factory_it_is_given()
    {
        var encoders = new FakeEncoderFactory(bytesPerValue: 3);
        using var stream = new MemoryStream();
        await using (var writer = new ParquetWriter<FlatRow>(
            new StreamDestination(stream),
            FlatRowShredder.TypeInfo,
            new BufferPool(),
            new ColumnBufferFactory(encoders)))
        {
            writer.Write(in Row);
            writer.Write(in Row);
            await writer.CompleteAsync(TestContext.Current.CancellationToken);
        }

        var file = ParsedFile.Parse(stream.ToArray());
        Assert.Equal(FlatRowShredder.TypeInfo.Schema.Columns, encoders.Columns);
        for (var column = 0; column < 5; column++)
        {
            long encodingId = FakeEncoderFactory.FirstEncodingId + column;
            var metadata = file.ColumnMetadata(0, column);
            var page = Assert.Single(file.Pages(0, column));
            var pageCounts = (Dictionary<short, object>)Assert.Single((List<object>)metadata[13]);

            Assert.Equal([3L, encodingId], (List<object>)metadata[2]);
            Assert.Equal(encodingId, pageCounts[2]);
            Assert.Equal(encodingId, ((Dictionary<short, object>)page.Header[5])[2]);
            Assert.Equal(Enumerable.Repeat(FakeEncoder<int>.Filler, 6), page.Body);
        }
    }

    /// <summary>
    /// A column buffer factory that fails partway through the columns ends
    /// the creation of the writer with its own error, and the arrays rented
    /// by then are returned.
    /// </summary>
    [Fact]
    public void Column_buffer_factory_that_fails_is_reported_and_leaves_nothing_rented()
    {
        var pool = new BufferPool();
        var real = new ColumnBufferFactory(new ParquetEncoderFactory());
        var factory = new FakeColumnBufferFactory((column, pages, bufferPool) =>
            column.Name == "id" ? throw new IOException("no buffer") : real.Create(column, pages, bufferPool));

        var error = Assert.Throws<IOException>(
            () => new ParquetWriter<FlatRow>(new RecordingDestination(), FlatRowShredder.TypeInfo, pool, factory));

        Assert.Equal("no buffer", error.Message);
        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// A column buffer factory that gives no buffer for a column, or the
    /// buffer of another column, is reported when the writer is created.
    /// The error says which of the two happened. The other column is in no
    /// schema, so the error gives it by name alone.
    /// </summary>
    [Theory]
    [InlineData("id", false, "The column buffer factory returned no buffer for column 'id' at index 2.")]
    [InlineData("count", false, "The column buffer factory returned no buffer for column 'count' at index 1.")]
    [InlineData(
        "id",
        true,
        "The column buffer factory returned a buffer of column 'other' for column 'id' at index 2. " +
        "A buffer must be created for the column object the factory is given, which is the schema's copy.")]
    public void Column_buffer_factory_that_gives_the_wrong_buffer_is_reported(string name, bool givesAnotherColumn, string message)
    {
        var pool = new BufferPool();
        var real = new ColumnBufferFactory(new ParquetEncoderFactory());
        var other = new ColumnSchema("other", PhysicalType.Int64);
        var factory = new FakeColumnBufferFactory((column, pages, bufferPool) =>
        {
            if (column.Name != name)
            {
                return real.Create(column, pages, bufferPool);
            }

            return givesAnotherColumn ? real.Create(other, pages, bufferPool) : null;
        });

        var error = Assert.Throws<InvalidOperationException>(
            () => new ParquetWriter<FlatRow>(new RecordingDestination(), FlatRowShredder.TypeInfo, pool, factory));

        Assert.Equal(message, error.Message);
        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// When two columns have the same name, an error says which of them it
    /// is about by its index. Here the column buffer factory gives the
    /// second column the buffer of the first. The row type is used for its
    /// schema of two columns named "same".
    /// </summary>
    [Fact]
    public void Buffer_of_a_column_with_the_same_name_is_reported_with_both_indexes()
    {
        var pool = new BufferPool();
        var real = new ColumnBufferFactory(new ParquetEncoderFactory());
        ColumnBuffer? first = null;
        var factory = new FakeColumnBufferFactory((column, pages, bufferPool) => first ??= real.Create(column, pages, bufferPool));

        var error = Assert.Throws<InvalidOperationException>(
            () => new ParquetWriter<long>(new RecordingDestination(), FaultyShredder.SkippingSecondOfTheSameName, pool, factory));

        Assert.StartsWith(
            "The column buffer factory returned a buffer of column 'same' at index 0 for column 'same' at index 1.",
            error.Message,
            StringComparison.Ordinal);
        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// A buffer made for a column of another schema is refused, even where
    /// that column has the same name, type, and index. The error says that
    /// the buffer must be made for the column object the factory is given.
    /// </summary>
    [Fact]
    public void Buffer_of_a_column_of_another_schema_is_reported()
    {
        var pool = new BufferPool();
        var real = new ColumnBufferFactory(new ParquetEncoderFactory());
        var otherSchema = FaultyShredder.Throwing.Schema;
        var factory = new FakeColumnBufferFactory((column, pages, bufferPool) =>
            real.Create(otherSchema.Columns[column.Index!.Value], pages, bufferPool));

        var error = Assert.Throws<InvalidOperationException>(
            () => new ParquetWriter<long>(new RecordingDestination(), FaultyShredder.SkippingSecondColumn, pool, factory));

        Assert.Equal(
            "The column buffer factory returned a buffer of column 'first' at index 0 for column 'first' at index 0. " +
            "A buffer must be created for the column object the factory is given, which is the schema's copy.",
            error.Message);
        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// When two columns have the same name and the second is missing a
    /// value, the error gives the index of the second. The shredder appends
    /// the bad value to the first column only.
    /// </summary>
    [Fact]
    public async Task Column_with_a_missing_value_is_reported_by_index_when_names_are_the_same()
    {
        using var stream = new MemoryStream();
        await using var writer = ParquetWriter.Create(stream, FaultyShredder.SkippingSecondOfTheSameName);
        writer.Write(FaultyShredder.BadValue);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));

        Assert.Contains("Column 'same' at index 1 has 0 values for 1 rows.", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A column buffer factory that sends a column's pages to memory other
    /// than the memory it was given is reported on completion, and nothing
    /// is written.
    /// </summary>
    [Theory]
    [InlineData("id", 2)]
    [InlineData("flag", 0)]
    public async Task Pages_sent_to_other_memory_are_reported_and_nothing_is_written(string name, int index)
    {
        var pool = new BufferPool();
        using var elsewhere = new SegmentedBuffer(pool);
        var real = new ColumnBufferFactory(new ParquetEncoderFactory());
        var factory = new FakeColumnBufferFactory((column, pages, bufferPool) =>
            real.Create(column, column.Name == name ? elsewhere : pages, bufferPool));
        var destination = new RecordingDestination();
        await using var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo, pool, factory);
        writer.Write(in Row);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));

        Assert.Contains($"Column '{name}' at index {index} has", error.Message, StringComparison.Ordinal);
        Assert.Contains("the writer holds 0", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, destination.Bytes.Length);
        Assert.Throws<InvalidOperationException>(() => writer.Write(in Row));
    }

    /// <summary>
    /// An encoder that writes a page of another size than it said ends the
    /// write, and nothing is written.
    /// </summary>
    [Fact]
    public async Task Encoder_that_writes_a_page_of_the_wrong_size_ends_the_write()
    {
        var pool = new BufferPool();
        var factory = new FakeColumnBufferFactory((column, pages, bufferPool) => column.Type == PhysicalType.Int64
            ? new ColumnBuffer<long>(
                new ColumnChunkWriter<long>(column, pages, new FakeEncoder<long>(encodingId: 99, bytesPerValue: 2, countedBytesPerValue: 3)),
                bufferPool)
            : new ColumnBufferFactory(new ParquetEncoderFactory()).Create(column, pages, bufferPool));
        var destination = new RecordingDestination();
        await using var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo, pool, factory);
        writer.Write(in Row);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));

        Assert.Contains("The encoder of column 'id' at index 2 wrote 2 bytes", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, destination.Bytes.Length);
        Assert.Throws<InvalidOperationException>(() => writer.Write(in Row));
    }

    /// <summary>A writer needs each of the four things it is given.</summary>
    [Fact]
    public void Writer_needs_each_thing_it_is_given()
    {
        var destination = new RecordingDestination();
        var pool = new BufferPool();
        var factory = new ColumnBufferFactory(new ParquetEncoderFactory());
        var rowType = FlatRowShredder.TypeInfo;

        Assert.Throws<ArgumentNullException>(() => new ParquetWriter<FlatRow>(null!, rowType, pool, factory));
        Assert.Throws<ArgumentNullException>(() => new ParquetWriter<FlatRow>(destination, null!, pool, factory));
        Assert.Throws<ArgumentNullException>(() => new ParquetWriter<FlatRow>(destination, rowType, null!, factory));
        Assert.Throws<ArgumentNullException>(() => new ParquetWriter<FlatRow>(destination, rowType, pool, null!));
    }

    /// <summary>A stream that cannot be written to is refused.</summary>
    [Fact]
    public void Stream_that_cannot_be_written_to_is_refused()
    {
        using var stream = new MemoryStream([], writable: false);

        var error = Assert.Throws<ArgumentException>(() => ParquetWriter.Create(stream, FlatRowShredder.TypeInfo));

        Assert.Equal("stream", error.ParamName);
    }

    /// <summary>
    /// The writer needs neither the stream's position nor its length, so a
    /// stream that cannot seek gets the same bytes as one that can.
    /// </summary>
    [Fact]
    public async Task Stream_that_cannot_seek_gets_the_same_file()
    {
        var rows = Enumerable.Repeat(Row, 25_000).ToArray();
        var expected = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);

        using var stream = new ForwardOnlyStream();
        await using (var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo))
        {
            foreach (var row in rows)
            {
                writer.Write(in row);
            }

            await writer.CompleteAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(expected, stream.Written.ToArray());
    }

    /// <summary>
    /// Positions in the footer count from the first byte of the file, and
    /// not from the start of the stream, so a file written after other
    /// bytes in a stream is the same file.
    /// </summary>
    [Fact]
    public async Task Stream_that_already_holds_bytes_gets_the_same_file()
    {
        FlatRow[] rows = [Row, Row];
        var expected = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);

        using var stream = new MemoryStream();
        stream.Write([9, 9, 9]);
        await using (var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo))
        {
            writer.Write(in rows[0]);
            writer.Write(in rows[1]);
            await writer.CompleteAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(expected, stream.ToArray()[3..]);
    }

    /// <summary>
    /// A completion that is cancelled leaves the writer unusable, because
    /// part of the file may have reached the stream.
    /// </summary>
    [Fact]
    public async Task Cancelled_completion_ends_the_write()
    {
        using var stream = new MemoryStream();
        await using var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo);
        writer.Write(in Row);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await writer.CompleteAsync(cancelled.Token));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));
        Assert.Contains("earlier call failed", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A completed writer has sent the whole file to its destination,
    /// completed it once, and disposed it once. It has not told it to give
    /// up.
    /// </summary>
    [Fact]
    public async Task Completed_writer_completes_and_disposes_the_destination_once()
    {
        FlatRow[] rows = [Row, Row];
        var expected = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);

        var destination = new RecordingDestination();
        var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo);
        writer.Write(in rows[0]);
        writer.Write(in rows[1]);
        Assert.Empty(destination.Calls);

        await writer.CompleteAsync(TestContext.Current.CancellationToken);
        await writer.DisposeAsync();
        await writer.DisposeAsync();

        // The magic bytes, the five columns, and the footer.
        Assert.Equal([.. Enumerable.Repeat("write", 7), "complete", "dispose"], destination.Calls);
        Assert.Equal(expected, destination.Bytes.ToArray());
    }

    /// <summary>
    /// A writer that is disposed before it is completed tells its
    /// destination to give up, once, and then disposes it.
    /// </summary>
    [Fact]
    public async Task Writer_that_is_not_completed_tells_the_destination_to_give_up_once()
    {
        var destination = new RecordingDestination();
        var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo);
        writer.Write(in Row);

        await writer.DisposeAsync();
        await writer.DisposeAsync();

        Assert.Equal(["abort", "dispose"], destination.Calls);
    }

    /// <summary>
    /// When the destination fails partway through the file, the error
    /// reaches the caller, the writer refuses further calls, and disposing
    /// it tells the destination to give up.
    /// </summary>
    [Fact]
    public async Task Failure_of_the_destination_ends_the_write()
    {
        var destination = new RecordingDestination { FailOnWrite = 3 };
        var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo);
        writer.Write(in Row);

        await Assert.ThrowsAsync<IOException>(async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));

        Assert.Throws<InvalidOperationException>(() => writer.Write(in Row));
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));
        await writer.DisposeAsync();
        Assert.Equal(["write", "write", "write", "abort", "dispose"], destination.Calls);
    }

    /// <summary>
    /// While <see cref="ParquetWriter{T}.CompleteAsync"/> is still running,
    /// a row is refused and so is a second completion, and the file holds
    /// the rows written before it started.
    /// </summary>
    [Fact]
    public async Task Calls_during_completion_are_refused()
    {
        FlatRow[] rows = [Row, Row];
        var expected = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);
        var destination = new RecordingDestination { HoldOnWrite = 2 };
        await using var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo);
        writer.Write(in rows[0]);
        writer.Write(in rows[1]);

        var completion = writer.CompleteAsync(TestContext.Current.CancellationToken).AsTask();
        Assert.False(completion.IsCompleted);

        var writeError = Assert.Throws<InvalidOperationException>(() => writer.Write(in Row));
        var completeError = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));
        Assert.Contains("being completed", writeError.Message, StringComparison.Ordinal);
        Assert.Contains("being completed", completeError.Message, StringComparison.Ordinal);

        destination.Held.SetResult();
        await completion;
        Assert.Equal(expected, destination.Bytes.ToArray());
    }

    /// <summary>
    /// Disposing a writer while
    /// <see cref="ParquetWriter{T}.CompleteAsync"/> is still running waits
    /// for it to end. Until then the memory the file is being written from
    /// stays rented, and the file is whole.
    /// </summary>
    [Fact]
    public async Task Disposing_during_completion_leaves_the_file_whole()
    {
        var rows = Enumerable.Repeat(Row, 30_000).ToArray();
        var expected = await ParsedFile.WriteAsync(FlatRowShredder.TypeInfo, rows, TestContext.Current.CancellationToken);
        var pool = new BufferPool();
        var destination = new RecordingDestination { HoldOnWrite = 2 };
        var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo, pool);
        foreach (var row in rows)
        {
            writer.Write(in row);
        }

        var completion = writer.CompleteAsync(TestContext.Current.CancellationToken).AsTask();
        var rented = pool.RentedBytes;
        var dispose = writer.DisposeAsync().AsTask();

        Assert.False(completion.IsCompleted);
        Assert.False(dispose.IsCompleted);
        Assert.Equal(rented, pool.RentedBytes);
        Assert.Equal(["write", "write"], destination.Calls);
        Assert.Throws<ObjectDisposedException>(() => writer.Write(in Row));

        destination.Held.SetResult();
        await completion;
        await dispose;

        Assert.Equal(0, pool.RentedBytes);
        Assert.Equal([.. Enumerable.Repeat("write", 7), "complete", "dispose"], destination.Calls);
        Assert.Equal(expected, destination.Bytes.ToArray());
    }

    /// <summary>
    /// A writer that is disposed while
    /// <see cref="ParquetWriter{T}.CompleteAsync"/> is still running, and
    /// whose completion then fails, tells the destination to give up and
    /// releases its memory.
    /// </summary>
    [Fact]
    public async Task Disposing_during_a_completion_that_fails_tells_the_destination_to_give_up()
    {
        var pool = new BufferPool();
        var destination = new RecordingDestination { HoldOnWrite = 2, FailOnWrite = 3 };
        var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo, pool);
        writer.Write(in Row);

        var completion = writer.CompleteAsync(TestContext.Current.CancellationToken).AsTask();
        var dispose = writer.DisposeAsync().AsTask();
        destination.Held.SetResult();

        await Assert.ThrowsAsync<IOException>(() => completion);
        await dispose;
        Assert.Equal(0, pool.RentedBytes);
        Assert.Equal(["write", "write", "write", "abort", "dispose"], destination.Calls);
    }

    /// <summary>
    /// When a completion fails and the destination then fails to give up,
    /// <see cref="ParquetWriter{T}.CompleteAsync"/> raises the first error
    /// and <see cref="ParquetWriter{T}.DisposeAsync"/> the second. The
    /// destination is still disposed and the memory released. This holds
    /// whether the writer is disposed after the completion or during it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_call_raises_its_own_error_when_the_destination_cannot_give_up(bool disposeDuringCompletion)
    {
        var pool = new BufferPool();
        var destination = new RecordingDestination { HoldOnWrite = 2, FailOnWrite = 3, FailOnAbort = true };
        var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo, pool);
        writer.Write(in Row);

        var completion = writer.CompleteAsync(TestContext.Current.CancellationToken).AsTask();
        Task dispose;
        if (disposeDuringCompletion)
        {
            dispose = writer.DisposeAsync().AsTask();
            destination.Held.SetResult();
        }
        else
        {
            destination.Held.SetResult();
            await Assert.ThrowsAsync<IOException>(() => completion);
            dispose = writer.DisposeAsync().AsTask();
        }

        await Assert.ThrowsAsync<IOException>(() => completion);
        var disposeError = await Assert.ThrowsAsync<InvalidOperationException>(() => dispose);
        Assert.Equal("The destination could not give up.", disposeError.Message);
        Assert.Equal(0, pool.RentedBytes);
        Assert.Equal(["write", "write", "write", "abort", "dispose"], destination.Calls);
    }

    /// <summary>
    /// Every array the writer rents is returned when it is disposed,
    /// whether it was completed, abandoned, or failed.
    /// </summary>
    [Theory]
    [InlineData("completed")]
    [InlineData("not completed")]
    [InlineData("shredder failed")]
    [InlineData("destination failed")]
    [InlineData("cancelled")]
    public async Task Disposing_returns_every_array(string path)
    {
        var pool = new BufferPool();
        var destination = new RecordingDestination { FailOnWrite = path == "destination failed" ? 3 : 0 };
        var writer = new ParquetWriter<long>(destination, FaultyShredder.Throwing, pool);
        for (var row = 0; row < 50_000; row++)
        {
            writer.Write(row);
        }

        Assert.True(pool.RentedBytes > 2 * 50_000 * sizeof(long));
        using var cancelled = new CancellationTokenSource();
        switch (path)
        {
            case "completed":
                await writer.CompleteAsync(TestContext.Current.CancellationToken);
                break;
            case "shredder failed":
                Assert.Throws<FormatException>(() => writer.Write(FaultyShredder.BadValue));
                break;
            case "destination failed":
                await Assert.ThrowsAsync<IOException>(async () => await writer.CompleteAsync(TestContext.Current.CancellationToken));
                break;
            case "cancelled":
                destination.CancelOnWrite = (3, cancelled);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await writer.CompleteAsync(cancelled.Token));
                break;
        }

        await writer.DisposeAsync();

        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// A writer whose shredder cannot be created returns the arrays it had
    /// rented by then.
    /// </summary>
    [Fact]
    public void Failed_creation_returns_every_array()
    {
        var pool = new BufferPool();
        var rowType = new RowTypeInfo<long>(
            new ParquetSchema([new ColumnSchema("id", PhysicalType.Int64)]),
            buffers =>
            {
                Assert.True(pool.RentedBytes > 0);
                throw new FormatException("The shredder cannot be created.");
            });

        Assert.Throws<FormatException>(() => new ParquetWriter<long>(new RecordingDestination(), rowType, pool));

        Assert.Equal(0, pool.RentedBytes);
    }

    /// <summary>
    /// The memory that holds a column's pages is returned after the
    /// destination has been given them, and not before, and before the
    /// writer is disposed.
    /// </summary>
    [Fact]
    public async Task Pages_are_released_after_they_are_written_and_not_before()
    {
        var pool = new BufferPool();
        var destination = new RecordingDestination { Pool = pool };
        await using var writer = new ParquetWriter<FlatRow>(destination, FlatRowShredder.TypeInfo, pool);
        for (var row = 0; row < 100_000; row++)
        {
            writer.Write(in Row);
        }

        var before = pool.RentedBytes;
        await writer.CompleteAsync(TestContext.Current.CancellationToken);

        // What is still rented now is the column buffers.
        var columnBuffers = pool.RentedBytes;
        var file = ParsedFile.Parse(destination.Bytes.ToArray());
        var pageBytes = file.FooterStart - 4;
        Assert.True(before - columnBuffers >= pageBytes, $"{before - columnBuffers} bytes were released for {pageBytes} bytes of pages.");

        // Writes 2 to 6 are the five columns. When a column is written, its
        // pages and those of the columns after it are still rented.
        for (var write = 1; write <= 5; write++)
        {
            var pagesStillToWrite = destination.WriteLengths.Skip(write).Take(6 - write).Sum();
            var pagesRented = destination.RentedAtWrite[write] - columnBuffers;
            Assert.True(pagesRented >= pagesStillToWrite, $"At write {write + 1}, {pagesRented} bytes of pages were rented and {pagesStillToWrite} were still to be written.");
        }
    }

    /// <summary>
    /// A new writer rents room for a few hundred values in each column, and
    /// not for a whole page.
    /// </summary>
    [Fact]
    public async Task New_writer_rents_little_for_each_column()
    {
        const int Columns = 1000;
        var pool = new BufferPool();

        await using var writer = new ParquetWriter<long>(new RecordingDestination(), WideRowShredder.TypeInfo(Columns), pool);

        // Room for 256 values of 8 bytes in each of the 1,000 columns.
        Assert.Equal(2_048_000, pool.RentedBytes);
    }

    /// <summary>
    /// Adding a row allocates nothing while the row's values fit in the
    /// page being filled.
    /// </summary>
    [Fact]
    public async Task Write_allocates_nothing_within_a_page()
    {
        using var stream = new MemoryStream();
        await using var writer = ParquetWriter.Create(stream, FlatRowShredder.TypeInfo);

        // The first page, during which the column buffers grow to their
        // full size, and the start of the second.
        for (var row = 0; row < 20_100; row++)
        {
            writer.Write(in Row);
        }

        // The smallest of several measurements is used, because a garbage
        // collection caused by another thread can add to the count.
        var allocated = long.MaxValue;
        for (var measurement = 0; measurement < 5; measurement++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var row = 0; row < 3_000; row++)
            {
                writer.Write(in Row);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
    }

    /// <summary>
    /// Two shredders for a row of one <see cref="long"/> and two columns,
    /// each with a fault.
    /// </summary>
    private sealed class FaultyShredder : RowShredder<long>
    {
        /// <summary>The row value that triggers the fault.</summary>
        public const long BadValue = -1;

        private readonly ColumnBuffer<long> _first;
        private readonly ColumnBuffer<long> _second;
        private readonly bool _throws;

        private FaultyShredder(ColumnBuffers buffers, bool throws)
        {
            _first = buffers.Get<long>(0);
            _second = buffers.Get<long>(1);
            _throws = throws;
        }

        /// <summary>
        /// Raises an error for the bad value after appending to the first
        /// column.
        /// </summary>
        public static RowTypeInfo<long> Throwing { get; } = new(TwoColumns(), buffers => new FaultyShredder(buffers, throws: true));

        /// <summary>
        /// Appends the bad value to the first column and not to the second.
        /// </summary>
        public static RowTypeInfo<long> SkippingSecondColumn { get; } = new(TwoColumns(), buffers => new FaultyShredder(buffers, throws: false));

        /// <summary>
        /// The same as <see cref="SkippingSecondColumn"/>, with both columns
        /// named "same".
        /// </summary>
        public static RowTypeInfo<long> SkippingSecondOfTheSameName { get; } = new(
            new ParquetSchema(
                [new ColumnSchema("same", PhysicalType.Int64), new ColumnSchema("same", PhysicalType.Int64)],
                allowDuplicateNames: true),
            buffers => new FaultyShredder(buffers, throws: false));

        public override void Shred(in long row)
        {
            _first.Append(row);
            if (row == BadValue)
            {
                if (_throws)
                {
                    throw new FormatException("The value cannot be written.");
                }

                return;
            }

            _second.Append(row);
        }

        private static ParquetSchema TwoColumns() =>
            new([new ColumnSchema("first", PhysicalType.Int64), new ColumnSchema("second", PhysicalType.Int64)]);
    }

    /// <summary>
    /// A destination that records the calls made to it and keeps a copy of
    /// the bytes it is given.
    /// </summary>
    private sealed class RecordingDestination : ISequentialDestination
    {
        /// <summary>The calls, in order.</summary>
        public List<string> Calls { get; } = [];

        /// <summary>The bytes of every write.</summary>
        public MemoryStream Bytes { get; } = new();

        /// <summary>The size of each write, in order.</summary>
        public List<long> WriteLengths { get; } = [];

        /// <summary>
        /// What <see cref="Pool"/> had rented when each write arrived.
        /// </summary>
        public List<long> RentedAtWrite { get; } = [];

        /// <summary>The pool of the writer under test.</summary>
        public BufferPool? Pool { get; init; }

        /// <summary>The number of the write that fails, counting from 1.</summary>
        public int FailOnWrite { get; init; }

        /// <summary>Whether <see cref="AbortAsync"/> fails.</summary>
        public bool FailOnAbort { get; init; }

        /// <summary>
        /// The number of the write that does not go on until
        /// <see cref="Held"/> is completed, counting from 1.
        /// </summary>
        public int HoldOnWrite { get; init; }

        /// <summary>Lets the held write go on.</summary>
        public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// The number of a write, counting from 1, and a token source that
        /// is cancelled when that write arrives.
        /// </summary>
        public (int Write, CancellationTokenSource Source)? CancelOnWrite { get; set; }

        public async ValueTask WriteAsync(ReadOnlySequence<byte> data, CancellationToken cancellationToken)
        {
            Calls.Add("write");
            WriteLengths.Add(data.Length);
            RentedAtWrite.Add(Pool?.RentedBytes ?? 0);
            var number = Calls.Count;
            if (number == HoldOnWrite)
            {
                await Held.Task;
            }

            if (number == FailOnWrite)
            {
                throw new IOException("The destination failed.");
            }

            if (CancelOnWrite is { } cancel && number == cancel.Write)
            {
                await cancel.Source.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            // Copied only now, so that a held write sees whatever the
            // memory holds when it goes on.
            foreach (var segment in data)
            {
                Bytes.Write(segment.Span);
            }
        }

        public ValueTask CompleteAsync(CancellationToken cancellationToken)
        {
            Calls.Add("complete");
            return ValueTask.CompletedTask;
        }

        public ValueTask AbortAsync()
        {
            Calls.Add("abort");
            return FailOnAbort
                ? ValueTask.FromException(new InvalidOperationException("The destination could not give up."))
                : ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Calls.Add("dispose");
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// A stream in memory that records flushes and disposal.
    /// </summary>
    private sealed class TrackingStream : MemoryStream
    {
        public int Flushes { get; private set; }

        public bool Disposed { get; private set; }

        public override void Flush()
        {
            Flushes++;
            base.Flush();
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            Flushes++;
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// A stream that can only be written to, front to back. Asking for its
    /// position or length, seeking, and reading all raise an error.
    /// </summary>
    private sealed class ForwardOnlyStream : Stream
    {
        /// <summary>The bytes written.</summary>
        public MemoryStream Written { get; } = new();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Written.Write(buffer, offset, count);
    }
}
