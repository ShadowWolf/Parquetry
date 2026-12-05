using Parquetry.Format;
using Xunit;

namespace Parquetry.Tests.Format;

/// <summary>
/// Checks the text a file gives for the program that wrote it.
/// </summary>
public class CreatedByTests
{
    /// <summary>
    /// The version and the commit hash are written in the form that readers
    /// built on the Java Parquet library parse.
    /// </summary>
    [Fact]
    public void Has_the_version_and_the_commit_hash()
    {
        Assert.Equal(
            "Parquetry version 1.2.3 (build 0b215e8fb90cfab78d374361c89fd5b32f7c3a99)",
            CreatedBy.Format("1.2.3+0b215e8fb90cfab78d374361c89fd5b32f7c3a99"));
    }

    /// <summary>A build that does not know its commit leaves the hash out.</summary>
    [Fact]
    public void Leaves_the_build_out_when_there_is_no_commit_hash()
    {
        Assert.Equal("Parquetry version 1.2.3", CreatedBy.Format("1.2.3"));
    }

    /// <summary>
    /// The text for this build has the version number set in
    /// src/Directory.Build.props.
    /// </summary>
    [Fact]
    public void Value_has_the_version_of_the_assembly()
    {
        var version = typeof(CreatedBy).Assembly.GetName().Version!.ToString(3);

        Assert.Matches(@"^Parquetry version \d+\.\d+\.\d+( \(build [0-9a-f]{40}\))?$", CreatedBy.Value);
        Assert.StartsWith($"Parquetry version {version}", CreatedBy.Value, StringComparison.Ordinal);
        Assert.NotEqual("1.0.0", version);
    }
}
