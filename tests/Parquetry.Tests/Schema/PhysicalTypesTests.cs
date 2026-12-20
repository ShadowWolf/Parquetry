using Parquetry.Schema;
using Xunit;

namespace Parquetry.Tests.Schema;

/// <summary>
/// Checks the lookup from a .NET type to the Parquet type that stores it.
/// </summary>
public class PhysicalTypesTests
{
    /// <summary>Each of the five column types has its Parquet type.</summary>
    [Fact]
    public void Column_types_have_their_parquet_types()
    {
        Assert.Equal(PhysicalType.Boolean, PhysicalTypes.Of<bool>());
        Assert.Equal(PhysicalType.Int32, PhysicalTypes.Of<int>());
        Assert.Equal(PhysicalType.Int64, PhysicalTypes.Of<long>());
        Assert.Equal(PhysicalType.Float, PhysicalTypes.Of<float>());
        Assert.Equal(PhysicalType.Double, PhysicalTypes.Of<double>());
    }

    /// <summary>
    /// A type that has the size of a column type, or is an enum over one,
    /// is refused.
    /// </summary>
    [Fact]
    public void Types_that_resemble_a_column_type_are_refused()
    {
        Assert.Throws<NotSupportedException>(() => PhysicalTypes.Of<uint>());
        Assert.Throws<NotSupportedException>(() => PhysicalTypes.Of<ulong>());
        Assert.Throws<NotSupportedException>(() => PhysicalTypes.Of<nint>());
        Assert.Throws<NotSupportedException>(() => PhysicalTypes.Of<byte>());
        Assert.Throws<NotSupportedException>(() => PhysicalTypes.Of<DayOfWeek>());
        Assert.Throws<NotSupportedException>(() => PhysicalTypes.Of<LongEnum>());
    }

    /// <summary>The lookup allocates nothing.</summary>
    [Fact]
    public void Lookup_allocates_nothing()
    {
        // The smallest of several measurements is used, because a garbage
        // collection caused by another thread can add to the count.
        var allocated = long.MaxValue;
        var sum = 0;
        for (var measurement = 0; measurement < 5; measurement++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var call = 0; call < 1_000; call++)
            {
                sum += (int)PhysicalTypes.Of<bool>();
                sum += (int)PhysicalTypes.Of<int>();
                sum += (int)PhysicalTypes.Of<long>();
                sum += (int)PhysicalTypes.Of<float>();
                sum += (int)PhysicalTypes.Of<double>();
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, allocated);
        Assert.Equal(5 * 1_000 * 12, sum);
    }

    private enum LongEnum : long
    {
        None,
    }
}
