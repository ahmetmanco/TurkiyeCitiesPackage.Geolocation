using TurkiyeCitiesPackage.Geolocation.Text;

namespace TurkiyeCitiesPackage.Geolocation.Tests.Text;

public class TurkishTextNormalizerTests
{
    [Theory]
    [InlineData("İstanbul", "istanbul")]
    [InlineData("ISPARTA", "isparta")]
    [InlineData("Iğdır", "igdir")]
    [InlineData("Şırnak", "sirnak")]
    [InlineData("Bakırköy", "bakirkoy")]
    [InlineData("Kâğıthane", "kagithane")]
    [InlineData("  Çankaya ", "cankaya")]
    [InlineData("Ankara   Merkez", "ankara merkez")]
    [InlineData("Kahramanmaraş", "kahramanmaras")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Normalize_ReturnsExpected(string? input, string expected)
        => Assert.Equal(expected, TurkishTextNormalizer.Normalize(input));

    [Theory]
    [InlineData("Devlet Mahallesi", "devlet")]
    [InlineData("DEVLET MAH.", "devlet")]
    [InlineData("Devlet", "devlet")]
    [InlineData("Çiftlikköy Köyü", "ciftlikkoy")]
    public void NormalizeNeighborhood_StripsSuffix(string input, string expected)
        => Assert.Equal(expected, TurkishTextNormalizer.NormalizeNeighborhood(input));

    [Theory]
    [InlineData("Çankaya", "CANKAYA")]
    [InlineData("İzmir", "izmir")]
    [InlineData("Iğdır", "IĞDIR")]
    public void AreEquivalent_TrueForSameName(string a, string b)
        => Assert.True(TurkishTextNormalizer.AreEquivalent(a, b));

    [Fact]
    public void AreEquivalent_FalseForEmpty()
        => Assert.False(TurkishTextNormalizer.AreEquivalent("", ""));

    [Fact]
    public void Normalize_DecomposedUnicodeNfd_MatchesComposed()
    {
        // 'Şişli' NFD (ayrık aksanlı) biçiminde gelse bile NFC ile aynı sonucu vermeli.
        var decomposed = "Şişli".Normalize(System.Text.NormalizationForm.FormD);
        Assert.Equal("sisli", TurkishTextNormalizer.Normalize(decomposed));
    }
}
