using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Keincheck.Avalonia;
using Keincheck.Core;
using Keincheck.Core.Tools;
using Xunit;

namespace Keincheck.Tests;

/// <summary>
/// The two selector features figure scripts anchor callouts with, matched against real
/// Avalonia controls through the neutral <see cref="ControlRegistry"/> /
/// <see cref="IUiAdapter"/> surface: <c>[AutomationName=value]</c> (the accessible name, as a
/// screen reader announces it, never the <c>x:Name</c>) and <c>:has-text(text)</c> (the
/// control's flattened visible text, exactly what <c>get_text</c> returns for it). Parsing is
/// <see cref="SelectorParserTests"/>.
/// </summary>
/// <remarks>
/// The windows are shown (and closed afterwards) because <c>:has-text</c> reads visible text
/// only, and a window that was never shown is not visible.
/// </remarks>
[Collection(HeadlessCollection.Name)]
public sealed class FigureSelectorUiTests
{
    private readonly HeadlessSession _session;

    public FigureSelectorUiTests(HeadlessSession session) => _session = session;

    private static IUiAdapter NewAdapter() => new AvaloniaUiAdapter(new PropertyValueSerializer(8));

    // ---- [AutomationName=value] ----------------------------------------------

    /// <summary>
    /// An icon button with an accessible name and a different x:Name, a second icon button,
    /// a text button whose accessible name is derived by its peer from its string content,
    /// and a border that has an x:Name but no accessible name at all.
    /// </summary>
    private sealed class AutomationNameWindow
    {
        public Window Window { get; }
        public Button CameraSettings { get; }
        public Button ReportProblem { get; }
        public Button Save { get; }
        public Border Unnamed { get; }

        public AutomationNameWindow()
        {
            CameraSettings = new Button { Name = "CameraSettingsButton", Content = new Border { Width = 16, Height = 16 } };
            AutomationProperties.SetName(CameraSettings, "Camera Settings");

            ReportProblem = new Button { Name = "ReportButton", Content = new Border { Width = 16, Height = 16 } };
            AutomationProperties.SetName(ReportProblem, "Report a Problem");

            Save = new Button { Name = "SaveButton", Content = "Save" };
            Unnamed = new Border { Name = "Plain", Width = 10, Height = 10 };

            var panel = new StackPanel();
            panel.Children.Add(CameraSettings);
            panel.Children.Add(ReportProblem);
            panel.Children.Add(Save);
            panel.Children.Add(Unnamed);
            Window = new Window { Width = 300, Height = 200, Content = panel };
        }
    }

    [Fact]
    public void GetAccessibleName_Is_The_Peer_Name_And_Never_The_XName()
    {
        _session.RunOnUiThread(() =>
        {
            IUiAdapter ui = NewAdapter();
            var w = new AutomationNameWindow();

            Assert.Equal("Camera Settings", ui.GetAccessibleName(w.CameraSettings));
            Assert.Equal("Save", ui.GetAccessibleName(w.Save)); // the peer's derivation from Content
            Assert.Null(ui.GetAccessibleName(w.Unnamed));       // x:Name "Plain" is not an accessible name
            Assert.Null(ui.GetAccessibleName(new object()));
        });
    }

    [Fact]
    public void AutomationName_Finds_An_Icon_Button_By_Its_Accessible_Name()
    {
        _session.RunOnUiThread(() =>
        {
            var registry = new ControlRegistry();
            IUiAdapter ui = NewAdapter();
            var w = new AutomationNameWindow();

            Assert.Same(w.CameraSettings, Assert.Single(registry.Query("[AutomationName=Camera Settings]", ui, w.Window)));
            Assert.Same(w.CameraSettings, Assert.Single(registry.Query("Button[AutomationName='Camera Settings']", ui, w.Window)));
            Assert.Same(w.CameraSettings, Assert.Single(registry.Query("Button[AutomationName=\"Camera Settings\"]", ui, w.Window)));
            Assert.Same(w.ReportProblem, Assert.Single(registry.Query("Button[AutomationName=Report a Problem]", ui, w.Window)));

            // A peer's own derivation counts: a string Content is the button's accessible name.
            Assert.Same(w.Save, Assert.Single(registry.Query("Button[AutomationName=Save]", ui, w.Window)));

            // Ordinal and case-sensitive.
            Assert.Empty(registry.Query("[AutomationName=camera settings]", ui, w.Window));
            Assert.Empty(registry.Query("[AutomationName=Camera]", ui, w.Window));
        });
    }

