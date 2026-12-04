using System.Diagnostics;
using System.Runtime.Versioning;

namespace Keincheck.Hub;

/// <summary>
/// The paths the hub hands to things that run <b>after it has exited</b>: the command an AI
/// client's MCP config launches (<c>keincheck-connect</c>), the login-startup entry, and the hub
/// the client packages' build targets call to enroll an app. Each of those stores a path, so the
/// path has to outlive this process.
/// </summary>
/// <remarks>
/// <para>
/// On Windows and macOS the process's own location already does. Velopack installs into
/// <c>%LOCALAPPDATA%\Keincheck.Hub\current</c> on Windows and into the <c>.app</c> bundle on
/// macOS, and an update replaces the files in place without moving them.
/// </para>
/// <para>
/// A Linux AppImage does not. Its runtime mounts the image at a fresh <c>/tmp/.mount_*</c>
/// directory on every launch and unmounts it when the process exits, so every path under
/// <see cref="AppContext.BaseDirectory"/> disappears the moment the hub quits: exactly when an
/// AI client needs the shim to start it again. The one durable file is the <c>.AppImage</c>
/// itself, whose path the runtime passes in <c>APPIMAGE</c>, and a Velopack update rewrites that
/// file in place. So for an AppImage the hub records:
/// </para>
/// <list type="bullet">
///   <item>the <c>.AppImage</c> as the program to start at login;</item>
///   <item>a copy of the shim in <see cref="StableBinDirectory"/>, refreshed on every start so
///         it tracks updates, beside a <see cref="HubLinkName"/> symlink to the <c>.AppImage</c>.
///         The shim needs no special case for this: it already looks for the hub beside itself,
///         and starting the link starts the hub from a mount of its own, which lives exactly as
///         long as that hub does.</item>
/// </list>
/// <para>
/// Copying the shim out, rather than making the <c>.AppImage</c> itself act as the shim, keeps
/// the AI client's start-up cheap: the shim is a small Native AOT binary, whereas going through
/// the image would mount it and boot the hub's .NET runtime for every connection.
/// </para>
/// </remarks>
public static class HubInstallLocation
{
    /// <summary>
    /// The name of the link to the <c>.AppImage</c> in <see cref="StableBinDirectory"/>. It is the
    /// name the shim's co-located probe looks for, and the name the build targets default to.
    /// </summary>
    public const string HubLinkName = "Keincheck.Hub";

    /// <summary>The shim's file name on this platform.</summary>
    public static string ShimFileName => OperatingSystem.IsWindows() ? "keincheck-connect.exe" : "keincheck-connect";

    /// <summary>
    /// The <c>.AppImage</c> this process was started from, or <c>null</c> when it was not started
    /// from one (every Windows and macOS hub, and a Linux hub run from a build or an extracted
    /// image).
    /// </summary>
    public static string? AppImagePath()
    {
        if (!OperatingSystem.IsLinux())
            return null;

        var path = AppImagePath(
            Environment.GetEnvironmentVariable("APPIMAGE"),
            Environment.GetEnvironmentVariable("APPDIR"),
            Environment.ProcessPath);
        return path is not null && File.Exists(path) ? path : null;
    }

    /// <summary>The decision behind <see cref="AppImagePath()"/>, without the file system.</summary>
    internal static string? AppImagePath(string? appImage, string? appDir, string? processPath)
    {
        if (string.IsNullOrWhiteSpace(appImage)
            || string.IsNullOrWhiteSpace(appDir)
            || string.IsNullOrWhiteSpace(processPath))
        {
            return null;
        }

        // Both variables are inherited by every descendant of an AppImage'd process, so a hub
        // started from a terminal inside some other AppImage (an editor, say) sees THAT image's
        // values. Recording a link to someone else's application would be worse than recording
        // nothing, so they only count when this executable really runs from the mount they name.
        var mount = appDir.TrimEnd('/') + "/";
        return processPath.StartsWith(mount, StringComparison.Ordinal) ? appImage : null;
    }

