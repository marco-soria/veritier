using VeriTier.Application.CustomerFiles;

namespace VeriTier.Api.Security;

internal static class DocumentHashKey
{
    public const string Key = "DocumentHash:Key";

    /// <summary>Read now, so a missing or malformed key stops the start. The message names the key, never the value.</summary>
    public static void AddDocumentHasher(this IHostApplicationBuilder builder)
    {
        var text = builder.Configuration[Key] ?? string.Empty;
        var bytes = new byte[text.Length];
        if (!Convert.TryFromBase64String(text, bytes, out var length) || length < DocumentHasher.MinKeyBytes)
        {
            throw new InvalidOperationException(
                $"'{Key}' must be the base64 form of at least {DocumentHasher.MinKeyBytes} random bytes.");
        }

        builder.Services.AddSingleton(new DocumentHasher(bytes[..length]));
    }
}
