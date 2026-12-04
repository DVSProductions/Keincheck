using System.Reflection;
using System.Text;
using Keincheck.Remote;
using Xunit;

namespace Keincheck.Remote.Tests;

/// <summary>
/// The credential a build embeds (<c>KeincheckRemoteEnroll</c> or
/// <c>KeincheckRemoteCredentialFile</c>), read back by
/// <see cref="RemoteCredential.FromAssembly"/> and <see cref="RemoteChannelConnector.FromCredential"/>.
/// </summary>
/// <remarks>
/// Until these existed the build embedded the credential and nothing read it: an enrolled app
/// shipped a resource no code looked at, and attached to the local hub, or to none.
/// </remarks>
[Collection(ProcessEnvironment.Name)]
public sealed class EmbeddedCredentialTests : IDisposable
{
    private static readonly RemoteEndpoint Hub = new() { Host = "127.0.0.1", Port = RemoteEndpoint.DefaultPort };

    private readonly string? _savedFile = Environment.GetEnvironmentVariable(RemoteCredential.FileEnvironmentVariable);
    private readonly string? _savedInline = Environment.GetEnvironmentVariable(RemoteCredential.BundleEnvironmentVariable);
    private readonly TestPki _pki = new();
    private readonly List<string> _files = [];

    public EmbeddedCredentialTests()
    {
        // Every test starts from "nothing in the environment", whatever the machine has set.
        Environment.SetEnvironmentVariable(RemoteCredential.FileEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(RemoteCredential.BundleEnvironmentVariable, null);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(RemoteCredential.FileEnvironmentVariable, _savedFile);
        Environment.SetEnvironmentVariable(RemoteCredential.BundleEnvironmentVariable, _savedInline);
        _pki.Dispose();
        foreach (var file in _files)
            File.Delete(file);
    }

    // ------------------------------------------------------------ the build and the code agree

    [Fact]
    public void The_Targets_Embed_The_Credential_Under_The_Name_The_Code_Reads()
    {
        // This test assembly is built through Keincheck.Remote.targets with a supplied
        // credential file (see the csproj). If the targets' LogicalName and ResourceName ever
        // disagree, or the import stops matching, the resource is not where the code looks.
        var self = typeof(EmbeddedCredentialTests).Assembly;

        Assert.Contains(RemoteCredential.ResourceName, self.GetManifestResourceNames());

        // The fixture is deliberately not a credential, so finding it is a FormatException
        // that names both the assembly and the resource, never a silent null.
        var ex = Assert.Throws<FormatException>(() => RemoteCredential.FromAssembly(self));
        Assert.Contains(self.GetName().Name!, ex.Message);
        Assert.Contains(RemoteCredential.ResourceName, ex.Message);
    }

    [Fact]
    public void With_No_Assembly_Given_The_Calling_Assembly_Is_Searched()
    {
        // The entry assembly here is the test host, which has nothing embedded, so this is the
        // fallback an app relies on when its UseMcpClient call lives in a shared library rather
        // than in the executable. It reaches this assembly's (deliberately broken) resource.
        var ex = Assert.Throws<FormatException>(() => RemoteChannelConnector.FromCredential());

        Assert.Contains(typeof(EmbeddedCredentialTests).Assembly.GetName().Name!, ex.Message);
    }

    // ------------------------------------------------------------ present, absent, malformed

    [Fact]
    public void An_Assembly_Without_A_Credential_Yields_Null()
    {
        // The ordinary case for an app not built with enrollment on: not an error, and the
        // client falls back to the local pipe.
        var app = new ResourceAssembly("myapp", credential: null);

        Assert.Null(RemoteCredential.FromAssembly(app));
        Assert.Null(RemoteChannelConnector.FromCredential(app));
    }

    [Fact]
    public void An_Embedded_Credential_Is_Used_When_The_Environment_Has_None()
    {
        var app = new ResourceAssembly("myapp", Bundle("from-build"));

        using var connector = RemoteChannelConnector.FromCredential(app);

        Assert.NotNull(connector);
        Assert.Equal("from-build", connector!.Host);
        Assert.Equal(Hub, connector.Endpoint);
    }

    [Fact]
    public void The_Credential_Read_From_An_Assembly_Is_Complete()
    {
        var app = new ResourceAssembly("myapp", Bundle("from-build"));

        using var credential = RemoteCredential.FromAssembly(app);

        Assert.NotNull(credential);
        Assert.Equal("from-build", credential!.Host);
        Assert.True(credential.ClientCertificate.HasPrivateKey, "the client must be able to authenticate");
        Assert.Equal(_pki.Ca.Thumbprint, credential.CertificateAuthority.Thumbprint);
        Assert.Equal(Hub, credential.DefaultEndpoint);
    }

    [Theory]
    [InlineData("")]                    // an empty file embedded
    [InlineData("not-a-bundle")]
    [InlineData("kcrem1_aGVsbG8")]      // the right prefix, then not JSON
    public void A_Malformed_Embedded_Credential_Throws_And_Says_Where_It_Came_From(string text)
    {
        // Treating it as "no credential" would put an app its build enrolled on the local pipe
        // instead, which looks normal while driving the wrong machine.
        var app = new ResourceAssembly("myapp", text);

        var ex = Assert.Throws<FormatException>(() => RemoteCredential.FromAssembly(app));
        Assert.Contains("'myapp'", ex.Message);
        Assert.Contains(RemoteCredential.ResourceName, ex.Message);
        Assert.IsType<FormatException>(ex.InnerException);

        Assert.Throws<FormatException>(() => RemoteChannelConnector.FromCredential(app));
    }

    [Fact]
    public void An_Embedded_Credential_Without_An_Endpoint_Must_Be_Given_One()
    {
        var app = new ResourceAssembly("myapp", Bundle("from-build", endpoint: null));

        Assert.Throws<ArgumentException>(() => RemoteChannelConnector.FromCredential(app));

        var elsewhere = new RemoteEndpoint { Host = "127.0.0.1", Port = 9000 };
        using var connector = RemoteChannelConnector.FromCredential(app, elsewhere);
        Assert.Equal(elsewhere, connector!.Endpoint);
    }

    [Fact]
    public void An_Endpoint_Given_Overrides_The_Embedded_Ones()
    {
        var app = new ResourceAssembly("myapp", Bundle("from-build"));
        var tunnel = new RemoteEndpoint { Host = "127.0.0.1", Port = 17423 };

        using var connector = RemoteChannelConnector.FromCredential(app, tunnel);

        Assert.Equal(tunnel, connector!.Endpoint);
    }

    // ------------------------------------------------------------ precedence

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_Environment_Wins_And_The_Embedded_Credential_Is_Never_Read(bool asFile)
    {
        // The environment is set on the machine that runs the app, after the build: it is how a
        // build is pointed at another hub, or given a fresh credential once its own is revoked.
        // Not reading the embedded one at all also means it costs no key container. The embedded
        // resource here is garbage, so reading it would throw.
        SetEnvironment(Bundle("from-env"), asFile);
        var app = new ResourceAssembly("myapp", "not-a-bundle");

        using var connector = RemoteChannelConnector.FromCredential(app);

        Assert.Equal("from-env", connector!.Host);
        Assert.Equal(0, app.Reads);
    }

    [Fact]
    public void A_Broken_Environment_Variable_Does_Not_Fall_Back_To_The_Embedded_Credential()
    {
        // Falling back would attach the app to the hub it was built against when the operator
        // configured a different one, with nothing to say so.
        SetEnvironment("kcrem1_aGVsbG8", asFile: false);
        var app = new ResourceAssembly("myapp", Bundle("from-build"));

        Assert.Throws<FormatException>(() => RemoteChannelConnector.FromCredential(app));
        Assert.Equal(0, app.Reads);
    }

    [Fact]
    public void FromEnvironment_Still_Ignores_The_Embedded_Credential()
    {
        // Unchanged on purpose: an app that wants only the environment keeps getting only that.
        // This assembly has a resource embedded, and FromEnvironment must not look at it.
        Assert.Null(RemoteChannelConnector.FromEnvironment());
    }

    // ------------------------------------------------------------ helpers

    private string Bundle(string host) => Bundle(host, Hub);

    private string Bundle(string host, RemoteEndpoint? endpoint)
        => RemoteCredential.Serialize(_pki.Client(host), _pki.Ca, endpoint);

    private void SetEnvironment(string bundle, bool asFile)
    {
        if (!asFile)
        {
            Environment.SetEnvironmentVariable(RemoteCredential.BundleEnvironmentVariable, bundle);
            return;
        }

        var path = Path.Combine(Path.GetTempPath(), $"kcrem-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, bundle);
        _files.Add(path);
        Environment.SetEnvironmentVariable(RemoteCredential.FileEnvironmentVariable, path);
    }

    /// <summary>
    /// An assembly whose only manifest resource is the one a build would embed, so presence,
    /// absence and malformed contents can be tested without compiling an app per case. Counts
    /// reads, which is how the precedence tests prove the embedded credential was never touched.
    /// </summary>
    private sealed class ResourceAssembly(string name, string? credential) : Assembly
    {
        public int Reads { get; private set; }

        public override string FullName => $"{name}, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null";

        public override AssemblyName GetName(bool copiedName) => new(FullName);

        public override string[] GetManifestResourceNames()
            => credential is null ? [] : [RemoteCredential.ResourceName];

        public override Stream? GetManifestResourceStream(string resourceName)
        {
            Reads++;
            return credential is not null && resourceName == RemoteCredential.ResourceName
                ? new MemoryStream(Encoding.UTF8.GetBytes(credential))
                : null;
        }
    }
}
