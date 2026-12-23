using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Keincheck.Hub.Remote;

namespace Keincheck.Hub;

public sealed partial class HubWindow
{
    /// <summary>
    /// The remote-access panel: enable/disable, the bind address, and the credential list.
    /// </summary>
    /// <remarks>
    /// One of three equivalent ways to issue a credential, alongside <c>hub_remote_issue</c>
    /// and <c>keincheck-enroll</c>. They all carry the same authorization — runs as this user —
    /// so none of them is privileged over the others; this one simply exists because clicking
    /// is sometimes what you want.
    /// </remarks>
    internal static Window BuildRemoteWindow(Remote.RemoteAccess remote)
    {
        var window = new Window
        {
            Title = HubTheme.T("Keincheck Hub — remote access"),
            Width = 680,
            Height = 600,
            MinWidth = 520,
            MinHeight = 440,
            Icon = LoadWindowIcon(),
        };

        var root = new Grid
        {
            Margin = new Thickness(HubTheme.S4),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
        };

        // --- heading + listener state ----------------------------------------
        var heading = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, HubTheme.S2),
        };
        heading.Children.Add(HubTheme.Text("Remote access", "heading"));
        var state = HubTheme.Chip(string.Empty, string.Empty);
        AutomationProperties.SetName(state, HubTheme.T("Listener state"));
        Grid.SetColumn(state, 1);
        heading.Children.Add(state);
        Grid.SetRow(heading, 0);
        root.Children.Add(heading);

        // --- explanation ----------------------------------------------------
        var blurb = HubTheme.Text(HubTheme.T(
            "A remote client authenticates with a certificate issued here, and verifies this hub "
            + "against the same authority. Opening the listener grants nothing on its own — a client "
            + "also needs a credential. Remote clients start read-only and are never selected "
            + "automatically. A leaked credential can be revoked below; it stops working on the "
            + "client's next connection."), "meta");
        blurb.TextWrapping = TextWrapping.Wrap;
        blurb.MaxWidth = 600; // a readable measure, not the full window width
        blurb.HorizontalAlignment = HorizontalAlignment.Left;
        blurb.Margin = new Thickness(0, 0, 0, HubTheme.S4);
        Grid.SetRow(blurb, 1);
        root.Children.Add(blurb);

        var status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, HubTheme.S2, 0, 0),
        };
        AutomationProperties.SetName(status, HubTheme.T("Remote access status"));

        var credentials = new ListBox
        {
            Name = "CredentialList",
            ItemTemplate = new FuncDataTemplate<IssuedCredential>((_, _) => BuildCredentialRow(), supportsRecycling: true),
        };
        credentials.Classes.Add("rows");
        credentials.Classes.Add("selectable");
        Grid.SetIsSharedSizeScope(credentials, true); // hosts and states line up as columns
        AutomationProperties.SetName(credentials, HubTheme.T("Issued credentials"));

        var noCredentials = HubWindow.EmptyState(
            HubTheme.T("No credentials issued"),
            HubTheme.T("Issue one for each machine that should connect. Each one is listed here and can be revoked."));

        // Newly-issued bundles land here rather than on the clipboard: the operator can see
        // exactly what they are about to hand over, and select it themselves.
        var bundleBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = HubTheme.Mono,
            FontSize = 11,
            Height = 72,
            IsVisible = false,
            Margin = new Thickness(0, 0, 0, HubTheme.S3),
            PlaceholderText = HubTheme.T("an issued credential appears here"),
        };
        AutomationProperties.SetName(bundleBox, HubTheme.T("Issued credential"));

        void Refresh()
        {
            var settings = remote.Store.Settings;
            status.Text = remote.IsListening
                ? HubStrings.Format("Accepting remote clients on {0}.", remote.BoundEndpoint)
                : settings.Enabled
                    ? HubTheme.T("Remote access is enabled but the listener is not running.")
                    : HubTheme.T("Remote access is OFF. No socket is open and no client can attach.");

            // The same three states as the sentence, as a word you can read from across the
            // room. The word, not the colour, is the information.
            var (word, tone) = remote.IsListening ? ("Listening", "ok")
                : settings.Enabled ? ("Not running", "warn")
                : ("Off", string.Empty);
            word = HubTheme.T(word);
            ((TextBlock)state.Child!).Text = word;
            state.Classes.Set("ok", tone == "ok");
            state.Classes.Set("warn", tone == "warn");

            var issued = remote.Store.Issued().ToList();
            credentials.ItemsSource = issued;
            noCredentials.IsVisible = issued.Count == 0;
        }

        // --- listener -------------------------------------------------------
        var bindBox = new TextBox
        {
            Width = 150,
            PlaceholderText = "127.0.0.1",
            Text = remote.Store.Settings.BindAddress,
        };
        ToolTip.SetTip(bindBox, HubTheme.T(
            "127.0.0.1 is reachable only through an SSH tunnel or another forwarder. A specific interface address or 0.0.0.0 exposes the port on the network, where the client certificate is the only barrier."));

        var portBox = new TextBox
        {
            Width = 90,
            PlaceholderText = "7423",
            Text = remote.Store.Settings.Port.ToString(),
        };

        var enable = new Button { Content = HubTheme.T("Enable"), VerticalAlignment = VerticalAlignment.Bottom };
        enable.Classes.Add("accent");
        enable.Click += async (_, _) =>
        {
            if (!System.Net.IPAddress.TryParse(bindBox.Text, out _))
            {
                status.Text = HubStrings.Format("'{0}' is not a valid IP address.", bindBox.Text);
                return;
            }
            if (!int.TryParse(portBox.Text, out var port) || port is <= 0 or > 65535)
            {
                status.Text = HubStrings.Format("'{0}' is not a valid port.", portBox.Text);
                return;
            }

            try
            {
                status.Text = await remote.EnableAsync(
                    remote.Store.Settings with { BindAddress = bindBox.Text!, Port = port });
            }
            catch (Exception ex)
            {
                status.Text = HubStrings.Format("Could not enable remote access: {0}", ex.Message);
                return;
            }
            Refresh();
        };
        var disable = new Button { Content = HubTheme.T("Disable"), VerticalAlignment = VerticalAlignment.Bottom };
        disable.Click += async (_, _) => { await remote.DisableAsync(); Refresh(); };

        var listenerControls = new WrapPanel();
        foreach (var control in new Control[] { Labeled("Address", bindBox), Labeled("Port", portBox), enable, disable })
        {
            control.Margin = new Thickness(0, 0, HubTheme.S2, HubTheme.S1);
            listenerControls.Children.Add(control);
        }

        var listener = Section("Listener", new StackPanel { Children = { listenerControls, status } });
        listener.Margin = new Thickness(0, 0, 0, HubTheme.S4);
        Grid.SetRow(listener, 2);
        root.Children.Add(listener);

        // --- credentials ----------------------------------------------------
        var targetBox = new TextBox
        {
            Width = 200,
            PlaceholderText = HubTheme.T("e.g. ci-runner"),
        };
        ToolTip.SetTip(targetBox, HubTheme.T(
            "Becomes the '@host' in that client's id, e.g. myapp@MACHINENAME. Letters, digits, '.', '-' and '_' only."));

        var issue = new Button { Content = HubTheme.T("Issue credential"), VerticalAlignment = VerticalAlignment.Bottom };
        issue.Click += (_, _) =>
        {
            try
            {
                var (bundle, record) = remote.Issue(targetBox.Text ?? string.Empty);
                Refresh();
                bundleBox.Text = bundle;
                bundleBox.IsVisible = true;
                status.Text = HubStrings.Format(
                    "Issued a credential for '{0}', valid until {1}. This is a SECRET — anything holding it can attach to this hub as that machine. Set it as KEINCHECK_REMOTE on the target, or revoke it below if it leaks.",
                    record.Host, record.NotAfter.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                bundleBox.IsVisible = false;
                status.Text = ex.Message;
            }
        };

        var revoke = new Button { Content = HubTheme.T("Revoke selected"), VerticalAlignment = VerticalAlignment.Bottom };
        revoke.Click += (_, _) =>
        {
            // The serial is the stable revocation key.
            if (credentials.SelectedItem is not IssuedCredential selected)
                return;

            var serial = selected.Serial;
            status.Text = remote.Revoke(serial)
                ? HubStrings.Format("Revoked {0}. It stops working on that client's next connection.", serial)
                : HubStrings.Format("{0} is already revoked or unknown.", serial);
            Refresh();
        };

        var issueRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"),
            Margin = new Thickness(0, 0, 0, HubTheme.S3),
        };
        var labeledTarget = Labeled("Machine label", targetBox);
        labeledTarget.Margin = new Thickness(0, 0, HubTheme.S2, 0);
        issueRow.Children.Add(labeledTarget);
        Grid.SetColumn(issue, 1);
        issueRow.Children.Add(issue);
        Grid.SetColumn(revoke, 3);
        issueRow.Children.Add(revoke);

        var listPanel = new Border
        {
            ClipToBounds = true,
            Child = new Panel { Children = { credentials, noCredentials } },
        };
        listPanel.Classes.Add("panel");
        listPanel.Classes.Add("sunken");

        var credentialBody = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        credentialBody.Children.Add(issueRow);
        Grid.SetRow(bundleBox, 1);
        credentialBody.Children.Add(bundleBox);
        Grid.SetRow(listPanel, 2);
        credentialBody.Children.Add(listPanel);

        var credentialSection = Section("Credentials", credentialBody);
        Grid.SetRow(credentialSection, 3);
        root.Children.Add(credentialSection);

        Refresh();
        window.Content = root;
        return window;
    }

    /// <summary>One issued credential: who, whether it still works, until when, and its serial.</summary>
    private static Control BuildCredentialRow()
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "host" },
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "state" },
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            Margin = new Thickness(HubTheme.S3, HubTheme.S2),
        };

        var host = HubTheme.Text(null);
        host.FontWeight = FontWeight.SemiBold;
        host.VerticalAlignment = VerticalAlignment.Center;
        host.Margin = new Thickness(0, 0, HubTheme.S3, 0);
        host[!TextBlock.TextProperty] = new Avalonia.Data.Binding(nameof(IssuedCredential.Host));
        grid.Children.Add(host);

        var chip = HubTheme.Chip(string.Empty, string.Empty);
        chip.HorizontalAlignment = HorizontalAlignment.Left;
        chip.Margin = new Thickness(0, 0, HubTheme.S3, 0);
        Grid.SetColumn(chip, 1);
        grid.Children.Add(chip);

        var details = HubTheme.Text(null, "meta");
        details.VerticalAlignment = VerticalAlignment.Center;
        details.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(details, 2);
        grid.Children.Add(details);

        var serial = HubTheme.Text(null, "mono", "muted");
        serial.VerticalAlignment = VerticalAlignment.Center;
        serial.Margin = new Thickness(HubTheme.S3, 0, 0, 0);
        serial[!TextBlock.TextProperty] = new Avalonia.Data.Binding(nameof(IssuedCredential.Serial));
        Grid.SetColumn(serial, 3);
        grid.Children.Add(serial);

        // Recycled rows get a new credential through DataContext; restate everything from it.
        grid.DataContextChanged += (_, _) =>
        {
            if (grid.DataContext is not IssuedCredential c)
                return;
            var (word, tone) = c.Revoked ? ("Revoked", "danger") : c.IsUsable ? ("Valid", "ok") : ("Expired", string.Empty);
            word = HubTheme.T(word);
            ((TextBlock)chip.Child!).Text = word;
            chip.Classes.Set("ok", tone == "ok");
            chip.Classes.Set("danger", tone == "danger");
            var note = string.IsNullOrEmpty(c.Note) ? string.Empty : $" — {c.Note}";
            details.Text = HubStrings.Format("until {0} · via {1}{2}", c.NotAfter.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), c.IssuedVia, note);
            ToolTip.SetTip(grid, HubStrings.Format("Serial {0}, issued {1} via {2}{3}", c.Serial, c.IssuedUtc.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), c.IssuedVia, note));
        };

        // The selected row also gets an accent edge, so which credential "Revoke selected"
        // will act on is a shape on screen and not only a tint.
        var edge = new Border
        {
            Width = 3,
            HorizontalAlignment = HorizontalAlignment.Left,
            [!IsVisibleProperty] = new Avalonia.Data.Binding(nameof(ListBoxItem.IsSelected))
            {
                RelativeSource = new Avalonia.Data.RelativeSource(Avalonia.Data.RelativeSourceMode.FindAncestor)
                {
                    AncestorType = typeof(ListBoxItem),
                },
            },
        }.Brush(Border.BackgroundProperty, HubTheme.Accent);

        return new Panel { Children = { grid, edge } };
    }

    /// <summary>A titled panel.</summary>
    private static Border Section(string title, Control body)
    {
        var heading = HubTheme.Text(title, "section");
        heading.Margin = new Thickness(0, 0, 0, HubTheme.S2);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(heading);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        var panel = new Border
        {
            Padding = new Thickness(HubTheme.S4 - 2, HubTheme.S3),
            Child = grid,
        };
        panel.Classes.Add("panel");
        return panel;
    }

    /// <summary>A field with its label above it.</summary>
    private static Control Labeled(string label, Control field)
    {
        var caption = HubTheme.Text(label, "meta");
        caption.Margin = new Thickness(1, 0, 0, 3);
        AutomationProperties.SetName(field, label);
        return new StackPanel { Children = { caption, field } };
    }
}
