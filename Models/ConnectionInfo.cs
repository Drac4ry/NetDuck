namespace NetDuck.Models;

public sealed record ConnectionInfo(
    string Protocol,
    string LocalEndPoint,
    string RemoteEndPoint,
    string State,
    int ProcessId,
    string ProcessName)
{
    public string ProcessLabel => $"{ProcessName} ({ProcessId})";
}
