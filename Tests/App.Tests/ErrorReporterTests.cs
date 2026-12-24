using System.Text.Json;
using Percentage.App.Services;

namespace Percentage.App.Tests;

public sealed class ErrorReporterTests
{
    private const string Profile = @"D:\Profiles\jo.smith";

    [Theory]
    [InlineData(@"file 'C:\Users\Jo Smith\AppData\Local\user.config'.", @"file '%USERPROFILE%\AppData\Local\user.config'.")]
    [InlineData(@"c:\users\O'Brien\x and C:\Users\JOSMIT~1\y", @"%USERPROFILE%\x and %USERPROFILE%\y")]
    [InlineData("file:///C:/Users/jo/app.dll", "file:///%USERPROFILE%/app.dll")]
    [InlineData(@"d:\profiles\JO.SMITH\x", @"%USERPROFILE%\x")]
    [InlineData(@"C:\Windows\System32\x.dll", @"C:\Windows\System32\x.dll")]
    public void RemoveUserName_replaces_every_profile_folder(string text, string expected) =>
        Assert.Equal(expected, ErrorReporter.RemoveUserName(text, Profile));

    [Fact]
    public void RemoveUserName_accepts_a_missing_profile_folder() =>
        Assert.Equal("text", ErrorReporter.RemoveUserName("text", string.Empty));

    [Fact]
    public void CreateReport_includes_the_type_of_an_object_that_is_not_an_exception() =>
        Assert.Equal("Error type: System.String\r\nfailure", ErrorReporter.CreateReport("failure").Error);

    [Fact]
    public void CreateReport_reports_the_errors_inside_an_aggregate_exception()
    {
        var (first, second) = (new FormatException("first"), new TimeoutException("second"));

        Assert.Equal("System.FormatException: first", GetError(new AggregateException(new AggregateException(first))));
        Assert.Equal("System.FormatException: first\r\n\r\nSystem.TimeoutException: second",
            GetError(new AggregateException(first, second)));
        Assert.StartsWith("System.AggregateException: ", GetError(new AggregateException()));
        // The service needs the code locations.
        Assert.Contains("\r\n   at ", GetError(new AggregateException(Assert.Throws<FormatException>(() => Convert.FromHexString("x")))));

        static string GetError(Exception error) => ErrorReporter.CreateReport(error).Error;
    }

    [Theory]
    [InlineData(@"Access to the path 'C:\App\1ra2wdhl.tmp' is denied.", @"Access to the path 'C:\App\*.tmp' is denied.")]
    [InlineData(@"C:\App\0fz3kq1x.newcfg : not enough space", @"C:\App\*.newcfg : not enough space")]
    public void CreateReport_removes_random_file_names(string text, string expected) =>
        Assert.EndsWith(expected, ErrorReporter.CreateReport(text).Error);

    [Fact]
    public void ToString_shows_every_value_that_is_sent()
    {
        var report = ErrorReporter.CreateReport("failure");
        var sent = JsonSerializer.SerializeToElement(report).EnumerateObject().Select(field => field.Value.GetString()!);
        Assert.All(sent, value => Assert.Contains(value, report.ToString()));
    }
}
