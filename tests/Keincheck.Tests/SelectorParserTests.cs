using System;
using Keincheck.Core;
using Xunit;

namespace Keincheck.Tests;

/// <summary>
/// Parser tests for the two figure-anchor additions to the selector grammar: the
/// <c>[AutomationName=value]</c> attribute predicate and the <c>:has-text(text)</c>
/// pseudo-class. They pin the tokenizer (a parenthesized argument keeps its spaces, its
/// <c>&gt;</c> and its nested parentheses in one token), the argument forms (quoted and
/// bare), chaining, and the malformed cases, without a UI tree. Matching against a live
/// tree is <see cref="FigureSelectorUiTests"/>.
/// </summary>
public sealed class SelectorParserTests
{
    // ---- tokenizer -----------------------------------------------------------

    [Theory]
    [InlineData("Border.OverlayCard:has-text(Optris.Sdk) TextBlock", new[] { "Border.OverlayCard:has-text(Optris.Sdk)", "TextBlock" })]
    [InlineData(":has-text(Report a Problem)", new[] { ":has-text(Report a Problem)" })]
    [InlineData("Button:has-text(Iron(III) oxide)", new[] { "Button:has-text(Iron(III) oxide)" })]
    [InlineData("Border:has-text(a > b) > TextBlock", new[] { "Border:has-text(a > b)", ">", "TextBlock" })]
    [InlineData("Border:has-text(SDK)>TextBlock", new[] { "Border:has-text(SDK)", ">", "TextBlock" })]
    [InlineData(":has-text('x ) y') Button", new[] { ":has-text('x ) y')", "Button" })]
    [InlineData(":has-text(\"it's (here\")", new[] { ":has-text(\"it's (here\")" })]
    [InlineData(":has-text( 'quoted after blanks' )", new[] { ":has-text( 'quoted after blanks' )" })]
    [InlineData(":has-text(Don't save) Button", new[] { ":has-text(Don't save)", "Button" })]
    [InlineData(":has-text(a):has-text(b c) TextBlock", new[] { ":has-text(a):has-text(b c)", "TextBlock" })]
    [InlineData("Button[AutomationName=Camera Settings] > TextBlock", new[] { "Button[AutomationName=Camera Settings]", ">", "TextBlock" })]
    [InlineData("Button[AutomationName='Camera Settings']", new[] { "Button[AutomationName='Camera Settings']" })]
    [InlineData("[Name=a(b] Button", new[] { "[Name=a(b]", "Button" })]
    public void Tokenize_Keeps_A_Parenthesized_Argument_In_Its_Token(string selector, string[] expected)
    {
        Assert.Equal(expected, SelectorChain.Tokenize(selector));
    }

    [Theory]
    [InlineData(":has-text(abc")]
    [InlineData(":has-text(a(b)")]
    [InlineData(":has-text('abc)")]
    [InlineData("Button)")]
    [InlineData(":has-text(a))")]
    public void Tokenize_Rejects_Unbalanced_Parentheses(string selector)
    {
        Assert.Throws<FormatException>(() => SelectorChain.Tokenize(selector));
    }

    // ---- :has-text arguments -------------------------------------------------

    [Theory]
    [InlineData(":has-text(Report a Problem)", "Report a Problem")]
    [InlineData("Button:has-text(Iron(III) oxide)", "Iron(III) oxide")]
    [InlineData("Button:has-text('Iron(III) oxide')", "Iron(III) oxide")]
    [InlineData(":has-text('x ) y')", "x ) y")]
    [InlineData(":has-text(\"a 'b' c\")", "a 'b' c")]
    [InlineData(":has-text('say \"hi\"')", "say \"hi\"")]
    [InlineData(":has-text(Don't save)", "Don't save")]
    [InlineData(":has-text(a > b)", "a > b")]
    [InlineData(":has-text(Optris.Sdk)", "Optris.Sdk")]
    [InlineData(":has-text([x] #y)", "[x] #y")]
    [InlineData(":has-text(  padded  )", "padded")]
    [InlineData(":has-text('  padded  ')", "  padded  ")]
    [InlineData(":has-text( 'quoted after blanks' )", "quoted after blanks")]
    [InlineData("Border.OverlayCard:has-text(Optris.Sdk)", "Optris.Sdk")]
    [InlineData("Button[AutomationName=X]:has-text(Y)", "Y")]
    [InlineData("#Save:has-text(Save)", "Save")]
    public void HasText_Argument_Is_Read_Bare_Or_Quoted(string token, string expected)
    {
        Assert.Equal(new[] { expected }, SimpleSelector.Parse(token).HasTextArguments);
    }

    [Fact]
    public void HasText_Chains_And_Keeps_Every_Argument_In_Order()
    {
        var parsed = SimpleSelector.Parse("Border.card[Name=x]:has-text(Optris.Sdk):has-text('12.0'):has-text(Iron(III) oxide)");

        Assert.Equal(new[] { "Optris.Sdk", "12.0", "Iron(III) oxide" }, parsed.HasTextArguments);
    }

    [Fact]
    public void A_Colon_Inside_An_Attribute_Value_Is_Not_A_Pseudo_Class()
    {
        Assert.Empty(SimpleSelector.Parse("[Name=a:b]").HasTextArguments);
        Assert.Empty(SimpleSelector.Parse("[Text='12:30']").HasTextArguments);
        Assert.Empty(SimpleSelector.Parse("Button[AutomationName=Camera Settings]").HasTextArguments);
    }

    [Theory]
    [InlineData("Border:has-text(SDK) TextBlock")]
    [InlineData("Border:has-text(a > b) > TextBlock")]
    [InlineData(":has-text(Report a Problem)")]
    [InlineData("#dialog Button[AutomationName='Camera Settings']:has-text(x)")]
    public void Well_Formed_Selectors_Parse(string selector)
    {
        _ = SelectorChain.Parse(selector);
    }

    // ---- malformed input -----------------------------------------------------

    [Theory]
    [InlineData(":has-text()")]                  // empty argument
    [InlineData(":has-text(   )")]               // blank argument
    [InlineData(":has-text('')")]                // empty quoted argument
    [InlineData(":has-text")]                    // no argument
    [InlineData(":has-text (x)")]                // the argument must follow directly
    [InlineData(":contains(x)")]                 // unknown pseudo-class
    [InlineData("Button:hover")]                 // unknown pseudo-class
    [InlineData("Button:")]                      // no pseudo-class name
    [InlineData(":has-text(abc")]                // unbalanced
    [InlineData(":has-text(a(b)")]               // unbalanced
    [InlineData(":has-text('abc)")]              // unterminated quote
    [InlineData(":has-text('a' b)")]             // text after the quoted argument
    [InlineData(":has-text(a)b")]                // text after the pseudo-class
    [InlineData("Button:has-text(a)[Name=x]")]   // pseudo-classes come last
    [InlineData("Button)")]                      // stray ')'
    [InlineData("#:has-text(x)")]                // '#' without a name
    public void Malformed_Selectors_Throw_FormatException(string selector)
    {
        Assert.Throws<FormatException>(() => SelectorChain.Parse(selector));
    }
}
