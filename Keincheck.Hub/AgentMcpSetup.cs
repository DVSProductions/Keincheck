using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Keincheck.Hub;

/// <summary>Which AI client's MCP configuration to write.</summary>
public enum AgentTarget
{
    /// <summary>Claude Code's user-scoped config (<c>~/.claude.json</c>), available in every project.</summary>
    ClaudeCode,

    /// <summary>Claude Desktop's config (<c>%APPDATA%\Claude\claude_desktop_config.json</c>).</summary>
    ClaudeDesktop,

    /// <summary>Kimi Code's user-level config (<c>~/.kimi-code/mcp.json</c>, or <c>$KIMI_CODE_HOME/mcp.json</c>).</summary>
    KimiCode,
}

/// <summary>What writing the config did.</summary>
public enum ConfigOutcome
{
    /// <summary>The <c>keincheck-hub</c> server was newly added.</summary>
    Added,

    /// <summary>An existing <c>keincheck-hub</c> entry was updated (e.g. the command path changed).</summary>
    Updated,

    /// <summary>The config already pointed at the current shim; nothing was written.</summary>
    AlreadyCurrent,

    /// <summary>The config could not be written (e.g. the existing file is not valid JSON).</summary>
    Failed,
}

/// <summary>The result of configuring one agent target.</summary>
public readonly record struct SetupResult(AgentTarget Target, ConfigOutcome Outcome, string Path, string Message);

/// <summary>
/// Registers the hub's stdio bridge (<c>keincheck-connect.exe</c>) as a <c>keincheck-hub</c>
/// MCP server in an AI client's configuration, so a user gets the AI↔hub link without
/// hand-editing JSON. Writes the config file directly (rather than shelling out to a CLI):
/// it is idempotent, needs no client CLI on PATH, and every supported client keeps its MCP
/// servers in the same <c>mcpServers</c> JSON shape.
/// </summary>
/// <remarks>
/// Every edit is a <b>safe merge</b> — existing servers and unrelated keys are preserved, and a
/// config that is not valid JSON is left untouched (reported as <see cref="ConfigOutcome.Failed"/>)
/// rather than clobbered. Clients read the file on their next start, so a restart is needed.
/// </remarks>
public static class AgentMcpSetup
{
    /// <summary>The MCP server name written into the client's config.</summary>
    public const string ServerName = "keincheck-hub";

    // ---------------------------------------------------------------- core merge

