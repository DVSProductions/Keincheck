using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Keincheck.Protocol;

namespace Keincheck.Remote;

/// <summary>
/// Connects a Keincheck client to a hub on another machine over mutually-authenticated TLS.
/// </summary>
/// <remarks>
/// <para>
/// Assign one to <c>McpClientOptions.Connector</c> to make an app remotely debuggable:
/// </para>
/// <code>
/// builder.UseMcpClient(o =>
/// {
///     o.AppId = "myapp";
///     // KEINCHECK_REMOTE_FILE / KEINCHECK_REMOTE, else the credential the build embedded;
///     // null (the local pipe) when there is neither.
///     o.Connector = RemoteChannelConnector.FromCredential();
/// });
/// </code>
/// <para>
/// <see cref="FromEnvironment"/>, <see cref="FromFile"/> and <see cref="FromBundle"/> read one
/// source each, for an app that wants to choose for itself.
/// </para>
/// <para>
/// The credential is parsed <b>once</b> and its certificates are reused for the lifetime of
/// the connector. That is not merely an optimisation: TLS on Windows refuses ephemerally-keyed
/// certificates, so each parse occupies a key container until disposal, and re-parsing per
/// reconnect would accumulate them on precisely the flaky link that reconnects most.
/// </para>
/// </remarks>
public sealed class RemoteChannelConnector : IChannelConnector, IDisposable
{
    private readonly RemoteCredential _credential;
    private readonly RemoteEndpoint _endpoint;
    private readonly TimeSpan _connectTimeout;
    private readonly bool _ownsCredential;
    private int _disposed;

    /// <param name="credential">The hub-issued credential. Kept for the connector's lifetime.</param>
    /// <param name="endpoint">Where to dial; the credential's own default when null.</param>
    /// <param name="connectTimeout">How long to keep retrying a connect before failing an attempt.</param>
    /// <param name="ownsCredential">When true (default) disposing the connector disposes the credential.</param>
    /// <exception cref="ArgumentException">No endpoint was supplied and the credential carries none.</exception>
    public RemoteChannelConnector(
        RemoteCredential credential,
        RemoteEndpoint? endpoint = null,
        TimeSpan? connectTimeout = null,
        bool ownsCredential = true)
    {
        _credential = credential ?? throw new ArgumentNullException(nameof(credential));
        _endpoint = endpoint ?? credential.DefaultEndpoint
            ?? throw new ArgumentException(
                "No endpoint was given and the credential does not carry one. Pass an endpoint, " +
                "or re-issue the credential with the hub's address baked in.", nameof(endpoint));
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(30);
        _ownsCredential = ownsCredential;
    }

    /// <summary>Builds a connector from a credential bundle string.</summary>
    public static RemoteChannelConnector FromBundle(
        string bundle, RemoteEndpoint? endpoint = null, TimeSpan? connectTimeout = null)
        => Own(RemoteCredential.Parse(bundle), endpoint, connectTimeout);

    /// <summary>Builds a connector from a credential bundle file.</summary>
    public static RemoteChannelConnector FromFile(
        string path, RemoteEndpoint? endpoint = null, TimeSpan? connectTimeout = null)
        => Own(RemoteCredential.LoadFile(path), endpoint, connectTimeout);

    /// <summary>
    /// Builds a connector from <c>KEINCHECK_REMOTE_FILE</c> / <c>KEINCHECK_REMOTE</c>, or
    /// returns null when neither is set — so an app can offer remote access without requiring
    /// it, and fall back to the local pipe by leaving <c>Connector</c> null.
    /// </summary>
    /// <remarks>
    /// Ignores a credential the build embedded; <see cref="FromCredential"/> reads both.
    /// </remarks>
    /// <exception cref="FormatException">A variable was set but its contents are unusable.</exception>
    public static RemoteChannelConnector? FromEnvironment(
        RemoteEndpoint? endpoint = null, TimeSpan? connectTimeout = null)
    {
        var credential = RemoteCredential.FromEnvironment();
        return credential is null ? null : Own(credential, endpoint, connectTimeout);
    }

