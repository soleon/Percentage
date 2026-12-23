using Percentage.App.Extensions;

namespace Percentage.App.Tests;

public sealed class PackageExtensionsTests
{
    [Fact]
    public void IsPackaged_is_false_without_package_identity() => Assert.False(PackageExtensions.IsPackaged);
}