    /// <summary>
    /// Pure config transform: merges a <c>stdio</c> server named <paramref name="serverName"/>
    /// pointing at <paramref name="command"/> into <paramref name="existingJson"/>, preserving
    /// every other server and top-level key. Returns the new JSON text and what changed.
    /// </summary>
    /// <param name="writeTypeField">
    /// Claude's configs carry an explicit <c>"type": "stdio"</c>; Kimi's <c>mcp.json</c> treats
    /// any entry with a <c>command</c> as stdio and reserves <c>transport</c> for SSE, so no
    /// type field is written there. Fields the user added to the entry (env, extra args, a stray
    /// <c>transport</c>, …) are preserved either way.
    /// </param>
    /// <exception cref="JsonException">
    /// <paramref name="existingJson"/> is non-empty but not a valid JSON object — the caller MUST
    /// NOT overwrite the file in that case.
    /// </exception>
    public static (string Json, ConfigOutcome Outcome) AddServer(
        string? existingJson, string serverName, string command, bool writeTypeField = true)
    {
        var root = string.IsNullOrWhiteSpace(existingJson)
            ? new JsonObject()
            : JsonNode.Parse(existingJson) as JsonObject
              ?? throw new JsonException("The MCP config root is not a JSON object.");

        if (root["mcpServers"] is not JsonObject servers)
        {
            servers = new JsonObject();
            root["mcpServers"] = servers;
        }

        var existed = servers[serverName] is JsonObject;
        var entry = servers[serverName] as JsonObject ?? new JsonObject();

        // Refresh only the essentials; preserve any fields the user added (env, extra args, …).
        var changed = !existed;
        if (writeTypeField)
            changed |= SetString(entry, "type", "stdio");
        changed |= SetString(entry, "command", command);
        if (entry["args"] is null)
        {
            entry["args"] = new JsonArray();
            changed = true;
        }

        servers[serverName] = entry;

        var outcome = !existed ? ConfigOutcome.Added
            : changed ? ConfigOutcome.Updated
            : ConfigOutcome.AlreadyCurrent;

        return (root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), outcome);
    }

    private static bool SetString(JsonObject obj, string key, string value)
    {
        if (obj[key] is JsonValue v && v.TryGetValue<string>(out var existing) && existing == value)
            return false;
        obj[key] = value;
        return true;
    }

    // ------------------------------------------------------------- file targets

    /// <summary>The config file path for <paramref name="target"/> (the file may not exist yet).</summary>
    public static string TargetPath(AgentTarget target) => target switch
    {
        AgentTarget.ClaudeDesktop => ClaudeDesktopConfigPath(),
        AgentTarget.ClaudeCode => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json"),
        AgentTarget.KimiCode => KimiConfigPath(),
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };

    /// <summary>
    /// Claude Desktop's per-user config: <c>%APPDATA%\Claude</c> on Windows,
    /// <c>~/Library/Application Support/Claude</c> on macOS, <c>~/.config/Claude</c> on Linux.
    /// </summary>
    /// <remarks>
    /// macOS needs its own branch: .NET maps <see cref="Environment.SpecialFolder.ApplicationData"/>
    /// to <c>~/.config</c> there (the XDG convention), not to <c>~/Library/Application Support</c>
    /// where a Mac app actually keeps its config — so the generic path would have written a
    /// file Claude Desktop never reads.
    /// </remarks>
    private static string ClaudeDesktopConfigPath()
    {
        var dir = OperatingSystem.IsMacOS()
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        return Path.Combine(dir, "Claude", "claude_desktop_config.json");
    }

    /// <summary>
    /// Kimi Code's user-level MCP config: <c>$KIMI_CODE_HOME/mcp.json</c> when the override is
    /// set, else <c>~/.kimi-code/mcp.json</c>.
    /// </summary>
    private static string KimiConfigPath()
    {
        var home = Environment.GetEnvironmentVariable("KIMI_CODE_HOME");
        if (string.IsNullOrWhiteSpace(home))
            home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".kimi-code");
        return Path.Combine(home, "mcp.json");
    }

    /// <summary>
    /// Writes (or refreshes) the <c>keincheck-hub</c> entry in <paramref name="target"/>'s config to
    /// point at <paramref name="connectExe"/>. Safe: a malformed existing file is left untouched.
    /// </summary>
    public static SetupResult Configure(AgentTarget target, string connectExe)
        => ConfigureAt(TargetPath(target), target, connectExe);

    /// <summary><see cref="Configure"/> against an explicit config file, so tests never touch a real one.</summary>
    internal static SetupResult ConfigureAt(string path, AgentTarget target, string connectExe)
    {
        try
        {
            var existing = File.Exists(path) ? File.ReadAllText(path) : null;
            var (json, outcome) = AddServer(existing, ServerName, connectExe, WritesTypeField(target));

            if (outcome != ConfigOutcome.AlreadyCurrent)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }

            return new SetupResult(target, outcome, path, DescribeOutcome(target, outcome));
        }
        catch (Exception ex)
        {
            return new SetupResult(target, ConfigOutcome.Failed, path,
                $"Could not update {Label(target)} config: {ex.Message}");
        }
    }

    /// <summary>Whether <paramref name="target"/>'s config already points <c>keincheck-hub</c> at <paramref name="connectExe"/>.</summary>
    public static bool IsConfigured(AgentTarget target, string connectExe)
    {
        try
        {
            var path = TargetPath(target);
            if (!File.Exists(path))
                return false;

            var command = ReadCommand(File.ReadAllText(path));
            return command is not null && string.Equals(command, connectExe, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The <c>command</c> of the <c>keincheck-hub</c> entry in a config's JSON, or <c>null</c>.</summary>
    private static string? ReadCommand(string json)
    {
        var servers = (JsonNode.Parse(json) as JsonObject)?["mcpServers"] as JsonObject;
        return (servers?[ServerName] as JsonObject)?["command"] is JsonValue value
               && value.TryGetValue<string>(out var command)
            ? command
            : null;
    }

    // ------------------------------------------------------------- repair

    /// <summary>
    /// Re-points every client's <c>keincheck-hub</c> entry that names a shim inside an AppImage
    /// mount at <paramref name="connectExe"/>, and returns what was rewritten. Never throws.
    /// </summary>
    /// <remarks>
    /// The Linux hub up to 0.13.0 wrote the shim's path inside its AppImage's mount
    /// (<c>/tmp/.mount_XXXXXX/...</c>). That directory is gone as soon as that hub exits, and
    /// every later launch mounts somewhere else, so such an entry can never start anything
    /// again. Only that shape is touched: an entry pointing anywhere else is the user's choice.
    /// </remarks>
    public static IReadOnlyList<SetupResult> RepairAppImageMountEntries(string connectExe)
    {
        var repaired = new List<SetupResult>();
        foreach (var target in Enum.GetValues<AgentTarget>())
        {
            try
            {
                if (RepairAppImageMountEntryAt(TargetPath(target), target, connectExe) is { } result)
                    repaired.Add(result);
            }
            catch
            {
                // One unreadable client config must not stop the others being repaired.
            }
        }
        return repaired;
    }

    /// <summary>
    /// <see cref="RepairAppImageMountEntries"/> for one config file. Returns <c>null</c> when the
    /// file has no entry that needs it.
    /// </summary>
    internal static SetupResult? RepairAppImageMountEntryAt(string path, AgentTarget target, string connectExe)
    {
        if (!File.Exists(path))
            return null;

        var command = ReadCommand(File.ReadAllText(path));
        return command is not null && IsInsideAppImageMount(command)
            ? ConfigureAt(path, target, connectExe)
            : null;
    }

    /// <summary>
    /// True when <paramref name="command"/> lies inside an AppImage runtime's mount point, which
    /// the runtime names <c>.mount_</c> plus a random suffix under the temp directory.
    /// </summary>
    internal static bool IsInsideAppImageMount(string command)
        => command.Split('/').Any(segment => segment.StartsWith(".mount_", StringComparison.Ordinal));

    // ------------------------------------------------------------- shim discovery

    /// <summary>
    /// Locates the <c>keincheck-connect</c> path to write into an AI client's config: the
    /// <c>KEINCHECK_CONNECT_EXE</c> override; for a hub running from a Linux AppImage, the
    /// persistent copy <see cref="HubInstallLocation.EnsureStableShim"/> keeps; otherwise the copy
    /// co-located with the hub (the Velopack install layout), then the sibling
    /// <c>Keincheck.Connect</c> build output (dev). Returns <c>null</c> when none is found.
    /// </summary>
    public static string? ResolveConnectExe()
    {
        var fromEnv = Environment.GetEnvironmentVariable("KEINCHECK_CONNECT_EXE");
        if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv))
            return fromEnv;

        // An AppImage hub's own directory is a mount that disappears when the hub exits, so the
        // co-located shim would work only while the hub runs: the one time the AI client never
        // needs to start it. Hand out the persistent copy, or nothing.
        if (HubInstallLocation.AppImagePath() is not null)
            return HubInstallLocation.EnsureStableShim();

        var baseDir = AppContext.BaseDirectory;
        var coLocated = ProbeConnect(baseDir);
        if (coLocated is not null)
            return coLocated;

        // Dev fallback: climb to the solution dir and probe Keincheck.Connect/bin/{Config}/{tfm}/.
        var dir = new DirectoryInfo(baseDir);
        for (var depth = 0; dir is not null && depth < 8; depth++, dir = dir.Parent)
        {
            var project = Path.Combine(dir.FullName, "Keincheck.Connect");
            if (!Directory.Exists(project))
                continue;

            var bin = Path.Combine(project, "bin");
            if (!Directory.Exists(bin))
                return null;

            foreach (var config in Directory.EnumerateDirectories(bin))
                foreach (var tfm in Directory.EnumerateDirectories(config))
                {
                    var hit = ProbeConnect(tfm);
                    if (hit is not null)
                        return hit;
                }
            return null;
        }
        return null;
    }

    private static string? ProbeConnect(string dir)
    {
        foreach (var name in new[] { "keincheck-connect.exe", "keincheck-connect" })
        {
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    // ------------------------------------------------------------- labels

    /// <summary>Claude configs carry <c>"type": "stdio"</c>; Kimi infers stdio from <c>command</c>.</summary>
    private static bool WritesTypeField(AgentTarget target) => target is not AgentTarget.KimiCode;

    /// <summary>A human-readable label for a target (used in dialogs / logs).</summary>
    public static string Label(AgentTarget target) => target switch
    {
        AgentTarget.ClaudeCode => "Claude Code",
        AgentTarget.ClaudeDesktop => "Claude Desktop",
        AgentTarget.KimiCode => "Kimi Code",
        _ => target.ToString(),
    };

    private static string DescribeOutcome(AgentTarget target, ConfigOutcome outcome) => outcome switch
    {
        ConfigOutcome.Added => $"Added keincheck-hub to {Label(target)}.",
        ConfigOutcome.Updated => $"Updated keincheck-hub in {Label(target)}.",
        ConfigOutcome.AlreadyCurrent => $"{Label(target)} is already set up.",
        _ => $"Could not configure {Label(target)}.",
    };
}
