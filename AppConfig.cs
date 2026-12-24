using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MonitorSnap;

public sealed class AppHotkeyBinding
{
    public string Hotkey { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public bool SummonToActiveMonitor { get; set; } = true;
}

public sealed class AppConfig
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private static string? _resolvedConfigPath;

    public string Hotkey { get; set; } = "Alt+Q";
    public string Language { get; set; } = Loc.Auto;
    public string PreviousMonitorHotkey { get; set; } = string.Empty;
    public string SwapMonitorsHotkey { get; set; } = "Alt+Shift+Q";
    public string SnapLeftHotkey { get; set; } = string.Empty;
    public string SnapRightHotkey { get; set; } = string.Empty;
    public string ToggleMaximizeHotkey { get; set; } = string.Empty;
    public string JumpCursorHotkey { get; set; } = string.Empty;
    public bool FollowMouse { get; set; }
    public bool IgnoreFullscreenApps { get; set; } = true;
    public List<string> ExcludedProcesses { get; set; } = [];
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public List<AppHotkeyBinding> AppHotkeys { get; set; } = [];

    public static string ConfigPath => _resolvedConfigPath ??= ResolveConfigPath();

    private static string ResolveConfigPath()
    {
        string portablePath = Path.Combine(AppContext.BaseDirectory, "config.json");
        try
        {
            if (File.Exists(portablePath))
            {
                using FileStream fs = new(portablePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
                return portablePath;
            }

            string probe = Path.Combine(AppContext.BaseDirectory, $".write-probe-{Environment.ProcessId}.tmp");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return portablePath;
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (IOException)
        {
        }

        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MonitorSnap");
        Directory.CreateDirectory(appDataDir);
        return Path.Combine(appDataDir, "config.json");
    }

    public static AppConfig CreateDefault() => new();

    public AppConfig Clone() => new()
    {
        Hotkey = Hotkey,
        Language = Language,
        PreviousMonitorHotkey = PreviousMonitorHotkey,
        SwapMonitorsHotkey = SwapMonitorsHotkey,
        SnapLeftHotkey = SnapLeftHotkey,
        SnapRightHotkey = SnapRightHotkey,
        ToggleMaximizeHotkey = ToggleMaximizeHotkey,
        JumpCursorHotkey = JumpCursorHotkey,
        FollowMouse = FollowMouse,
        IgnoreFullscreenApps = IgnoreFullscreenApps,
        ExcludedProcesses = [.. ExcludedProcesses],
        MinimizeToTrayOnClose = MinimizeToTrayOnClose,
        AppHotkeys = AppHotkeys
            .Select(b => new AppHotkeyBinding
            {
                Hotkey = b.Hotkey,
                ProcessName = b.ProcessName,
                SummonToActiveMonitor = b.SummonToActiveMonitor
            })
            .ToList()
    };

    public void Save(string? path = null)
    {
        string targetPath = path ?? ConfigPath;
        string? directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(this, SerializerOptions) + Environment.NewLine;
        string tempPath = targetPath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, targetPath, overwrite: true);
    }

    public static AppConfig LoadOrCreate(out string? warning) =>
        LoadOrCreate(ConfigPath, out warning);

    public static AppConfig LoadOrCreate(string path, out string? warning)
    {
        warning = null;

        if (!File.Exists(path))
        {
            var defaults = CreateDefault();
            try
            {
                defaults.Save(path);
            }
            catch (Exception ex)
            {
                warning = Loc.F("CfgCreateFailed", ex.Message);
            }

            return defaults;
        }

        try
        {
            string raw = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<AppConfig>(raw, SerializerOptions);
            if (loaded is null)
            {
                warning = Loc.T("CfgEmpty");
                return CreateDefault();
            }

            if (string.IsNullOrWhiteSpace(loaded.Hotkey))
            {
                loaded.Hotkey = "Alt+Q";
                warning = Loc.T("CfgBlankHotkey");
            }

            loaded.Language = Loc.NormalizeLanguage(loaded.Language);
            loaded.PreviousMonitorHotkey ??= string.Empty;
            loaded.SwapMonitorsHotkey ??= string.Empty;
            loaded.SnapLeftHotkey ??= string.Empty;
            loaded.SnapRightHotkey ??= string.Empty;
            loaded.ToggleMaximizeHotkey ??= string.Empty;
            loaded.JumpCursorHotkey ??= string.Empty;
            loaded.ExcludedProcesses ??= [];
            loaded.AppHotkeys ??= [];
            return loaded;
        }
        catch (Exception ex)
        {
            warning = Loc.F("CfgReadFailed", ex.Message);
            return CreateDefault();
        }
    }

    public List<string> FindDuplicateHotkeys()
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var conflicts = new List<string>();

        void Check(string? hotkey, string label)
        {
            if (string.IsNullOrWhiteSpace(hotkey))
            {
                return;
            }

            string normalized = hotkey.Trim();
            if (seen.TryGetValue(normalized, out string? existingLabel))
            {
                conflicts.Add(Loc.F("ConflictFormat", normalized, existingLabel, label));
            }
            else
            {
                seen[normalized] = label;
            }
        }

        Check(Hotkey, Loc.T("LabelPrimary"));
        Check(PreviousMonitorHotkey, Loc.T("LabelPrev"));
        Check(SwapMonitorsHotkey, Loc.T("LabelSwap"));
        Check(SnapLeftHotkey, Loc.T("LabelSnapLeft"));
        Check(SnapRightHotkey, Loc.T("LabelSnapRight"));
        Check(ToggleMaximizeHotkey, Loc.T("LabelToggleMax"));
        Check(JumpCursorHotkey, Loc.T("LabelJumpCursor"));

        foreach (AppHotkeyBinding binding in AppHotkeys)
        {
            if (!string.IsNullOrWhiteSpace(binding.Hotkey) && !string.IsNullOrWhiteSpace(binding.ProcessName))
            {
                Check(binding.Hotkey, binding.ProcessName.Trim());
            }
        }

        return conflicts;
    }
}
