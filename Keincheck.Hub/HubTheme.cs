using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Keincheck.Hub;

/// <summary>
/// The hub's look, in one place: the colour tokens for light and dark, the type ramp, the
/// spacing scale, and the handful of style classes the windows are built from. Code-only, like
/// the rest of the hub's UI.
/// </summary>
/// <remarks>
/// <para>
/// The direction is a quiet switchboard. Neutral, slightly cool surfaces and hairlines keep the
/// dense data (client rows, the audit log) readable at a glance; the one strong colour is the
/// sky blue of the logo, and it is spent on what Keincheck is actually about: the live link
/// between an agent and the app it drives. Status colours (connected, read-only, remote, error)
/// always travel with a word or a glyph, so nothing is carried by colour alone.
/// </para>
/// <para>
/// The theme follows the operating system's light/dark setting (Fluent's default variant), and
/// every colour below is checked against WCAG AA for the surfaces it is drawn on.
/// </para>
/// </remarks>
internal static class HubTheme
{
    public static string T(string text) => HubStrings.Get(text);
    // ------------------------------------------------------------------ type ramp

    /// <summary>Chips and fine print.</summary>
    public const double Caption = 11;

    /// <summary>Secondary lines, metadata, the audit log.</summary>
    public const double Small = 12;

    /// <summary>Body copy and controls.</summary>
    public const double Body = 13;

    /// <summary>Row titles.</summary>
    public const double Title = 14;

    /// <summary>The window heading.</summary>
    public const double Heading = 16;

    /// <summary>
    /// Identifiers (client ids, agent labels, serials) and the audit log. A fallback chain, so
    /// each platform lands on its own good monospace.
    /// </summary>
    public static readonly FontFamily Mono =
        new("Cascadia Mono, Consolas, SF Mono, Menlo, DejaVu Sans Mono, Liberation Mono, monospace");

    // ------------------------------------------------------------------ spacing (4px grid)

    public const double S1 = 4;
    public const double S2 = 8;
    public const double S3 = 12;
    public const double S4 = 16;
    public const double S5 = 24;

    // ------------------------------------------------------------------ resource keys

    public const string Canvas = "Kc.Canvas";
    public const string Surface = "Kc.Surface";
    public const string Sunken = "Kc.Sunken";
    public const string Line = "Kc.Line";
    public const string LineStrong = "Kc.LineStrong";
    public const string Hover = "Kc.Hover";
    public const string Ink = "Kc.Ink";
    public const string InkMuted = "Kc.InkMuted";
    public const string Accent = "Kc.Accent";
    public const string AccentWash = "Kc.AccentWash";
    public const string Ok = "Kc.Ok";
    public const string OkWash = "Kc.OkWash";
    public const string Warn = "Kc.Warn";
    public const string WarnWash = "Kc.WarnWash";
    public const string OnWarn = "Kc.OnWarn";
    public const string Danger = "Kc.Danger";
    public const string DangerWash = "Kc.DangerWash";
    public const string Remote = "Kc.Remote";
    public const string RemoteWash = "Kc.RemoteWash";

    private static readonly Dictionary<string, (string Light, string Dark)> s_tokens = new()
    {
        [Canvas] = ("#F3F6F9", "#12181F"),
        [Surface] = ("#FFFFFF", "#19212A"),
        [Sunken] = ("#F7F9FB", "#141B22"),
        [Line] = ("#DCE3EA", "#29343F"),
        [LineStrong] = ("#B4C0CC", "#3E4C5A"),
        [Hover] = ("#EEF3F7", "#1F2933"),
        [Ink] = ("#17212B", "#E4EBF2"),
        [InkMuted] = ("#556372", "#9AA9B8"),
        [Accent] = ("#0369A1", "#5CC8F7"),
        [AccentWash] = ("#E7F3FA", "#10293A"),
        [Ok] = ("#12733A", "#5BD98A"),
        [OkWash] = ("#E8F5EC", "#12301F"),
        [Warn] = ("#9A5B06", "#F2B84B"),
        [WarnWash] = ("#FBF1E1", "#33270F"),
        [OnWarn] = ("#FFFFFF", "#2A1A00"),
        [Danger] = ("#B42318", "#FF8F87"),
        [DangerWash] = ("#FCEBEA", "#3A1B1B"),
        [Remote] = ("#6941C6", "#B9A3FF"),
        [RemoteWash] = ("#F1ECFB", "#272042"),
    };

