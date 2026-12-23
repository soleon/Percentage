using Windows.ApplicationModel;

namespace Percentage.App.Extensions;

/// <summary>MSIX package helpers.</summary>
internal static class PackageExtensions
{
    /// <summary>Whether the app runs from its MSIX package; <c>false</c> for the portable build.</summary>
    internal static bool IsPackaged
    {
        get
        {
            try
            {
                return Package.Current is not null;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <summary>
    ///     Formats a <see cref="PackageVersion" /> as <c>Major.Minor.Build</c> (the Revision component
    ///     is intentionally dropped to match the user-visible store version).
    /// </summary>
    internal static string ToVersionString(this PackageVersion version) =>
        string.Join('.', version.Major, version.Minor, version.Build);
}
