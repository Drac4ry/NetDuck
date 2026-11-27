using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.NetworkInformation;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using NetDuck.Models;

namespace NetDuck.Services;

internal sealed class NetworkMonitorService : IDisposable
{
    private const string SessionName = "NetDuck Traffic Monitor";

    private readonly TrafficStore _trafficStore;
    private readonly ConcurrentDictionary<int, TrafficBucket> _traffic = new();
    private readonly ConcurrentDictionary<int, ProcessIdentityEntry> _processIdentities = new();
    private readonly object _disposeLock = new();
    private readonly object _sampleLock = new();

    private TraceEventSession? _session;
    private ETWTraceEventSource? _source;
    private Task? _traceTask;
    private Timer? _sampleTimer;
    private int _sampling;
    private int _connectionTick;
    private int _disposed;
    private long _lastProcessTimestamp;
    private long _lastNetworkTimestamp;
    private long _lastSent;
    private long _lastReceived;
    private long _uploadBytesPerSecond;
    private long _downloadBytesPerSecond;
    private volatile string _traceStatus = "ETW 启动中";
    private volatile string _connectionStatus = "连接读取中";

    public event EventHandler<MonitorSnapshot>? SnapshotUpdated;

    public NetworkMonitorService(TrafficStore trafficStore)
    {
        _trafficStore = trafficStore;
    }