    /// <summary>
    /// Fluent's own keys, re-pointed at the tokens so stock controls (buttons, text boxes, the
    /// accent button, menus) match without re-templating any of them.
    /// </summary>
    private static readonly Dictionary<string, (string Light, string Dark)> s_fluent = new()
    {
        ["ButtonBackground"] = ("#EEF2F6", "#232D38"),
        ["ButtonBackgroundPointerOver"] = ("#E3E9EF", "#2B3744"),
        ["ButtonBackgroundPressed"] = ("#D6DEE6", "#33404E"),
        ["ButtonBackgroundDisabled"] = ("#F4F6F8", "#1C242D"),
        ["ButtonBorderBrush"] = ("#D3DBE3", "#34414F"),
        ["ButtonBorderBrushPointerOver"] = ("#B4C0CC", "#46566A"),
        ["ButtonBorderBrushPressed"] = ("#B4C0CC", "#46566A"),
        ["ButtonBorderBrushDisabled"] = ("#E4E9EE", "#232C36"),
        ["ButtonForeground"] = ("#17212B", "#E4EBF2"),
        ["ButtonForegroundPointerOver"] = ("#17212B", "#E4EBF2"),
        ["ButtonForegroundPressed"] = ("#17212B", "#E4EBF2"),
        ["ButtonForegroundDisabled"] = ("#8A96A3", "#5F6D7B"),

        ["AccentButtonBackground"] = ("#0369A1", "#38BDF8"),
        ["AccentButtonBackgroundPointerOver"] = ("#075985", "#7DD3FC"),
        ["AccentButtonBackgroundPressed"] = ("#0C4A6E", "#0EA5E9"),
        ["AccentButtonBorderBrush"] = ("#0369A1", "#38BDF8"),
        ["AccentButtonBorderBrushPointerOver"] = ("#075985", "#7DD3FC"),
        ["AccentButtonBorderBrushPressed"] = ("#0C4A6E", "#0EA5E9"),
        ["AccentButtonForeground"] = ("#FFFFFF", "#082F49"),
        ["AccentButtonForegroundPointerOver"] = ("#FFFFFF", "#082F49"),
        ["AccentButtonForegroundPressed"] = ("#FFFFFF", "#082F49"),

        ["TextControlBackground"] = ("#FFFFFF", "#141B22"),
        ["TextControlBackgroundPointerOver"] = ("#FFFFFF", "#161E26"),
        ["TextControlBackgroundFocused"] = ("#FFFFFF", "#141B22"),
        ["TextControlBorderBrush"] = ("#B4C0CC", "#3E4C5A"),
        ["TextControlBorderBrushPointerOver"] = ("#8E9CAA", "#56677A"),
        ["TextControlBorderBrushFocused"] = ("#0369A1", "#5CC8F7"),
        ["TextControlForeground"] = ("#17212B", "#E4EBF2"),
        ["TextControlForegroundPointerOver"] = ("#17212B", "#E4EBF2"),
        ["TextControlForegroundFocused"] = ("#17212B", "#E4EBF2"),
        ["TextControlPlaceholderForeground"] = ("#6B7886", "#8696A6"),
        ["TextControlPlaceholderForegroundPointerOver"] = ("#6B7886", "#8696A6"),
        ["TextControlPlaceholderForegroundFocused"] = ("#6B7886", "#8696A6"),

        ["MenuFlyoutPresenterBackground"] = ("#FFFFFF", "#1F2832"),
        ["MenuFlyoutPresenterBorderBrush"] = ("#D3DBE3", "#34414F"),
        ["MenuFlyoutItemBackgroundPointerOver"] = ("#EEF3F7", "#2B3744"),
        ["MenuFlyoutItemBackgroundPressed"] = ("#E3E9EF", "#33404E"),
    };