    [Fact]
    public void AutomationName_Does_Not_Fall_Back_To_The_XName()
    {
        _session.RunOnUiThread(() =>
        {
            var registry = new ControlRegistry();
            IUiAdapter ui = NewAdapter();
            var w = new AutomationNameWindow();

            // The icon button's x:Name is not its accessible name; #Name is what finds it by x:Name.
            Assert.Empty(registry.Query("[AutomationName=CameraSettingsButton]", ui, w.Window));
            Assert.Same(w.CameraSettings, Assert.Single(registry.Query("#CameraSettingsButton", ui, w.Window)));

            // A control with an x:Name and no accessible name never matches by AutomationName.
            Assert.Empty(registry.Query("[AutomationName=Plain]", ui, w.Window));
            Assert.Empty(registry.Query("[AutomationName=SaveButton]", ui, w.Window));
            Assert.Empty(registry.Query("[AutomationName='']", ui, w.Window));
        });
    }

    // ---- :has-text(text) ------------------------------------------------------

    /// <summary>
    /// Two overlay cards with different text, a card whose second line sits in a collapsed
    /// container, a button whose label holds parentheses, and a plain button.
    /// </summary>
    private sealed class TextWindow
    {
        public Window Window { get; }
        public Border SdkCard { get; }
        public TextBlock SdkName { get; }
        public TextBlock SdkLabel { get; }
        public Border ConnectCard { get; }
        public Border HiddenCard { get; }
        public Button Iron { get; }
        public Button Report { get; }

        public TextWindow()
        {
            SdkName = new TextBlock { Text = "Optris.Sdk 12.0.28" };
            SdkLabel = new TextBlock { Text = "SDK version" };
            var sdkStack = new StackPanel();
            sdkStack.Children.Add(SdkName);
            sdkStack.Children.Add(SdkLabel);
            SdkCard = new Border { Name = "SdkCard", Child = sdkStack };
            SdkCard.Classes.Add("OverlayCard");

            ConnectCard = new Border { Name = "ConnectCard", Child = new TextBlock { Text = "Connect 2.0.1" } };
            ConnectCard.Classes.Add("OverlayCard");

            // The second line is inside a collapsed container: not visible, so not text.
            var collapsed = new StackPanel { IsVisible = false };
            collapsed.Children.Add(new TextBlock { Text = "Hidden secret" });
            var hiddenStack = new StackPanel();
            hiddenStack.Children.Add(new TextBlock { Text = "Visible part" });
            hiddenStack.Children.Add(collapsed);
            hiddenStack.Children.Add(new TextBlock { Text = "Collapsed line", IsVisible = false });
            HiddenCard = new Border { Name = "HiddenCard", Child = hiddenStack };

            Iron = new Button { Name = "IronButton", Content = "Iron(III) oxide" };
            Report = new Button { Name = "ReportButton", Content = "Report a Problem" };

            var panel = new StackPanel { Name = "Root" };
            panel.Children.Add(SdkCard);
            panel.Children.Add(ConnectCard);
            panel.Children.Add(HiddenCard);
            panel.Children.Add(Iron);
            panel.Children.Add(Report);
            Window = new Window { Width = 400, Height = 300, Content = panel };
        }
    }

    /// <summary>Builds and shows a <see cref="TextWindow"/>, runs <paramref name="body"/>, closes it.</summary>
    private void WithTextWindow(Action<ControlRegistry, IUiAdapter, TextWindow> body)
    {
        _session.RunOnUiThread(() =>
        {
            var w = new TextWindow();
            w.Window.Show();
            try
            {
                body(new ControlRegistry(), NewAdapter(), w);
            }
            finally
            {
                w.Window.Close();
            }
        });
    }

    [Fact]
    public void HasText_Tells_Two_Borders_Apart_By_Their_Text()
    {
        WithTextWindow((registry, ui, w) =>
        {
            Assert.Same(w.SdkCard, Assert.Single(registry.Query("Border:has-text(Optris.Sdk)", ui, w.Window)));
            Assert.Same(w.ConnectCard, Assert.Single(registry.Query("Border:has-text(Connect)", ui, w.Window)));
            Assert.Same(w.SdkCard, Assert.Single(registry.Query("Border.OverlayCard:has-text(Optris.Sdk)", ui, w.Window)));
            Assert.Same(w.ConnectCard, Assert.Single(registry.Query("Border.OverlayCard:has-text('Connect 2.0')", ui, w.Window)));
            Assert.Empty(registry.Query("Border:has-text(Nothing like this)", ui, w.Window));

            // Ordinal and case-sensitive.
            Assert.Empty(registry.Query("Border:has-text(optris.sdk)", ui, w.Window));
        });
    }

    [Fact]
    public void HasText_Matches_The_Flattened_Text_Across_Fragments()
    {
        WithTextWindow((registry, ui, w) =>
        {
            // get_text joins the two TextBlocks with one space; :has-text sees the same string.
            Assert.Same(w.SdkCard, Assert.Single(registry.Query("Border:has-text(12.0.28 SDK version)", ui, w.Window)));
        });
    }

