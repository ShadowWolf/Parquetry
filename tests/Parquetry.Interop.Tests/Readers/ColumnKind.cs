namespace Parquetry.Interop.Tests.Readers;

/// <summary>
/// The type of a column, under a name that is the same for every reader.
/// Containers/reader_server.py lists the names.
/// </summary>
public enum ColumnKind
{
    /// <summary>A type the reader container has no common name for.</summary>
    Unknown,

    /// <summary>True or false.</summary>
    Bool,

    /// <summary>A signed 32-bit integer.</summary>
    Int32,

    /// <summary>A signed 64-bit integer.</summary>
    Int64,

    /// <summary>A 64-bit floating-point number.</summary>
    Float64,

    /// <summary>A 32-bit floating-point number.</summary>
    Float32,

    /// <summary>Text.</summary>
    String,
}
