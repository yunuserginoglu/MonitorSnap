using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace MonitorSnap;

public partial class MainWindow : Window
{
    private sealed record LangItem(string Code, string Display)
    {
        public override string ToString() => Display;
    }

    // Frozen reusable brushes (avoids WPF change-tracking churn and memory bloat)
    private static readonly SolidColorBrush BrushPrimaryBg = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 41, 32)));
    private static readonly SolidColorBrush BrushPrimaryBorder = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(27, 94, 68)));
    private static readonly SolidColorBrush BrushPrimaryDot = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153)));
    private static readonly SolidColorBrush BrushPrimaryText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183)));

    private static readonly SolidColorBrush BrushWarnBg = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(58, 36, 16)));
    private static readonly SolidColorBrush BrushWarnBorder = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(146, 86, 26)));
    private static readonly SolidColorBrush BrushWarnDot = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36)));
    private static readonly SolidColorBrush BrushWarnText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 224, 71)));

    private static readonly SolidColorBrush BrushFastBg = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(17, 36, 56)));
    private static readonly SolidColorBrush BrushFastBorder = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 63, 97)));
    private static readonly SolidColorBrush BrushFastText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(125, 211, 252)));

    private static readonly SolidColorBrush BrushMixedBg = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 29, 58)));
    private static readonly SolidColorBrush BrushMixedBorder = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(76, 62, 133)));
    private static readonly SolidColorBrush BrushMixedText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(196, 181, 253)));

    private static readonly SolidColorBrush BrushBorderIdle = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(40, 53, 73)));
    private static readonly SolidColorBrush BrushBorderRecording = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)));
    private static readonly SolidColorBrush BrushBgIdle = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(11, 15, 24)));
    private static readonly SolidColorBrush BrushBgRecording = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 30, 50)));

    private static readonly SolidColorBrush BrushMutedText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(139, 154, 176)));
    private static readonly SolidColorBrush BrushDimText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139)));
    private static readonly SolidColorBrush BrushLightText = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 245, 249)));
    private static readonly SolidColorBrush BrushCyan = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248)));
    private static readonly SolidColorBrush BrushDanger = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 113, 113)));
    private static readonly SolidColorBrush BrushSlateLine = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 65, 85)));
    private static readonly SolidColorBrush BrushSlateFill = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 53, 72)));
    private static readonly SolidColorBrush BrushBadgeFill = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(26, 35, 50)));
    private static readonly SolidColorBrush BrushKeycapBorder = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 70, 96)));
    private static readonly LinearGradientBrush BrushKeycapBg = Freeze(new LinearGradientBrush(
        System.Windows.Media.Color.FromRgb(35, 45, 64),
        System.Windows.Media.Color.FromRgb(23, 30, 44),
        new System.Windows.Point(0, 0),
        new System.Windows.Point(0, 1)));

    private readonly Func<AppConfig, List<string>> _applyConfig;
    private readonly Action<bool> _setPaused;
    private readonly Action<string> _onLanguageChanged;
    private readonly Action _relaunchAdmin;
    private readonly Action _requestExit;
    private readonly Action<bool> _setHotkeysSuspended;

    private AppConfig _draft;
    private AppConfig _appliedSnapshot;
    private IReadOnlyList<string> _lastErrors;
    private string _newAppHotkey = string.Empty;
    private string? _activeRecorderTag;
    private bool _isPaused;
    private bool _isDirty;
    private bool _suppressDirtyEvents;
    private bool _suppressLangEvents;
    private bool _forceExit;

    public MainWindow(
        AppConfig initialConfig,
        bool isPaused,
        IReadOnlyList<string> initialErrors,
        Func<AppConfig, List<string>> applyConfig,
        Action<bool> setPaused,
        Action<string> onLanguageChanged,
        Action relaunchAdmin,
        Action requestExit,
        Action<bool> setHotkeysSuspended)
    {
        _applyConfig = applyConfig;
        _setPaused = setPaused;
        _onLanguageChanged = onLanguageChanged;
        _relaunchAdmin = relaunchAdmin;
        _requestExit = requestExit;
        _setHotkeysSuspended = setHotkeysSuspended;

        _draft = initialConfig.Clone();
        _appliedSnapshot = initialConfig.Clone();
        _lastErrors = initialErrors;
        _isPaused = isPaused;

        InitializeComponent();

        SourceInitialized += (_, _) => ApplyNativeWindowChrome();
        StateChanged += (_, _) => OuterFrame.Margin = WindowState == WindowState.Maximized
            ? new Thickness(7)
            : new Thickness(0);
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        RelaunchAdminButton.Visibility = AdminHelper.IsCurrentProcessElevated()
            ? Visibility.Collapsed
            : Visibility.Visible;

        LoadConfigIntoUi(initialConfig);
        ApplyLocalization();
        UpdateRuntimeState(initialConfig.Hotkey, isPaused, initialErrors);
        RefreshRunningApps();
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze)
        {
            freezable.Freeze();
        }

        return freezable;
    }

    private void ApplyNativeWindowChrome()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            int dark = 1;
            if (NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
            {
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));
            }

            int cornerPref = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

            int borderColor = 0x003B291F;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
        }
        catch
        {
        }
    }

    private void PopulateLanguageCombos()
    {
        _suppressLangEvents = true;
        try
        {
            var headerItems = new List<LangItem>(Loc.SupportedLanguages.Count + 1)
            {
                new(Loc.Auto, "Auto")
            };
            var settingsItems = new List<LangItem>(Loc.SupportedLanguages.Count + 1)
            {
                new(Loc.Auto, Loc.T("LangAuto"))
            };

            foreach (LanguageOption opt in Loc.SupportedLanguages)
            {
                headerItems.Add(new(opt.Code, opt.ShortCode));
                settingsItems.Add(new(opt.Code, opt.NativeName));
            }

            HeaderLangCombo.DisplayMemberPath = nameof(LangItem.Display);
            HeaderLangCombo.SelectedValuePath = nameof(LangItem.Code);
            HeaderLangCombo.ItemsSource = headerItems;
            HeaderLangCombo.SelectedValue = Loc.ConfiguredLanguage;

            SettingsLangCombo.DisplayMemberPath = nameof(LangItem.Display);
            SettingsLangCombo.SelectedValuePath = nameof(LangItem.Code);
            SettingsLangCombo.ItemsSource = settingsItems;
            SettingsLangCombo.SelectedValue = Loc.ConfiguredLanguage;
        }
        finally
        {
            _suppressLangEvents = false;
        }
    }

    private void ApplyLocalization()
    {
        PopulateLanguageCombos();

        AppSubtitleText.Text = Loc.T("AppSubtitle");
        DirtyBadgeText.Text = Loc.T("DirtyBadge");
        MinimizeChromeBtn.ToolTip = Loc.T("TipMinimizeTray");
        CloseChromeBtn.ToolTip = Loc.T("TipClose");

        ConnectedDisplaysLabel.Text = Loc.T("ConnectedDisplays");
        TestSnapBtnText.Text = Loc.T("BtnTest");
        TestSnapBtn.ToolTip = Loc.T("TipTest");
        RefreshMonitorsBtn.Content = Loc.T("BtnRefresh");

        ShortcutsTabButton.Content = Loc.T("TabShortcuts");
        AppsTabLabel.Text = Loc.T("TabApps");
        SettingsTabButton.Content = Loc.T("TabSettings");

        SectionMonitorMoveLabel.Text = Loc.T("SectionMonitorMove");
        PrimaryTitleText.Text = Loc.T("PrimaryTitle");
        PrimaryDescText.Text = Loc.T("PrimaryDesc");
        ResetPrimaryBtn.ToolTip = Loc.T("TipResetPrimary");

        SwapTitleText.Text = Loc.T("SwapTitle");
        SwapDescText.Text = Loc.T("SwapDesc");
        ClearSwapBtn.ToolTip = Loc.T("TipClearHotkey");

        PrevTitleText.Text = Loc.T("PrevTitle");
        PrevDescText.Text = Loc.T("PrevDesc");
        ClearPrevBtn.ToolTip = Loc.T("TipClearHotkey");

        JumpCursorTitleText.Text = Loc.T("JumpCursorTitle");
        JumpCursorDescText.Text = Loc.T("JumpCursorDesc");
        ClearCursorBtn.ToolTip = Loc.T("TipClearHotkey");

        SectionSnap60Label.Text = Loc.T("SectionSnap60");
        SuggestSnapBtn.Content = Loc.T("BtnSuggestSnap");
        SuggestSnapBtn.ToolTip = Loc.T("TipSuggestSnap");
        SnapLeftTitleText.Text = Loc.T("SnapLeftTitle");
        ClearLeftBtn.ToolTip = Loc.T("TipClearHotkey");
        SnapRightTitleText.Text = Loc.T("SnapRightTitle");
        ClearRightBtn.ToolTip = Loc.T("TipClearHotkey");
        ToggleMaxTitleText.Text = Loc.T("ToggleMaxTitle");
        ClearMaxBtn.ToolTip = Loc.T("TipClearHotkey");
        ShortcutsHintText.Text = Loc.T("ShortcutsHint");

        AppsDescriptionText.Text = Loc.T("AppsDescription");
        EmptyAppsTitleText.Text = Loc.T("EmptyAppsTitle");
        EmptyAppsDescText.Text = Loc.T("EmptyAppsDesc");
        SummonShortLabel.Text = Loc.T("SummonShort");
        SummonTogglePanel.ToolTip = Loc.T("TipSummonToggle");
        RefreshAppsBtn.ToolTip = Loc.T("TipRefreshApps");
        AddAppBtn.Content = Loc.T("BtnAdd");

        LangTitleText.Text = Loc.T("LangTitle");
        LangDescText.Text = Loc.T("LangDesc");
        FollowMouseTitleText.Text = Loc.T("FollowMouseTitle");
        FollowMouseDescText.Text = Loc.T("FollowMouseDesc");
        GameGuardTitleText.Text = Loc.T("GameGuardTitle");
        GameGuardDescText.Text = Loc.T("GameGuardDesc");
        StartupTitleText.Text = Loc.T("StartupTitle");
        StartupDescText.Text = Loc.T("StartupDesc");
        MinimizeTrayTitleText.Text = Loc.T("MinimizeTrayTitle");
        MinimizeTrayDescText.Text = Loc.T("MinimizeTrayDesc");
        ExcludedTitleText.Text = Loc.T("ExcludedTitle");

        bool elevated = AdminHelper.IsCurrentProcessElevated();
        ElevationLabel.Text = Loc.T(elevated ? "ElevationAdmin" : "ElevationStandard");
        ElevationDescText.Text = Loc.T("ElevationDesc");
        PauseButton.Content = Loc.T(_isPaused ? "BtnResume" : "BtnPause");
        RelaunchAdminButton.Content = Loc.T("BtnRelaunchAdmin");

        ExitBtn.Content = Loc.T("BtnExit");
        ToTrayBtn.Content = Loc.T("BtnToTray");
        SaveApplyBtn.Content = Loc.T("BtnSaveApply");

        RenderAllRecorders();
        RebuildAppHotkeyRows();
        UpdateConflictBanner();
        RefreshMonitors();
        UpdateRuntimeState(_appliedSnapshot.Hotkey, _isPaused, _lastErrors);
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressLangEvents || sender is not System.Windows.Controls.ComboBox combo || combo.SelectedValue is not string code)
        {
            return;
        }

        string normalized = Loc.NormalizeLanguage(code);
        _draft.Language = normalized;
        _onLanguageChanged(normalized);
        ApplyLocalization();

        if (!_isDirty)
        {
            _appliedSnapshot.Language = normalized;
            try
            {
                _appliedSnapshot.Save();
            }
            catch
            {
            }
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(RefreshMonitors);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _setHotkeysSuspended(false);
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_forceExit)
        {
            return;
        }

        if (_isDirty)
        {
            MessageBoxResult answer = System.Windows.MessageBox.Show(
                this,
                Loc.T("UnsavedPrompt"),
                "MonitorSnap",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer == MessageBoxResult.No)
            {
                e.Cancel = true;
            }
        }
    }

    public void LoadConfigIntoUi(AppConfig config)
    {
        _suppressDirtyEvents = true;
        try
        {
            _draft = config.Clone();
            _appliedSnapshot = config.Clone();

            FollowMouseToggle.IsChecked = _draft.FollowMouse;
            GameGuardToggle.IsChecked = _draft.IgnoreFullscreenApps;
            MinimizeToTrayToggle.IsChecked = _draft.MinimizeToTrayOnClose;
            StartupToggle.IsChecked = StartupManager.IsEnabled();
            ExcludedProcessesBox.Text = string.Join(", ", _draft.ExcludedProcesses);

            RenderAllRecorders();
            RebuildAppHotkeyRows();
            UpdateConflictBanner();
            SetDirty(false);
        }
        finally
        {
            _suppressDirtyEvents = false;
        }
    }

    public void UpdateRuntimeState(string activeHotkey, bool isPaused, IReadOnlyList<string> errors)
    {
        _isPaused = isPaused;
        _lastErrors = errors;
        PauseButton.Content = Loc.T(isPaused ? "BtnResume" : "BtnPause");

        if (isPaused)
        {
            StatusPillBorder.Background = BrushWarnBg;
            StatusPillBorder.BorderBrush = BrushWarnBorder;
            StatusDot.Fill = BrushWarnDot;
            StatusPillText.Foreground = BrushWarnText;
            StatusPillText.Text = Loc.T("StatusPaused");
        }
        else if (errors.Count == 0)
        {
            StatusPillBorder.Background = BrushPrimaryBg;
            StatusPillBorder.BorderBrush = BrushPrimaryBorder;
            StatusDot.Fill = BrushPrimaryDot;
            StatusPillText.Foreground = BrushPrimaryText;
            StatusPillText.Text = Loc.F("StatusActive", FormatHotkeyCompact(activeHotkey));
        }
        else
        {
            StatusPillBorder.Background = BrushWarnBg;
            StatusPillBorder.BorderBrush = BrushWarnBorder;
            StatusDot.Fill = BrushWarnDot;
            StatusPillText.Foreground = BrushWarnText;
            StatusPillText.Text = Loc.T("StatusWarning");
            SetFeedback(errors[0], BrushWarnDot);
        }
    }

    public void BringToFrontAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }

        RefreshMonitors();
    }

    public void ForceClose()
    {
        _forceExit = true;
        Close();
    }

    private void RenderAllRecorders()
    {
        string unassigned = Loc.T("Unassigned");
        RenderKeycaps(PrimaryKeycapsPanel, _draft.Hotkey, false, "Alt+Q");
        RenderKeycaps(SwapKeycapsPanel, _draft.SwapMonitorsHotkey, false, unassigned);
        RenderKeycaps(PrevKeycapsPanel, _draft.PreviousMonitorHotkey, false, unassigned);
        RenderKeycaps(JumpCursorKeycapsPanel, _draft.JumpCursorHotkey, false, unassigned);
        RenderKeycaps(SnapLeftKeycapsPanel, _draft.SnapLeftHotkey, false, unassigned);
        RenderKeycaps(SnapRightKeycapsPanel, _draft.SnapRightHotkey, false, unassigned);
        RenderKeycaps(ToggleMaxKeycapsPanel, _draft.ToggleMaximizeHotkey, false, unassigned);
        RenderKeycaps(NewAppKeycapsPanel, _newAppHotkey, false, Loc.T("ChooseHotkey"));
    }

    private void RefreshMonitors()
    {
        IReadOnlyList<WindowMover.MonitorDisplayInfo> monitors = WindowMover.GetConnectedMonitors();
        MonitorStageCanvas.Children.Clear();

        if (monitors.Count == 0)
        {
            var err = new TextBlock
            {
                Text = Loc.T("MonitorsReadError"),
                Foreground = BrushWarnDot,
                FontSize = 12
            };
            Canvas.SetLeft(err, 230);
            Canvas.SetTop(err, 44);
            MonitorStageCanvas.Children.Add(err);
            return;
        }

        bool allSameDpi = monitors.Select(m => m.ScalePercent).Distinct().Count() == 1;
        bool allSameWorkSize = monitors
            .Select(m => (m.WorkArea.Width, m.WorkArea.Height))
            .Distinct()
            .Count() == 1;

        if (monitors.Count >= 2 && allSameDpi && allSameWorkSize)
        {
            FastPathBadgeText.Text = Loc.T("FastPathSameDpiSize");
            FastPathBadge.Background = BrushFastBg;
            FastPathBadge.BorderBrush = BrushFastBorder;
            FastPathBadgeText.Foreground = BrushFastText;
        }
        else if (monitors.Count >= 2 && allSameDpi)
        {
            FastPathBadgeText.Text = Loc.T("FastPathSameDpiDiffRes");
            FastPathBadge.Background = BrushFastBg;
            FastPathBadge.BorderBrush = BrushFastBorder;
            FastPathBadgeText.Foreground = BrushFastText;
        }
        else if (monitors.Count >= 2)
        {
            FastPathBadgeText.Text = Loc.T("FastPathMixedDpi");
            FastPathBadge.Background = BrushMixedBg;
            FastPathBadge.BorderBrush = BrushMixedBorder;
            FastPathBadgeText.Foreground = BrushMixedText;
        }
        else
        {
            FastPathBadgeText.Text = Loc.T("SingleMonitorBadge");
            FastPathBadge.Background = BrushWarnBg;
            FastPathBadge.BorderBrush = BrushWarnBorder;
            FastPathBadgeText.Foreground = BrushWarnDot;
        }

        IReadOnlyList<MonitorStageItem> layout = WindowMover.CalculateMonitorStageLayout(
            monitors, MonitorStageCanvas.Width, MonitorStageCanvas.Height, padding: 12);

        foreach (MonitorStageItem item in layout)
        {
            WindowMover.MonitorDisplayInfo m = item.Monitor;
            double gap = monitors.Count > 1 ? 4.0 : 0.0;
            double drawW = Math.Max(28, item.Width - gap);
            double drawH = Math.Max(28, item.Height - gap);

            var screen = new Border
            {
                Width = drawW,
                Height = drawH,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(m.IsPrimary ? 1.8 : 1.2),
                BorderBrush = m.IsPrimary ? BrushCyan : BrushSlateLine,
                Background = m.IsPrimary
                    ? Freeze(new LinearGradientBrush(
                        System.Windows.Media.Color.FromRgb(17, 32, 50),
                        System.Windows.Media.Color.FromRgb(11, 15, 24),
                        new System.Windows.Point(0, 0),
                        new System.Windows.Point(1, 1)))
                    : Freeze(new LinearGradientBrush(
                        System.Windows.Media.Color.FromRgb(17, 23, 35),
                        System.Windows.Media.Color.FromRgb(11, 15, 24),
                        new System.Windows.Point(0, 0),
                        new System.Windows.Point(1, 1))),
                ToolTip = Loc.F("MonitorTooltip",
                    m.Index,
                    m.IsPrimary ? Loc.T("MonitorPrimarySuffix") : string.Empty,
                    m.Width,
                    m.Height,
                    m.ScalePercent)
            };

            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };

            var header = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            header.Children.Add(new Border
            {
                Width = 17,
                Height = 17,
                CornerRadius = new CornerRadius(9),
                Background = m.IsPrimary ? BrushCyan : BrushSlateFill,
                Child = new TextBlock
                {
                    Text = m.Index.ToString(),
                    Foreground = m.IsPrimary ? BrushBgIdle : BrushLightText,
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
            if (m.IsPrimary && item.Width >= 78)
            {
                header.Children.Add(new TextBlock
                {
                    Text = Loc.T("PrimaryTag"),
                    Foreground = BrushFastText,
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            stack.Children.Add(header);

            if (item.Height >= 52 && item.Width >= 82)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"{m.Width}×{m.Height}",
                    Foreground = BrushLightText,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Margin = new Thickness(0, 3, 0, 1)
                });
            }

            if (item.Height >= 64 && item.Width >= 60)
            {
                stack.Children.Add(new Border
                {
                    Background = BrushBadgeFill,
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 0.5, 5, 0.5),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = $"%{m.ScalePercent}",
                        Foreground = BrushMutedText,
                        FontSize = 9,
                        FontWeight = FontWeights.SemiBold
                    }
                });
            }

            screen.Child = stack;
            Canvas.SetLeft(screen, item.X + gap / 2.0);
            Canvas.SetTop(screen, item.Y + gap / 2.0);
            MonitorStageCanvas.Children.Add(screen);
        }
    }

    private void RefreshRunningApps()
    {
        string current = AppProcessCombo.Text;
        IReadOnlyList<string> apps = WindowMover.GetRunningAppNames();
        AppProcessCombo.Items.Clear();
        foreach (string app in apps)
        {
            AppProcessCombo.Items.Add(app);
        }

        AppProcessCombo.Text = current;
    }

    private void RebuildAppHotkeyRows()
    {
        AppHotkeysRowsPanel.Children.Clear();
        AppCountBadgeText.Text = _draft.AppHotkeys.Count.ToString();
        EmptyAppsState.Visibility = _draft.AppHotkeys.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        for (int i = 0; i < _draft.AppHotkeys.Count; i++)
        {
            int index = i;
            AppHotkeyBinding binding = _draft.AppHotkeys[i];

            var rowBorder = new Border
            {
                Background = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 19, 29))),
                BorderBrush = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 41, 59))),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var keysPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderKeycaps(keysPanel, binding.Hotkey, false, string.Empty);
            Grid.SetColumn(keysPanel, 0);

            var arrow = new TextBlock
            {
                Text = "→",
                Foreground = BrushCyan,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(10, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(arrow, 1);

            var procText = new TextBlock
            {
                Text = binding.ProcessName,
                Foreground = BrushLightText,
                FontSize = 12.8,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(procText, 2);

            var modeBadge = new Border
            {
                Background = binding.SummonToActiveMonitor ? BrushFastBg : BrushBadgeFill,
                BorderBrush = binding.SummonToActiveMonitor ? BrushFastBorder : BrushSlateLine,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = Loc.T(binding.SummonToActiveMonitor ? "ModeSummonPush" : "ModePush"),
                    Foreground = binding.SummonToActiveMonitor ? BrushFastText : BrushMutedText,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold
                }
            };
            Grid.SetColumn(modeBadge, 3);

            var removeBtn = new System.Windows.Controls.Button
            {
                Content = "×",
                Width = 26,
                Height = 26,
                FontSize = 14,
                Cursor = System.Windows.Input.Cursors.Hand,
                Style = (Style)FindResource("ChromeCloseButtonStyle"),
                ToolTip = Loc.T("TipRemoveHotkey")
            };
            removeBtn.Click += (_, _) =>
            {
                if (index >= 0 && index < _draft.AppHotkeys.Count)
                {
                    _draft.AppHotkeys.RemoveAt(index);
                    RebuildAppHotkeyRows();
                    UpdateConflictBanner();
                    SetDirty(true);
                }
            };
            Grid.SetColumn(removeBtn, 4);

            rowGrid.Children.Add(keysPanel);
            rowGrid.Children.Add(arrow);
            rowGrid.Children.Add(procText);
            rowGrid.Children.Add(modeBadge);
            rowGrid.Children.Add(removeBtn);

            rowBorder.Child = rowGrid;
            AppHotkeysRowsPanel.Children.Add(rowBorder);
        }
    }

    private static string FormatHotkeyCompact(string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
        {
            return string.Empty;
        }

        string[] parts = hotkey.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return string.Join("+", parts.Select(HotkeyManager.GetKeyDisplayLabel));
    }

    private static void RenderKeycaps(
        StackPanel panel,
        string hotkey,
        bool isRecording,
        string emptyText,
        string? recordingHint = null)
    {
        panel.Children.Clear();

        if (isRecording)
        {
            panel.Children.Add(new TextBlock
            {
                Text = recordingHint ?? Loc.T("PressKeys"),
                Foreground = BrushFastText,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            return;
        }

        if (string.IsNullOrWhiteSpace(hotkey))
        {
            panel.Children.Add(new TextBlock
            {
                Text = emptyText,
                Foreground = BrushDimText,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });
            return;
        }

        string[] tokens = hotkey.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < tokens.Length; i++)
        {
            if (i > 0)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = "+",
                    Foreground = BrushDimText,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(4, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            panel.Children.Add(new Border
            {
                Background = BrushKeycapBg,
                BorderBrush = BrushKeycapBorder,
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7.5, 1.5, 7.5, 1.5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = HotkeyManager.GetKeyDisplayLabel(tokens[i]),
                    Foreground = BrushLightText,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                }
            });
        }
    }

    private (Border Border, StackPanel Panel, bool AllowEmpty, Func<string> Get, Action<string> Set, string EmptyText) ResolveRecorder(string tag)
    {
        string unassigned = Loc.T("Unassigned");
        return tag switch
        {
            "primary" => (PrimaryRecorderBorder, PrimaryKeycapsPanel, false, () => _draft.Hotkey, v => _draft.Hotkey = v, "Alt+Q"),
            "swap" => (SwapRecorderBorder, SwapKeycapsPanel, true, () => _draft.SwapMonitorsHotkey, v => _draft.SwapMonitorsHotkey = v, unassigned),
            "prev" => (PrevRecorderBorder, PrevKeycapsPanel, true, () => _draft.PreviousMonitorHotkey, v => _draft.PreviousMonitorHotkey = v, unassigned),
            "cursor" => (JumpCursorRecorderBorder, JumpCursorKeycapsPanel, true, () => _draft.JumpCursorHotkey, v => _draft.JumpCursorHotkey = v, unassigned),
            "snapLeft" => (SnapLeftRecorderBorder, SnapLeftKeycapsPanel, true, () => _draft.SnapLeftHotkey, v => _draft.SnapLeftHotkey = v, unassigned),
            "snapRight" => (SnapRightRecorderBorder, SnapRightKeycapsPanel, true, () => _draft.SnapRightHotkey, v => _draft.SnapRightHotkey = v, unassigned),
            "toggleMax" => (ToggleMaxRecorderBorder, ToggleMaxKeycapsPanel, true, () => _draft.ToggleMaximizeHotkey, v => _draft.ToggleMaximizeHotkey = v, unassigned),
            "app" => (NewAppRecorderBorder, NewAppKeycapsPanel, true, () => _newAppHotkey, v => _newAppHotkey = v, Loc.T("ChooseHotkey")),
            _ => throw new ArgumentOutOfRangeException(nameof(tag), tag, null)
        };
    }

    private void BeginRecording(string tag)
    {
        if (_activeRecorderTag == tag)
        {
            return;
        }

        if (_activeRecorderTag is not null)
        {
            EndRecording(_activeRecorderTag);
        }

        var r = ResolveRecorder(tag);
        _activeRecorderTag = tag;
        _setHotkeysSuspended(true);
        r.Border.BorderBrush = BrushBorderRecording;
        r.Border.Background = BrushBgRecording;
        RenderKeycaps(r.Panel, string.Empty, true, r.EmptyText);
    }

    private void EndRecording(string tag)
    {
        var r = ResolveRecorder(tag);
        if (_activeRecorderTag == tag)
        {
            _activeRecorderTag = null;
            _setHotkeysSuspended(false);
        }

        r.Border.BorderBrush = BrushBorderIdle;
        r.Border.Background = BrushBgIdle;
        RenderKeycaps(r.Panel, r.Get(), false, r.EmptyText);
    }

    private void Recorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border border && border.Tag is string tag)
        {
            border.Focus();
            Keyboard.Focus(border);
            BeginRecording(tag);
            e.Handled = true;
        }
    }

    private void Recorder_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Border border && border.Tag is string tag && _activeRecorderTag == tag)
        {
            EndRecording(tag);
        }
    }

    private void Recorder_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not Border border || border.Tag is not string tag)
        {
            return;
        }

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys mods = Keyboard.Modifiers;

        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
        {
            mods |= ModifierKeys.Windows;
        }

        if (_activeRecorderTag != tag)
        {
            if (key is Key.Enter or Key.Space && mods == ModifierKeys.None)
            {
                BeginRecording(tag);
                e.Handled = true;
            }

            return;
        }

        e.Handled = true;
        var r = ResolveRecorder(tag);

        if (key == Key.Escape && mods == ModifierKeys.None)
        {
            EndRecording(tag);
            return;
        }

        if (key is Key.Back or Key.Delete && mods == ModifierKeys.None && r.AllowEmpty)
        {
            r.Set(string.Empty);
            EndRecording(tag);
            if (tag != "app")
            {
                UpdateConflictBanner();
                SetDirty(true);
            }

            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            var preview = new List<string>(4);
            if ((mods & ModifierKeys.Control) != 0) preview.Add("Ctrl");
            if ((mods & ModifierKeys.Shift) != 0) preview.Add("Shift");
            if ((mods & ModifierKeys.Alt) != 0) preview.Add("Alt");
            if ((mods & ModifierKeys.Windows) != 0) preview.Add("Win");
            RenderKeycaps(r.Panel, string.Empty, true, r.EmptyText,
                recordingHint: preview.Count > 0 ? string.Join(" + ", preview) + " + ..." : null);
            return;
        }

        if (HotkeyManager.TryFormatFromWpfKey(mods, key, out string formatted))
        {
            r.Set(formatted);
            EndRecording(tag);
            if (tag != "app")
            {
                UpdateConflictBanner();
                SetDirty(true);
            }

            return;
        }

        RenderKeycaps(r.Panel, string.Empty, true, r.EmptyText, recordingHint: Loc.T("RecorderExample"));
    }

    private void ClearRecorder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            var r = ResolveRecorder(tag);
            r.Set(string.Empty);
            RenderKeycaps(r.Panel, string.Empty, false, r.EmptyText);
            UpdateConflictBanner();
            SetDirty(true);
        }
    }

    private void ResetPrimaryHotkey_Click(object sender, RoutedEventArgs e)
    {
        _draft.Hotkey = "Alt+Q";
        RenderKeycaps(PrimaryKeycapsPanel, _draft.Hotkey, false, "Alt+Q");
        UpdateConflictBanner();
        SetDirty(true);
    }

    private void SuggestSnapPreset_Click(object sender, RoutedEventArgs e)
    {
        _draft.SnapLeftHotkey = "Alt+A";
        _draft.SnapRightHotkey = "Alt+D";
        _draft.ToggleMaximizeHotkey = "Alt+F";
        RenderAllRecorders();
        UpdateConflictBanner();
        SetDirty(true);
        SetFeedback(Loc.T("SnapPresetApplied"), BrushMutedText);
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (ShortcutsTabContent is null || AppsTabContent is null || SettingsTabContent is null)
        {
            return;
        }

        ShortcutsTabContent.Visibility = ShortcutsTabButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AppsTabContent.Visibility = AppsTabButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsTabContent.Visibility = SettingsTabButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (AppsTabButton.IsChecked == true)
        {
            RefreshRunningApps();
        }
    }

    private void RefreshMonitors_Click(object sender, RoutedEventArgs e) => RefreshMonitors();

    private void RefreshApps_Click(object sender, RoutedEventArgs e) => RefreshRunningApps();

    private void TestSnap_Click(object sender, RoutedEventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        MoveOutcome outcome = WindowMover.MoveWindowHandle(hwnd, direction: 1, allowSelfProcess: true, followMouse: false);
        if (outcome == MoveOutcome.Moved)
        {
            SetFeedback(Loc.T("TestMoved"), BrushPrimaryDot);
        }
        else if (outcome == MoveOutcome.SingleMonitor)
        {
            SetFeedback(Loc.T("TestSingleMonitor"), BrushWarnDot);
        }
        else
        {
            SetFeedback(Loc.T("TestFailed"), BrushWarnDot);
        }
    }

    private void AddAppHotkey_Click(object sender, RoutedEventArgs e)
    {
        string hotkey = _newAppHotkey.Trim();
        string processName = Path.GetFileNameWithoutExtension(AppProcessCombo.Text.Trim());

        string parseError = string.Empty;
        if (string.IsNullOrWhiteSpace(hotkey) || !HotkeyManager.TryParseHotkey(hotkey, out _, out _, out parseError))
        {
            SetFeedback(string.IsNullOrWhiteSpace(hotkey) ? Loc.T("SelectHotkeyFirst") : parseError, BrushWarnDot);
            return;
        }

        if (string.IsNullOrWhiteSpace(processName))
        {
            SetFeedback(Loc.T("SelectProcessFirst"), BrushWarnDot);
            return;
        }

        int existingIndex = _draft.AppHotkeys.FindIndex(b =>
            string.Equals(b.Hotkey, hotkey, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            _draft.AppHotkeys[existingIndex].ProcessName = processName;
            _draft.AppHotkeys[existingIndex].SummonToActiveMonitor = NewAppSummonToggle.IsChecked == true;
        }
        else
        {
            _draft.AppHotkeys.Add(new AppHotkeyBinding
            {
                Hotkey = hotkey,
                ProcessName = processName,
                SummonToActiveMonitor = NewAppSummonToggle.IsChecked == true
            });
        }

        _newAppHotkey = string.Empty;
        AppProcessCombo.Text = string.Empty;
        RenderKeycaps(NewAppKeycapsPanel, string.Empty, false, Loc.T("ChooseHotkey"));
        RebuildAppHotkeyRows();
        UpdateConflictBanner();
        SetDirty(true);
        SetFeedback(Loc.T("AddedToList"), BrushMutedText);
    }

    private void AnySetting_Changed(object sender, RoutedEventArgs e)
    {
        if (!_suppressDirtyEvents)
        {
            SetDirty(true);
        }
    }

    private void ExcludedProcessesBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_suppressDirtyEvents)
        {
            SetDirty(true);
        }
    }

    private void UpdateConflictBanner()
    {
        List<string> conflicts = _draft.FindDuplicateHotkeys();
        if (conflicts.Count == 0)
        {
            ConflictBanner.Visibility = Visibility.Collapsed;
            ConflictBannerText.Text = string.Empty;
        }
        else
        {
            ConflictBanner.Visibility = Visibility.Visible;
            ConflictBannerText.Text = "⚠ " + string.Join(" ", conflicts);
        }
    }

    private void SetDirty(bool dirty)
    {
        _isDirty = dirty;
        DirtyBadge.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveAndApply_Click(object sender, RoutedEventArgs e)
    {
        if (!HotkeyManager.TryParseHotkey(_draft.Hotkey, out _, out _, out string primaryError))
        {
            SetFeedback(primaryError, BrushDanger);
            return;
        }

        List<string> duplicates = _draft.FindDuplicateHotkeys();
        if (duplicates.Count > 0)
        {
            UpdateConflictBanner();
            SetFeedback(duplicates[0], BrushDanger);
            return;
        }

        _draft.FollowMouse = FollowMouseToggle.IsChecked == true;
        _draft.IgnoreFullscreenApps = GameGuardToggle.IsChecked == true;
        _draft.MinimizeToTrayOnClose = MinimizeToTrayToggle.IsChecked == true;
        _draft.ExcludedProcesses = ExcludedProcessesBox.Text
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => Path.GetFileNameWithoutExtension(p))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        try
        {
            _draft.Save();
        }
        catch (Exception ex)
        {
            SetFeedback(Loc.F("SaveFailed", ex.Message), BrushDanger);
            return;
        }

        if (!StartupManager.SetEnabled(StartupToggle.IsChecked == true, out string? startupError) &&
            !string.IsNullOrWhiteSpace(startupError))
        {
            SetFeedback(startupError, BrushWarnDot);
            return;
        }

        List<string> applyErrors = _applyConfig(_draft.Clone());
        _appliedSnapshot = _draft.Clone();
        SetDirty(false);
        UpdateConflictBanner();
        RefreshMonitors();

        if (applyErrors.Count == 0)
        {
            SetFeedback(Loc.T("SaveSuccess"), BrushPrimaryDot);
        }
        else
        {
            SetFeedback(string.Join(" ", applyErrors), BrushWarnDot);
        }
    }

    private void TogglePause_Click(object sender, RoutedEventArgs e) => _setPaused(!_isPaused);

    private void RelaunchAdmin_Click(object sender, RoutedEventArgs e) => _relaunchAdmin();

    private void HideToTray_Click(object sender, RoutedEventArgs e)
    {
        _forceExit = true;
        Close();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_appliedSnapshot.MinimizeToTrayOnClose)
        {
            Close();
        }
        else
        {
            _requestExit();
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => _requestExit();

    private void SetFeedback(string message, System.Windows.Media.Brush color)
    {
        FeedbackText.Text = message;
        FeedbackText.Foreground = color;
    }
}
