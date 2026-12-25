using System.IO;
using Percentage.App.Services;

namespace Percentage.App.Tests;

public sealed class ErrorReportStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    [Fact]
    public void Load_returns_the_reports_of_an_earlier_run()
    {
        var saved = new ErrorReportStore(_folder).Add(CreateReport("failure"));

        var loaded = Assert.Single(LoadStore().Reports);

        Assert.Equal(saved.Id, loaded.Id);
        Assert.Equal(saved.Report, loaded.Report);
    }

    // The service accepts the same names, in camel case.
    [Fact]
    public void Load_reads_the_file_of_an_older_version()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "saved.json"), """
            {"Version":"2.3.0","Flavour":"store","Arch":"win-x64","Os":"Microsoft Windows 10.0.26100",
            "Runtime":".NET 10.0.1","Language":"de","Error":"failure"}
            """);

        Assert.Equal(new ErrorReport("2.3.0", "store", "win-x64", "Microsoft Windows 10.0.26100", ".NET 10.0.1", "de",
            "failure"), Assert.Single(LoadStore().Reports).Report);
    }

    [Fact]
    public void Remove_deletes_the_saved_report()
    {
        new ErrorReportStore(_folder).Add(CreateReport("failure"));
        var store = LoadStore();

        store.Remove(store.Reports[0]);

        Assert.Empty(store.Reports);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Add_keeps_one_report_of_the_same_error()
    {
        new ErrorReportStore(_folder).Add(CreateReport("failure"));
        var store = LoadStore();

        store.Add(CreateReport("failure"));

        Assert.Single(store.Reports);
    }

    [Fact]
    public void Add_removes_the_oldest_report_over_the_limit()
    {
        var store = new ErrorReportStore(_folder);
        for (var i = 0; i <= ErrorReportStore.MaxCount; i++)
        {
            store.Add(CreateReport($"failure {i}"));
        }

        Assert.Equal(ErrorReportStore.MaxCount, store.Reports.Count);
        Assert.Equal($"failure {ErrorReportStore.MaxCount}", store.Reports[0].Title);
        Assert.DoesNotContain(store.Reports, report => report.Title == "failure 0");
        Assert.Equal(ErrorReportStore.MaxCount, Directory.GetFiles(_folder).Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"Version\":\"1\"")]
    [InlineData("{\"Version\":\"1\"}")]
    public void Load_deletes_a_damaged_file(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "damaged.json"), content);

        Assert.Empty(LoadStore().Reports);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Add_keeps_the_report_in_memory_when_the_folder_cannot_be_created()
    {
        File.WriteAllText(_folder, string.Empty);
        try
        {
            var store = new ErrorReportStore(_folder);
            store.Add(CreateReport("failure"));
            Assert.Single(store.Reports);
        }
        finally
        {
            File.Delete(_folder);
        }
    }

    [Fact]
    public async Task SendAsync_removes_only_the_reports_that_the_service_accepted()
    {
        var store = new ErrorReportStore(_folder);
        var (refused, sent) = (store.Add(CreateReport("refused")), store.Add(CreateReport("sent")));

        Assert.False(await ErrorReporter.SendAsync([refused, sent], store,
            report => Task.FromResult<bool?>(report.Error == "sent")));

        Assert.Equal([refused], store.Reports);
    }

    [Fact]
    public async Task SendAsync_stops_when_the_service_cannot_be_reached()
    {
        var store = new ErrorReportStore(_folder);
        var calls = 0;

        Assert.False(await ErrorReporter.SendAsync([store.Add(CreateReport("1")), store.Add(CreateReport("2"))], store, _ =>
        {
            calls++;
            return Task.FromResult<bool?>(null);
        }));

        Assert.Equal(1, calls);
        Assert.Equal(2, store.Reports.Count);
    }

    [Fact]
    public async Task SendAsync_skips_a_report_that_the_user_deletes_meanwhile()
    {
        var store = new ErrorReportStore(_folder);
        var (first, second) = (store.Add(CreateReport("first")), store.Add(CreateReport("second")));
        List<string> posted = [];

        Assert.True(await ErrorReporter.SendAsync([first, second], store, report =>
        {
            posted.Add(report.Error);
            store.Remove(second);
            return Task.FromResult<bool?>(true);
        }));

        Assert.Equal(["first"], posted);
        Assert.Empty(store.Reports);
    }

    private static ErrorReport CreateReport(string error) => ErrorReporter.CreateReport("x") with { Error = error };

    private ErrorReportStore LoadStore()
    {
        var store = new ErrorReportStore(_folder);
        store.Load();
        return store;
    }
}
