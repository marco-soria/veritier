using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Tokens shaped like Entra's, signed with a local key that <see cref="ApiFactory"/> puts in place of Entra's.</summary>
internal static class TestTokens
{
    public const string Authority = "https://login.invalid/veritier-tests/v2.0";
    public const string Audience = "veritier-api-tests";
    public const string UserId = "00000000-0000-4000-8000-0000000000aa";

    public static SymmetricSecurityKey SigningKey { get; } = new(RandomNumberGenerator.GetBytes(32));

    public static string Create(
        string? userId = UserId,
        string? scope = "access_as_user",
        string[]? roles = null,
        string issuer = Authority,
        string audience = Audience,
        TimeSpan? age = null,
        SecurityKey? key = null,
        Dictionary<string, object>? extraClaims = null)
    {
        var claims = new Dictionary<string, object>(extraClaims ?? []);
        if (userId is not null)
        {
            claims["oid"] = userId;
        }

        if (scope is not null)
        {
            claims["scp"] = scope;
        }

        if (roles is not null)
        {
            claims["roles"] = roles;
        }

        var issuedAt = DateTime.UtcNow - (age ?? TimeSpan.Zero);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = issuedAt.AddHours(1),
            SigningCredentials = new SigningCredentials(key ?? SigningKey, SecurityAlgorithms.HmacSha256),
        });
    }

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
