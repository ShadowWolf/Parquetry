using Parquetry.Schema;

namespace Parquetry.ParquetEncoding;

/// <summary>
/// Chooses PLAIN for every column, the only encoding built so far. Each
/// column gets an encoder of its own.
/// </summary>
internal sealed class ParquetEncoderFactory : IParquetEncoderFactory
{
    /// <inheritdoc />
    public IParquetEncoder<TValue> Create<TValue>(ColumnSchema column)
        where TValue : unmanaged
    {
        ArgumentNullException.ThrowIfNull(column);
        if (PhysicalTypes.Of<TValue>() != column.Type)
        {
            throw new ArgumentException(
                $"Column {column.Describe()} stores {column.Type} values, not {typeof(TValue).Name} values.",
                nameof(column));
        }

        return new PlainEncoder<TValue>();
    }
}