    /// <summary>
    /// Installs the theme on <paramref name="app"/>: Fluent with the hub's palette, the colour
    /// tokens for both variants, and the style classes. Call from <c>Initialize</c>.
    /// </summary>
    public static void Apply(Application app)
    {
        var fluent = new FluentTheme();
        fluent.Palettes[ThemeVariant.Light] = new ColorPaletteResources
        {
            Accent = Color.Parse("#0369A1"),
            RegionColor = Color.Parse(s_tokens[Canvas].Light),
            BaseHigh = Color.Parse(s_tokens[Ink].Light),
            ErrorText = Color.Parse(s_tokens[Danger].Light),
        };
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources
        {
            Accent = Color.Parse("#38BDF8"),
            RegionColor = Color.Parse(s_tokens[Canvas].Dark),
            BaseHigh = Color.Parse(s_tokens[Ink].Dark),
            ErrorText = Color.Parse(s_tokens[Danger].Dark),
        };
        app.Styles.Add(fluent);

        var light = new ResourceDictionary();
        var dark = new ResourceDictionary();
        foreach (var map in new[] { s_tokens, s_fluent })
            foreach (var (key, (l, d)) in map)
            {
                light[key] = new SolidColorBrush(Color.Parse(l));
                dark[key] = new SolidColorBrush(Color.Parse(d));
            }
        // The checkbox tick sits on the accent fill; on the light-sky dark-theme accent a white
        // tick would all but vanish.
        dark["CheckBoxCheckGlyphForegroundChecked"] = new SolidColorBrush(Color.Parse("#082F49"));
        dark["CheckBoxCheckGlyphForegroundCheckedPointerOver"] = new SolidColorBrush(Color.Parse("#082F49"));
        dark["CheckBoxCheckGlyphForegroundCheckedPressed"] = new SolidColorBrush(Color.Parse("#082F49"));
        light["ControlCornerRadius"] = new CornerRadius(5);
        dark["ControlCornerRadius"] = new CornerRadius(5);

        app.Resources.ThemeDictionaries[ThemeVariant.Light] = light;
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = dark;

        app.Styles.Add(BuildStyles());
    }

    // ------------------------------------------------------------------ style classes

