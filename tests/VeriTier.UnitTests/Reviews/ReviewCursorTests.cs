using VeriTier.Application.Reviews;

namespace VeriTier.UnitTests.Reviews;

public sealed class ReviewCursorTests
{
    [Fact]
    public void Parse_WhatItWrote_IsTheSame()
    {
        var cursor = new ReviewCursor(new DateOnly(2029, 1, 2), new Guid("01990000-0000-7000-8000-000000000001"));

        Assert.Equal("2029-01-02_01990000-0000-7000-8000-000000000001", cursor.ToString());
        Assert.Equal(cursor, ReviewCursor.Parse(cursor.ToString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2029-01-02")]
    [InlineData("2029-01-02_")]
    [InlineData("01990000-0000-7000-8000-000000000001")]
    [InlineData("2029-02-30_01990000-0000-7000-8000-000000000001")]
    [InlineData("2029-1-2_01990000-0000-7000-8000-000000000001")]
    [InlineData("2029-01-02 01990000-0000-7000-8000-000000000001")]
    [InlineData(" 2029-01-02_01990000-0000-7000-8000-000000000001")]
    [InlineData("2029-01-02_01990000-0000-7000-8000-000000000001 ")]
    [InlineData("2029-01-02_{01990000-0000-7000-8000-000000000001}")]
    public void Parse_AnythingElse_IsNull(string text) => Assert.Null(ReviewCursor.Parse(text));
}
