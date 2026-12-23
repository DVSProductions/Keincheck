using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Keincheck.Hub;

/// <summary>
/// The small UI for <see cref="AgentMcpSetup"/>: a one-time first-run offer and the result
/// dialog shown after configuring, reached from the tray menu and the hub window. Built in code
/// to match the hub's XAML-free style; styled by <see cref="HubTheme"/>. Must be called on the
/// UI thread.
/// </summary>
internal static class AgentSetupUi
{
    /// <summary>Every client the first-run offer wires up in one click.</summary>
    public static readonly AgentTarget[] AllTargets =
        { AgentTarget.ClaudeCode, AgentTarget.ClaudeDesktop, AgentTarget.KimiCode };

    /// <summary>Configures each <paramref name="targets"/> entry and shows a summary dialog.</summary>
    public static void RunAndShowResult(IReadOnlyList<AgentTarget> targets, string connectExe)
    {
        var results = targets.Select(t => AgentMcpSetup.Configure(t, connectExe)).ToList();
        ShowResults(results);
    }

    /// <summary>
    /// The summary dialog for a finished setup: one line per client, with the file it wrote.
    /// Split from <see cref="RunAndShowResult"/> so it can be shown without writing anything.
    /// </summary>
    internal static void ShowResults(IReadOnlyList<SetupResult> results)
    {
        var list = new StackPanel { Spacing = HubTheme.S3 };
        foreach (var r in results)
        {
            var failed = r.Outcome == ConfigOutcome.Failed;
            var mark = HubTheme.Text(failed ? "✗" : "✓", failed ? "danger" : "ok");
            mark.FontWeight = FontWeight.Bold;
            mark.Width = 20;

            var message = HubTheme.Text(r.Message);
            message.TextWrapping = TextWrapping.Wrap;
            var path = HubTheme.Text(r.Path, "mono", "muted");
            path.TextWrapping = TextWrapping.Wrap;

            var line = new DockPanel();
            DockPanel.SetDock(mark, Dock.Left);
            line.Children.Add(mark);
            line.Children.Add(new StackPanel { Spacing = 2, Children = { message, path } });
            list.Children.Add(line);
        }

        var window = NewDialog(HubTheme.T("Keincheck — AI client setup"), HubTheme.T("AI client setup"), out var body, out var buttons);
        body.Children.Add(list);
        if (results.Any(r => r.Outcome is ConfigOutcome.Added or ConfigOutcome.Updated))
        {
            var restart = HubTheme.Text("Restart the AI client to pick up the change.", "meta");
            restart.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(restart);
        }

        var close = DialogButton("Close", primary: true);
        close.IsDefault = true;
        close.IsCancel = true;
        close.Click += (_, _) => window.Close();
        buttons.Children.Add(close);

        window.Show();
        window.Activate();
    }

    /// <summary>
    /// Shows the one-time first-run offer. Invokes <paramref name="onClosed"/> after the user
    /// dismisses it (whatever they chose) so the caller can record that the offer was made.
    /// </summary>
    public static void ShowFirstRunOffer(string connectExe, Action onClosed)
    {
        var intro = HubTheme.Text(HubTheme.T(
            "Keincheck can add a \"keincheck-hub\" MCP server to Claude Code, Claude Desktop, and " +
            "Kimi Code so an AI assistant can inspect and operate apps connected to this hub. You " +
            "can always do this later from the hub window or the tray menu."));
        intro.TextWrapping = TextWrapping.Wrap;

        var setup = DialogButton(HubTheme.T("Set up Claude + Kimi Code"), primary: true);
        // Neither button is the default or the cancel button: this offer is shown once, so
        // a stray Enter or Escape must not decide it (closing the window leaves it for later).
        var notNow = DialogButton(HubTheme.T("Not now"), primary: false);

        var window = NewDialog("Keincheck", HubTheme.T("Let an AI assistant drive your apps?"), out var body, out var buttons);
        body.Children.Add(intro);
        buttons.Children.Add(notNow);
        buttons.Children.Add(setup);

        setup.Click += (_, _) =>
        {
            window.Close();
            RunAndShowResult(AllTargets, connectExe);
            onClosed();
        };
        notNow.Click += (_, _) =>
        {
            window.Close();
            onClosed();
        };

        window.Show();
        window.Activate();
    }

    /// <summary>Shows a simple informational note (e.g. the shim could not be located).</summary>
    public static void ShowNote(string title, string body)
    {
        var text = HubTheme.Text(body);
        text.TextWrapping = TextWrapping.Wrap;

        var window = NewDialog(HubTheme.T(title), heading: null, out var content, out var buttons);
        content.Children.Add(text);

        var close = DialogButton("Close", primary: true);
        close.IsDefault = true;
        close.IsCancel = true;
        close.Click += (_, _) => window.Close();
        buttons.Children.Add(close);

        window.Show();
        window.Activate();
    }

    /// <summary>
    /// A dialog: an optional heading beside the logo, a body, and a right-aligned button row
    /// with the primary action last.
    /// </summary>
    private static Window NewDialog(string title, string? heading, out StackPanel body, out StackPanel buttons)
    {
        var root = new StackPanel { Margin = new Thickness(HubTheme.S5 - 4), Spacing = HubTheme.S4 };

        if (heading is not null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = HubTheme.S2 + 2 };
            if (HubTheme.Logo(22) is { } logo)
                row.Children.Add(logo);
            var text = HubTheme.Text(heading, "heading");
            text.VerticalAlignment = VerticalAlignment.Center;
            text.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(text);
            root.Children.Add(row);
        }

        body = new StackPanel { Spacing = HubTheme.S3 };
        root.Children.Add(body);

        buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = HubTheme.S2,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, HubTheme.S1, 0, 0),
        };
        root.Children.Add(buttons);

        return new Window
        {
            Title = title,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowInTaskbar = true,
            Icon = LoadIcon(),
            Content = root,
        };
    }

    private static Button DialogButton(string text, bool primary)
    {
        var button = new Button { Content = text, MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (primary)
            button.Classes.Add("accent");
        return button;
    }

    private static WindowIcon? LoadIcon()
    {
        try
        {
            var uri = new Uri("avares://Keincheck.Hub/Assets/tray.ico");
            if (Avalonia.Platform.AssetLoader.Exists(uri))
                using (var stream = Avalonia.Platform.AssetLoader.Open(uri))
                    return new WindowIcon(stream);
        }
        catch
        {
            // default glyph
        }
        return null;
    }
}
