using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using NetDuck.Models;
using NetDuck.Services;

namespace NetDuck.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    public ObservableCollection<ProcessTraffic> Processes { get; } = new();
    public ObservableCollection<ProcessTraffic> CumulativeProcesses { get; } = new();
    public ObservableCollection<ConnectionInfo> Connections { get; } = new();
    public ICommand ResetProcessTotalCommand { get; }
    public ICommand ResetAllTotalsCommand { get; }
    public IReadOnlyList<ThemeOption> Themes { get; } = new[]
    {
        new ThemeOption("midnight", "暗夜科技"),
        new ThemeOption("fresh", "浅色清新"),
        new ThemeOption("eyecare", "低干扰护眼"),
        new ThemeOption("pink", "粉色公主梦")
    };
    public IReadOnlyList<int> BarLengthOptions { get; } = new[] { 120, 180, 220, 320, 480 };

    private readonly AppSettings _settings;
    private string _uploadSpeed = "0 B/s";
    private string _downloadSpeed = "0 B/s";
    private string _totalUploadText = "0 B";
    private string _totalDownloadText = "0 B";
    private string _status = "正在启动...";
    private int _selectedTab;
    private bool _isDetailsVisible;
    private double _uploadPeak = 256 * 1024;
    private double _downloadPeak = 256 * 1024;
    private double _uploadBarScale;
    private double _downloadBarScale;
    private double _uploadBarOpacity = 0.18;
    private double _downloadBarOpacity = 0.18;
    private ThemeOption _selectedTheme;

    public MainViewModel(AppSettings settings, Action<string> resetApplication, Action resetAllTotals)
    {
        _settings = settings;
        ResetProcessTotalCommand = new RelayCommand(resetApplication);
        ResetAllTotalsCommand = new RelayCommand(resetAllTotals);
        _selectedTheme = Themes.FirstOrDefault(item => item.Key == settings.Theme) ?? Themes[0];
    }

    public event EventHandler? AutoStartChanged;
    public event EventHandler? AlwaysOnTopChanged;
    public event EventHandler? AutoHideChanged;
    public event EventHandler? BottomDockChanged;
    public event EventHandler? TrayOnlyChanged;
    public event EventHandler? BarLengthChanged;
    public event EventHandler<string>? ThemeChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string UploadSpeed
    {
        get => _uploadSpeed;
        private set => SetProperty(ref _uploadSpeed, value);
    }

    public string DownloadSpeed
    {
        get => _downloadSpeed;
        private set => SetProperty(ref _downloadSpeed, value);
    }

    public string TotalUploadText
    {
        get => _totalUploadText;
        private set => SetProperty(ref _totalUploadText, value);
    }

    public string TotalDownloadText
    {
        get => _totalDownloadText;
        private set => SetProperty(ref _totalDownloadText, value);
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public bool IsProcessTabSelected
    {
        get => _selectedTab == 0;
        set => SelectTab(0);
    }

    public bool IsConnectionsTabSelected
    {
        get => _selectedTab == 1;
        set => SelectTab(1);
    }

    public bool IsCumulativeTabSelected
    {
        get => _selectedTab == 2;
        set => SelectTab(2);
    }

    public bool IsSettingsTabSelected
    {
        get => _selectedTab == 3;
        set => SelectTab(3);
    }

    public bool IsDetailsVisible
    {
        get => _isDetailsVisible;
        set
        {
            if (SetProperty(ref _isDetailsVisible, value))
            {
                OnPropertyChanged(nameof(DetailsButtonText));
            }
        }
    }

    public string DetailsButtonText => IsDetailsVisible ? "收起" : "详情";

    public ThemeOption SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (value is null || Equals(_selectedTheme, value))
            {
                return;
            }

            _selectedTheme = value;
            _settings.Theme = value.Key;
            _settings.Save();
            OnPropertyChanged();
            ThemeChanged?.Invoke(this, value.Key);
        }
    }

    public bool AutoStart
    {
        get => _settings.AutoStart;
        set
        {
            if (_settings.AutoStart == value)
            {
                return;
            }

            _settings.AutoStart = value;
            _settings.Save();
            OnPropertyChanged();
            AutoStartChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool AlwaysOnTop
    {
        get => _settings.AlwaysOnTop;
        set
        {
            if (_settings.AlwaysOnTop == value)
            {
                return;
            }

            _settings.AlwaysOnTop = value;
            _settings.Save();
            OnPropertyChanged();
            AlwaysOnTopChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool AutoHide
    {
        get => _settings.AutoHide;
        set
        {
            if (_settings.AutoHide == value)
            {
                return;
            }

            _settings.AutoHide = value;
            _settings.Save();
            OnPropertyChanged();
            AutoHideChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool EnableBottomDock
    {
        get => _settings.EnableBottomDock;
        set
        {
            if (_settings.EnableBottomDock == value)
            {
                return;
            }

            _settings.EnableBottomDock = value;
            _settings.Save();
            OnPropertyChanged();
            BottomDockChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool TrayOnly
    {
        get => _settings.TrayOnly;
        set
        {
            if (_settings.TrayOnly == value)
            {
                return;
            }

            _settings.TrayOnly = value;
            _settings.Save();
            OnPropertyChanged();
            TrayOnlyChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int SelectedBarLength
    {
        get => _settings.BarLength;
        set
        {
            var normalized = Math.Clamp(value, 80, 600);
            if (_settings.BarLength == normalized)
            {
                return;
            }

            _settings.BarLength = normalized;
            _settings.Save();
            OnPropertyChanged();
            BarLengthChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool ResetTotalsOnRestart
    {
        get => _settings.ResetTotalsOnRestart;
        set
        {
            if (_settings.ResetTotalsOnRestart == value)
            {
                return;
            }

            _settings.ResetTotalsOnRestart = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public double UploadBarScale
    {
        get => _uploadBarScale;
        private set => SetProperty(ref _uploadBarScale, value);
    }

    public double DownloadBarScale
    {
        get => _downloadBarScale;
        private set => SetProperty(ref _downloadBarScale, value);
    }

    public double UploadBarOpacity
    {
        get => _uploadBarOpacity;
        private set => SetProperty(ref _uploadBarOpacity, value);
    }

    public double DownloadBarOpacity
    {
        get => _downloadBarOpacity;
        private set => SetProperty(ref _downloadBarOpacity, value);
    }

    public bool HasNoProcesses => Processes.Count == 0;
    public bool HasNoConnections => Connections.Count == 0;
    public bool HasNoCumulative => CumulativeProcesses.Count == 0;

    public void ApplySnapshot(MonitorSnapshot snapshot)
    {
        UploadSpeed = FormatSpeed(snapshot.UploadBytesPerSecond);
        DownloadSpeed = FormatSpeed(snapshot.DownloadBytesPerSecond);
        TotalUploadText = FormatBytes(snapshot.TotalUploadBytes);
        TotalDownloadText = FormatBytes(snapshot.TotalDownloadBytes);
        Status = snapshot.Status;
        UpdateBars(snapshot.UploadBytesPerSecond, snapshot.DownloadBytesPerSecond);

        Processes.Clear();
        foreach (var process in snapshot.Processes.Where(item => item.TotalBytesPerSecond > 0).Take(12))
        {
            Processes.Add(process);
        }

        CumulativeProcesses.Clear();
        foreach (var process in snapshot.Processes
                     .OrderByDescending(static item => item.TotalUploadBytes + item.TotalDownloadBytes)
                     .Take(50))
        {
            CumulativeProcesses.Add(process);
        }

        Connections.Clear();
        foreach (var connection in snapshot.Connections)
        {
            Connections.Add(connection);
        }

        OnPropertyChanged(nameof(HasNoProcesses));
        OnPropertyChanged(nameof(HasNoConnections));
        OnPropertyChanged(nameof(HasNoCumulative));
    }

    public static string FormatSpeed(long bytesPerSecond)
    {
        return $"{FormatBytes(bytesPerSecond)}/s";
    }

    public static string FormatBytes(long bytes)
    {
        double value = bytes;
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{value:0} {units[unit]}"
            : $"{value.ToString("0.0", CultureInfo.InvariantCulture)} {units[unit]}";
    }

    private void UpdateBars(long upload, long download)
    {
        _uploadPeak = Math.Max(256 * 1024, Math.Max(upload, _uploadPeak * 0.92));
        _downloadPeak = Math.Max(256 * 1024, Math.Max(download, _downloadPeak * 0.92));
        var uploadLevel = upload <= 0 ? 0 : Math.Clamp(upload / _uploadPeak, 0, 1);
        var downloadLevel = download <= 0 ? 0 : Math.Clamp(download / _downloadPeak, 0, 1);
        var time = Environment.TickCount64 / 170.0;
        var uploadPulse = 0.82 + 0.18 * Math.Sin(time);
        var downloadPulse = 0.82 + 0.18 * Math.Sin(time + 1.7);

        UploadBarScale = 0.12 + 0.88 * uploadLevel;
        DownloadBarScale = 0.12 + 0.88 * downloadLevel;
        UploadBarOpacity = 0.18 + 0.82 * uploadLevel * uploadPulse;
        DownloadBarOpacity = 0.18 + 0.82 * downloadLevel * downloadPulse;
    }

    private void SelectTab(int index)
    {
        if (SetProperty(ref _selectedTab, index))
        {
            OnPropertyChanged(nameof(IsProcessTabSelected));
            OnPropertyChanged(nameof(IsConnectionsTabSelected));
            OnPropertyChanged(nameof(IsCumulativeTabSelected));
            OnPropertyChanged(nameof(IsSettingsTabSelected));
        }
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed record ThemeOption(string Key, string Name);
