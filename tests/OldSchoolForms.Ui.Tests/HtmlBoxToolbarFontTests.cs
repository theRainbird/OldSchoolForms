using OldSchoolForms.Ui.Controls.Advanced;
using OldSchoolForms.Ui.Core;
using Xunit;

namespace OldSchoolForms.Ui.Tests;

/// <summary>
/// Tests for the <see cref="HtmlBox"/> toolbar font dropdown list. The dropdown
/// must only offer fonts that are actually installed on the system, so that every
/// selection the user picks renders with a visibly different typeface.
/// </summary>
public class HtmlBoxToolbarFontTests
{
    /// <summary>
    /// The toolbar font list is non-empty and — whenever system font enumeration
    /// works — contains only font families that are installed on this machine.
    /// Regression test for the dropdown previously offering a hard-coded list
    /// (e.g. "Courier New") that silently fell back to the default typeface when
    /// the family was not installed.
    /// </summary>
    [Fact]
    public void ToolbarFontNames_OnlyInstalledFonts()
    {
        var installed = FontManager.GetFontFamilies();
        var offered = HtmlBox.ToolbarFontNames;

        Assert.NotEmpty(offered);

        if (installed.Length > 0)
        {
            // Enumeration worked: every offered family must be installed.
            Assert.All(offered, name => Assert.Contains(name, installed));
        }
        else
        {
            // Enumeration unavailable (headless without fontconfig): the
            // documented fallback list is used instead.
            Assert.Equal(
                new[] { "Arial", "Times New Roman", "Courier New", "Verdana", "Helvetica" },
                offered);
        }
    }

    /// <summary>
    /// When system fonts are enumerated, the offered list is sorted
    /// alphabetically (case-insensitive), matching <see cref="FontManager"/>.
    /// </summary>
    [Fact]
    public void ToolbarFontNames_IsSorted_WhenEnumerated()
    {
        var installed = FontManager.GetFontFamilies();
        if (installed.Length == 0)
            return; // fallback list is not sorted by design

        var offered = HtmlBox.ToolbarFontNames;
        var sorted = offered.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.Equal(sorted, offered);
    }
}
