using System.Reflection;
using VeriTier.Domain;
using VeriTier.Domain.Audit;

namespace VeriTier.UnitTests;

public sealed class AuditEntryTests
{
    // Computed outside .NET. If either changes, entries that are already stored stop verifying: add a format version.
    private const string GoldenHash = "7db95506e200465da9896dcdeef374c6ecafbf02490e5d773dd8785ae3a6560c";

    private static readonly string _goldenText = string.Join('\n',
        "veritier-audit-v1",
        "1:1",
        "27:2026-12-22T10:20:30.123456Z",
        "36:00000000-0000-4000-8000-0000000000aa",
        "13:Analyst,Admin",
        "19:CustomerFileCreated",
        "12:CustomerFile",
        "36:00000000-0000-4000-8000-0000000000f1",
        "-",
        "5:Draft",
        $"64:{new string('0', 64)}",
        string.Empty);

    // 123.4567 ms, two hours ahead of UTC and with the roles out of order.
    private static readonly AuditFact _fact = new(
        new DateTimeOffset(2026, 12, 22, 12, 20, 30, TimeSpan.FromHours(2)).AddTicks(1_234_567),
        new Actor(new Guid("00000000-0000-4000-8000-0000000000aa"), [Role.Admin, Role.Analyst]),
        AuditAction.CustomerFileCreated,
        "CustomerFile",
        new Guid("00000000-0000-4000-8000-0000000000f1"),
        null,
        "Draft");

    [Fact]
    public void Append_FirstEntry_MatchesTheGoldenVector()
    {
        var entry = AuditEntry.Append(null, _fact);

        Assert.Equal(_goldenText, entry.ToCanonicalForm());
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(entry.Hash));
        Assert.Equal(entry.Hash, entry.ComputeHash());
    }

    [Fact]
    public void Append_NextEntry_FollowsTheLast()
    {
        var first = AuditEntry.Append(null, _fact);
        var second = AuditEntry.Append(new AuditLink(first.Sequence, first.Hash), _fact);

        Assert.Equal(2, second.Sequence);
        Assert.Equal(first.Hash, second.PreviousHash);
        Assert.NotEqual(first.Hash, second.Hash);
    }

    [Theory]
    [InlineData(nameof(AuditEntry.Sequence))]
    [InlineData(nameof(AuditEntry.Time))]
    [InlineData(nameof(AuditEntry.ActorId))]
    [InlineData(nameof(AuditEntry.ActorRoles))]
    [InlineData(nameof(AuditEntry.Action))]
    [InlineData(nameof(AuditEntry.EntityType))]
    [InlineData(nameof(AuditEntry.EntityId))]
    [InlineData(nameof(AuditEntry.StateBefore))]
    [InlineData(nameof(AuditEntry.StateAfter))]
    [InlineData(nameof(AuditEntry.PreviousHash))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string field)
    {
        var entry = AuditEntry.Append(null, _fact);
        object changed = field switch
        {
            nameof(AuditEntry.Sequence) => 2L,
            nameof(AuditEntry.Time) => entry.Time.AddMicroseconds(1),
            nameof(AuditEntry.ActorId) or nameof(AuditEntry.EntityId) => new Guid("00000000-0000-4000-8000-0000000000ff"),
            nameof(AuditEntry.Action) => AuditAction.CustomerFileEdited,
            nameof(AuditEntry.PreviousHash) => entry.Hash,
            _ => "Other",
        };

        typeof(AuditEntry).GetProperty(field)!.SetValue(entry, changed);

        Assert.NotEqual(entry.Hash, entry.ComputeHash());
    }

    [Fact]
    public void AuditEntry_Fields_AreAllCoveredAbove()
    {
        var covered = typeof(AuditEntryTests).GetMethod(nameof(ComputeHash_AnyFieldChanged_IsAnother))!
            .GetCustomAttributes<InlineDataAttribute>().Select(data => (string)data.Data[0]!);

        Assert.Equal(
            typeof(AuditEntry).GetProperties().Select(property => property.Name)
                .Except([nameof(AuditEntry.Hash)]).Order(StringComparer.Ordinal),
            covered.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CanonicalForm_ValuesThatLookAlike_GiveDifferentTexts()
    {
        string[] texts =
        [
            CanonicalForm.Write("f", null, "a"),
            CanonicalForm.Write("f", "-", "a"),
            CanonicalForm.Write("f", string.Empty, "a"),
            CanonicalForm.Write("f", "a", null),
            CanonicalForm.Write("f", "1:a\n-"),
            CanonicalForm.Write("f", "a"),
        ];

        Assert.Equal(texts.Length, texts.Distinct().Count());
    }

    [Fact]
    public void CanonicalForm_Length_CountsUtf8Bytes() => Assert.Equal("f\n2:\u00e9\n", CanonicalForm.Write("f", "\u00e9"));
}
