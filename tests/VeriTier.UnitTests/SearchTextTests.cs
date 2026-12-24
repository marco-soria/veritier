using VeriTier.Application;
using VeriTier.Domain;

namespace VeriTier.UnitTests;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("zo", "zo")]
    [InlineData("  Zorvan  ", "Zorvan")]
    [InlineData("z o", "z o")]
    [InlineData("O'", null, FieldCodes.TooShort)]
    [InlineData("z", null, FieldCodes.TooShort)]
    [InlineData(" z ", null, FieldCodes.TooShort)]
    [InlineData("", null, FieldCodes.TooShort)]
    [InlineData("   ", null, FieldCodes.TooShort)]
    [InlineData("%_", null, FieldCodes.Invalid)]
    [InlineData("--", null, FieldCodes.Invalid)]
    [InlineData("zor\0van", null, FieldCodes.Invalid)]
    [InlineData("zor\nvan", null, FieldCodes.Invalid)]
    public void Parse_EachText_IsTrimmedOrGetsItsCode(string text, string? value, string? code = null)
    {
        var parsed = SearchText.Parse(text);

        if (code is null)
        {
            Assert.Equal(value, parsed.Value.Value);
        }
        else
        {
            Assert.Equal([new FieldError("text", code)], Assert.IsType<InvalidFields>(parsed.Failure).Errors);
        }
    }

    [Fact]
    public void Parse_HalfASurrogatePair_IsInvalid() => Assert.Equal(
        [new FieldError("text", FieldCodes.Invalid)],
        Assert.IsType<InvalidFields>(SearchText.Parse("zor" + '\ud800' + "van").Failure).Errors);

    [Theory]
    [InlineData(99, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Parse_AroundTheLongest_CountsCodePoints(int length, bool isValid)
    {
        // Two UTF-16 units each.
        var parsed = SearchText.Parse(string.Concat(Enumerable.Repeat("\U00010400", length)));

        Assert.Equal(isValid ? null : FieldCodes.TooLong, (parsed.Failure as InvalidFields)?.Errors.Single().Code);
    }

    [Fact]
    public void ToString_NeverHasTheText() =>
        Assert.DoesNotContain("zorvan", SearchText.Parse("Zorvan").Value.ToString(), StringComparison.OrdinalIgnoreCase);
}
