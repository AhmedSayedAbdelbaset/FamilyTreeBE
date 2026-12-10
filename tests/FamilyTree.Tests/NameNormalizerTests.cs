using FamilyTree.Domain;

namespace FamilyTree.Tests;

public class NameNormalizerTests
{
    [Theory]
    [InlineData("عبد الباسط", "عبدالباسط")]
    [InlineData("أحمد", "احمد")]
    [InlineData("إبراهيم", "ابراهيم")]
    [InlineData("فاطمة", "فاطمه")]
    [InlineData("مصطفى", "مصطفي")]
    [InlineData("مُحَمَّد", "محمد")]
    [InlineData("محـــمود", "محمود")]
    [InlineData("  سيد  ", "سيد")]
    public void Spelling_variants_normalize_to_the_same_key(string a, string b) =>
        Assert.Equal(NameNormalizer.Normalize(b), NameNormalizer.Normalize(a));

    [Fact]
    public void Clean_collapses_inner_spaces() =>
        Assert.Equal("عبد الباسط", NameNormalizer.Clean("  عبد    الباسط "));
}