    private static Styles BuildStyles()
    {
        var styles = new Styles
        {
            // Windows: canvas background, ink text.
            Rule(x => x.OfType<Window>(),
                (TemplatedControl.BackgroundProperty, Res(Canvas)),
                (TemplatedControl.ForegroundProperty, Res(Ink)),
                (TemplatedControl.FontSizeProperty, Body)),

            // Type ramp. Sentence case everywhere; hierarchy comes from size and weight.
            Rule(x => x.OfType<TextBlock>().Class("heading"),
                (TextBlock.FontSizeProperty, Heading),
                (TextBlock.FontWeightProperty, FontWeight.SemiBold)),
            Rule(x => x.OfType<TextBlock>().Class("section"),
                (TextBlock.FontSizeProperty, Body),
                (TextBlock.FontWeightProperty, FontWeight.SemiBold)),
            Rule(x => x.OfType<TextBlock>().Class("title"),
                (TextBlock.FontSizeProperty, Title),
                (TextBlock.FontWeightProperty, FontWeight.SemiBold)),
            Rule(x => x.OfType<TextBlock>().Class("meta"),
                (TextBlock.FontSizeProperty, Small),
                (TextBlock.ForegroundProperty, Res(InkMuted))),
            Rule(x => x.OfType<TextBlock>().Class("caption"),
                (TextBlock.FontSizeProperty, Caption),
                (TextBlock.ForegroundProperty, Res(InkMuted))),
            Rule(x => x.OfType<TextBlock>().Class("mono"),
                (TextBlock.FontFamilyProperty, Mono),
                (TextBlock.FontSizeProperty, Small)),
            Rule(x => x.OfType<TextBlock>().Class("muted"),
                (TextBlock.ForegroundProperty, Res(InkMuted))),
            Rule(x => x.OfType<TextBlock>().Class("accent"),
                (TextBlock.ForegroundProperty, Res(Accent))),
            Rule(x => x.OfType<TextBlock>().Class("ok"),
                (TextBlock.ForegroundProperty, Res(Ok))),
            Rule(x => x.OfType<TextBlock>().Class("warn"),
                (TextBlock.ForegroundProperty, Res(Warn))),
            Rule(x => x.OfType<TextBlock>().Class("danger"),
                (TextBlock.ForegroundProperty, Res(Danger))),

            // Panels: a surface with a hairline. Their radius is larger than that of the
            // controls inside them, so they read as the outer layer.
            Rule(x => x.OfType<Border>().Class("panel"),
                (Border.BackgroundProperty, Res(Surface)),
                (Border.BorderBrushProperty, Res(Line)),
                (Border.BorderThicknessProperty, new Thickness(1)),
                (Border.CornerRadiusProperty, new CornerRadius(8))),
            Rule(x => x.OfType<Border>().Class("panel").Class("sunken"),
                (Border.BackgroundProperty, Res(Sunken))),

            // Chips: a word on a tint, for states a row is in. Always a word, never only a colour.
            Rule(x => x.OfType<Border>().Class("chip"),
                (Border.CornerRadiusProperty, new CornerRadius(9)),
                (Border.PaddingProperty, new Thickness(7, 1, 7, 2)),
                (Border.VerticalAlignmentProperty, VerticalAlignment.Center),
                (Border.BackgroundProperty, Res(Hover))),
            Rule(x => x.OfType<Border>().Class("chip").Child().OfType<TextBlock>(),
                (TextBlock.FontSizeProperty, Caption),
                (TextBlock.FontWeightProperty, FontWeight.SemiBold),
                (TextBlock.ForegroundProperty, Res(InkMuted))),

            // Compact buttons for per-row actions: same control, tighter box.
            Rule(x => x.OfType<Button>().Class("compact"),
                (Button.PaddingProperty, new Thickness(9, 3, 9, 4)),
                (Button.FontSizeProperty, Small),
                (Button.MinHeightProperty, 0d)),
            Rule(x => x.OfType<CheckBox>().Class("compact"),
                (CheckBox.FontSizeProperty, Small),
                (CheckBox.MinHeightProperty, 0d)),

            // Primary buttons carry the one action a dialog is for; a heavier weight keeps the
            // label crisp on the accent fill in both variants.
            Rule(x => x.OfType<Button>().Class("accent"),
                (Button.FontWeightProperty, FontWeight.SemiBold)),

            // A toggle for a cautionary state (read-only): when on, box and label turn amber,
            // the same colour as everywhere else read-only is shown. The tick is the signal.
            Rule(x => x.OfType<CheckBox>().Class("warn").Class(":checked").Template().OfType<Border>().Name("NormalRectangle"),
                (Border.BackgroundProperty, Res(Warn)),
                (Border.BorderBrushProperty, Res(Warn))),
            Rule(x => x.OfType<CheckBox>().Class("warn").Class(":checked").Template().OfType<Avalonia.Controls.Shapes.Path>().Name("CheckGlyph"),
                (Avalonia.Controls.Shapes.Shape.FillProperty, Res(OnWarn))),
            Rule(x => x.OfType<CheckBox>().Class("warn").Class(":checked").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                (ContentPresenter.ForegroundProperty, Res(Warn))),

            // Lists drawn as rows inside a panel: no list chrome of their own, and selection is
            // a quiet tint rather than an accent slab (selecting a row does nothing here).
            Rule(x => x.OfType<ListBox>().Class("rows"),
                (ListBox.BackgroundProperty, Brushes.Transparent),
                (ListBox.BorderThicknessProperty, new Thickness(0)),
                (ListBox.PaddingProperty, new Thickness(0))),
            Rule(x => x.OfType<ListBox>().Class("rows").Descendant().OfType<ListBoxItem>(),
                (ListBoxItem.PaddingProperty, new Thickness(0)),
                (ListBoxItem.MinHeightProperty, 0d),
                (ListBoxItem.BorderBrushProperty, Res(Line)),
                (ListBoxItem.BorderThicknessProperty, new Thickness(0, 0, 0, 1))),
            Rule(x => x.OfType<ListBox>().Class("rows").Descendant().OfType<ListBoxItem>().NthLastChild(0, 1),
                (ListBoxItem.BorderThicknessProperty, new Thickness(0))),
            Rule(x => x.OfType<ListBox>().Class("rows").Descendant().OfType<ListBoxItem>().Class(":pointerover")
                    .Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                (ContentPresenter.BackgroundProperty, Res(Hover))),
            Rule(x => x.OfType<ListBox>().Class("rows").Descendant().OfType<ListBoxItem>().Class(":selected")
                    .Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                (ContentPresenter.BackgroundProperty, Res(Hover))),
            Rule(x => x.OfType<ListBox>().Class("rows").Descendant().OfType<ListBoxItem>().Class(":selected")
                    .Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                (ContentPresenter.ForegroundProperty, Res(Ink))),

            // Selectable rows (the credential list, where selection drives "Revoke selected")
            // keep a visible selection: an accent tint. Declared after the quiet tint above, and
            // these are styles rather than the control theme, so it wins in every pointer state.
            Rule(x => x.OfType<ListBox>().Class("selectable").Descendant().OfType<ListBoxItem>().Class(":selected")
                    .Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                (ContentPresenter.BackgroundProperty, Res(AccentWash))),

            // Rows that are only a container for their own buttons are not focus stops.
            Rule(x => x.OfType<ListBox>().Class("actions").Descendant().OfType<ListBoxItem>(),
                (ListBoxItem.FocusableProperty, false)),

            // The audit log: dense, one line per call, no separators.
            Rule(x => x.OfType<ListBox>().Class("log").Descendant().OfType<ListBoxItem>(),
                (ListBoxItem.PaddingProperty, new Thickness(S3, 2, S3, 2)),
                (ListBoxItem.BorderThicknessProperty, new Thickness(0))),
        };

        foreach (var (tone, wash, ink) in new[]
        {
            ("accent", AccentWash, Accent),
            ("ok", OkWash, Ok),
            ("warn", WarnWash, Warn),
            ("danger", DangerWash, Danger),
            ("remote", RemoteWash, Remote),
        })
        {
            styles.Add(Rule(x => x.OfType<Border>().Class("chip").Class(tone), (Border.BackgroundProperty, Res(wash))));
            styles.Add(Rule(x => x.OfType<Border>().Class("chip").Class(tone).Child().OfType<TextBlock>(),
                (TextBlock.ForegroundProperty, Res(ink))));
        }

        // The one solid chip: the hub-wide active app is the single thing in the list every new
        // agent starts from. Declared after the tones so it wins over them.
        styles.Add(Rule(x => x.OfType<Border>().Class("chip").Class("solid"),
            (Border.BackgroundProperty, Res("AccentButtonBackground"))));
        styles.Add(Rule(x => x.OfType<Border>().Class("chip").Class("solid").Child().OfType<TextBlock>(),
            (TextBlock.ForegroundProperty, Res("AccentButtonForeground"))));
        return styles;
    }

