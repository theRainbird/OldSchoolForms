using System;
using System.Linq;
using OldSchoolForms.Ui.Controls.Advanced;
using OldSchoolForms.Ui.Controls.Basic;
using OldSchoolForms.Ui.Core;
using OldSchoolForms.Ui.Rendering;
using OldSchoolForms.Ui.Theming;
using Xunit;

namespace OldSchoolForms.Ui.Tests;

/// <summary>
/// Regression tests for the thin control borders. Control outlines must use
/// <see cref="Theme.ControlBorderWidth"/> (1px by default) in both the normal
/// and the focused state instead of the previously hard-coded 2px focus
/// stroke, so controls render with fine, crisp borders.
/// </summary>
public class ControlBorderWidthTests
{
    /// <summary>
    /// The default theme must define a 1px control border width, and both
    /// built-in themes must not shrink or widen it.
    /// </summary>
    [Fact]
    public void DefaultTheme_ControlBorderWidth_IsOnePixel()
    {
        Assert.Equal(1f, ThemeManager.CurrentTheme.ControlBorderWidth);
        Assert.Equal(1f, new LightTheme().ControlBorderWidth);
        Assert.Equal(1f, new DarkTheme().ControlBorderWidth);
    }

    /// <summary>
    /// A focused TextBox must draw its focus border with the theme's control
    /// border width (1px) instead of the former 2px stroke.
    /// </summary>
    [Fact]
    public void TextBox_Focused_BorderUsesThemeControlBorderWidth()
    {
        var theme = ThemeManager.CurrentTheme;
        var textBox = new TextBox { Size = new Size(120, 24), Focused = true };

        var borders = RenderBorderRectangles(textBox);

        Assert.NotEmpty(borders);
        Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        Assert.Contains(borders, c => c.Color == theme.TextBoxFocusBorder);
    }

    /// <summary>
    /// An unfocused TextBox must draw its normal border with the theme's
    /// control border width.
    /// </summary>
    [Fact]
    public void TextBox_Unfocused_BorderUsesThemeControlBorderWidth()
    {
        var theme = ThemeManager.CurrentTheme;
        var textBox = new TextBox { Size = new Size(120, 24), Focused = false };

        var borders = RenderBorderRectangles(textBox);

        Assert.NotEmpty(borders);
        Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        Assert.Contains(borders, c => c.Color == theme.TextBoxBorder);
    }

    /// <summary>
    /// A focused ComboBox must draw its focus border with the theme's control
    /// border width.
    /// </summary>
    [Fact]
    public void ComboBox_Focused_BorderUsesThemeControlBorderWidth()
    {
        var theme = ThemeManager.CurrentTheme;
        var comboBox = new ComboBox { Size = new Size(120, 24), Focused = true };

        var borders = RenderBorderRectangles(comboBox);

        Assert.NotEmpty(borders);
        Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        Assert.Contains(borders, c => c.Color == theme.TextBoxFocusBorder);
    }

    /// <summary>
    /// A focused ListBox must draw its focus border with the theme's control
    /// border width.
    /// </summary>
    [Fact]
    public void ListBox_Focused_BorderUsesThemeControlBorderWidth()
    {
        var theme = ThemeManager.CurrentTheme;
        var listBox = new ListBox { Size = new Size(120, 80), Focused = true };

        var borders = RenderBorderRectangles(listBox);

        Assert.NotEmpty(borders);
        Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        Assert.Contains(borders, c => c.Color == theme.TextBoxFocusBorder);
    }

    /// <summary>
    /// A focused MemoBox must draw its focus border with the theme's control
    /// border width.
    /// </summary>
    [Fact]
    public void MemoBox_Focused_BorderUsesThemeControlBorderWidth()
    {
        var theme = ThemeManager.CurrentTheme;
        var memoBox = new MemoBox { Size = new Size(160, 80), Focused = true };

        var borders = RenderBorderRectangles(memoBox);

        Assert.NotEmpty(borders);
        Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        Assert.Contains(borders, c => c.Color == theme.TextBoxFocusBorder);
    }

    /// <summary>
    /// An unfocused Button must draw its border with the theme's control
    /// border width.
    /// </summary>
    [Fact]
    public void Button_Unfocused_BorderUsesThemeControlBorderWidth()
    {
        var theme = ThemeManager.CurrentTheme;
        var button = new Button { Size = new Size(100, 30), Focused = false };

        var borders = RenderBorderRectangles(button);

        Assert.NotEmpty(borders);
        Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        Assert.Contains(borders, c => c.Color == theme.ButtonBorder);
    }

