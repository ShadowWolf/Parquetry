using Parquetry.Schema;
using Xunit;

namespace Parquetry.Tests.Schema;

/// <summary>
/// Checks what a schema refuses.
/// </summary>
public class ParquetSchemaTests
{
    /// <summary>A schema with no columns is refused.</summary>
    [Fact]
    public void Schema_needs_a_column()
    {
        Assert.Throws<ArgumentException>(() => new ParquetSchema([]));
    }

    /// <summary>A column that is null is refused.</summary>
    [Fact]
    public void Column_that_is_null_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new ParquetSchema([new ColumnSchema("id", PhysicalType.Int32), null!]));
    }

    /// <summary>
    /// Two columns with the same name are refused when the schema is not
    /// told to allow them. The error names the repeated column and the
    /// parameter that allows it.
    /// </summary>
    [Fact]
    public void Two_columns_with_the_same_name_are_refused()
    {
        var error = Assert.Throws<ArgumentException>(() => new ParquetSchema(
        [
            new ColumnSchema("first", PhysicalType.Int32),
            new ColumnSchema("id", PhysicalType.Int32),
            new ColumnSchema("other", PhysicalType.Int32),
            new ColumnSchema("id", PhysicalType.Int64),
        ]));

        Assert.Equal("columns", error.ParamName);
        Assert.Contains("'id'", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("'first'", error.Message, StringComparison.Ordinal);
        Assert.Contains("allowDuplicateNames", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Names are compared exactly. Names that differ only by case, or that
    /// look the same and are made of different characters, are different
    /// names.
    /// </summary>
    [Fact]
    public void Names_that_differ_in_any_character_are_different_names()
    {
        var byCase = new ParquetSchema([new ColumnSchema("id", PhysicalType.Int32), new ColumnSchema("ID", PhysicalType.Int32)]);
        var byForm = new ParquetSchema([new ColumnSchema("caf\u00E9", PhysicalType.Int32), new ColumnSchema("cafe\u0301", PhysicalType.Int32)]);

        Assert.Equal(2, byCase.Columns.Count);
        Assert.Equal(2, byForm.Columns.Count);
    }

    /// <summary>
    /// A schema that is told to allow columns with the same name still
    /// needs a column, and still refuses a column that is null.
    /// </summary>
    [Fact]
    public void Schema_that_allows_the_same_name_keeps_its_other_checks()
    {
        Assert.Throws<ArgumentException>(() => new ParquetSchema([], allowDuplicateNames: true));
        Assert.Throws<ArgumentException>(() => new ParquetSchema([new ColumnSchema("id", PhysicalType.Int32), null!], allowDuplicateNames: true));
    }

    /// <summary>
    /// A schema that is told to allow them keeps two columns with the same
    /// name, in the order given.
    /// </summary>
    [Fact]
    public void Two_columns_with_the_same_name_are_kept_when_allowed()
    {
        ColumnSchema[] columns =
        [
            new ColumnSchema("id", PhysicalType.Int32),
            new ColumnSchema("other", PhysicalType.Int32),
            new ColumnSchema("id", PhysicalType.Int64),
        ];

        var schema = new ParquetSchema(columns, allowDuplicateNames: true);

        Assert.Equal(columns, schema.Columns);
    }

    /// <summary>
    /// A column name that cannot be written as UTF-8, here half of a
    /// two-unit character, is refused and not changed.
    /// </summary>
    [Fact]
    public void Column_name_that_is_not_valid_text_is_refused()
    {
        var error = Assert.Throws<ArgumentException>(() => new ColumnSchema("bad\uD800name", PhysicalType.Int32));

        Assert.Equal("name", error.ParamName);
    }

    /// <summary>A column name outside ASCII is kept as UTF-8.</summary>
    [Fact]
    public void Column_name_is_held_as_utf8()
    {
        var column = new ColumnSchema("Zoë", PhysicalType.Int32);

        Assert.Equal("5A6FC3AB", Convert.ToHexString(column.NameUtf8));
    }

    /// <summary>A number that is not a Parquet type is refused.</summary>
    [Fact]
    public void Type_that_is_not_defined_is_refused()
    {
        var error = Assert.Throws<ArgumentException>(() => new ColumnSchema("x", (PhysicalType)3));

        Assert.Equal("type", error.ParamName);
    }
}
