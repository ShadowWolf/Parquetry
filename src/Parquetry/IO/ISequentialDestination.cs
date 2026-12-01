using System.Buffers;

namespace Parquetry.IO;

/// <summary>
/// A place a file's bytes go that accepts them in file order.
/// </summary>
internal interface ISequentialDestination : IAsyncDisposable
{
    /// <summary>
    /// Appends bytes to the file. The destination must not use
    /// <paramref name="data"/> after the returned task completes.
    /// </summary>
    ValueTask WriteAsync(ReadOnlySequence<byte> data, CancellationToken cancellationToken);

    /// <summary>Finishes the file. No bytes follow.</summary>
    ValueTask CompleteAsync(CancellationToken cancellationToken);

    /// <summary>Gives up on a file that was not completed.</summary>
    ValueTask AbortAsync();
}

/// <summary>
/// Writes a file to a stream the caller owns. The stream is left open.
/// </summary>
internal sealed class StreamDestination(Stream stream) : ISequentialDestination
{
    /// <inheritdoc />
    public async ValueTask WriteAsync(ReadOnlySequence<byte> data, CancellationToken cancellationToken)
    {
        foreach (var segment in data)
        {
            await stream.WriteAsync(segment, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Flushes the stream.</summary>
    public async ValueTask CompleteAsync(CancellationToken cancellationToken) =>
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Does nothing. Bytes already written stay in the stream.</summary>
    public ValueTask AbortAsync() => ValueTask.CompletedTask;

    /// <summary>Does nothing. The caller closes the stream.</summary>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
