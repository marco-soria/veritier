using System.Reflection;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Retention;
using VeriTier.UnitTests.Decisions;

namespace VeriTier.UnitTests.Retention;

public sealed class ErasureTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "deaa071cec23ee6bad39eab6cf67a5e5c6de8143315974c6109f4f3f9629ca46";

    private const string GoldenText = """
        veritier-erasure-evidence-v1
        36:00000000-0000-4000-8000-0000000000f1
        16:ClosedPeriodOver
        10:2026-12-23
        1:1
        36:00000000-0000-4000-8000-0000000000ad
        27:2026-12-30T10:00:00.000000Z
        1:2
        1:1
        1:0
        1:3
        1:2
        36:00000000-0000-4000-8000-0000000000c1
        36:00000000-0000-4000-8000-0000000000c2

        """;

    private static readonly Actor _admin = DecisionScene.User(0xad, Role.Admin);
    private static readonly DateTimeOffset _changed = new(2027, 3, 1, 23, 59, 59, TimeSpan.Zero);

    public static TheoryData<string> Fields => [.. typeof(FileErasure).GetProperties().Select(property => property.Name)];

    /// <summary>A change needs a new version of the policy, and ADR-0022 lists them.</summary>
    [Fact]
    public void Policy_Version1_HasTheseDemoValues()
    {
        Assert.Equal(1, RetentionPolicy.Version);
        Assert.Equal(
            "RejectedPeriodOver Rejected 7,ClosedPeriodOver Closed 7,DraftPeriodOver Draft 30",
            string.Join(',', RetentionPolicy.Periods.Select(period => $"{period.Basis} {period.Status} {period.Days}")));
    }

    /// <summary>The day before, the day and the day after, in UTC whatever the offset of the clock. The last change was one second before midnight.</summary>
    [Theory]
    [InlineData(CustomerFileStatus.Rejected, "2027-03-07T23:59:59Z", null)]
    [InlineData(CustomerFileStatus.Rejected, "2027-03-08T04:59:59+05:00", null)]
    [InlineData(CustomerFileStatus.Rejected, "2027-03-08T00:00:00Z", ErasureBasis.RejectedPeriodOver)]
    [InlineData(CustomerFileStatus.Rejected, "2027-03-07T19:00:00-05:00", ErasureBasis.RejectedPeriodOver)]
    [InlineData(CustomerFileStatus.Rejected, "2027-03-09T00:00:00Z", ErasureBasis.RejectedPeriodOver)]
    [InlineData(CustomerFileStatus.Closed, "2027-03-07T23:59:59Z", null)]
    [InlineData(CustomerFileStatus.Closed, "2027-03-08T00:00:00Z", ErasureBasis.ClosedPeriodOver)]
    [InlineData(CustomerFileStatus.Draft, "2027-03-30T23:59:59Z", null)]
    [InlineData(CustomerFileStatus.Draft, "2027-03-31T00:00:00Z", ErasureBasis.DraftPeriodOver)]
    [InlineData(CustomerFileStatus.Draft, "2027-04-01T00:00:00Z", ErasureBasis.DraftPeriodOver)]
    public void Evaluate_AroundTheDay_IsDueFromItsFirstMoment(CustomerFileStatus status, string now, ErasureBasis? expected)
    {
        var time = DateTimeOffset.Parse(now, null);

        var result = ErasureRule.Evaluate(status, _changed, onRequest: false, _admin, time);

        Assert.Equal(expected, result.Failure is null ? result.Value : null);
        Assert.True(expected is not null || result.Failure is NotErasable);
        Assert.Equal(expected is not null, ErasureRule.DueOn(status, _changed) <= ErasureRule.DayOf(time));
    }

    [Fact]
    public void Evaluate_EachStateRoleAndRequest_AllowsOnlyAnAdminAndOnlyADraftOnRequest()
    {
        foreach (var status in Enum.GetValues<CustomerFileStatus>())
        {
            foreach (var roles in new Role[][] { [], [Role.Analyst], [Role.Reviewer], [Role.Analyst, Role.Reviewer] })
            {
                Assert.IsType<NotAdmin>(Evaluate(status, onRequest: false, DecisionScene.User(1, roles)).Failure);
                Assert.IsType<NotAdmin>(Evaluate(status, onRequest: true, DecisionScene.User(1, roles)).Failure);
            }

            // Years later, and with another role beside it.
            var admin = DecisionScene.User(1, Role.Admin, Role.Analyst);
            var hasPeriod = status is CustomerFileStatus.Draft or CustomerFileStatus.Rejected or CustomerFileStatus.Closed;
            Assert.Equal(hasPeriod, Evaluate(status, onRequest: false, admin).Failure is null);
            Assert.Equal(hasPeriod, ErasureRule.DueOn(status, _changed) is not null);
            Assert.Equal(status == CustomerFileStatus.Draft, Evaluate(status, onRequest: true, admin).Failure is null);
        }

        static Result<ErasureBasis> Evaluate(CustomerFileStatus status, bool onRequest, Actor actor) =>
            ErasureRule.Evaluate(status, _changed, onRequest, actor, _changed.AddYears(3));
    }

    [Theory]
    [InlineData(CustomerFileStatus.Closed, false)]
    [InlineData(CustomerFileStatus.Rejected, false)]
    [InlineData(CustomerFileStatus.Draft, true)]
    public void Erase_PossibleNow_EmptiesTheFileAndKeepsWhoPreparedIt(CustomerFileStatus status, bool onRequest)
    {
        var file = FileClosureTests.InState(status);
        var (version, preparers, submittedBy, created) = (file.Version, file.Preparers.Count, file.SubmittedBy, file.CreatedAt);
        var now = DecisionScene.Now.AddDays(7);

        var erasure = FileErasure.Erase(file, new ErasedRows(1, [], 1, 0, 0), onRequest, _admin, now).Value;

        Assert.Equal((CustomerFileStatus.Erased, version + 1, now), (file.Status, file.Version, file.UpdatedAt));
        Assert.Equal((null, null, null), (file.Tier, file.Points, file.NextReviewOn));
        Assert.Equal((preparers, submittedBy, created, false), (file.Preparers.Count, file.SubmittedBy, file.CreatedAt, file.IsEditable));
        foreach (var read in new Func<object>[] { () => file.Person, () => file.Document, () => file.Risk })
        {
            Assert.Throws<InvalidOperationException>(read);
        }

        Assert.Equal((file.Id, _admin.UserId, now, 1), (erasure.CustomerFileId, erasure.ErasedBy, erasure.ErasedAt, erasure.PolicyVersion));
        Assert.Equal(DateOnly.FromDateTime(DecisionScene.Now.UtcDateTime), erasure.StartedOn);
    }

    [Fact]
    public void Erase_NotDueYet_ChangesNothing()
    {
        var file = FileClosureTests.InState(CustomerFileStatus.Closed);
        var version = file.Version;

        var result = FileErasure.Erase(file, new ErasedRows(1, [], 1, 0, 0), onRequest: false, _admin, DecisionScene.Now.AddDays(6));

        Assert.IsType<NotErasable>(result.Failure);
        Assert.Equal((CustomerFileStatus.Closed, version, "Zorvan"), (file.Status, file.Version, file.Person.GivenName.Value));
    }

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), ErasureEvidence.ToCanonicalForm(Known()));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(ErasureEvidence.ComputeHash(Known())));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string field)
    {
        var erasure = Known();
        var before = ErasureEvidence.ComputeHash(erasure);

        if (field == nameof(FileErasure.CaseIds))
        {
            CaseIdsOf(erasure).RemoveAt(1);
        }
        else
        {
            FileClosureTests.Set(erasure, field, typeof(FileErasure).GetProperty(field)!.GetValue(erasure) switch
            {
                Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
                ErasureBasis => ErasureBasis.DraftOnRequest,
                DateTimeOffset time => time.AddMicroseconds(1),
                DateOnly date => date.AddDays(1),
                int number => number + 1,
                var value => throw new InvalidOperationException($"No other value for {value?.GetType()}."),
            });
        }

        Assert.NotEqual(before, ErasureEvidence.ComputeHash(erasure));
    }

    /// <summary>A real erasure, with ids that do not change. The cases are given in another order.</summary>
    private static FileErasure Known()
    {
        var file = FileClosureTests.InState(CustomerFileStatus.Closed);
        var rows = new ErasedRows(
            2, [new Guid("00000000-0000-4000-8000-0000000000c2"), new Guid("00000000-0000-4000-8000-0000000000c1")], 1, 0, 3);
        var erasure = FileErasure.Erase(file, rows, onRequest: false, _admin, DecisionScene.Now.AddDays(7)).Value;
        FileClosureTests.Set(erasure, nameof(FileErasure.CustomerFileId), new Guid("00000000-0000-4000-8000-0000000000f1"));
        return erasure;
    }

    private static List<Guid> CaseIdsOf(FileErasure erasure) =>
        (List<Guid>)typeof(FileErasure).GetField("_caseIds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(erasure)!;
}
