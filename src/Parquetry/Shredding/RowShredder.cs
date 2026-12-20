using Parquetry.Schema;

namespace Parquetry.Shredding;

/// <summary>
/// Splits a row into its values and appends each to the buffer of its
/// column.
/// </summary>
internal abstract class RowShredder<T>
{
    /// <summary>Appends one value to every column's buffer.</summary>
    public abstract void Shred(in T row);
}

/// <summary>
/// The column buffers of one writer, from which a shredder takes the buffer
/// for each of its columns.
/// </summary>
internal sealed class ColumnBuffers(ParquetSchema schema, ColumnBuffer[] buffers)
{
    /// <summary>
    /// Returns the buffer of the column at <paramref name="column"/>, an
    /// index into the schema's columns.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The column does not store values of <typeparamref name="TValue"/>.
    /// </exception>
    public ColumnBuffer<TValue> Get<TValue>(int column)
        where TValue : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, buffers.Length);
        return buffers[column] as ColumnBuffer<TValue>
            ?? throw new InvalidOperationException(
                $"Column {schema.Columns[column].Describe()} stores {schema.Columns[column].Type} values, " +
                $"and the shredder asked for a buffer of {typeof(TValue).Name} values.");
    }
}

/// <summary>
/// What a writer needs to know about a row type: its schema, and how to
/// create its shredder.
/// </summary>
internal sealed class RowTypeInfo<T>
{
    private readonly Func<ColumnBuffers, RowShredder<T>> _createShredder;

    /// <summary>Creates the description of a row type.</summary>
    /// <param name="schema">The columns a row is split into.</param>
    /// <param name="createShredder">
    /// Creates a shredder that appends to the buffers it is given.
    /// </param>
    public RowTypeInfo(ParquetSchema schema, Func<ColumnBuffers, RowShredder<T>> createShredder)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(createShredder);
        Schema = schema;
        _createShredder = createShredder;
    }

    /// <summary>The columns a row is split into.</summary>
    public ParquetSchema Schema { get; }

    /// <summary>Creates a shredder that appends to <paramref name="buffers"/>.</summary>
    public RowShredder<T> CreateShredder(ColumnBuffers buffers) =>
        _createShredder(buffers) ?? throw new InvalidOperationException("The row type did not create a shredder.");
}
