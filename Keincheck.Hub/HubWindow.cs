using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Keincheck.Hub;

/// <summary>
/// The hub's status window (built in code to match the project's XAML-free style). It
/// shows which agents are connected and what each is driving, the live client list with
/// per-row launch / restart / read-only / make-active controls, and a scrolling audit log of
/// AI tool calls. Closing the window hides it (the daemon stays in the tray).
/// </summary>
/// <remarks>Colours, type and the style classes used here live in <see cref="HubTheme"/>.</remarks>
public sealed partial class HubWindow : Window
{
    private readonly HubViewModel _vm;
    private ListBox? _audit;

    public HubWindow(HubViewModel vm)
    {
        _vm = vm;
        DataContext = vm;

        Title = $"Keincheck Hub {VersionLabel()}";
        Icon = LoadWindowIcon();
        Width = 640;
        // Taller than the old 520: with the audit pane now sharing the window rather than
        // owning a fixed 160px, the default should show a useful amount of both panes before
        // anyone has to drag anything.
        Height = 640;
        MinWidth = 480;
        MinHeight = 360;

        Content = BuildLayout();
    }

    /// <summary>
    /// Raised when the operator picks a client under "Set up AI assistant". The app runs the
    /// same setup the tray menu does; the window only asks for it. Without this, a desktop
    /// with no tray (stock GNOME) had no way to reach the setup at all after the first-run offer.
    /// </summary>
    public event Action<AgentTarget[]>? SetupAgentsRequested;

    /// <summary>The hub's version for display (e.g. "v0.8.0"), shared with the tray tooltip.</summary>
    internal static string VersionLabel() => "v" + (HubMetaTools.ResolveHubAssemblyVersion() ?? "?");

