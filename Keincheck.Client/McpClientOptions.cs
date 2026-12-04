namespace Keincheck.Client;

/// <summary>
/// Configuration for the in-app broker client (<see cref="AppBuilderClientExtensions.UseMcpClient"/>).
/// </summary>
public sealed class McpClientOptions
{
    /// <summary>
    /// A stable identifier the app picks for itself. If left null/empty the client
    /// derives one from the entry assembly name. The hub may further qualify it to
    /// keep ids unique across concurrently-running instances of the same app.
    /// </summary>
    public string? AppId { get; set; }

    /// <summary>Human-readable name shown in the hub UI. Defaults to <see cref="AppId"/> when not set.</summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// When true the app refuses, locally, every tool call it cannot prove is side-effect-free:
    /// the mutating tools and any tool it does not recognise answer with an error instead of
    /// running. Reads keep working.
    /// </summary>
    /// <remarks>
    /// This is enforced inside the app only; the hub is never told. The app still registers as
    /// writable, the hub still lists its mutating tools and forwards calls to them, and the
    /// refusal comes back as the tool's error. The hub has its own per-app read-only toggle,
    /// which refuses mutating calls before they are forwarded; either one being on blocks writes.
    /// </remarks>
    public bool ReadOnly { get; set; }

    /// <summary>The pipe to reach the hub on. Defaults to <c>PipeNames.ControlPipe</c>.</summary>
    /// <remarks>Ignored when <see cref="Connector"/> is set to a non-pipe transport.</remarks>
    public string? PipeName { get; set; }

    /// <summary>
    /// How the client reaches the hub. Null (the default) means the local named pipe.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two other transports ship. Each is built by a factory that reads the credential the app
    /// was given (from the environment, else the one its build embedded) and returns null when
    /// there is none, so assigning the result keeps the local pipe as the fallback:
    /// </para>
    /// <list type="bullet">
    ///   <item><c>RemoteChannelConnector.FromCredential()</c>, from the separate
    ///   <c>Keincheck.Remote</c> package, attaches to a hub on <i>another machine</i> over mutual
    ///   TLS. Keeping it out of this assembly is the point: an app that never references that
    ///   package links no socket or TLS code, so it cannot be reached remotely.</item>
    ///   <item><see cref="WebSocketChannelConnector.FromCredential"/> attaches over a WebSocket,
    ///   for a browser-hosted app, which has no named pipes.</item>
    /// </list>
    /// <code>
    /// builder.UseMcpClient(o =>
    /// {
    ///     o.AppId = "myapp";
    ///     o.Connector = RemoteChannelConnector.FromCredential();
    /// });
    /// </code>
    /// <para>
    /// To read one source only, assign <c>RemoteChannelConnector.FromEnvironment()</c> instead,
    /// which looks at <c>KEINCHECK_REMOTE_FILE</c> / <c>KEINCHECK_REMOTE</c> and ignores an
    /// embedded credential, also returning null when neither is set. Or assign
    /// <c>RemoteChannelConnector.FromFile(path)</c> or <c>FromBundle(text)</c>, which always
    /// return a connector.
    /// </para>
    /// <para>
    /// Build the connector once, as above: the client reuses it for every reconnect and does not
    /// dispose it.
    /// </para>
    /// </remarks>
    public Keincheck.Protocol.IChannelConnector? Connector { get; set; }

    /// <summary>
    /// Called with a human-readable line whenever a connection attempt fails or a session ends.
    /// </summary>
    /// <remarks>
    /// Without this the only report is <c>Debug.WriteLine</c>, which is compiled out of a
    /// Release build — so a shipped app that cannot attach (a revoked or expired credential,
    /// the wrong address) fails in complete silence and simply never appears in the hub. The
    /// hub goes to the trouble of naming every refusal on the wire; something has to be able
    /// to surface it.
    /// </remarks>
    public Action<string>? Log { get; set; }

    /// <summary>How long to keep retrying the initial hub connection before giving up. Default 30s.</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Heartbeat interval sent to the hub. Default 5s.</summary>
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// When true (default) the client auto-reconnects with backoff if the hub drops
    /// or restarts. When false a single disconnect ends the client session.
    /// </summary>
    public bool AutoReconnect { get; set; } = true;

    /// <summary>
    /// The Core <see cref="Keincheck.Core.McpServerOptions"/> used to build the
    /// UI adapter (screenshot caps, binding-error capture, serialization depth).
    /// Created with defaults if not supplied.
    /// </summary>
    public Keincheck.Core.McpServerOptions? CoreOptions { get; set; }
}
