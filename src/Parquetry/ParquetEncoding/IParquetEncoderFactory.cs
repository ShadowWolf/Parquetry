using Parquetry.Schema;

namespace Parquetry.ParquetEncoding;

/// <summary>
/// Chooses the encoder for each column.
/// </summary>
internal interface IParquetEncoderFactory
{
    /// <summary>
    /// Creates the encoder for the values of <paramref name="column"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The column does not store values of <typeparamref name="TValue"/>.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// <typeparamref name="TValue"/> is not the type of any column's values.
    /// </exception>
    IParquetEncoder<TValue> Create<TValue>(ColumnSchema column)
        where TValue : unmanaged;
}