    /// <summary>
    /// A theme that overrides <see cref="Theme.ControlBorderWidth"/> must have
    /// its width applied to control borders without touching any control code,
    /// proving the borders are driven by the central theme knob.
    /// </summary>
    [Fact]
    public void Theme_Override_ControlBorderWidth_AppliedToControlBorders()
    {
        var original = ThemeManager.CurrentTheme;
        try
        {
            ThemeManager.SetTheme(new WideBorderTheme());
            var theme = ThemeManager.CurrentTheme;
            var comboBox = new ComboBox { Size = new Size(120, 24), Focused = true };

            var borders = RenderBorderRectangles(comboBox);

            Assert.Equal(3f, theme.ControlBorderWidth);
            Assert.NotEmpty(borders);
            Assert.All(borders, c => Assert.Equal(theme.ControlBorderWidth, c.LineWidth));
        }
        finally
        {
            ThemeManager.SetTheme(original);
        }
    }

    /// <summary>
    /// The ComboBox dropdown button background must stop short of the
    /// control's right edge so the (now 1px) right border line stays visible
    /// behind the button instead of being painted over by the fill.
    /// </summary>
    [Fact]
    public void ComboBox_DropdownButtonFill_DoesNotCoverRightBorder()
    {
        var theme = ThemeManager.CurrentTheme;
        var comboBox = new ComboBox { Size = new Size(120, 24) };

        AssertButtonFillsInsideBorder(comboBox, theme);
    }

    /// <summary>
    /// The FontPicker dropdown button background must stop short of the
    /// control's right edge so the right border line stays visible behind
    /// the button.
    /// </summary>
    [Fact]
    public void FontPicker_DropdownButtonFill_DoesNotCoverRightBorder()
    {
        var theme = ThemeManager.CurrentTheme;
        var fontPicker = new FontPicker { Size = new Size(160, 24) };

        AssertButtonFillsInsideBorder(fontPicker, theme);
    }

    /// <summary>
    /// The DateTimePicker dropdown button background must stop short of the
    /// control's right edge so the right border line stays visible behind
    /// the button.
    /// </summary>
    [Fact]
    public void DateTimePicker_DropdownButtonFill_DoesNotCoverRightBorder()
    {
        var theme = ThemeManager.CurrentTheme;
        var dateTimePicker = new DateTimePicker { Size = new Size(160, 24) };

        AssertButtonFillsInsideBorder(dateTimePicker, theme);
    }

    /// <summary>
    /// The DateTimePicker up/down button background must stop short of the
    /// control's right edge so the border lines stay visible around the
    /// button area.
    /// </summary>
    [Fact]
    public void DateTimePicker_UpDownButtonFill_DoesNotCoverRightBorder()
    {
        var theme = ThemeManager.CurrentTheme;
        var dateTimePicker = new DateTimePicker { Size = new Size(160, 24), ShowUpDown = true };

        AssertButtonFillsInsideBorder(dateTimePicker, theme);
    }

    /// <summary>
    /// Renders the control and asserts that every button-style background
    /// fill (opaque, offset from the control origin) stops at least one
    /// control-border-width short of the right edge.
    /// </summary>
    /// <param name="control">The control to render.</param>
    /// <param name="theme">The active theme whose border width applies.</param>
    private static void AssertButtonFillsInsideBorder(Control control, Theme theme)
    {
        using var g = new Graphics();
        g.Zoom = 1f;
        control.Render(g);

        var fills = g.GetCommands()
            .Where(c => c.Type == DrawCommandType.FillRectangle
                && c.Color == theme.ControlBackground
                && c.X > 0)
            .ToArray();

        Assert.NotEmpty(fills);
        foreach (var fill in fills)
        {
            Assert.True(fill.X + fill.Width <= control.Width - theme.ControlBorderWidth + 0.001f,
                $"Button fill (x={fill.X}, width={fill.Width}) covers the right border column of a {control.Width}px wide control.");
        }
    }

    /// <summary>
    /// Renders the control once at zoom 1 and collects every rectangle outline
    /// command it emitted.
    /// </summary>
    /// <param name="control">The control to render.</param>
    /// <returns>All <see cref="DrawCommandType.DrawRectangle"/> commands of the render pass.</returns>
    private static DrawCommand[] RenderBorderRectangles(Control control)
    {
        using var g = new Graphics();
        g.Zoom = 1f;
        control.Render(g);
        return g.GetCommands()
            .Where(c => c.Type == DrawCommandType.DrawRectangle)
            .ToArray();
    }

    /// <summary>
    /// Test theme that widens every control border to verify the central
    /// <see cref="Theme.ControlBorderWidth"/> knob.
    /// </summary>
    private sealed class WideBorderTheme : LightTheme
    {
        /// <inheritdoc />
        public override float ControlBorderWidth => 3f;
    }
}