    [Fact]
    public void HasText_Chained_Requires_Every_Text()
    {
        WithTextWindow((registry, ui, w) =>
        {
            Assert.Same(w.SdkCard, Assert.Single(registry.Query("Border:has-text(Optris.Sdk):has-text(SDK version)", ui, w.Window)));
            Assert.Empty(registry.Query("Border:has-text(Optris.Sdk):has-text(Connect)", ui, w.Window));
        });
    }

    [Fact]
    public void HasText_Ignores_Text_In_Collapsed_Children()
    {
        WithTextWindow((registry, ui, w) =>
        {
            Assert.Same(w.HiddenCard, Assert.Single(registry.Query("Border:has-text(Visible part)", ui, w.Window)));
            Assert.Empty(registry.Query("Border:has-text(Hidden secret)", ui, w.Window));
            Assert.Empty(registry.Query("Border:has-text(Collapsed line)", ui, w.Window));
            Assert.Empty(registry.Query(":has-text(Hidden secret)", ui, w.Window));
        });
    }

    [Fact]
    public void HasText_Argument_May_Hold_Parentheses()
    {
        WithTextWindow((registry, ui, w) =>
        {
            Assert.Same(w.Iron, Assert.Single(registry.Query("Button:has-text(Iron(III) oxide)", ui, w.Window)));
            Assert.Same(w.Iron, Assert.Single(registry.Query("Button:has-text('Iron(III) oxide')", ui, w.Window)));
            Assert.Same(w.Iron, Assert.Single(registry.Query("Button:has-text((III))", ui, w.Window)));
        });
    }

    [Fact]
    public void Descendant_Combinator_After_A_HasText_Step()
    {
        WithTextWindow((registry, ui, w) =>
        {
            var matches = registry.Query("Border:has-text(SDK) TextBlock", ui, w.Window);
            Assert.Equal(new object[] { w.SdkName, w.SdkLabel }, matches);

            // And with a child combinator through the card's StackPanel.
            Assert.Same(w.SdkLabel, Assert.Single(registry.Query("Border:has-text(SDK) > StackPanel > TextBlock:has-text(version)", ui, w.Window)));
        });
    }

    [Fact]
    public void Standalone_HasText_Matches_Every_Control_Whose_Subtree_Holds_The_Text()
    {
        WithTextWindow((registry, ui, w) =>
        {
            var matches = registry.Query(":has-text(Report a Problem)", ui, w.Window);

            // The button and every ancestor up to the window: the walk covers the subtree,
            // which is why a type or class should narrow it.
            Assert.Contains(w.Report, matches);
            Assert.Contains(w.Window, matches);
            Assert.DoesNotContain(w.Iron, matches);
            Assert.DoesNotContain(w.SdkCard, matches);
        });
    }

    [Fact]
    public void Malformed_HasText_Queries_Return_Empty()
    {
        WithTextWindow((registry, ui, w) =>
        {
            Assert.Empty(registry.Query("Border:has-text()", ui, w.Window));
            Assert.Empty(registry.Query("Border:has-text(SDK", ui, w.Window));
            Assert.Empty(registry.Query("Border:contains(SDK)", ui, w.Window));
        });
    }

    [Fact]
    public void GetText_And_HasText_Read_The_Same_Text()
    {
        var results = _session.RunOnUiThread(() =>
        {
            var w = new TextWindow();
            w.Window.Show();
            try
            {
                var registry = new ControlRegistry();
                IUiAdapter ui = NewAdapter();
                IUiDispatcher dispatcher = new AvaloniaUiDispatcher();

                string TextOf(Control c) => JsonSerializer.Serialize(InspectionTools
                    .GetText(registry, ui, dispatcher, handle: registry.Assign(c))
                    .GetAwaiter().GetResult());

                return (Sdk: TextOf(w.SdkCard), Hidden: TextOf(w.HiddenCard));
            }
            finally { w.Window.Close(); }
        });

        // get_text's output is unchanged by the move to the shared walk: fragments in
        // document order, joined with one space, collapsed text left out.
        using (var sdk = JsonDocument.Parse(results.Sdk))
        {
            Assert.True(sdk.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(2, sdk.RootElement.GetProperty("fragments").GetInt32());
            Assert.Equal("Optris.Sdk 12.0.28 SDK version", sdk.RootElement.GetProperty("text").GetString());
        }

        using (var hidden = JsonDocument.Parse(results.Hidden))
        {
            Assert.Equal(1, hidden.RootElement.GetProperty("fragments").GetInt32());
            Assert.Equal("Visible part", hidden.RootElement.GetProperty("text").GetString());
        }
    }
}
