# Getting started

This guide takes an existing Avalonia or WPF app to the point where your AI coding agent can
see and drive it, and shows how to keep Keincheck out of the builds you ship. It is written
against **0.13.0**.

The [README](../README.md) stays the reference for the full tool list, remote access and
browser apps; this page links to it instead of repeating it.

1. [How the pieces fit](#1-how-the-pieces-fit)
2. [Choose your packages](#2-choose-your-packages)
3. [Install the hub](#3-install-the-hub)
4. [Connect your AI client](#4-connect-your-ai-client)
5. [Wire up your app](#5-wire-up-your-app)
6. [Keep Keincheck out of Release builds](#6-keep-keincheck-out-of-release-builds)
7. [First steps once connected](#7-first-steps-once-connected)
8. [Troubleshooting](#8-troubleshooting)
9. [Where next](#9-where-next)

## 1. How the pieces fit

```
AI client  --stdio-->  keincheck-connect  --pipe-->  Keincheck Hub  --pipe-->  your app (+ UseMcpClient)
                                                     (tray daemon)  --pipe-->  another app
```

- **Your app** references one client package and makes one call at startup. The UI tools
  (`list_windows`, `query_controls`, `screenshot_window`, `click_at`, ...) run *inside* your
  app, on its UI thread, because that is where the UI toolkit lives.
- **The hub** is a per-user tray daemon and the only MCP server your AI client talks to. It
  knows every app that has attached, forwards each tool call to the app it is meant for, and
  adds its own `hub_*` tools for choosing an app, launching and restarting it, read-only
  control, record/replay and remote access.
- **`keincheck-connect`** is the small executable your AI client actually starts. It ships
  next to the hub, starts the hub if it is not already running, and then just copies bytes
  between its stdio and the hub. It never parses MCP.

Your app never listens on a port and never talks to the AI directly: it dials the hub over a
named pipe that only your OS user can open.

There is a second, hub-free model, **embedded**: the `Keincheck` package runs an MCP server
inside the app itself. It is covered in the next section, but the hub is the recommended path
and the rest of this guide assumes it.

## 2. Choose your packages

All packages are on nuget.org, version together, and target `net8.0` (WPF: `net8.0-windows`),
so your app can target .NET 8 or later.

| Your situation | Reference | What it adds to your app |
|---|---|---|
| Avalonia 12 desktop app, hub on the same machine | **`Keincheck.Avalonia`** | `Keincheck.Client`, `Keincheck.Core`, `Keincheck.Protocol`, the MCP SDK (`ModelContextProtocol` 1.4.0 and the `Microsoft.Extensions.*` abstractions it uses) and `Microsoft.Extensions.DependencyInjection`. No ASP.NET Core, no sockets. Requires Avalonia 12 (it depends on `Avalonia` >= 12.0.4). |
| WPF app on .NET 8+ | **`Keincheck.Wpf`** | The same set, with the WPF adapter in place of the Avalonia one. WPF on .NET Framework is not supported. |
| A UI toolkit with no adapter yet | **`Keincheck.Client`** | The framework-free client. Implement `IUiAdapter` and `IUiDispatcher` from `Keincheck.Core` and start it with `BrokerClientHost.Start(adapter, dispatcher, options)`. The Avalonia and WPF packages are the reference implementations of that seam. |
| One Avalonia app, no hub at all | **`Keincheck`** (embedded) | Everything `Keincheck.Avalonia` adds, plus Kestrel: `ModelContextProtocol.AspNetCore` and a framework reference to `Microsoft.AspNetCore.App`, so a framework-dependent app then needs the ASP.NET Core runtime installed. Avalonia only. |
| The app runs on another machine than the hub | add **`Keincheck.Remote`** | Only `Keincheck.Protocol`; sockets, TLS and X.509 are in-box. An app that does not reference it contains no networking code at all. See [Remote](../README.md#remote). |
| Avalonia in the browser (WebAssembly) | **`Keincheck.Avalonia`** plus a *direct* **`Keincheck.Client`** reference | The WebSocket transport. Not `Keincheck.Remote`: a browser has no sockets or `X509Certificate2`. See [Browser apps](../README.md#browser-apps-websocket-transport). |

Some detail behind the table:

- **Hub or embedded?** The hub gives you one MCP server for every app, launch and restart,
  per-agent selection, a read-only toggle, an audit log and remote access. Embedded gives you
  none of that, in exchange for needing no installed hub: `UseMcpServer()` serves MCP on
  `http://127.0.0.1:3001`, loopback only and **without any authentication**, so any process on
  the machine can drive the app. The one thing only embedded can do is serve your own tools:
  it also registers every `[McpServerTool]` class in your app's entry assembly.
- **Browser apps need the direct `Keincheck.Client` reference** because that package carries
  the MSBuild targets that enroll the build with the hub, and NuGet does not import a
  dependency's build targets transitively here: `Keincheck.Avalonia`'s dependency on
  `Keincheck.Client` excludes build assets. Without the direct reference,
  `KeincheckWebSocketEnroll` is simply ignored and the app ships without a credential.
- **Remote and the browser enroll at build time.** With `KeincheckRemoteEnroll` or
  `KeincheckWebSocketEnroll` set to `true`, the *build* runs the installed hub to mint and
  embed a credential. That matters for [section 6](#6-keep-keincheck-out-of-release-builds):
  whatever builds include those packages are the builds that contact your hub.

## 3. Install the hub

Download the hub from the [latest release](https://github.com/DVSProductions/Keincheck/releases/latest).
It is a self-updating [Velopack](https://velopack.io) app.

| Platform | Asset | Notes |
|---|---|---|
| Windows x64 | `Keincheck.Hub-win-Setup.exe` | Installs per user under `%LOCALAPPDATA%\Keincheck.Hub`; the running hub and `keincheck-connect.exe` are in its `current` folder. Lives in the tray. |
| Linux x64 | `Keincheck.Hub.AppImage` | `chmod +x` it and run it. Opens its window on launch, because Linux has no guaranteed tray; see [Platform notes](../README.md#platform-notes) for the tray and the X11 libraries a minimal install lacks. |
| macOS (Apple Silicon / Intel) | `Keincheck.Hub-osx-arm64-Setup.pkg` / `Keincheck.Hub-osx-x64-Setup.pkg` (or the `-Portable.zip`) | Ad-hoc signed, not notarized: allow the first launch once under **System Settings > Privacy & Security > Open Anyway**. |

What to expect once it runs:

- **One hub per OS user.** Starting a second copy exits immediately. Every AI agent and every
  app running as you shares that one hub.
- **It starts at login.** The hub registers itself (Windows `Run` key, an XDG autostart entry,
  or a `LaunchAgent`). Untick **Start hub at login** in the tray menu to stop that; nothing
  breaks, because `keincheck-connect` starts the hub on demand.
- **It updates itself.** An installed hub checks GitHub for a newer release every hour, and
  applies one only when no app and no AI agent is connected, so a session is never cut off.

## 4. Connect your AI client

### The easy way: let the hub do it

Open the hub's tray menu and choose **Set up AI assistant**, then **Claude Code**,
**Claude Desktop**, **Kimi Code** or **All**. Restart the AI client afterwards; clients only
read their MCP configuration at startup.

The first time the hub window opens, the hub also offers to do this for all three at once. It
asks only once, and not at all if any of them is already set up. On a Linux desktop without a
working tray that offer is the only way in: if you dismissed it, delete
`~/.local/share/Keincheck/claude-setup.offered` and restart the hub to see it again, or
configure the client by hand as below.

What it writes is an MCP server named `keincheck-hub` that starts the `keincheck-connect`
installed next to the hub, by absolute path:

| Client | File it edits |
|---|---|
| Claude Code | `~/.claude.json` (user scope, so it is available in every project) |
| Claude Desktop | `%APPDATA%\Claude\claude_desktop_config.json` on Windows, `~/Library/Application Support/Claude/claude_desktop_config.json` on macOS, `~/.config/Claude/claude_desktop_config.json` on Linux |
| Kimi Code | `~/.kimi-code/mcp.json`, or `$KIMI_CODE_HOME/mcp.json` when that is set |

The edit is a merge: other servers and settings in the file are kept, running it again only
refreshes the `keincheck-hub` entry, and a file that is not valid JSON is left alone and
reported as a failure instead of being overwritten. Because the path is absolute, run the
setup again if you move or reinstall the hub. If the hub cannot find `keincheck-connect` next
to itself it says so; point `KEINCHECK_CONNECT_EXE` at the file and try again.

### By hand, or for another MCP client

Any MCP client that can start a stdio server works. Configure it the way the setup does: a
stdio server whose command is the **absolute path** of `keincheck-connect` (no arguments).
`keincheck-connect` is not put on your `PATH`, so a bare `"command": "keincheck-connect"` only
works if you put it there yourself.

```json
{
  "mcpServers": {
    "keincheck-hub": {
      "type": "stdio",
      "command": "<absolute path to keincheck-connect, next to the hub executable>",
      "args": []
    }
  }
}
```

On Windows that path is `%LOCALAPPDATA%\Keincheck.Hub\current\keincheck-connect.exe`; write it
out in full rather than relying on the client to expand `%LOCALAPPDATA%`. On Linux and macOS
the simplest way to get it right is to run the tray setup once and copy the path it wrote.

`keincheck-connect` finds the hub to start in this order: `--hub-exe <path>`, the
`KEINCHECK_HUB_EXE` environment variable, then the hub next to itself. Its diagnostics go to
stderr, prefixed `[keincheck-connect]`; stdout carries nothing but MCP.

A client that speaks MCP over HTTP can skip the bridge and use the hub's loopback endpoint,
`http://127.0.0.1:3100`. Both routes reach the same tools, but only `keincheck-connect` can
start a hub that is not running.

## 5. Wire up your app

### Avalonia

```csharp
using Avalonia;
using Keincheck.Avalonia;

public static AppBuilder BuildAvaloniaApp()
    => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .LogToTrace()
        .UseMcpClient(o =>
        {
            o.AppId = "myapp";
            o.Log = message => Console.Error.WriteLine($"[keincheck] {message}");
        });
```

`UseMcpClient` hooks `AfterSetup`, so where it sits in the chain does not matter. The client
starts once Avalonia is set up and disconnects when a classic desktop lifetime exits.

### WPF

```csharp
using System.Windows;
using Keincheck.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Disconnects on its own when the app exits; keep the returned handle only if you
        // want to disconnect earlier.
        this.UseKeincheckClient(o =>
        {
            o.AppId = "myapp";
            o.Log = message => System.Diagnostics.Trace.WriteLine($"[keincheck] {message}");
        });
    }
}
```

`UseKeincheckClient` returns an `IDisposable`; disposing it disconnects, and it is disposed for
you on `Application.Exit`. Unlike the Avalonia call, its `configure` argument is required.

### Options

Both calls take the same `McpClientOptions`:

| Option | Default | What it does |
|---|---|---|
| `AppId` | the entry assembly's name | The name the hub knows your app by. The hub turns it into a client id by adding an instance number, `myapp#1`, `myapp#2`, always the lowest one free, so a restarted app normally gets its old id back and recordings still replay. Pick something short and stable: the hub replaces every character other than letters, digits, `.`, `-`, `_` and `+` with `_`. |
| `DisplayName` | `AppId` | The name shown in the hub window. |
| `ReadOnly` | `false` | The app refuses every tool that changes the UI (`set_property`, `automation_action`, `click_at`, `type_text`, ...) and allows only inspection. This is enforced *inside the app*: the hub is not told, still lists the app as writable, and cannot lift it. The hub has its own read-only switch on top (the hub window, or `hub_set_readonly`); either one makes the app read-only. |
| `Log` | none | Receives a line whenever a connection attempt fails or a session ends. Set it. Without it those lines go only to `Debug.WriteLine`, which a Release build compiles out, so an app that cannot attach says nothing at all. |
| `ConnectTimeout` | 30 s | How long one attempt to open the local pipe keeps trying before it is reported as failed. The remote and WebSocket connectors take their own timeout instead. |
| `AutoReconnect` | `true` | Keep reconnecting when the hub is not there, drops, or restarts. With `false` the client gives up after the first failed attempt or the first disconnect. |
| `HeartbeatInterval` | 5 s | How often the app tells the hub it is alive. |
| `PipeName` | the per-user hub pipe | Only for pointing the app at a hub listening on a non-default pipe. Ignored when `Connector` is set. |
| `Connector` | `null` (the local pipe) | A different transport: `RemoteChannelConnector` from `Keincheck.Remote` for a hub on another machine, or `WebSocketChannelConnector` for a browser app. Whatever you set is the only transport tried; there is no fallback to the pipe. |
| `CoreOptions` | defaults | Engine settings, the same `McpServerOptions` type the embedded server uses. `MaxScreenshotDimension` (2048) applies to both toolkits. `MaxSerializationDepth` (25), `CaptureBindingErrors` (`true`) and `BindingErrorBufferSize` (256) are applied by the Avalonia integration only; the WPF adapter uses its own defaults. `Port` only matters to the embedded server. |

There is nothing to configure for launch and restart. When your app registers, the hub records
the path of its executable (not its command-line arguments) in
`%APPDATA%\Keincheck\known-clients.json`, so it can start or restart that app later. An agent
can also pass `exePath` to `hub_launch_client` to start a specific build, which is how
several agents working in separate worktrees each drive their own copy.

### When the hub is not running

Nothing happens to your app. The client runs on a background task, never throws into your code,
and never starts the hub itself; only `keincheck-connect` does that. Instead it keeps trying:
each attempt polls the pipe for up to `ConnectTimeout`, a failed attempt is reported to `Log`
(for example ``session to pipe 'Keincheck.<user>' ended: No Keincheck hub on pipe ... within
the timeout.``), and the next attempt follows after a backoff that grows from 250 ms to 5 s.
That continues for the life of the app while `AutoReconnect` is on, so the app attaches by
itself within moments of the hub coming up, and reattaches after a hub restart or update.

Over the local pipe the client never gives up. The remote and WebSocket transports can end the
loop, but only for a refusal that waiting cannot fix, such as an expired or revoked credential;
the reason goes to `Log`.

### Embedded instead of the hub

```csharp
using Keincheck;

builder = builder.UseMcpServer(o => o.Port = 3001);   // MCP on http://127.0.0.1:3001
```

Point an HTTP-capable MCP client at `http://127.0.0.1:3001`. If the port is taken, the server
writes `[Keincheck] host failed: ...` to stderr and your app carries on without it. Since there
is no authentication, treat it as development-only and keep it out of Release builds exactly as
described next.

## 6. Keep Keincheck out of Release builds

Keincheck hands full control of your app's UI to anything that can reach it, so most apps
should not ship it. Wrapping the `UseMcpClient` call in `#if DEBUG` is not enough on its own:
as long as the `PackageReference` is unconditional, the Keincheck assemblies are still copied
into the Release output and listed in its `.deps.json`, merely unused. To remove them, make the
package reference and the call depend on the same switch.

### The recommended pattern

In the `.csproj`:

```xml
<PropertyGroup>
  <!-- On for Debug, off for everything else. Override with -p:KeincheckEnabled=true|false. -->
  <KeincheckEnabled Condition="'$(KeincheckEnabled)' == '' and '$(Configuration)' == 'Debug'">true</KeincheckEnabled>
  <DefineConstants Condition="'$(KeincheckEnabled)' == 'true'">$(DefineConstants);KEINCHECK</DefineConstants>
</PropertyGroup>

<ItemGroup Condition="'$(KeincheckEnabled)' == 'true'">
  <PackageReference Include="Keincheck.Avalonia" Version="0.13.0" />  <!-- or Keincheck.Wpf -->
</ItemGroup>

<!-- Fails the build if Keincheck is off but the restore it is using still contains it. -->
<Target Name="KeincheckAssertExcluded" AfterTargets="ResolvePackageAssets"
        Condition="'$(KeincheckEnabled)' != 'true'">
  <Error Condition="'@(RuntimeCopyLocalItems->AnyHaveMetadataValue('NuGetPackageId', 'Keincheck.Protocol'))' == 'true'"
         Text="Keincheck is disabled for this build, but the package restore it is using includes it. Restore with the same configuration as the build: dotnet restore -p:Configuration=$(Configuration)" />
</Target>
```

In code, guard the call **and** the `using`, since the namespace does not exist in a build
without the package. Avalonia:

```csharp
using Avalonia;
#if KEINCHECK
using Keincheck.Avalonia;
#endif

public static AppBuilder BuildAvaloniaApp()
{
    var builder = AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .LogToTrace();

#if KEINCHECK
    builder = builder.UseMcpClient(o =>
    {
        o.AppId = "myapp";
        o.Log = message => Console.Error.WriteLine($"[keincheck] {message}");
    });
#endif

    return builder;
}
```

WPF is the same idea: `#if KEINCHECK` around `using Keincheck.Wpf;` and around the
`this.UseKeincheckClient(...)` call in `OnStartup`.

Why a property of its own instead of testing `DEBUG` directly:

- **One switch drives both halves.** The package reference and the compile constant cannot
  disagree, which is what would otherwise let a build compile the call without the package or
  ship the package without the call.
- **It can be overridden per build.** `dotnet build -c Release -p:KeincheckEnabled=true`
  produces a Release build *with* Keincheck, for a test rig or a device you want to reach
  remotely; `-p:KeincheckEnabled=false` turns it off in Debug. Custom configurations
  (`Staging`, `DebugNoAi`, ...) are off unless you say otherwise.
- **It scales.** In a multi-project solution, put the `PropertyGroup` in a
  `Directory.Build.props` and every app uses the same rule.

### What ends up in the output

With the snippets above in an Avalonia 12 app or a WPF app, against the 0.13.0 packages:

- `dotnet build -c Debug`: the output contains `Keincheck.Avalonia.dll` (or `Keincheck.Wpf.dll`),
  `Keincheck.Client.dll`, `Keincheck.Core.dll`, `Keincheck.Protocol.dll` and the MCP SDK, and
  the `.deps.json` lists them.
- `dotnet build -c Release` and `dotnet publish -c Release`: no Keincheck or MCP SDK assembly
  in the output, no Keincheck entry in the `.deps.json`, and the app assembly holds no reference
  to Keincheck.
- `dotnet build -c Release -p:KeincheckEnabled=true`: Keincheck is back in.

### The one trap: restore is not per configuration

NuGet resolves packages in a separate *restore* step, and the result (`obj/project.assets.json`)
is shared by every configuration; officially,
[NuGet supports](https://learn.microsoft.com/nuget/consume-packages/package-references-in-project-files#adding-a-packagereference-condition)
only `TargetFramework` in a `PackageReference` condition. The pattern works with the .NET CLI,
but know where it can slip:

- `dotnet build -c Release` and `dotnet publish -c Release` restore with the same
  configuration they build with, so they are correct.
- A **separate restore** defaults to Debug. `dotnet restore` followed by
  `dotnet build -c Release --no-restore`, a common CI shape, builds Release from a Debug
  restore, and the Keincheck assemblies end up in the Release output. Restore with the
  configuration you are about to build: `dotnet restore -p:Configuration=Release`.
- An **IDE** may likewise build one configuration from a restore made for another until it
  restores again.

The `KeincheckAssertExcluded` target turns that silent case into a build error. The reverse
mistake (a Debug build from a Release restore) needs no guard: it fails to compile, because the
`#if KEINCHECK` code cannot find the `Keincheck` namespace.

### Remote and browser apps

Both enroll at *build* time: with `KeincheckRemoteEnroll` or `KeincheckWebSocketEnroll` set to
`true`, the build runs the installed hub to mint a credential and embeds it in your assembly.
Those targets ship inside the packages, so they exist only in builds that reference them:

- Put `Keincheck.Remote` (or the direct `Keincheck.Client` reference a browser app needs) in the
  same conditional `ItemGroup`. A build with Keincheck off then has no enrollment targets, and an
  enrollment property set there does nothing.
- Every build with Keincheck **on** and enrollment enabled contacts the hub on the build
  machine. They pass `--if-missing`, so after the first build the existing credential in `obj/`
  is reused (a remote one is renewed when it nears expiry), and on a machine without a hub the
  build warns instead of failing. Out of the box the targets look for the hub where the Windows
  installer puts it; on Linux and macOS, set `KeincheckHubExe` (or `KEINCHECK_HUB_EXE`) to the
  hub executable.
- A remote app you want to reach is often a Release build deployed to another machine. Build it
  with `-p:KeincheckEnabled=true`, or move that app's switch to a configuration of its own.
- A credential embedded in a build is extractable from that build. That is why the
  [Remote](../README.md#remote) and [Browser apps](../README.md#browser-apps-websocket-transport)
  sections treat it as revocable, and one more reason not to ship enrolled builds.

With `Keincheck.Remote`, the connector line goes inside the same `#if KEINCHECK` block. Note
that `RemoteChannelConnector.FromEnvironment()` reads only `KEINCHECK_REMOTE_FILE` and
`KEINCHECK_REMOTE`; a credential the build embedded has to be read explicitly:

```csharp
#if KEINCHECK
    builder = builder.UseMcpClient(o =>
    {
        o.AppId = "myapp";
        o.Log = message => Console.Error.WriteLine($"[keincheck] {message}");
        // KEINCHECK_REMOTE_FILE / KEINCHECK_REMOTE first, then a credential the build
        // embedded; null (the local pipe) when there is neither.
        o.Connector = RemoteChannelConnector.FromEnvironment() ?? EmbeddedRemoteConnector();
    });
#endif

#if KEINCHECK
// FromEnvironment() does not look at the embedded resource, so read it here.
private static RemoteChannelConnector? EmbeddedRemoteConnector()
{
    using var stream = typeof(Program).Assembly
        .GetManifestResourceStream("Keincheck.Remote.Credential");
    if (stream is null)
        return null;
    using var reader = new StreamReader(stream);
    return RemoteChannelConnector.FromBundle(reader.ReadToEnd());
}
#endif
```

(`using Keincheck.Remote;` goes inside the `#if KEINCHECK` at the top of the file.)

## 7. First steps once connected

Run your app (a Debug build), make sure the hub is up, and ask your agent to work with it. The
usual opening moves, which the agent will mostly make on its own:

1. **`hub_guide`**: the hub's own manual, written for the model. It is the first tool in the
   list and worth having the agent read before anything else.
2. **`hub_list_clients`**: the apps attached right now. Yours shows up as `myapp#1`, with its
   process id, whether it is read-only, and who (if anyone) is driving it.
3. **`hub_select_client { "clientId": "myapp#1" }`**: makes it the agent's active app, and
   its UI tools appear in the agent's tool list. When the agent has nothing selected, a local
   app that attaches is usually selected for it automatically; an app on another machine never
   is.
4. Look before acting: **`describe_screen`** returns a screenshot with numbered marks over the
   interactive controls, a legend mapping each mark to a control handle, and a short
   accessibility tree, in one call. **`screenshot_window`**, **`get_semantic_tree`** and
   **`list_windows`** are the narrower versions.
5. Find and act: **`query_controls { "selector": "Button#Save" }`** resolves a CSS-like
   selector to handles, **`automation_action { "selector": "#Save" }`** invokes the control
   through UI Automation, and **`wait_for_idle`** waits for the UI to settle before the next
   check.

After you rebuild and relaunch, the app normally comes back under the same id and, if it was
the agent's active app, becomes active again without another `hub_select_client`. An agent can
also restart it itself with `hub_restart_client { "clientId": "myapp#1" }`, or wait for it with
`hub_wait_for_client { "appId": "myapp" }`.

## 8. Troubleshooting

**The AI client has no `keincheck-hub` tools.**
Restart the client after running **Set up AI assistant**; clients read their MCP configuration
at startup. Check the file the setup reported writing (the result dialog lists each path). If
you configured it by hand, the command must be the absolute path of `keincheck-connect`.
If `keincheck-connect` itself fails with *"Hub is not running and the hub executable was not
found"*, pass `--hub-exe <path>` or set `KEINCHECK_HUB_EXE`.

**The app is not in `hub_list_clients`.**
- Is Keincheck in this build at all? With the pattern above, a Release build has no
  `Keincheck.Client.dll` next to it, and that is the point.
- Set `o.Log` and read what the client says. *"No Keincheck hub on pipe ..."* means no hub is
  running for your OS user; the pipe is per user, so the hub and the app must run as the same
  user.
- An app on another machine or in a browser has its own failure modes: see
  [When it does not connect](../README.md#when-it-does-not-connect) and
  [Browser apps](../README.md#browser-apps-websocket-transport).

**The agent is driving the wrong app or the wrong instance.**
Selection is per agent: `hub_status` shows *your* agent's active client. `hub_list_clients`
shows, per instance, `ownsWindows` (the process that actually owns the UI), `claimedBy` and
`mine` (who is driving it), and `host` for remote instances. Several `myapp#n` usually means
several builds of the same app are running; when each agent has its own worktree build, launch
yours with `hub_launch_client { "clientId": "myapp", "exePath": "<your build>" }` and wait for
it with `hub_wait_for_client { "launchId": "<the launchId it returned>" }`.

**Mutating tools are refused as read-only.**
There are two switches, and the message tells you which one fired:
- *"Invoke failed on 'myapp#1': Client 'myapp#1' is read-only; tool 'click_at' is refused."*
  names the client id, and comes from the hub. Untick read-only for that app in the hub window,
  or call `hub_set_readonly { "clientId": "myapp#1", "readOnly": false }`. Apps on other
  machines start read-only on purpose. The decision is remembered per app (per app and
  machine, for remote ones).
- *"Client 'myapp' is read-only; the mutating tool 'click_at' is refused."* names the bare app
  id, and comes from the app itself, because it was built with `o.ReadOnly = true`. Only
  changing the app lifts that.

**A mutating call fails with `client_claimed`.**
Another agent is driving that instance; reads still work. The error names the other agent and
lists the ways out: launch your own instance, wait for an undriven one with
`hub_wait_for_client { "unclaimedOnly": true }`, or, only if that agent is gone,
`hub_claim_client { "clientId": "myapp#1", "force": true }`. Another agent may also take over
a claim that has gone unused for 15 minutes, and the hub window has a **Release** button per
app. See [Several agents at once](../README.md#several-agents-at-once).

**The app's tools never appear after `hub_select_client`.**
Some MCP clients ignore the notification that the tool list changed. Every client tool is still
reachable through `hub_list_client_tools` and `hub_call_tool`, which are always present; see
static tooling mode under [Tools](../README.md#tools).

**Screenshots come back blank.** A locked workstation renders nothing. Unlock the session.

**Embedded: nothing answers on port 3001.** Another process probably holds the port; look for
`[Keincheck] host failed` on stderr and set `o.Port` to something free.

## 9. Where next

- [Tools](../README.md#tools): every per-app tool and hub meta-tool, the selector grammar, and
  static tooling mode.
- [Several agents at once](../README.md#several-agents-at-once): how selection, claims and
  launch affinity keep concurrent agents apart.
- [Remote](../README.md#remote): driving an app on another machine over mutual TLS.
- [Browser apps](../README.md#browser-apps-websocket-transport): the WebSocket transport and its
  different security model.
- [Security](../README.md#security): what each transport does and does not protect.
- [`samples/`](../samples): working Avalonia, WPF and browser apps.
