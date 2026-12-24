using VeriTier.Domain;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.Decisions;

/// <summary>A customer file with its submissions. STRONG-n is a sanctions entry and WEAK-n a PEP one.</summary>
internal sealed class DecisionScene
{
    public static readonly DateTimeOffset Now = SyntheticCustomer.Now;
    public static readonly Actor Creator = SyntheticCustomer.Analyst;
    public static readonly Actor Submitter = User(0xa3, Role.Analyst);
    public static readonly Actor Starter = User(0xa4, Role.Analyst);
    public static readonly Actor Finisher = User(0xa5, Role.Reviewer);
    public static readonly Actor Analyst = User(0xa6, Role.Analyst);
    public static readonly Actor Reviewer = User(0xa7, Role.Reviewer);

    private readonly List<ReviewCase> _cases = [];
    private (ScreeningRun, RiskAssessment, ScreeningListVersion)? _assessed;

    public DecisionScene(
        bool pep = false, MonthlyVolume volume = MonthlyVolume.Under1000, SourceOfFunds funds = SourceOfFunds.Pension) =>
        File = SyntheticCustomer.File(pep: pep, volume: volume, funds: funds);

    public CustomerFile File { get; }

    public DecisionBasis Basis => new(File, _assessed, _cases);

    public ReviewCase Case => _cases[^1];

    public static Actor User(int id, params Role[] roles) => new(new Guid($"00000000-0000-4000-8000-{id:x12}"), roles);

    /// <summary>Submits the file and opens the case that it needs.</summary>
    public DecisionScene Submit(int strong = 0, int weak = 0, bool opensCase = true, Actor? starter = null)
    {
        var list = SyntheticCustomer.List(strong, weak);
        var run = ScreeningRun.Screen(Guid.NewGuid(), File, list, Now);
        var assessment = RiskAssessment.Assess(Guid.NewGuid(), File, run, Now);
        File.Submit(assessment, Submitter, Now);
        _assessed = (run, assessment, list);
        if (opensCase && ReviewCase.IsNeeded(run, assessment))
        {
            _cases.Add(ReviewCase.Open(Guid.NewGuid(), run, assessment, Now));
            if (starter is not null)
            {
                Assert.Null(Case.Start(1, starter, Now));
            }
        }

        return this;
    }

    /// <summary>Finishes a started case with one finding for each hit, in the order of their references.</summary>
    public DecisionScene Finish(params HitFinding[] findings)
    {
        var (run, assessment, list) = _assessed!.Value;
        Assert.Null(Case.Finish(
            2,
            [.. run.Hits.OrderBy(hit => hit.Reference, StringComparer.Ordinal).Zip(findings, (hit, finding) => new ReviewCaseFinding
            {
                Reference = hit.Reference,
                Finding = finding,
                Reason = finding == HitFinding.FalsePositive ? FalsePositiveReason.DifferentDateOfBirth : null,
            })],
            run, assessment, list, Finisher, Now));
        return this;
    }

    public DecisionOption Option(DecisionKind kind, Actor actor, int? version = null, DateTimeOffset? now = null) =>
        DecisionRule.Evaluate(Basis, version ?? File.Version, actor, now ?? Now).Single(option => option.Kind == kind);

    /// <summary>The refusal of each kind by the name of its type, or "ok", in the order of the kinds.</summary>
    public string Answers(Actor actor, int? version = null) => string.Join(' ',
        DecisionRule.Evaluate(Basis, version ?? File.Version, actor, Now).Select(option => option.Refusal?.GetType().Name ?? "ok"));

    public Result<CustomerFileDecision> Decide(
        DecisionKind kind, DecisionReason? reason = null, bool statement = false, Actor? actor = null, int? version = null,
        DateTimeOffset? now = null) => CustomerFileDecision.Decide(
            Guid.NewGuid(), Basis, version ?? File.Version, kind, reason, statement, actor ?? Reviewer, now ?? Now);
}
