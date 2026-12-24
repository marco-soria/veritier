using VeriTier.Application;
using VeriTier.Application.Audit;
using VeriTier.Application.Cases;
using VeriTier.Application.Comparisons;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Decisions;
using VeriTier.Application.Retention;
using VeriTier.Application.Reviews;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;

namespace VeriTier.Api;

/// <summary>Registered here because Application takes no packages, not even the container's abstractions.</summary>
internal static class UseCaseRegistration
{
    public static IServiceCollection AddUseCases(this IServiceCollection services) =>
        services
            .AddScoped<GetMyAccess>()
            .AddScoped<CreateCustomerFile>()
            .AddScoped<EditCustomerFile>()
            .AddScoped<SubmitCustomerFile>()
            .AddScoped<GetCustomerFile>()
            .AddScoped<FindCustomerFileByDocument>()
            .AddScoped<ListCustomerFiles>()
            .AddScoped<GetAssessment>()
            .AddScoped<GetRiskPolicy>()
            .AddScoped<ListReviewCases>()
            .AddScoped<GetReviewCase>()
            .AddScoped<GetCaseOfCustomerFile>()
            .AddScoped<StartReviewCase>()
            .AddScoped<FinishReviewCase>()
            .AddScoped<OpenMissingCase>()
            .AddScoped<ListDecisionFiles>()
            .AddScoped<GetDecisionOptions>()
            .AddScoped<ListDecisions>()
            .AddScoped<DecideOnCustomerFile>()
            .AddScoped<ListReviewFiles>()
            .AddScoped<GetReviewOptions>()
            .AddScoped<StartFileReview>()
            .AddScoped<GetComparisonStatus>()
            .AddScoped<CompareApprovedFiles>()
            .AddScoped<CloseCustomerFile>()
            .AddScoped<GetRetention>()
            .AddScoped<EraseCustomerFiles>()
            .AddScoped<GetFileTimeline>()
            .AddScoped<ListAuditEntries>()
            .AddSingleton<AuditCheckGate>()
            .AddScoped<CheckAuditTrail>()
            .AddScoped<GetAvailableEdition>()
            .AddScoped<PublishScreeningList>()
            .AddScoped<ListScreeningLists>()
            .AddScoped<ListScreeningEntries>();
}
