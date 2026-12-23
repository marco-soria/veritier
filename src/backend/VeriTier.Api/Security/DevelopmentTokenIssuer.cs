using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using VeriTier.Domain;

namespace VeriTier.Api.Security;

/// <summary>Issues tokens shaped like Entra's for Development. The key is random per process and never leaves it.</summary>
internal sealed class DevelopmentTokenIssuer
{
    public const string Issuer = "veritier-development";
    public const string Audience = "veritier-api";

    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private static readonly Dictionary<string, (Guid UserId, Role[] Roles)> _identities = new(StringComparer.Ordinal)
    {
        ["analyst"] = (new Guid("00000000-0000-4000-8000-000000000001"), [Role.Analyst]),
        ["analyst2"] = (new Guid("00000000-0000-4000-8000-000000000002"), [Role.Analyst]),
        ["reviewer"] = (new Guid("00000000-0000-4000-8000-000000000003"), [Role.Reviewer]),
        ["admin"] = (new Guid("00000000-0000-4000-8000-000000000004"), [Role.Admin]),
        ["guest"] = (new Guid("00000000-0000-4000-8000-000000000005"), []),
    };

    public static IEnumerable<Guid> UserIds => _identities.Values.Select(identity => identity.UserId);

    public SymmetricSecurityKey SigningKey { get; } = new(RandomNumberGenerator.GetBytes(32));

    /// <summary>Null when the user is not a development identity.</summary>
    public DevelopmentToken? Issue(string? user, DateTimeOffset now)
    {
        if (user is null || !_identities.TryGetValue(user, out var identity))
        {
            return null;
        }

        var claims = new Dictionary<string, object>
        {
            [TokenClaims.UserIdClaim] = identity.UserId.ToString(),
            [TokenClaims.ScopeClaim] = TokenClaims.RequiredScope,
        };
        if (identity.Roles.Length > 0)
        {
            claims[TokenClaims.RolesClaim] = identity.Roles.Select(role => role.ToString()).ToArray();
        }

        var expiresAt = now + Lifetime;
        var accessToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Claims = claims,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
        });
        return new DevelopmentToken(accessToken, expiresAt);
    }
}

internal sealed record DevelopmentToken(string AccessToken, DateTimeOffset ExpiresAt);
