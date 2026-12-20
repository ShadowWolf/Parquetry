using Parquetry.Schema;
using Xunit;

namespace Parquetry.Tests.Schema;

/// <summary>
/// Checks what a schema refuses and what it keeps of its columns.
/// </summary>
public class ParquetSchemaTests
{
    /// <summary>A schema with no columns is refused.</summary>
    [Fact]
    public void Schema_needs_a_column()
    {
        Assert.Throws<ArgumentException>(() => new ParquetSchema([]));
    }

    /// <summary>
    /// A column that is null is refused, and the error gives its index.
    /// The null is between two columns, so its index is neither the first
    /// nor the last.
    /// </summary>
    [Fact]
    public void Column_that_is_null_is_refused()
    {
        var error = Assert.Throws<ArgumentException>(
            () => new ParquetSchema([new ColumnSchema("id", PhysicalType.Int32), null!, new ColumnSchema("x", PhysicalType.Int32)]));

        Assert.Equal("columns", error.ParamName);
        Assert.Contains("The column at index 1 is null.", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two columns with the same name are refused when the schema is not
    /// told to allow them. The error gives the name, the index of both
    /// columns, and the parameter that allows them.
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
        Assert.Contains("The columns at index 1 and index 3 are both named 'id'.", error.Message, StringComparison.Ordinal);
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
    /// name, in the order given, each with its own index.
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

        Assert.Equal(["id", "other", "id"], schema.Columns.Select(column => column.Name));
        Assert.Equal([PhysicalType.Int32, PhysicalType.Int32, PhysicalType.Int64], schema.Columns.Select(column => column.Type));
        Assert.Equal([0, 1, 2], schema.Columns.Select(column => column.Index));
        Assert.Equal(["'id' at index 0", "'other' at index 1", "'id' at index 2"], schema.Columns.Select(column => column.Describe()));
    }

    /// <summary>
    /// A column that is not in a schema has no index and is described by
    /// its name. A schema keeps a copy that has the index, and leaves the
    /// column it was given as it was. The name has a character outside
    /// ASCII, to show that the copy has the name's UTF-8 form.
    /// </summary>
    [Fact]
    public void Schema_keeps_a_copy_of_each_column_with_its_index()
    {
        var given = new ColumnSchema("Zoë", PhysicalType.Int64);

        var schema = new ParquetSchema([new ColumnSchema("first", PhysicalType.Int32), given]);

        var kept = schema.Columns[1];
        Assert.NotSame(given, kept);
        Assert.Null(given.Index);
        Assert.Equal("'Zoë'", given.Describe());
        Assert.Equal(1, kept.Index);
        Assert.Equal("'Zoë' at index 1", kept.Describe());
        Assert.Equal("Zoë", kept.Name);
        Assert.Equal(PhysicalType.Int64, kept.Type);
        Assert.Equal("5A6FC3AB", Convert.ToHexString(kept.NameUtf8));
    }

    /// <summary>
    /// A schema gives a column the index of its position, whether the
    /// column is given twice or comes from another schema. The other
    /// schema's column keeps its index, and no two schemas share a column
    /// object, even where the index is the same.
    /// </summary>
    [Fact]
    public void Column_given_again_gets_the_index_of_each_position()
    {
        var given = new ColumnSchema("same", PhysicalType.Int32);
        var twice = new ParquetSchema([given, given], allowDuplicateNames: true);

        var moved = new ParquetSchema([new ColumnSchema("first", PhysicalType.Int32), new ColumnSchema("x", PhysicalType.Int32), twice.Columns[0]]);
        var again = new ParquetSchema(twice.Columns, allowDuplicateNames: true);

        Assert.NotSame(twice.Columns[0], twice.Columns[1]);
        Assert.Equal([0, 1], twice.Columns.Select(column => column.Index));
        Assert.Equal(2, moved.Columns[2].Index);
        Assert.Equal(0, twice.Columns[0].Index);
        Assert.Equal([0, 1], again.Columns.Select(column => column.Index));
        Assert.NotSame(twice.Columns[0], again.Columns[0]);
        Assert.NotSame(twice.Columns[1], again.Columns[1]);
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

    /// <summary>
    /// A number that is not a Parquet type is refused, and the error gives
    /// the column's name and the number.
    /// </summary>
    [Fact]
    public void Type_that_is_not_defined_is_refused()
    {
        var error = Assert.Throws<ArgumentException>(() => new ColumnSchema("x", (PhysicalType)3));

        Assert.Equal("type", error.ParamName);
        Assert.Contains("The type of column 'x' is 3, which is not a Parquet type.", error.Message, StringComparison.Ordinal);
    }
}
