using System.Reflection;

namespace Parquetry.Format;

/// <summary>
/// The text a file's footer gives for the program that wrote it.
/// </summary>
internal static class CreatedBy
{
    /// <summary>The text for this build of the library.</summary>
    public static string Value { get; } = Format(InformationalVersion());

    /// <summary>
    /// Builds the text from a version in the form the .NET SDK gives an
    /// assembly: the version number, then "+" and the commit hash when the
    /// SDK knows the commit.
    /// </summary>
    internal static string Format(string informationalVersion)
    {
        var plus = informationalVersion.IndexOf('+');
        return plus < 0
            ? $"Parquetry version {informationalVersion}"
            : $"Parquetry version {informationalVersion[..plus]} (build {informationalVersion[(plus + 1)..]})";
    }

    private static string InformationalVersion()
    {
        var assembly = typeof(CreatedBy).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version!.ToString(3);
    }
}
