using Keincheck.Hub;
using Xunit;

namespace Keincheck.Tests;

/// <summary>
/// <see cref="HubInstallLocation"/>: the paths a Linux AppImage hub hands out must outlive the
/// hub. Its own directory is a FUSE mount that is gone the moment it exits, so an MCP config or
/// autostart entry pointing into it stops working after the first quit. These pin the two
/// decisions that prevent that: when the hub counts as an AppImage, and the persistent shim copy.
/// </summary>
public sealed class HubInstallLocationTests
{
    private const string Image = "/home/user/Applications/Keincheck.Hub.AppImage";
    private const string Mount = "/tmp/.mount_KeinchFNHgdC";

    [Theory]
    [InlineData(Mount)]
    [InlineData(Mount + "/")]
    public void A_Hub_Running_From_The_Mount_Is_That_AppImage(string appDir)
    {
        Assert.Equal(Image, HubInstallLocation.AppImagePath(Image, appDir, Mount + "/usr/bin/Keincheck.Hub"));
    }

    [Fact]
    public void Variables_Inherited_From_Another_AppImage_Do_Not_Count()
    {
        // A hub started from a terminal inside some other AppImage (an editor, say) inherits
        // that image's APPIMAGE and APPDIR. Linking to it would hand the AI client someone
        // else's application.
        Assert.Null(HubInstallLocation.AppImagePath(
            "/home/user/Applications/Editor.AppImage", "/tmp/.mount_EditorXyz",
            "/home/user/src/Keincheck/Keincheck.Hub/bin/Debug/net10.0/Keincheck.Hub"));
    }

    [Fact]
    public void A_Mount_Whose_Name_Merely_Starts_The_Same_Does_Not_Count()
    {
        Assert.Null(HubInstallLocation.AppImagePath(Image, "/tmp/.mount_Keinch", Mount + "/usr/bin/Keincheck.Hub"));
    }

    [Theory]
    [InlineData(null, Mount, Mount + "/usr/bin/Keincheck.Hub")]
    [InlineData(Image, null, Mount + "/usr/bin/Keincheck.Hub")]
    [InlineData(Image, Mount, null)]
    [InlineData("", Mount, Mount + "/usr/bin/Keincheck.Hub")]
    public void Without_Both_Variables_And_A_Process_Path_It_Is_Not_An_AppImage(
        string? appImage, string? appDir, string? processPath)
    {
        Assert.Null(HubInstallLocation.AppImagePath(appImage, appDir, processPath));
    }

    [Fact]
    public void The_Shim_Copy_And_The_Link_Are_Installed_And_Kept_Current()
    {
        // Symlinks and Unix permissions: this is the Linux code path and only runs there (and
        // on macOS, which has both).
        if (OperatingSystem.IsWindows())
            return;

        var root = Directory.CreateTempSubdirectory("kc-stable-shim-").FullName;
        try
        {
            var mount = Path.Combine(root, "mount");
            Directory.CreateDirectory(mount);
            var bundled = Path.Combine(mount, "keincheck-connect");
            File.WriteAllBytes(bundled, new byte[] { 1, 2, 3 });
            var image = Path.Combine(root, "Keincheck.Hub.AppImage");
            File.WriteAllBytes(image, new byte[] { 9 });
            var bin = Path.Combine(root, "data", "Keincheck", "bin");

            var shim = HubInstallLocation.InstallStableShim(bundled, image, bin);

            Assert.Equal(Path.Combine(bin, "keincheck-connect"), shim);
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(shim));
            Assert.True(File.GetUnixFileMode(shim).HasFlag(UnixFileMode.UserExecute), "the copy must be executable");
            var link = Path.Combine(bin, HubInstallLocation.HubLinkName);
            Assert.Equal(image, new FileInfo(link).LinkTarget);

            // Unchanged: nothing is rewritten, so a hub that starts every login does not churn it.
            var written = File.GetLastWriteTimeUtc(shim);
            Thread.Sleep(50);
            HubInstallLocation.InstallStableShim(bundled, image, bin);
            Assert.Equal(written, File.GetLastWriteTimeUtc(shim));

            // An update ships a new shim, and the user may have moved the image: both follow.
            File.WriteAllBytes(bundled, new byte[] { 4, 5, 6, 7 });
            var moved = Path.Combine(root, "elsewhere.AppImage");
            File.Move(image, moved);
            HubInstallLocation.InstallStableShim(bundled, moved, bin);

            Assert.Equal(new byte[] { 4, 5, 6, 7 }, File.ReadAllBytes(shim));
            Assert.Equal(moved, new FileInfo(link).LinkTarget);
            Assert.Equal(
                new[] { HubInstallLocation.HubLinkName, "keincheck-connect" },
                Directory.EnumerateFileSystemEntries(bin).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
