namespace NetDuck.Models;

public sealed record MonitorSnapshot(
    IReadOnlyList<ProcessTraffic> Processes,
    IReadOnlyList<ConnectionInfo> Connections,
    long UploadBytesPerSecond,
    long DownloadBytesPerSecond,
    long TotalUploadBytes,
    long TotalDownloadBytes,
    string Status);
