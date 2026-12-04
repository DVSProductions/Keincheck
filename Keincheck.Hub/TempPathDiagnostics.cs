namespace Keincheck.Hub;

// TEMPORARY diagnostic for the install-path investigation. Removed before the branch is
// proposed for merge. Runs the real path-recording code (AI-assistant setup for Claude Code,
// and the login-startup registration) and prints what it recorded.
internal static class TempPathDiagnostics
{
    public const string Verb = "--kc-diag-paths";

    public static int Run()
    {
        static void P(string key, string? value) => Console.WriteLine($"[diag] {key} = {value ?? "(null)"}");

        P("APPIMAGE", Environment.GetEnvironmentVariable("APPIMAGE"));
        P("APPDIR", Environment.GetEnvironmentVariable("APPDIR"));
        P("ProcessPath", Environment.ProcessPath);
        P("BaseDirectory", AppContext.BaseDirectory);
        try { P("MainModule", System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName); }
        catch (Exception ex) { P("MainModule", "threw " + ex.GetType().Name); }

        var connect = AgentMcpSetup.ResolveConnectExe();
        P("ResolveConnectExe", connect);
        if (connect is not null)
        {
            var result = AgentMcpSetup.Configure(AgentTarget.ClaudeCode, connect);
            P("Configure(ClaudeCode)", $"{result.Outcome} -> {result.Path}");
        }

        P("StartupRegistration.TryRegister", StartupRegistration.TryRegister().ToString());
        return 0;
    }
}
