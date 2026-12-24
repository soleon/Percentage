using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Percentage.App.Services;

/// <summary>
///     Keeps unsent error reports in memory and as one file each in <paramref name="folder" />, so that they
///     survive a crash. When the disk cannot be used, the reports of this run are still available.
/// </summary>
internal sealed class ErrorReportStore(string folder)
{
    /// <summary>The service accepts this many reports a minute from one address, so all can be sent at once.</summary>
    internal const int MaxCount = 10;

    // A file that lacks a value counts as damaged.
    private static readonly JsonSerializerOptions JsonOptions = new()
        { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    private readonly Lock _lock = new();

    // The newest report comes first.
    private readonly List<PendingErrorReport> _reports = [];

    /// <summary>Raised on any thread.</summary>
    internal event Action? Changed;

    internal IReadOnlyList<PendingErrorReport> Reports
    {
        get
        {
            lock (_lock)
            {
                return [.. _reports];
            }
        }
    }

    /// <summary>Adds the reports of earlier runs.</summary>
    internal void Load()
    {
        lock (_lock)
        {
            // Inside the lock, so that a report that is sent in the meantime does not come back.
            var saved = ReadFiles();
            if (saved.Count == 0)
            {
                return;
            }

            _reports.AddRange(saved.ExceptBy(_reports.Select(report => report.Id), report => report.Id)
                .OrderByDescending(report => report.Time));
            RemoveOldest();
        }

        Changed?.Invoke();
    }

    /// <summary>Saves the report, or returns the saved one when the same error is already waiting.</summary>
    internal PendingErrorReport Add(ErrorReport report)
    {
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(report.Version + report.Error)));
        PendingErrorReport pending;
        lock (_lock)
        {
            if (_reports.Find(known => known.Id == id) is { } existing)
            {
                return existing;
            }

            pending = new PendingErrorReport(id, DateTime.Now, report);
            _reports.Insert(0, pending);
            RemoveOldest();
            TryUseDisk(() =>
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(GetPath(id), JsonSerializer.Serialize(report));
            });
        }

        Changed?.Invoke();
        return pending;
    }

    internal void Remove(PendingErrorReport report)
    {
        lock (_lock)
        {
            _reports.Remove(report);
            TryUseDisk(() => File.Delete(GetPath(report.Id)));
        }

        Changed?.Invoke();
    }

    private string GetPath(string id) => Path.Combine(folder, id + ".json");

    private List<PendingErrorReport> ReadFiles()
    {
        List<PendingErrorReport> reports = [];
        TryUseDisk(() =>
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(folder, "*.json"))
            {
                TryUseDisk(() =>
                {
                    try
                    {
                        reports.Add(new PendingErrorReport(Path.GetFileNameWithoutExtension(file),
                            File.GetLastWriteTime(file),
                            JsonSerializer.Deserialize<ErrorReport>(File.ReadAllText(file), JsonOptions) ??
                            throw new JsonException()));
                    }
                    catch (JsonException)
                    {
                        // For example, the PC lost power while the file was written.
                        File.Delete(file);
                    }
                });
            }
        });
        return reports;
    }

    private void RemoveOldest()
    {
        while (_reports.Count > MaxCount)
        {
            var oldest = _reports[^1];
            _reports.RemoveAt(_reports.Count - 1);
            TryUseDisk(() => File.Delete(GetPath(oldest.Id)));
        }
    }

    // An error here must not become a report itself: saving that one would fail as well.
    private static void TryUseDisk(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>An unsent report. The error report page binds to the properties.</summary>
internal sealed record PendingErrorReport(string Id, DateTime Time, ErrorReport Report)
{
    public string Title => Report.Error.Split('\r', '\n')[0];

    public string TimeText => Time.ToString("g", CultureInfo.CurrentCulture);
}
