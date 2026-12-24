using System.IO;
using MonitorSnap;
using Xunit;

namespace MonitorSnap.Tests;

public class AppConfigTests
{
    private static string NewTempPath() =>
        Path.Combine(Path.GetTempPath(), $"monitorsnap-config-{Guid.NewGuid():N}.json");

    [Fact]
    public void LoadOrCreate_MissingFile_CreatesDefaults()
    {
        string path = NewTempPath();
        try
        {
            AppConfig config = AppConfig.LoadOrCreate(path, out string? warning);

            Assert.Null(warning);
            Assert.True(File.Exists(path));
            Assert.Equal("Alt+Q", config.Hotkey);
            Assert.Equal("Alt+Shift+Q", config.SwapMonitorsHotkey);
            Assert.True(config.IgnoreFullscreenApps);
            Assert.True(config.MinimizeToTrayOnClose);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void LoadOrCreate_CorruptJson_FallsBackWithWarning()
    {
        string path = NewTempPath();
        try
        {
            File.WriteAllText(path, "{ broken json !!!");
            AppConfig config = AppConfig.LoadOrCreate(path, out string? warning);

            Assert.NotNull(warning);
            Assert.Equal("Alt+Q", config.Hotkey);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void LoadOrCreate_BlankHotkey_RestoresDefaultWithWarning()
    {
        string path = NewTempPath();
        try
        {
            File.WriteAllText(path, """{ "hotkey": "   " }""");
            AppConfig config = AppConfig.LoadOrCreate(path, out string? warning);

            Assert.NotNull(warning);
            Assert.Equal("Alt+Q", config.Hotkey);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void SaveAndLoadOrCreate_PreservesAllV2FieldsAtomically()
    {
        string path = NewTempPath();
        try
        {
            var original = new AppConfig
            {
                Hotkey = "Alt+E",
                Language = "de",
                PreviousMonitorHotkey = "Alt+W",
                SwapMonitorsHotkey = "Alt+Shift+E",
                SnapLeftHotkey = "Alt+A",
                SnapRightHotkey = "Alt+D",
                ToggleMaximizeHotkey = "Alt+F",
                JumpCursorHotkey = "Alt+C",
                FollowMouse = true,
                IgnoreFullscreenApps = false,
                ExcludedProcesses = ["cs2", "valorant"],
                MinimizeToTrayOnClose = false,
                AppHotkeys =
                [
                    new AppHotkeyBinding { Hotkey = "Alt+1", ProcessName = "WindowsTerminal", SummonToActiveMonitor = false }
                ]
            };

            original.Save(path);
            Assert.False(File.Exists(path + ".tmp"));

            AppConfig reloaded = AppConfig.LoadOrCreate(path, out string? warning);

            Assert.Null(warning);
            Assert.Equal("Alt+E", reloaded.Hotkey);
            Assert.Equal("de", reloaded.Language);
            Assert.Equal("Alt+W", reloaded.PreviousMonitorHotkey);
            Assert.Equal("Alt+Shift+E", reloaded.SwapMonitorsHotkey);
            Assert.Equal("Alt+A", reloaded.SnapLeftHotkey);
            Assert.Equal("Alt+D", reloaded.SnapRightHotkey);
            Assert.Equal("Alt+F", reloaded.ToggleMaximizeHotkey);
            Assert.Equal("Alt+C", reloaded.JumpCursorHotkey);
            Assert.True(reloaded.FollowMouse);
            Assert.False(reloaded.IgnoreFullscreenApps);
            Assert.Equal(["cs2", "valorant"], reloaded.ExcludedProcesses);
            Assert.False(reloaded.MinimizeToTrayOnClose);
            Assert.Single(reloaded.AppHotkeys);
            Assert.Equal("Alt+1", reloaded.AppHotkeys[0].Hotkey);
            Assert.Equal("WindowsTerminal", reloaded.AppHotkeys[0].ProcessName);
            Assert.False(reloaded.AppHotkeys[0].SummonToActiveMonitor);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void FindDuplicateHotkeys_DetectsCaseInsensitiveConflicts()
    {
        var config = new AppConfig
        {
            Hotkey = "Alt+Q",
            SwapMonitorsHotkey = "alt+q",
            SnapLeftHotkey = "Alt+A",
            AppHotkeys =
            [
                new AppHotkeyBinding { Hotkey = "Alt+a", ProcessName = "chrome" }
            ]
        };

        List<string> conflicts = config.FindDuplicateHotkeys();

        Assert.Equal(2, conflicts.Count);
    }
}
