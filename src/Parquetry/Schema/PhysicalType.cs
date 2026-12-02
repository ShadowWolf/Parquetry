namespace Parquetry.Schema;

/// <summary>
/// The Parquet types a column's values are stored as. The numbers are the
/// ones the format gives them.
/// </summary>
internal enum PhysicalType
{
    /// <summary>True or false, one bit each.</summary>
    Boolean = 0,

    /// <summary>A signed 32-bit integer.</summary>
    Int32 = 1,

    /// <summary>A signed 64-bit integer.</summary>
    Int64 = 2,

    /// <summary>A 32-bit floating-point number.</summary>
    Float = 4,

    /// <summary>A 64-bit floating-point number.</summary>
    Double = 5,
}

/// <summary>
/// The .NET type that holds the values of each <see cref="PhysicalType"/>.
/// </summary>
internal static class PhysicalTypes
{
    /// <summary>
    /// Returns the Parquet type that stores values of
    /// <typeparamref name="TValue"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// No Parquet type stores <typeparamref name="TValue"/> as it is.
    /// </exception>
    public static PhysicalType Of<TValue>()
        where TValue : unmanaged
    {
        // The runtime does not box the value to match it.
        return default(TValue) switch
        {
            bool => PhysicalType.Boolean,
            int => PhysicalType.Int32,
            long => PhysicalType.Int64,
            float => PhysicalType.Float,
            double => PhysicalType.Double,
            _ => throw new NotSupportedException($"Values of type {typeof(TValue)} cannot be stored in a column."),
        };
    }
}
