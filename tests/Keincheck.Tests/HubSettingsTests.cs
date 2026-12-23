using Keincheck.Hub;
using Xunit;

namespace Keincheck.Tests;

/// <summary>
/// Unit tests for <see cref="HubSettings"/> — the hub's tiny JSON-backed preference store.
/// The contract that matters: the default preserves the historical always-start behavior, a
/// mutation survives a reload, and a corrupt or missing file degrades to defaults instead of
/// throwing into startup.
/// </summary>
public sealed class HubSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "keincheck-settings-" + Guid.NewGuid().ToString("N"));

    private string Path_ => Path.Combine(_dir, "hub-settings.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
    }

    [Fact]
    public void Missing_File_Falls_Back_To_Defaults()
    {
        var settings = HubSettings.Open(Path_);

        Assert.True(settings.StartAtLogin);   // historical behavior: existing installs unaffected
        Assert.False(File.Exists(Path_));     // reading does not create the file
    }

    [Fact]
    public void Language_Round_Trips_Through_Disk()
    {
        HubSettings.Open(Path_).SetLanguage("zh-CN");

        Assert.Equal("zh-CN", HubSettings.Open(Path_).Language);
    }

    [Fact]
    public void HubStrings_Translate_And_Fall_Back_To_English()
    {
        try
        {
            HubStrings.Apply("zh-CN");
            Assert.Equal("打开 Hub 窗口", HubStrings.Get("Open hub window"));
            Assert.Equal("设为当前", HubStrings.Get("Make active"));
            Assert.Equal("正在 127.0.0.1:7423 上接受远程客户端连接。", HubStrings.Format("Accepting remote clients on {0}.", "127.0.0.1:7423"));

            HubStrings.Apply("en");
            Assert.Equal("Open hub window", HubStrings.Get("Open hub window"));
        }
        finally
        {
            HubStrings.Apply("en");
        }
    }

    [Fact]
    public void Setting_Round_Trips_Through_Disk()
    {
        HubSettings.Open(Path_).SetStartAtLogin(false);

        Assert.True(File.Exists(Path_));
        Assert.False(HubSettings.Open(Path_).StartAtLogin);
    }

    [Fact]
    public void Setting_Back_To_True_Round_Trips_Too()
    {
        var first = HubSettings.Open(Path_);
        first.SetStartAtLogin(false);
        first.SetStartAtLogin(true);

        Assert.True(HubSettings.Open(Path_).StartAtLogin);
    }

    [Fact]
    public void Corrupt_File_Falls_Back_To_Defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path_, "{ not valid json");

        var settings = HubSettings.Open(Path_);

        Assert.True(settings.StartAtLogin);
    }

    [Fact]
    public void Tray_Only_Defaults_Per_Platform()
    {
        // Windows and macOS guarantee a system tray; Linux does not, so a tray-only hub there
        // would be a process the user can neither open nor quit.
        Assert.Equal(!OperatingSystem.IsLinux(), HubSettings.Open(Path_).StartInTrayOnly);
    }

    [Fact]
    public void Tray_Only_Round_Trips_Through_Disk()
    {
        var flipped = !HubSettings.DefaultTrayOnly;

        HubSettings.Open(Path_).SetStartInTrayOnly(flipped);

        Assert.Equal(flipped, HubSettings.Open(Path_).StartInTrayOnly);
    }

    [Fact]
    public void Each_Setting_Persists_Without_Clobbering_The_Other()
    {
        var settings = HubSettings.Open(Path_);
        settings.SetStartAtLogin(false);
        settings.SetStartInTrayOnly(!HubSettings.DefaultTrayOnly);

        var reloaded = HubSettings.Open(Path_);
        Assert.False(reloaded.StartAtLogin);
        Assert.Equal(!HubSettings.DefaultTrayOnly, reloaded.StartInTrayOnly);
    }

    [Fact]
    public void File_From_An_Older_Hub_Keeps_Its_Choice_And_Defaults_The_Rest()
    {
        // The shape a pre-tray-toggle hub wrote. A property the file does not mention must
        // fall back to the platform default rather than to `default(bool)` — which on Windows
        // and macOS would silently turn a tray daemon into one that pops a window at login.
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path_, """{ "StartAtLogin": false }""");

        var settings = HubSettings.Open(Path_);

        Assert.False(settings.StartAtLogin);
        Assert.Equal(HubSettings.DefaultTrayOnly, settings.StartInTrayOnly);
    }

    [Fact]
    public void Unwritable_Path_Does_Not_Throw()
    {
        // A directory where the settings file should be: writing can only fail.
        Directory.CreateDirectory(Path_);

        var settings = HubSettings.Open(Path_);
        settings.SetStartAtLogin(false);

        Assert.False(settings.StartAtLogin); // in-memory value still flips
    }
}