    /// <summary>Loads the embedded logo for the taskbar / title-bar icon (best-effort).</summary>
    private static WindowIcon? LoadWindowIcon()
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
            // No asset available — Avalonia draws its default window glyph.
        }
        return null;
    }

    /// <summary>
    /// Opens on the newest audit entry. Entries that arrive while the window is hidden cannot
    /// be followed (there is no rendered list to scroll), so without this the log opened on
    /// its oldest lines every time it was shown.
    /// </summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Dispatcher.UIThread.Post(() =>
        {
            if (_audit is not null && ScrollerOf(_audit) is { } sv)
                sv.Offset = new Vector(sv.Offset.X, sv.Extent.Height);
        }, DispatcherPriority.Background);
    }

    private Control BuildLayout()
    {
        // Star-sized rows either side of a splitter, rather than the audit log's old fixed
        // 160px. A pixel height cannot be dragged, so the log was stuck at four or five visible
        // lines however tall the window got -- and the audit log is the one thing here you
        // actually want to make bigger. MinHeight on both keeps a drag from collapsing either
        // pane to nothing, which is easy to do by accident and awkward to undo.
        var root = new Grid
        {
            Margin = new Thickness(HubTheme.S4),
            RowDefinitions =
            [
                new RowDefinition(GridLength.Auto),                        // header
                new RowDefinition(GridLength.Auto),                        // agents
                new RowDefinition(new GridLength(2, GridUnitType.Star)) { MinHeight = 110 }, // clients
                new RowDefinition(GridLength.Auto),                        // splitter
                new RowDefinition(new GridLength(1, GridUnitType.Star)) { MinHeight = 100 }, // audit
            ],
        };

        var header = BuildHeader();
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var agents = BuildAgents();
        Grid.SetRow(agents, 1);
        root.Children.Add(agents);

        var clients = BuildClients();
        Grid.SetRow(clients, 2);
        root.Children.Add(clients);

        // --- splitter -------------------------------------------------------
        // Visibly a handle, not just a hit-target. A transparent splitter resizes perfectly well
        // and tells nobody it is there -- and "I can't make the log bigger" is a discoverability
        // complaint as much as a layout one. The grab area is the whole row for the pointer;
        // what is drawn is a hairline with a short grip on it.
        var splitter = new GridSplitter
        {
            ResizeDirection = GridResizeDirection.Rows,
            Height = 16,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
            Background = Brushes.Transparent, // the whole row is grabbable, not just the line
        };
        ToolTip.SetTip(splitter, HubTheme.T("Drag to resize the audit log"));
        AutomationProperties.SetName(splitter, HubTheme.T("Resize the audit log"));

        // The line is drawn by elements sharing the row, not by the splitter. Setting the
        // splitter's own Background did not render, and replacing its Template would put its
        // drag behaviour at risk -- so the two concerns are simply separated: the drawing is
        // what you see, the splitter (on top, transparent) is what you grab.
        var hairline = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false, // never steal the drag from the splitter above it
        }.Brush(Border.BackgroundProperty, HubTheme.Line);
        var grip = new Border
        {
            Width = 36,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        }.Brush(Border.BackgroundProperty, HubTheme.LineStrong);

        foreach (var part in new Control[] { hairline, grip, splitter })
        {
            Grid.SetRow(part, 3);
            root.Children.Add(part);
        }

        var audit = BuildAudit();
        Grid.SetRow(audit, 4);
        root.Children.Add(audit);

        return root;
    }

    // ---------------------------------------------------------------- header

    private Control BuildHeader()
    {
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*,Auto"),
            Margin = new Thickness(0, 0, 0, HubTheme.S4),
        };

        if (HubTheme.Logo(22) is { } logo)
        {
            logo.Margin = new Thickness(0, 0, HubTheme.S2, 0);
            header.Children.Add(logo);
        }

        var title = HubTheme.Text("Keincheck Hub", "heading");
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        header.Children.Add(title);

        var version = HubTheme.Text(VersionLabel(), "meta");
        version.VerticalAlignment = VerticalAlignment.Center;
        version.Margin = new Thickness(HubTheme.S2, 2, 0, 0);
        Grid.SetColumn(version, 2);
        header.Children.Add(version);

        // "Set up AI assistant", here as well as in the tray: the same four choices, the same
        // action. A Linux desktop without a tray host has no other way to reach it.
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var (label, targets) in new (string, AgentTarget[])[]
        {
            ("Claude Code", [AgentTarget.ClaudeCode]),
            ("Claude Desktop", [AgentTarget.ClaudeDesktop]),
            ("Kimi Code", [AgentTarget.KimiCode]),
            ("All", AgentSetupUi.AllTargets),
        })
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => SetupAgentsRequested?.Invoke(targets);
            menu.Items.Add(item);
        }

        var setup = new DropDownButton
        {
            Name = "SetupAgentsButton",
            Content = "Set up AI assistant",
            Flyout = menu,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(setup,
            "Add the keincheck-hub MCP server to an AI client's configuration, so it can drive "
            + "the apps connected here. Restart that client afterwards.");
        Grid.SetColumn(setup, 4);
        header.Children.Add(setup);

        return header;
    }

    // ---------------------------------------------------------------- agents

    /// <summary>
    /// Which agent is driving which app, one wire per agent. This is the one place the window
    /// spends its accent colour: the link between an agent and an app is what Keincheck is.
    /// </summary>
    private Control BuildAgents()
    {
        var heading = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(2, 0, 2, HubTheme.S2),
        };
        heading.Children.Add(HubTheme.Text("Agents", "section"));
        var count = HubTheme.Text(null, "meta");
        count[!TextBlock.TextProperty] = new Binding("Agents.Count")
        {
            Converter = new FuncValueConverter<int, string>(n => HubStrings.Format("{0} connected", n)),
        };
        count[!IsVisibleProperty] = new Binding("Agents.Count") { Converter = IsPositive };
        Grid.SetColumn(count, 1);
        heading.Children.Add(count);

        var lines = new ItemsControl
        {
            Name = "AgentList",
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(HubViewModel.Agents)),
            [!IsVisibleProperty] = new Binding("Agents.Count") { Converter = IsPositive },
            ItemTemplate = new FuncDataTemplate<AgentLink>((_, _) => BuildAgentLine(), supportsRecycling: true),
            ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Spacing = 6 }),
        };
        Grid.SetIsSharedSizeScope(lines, true);
        AutomationProperties.SetName(lines, "Connected agents");

        // Empty: the view-model's own sentence ("No AI agent connected.") as the headline, so
        // the designer-path fallback text still shows exactly as the view-model words it.
        var emptyHeadline = HubTheme.Text(null, "title");
        emptyHeadline.FontSize = HubTheme.Body;
        emptyHeadline[!TextBlock.TextProperty] = new Binding(nameof(HubViewModel.DrivingText));
        var emptyBody = HubTheme.Text(HubTheme.T(
            "Agents reach this hub through keincheck-connect. Use Set up AI assistant to add it "
            + "to Claude Code, Claude Desktop or Kimi Code."), "meta");
        emptyBody.TextWrapping = TextWrapping.Wrap;
        var empty = new StackPanel
        {
            Spacing = 2,
            [!IsVisibleProperty] = new Binding("Agents.Count") { Converter = IsZero },
            Children = { emptyHeadline, emptyBody },
        };

        var panel = new Border
        {
            Padding = new Thickness(HubTheme.S4 - 2, HubTheme.S3),
            Child = new Panel { Children = { lines, empty } },
        };
        panel.Classes.Add("panel");

        return new StackPanel
        {
            Margin = new Thickness(0, 0, 0, HubTheme.S4),
            Children = { heading, panel },
        };
    }

    private static Control BuildAgentLine()
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "agent" },
                new ColumnDefinition(new GridLength(64)),
                new ColumnDefinition(GridLength.Star),
            },
        };

        var agent = HubTheme.Text(null, "mono");
        agent.FontWeight = FontWeight.SemiBold;
        agent.VerticalAlignment = VerticalAlignment.Center;
        agent[!TextBlock.TextProperty] = new Binding(nameof(AgentLink.Agent));
        grid.Children.Add(agent);

        // The wire: node, line, node -- the logo's spoke, drawn small. A dashed, hollow-ended
        // wire when the agent has not picked an app, so the state survives without colour.
        var hasTarget = new Binding(nameof(AgentLink.ClientId)) { Converter = ObjectConverters.IsNotNull };
        var noTarget = new Binding(nameof(AgentLink.ClientId)) { Converter = ObjectConverters.IsNull };

        var wire = new Grid { Margin = new Thickness(HubTheme.S3, 0, HubTheme.S3, 0), VerticalAlignment = VerticalAlignment.Center, Height = 8 };
        var solid = new Border { Height = 2, Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center, [!IsVisibleProperty] = hasTarget }
            .Brush(Border.BackgroundProperty, HubTheme.Accent);
        var dashed = new Line
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(30, 0),
            StrokeThickness = 1.5,
            StrokeDashArray = [2, 2],
            Margin = new Thickness(6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            [!IsVisibleProperty] = noTarget,
        }.Brush(Shape.StrokeProperty, HubTheme.InkMuted);
        var from = new Ellipse { Width = 7, Height = 7, HorizontalAlignment = HorizontalAlignment.Left }
            .Brush(Shape.FillProperty, HubTheme.Accent);
        var toOn = new Ellipse { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Right, [!IsVisibleProperty] = hasTarget }
            .Brush(Shape.FillProperty, HubTheme.Accent);
        var toOff = new Ellipse { Width = 8, Height = 8, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Right, [!IsVisibleProperty] = noTarget }
            .Brush(Shape.StrokeProperty, HubTheme.InkMuted);
        wire.Children.Add(solid);
        wire.Children.Add(dashed);
        wire.Children.Add(from);
        wire.Children.Add(toOn);
        wire.Children.Add(toOff);
        Grid.SetColumn(wire, 1);
        grid.Children.Add(wire);

        var name = HubTheme.Text(null);
        name.FontWeight = FontWeight.SemiBold;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name[!TextBlock.TextProperty] = new Binding(nameof(AgentLink.Target)) { TargetNullValue = "No app selected" };

        var id = HubTheme.Text(null, "mono", "muted");
        id.VerticalAlignment = VerticalAlignment.Center;
        id.Margin = new Thickness(HubTheme.S2, 1, 0, 0);
        id.TextTrimming = TextTrimming.CharacterEllipsis;
        id[!TextBlock.TextProperty] = new Binding(nameof(AgentLink.ClientId));
        id[!IsVisibleProperty] = hasTarget;

        var target = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(name, Dock.Left);
        target.Children.Add(name);
        target.Children.Add(id);
        // An agent with no app picked is not an error, just idle: say so in the muted voice.
        name.BindClass("muted", noTarget, null!);
        Grid.SetColumn(target, 2);
        grid.Children.Add(target);

        return grid;
    }

    // ---------------------------------------------------------------- clients

    private Control BuildClients()
    {
        var pane = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };

        var heading = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(2, 0, 2, HubTheme.S2),
        };
        heading.Children.Add(HubTheme.Text("Apps", "section"));
        var summary = HubTheme.Text(null, "meta");
        Grid.SetColumn(summary, 1);
        heading.Children.Add(summary);
        pane.Children.Add(heading);
        TrackClientSummary(summary);

        var list = new ListBox
        {
            Name = "ClientList",
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(HubViewModel.Clients)),
            ItemTemplate = new FuncDataTemplate<ClientRow>((_, _) => BuildClientRow(), supportsRecycling: true),
        };
        list.Classes.Add("rows");
        list.Classes.Add("actions");
        AutomationProperties.SetName(list, "Apps");
        // Tab walks through every row's buttons and toggle. A ListBox is a single tab stop by
        // default, which left the per-row actions unreachable from the keyboard; the rows
        // themselves hold nothing to select, so they step aside as focus targets.
        KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Continue);

        var empty = EmptyState(
            HubTheme.T("No apps yet"),
            HubTheme.T("An app shows up here when it starts with Keincheck enabled, and stays listed so it "
            + "can be launched again later."));
        empty[!IsVisibleProperty] = new Binding("Clients.Count") { Converter = IsZero };

        var panel = new Border
        {
            ClipToBounds = true,
            Child = new Panel { Children = { list, empty } },
        };
        panel.Classes.Add("panel");
        Grid.SetRow(panel, 1);
        pane.Children.Add(panel);

        return pane;
    }

    /// <summary>Keeps "3 connected, 1 offline" in step with the list.</summary>
    private void TrackClientSummary(TextBlock summary)
    {
        void Update()
        {
            var connected = _vm.Clients.Count(c => c.IsConnected);
            var offline = _vm.Clients.Count - connected;
            summary.Text = (connected, offline) switch
            {
                (0, 0) => string.Empty,
                (_, 0) => HubStrings.Format("{0} connected", connected),
                (0, _) => HubStrings.Format("{0} offline", offline),
                _ => HubStrings.Format("{0} connected, {1} offline", connected, offline),
            };
        }

        void OnRow(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(ClientRow.IsConnected))
                Update();
        }

        foreach (var row in _vm.Clients)
            row.PropertyChanged += OnRow;
        _vm.Clients.CollectionChanged += (_, e) =>
        {
            foreach (var row in e.NewItems?.OfType<ClientRow>() ?? [])
                row.PropertyChanged += OnRow;
            foreach (var row in e.OldItems?.OfType<ClientRow>() ?? [])
                row.PropertyChanged -= OnRow;
            Update();
        };
        Update();
    }

    /// <summary>
    /// One client: a status mark, the name and its state chips, the id and vitals underneath,
    /// and the actions on the right (wrapping under the vitals when the window is narrow).
    /// </summary>
    /// <remarks>
    /// Everything reads the row from <c>DataContext</c> at the moment it is used, never from a
    /// variable captured when the template was built: the list recycles row controls, and a
    /// captured row would send a click to whichever client the control showed first.
    /// </remarks>
    internal Control BuildClientRow()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            Margin = new Thickness(HubTheme.S3, 10, HubTheme.S3, 10),
        };

        // Connected is a filled dot, offline a hollow ring: the shape carries it, the colour
        // only agrees, and the vitals line says it in words.
        var on = new Ellipse { Width = 9, Height = 9, [!IsVisibleProperty] = new Binding(nameof(ClientRow.IsConnected)) }
            .Brush(Shape.FillProperty, HubTheme.Ok);
        var off = new Ellipse
        {
            Width = 9,
            Height = 9,
            StrokeThickness = 1.5,
            [!IsVisibleProperty] = new Binding(nameof(ClientRow.IsConnected)) { Converter = BoolConverters.Not },
        }.Brush(Shape.StrokeProperty, HubTheme.InkMuted);
        var mark = new Panel
        {
            Width = 9,
            Height = 9,
            Margin = new Thickness(0, 0, HubTheme.S3 - 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { on, off },
        };
        grid.Children.Add(mark);

        // name + chips
        var title = HubTheme.Text(null, "title");
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        title[!TextBlock.TextProperty] = new Binding(nameof(ClientRow.Display));

        var active = HubTheme.Chip("Active", "solid");
        active[!IsVisibleProperty] = new Binding(nameof(ClientRow.IsActive));
        ToolTip.SetTip(active, HubTheme.T("New agents start on this app. Make active points every connected agent here."));
        var remote = HubTheme.Chip("Remote", "remote");
        remote[!IsVisibleProperty] = new Binding(nameof(ClientRow.IsRemote));
        ToolTip.SetTip(remote, HubTheme.T("Runs on another machine. The hub cannot launch or restart it."));
        var driven = HubTheme.Chip(string.Empty, "accent");
        ((TextBlock)driven.Child!)[!TextBlock.TextProperty] = new Binding(nameof(ClientRow.ClaimedBy))
        {
            Converter = new FuncValueConverter<string?, string?>(who => who is null ? null : HubStrings.Format("Driven by {0}", who)),
        };
        driven[!IsVisibleProperty] = new Binding(nameof(ClientRow.IsClaimed));

        var line1 = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        line1.Children.Add(title);
        foreach (var chip in new Control[] { active, driven, remote })
        {
            chip.Margin = new Thickness(HubTheme.S2 - 2, 1, 0, 1);
            line1.Children.Add(chip);
        }
        Grid.SetColumn(line1, 1);
        grid.Children.Add(line1);

        // read-only toggle
        var readOnly = new CheckBox
        {
            Content = HubTheme.T("Read-only"),
            Margin = new Thickness(HubTheme.S2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            [!ToggleButton_IsCheckedProperty()] = new Binding(nameof(ClientRow.ReadOnly)) { Mode = BindingMode.OneWay },
        };
        readOnly.Classes.Add("compact");
        readOnly.Classes.Add("warn");
        ToolTip.SetTip(readOnly, HubTheme.T("Agents can look but not change anything: every tool that would change this app is refused."));
        readOnly.IsCheckedChanged += (_, _) =>
        {
            if (readOnly.DataContext is not ClientRow row)
                return;
            var v = readOnly.IsChecked ?? false;
            if (v != row.ReadOnly)
                _vm.SetReadOnly(row.ClientId, v);
        };
        Grid.SetColumn(readOnly, 2);
        grid.Children.Add(readOnly);

        // id + vitals
        var id = HubTheme.Text(null, "mono", "muted");
        id.VerticalAlignment = VerticalAlignment.Center;
        id[!TextBlock.TextProperty] = new Binding(nameof(ClientRow.ClientId));
        var vitals = HubTheme.Text(null, "meta");
        vitals.VerticalAlignment = VerticalAlignment.Center;
        vitals.TextTrimming = TextTrimming.CharacterEllipsis;
        vitals.Margin = new Thickness(HubTheme.S2, 0, 0, 0);
        // StatusLine is the row's "something changed" signal (it is raised for every field it
        // summarises); the text itself is rebuilt from the row so the chips above are not
        // repeated here.
        vitals[!TextBlock.TextProperty] = new MultiBinding
        {
            Bindings = { new Binding(nameof(ClientRow.StatusLine)), new Binding(".") },
            Converter = new FuncMultiValueConverter<object?, string>(v => v.LastOrDefault() is ClientRow r ? Vitals(r) : string.Empty),
        };
        var line2 = new DockPanel { Margin = new Thickness(0, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(id, Dock.Left);
        line2.Children.Add(id);
        line2.Children.Add(vitals);
        Grid.SetRow(line2, 1);
        Grid.SetColumn(line2, 1);
        grid.Children.Add(line2);

        // actions
        // make-active
        var activate = new Button { Content = HubTheme.T("Make active") };
        ToolTip.SetTip(activate, HubTheme.T("Point every connected agent at this app."));
        activate.Click += (s, _) =>
        {
            if ((s as Control)?.DataContext is ClientRow row)
                _vm.SelectActive(row.ClientId);
        };

        // Release the write-claim. Only one agent at a time may drive an app, and the claim
        // is normally released when that agent disconnects — so this is the operator's way
        // out of the one case that cannot resolve itself: an agent that died without its
        // transport closing still holds the app until the idle timeout. Enabled only while
        // somebody actually holds it, so the button never invites a no-op.
        var release = new Button
        {
            Content = HubTheme.T("Release"),
            [!Button.IsEnabledProperty] = new Binding(nameof(ClientRow.IsClaimed)) { Mode = BindingMode.OneWay },
        };
        ToolTip.SetTip(release, HubTheme.T(
            "Free this app from the agent currently driving it, so another agent can take over. "
            + "Use when an agent has gone away without releasing."));
        release.Click += (s, _) =>
        {
            if ((s as Control)?.DataContext is ClientRow row)
                _vm.ReleaseClaim(row.ClientId);
        };

        // launch / restart -- disabled for a remote client, whose process is on another
        // machine. The broker refuses these anyway; greying them out means the operator is
        // never left wondering why a button did nothing.
        var launch = new Button
        {
            Content = HubTheme.T("Launch"),
            [!Button.IsEnabledProperty] = new Binding(nameof(ClientRow.CanLaunch)),
            [!ToolTip.TipProperty] = new Binding(nameof(ClientRow.CanLaunch))
            {
                Converter = new FuncValueConverter<bool, string?>(can => can
                    ? null
                    : HubTheme.T("This client is on another machine; the hub cannot start processes there.")),
            },
        };
        launch.Click += async (s, _) =>
        {
            if ((s as Control)?.DataContext is ClientRow row)
                await _vm.LaunchAsync(row.ClientId);
        };

        var restart = new Button
        {
            Content = HubTheme.T("Restart"),
            [!Button.IsEnabledProperty] = new Binding(nameof(ClientRow.CanLaunch)),
            [!ToolTip.TipProperty] = new Binding(nameof(ClientRow.CanLaunch))
            {
                Converter = new FuncValueConverter<bool, string?>(can => can
                    ? null
                    : HubTheme.T("This client is on another machine; the hub cannot restart it.")),
            },
        };
        restart.Click += async (s, _) =>
        {
            if ((s as Control)?.DataContext is ClientRow row)
                await _vm.RestartAsync(row.ClientId);
        };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = HubTheme.S1,
            Margin = new Thickness(HubTheme.S2, 3, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var button in new[] { activate, release, launch, restart })
        {
            button.Classes.Add("compact");
            // A disabled button's tooltip is the only explanation of why it is disabled.
            ToolTip.SetShowOnDisabled(button, true);
            actions.Children.Add(button);
        }
        Grid.SetRow(actions, 1);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        // Narrow window: the actions move under the vitals instead of squeezing the name out.
        grid.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width - mark.Bounds.Width - actions.DesiredSize.Width < 230;
            Grid.SetRow(actions, narrow ? 2 : 1);
            Grid.SetColumn(actions, narrow ? 1 : 2);
            Grid.SetColumnSpan(actions, narrow ? 2 : 1);
            actions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            actions.Margin = narrow ? new Thickness(0, HubTheme.S2, 0, 0) : new Thickness(HubTheme.S2, 3, 0, 0);
        };

        return grid;
    }

    /// <summary>The row's second line: connected or not, its process, its tool count.</summary>
    private static string Vitals(ClientRow row)
    {
        var parts = new List<string> { HubTheme.T(row.IsConnected ? "Connected" : "Offline") };
        if (row.Info.ProcessId > 0 && !row.IsRemote)
            parts.Add($"pid {row.Info.ProcessId}");
        parts.Add(HubStrings.Format(row.ToolCount == 1 ? "{0} tool" : "{0} tools", row.ToolCount));
        return string.Join(" · ", parts);
    }

    // ---------------------------------------------------------------- audit

    private Control BuildAudit()
    {
        // Header and log share one star row so the splitter has exactly two panes to move
        // between. With the header in its own Auto row the splitter's neighbour would have
        // been that header, which cannot resize, and the drag would do nothing.
        var pane = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };

        var heading = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(2, 0, 2, HubTheme.S2),
        };
        heading.Children.Add(HubTheme.Text("Audit log", "section"));
        var hint = HubTheme.Text("AI tool calls and hub events, newest last", "meta");
        Grid.SetColumn(hint, 1);
        heading.Children.Add(hint);
        pane.Children.Add(heading);

        var audit = new ListBox
        {
            Name = "AuditLog",
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(HubViewModel.Audit)),
            ItemTemplate = new FuncDataTemplate<string>((line, _) => BuildAuditLine(line), supportsRecycling: false),
            // Not virtualized: the view-model keeps at most 200 lines, and a virtualizing panel
            // only estimates the height of lines it has not laid out -- so with wrapped error
            // lines "scroll to the end" stopped short of the newest entry.
            ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel()),
            Padding = new Thickness(0, HubTheme.S1),
        };
        audit.Classes.Add("rows");
        audit.Classes.Add("log");
        AutomationProperties.SetName(audit, "Audit log");
        _audit = audit;

        var empty = EmptyState(
            HubTheme.T("No tool calls yet"),
            HubTheme.T("Every call an agent makes, and every app that attaches or is released, is listed here as it happens."));
        empty[!IsVisibleProperty] = new Binding("Audit.Count") { Converter = IsZero };

        var panel = new Border
        {
            ClipToBounds = true,
            Child = new Panel { Children = { audit, empty } },
        };
        panel.Classes.Add("panel");
        panel.Classes.Add("sunken");
        Grid.SetRow(panel, 1);
        pane.Children.Add(panel);

        KeepAuditScrolled(audit, _vm.Audit);

        return pane;
    }

    /// <summary>
    /// One audit line, split into its time, its outcome mark and the rest. The mark keeps its
    /// glyph (the colour only agrees with it), and a failed call is tinted as a whole so it
    /// stands out of a long run of successes.
    /// </summary>
    private static Control BuildAuditLine(string? line)
    {
        var (time, mark, body, tone) = ParseAuditLine(line ?? string.Empty);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,22,*") };

        var t = HubTheme.Text(time, "mono", "muted");
        t.Margin = new Thickness(0, 0, HubTheme.S2, 0);
        grid.Children.Add(t);

        var m = HubTheme.Text(mark, "mono");
        m.FontWeight = FontWeight.Bold;
        m.HorizontalAlignment = HorizontalAlignment.Center;
        if (tone is not null)
            m.Classes.Add(tone);
        Grid.SetColumn(m, 1);
        grid.Children.Add(m);

        var b = HubTheme.Text(body, "mono");
        b.TextWrapping = TextWrapping.Wrap;
        if (tone is "danger")
            b.Classes.Add("danger");
        Grid.SetColumn(b, 2);
        grid.Children.Add(b);

        return grid;
    }

    /// <summary>
    /// Splits an <see cref="AuditEntry.Summary"/> (or a hub note) into its parts. Anything not
    /// in the expected shape is shown whole, never dropped.
    /// </summary>
    internal static (string Time, string Mark, string Body, string? Tone) ParseAuditLine(string line)
    {
        // "HH:mm:ss  <mark> <rest>"
        if (line.Length < 10 || line[2] != ':' || line[5] != ':')
            return (string.Empty, string.Empty, line, null);

        var time = line[..8];
        var rest = line[8..].TrimStart();
        if (rest.Length == 0)
            return (time, string.Empty, string.Empty, null);

        var (mark, tone) = rest[0] switch
        {
            '✓' => ("✓", "ok"),
            '✗' => ("✗", "danger"),
            '→' => ("→", "accent"),
            '!' => ("!", "warn"),
            _ => ((string?)null, (string?)null),
        };
        if (mark is null)
            return (time, "·", rest, "muted"); // hub events: "[attach] ...", "[escalate] ..."

        return (time, mark, rest[1..].TrimStart(), tone);
    }

    /// <summary>
    /// Follows the newest audit entry, but only while the view is already at the bottom.
    /// </summary>
    /// <remarks>
    /// The log appends and never stops, so without this it sat on the first few entries and
    /// every new tool call went out of sight. Following unconditionally is the other failure:
    /// it would yank the view away the moment you scrolled up to read what an agent just did,
    /// which is precisely when the log matters. So it follows from the bottom and gets out of
    /// the way as soon as you scroll off it -- and resumes when you scroll back down.
    /// </remarks>
    /// <param name="entries">
    /// The collection itself, NOT <c>audit.ItemsSource</c>. The binding has not been evaluated
    /// while the layout is being built, so ItemsSource is still null here — reading it silently
    /// subscribed to nothing and the log never followed at all.
    /// </param>
    private static void KeepAuditScrolled(ListBox audit, System.Collections.ObjectModel.ObservableCollection<string> entries)
    {
        entries.CollectionChanged += (_, e) =>
        {
            if (e.Action is not System.Collections.Specialized.NotifyCollectionChangedAction.Add)
                return;

            if (entries.Count == 0)
                return;

            // Measured BEFORE the new row is laid out: once the extent grows, the old offset
            // would no longer look like "at the bottom" and following would stop after one row.
            var scroll = ScrollerOf(audit);

            // No ScrollViewer yet means the list has not been rendered, so there is nothing to
            // scroll away from and following is unambiguously right.
            if (scroll is not null && !IsAtBottom(scroll))
                return;

            // Posted, not called inline: the item is in the collection before a container for
            // it exists, so acting now would scroll to where the list used to end. And the
            // offset is set directly rather than via ScrollIntoView, which does not move a
            // virtualized ListBox whose target container has not been realized -- the reason
            // the log still sat on its first entries after the first attempt at this.
            Dispatcher.UIThread.Post(() =>
            {
                if (ScrollerOf(audit) is { } sv)
                    sv.Offset = new Vector(sv.Offset.X, sv.Extent.Height);
            }, DispatcherPriority.Background);
        };
    }

    /// <summary>
    /// Whether the view is parked at the bottom. The tolerance is one row's worth: a list
    /// scrolled to the end can sit a fraction of a pixel short of its extent, and an exact
    /// comparison would read that as "the user scrolled up" and stop following forever.
    /// </summary>
    private static bool IsAtBottom(ScrollViewer scroll) =>
        scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 24;

    /// <summary>The list's own ScrollViewer, or null before it has been rendered.</summary>
    private static ScrollViewer? ScrollerOf(ListBox list) =>
        list.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    // ---------------------------------------------------------------- shared bits

    private static readonly IValueConverter IsZero = new FuncValueConverter<int, bool>(n => n == 0);
    private static readonly IValueConverter IsPositive = new FuncValueConverter<int, bool>(n => n > 0);

    /// <summary>An empty state: what is missing, and what makes it appear.</summary>
    internal static Control EmptyState(string headline, string body)
    {
        var h = HubTheme.Text(headline, "section");
        h.HorizontalAlignment = HorizontalAlignment.Center;
        var b = HubTheme.Text(body, "meta");
        b.TextWrapping = TextWrapping.Wrap;
        b.TextAlignment = TextAlignment.Center;
        b.MaxWidth = 360;
        return new StackPanel
        {
            Spacing = HubTheme.S1,
            Margin = new Thickness(HubTheme.S5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Children = { h, b },
        };
    }

    private static Avalonia.AvaloniaProperty ToggleButton_IsCheckedProperty()
        => Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty;
}
