using Parquetry.Schema;
using Parquetry.Shredding;

namespace Parquetry.Tests.Shared;

/// <summary>
/// A row with one column of each type the library can write.
/// </summary>
internal readonly record struct FlatRow(bool Flag, int Count, long Id, float Ratio32, double Ratio);

/// <summary>
/// The shredder for <see cref="FlatRow"/>, written by hand.
/// </summary>
internal sealed class FlatRowShredder : RowShredder<FlatRow>
{
    /// <summary>The schema of <see cref="FlatRow"/> and its shredder.</summary>
    public static readonly RowTypeInfo<FlatRow> TypeInfo = new(
        new ParquetSchema(
        [
            new ColumnSchema("flag", PhysicalType.Boolean),
            new ColumnSchema("count", PhysicalType.Int32),
            new ColumnSchema("id", PhysicalType.Int64),
            new ColumnSchema("ratio32", PhysicalType.Float),
            new ColumnSchema("ratio", PhysicalType.Double),
        ]),
        buffers => new FlatRowShredder(buffers));

    private readonly ColumnBuffer<bool> _flag;
    private readonly ColumnBuffer<int> _count;
    private readonly ColumnBuffer<long> _id;
    private readonly ColumnBuffer<float> _ratio32;
    private readonly ColumnBuffer<double> _ratio;

    private FlatRowShredder(ColumnBuffers buffers)
    {
        _flag = buffers.Get<bool>(0);
        _count = buffers.Get<int>(1);
        _id = buffers.Get<long>(2);
        _ratio32 = buffers.Get<float>(3);
        _ratio = buffers.Get<double>(4);
    }

    /// <inheritdoc />
    public override void Shred(in FlatRow row)
    {
        _flag.Append(row.Flag);
        _count.Append(row.Count);
        _id.Append(row.Id);
        _ratio32.Append(row.Ratio32);
        _ratio.Append(row.Ratio);
    }
}
