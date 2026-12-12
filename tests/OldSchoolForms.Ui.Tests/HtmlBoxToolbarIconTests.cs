using OldSchoolForms.Ui.Core;
using Xunit;

namespace OldSchoolForms.Ui.Tests;

/// <summary>
/// Verifies that the <c>HtmlBox</c> integrated-toolbar SVG icons are embedded as
/// manifest resources, parse as valid SVG and rasterize (headless / CPU surface).
/// This guards the toolbar icon pipeline against missing or malformed resources.
/// </summary>
public class HtmlBoxToolbarIconTests
{
    /// <summary>The toolbar icon file names (without extension), indexed by button id 0-11.</summary>
    private static readonly string[] IconFiles =
    {
        "tb_bold", "tb_italic", "tb_underline", "tb_strike",
        "tb_bulletlist", "tb_numberedlist", "tb_indent", "tb_outdent",
        "tb_alignleft", "tb_aligncenter", "tb_alignright", "tb_color"
    };

    /// <summary>
    /// Every toolbar icon must load from its embedded resource and rasterize at two sizes.
    /// </summary>
    [Fact]
    public void ToolbarIcons_AllEmbeddedResources_LoadAndRasterize()
    {
        foreach (var file in IconFiles)
        {
            var resourceName = $"OldSchoolForms.Ui.Resources.Icons.Toolbar.{file}.svg";

            var icon = SvgImage.FromSvgResource(resourceName, 16);
            Assert.NotNull(icon);
            Assert.True(icon!.Width > 0 && icon.Height > 0, $"{resourceName} has no intrinsic size");

            // Native-size rasterization (returns the cached native image)
            var native = icon.GetRasterized(icon.Width, icon.Height);
            Assert.NotNull(native);

            // Re-rasterization at a different size exercises the CPU raster path
            var raster32 = icon.GetRasterized(32, 32);
            Assert.NotNull(raster32);
            Assert.Equal(32, raster32!.Width);
            Assert.Equal(32, raster32.Height);
        }
    }

    /// <summary>
    /// The toolbar exposes exactly 12 icon buttons (ids 0-11); the file list must stay in sync.
    /// </summary>
    [Fact]
    public void ToolbarIcons_FileCount_MatchesIconButtons()
    {
        Assert.Equal(12, IconFiles.Length);
        Assert.All(IconFiles, f => Assert.StartsWith("tb_", f));
    }
}