    /// <summary>
    /// Builds a connector from the credential this app was given: the environment's
    /// (<c>KEINCHECK_REMOTE_FILE</c>, then <c>KEINCHECK_REMOTE</c>) if one is set, otherwise the
    /// one the build embedded. Returns null when there is neither, so assigning the result to
    /// <c>McpClientOptions.Connector</c> leaves the app on the local pipe.
    /// </summary>
    /// <param name="assembly">
    /// The assembly the build embedded the credential in (the project that set
    /// <c>KeincheckRemoteEnroll</c> or <c>KeincheckRemoteCredentialFile</c>). When null, the
    /// entry assembly is searched first and then the assembly that called this method, which
    /// covers both a single-project app and one whose <c>UseMcpClient</c> call lives in a shared
    /// library.
    /// </param>
    /// <param name="endpoint">Where to dial; the credential's own default when null.</param>
    /// <param name="connectTimeout">How long to keep retrying a connect before failing an attempt.</param>
    /// <remarks>
    /// <para>
    /// <b>The environment wins</b> over the embedded credential, as it does for
    /// <c>WebSocketChannelConnector.FromCredential</c>. It is set on the machine that runs the
    /// app, after the build, so it is the more deliberate and more recent decision, and it is how
    /// one build is pointed at a different hub, or given a fresh credential after its embedded one
    /// expired or was revoked, without recompiling. When it is set the embedded credential is
    /// never read, so it costs no key container.
    /// </para>
    /// <para>
    /// <b>Nothing falls through.</b> A variable that is set but unusable throws rather than
    /// falling back to the embedded credential, and an embedded credential that is unusable
    /// throws rather than returning null. Either fallback would quietly attach the app to a hub
    /// other than the one it was configured for, or to none.
    /// </para>
    /// <para>
    /// <b>Call it once.</b> The connector owns the credential and keeps it for every reconnect;
    /// each call loads the certificates again, which on Windows occupies another key container
    /// until that connector is disposed.
    /// </para>
    /// <para>
    /// <b>An embedded credential is readable by anyone with the binary.</b> It is a plain
    /// manifest resource, and with it a third party can attach to the issuing hub as this
    /// credential's host, under any app id, until the certificate expires (90 days by default for
    /// one the build asked for) or the operator revokes its serial with <c>hub_remote_revoke</c>.
    /// The hub bounds what that achieves: the credential reaches only the hub that issued it, and
    /// only if its listener is reachable (loopback unless the operator bound it elsewhere); a
    /// remote client starts read-only and is never selected for an agent automatically. It still
    /// matters. A client the agent drives receives the agent's tool calls, including any text it
    /// types, and what it returns (screenshots, UI trees) is read by the agent. A read-only lift
    /// the operator granted is remembered per <c>AppId@Host</c>, so an impostor registering the
    /// same app id inherits it. Revocation applies from the next connection; a session already
    /// established continues until it drops. Embed credentials only in builds that stay on
    /// machines you control, or set <c>KeincheckRemoteEmbedCredential=false</c> and deliver the
    /// credential through <c>KEINCHECK_REMOTE_FILE</c> instead.
    /// </para>
    /// </remarks>
    /// <exception cref="FormatException">
    /// A variable was set, or a credential was embedded, but it is not usable.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The credential found carries no endpoint and <paramref name="endpoint"/> is null.
    /// </exception>
    [MethodImpl(MethodImplOptions.NoInlining)] // keeps GetCallingAssembly the app's, not ours
    public static RemoteChannelConnector? FromCredential(
        Assembly? assembly = null, RemoteEndpoint? endpoint = null, TimeSpan? connectTimeout = null)
    {
        // Taken here because it names the caller of THIS method; a helper would get our own.
        Assembly? caller = null;
        if (assembly is null)
        {
            try { caller = Assembly.GetCallingAssembly(); }
            catch (PlatformNotSupportedException) { /* NativeAOT: the entry assembly still counts */ }
        }

        var credential = RemoteCredential.FromEnvironment() ?? ReadEmbedded(assembly, caller);
        return credential is null ? null : Own(credential, endpoint, connectTimeout);
    }