    /// <summary>
    /// The program to record for starting the hub later: the <c>.AppImage</c> when the hub runs
    /// from one, otherwise this process's own executable. <c>null</c> when neither is known.
    /// </summary>
    public static string? HubLaunchPath()
    {
        if (AppImagePath() is { } appImage)
            return appImage;

        // Prefer the real host executable (Process.MainModule) over the managed dll path so the
        // recorded path is directly launchable. On Windows that means insisting on a .exe; the
        // POSIX hosts are extension-less, so any non-empty path from the process itself is the
        // right answer there.
        try
        {
            var path = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(path)
                && (!OperatingSystem.IsWindows() || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            {
                return path;
            }
        }
        catch { /* fall through */ }

        var entry = Environment.ProcessPath;
        return string.IsNullOrEmpty(entry) ? null : entry;
    }

    /// <summary>
    /// Where an AppImage hub keeps its persistent shim copy and the link to the <c>.AppImage</c>:
    /// <c>$XDG_DATA_HOME/Keincheck/bin</c>, which is <c>~/.local/share/Keincheck/bin</c> unless the
    /// user moved their data directory. <c>Keincheck.Client.targets</c> and
    /// <c>Keincheck.Remote.targets</c> default to the link in here on Linux, so keep them in step.
    /// <c>null</c> when the user has no home directory to put it in.
    /// </summary>
    public static string? StableBinDirectory()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(data) ? null : Path.Combine(data, "Keincheck", "bin");
    }

    /// <summary>
    /// For a hub running from an AppImage, makes sure <see cref="StableBinDirectory"/> holds a
    /// current copy of the shim and a link to the <c>.AppImage</c>, and returns the copy's path.
    /// Returns <c>null</c> when this hub is not an AppImage, or the copy could not be made.
    /// Never throws.
    /// </summary>
    public static string? EnsureStableShim(Action<string>? log = null)
    {
        if (!OperatingSystem.IsLinux())
            return null;

        try
        {
            if (AppImagePath() is not { } appImage || StableBinDirectory() is not { } binDir)
                return null;

            var bundled = Path.Combine(AppContext.BaseDirectory, ShimFileName);
            if (!File.Exists(bundled))
            {
                log?.Invoke($"no {ShimFileName} inside the AppImage at {bundled}; nothing to install");
                return null;
            }

            return InstallStableShim(bundled, appImage, binDir);
        }
        catch (Exception ex)
        {
            log?.Invoke($"could not install a persistent {ShimFileName} copy: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Copies <paramref name="bundledShim"/> into <paramref name="binDir"/> unless an identical
    /// copy is already there, and points the <see cref="HubLinkName"/> link beside it at
    /// <paramref name="appImage"/>. Returns the copy's path.
    /// </summary>
    /// <remarks>
    /// Both are replaced by renaming a finished temporary file over the old one, never by
    /// writing in place. An AI session can be running the old shim at this very moment, and
    /// Linux refuses to open a running executable for writing; a rename just swaps the directory
    /// entry and leaves the running process its old file.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    internal static string InstallStableShim(string bundledShim, string appImage, string binDir)
    {
        Directory.CreateDirectory(binDir);

        var shim = Path.Combine(binDir, Path.GetFileName(bundledShim));
        if (!SameContents(bundledShim, shim))
        {
            ReplaceAtomically(shim, temp =>
            {
                File.Copy(bundledShim, temp);
                File.SetUnixFileMode(temp,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            });
        }

        var link = Path.Combine(binDir, HubLinkName);
        if (!string.Equals(new FileInfo(link).LinkTarget, appImage, StringComparison.Ordinal))
            ReplaceAtomically(link, temp => File.CreateSymbolicLink(temp, appImage));

        return shim;
    }

    private static bool SameContents(string a, string b)
    {
        if (!File.Exists(b) || new FileInfo(a).Length != new FileInfo(b).Length)
            return false;
        return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    private static void ReplaceAtomically(string path, Action<string> create)
    {
        var temp = Path.Combine(
            Path.GetDirectoryName(path)!,
            $".{Path.GetFileName(path)}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");
        try
        {
            create(temp);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            // Gone after a successful move; only a failure leaves it behind.
            try { File.Delete(temp); } catch { /* best-effort */ }
        }
    }
}
