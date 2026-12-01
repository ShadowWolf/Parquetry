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
        if (typeof(TValue) == typeof(bool))
        {
            return PhysicalType.Boolean;
        }

        if (typeof(TValue) == typeof(int))
        {
            return PhysicalType.Int32;
        }

        if (typeof(TValue) == typeof(long))
        {
            return PhysicalType.Int64;
        }

        if (typeof(TValue) == typeof(float))
        {
            return PhysicalType.Float;
        }

        if (typeof(TValue) == typeof(double))
        {
            return PhysicalType.Double;
        }

        throw new NotSupportedException($"Values of type {typeof(TValue)} cannot be stored in a column.");
    }
}
