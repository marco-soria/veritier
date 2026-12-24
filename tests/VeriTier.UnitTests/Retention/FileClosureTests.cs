using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.UnitTests.Decisions;

namespace VeriTier.UnitTests.Retention;

public sealed class FileClosureTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "7846aad88cc33600aadecb35787e80390327355c81020f138e69f3bbc98630fa";

    private const string GoldenText = """
        veritier-closure-evidence-v1
        36:00000000-0000-4000-8000-0000000000e2
        36:00000000-0000-4000-8000-0000000000f1
        8:NoAnswer
        36:00000000-0000-4000-8000-0000000000a6
        27:2026-12-23T10:00:00.000000Z

        """;

    public static TheoryData<string> Fields => [.. typeof(FileClosure).GetProperties().Select(property => property.Name)];

    [Theory]
    [InlineData(CustomerFileStatus.Draft, false)]
    [InlineData(CustomerFileStatus.Submitted, false)]
    [InlineData(CustomerFileStatus.InformationRequested, true)]
    [InlineData(CustomerFileStatus.Approved, true)]
    [InlineData(CustomerFileStatus.Rejected, false)]
    [InlineData(CustomerFileStatus.InReview, true)]
    [InlineData(CustomerFileStatus.Closed, false)]
    [InlineData(CustomerFileStatus.Erased, false)]
    public void Close_EachStateReasonAndRole_ClosesOrChangesNothing(CustomerFileStatus status, bool canClose)
    {
        foreach (var reason in Enum.GetValues<ClosureReason>())
        {
            foreach (var roles in new Role[][] { [], [Role.Admin], [Role.Analyst], [Role.Reviewer], [Role.Admin, Role.Analyst] })
            {
                var file = InState(status);
                var before = (file.Status, file.Version, file.UpdatedAt, file.NextReviewOn, file.Preparers.Count);
                var now = DecisionScene.Now.AddDays(1);

                var result = Close(file, reason, DecisionScene.User(0xb1, roles), now);

                if (canClose && roles.Any(role => role != Role.Admin))
                {
                    Assert.Equal((reason, now, file.Id), (result.Value.Reason, result.Value.ClosedAt, result.Value.CustomerFileId));
                    // The date stays for the audit check, and whoever closes prepared nothing.
                    Assert.Equal(
                        (CustomerFileStatus.Closed, before.Version + 1, now, before.NextReviewOn, before.Count),
                        (file.Status, file.Version, file.UpdatedAt, file.NextReviewOn, file.Preparers.Count));
                    Assert.False(file.IsEditable);
                }
                else
                {
                    Assert.IsType(canClose ? typeof(ReadOnlyUser) : typeof(NotClosable), result.Failure);
                    Assert.Equal(before, (file.Status, file.Version, file.UpdatedAt, file.NextReviewOn, file.Preparers.Count));
                }
            }
        }
    }

    [Fact]
    public void Close_AnotherVersion_IsRefusedFirst()
    {
        var file = InState(CustomerFileStatus.Draft);

        Assert.IsType<StaleVersion>(FileClosure.Close(
            Guid.NewGuid(), file, file.Version + 1, ClosureReason.NoAnswer, DecisionScene.User(1), DecisionScene.Now).Failure);
    }

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), ClosureEvidence.ToCanonicalForm(Known()));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(ClosureEvidence.ComputeHash(Known())));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string field)
    {
        var closure = Known();
        var before = ClosureEvidence.ComputeHash(closure);

        Set(closure, field, typeof(FileClosure).GetProperty(field)!.GetValue(closure) switch
        {
            Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
            ClosureReason => ClosureReason.EndedByUs,
            DateTimeOffset time => time.AddMicroseconds(1),
            var value => throw new InvalidOperationException($"No other value for {value?.GetType()}."),
        });

        Assert.NotEqual(before, ClosureEvidence.ComputeHash(closure));
    }

    internal static CustomerFile InState(CustomerFileStatus status)
    {
        var scene = new DecisionScene();
        if (status == CustomerFileStatus.Draft)
        {
            return scene.File;
        }

        scene.Submit();
        switch (status)
        {
            case CustomerFileStatus.Rejected: Assert.Null(scene.Decide(DecisionKind.Reject, DecisionReason.RiskTooHigh).Failure); break;
            case CustomerFileStatus.InformationRequested: Assert.Null(scene.Decide(DecisionKind.RequestInformation, DecisionReason.Identity).Failure); break;
            case CustomerFileStatus.Submitted: break;
            default: Assert.Null(scene.Decide(DecisionKind.Approve).Failure); break;
        }

        if (status is CustomerFileStatus.InReview or CustomerFileStatus.Closed or CustomerFileStatus.Erased)
        {
            Set(scene.File, nameof(CustomerFile.Status), status);
        }

        return scene.File;
    }

    internal static void Set(object target, string property, object? value) => target.GetType().GetProperty(property)!.SetValue(target, value);

    private static Result<FileClosure> Close(CustomerFile file, ClosureReason reason, Actor actor, DateTimeOffset now) =>
        FileClosure.Close(Guid.NewGuid(), file, file.Version, reason, actor, now);

    /// <summary>A real closing, with ids that do not change.</summary>
    private static FileClosure Known()
    {
        var closure = Close(InState(CustomerFileStatus.Approved), ClosureReason.NoAnswer, DecisionScene.Analyst, DecisionScene.Now).Value;
        Set(closure, nameof(FileClosure.Id), new Guid("00000000-0000-4000-8000-0000000000e2"));
        Set(closure, nameof(FileClosure.CustomerFileId), new Guid("00000000-0000-4000-8000-0000000000f1"));
        return closure;
    }
}