    private static Style Rule(Func<Selector?, Selector> selector, params (AvaloniaProperty Property, object? Value)[] setters)
    {
        var style = new Style(selector);
        foreach (var (property, value) in setters)
            style.Setters.Add(new Setter(property, value));
        return style;
    }

    /// <summary>A theme-aware brush reference for a style setter.</summary>
    private static DynamicResourceExtension Res(string key) => new(key);

    // ------------------------------------------------------------------ small builders

    /// <summary>A text block with the given style classes.</summary>
    public static TextBlock Text(string? text, params string[] classes)
    {
        var block = new TextBlock { Text = text is null ? null : T(text) };
        foreach (var c in classes)
            block.Classes.Add(c);
        return block;
    }

    /// <summary>A chip: a short state word on a tint. <paramref name="tone"/> picks the colour.</summary>
    public static Border Chip(string text, string tone)
    {
        var chip = new Border { Child = new TextBlock { Text = text.Length == 0 ? text : T(text) } };
        chip.Classes.Add("chip");
        foreach (var t in tone.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            chip.Classes.Add(t);
        return chip;
    }

    /// <summary>Binds <paramref name="property"/> on <paramref name="target"/> to a theme token.</summary>
    public static T Brush<T>(this T target, AvaloniaProperty property, string key) where T : Control
    {
        target.Bind(property, target.GetResourceObservable(key));
        return target;
    }

    /// <summary>The logo, sized for a heading. Null when the asset cannot be loaded.</summary>
    public static Image? Logo(double size)
    {
        try
        {
            var uri = new Uri("avares://Keincheck.Hub/Assets/tray.png");
            if (!Avalonia.Platform.AssetLoader.Exists(uri))
                return null;
            using var stream = Avalonia.Platform.AssetLoader.Open(uri);
            return new Image
            {
                Source = new Bitmap(stream),
                Width = size,
                Height = size,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
        catch
        {
            return null; // decorative only
        }
    }
}
