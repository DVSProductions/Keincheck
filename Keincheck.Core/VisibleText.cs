namespace Keincheck.Core;

/// <summary>
/// The one text walk behind both the <c>get_text</c> tool and the <c>:has-text(...)</c>
/// selector pseudo-class, so what a selector matches on is exactly what <c>get_text</c>
/// reports for the same control and the two cannot drift apart.
/// </summary>
/// <remarks>
/// The walk visits the control and its merged logical + visual subtree in document order
/// and collects the non-empty <c>Text</c> of each control, or its string <c>Content</c> when
/// it has no text. Driven entirely through <see cref="IUiAdapter"/>. UI-thread only.
/// </remarks>
internal static class VisibleText
{
    /// <summary>
    /// The text fragments under (and including) <paramref name="control"/>, in document
    /// order. With <paramref name="visibleOnly"/>, a control that is not effectively
    /// visible contributes nothing, and neither does its subtree.
    /// </summary>
    public static List<string> CollectFragments(IUiAdapter ui, object control, bool visibleOnly)
    {
        var parts = new List<string>();
        Collect(ui, control, visibleOnly, parts, new HashSet<object>(ReferenceEqualityComparer.Instance));
        return parts;
    }

    /// <summary>The fragments joined with single spaces: the <c>text</c> that <c>get_text</c> returns.</summary>
    public static string Join(IReadOnlyList<string> fragments) => string.Join(" ", fragments);

    /// <summary>
    /// The flattened text of <paramref name="control"/>'s subtree: <see cref="CollectFragments"/>
    /// joined with single spaces.
    /// </summary>
    public static string Flatten(IUiAdapter ui, object control, bool visibleOnly) =>
        Join(CollectFragments(ui, control, visibleOnly));

    private static void Collect(IUiAdapter ui, object control, bool visibleOnly, List<string> sink, HashSet<object> visited)
    {
        // Global visited guard: the merged logical+visual graph can contain cycles
        // (popup/overlay/adorner cross-links between the two trees), so without this a
        // real app's UI sends this recursion into a StackOverflow that hard-kills the
        // process. It also de-duplicates diamond paths so text is collected once.
        if (!visited.Add(control))
            return;

        if (visibleOnly && !ui.IsEffectivelyVisible(control))
            return;

        // Text-carrying controls expose either a CLR "Text" property (TextBlock,
        // TextBox, …) or a string "Content" (ContentControl). The serializer renders
        // both as a plain string, so a non-empty string read of either is real text.
        if (ui.TryReadProperty(control, "Text", out var tv) && tv is string t && t.Length > 0)
            sink.Add(t);
        else if (ui.TryReadProperty(control, "Content", out var cv) && cv is string cs && cs.Length > 0)
            sink.Add(cs);

        // Merge logical + visual children (template parts carry text too) so e.g. a
        // Button's templated TextBlock is reached; the shared visited set dedups them.
        // Control-only (matches v1), so non-control intermediates and their subtrees are
        // not traversed for text.
        foreach (var c in ui.GetLogicalChildren(control).Where(ui.IsControl))
            Collect(ui, c, visibleOnly, sink, visited);
        foreach (var c in ui.GetVisualChildren(control).Where(ui.IsControl))
            Collect(ui, c, visibleOnly, sink, visited);
    }
}
