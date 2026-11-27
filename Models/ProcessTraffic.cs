namespace NetDuck.Models;

public sealed record ProcessTraffic(
    int ProcessId,
    string ProcessName,
    long UploadBytesPerSecond,
    long DownloadBytesPerSecond,
    long TotalUploadBytes,
    long TotalDownloadBytes,
    string ApplicationKey)
{
    public long TotalBytesPerSecond => UploadBytesPerSecond + DownloadBytesPerSecond;
    public string ProcessLabel => ProcessId > 0 ? $"{ProcessName} ({ProcessId})" : ProcessName;
}
