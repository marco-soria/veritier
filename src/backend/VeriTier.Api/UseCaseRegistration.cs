using VeriTier.Application;

namespace VeriTier.Api;

/// <summary>Registered here because Application takes no packages, not even the container's abstractions.</summary>
internal static class UseCaseRegistration
{
    public static IServiceCollection AddUseCases(this IServiceCollection services) =>
        services.AddScoped<GetMyAccess>();
}
