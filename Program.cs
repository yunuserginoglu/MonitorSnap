using System.Windows.Threading;

namespace MonitorSnap;

internal static class Program
{
    private const string MutexName = @"Local\MonitorSnap_SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        bool startMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        Mutex? mutex = null;
        bool isNewInstance = false;
        try
        {
            mutex = new Mutex(initiallyOwned: true, MutexName, out isNewInstance);
        }
        catch (UnauthorizedAccessException)
        {
            // Existing instance runs elevated (Admin); signal it cleanly via UIPI-allowed window message.
            isNewInstance = false;
        }

        if (!isNewInstance)
        {
            if (!startMinimized)
            {
                SignalExistingInstanceToShow();
            }

            mutex?.Dispose();
            return;
        }

        using (mutex)
        {
            var app = new App();
            app.InitializeComponent();

            using var controller = new AppController(app, startMinimized);
            app.Run();
        }
    }

    private static void SignalExistingInstanceToShow()
    {
        uint msg = NativeMethods.RegisterWindowMessageW(HotkeyManager.ShowWindowMessageName);
        if (msg == 0)
        {
            return;
        }

        IntPtr sinkHwnd = NativeMethods.FindWindowW(null, HotkeyManager.MessageWindowTitle);
        if (sinkHwnd != IntPtr.Zero)
        {
            NativeMethods.PostMessageW(sinkHwnd, msg, IntPtr.Zero, IntPtr.Zero);
        }
    }
}

internal sealed class AppController : IDisposable
{
    private readonly App _app;
    private readonly HotkeyManager _hotkeyManager;
    private readonly TrayHost _trayHost;
    private readonly Dispatcher _dispatcher;

    private AppConfig _currentConfig;
    private List<string> _lastErrors = [];
    private MainWindow? _mainWindow;
    private bool _isPaused;
    private bool _isRecordingSuspended;
    private bool _exiting;
    private DateTime _lastAdminNoticeUtc = DateTime.MinValue;

    public AppController(App app, bool startMinimized)
    {
        _app = app;
        _dispatcher = app.Dispatcher;

        _hotkeyManager = new HotkeyManager(
            onShowWindowRequested: () => _dispatcher.BeginInvoke(ShowMainWindow));

        _trayHost = new TrayHost(
            onOpen: ShowMainWindow,
            onTogglePause: SetPaused,
            onReload: () => ReloadFromDisk(showSuccessBalloon: true),
            onRelaunchAdmin: RelaunchAsAdmin,
            onExit: RequestExit);

        _currentConfig = AppConfig.LoadOrCreate(out string? configWarning);
        _lastErrors = ApplyConfig(_currentConfig, showSuccessBalloon: false);
        if (!string.IsNullOrWhiteSpace(configWarning))
        {
            _lastErrors.Insert(0, configWarning);
        }

        if (!startMinimized)
        {
            ShowMainWindow();
        }
        else
        {
            TrimWorkingSet();
        }
    }

    private void ShowMainWindow()
    {
        if (_exiting)
        {
            return;
        }

        if (_mainWindow is not null)
        {
            _mainWindow.BringToFrontAndActivate();
            return;
        }

        _mainWindow = new MainWindow(
            _currentConfig.Clone(),
            _isPaused,
            _lastErrors,
            applyConfig: config => ApplyConfig(config, showSuccessBalloon: false),
            setPaused: SetPaused,
            relaunchAdmin: RelaunchAsAdmin,
            requestExit: RequestExit,
            setHotkeysSuspended: SetRecordingSuspended);

        _mainWindow.Closed += (_, _) =>
        {
            _mainWindow = null;
            _isRecordingSuspended = false;
            UpdateSuspendState();

            if (!_exiting)
            {
                _trayHost.ShowMinimizeHintOnce();
                TrimWorkingSet();
            }
        };

        _mainWindow.Show();
        _mainWindow.BringToFrontAndActivate();
    }

    private void SetPaused(bool paused)
    {
        _isPaused = paused;
        UpdateSuspendState();
        _trayHost.UpdateState(_currentConfig.Hotkey, _isPaused);
        _mainWindow?.UpdateRuntimeState(_currentConfig.Hotkey, _isPaused, _lastErrors);
    }

    private void SetRecordingSuspended(bool suspended)
    {
        _isRecordingSuspended = suspended;
        UpdateSuspendState();
    }

    private void UpdateSuspendState()
    {
        if (_isPaused || _isRecordingSuspended)
        {
            _hotkeyManager.Suspend();
        }
        else
        {
            _hotkeyManager.Resume();
        }
    }

    private void ReloadFromDisk(bool showSuccessBalloon)
    {
        _currentConfig = AppConfig.LoadOrCreate(out string? configWarning);
        _lastErrors = ApplyConfig(_currentConfig, showSuccessBalloon);
        if (!string.IsNullOrWhiteSpace(configWarning))
        {
            _lastErrors.Insert(0, configWarning);
        }

        _mainWindow?.LoadConfigIntoUi(_currentConfig.Clone());
        _mainWindow?.UpdateRuntimeState(_currentConfig.Hotkey, _isPaused, _lastErrors);
    }