    private static RemoteCredential? ReadEmbedded(Assembly? assembly, Assembly? caller)
    {
        if (assembly is not null)
            return RemoteCredential.FromAssembly(assembly);

        var entry = Assembly.GetEntryAssembly();
        if (entry is not null && RemoteCredential.FromAssembly(entry) is { } embedded)
            return embedded;

        return caller is null || caller == entry ? null : RemoteCredential.FromAssembly(caller);
    }

    /// <summary>
    /// Hands a freshly loaded credential to a new connector, disposing it if the constructor
    /// refuses it, so a credential without an endpoint does not leave its key container behind.
    /// </summary>
    private static RemoteChannelConnector Own(
        RemoteCredential credential, RemoteEndpoint? endpoint, TimeSpan? connectTimeout)
    {
        try
        {
            return new RemoteChannelConnector(credential, endpoint, connectTimeout);
        }
        catch
        {
            credential.Dispose();
            throw;
        }
    }

    /// <summary>The host label this connector authenticates as.</summary>
    public string Host => _credential.Host;

    /// <summary>Where this connector dials.</summary>
    public RemoteEndpoint Endpoint => _endpoint;

    /// <inheritdoc/>
    public async Task<ChannelSession> ConnectAsync(
        ChannelConnectContext context, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(context);

        // Fail with the real reason rather than an opaque TLS error, which is otherwise a
        // genuinely baffling thing to debug on a headless machine.
        if (DateTimeOffset.UtcNow >= _credential.NotAfter)
        {
            // Permanent: an expired credential does not become valid by waiting, so the client
            // loop must stop rather than handshake against the hub every few seconds forever.
            throw new ChannelConnectRefusedException(
                $"The remote credential for '{_credential.Host}' expired on " +
                $"{_credential.NotAfter:u}. Re-issue it from the hub.",
                isPermanent: true);
        }

        var channel = await StreamTransport
            .ConnectAsync(_endpoint, _credential, _connectTimeout, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var result = await RemoteHandshake
                .ClientAsync(channel, context.ClientVersion, cancellationToken)
                .ConfigureAwait(false);

            if (!string.Equals(result.Host, _credential.Host, StringComparison.OrdinalIgnoreCase))
            {
                // The hub derives the host from the certificate it just validated, so a
                // mismatch means we are not talking to the hub we think we are.
                throw new ProtocolException(
                    $"The hub assigned host '{result.Host}' but this credential is for " +
                    $"'{_credential.Host}'.");
            }

            return new ChannelSession
            {
                Channel = channel,
                // Derived from the interval the hub PROMISED, not from our own send interval.
                // A pipe needs no such deadline at all, because a dead peer closes it; a
                // black-holed TCP session is silent forever and would otherwise hang here.
                //
                // If the hub promised nothing, we wait indefinitely rather than inventing a
                // deadline it was never going to satisfy — a self-inflicted disconnect loop is
                // worse than a hung session, because it looks like a flaky network.
                ReadTimeout = result.ServerHeartbeat is { } beat
                    ? beat * RemoteHandshake.MissedHeartbeatsBeforeDrop
                    : null,
                Description = Describe(),
            };
        }
        catch (RemoteHandshake.RejectedException ex)
        {
            await channel.DisposeAsync().ConfigureAwait(false);
            Debug.WriteLine($"[Keincheck.Remote] {ex.Message}");
            throw;
        }
        catch
        {
            await channel.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc/>
    public string Describe() => $"tls {_endpoint} as '{_credential.Host}'";

    /// <inheritdoc/>
    /// <remarks>
    /// A remote session genuinely needs v2 — it opens with a Hello the older protocol has no
    /// message kind for. Unlike the pipe, a version mismatch here is reported to the peer with
    /// a reason before the connection closes.
    /// </remarks>
    public int AdvertisedProtocolVersion => ProtocolVersion.Current;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        if (_ownsCredential)
            _credential.Dispose();
    }
}
