using System.Globalization;
using Xunit;

namespace Parquetry.Tests;

/// <summary>
/// Confirms which .NET runtime the tests ran on.
/// </summary>
public class RuntimeVersionTests
{
    /// <summary>
    /// The name of the environment variable that holds the major version of
    /// the runtime the tests are meant to run on, such as 11.
    /// </summary>
    private const string ExpectedMajorVariable = "PARQUETRY_EXPECTED_RUNTIME_MAJOR";

    /// <summary>
    /// The tests ran on the runtime version that the environment variable
    /// names. If the variable is not set, the test fails on GitHub Actions
    /// and is skipped anywhere else.
    /// </summary>
    [Fact]
    public void Tests_run_on_the_runtime_the_job_asked_for()
    {
        var expected = Environment.GetEnvironmentVariable(ExpectedMajorVariable);
        if (string.IsNullOrEmpty(expected))
        {
            // GitHub Actions sets GITHUB_ACTIONS to "true" in every job.
            Assert.False(
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
                $"{ExpectedMajorVariable} is not set. Every job in the workflow must set it.");
            Assert.Skip($"{ExpectedMajorVariable} is not set.");
        }

        Assert.Equal(expected, Environment.Version.Major.ToString(CultureInfo.InvariantCulture));
    }
}
