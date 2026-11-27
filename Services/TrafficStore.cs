using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

namespace NetDuck.Services;

internal sealed class TrafficStore : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ConcurrentDictionary<string, ApplicationTotal> _applications = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _saveLock = new();
    private readonly Timer _saveTimer;
    private readonly string _path;
    private long _totalUpload;
    private long _totalDownload;

    public TrafficStore(bool resetOnStart)
    {
        _path = Path.Combine(AppSettings.FolderPath, "traffic.json");
        if (!resetOnStart)
        {
            Load();
        }

        _saveTimer = new Timer(_ => Save(), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    }

    public long TotalUpload => Volatile.Read(ref _totalUpload);
    public long TotalDownload => Volatile.Read(ref _totalDownload);

    public void AddApplication(string key, string name, long upload, long download)
    {
        if (string.IsNullOrWhiteSpace(key) || (upload <= 0 && download <= 0))
        {
            return;
        }

        var application = _applications.GetOrAdd(key, static _ => new ApplicationTotal());
        if (!string.IsNullOrWhiteSpace(name))
        {
            application.Name = name;
        }

        if (upload > 0)
        {
            Interlocked.Add(ref application.Upload, upload);
        }

        if (download > 0)
        {
            Interlocked.Add(ref application.Download, download);
        }
    }

    public (long Upload, long Download) GetApplication(string key)
    {
        return _applications.TryGetValue(key, out var application)
            ? (Volatile.Read(ref application.Upload), Volatile.Read(ref application.Download))
            : (0, 0);
    }

    public IReadOnlyList<ApplicationTotalSnapshot> SnapshotApplications()
    {
        return _applications
            .Select(pair =>
            {
                var upload = Volatile.Read(ref pair.Value.Upload);
                var download = Volatile.Read(ref pair.Value.Download);
                return new ApplicationTotalSnapshot(pair.Key, Volatile.Read(ref pair.Value.Name), upload, download);
            })
            .Where(item => item.Upload > 0 || item.Download > 0)
            .ToList();
    }

    public void AddTotal(long upload, long download)
    {
        if (upload > 0)
        {
            Interlocked.Add(ref _totalUpload, upload);
        }

        if (download > 0)
        {
            Interlocked.Add(ref _totalDownload, download);
        }
    }

    public void ResetApplication(string key)
    {
        if (_applications.TryGetValue(key, out var application))
        {
            Interlocked.Exchange(ref application.Upload, 0);
            Interlocked.Exchange(ref application.Download, 0);
            Save();
        }
    }

    public void ResetAll()
    {
        foreach (var application in _applications.Values)
        {
            Interlocked.Exchange(ref application.Upload, 0);
            Interlocked.Exchange(ref application.Download, 0);
        }

        Interlocked.Exchange(ref _totalUpload, 0);
        Interlocked.Exchange(ref _totalDownload, 0);
        Save();
    }

    public void Save()
    {
        lock (_saveLock)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.FolderPath);
                var file = new TrafficFile
                {
                    TotalUpload = TotalUpload,
                    TotalDownload = TotalDownload,
                    Applications = _applications
                        .Select(pair =>
                        {
                            var upload = Volatile.Read(ref pair.Value.Upload);
                            var download = Volatile.Read(ref pair.Value.Download);
                            return new TrafficApplicationTotal
                            {
                                Key = pair.Key,
                                Name = Volatile.Read(ref pair.Value.Name),
                                Upload = upload,
                                Download = download
                            };
                        })
                        .Where(item => item.Upload > 0 || item.Download > 0)
                        .OrderByDescending(item => item.Upload + item.Download)
                        .ToList()
                };
                var temporaryPath = _path + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(file, JsonOptions));
                File.Move(temporaryPath, _path, true);
            }
            catch
            {
            }
        }
    }

    public void Dispose()
    {
        _saveTimer.Dispose();
        Save();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var file = JsonSerializer.Deserialize<TrafficFile>(File.ReadAllText(_path));
            if (file is null)
            {
                return;
            }

            _totalUpload = Math.Max(0, file.TotalUpload);
            _totalDownload = Math.Max(0, file.TotalDownload);
            foreach (var item in file.Applications)
            {
                if (!string.IsNullOrWhiteSpace(item.Key) && (item.Upload > 0 || item.Download > 0))
                {
                    _applications[item.Key] = new ApplicationTotal
                    {
                        Name = item.Name,
                        Upload = Math.Max(0, item.Upload),
                        Download = Math.Max(0, item.Download)
                    };
                }
            }
        }
        catch
        {
        }
    }

    private sealed class ApplicationTotal
    {
        public string Name = string.Empty;
        public long Upload;
        public long Download;
    }

    private sealed class TrafficFile
    {
        public long TotalUpload { get; set; }
        public long TotalDownload { get; set; }
        public List<TrafficApplicationTotal> Applications { get; set; } = new();
    }

    private sealed class TrafficApplicationTotal
    {
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public long Upload { get; set; }
        public long Download { get; set; }
    }
}

internal sealed record ApplicationTotalSnapshot(string Key, string Name, long Upload, long Download);
