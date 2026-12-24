using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using VeriTier.Domain;

namespace VeriTier.Api.Security;

internal static class Policies
{
    /// <summary>A user with the Api's scope and an object id. Also the fallback policy.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary><see cref="SignedIn"/> and the role Analyst or Reviewer. An Admin without either only reads.</summary>
    public const string PrepareCustomerFiles = "PrepareCustomerFiles";

    /// <summary><see cref="SignedIn"/> and the role Analyst or Reviewer. An Admin without either only reads.</summary>
    public const string WorkCases = "WorkCases";

    /// <summary>
    /// <see cref="SignedIn"/> and the role Analyst or Reviewer. It checks the role only; the rest is <c>DecisionRule</c>.
    /// </summary>
    public const string DecideFiles = "DecideFiles";

    /// <summary><see cref="SignedIn"/> and the role Analyst or Reviewer. The rest is <c>ReviewRule</c>.</summary>
    public const string StartReviews = "StartReviews";

    /// <summary><see cref="SignedIn"/> and the role Analyst or Reviewer. The rest is <c>FileClosure</c>.</summary>
    public const string CloseFiles = "CloseFiles";

    /// <summary><see cref="SignedIn"/> and the role Admin.</summary>
    public const string PublishScreeningLists = "PublishScreeningLists";

    /// <summary><see cref="SignedIn"/> and the role Admin. Also reads what is due.</summary>
    public const string RunRetention = "RunRetention";

    /// <summary><see cref="SignedIn"/> and the role Admin. The history of one file needs only <see cref="SignedIn"/>.</summary>
    public const string ReadAudit = "ReadAudit";
}

internal static class Authentication
{
    public const string AuthorityKey = "Authentication:Schemes:Bearer:Authority";
    public const string AudienceKey = "Authentication:Schemes:Bearer:Audience";

    /// <summary>
    /// With an authority, tokens are validated against its metadata in every environment. Without one, Development uses
    /// <see cref="DevelopmentTokenIssuer"/> and any other environment does not start.
    /// </summary>
    public static void AddTokenAuthentication(this IHostApplicationBuilder builder)
    {
        var bearer = builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
        if (!string.IsNullOrEmpty(builder.Configuration[AuthorityKey]))
        {
            var authority = ReadIdentifier(builder.Configuration, AuthorityKey);
            var audience = ReadIdentifier(builder.Configuration, AudienceKey);
            if (!Uri.TryCreate(authority, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException($"'{AuthorityKey}' must be an absolute https address.");
            }

            bearer.AddJwtBearer(options =>
            {
                KeepClaimsAndHideDetails(options);
                options.Authority = authority;
                options.Audience = audience;
            });
        }
        else if (builder.Environment.IsDevelopment())
        {
            var issuer = new DevelopmentTokenIssuer();
            builder.Services.AddSingleton(issuer);
            bearer.AddJwtBearer(options =>
            {
                KeepClaimsAndHideDetails(options);
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = DevelopmentTokenIssuer.Issuer,
                    ValidAudience = DevelopmentTokenIssuer.Audience,
                    IssuerSigningKey = issuer.SigningKey,
                };
            });
        }
        else
        {
            throw new InvalidOperationException($"'{AuthorityKey}' is missing. Only Development can run without it.");
        }

        var signedIn = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(context => TokenClaims.IsApiUser(context.User))
            .Build();
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(Policies.SignedIn, signedIn)
            // Combined: a named policy replaces the fallback, so on its own it would skip the scope and the object id.
            .AddPolicy(Policies.PrepareCustomerFiles, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Overlaps([Role.Analyst, Role.Reviewer])))
            .AddPolicy(Policies.WorkCases, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Overlaps([Role.Analyst, Role.Reviewer])))
            .AddPolicy(Policies.DecideFiles, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Overlaps([Role.Analyst, Role.Reviewer])))
            .AddPolicy(Policies.StartReviews, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Overlaps([Role.Analyst, Role.Reviewer])))
            .AddPolicy(Policies.CloseFiles, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Overlaps([Role.Analyst, Role.Reviewer])))
            .AddPolicy(Policies.PublishScreeningLists, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Contains(Role.Admin)))
            .AddPolicy(Policies.RunRetention, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Contains(Role.Admin)))
            .AddPolicy(Policies.ReadAudit, policy => policy.Combine(signedIn)
                .RequireAssertion(context => TokenClaims.IsApiUser(context.User)
                    && TokenClaims.ToActor(context.User).Roles.Contains(Role.Admin)))
            .SetFallbackPolicy(signedIn);
    }

    private static void KeepClaimsAndHideDetails(JwtBearerOptions options)
    {
        options.MapInboundClaims = false;
        // The WWW-Authenticate detail repeats values from the submitted token.
        options.IncludeErrorDetails = false;
    }

    // A pasted line break never matches a token, so it stops the start. The message names the key, never the value.
    private static string ReadIdentifier(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrEmpty(value))
        {
            throw new InvalidOperationException($"'{key}' is missing.");
        }

        return value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            ? throw new InvalidOperationException($"'{key}' must not contain whitespace or control characters.")
            : value;
    }
}
