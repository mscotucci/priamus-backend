using PdfSharp.Fonts;
using Priamus.Trips.Operations.Infrastructure.Pdf;
using Shouldly;
using Xunit;

namespace Priamus.Trips.Operations.UnitTests.Infrastructure.Pdf;

public sealed class ManropeFontResolverTests
{
    private readonly ManropeFontResolver _resolver = new();

    [Theory]
    [InlineData(false, "Manrope-Regular", 96200)]
    [InlineData(true, "Manrope-Bold", 96188)]
    public void ServesBothFacesFromTheEmbeddedResources(bool bold, string face, int size)
    {
        var info = _resolver.ResolveTypeface("Manrope", bold, false);

        info.ShouldNotBeNull();
        info.FaceName.ShouldBe(face);
        var font = _resolver.GetFont(info.FaceName);
        font.ShouldNotBeNull();
        font.Length.ShouldBe(size);
        // A TrueType file starts with the version 0x00010000.
        font.Take(4).ShouldBe(new byte[] { 0, 1, 0, 0 });
    }

    [Theory]
    [InlineData("Arial", false)]
    [InlineData("Segoe UI", true)]
    public void NeverLooksForAnotherFamily(string family, bool bold)
    {
        var info = _resolver.ResolveTypeface(family, bold, true);

        info.ShouldNotBeNull();
        info.FaceName.ShouldBe(bold ? "Manrope-Bold" : "Manrope-Regular");
    }

    [Fact]
    public void Register_MakesItTheResolverOfPdfSharp_AndCanBeCalledAgain()
    {
        ManropeFontResolver.Register();
        ManropeFontResolver.Register();

        GlobalFontSettings.FontResolver.ShouldBeOfType<ManropeFontResolver>();
    }
}