    public void Start()
    {
        if (Volatile.Read(ref _disposed) != 0 || _traceTask is not null)
        {
            return;
        }

        _traceTask = Task.Run(ProcessTrace);
        _sampleTimer = new Timer(Sample, null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    private void ProcessTrace()
    {
        try
        {
            _session = new TraceEventSession(SessionName, TraceEventSessionOptions.Create);
            _session.EnableKernelProvider(
                KernelTraceEventParser.Keywords.NetworkTCPIP |
                KernelTraceEventParser.Keywords.Process);

            var source = new ETWTraceEventSource(SessionName, TraceEventSourceType.Session);
            _source = source;

            source.Kernel.ProcessStart += data => InvalidateProcess(data.ProcessID);
            source.Kernel.ProcessStop += data => InvalidateProcess(data.ProcessID);
            source.Kernel.TcpIpSend += data => AddTraffic(data.ProcessID, data.size, true);
            source.Kernel.TcpIpRecv += data => AddTraffic(data.ProcessID, data.size, false);
            source.Kernel.TcpIpSendIPV6 += data => AddTraffic(data.ProcessID, data.size, true);
            source.Kernel.TcpIpRecvIPV6 += data => AddTraffic(data.ProcessID, data.size, false);
            source.Kernel.UdpIpSend += data => AddTraffic(data.ProcessID, data.size, true);
            source.Kernel.UdpIpRecv += data => AddTraffic(data.ProcessID, data.size, false);
            source.Kernel.UdpIpSendIPV6 += data => AddTraffic(data.ProcessID, data.size, true);
            source.Kernel.UdpIpRecvIPV6 += data => AddTraffic(data.ProcessID, data.size, false);

            _traceStatus = "ETW 已连接";
            source.Process();
            if (Volatile.Read(ref _disposed) == 0)
            {
                _traceStatus = "ETW 已停止";
            }
        }
        catch (Exception ex) when (Volatile.Read(ref _disposed) == 0)
        {
            _traceStatus = $"ETW 不可用：{ex.Message}";
        }
    }

    private void AddTraffic(int processId, int size, bool upload)
    {
        if (processId < 0 || size <= 0)
        {
            return;
        }

        var identity = ResolveProcessIdentity(processId);
        if (identity.IsPersistent)
        {
            _trafficStore.AddApplication(identity.Key, identity.Name, upload ? size : 0, upload ? 0 : size);
        }

        var bucket = _traffic.GetOrAdd(processId, static _ => new TrafficBucket());
        if (!StringComparer.OrdinalIgnoreCase.Equals(Volatile.Read(ref bucket.ApplicationKey), identity.Key))
        {
            Interlocked.Exchange(ref bucket.UploadInterval, 0);
            Interlocked.Exchange(ref bucket.DownloadInterval, 0);
            Volatile.Write(ref bucket.ApplicationName, identity.Name);
            Volatile.Write(ref bucket.ApplicationKey, identity.Key);
        }

        if (upload)
        {
            Interlocked.Add(ref bucket.UploadInterval, size);
        }
        else
        {
            Interlocked.Add(ref bucket.DownloadInterval, size);
        }

        Volatile.Write(ref bucket.LastSeen, Environment.TickCount64);
    }

    private void Sample(object? state)
    {
        if (Volatile.Read(ref _disposed) != 0 || Interlocked.CompareExchange(ref _sampling, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var processes = SnapshotProcesses(Stopwatch.GetTimestamp());
            long totalUpload;
            long totalDownload;
            lock (_sampleLock)
            {
                SampleTotalNetwork();
                totalUpload = _trafficStore.TotalUpload;
                totalDownload = _trafficStore.TotalDownload;
            }

            Interlocked.Increment(ref _connectionTick);
            var connections = _connectionTick % 2 == 0 ? ReadConnections() : LastConnections;
            LastConnections = connections;
            SnapshotUpdated?.Invoke(this, new MonitorSnapshot(
                processes,
                connections,
                Volatile.Read(ref _uploadBytesPerSecond),
                Volatile.Read(ref _downloadBytesPerSecond),
                totalUpload,
                totalDownload,
                $"{_traceStatus} · {_connectionStatus}"));
        }
        catch
        {
            _connectionStatus = "连接读取失败";
        }
        finally
        {
            Volatile.Write(ref _sampling, 0);
        }
    }

    private IReadOnlyList<ProcessTraffic> SnapshotProcesses(long timestamp)
    {
        var now = Environment.TickCount64;
        var previousTimestamp = Interlocked.Exchange(ref _lastProcessTimestamp, timestamp);
        var seconds = previousTimestamp == 0 ? 0 : Stopwatch.GetElapsedTime(previousTimestamp, timestamp).TotalSeconds;
        var active = new Dictionary<string, ProcessTraffic>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in _traffic)
        {
            var bucket = pair.Value;
            var uploadBytes = Interlocked.Exchange(ref bucket.UploadInterval, 0);
            var downloadBytes = Interlocked.Exchange(ref bucket.DownloadInterval, 0);
            var lastSeen = Volatile.Read(ref bucket.LastSeen);
            if (uploadBytes == 0 && downloadBytes == 0)
            {
                if (now - lastSeen > 10_000)
                {
                    _traffic.TryRemove(pair.Key, out _);
                    _processIdentities.TryRemove(pair.Key, out _);
                }

                continue;
            }

            var applicationKey = Volatile.Read(ref bucket.ApplicationKey);
            var applicationName = Volatile.Read(ref bucket.ApplicationName);
            var upload = seconds > 0 ? (long)(uploadBytes / seconds) : 0;
            var download = seconds > 0 ? (long)(downloadBytes / seconds) : 0;
            var (totalUpload, totalDownload) = _trafficStore.GetApplication(applicationKey);
            if (active.TryGetValue(applicationKey, out var existing))
            {
                active[applicationKey] = existing with
                {
                    UploadBytesPerSecond = existing.UploadBytesPerSecond + upload,
                    DownloadBytesPerSecond = existing.DownloadBytesPerSecond + download
                };
            }
            else
            {
                active[applicationKey] = new ProcessTraffic(
                    pair.Key,
                    applicationName,
                    upload,
                    download,
                    totalUpload,
                    totalDownload,
                    applicationKey);
            }
        }

        foreach (var identity in _processIdentities)
        {
            if (now - identity.Value.Updated > 300_000 && !_traffic.ContainsKey(identity.Key))
            {
                _processIdentities.TryRemove(identity.Key, out _);
            }
        }

        foreach (var application in _trafficStore.SnapshotApplications())
        {
            if (!active.ContainsKey(application.Key))
            {
                active[application.Key] = new ProcessTraffic(
                    0,
                    string.IsNullOrWhiteSpace(application.Name) ? application.Key : application.Name,
                    0,
                    0,
                    application.Upload,
                    application.Download,
                    application.Key);
            }
        }

        return active.Values
            .OrderByDescending(static item => item.TotalBytesPerSecond)
            .ThenByDescending(static item => item.TotalUploadBytes + item.TotalDownloadBytes)
            .Take(500)
            .ToList();
    }

    private void SampleTotalNetwork()
    {
        var (sent, received) = ReadNetworkStatistics();
        var now = Stopwatch.GetTimestamp();
        var previousTimestamp = Interlocked.Exchange(ref _lastNetworkTimestamp, now);
        var previousSent = Interlocked.Exchange(ref _lastSent, sent);
        var previousReceived = Interlocked.Exchange(ref _lastReceived, received);
        if (previousTimestamp == 0)
        {
            return;
        }

        var seconds = Stopwatch.GetElapsedTime(previousTimestamp, now).TotalSeconds;
        if (seconds <= 0)
        {
            return;
        }

        var uploaded = sent >= previousSent ? sent - previousSent : 0;
        var downloaded = received >= previousReceived ? received - previousReceived : 0;
        Volatile.Write(ref _uploadBytesPerSecond, (long)(uploaded / seconds));
        Volatile.Write(ref _downloadBytesPerSecond, (long)(downloaded / seconds));
        _trafficStore.AddTotal(uploaded, downloaded);
    }

    private static (long Sent, long Received) ReadNetworkStatistics()
    {
        long sent = 0;
        long received = 0;
        foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            try
            {
                var statistics = network.GetIPStatistics();
                sent += statistics.BytesSent;
                received += statistics.BytesReceived;
            }
            catch (NetworkInformationException)
            {
            }
        }

        return (sent, received);
    }

    private void ResetNetworkBaseline()
    {
        var (sent, received) = ReadNetworkStatistics();
        Volatile.Write(ref _lastNetworkTimestamp, Stopwatch.GetTimestamp());
        Volatile.Write(ref _lastSent, sent);
        Volatile.Write(ref _lastReceived, received);
        Volatile.Write(ref _uploadBytesPerSecond, 0);
        Volatile.Write(ref _downloadBytesPerSecond, 0);
    }

    private IReadOnlyList<ConnectionInfo> ReadConnections()
    {
        try
        {
            var allConnections = ConnectionReader.Read()
                .Select(item => item with { ProcessName = ResolveProcessName(item.ProcessId) })
                .ToList();
            var connections = allConnections
                .OrderByDescending(static item => item.State == "ESTABLISHED")
                .ThenBy(static item => item.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static item => item.Protocol)
                .Take(300)
                .ToList();
            _connectionStatus = $"连接 {allConnections.Count}";
            return connections;
        }
        catch (Exception ex)
        {
            _connectionStatus = $"连接读取失败：{ex.Message}";
            return LastConnections;
        }
    }

    private void InvalidateProcess(int processId)
    {
        _processIdentities.TryRemove(processId, out _);
        _traffic.TryRemove(processId, out _);
    }

    private ProcessIdentity ResolveProcessIdentity(int processId)
    {
        var now = Environment.TickCount64;
        if (_processIdentities.TryGetValue(processId, out var cached) && now - cached.Updated < 1_000)
        {
            return cached.Identity;
        }

        if (processId == 0)
        {
            return new ProcessIdentity("system", "System", true);
        }

        ProcessIdentity identity;
        try
        {
            using var process = Process.GetProcessById(processId);
            var startTime = process.StartTime.ToUniversalTime().Ticks;
            if (cached is not null && cached.StartTimeTicks == startTime)
            {
                var refreshed = new ProcessIdentityEntry(cached.Identity, now, startTime);
                _processIdentities[processId] = refreshed;
                return refreshed.Identity;
            }

            var name = process.ProcessName;
            string? path = null;
            try
            {
                path = process.MainModule?.FileName;
            }
            catch
            {
            }

            var key = string.IsNullOrWhiteSpace(path)
                ? $"name:{name.ToLowerInvariant()}:{startTime}"
                : $"path:{path.ToLowerInvariant()}";
            identity = new ProcessIdentity(key, name, true);
            _processIdentities[processId] = new ProcessIdentityEntry(identity, now, startTime);
            return identity;
        }
        catch
        {
            _processIdentities.TryRemove(processId, out _);
            return new ProcessIdentity($"transient:pid:{processId}", $"PID {processId}", false);
        }
    }

    private string ResolveProcessName(int processId)
    {
        return ResolveProcessIdentity(processId).Name;
    }

    public void ResetApplication(string applicationKey)
    {
        _trafficStore.ResetApplication(applicationKey);
    }

    public void ResetAllTotals()
    {
        lock (_sampleLock)
        {
            _trafficStore.ResetAll();
            ResetNetworkBaseline();
        }
    }

    public void Dispose()
    {
        lock (_disposeLock)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _sampleTimer?.Dispose();
            try
            {
                _source?.Dispose();
            }
            catch
            {
            }

            try
            {
                _session?.Dispose();
            }
            catch
            {
            }

            try
            {
                _traceTask?.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
            }
        }
    }

    private IReadOnlyList<ConnectionInfo> LastConnections { get; set; } = Array.Empty<ConnectionInfo>();

    private sealed class TrafficBucket
    {
        public string ApplicationKey = string.Empty;
        public string ApplicationName = string.Empty;
        public long UploadInterval;
        public long DownloadInterval;
        public long LastSeen = Environment.TickCount64;
    }

    private sealed record ProcessIdentity(string Key, string Name, bool IsPersistent);
    private sealed record ProcessIdentityEntry(ProcessIdentity Identity, long Updated, long StartTimeTicks);
}