    private List<string> ApplyConfig(AppConfig config, bool showSuccessBalloon)
    {
        _currentConfig = config.Clone();
        _hotkeyManager.UnregisterAll();
        UpdateSuspendState();

        var errors = new List<string>();
        List<string> duplicates = _currentConfig.FindDuplicateHotkeys();
        if (duplicates.Count > 0)
        {
            errors.AddRange(duplicates);
        }

        void RegisterOptional(string hotkey, Action action, string label)
        {
            if (string.IsNullOrWhiteSpace(hotkey))
            {
                return;
            }

            if (!_hotkeyManager.Register(hotkey, action, out string? err))
            {
                errors.Add(err ?? $"{label} kısayolu kaydedilemedi.");
            }
        }

        RegisterOptional(
            _currentConfig.Hotkey,
            () => HandleOutcome(WindowMover.MoveForegroundWindow(
                1,
                _currentConfig.FollowMouse,
                _currentConfig.IgnoreFullscreenApps,
                _currentConfig.ExcludedProcesses)),
            "Ana Kısayol");

        RegisterOptional(
            _currentConfig.PreviousMonitorHotkey,
            () => HandleOutcome(WindowMover.MoveForegroundWindow(
                -1,
                _currentConfig.FollowMouse,
                _currentConfig.IgnoreFullscreenApps,
                _currentConfig.ExcludedProcesses)),
            "Önceki Monitör");

        RegisterOptional(
            _currentConfig.SwapMonitorsHotkey,
            () => HandleOutcome(WindowMover.SwapTopWindowsAcrossMonitors(
                _currentConfig.FollowMouse,
                _currentConfig.IgnoreFullscreenApps,
                _currentConfig.ExcludedProcesses)),
            "Ekranları Takas Et");

        RegisterOptional(
            _currentConfig.SnapLeftHotkey,
            () => HandleOutcome(WindowMover.SnapForegroundHalf(
                SnapSide.Left,
                _currentConfig.IgnoreFullscreenApps,
                _currentConfig.ExcludedProcesses)),
            "Sol Yarı");

        RegisterOptional(
            _currentConfig.SnapRightHotkey,
            () => HandleOutcome(WindowMover.SnapForegroundHalf(
                SnapSide.Right,
                _currentConfig.IgnoreFullscreenApps,
                _currentConfig.ExcludedProcesses)),
            "Sağ Yarı");

        RegisterOptional(
            _currentConfig.ToggleMaximizeHotkey,
            () => HandleOutcome(WindowMover.ToggleForegroundMaximize(
                _currentConfig.IgnoreFullscreenApps,
                _currentConfig.ExcludedProcesses)),
            "Maksimize/Küçült");

        RegisterOptional(
            _currentConfig.JumpCursorHotkey,
            () => WindowMover.JumpCursorToNextMonitor(),
            "İmleci Sıçrat");

        foreach (AppHotkeyBinding binding in _currentConfig.AppHotkeys)
        {
            if (string.IsNullOrWhiteSpace(binding.Hotkey) || string.IsNullOrWhiteSpace(binding.ProcessName))
            {
                continue;
            }

            string proc = binding.ProcessName.Trim();
            bool summon = binding.SummonToActiveMonitor;
            RegisterOptional(
                binding.Hotkey,
                () => HandleOutcome(WindowMover.MoveProcessWindow(proc, summon, _currentConfig.FollowMouse)),
                proc);
        }

        _lastErrors = errors;
        _trayHost.UpdateState(_currentConfig.Hotkey, _isPaused);
        _mainWindow?.UpdateRuntimeState(_currentConfig.Hotkey, _isPaused, _lastErrors);

        if (showSuccessBalloon)
        {
            if (errors.Count > 0)
            {
                _trayHost.ShowWarning(string.Join(Environment.NewLine, errors));
            }
            else
            {
                _trayHost.ShowInfo($"Ayarlar yenilendi. Aktif kısayol: {_currentConfig.Hotkey}");
            }
        }

        return errors;
    }

    private void HandleOutcome(MoveOutcome outcome)
    {
        if (outcome == MoveOutcome.AccessDeniedAdmin &&
            (DateTime.UtcNow - _lastAdminNoticeUtc).TotalSeconds > 10)
        {
            _lastAdminNoticeUtc = DateTime.UtcNow;
            _trayHost.ShowWarning(
                "Bu pencere Yönetici yetkisiyle çalışıyor. Taşımak için tepsi menüsünden 'Yönetici Olarak Yeniden Başlat' seçin.",
                4500);
        }
    }

    private void RelaunchAsAdmin()
    {
        if (AdminHelper.TryRelaunchElevated(out string? error))
        {
            RequestExit();
        }
        else if (!string.IsNullOrWhiteSpace(error))
        {
            _trayHost.ShowWarning(error);
        }
    }

    private static void TrimWorkingSet()
    {
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
            GC.WaitForPendingFinalizers();
            NativeMethods.SetProcessWorkingSetSize(
                NativeMethods.GetCurrentProcess(),
                new IntPtr(-1),
                new IntPtr(-1));
        }
        catch
        {
        }
    }

    private void RequestExit()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _mainWindow?.ForceClose();
        _app.Shutdown();
    }

    public void Dispose()
    {
        _hotkeyManager.Dispose();
        _trayHost.Dispose();
    }
}
