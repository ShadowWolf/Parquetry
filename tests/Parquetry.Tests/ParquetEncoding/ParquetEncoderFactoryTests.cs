using Parquetry.ParquetEncoding;
using Parquetry.Schema;
using Xunit;

namespace Parquetry.Tests.ParquetEncoding;

/// <summary>
/// Checks which encoder the library chooses for a column.
/// </summary>
public class ParquetEncoderFactoryTests
{
    /// <summary>Every column type gets the PLAIN encoder.</summary>
    [Fact]
    public void Every_column_type_gets_the_plain_encoder()
    {
        var factory = new ParquetEncoderFactory();

        Assert.IsType<PlainEncoder<bool>>(factory.Create<bool>(new ColumnSchema("a", PhysicalType.Boolean)));
        Assert.IsType<PlainEncoder<int>>(factory.Create<int>(new ColumnSchema("b", PhysicalType.Int32)));
        Assert.IsType<PlainEncoder<long>>(factory.Create<long>(new ColumnSchema("c", PhysicalType.Int64)));
        Assert.IsType<PlainEncoder<float>>(factory.Create<float>(new ColumnSchema("d", PhysicalType.Float)));
        Assert.IsType<PlainEncoder<double>>(factory.Create<double>(new ColumnSchema("e", PhysicalType.Double)));
    }

    /// <summary>
    /// An encoder for values of one type is not created for a column that
    /// stores another.
    /// </summary>
    [Fact]
    public void Value_type_that_is_not_the_columns_is_refused()
    {
        var factory = new ParquetEncoderFactory();
        var column = new ParquetSchema([new ColumnSchema("first", PhysicalType.Int32), new ColumnSchema("id", PhysicalType.Int64)]).Columns[1];

        var error = Assert.Throws<ArgumentException>(() => factory.Create<int>(column));

        Assert.Equal("column", error.ParamName);
        Assert.Contains("Column 'id' at index 1 stores Int64 values, not Int32 values.", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each call gives a new encoder, so that an encoder can keep what it
    /// knows about one column.
    /// </summary>
    [Fact]
    public void Each_column_gets_an_encoder_of_its_own()
    {
        var factory = new ParquetEncoderFactory();

        var first = factory.Create<int>(new ColumnSchema("a", PhysicalType.Int32));
        var second = factory.Create<int>(new ColumnSchema("b", PhysicalType.Int32));

        Assert.NotSame(first, second);
    }

    /// <summary>A missing column is refused.</summary>
    [Fact]
    public void Missing_column_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => new ParquetEncoderFactory().Create<int>(null!));
    }

    /// <summary>A value type that no column stores is refused.</summary>
    [Fact]
    public void Value_type_that_no_column_stores_is_refused()
    {
        var factory = new ParquetEncoderFactory();

        Assert.Throws<NotSupportedException>(() => factory.Create<short>(new ColumnSchema("id", PhysicalType.Int32)));
    }
}
