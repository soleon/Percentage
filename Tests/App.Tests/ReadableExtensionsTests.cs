using Percentage.App.Extensions;

namespace Percentage.App.Tests;

public sealed class ReadableExtensionsTests
{
    [Fact]
    public void GetReadableTimeSpan_counts_days_as_hours() =>
        Assert.StartsWith("33 ", ReadableExtensions.GetReadableTimeSpan(TimeSpan.FromHours(33)));
}
