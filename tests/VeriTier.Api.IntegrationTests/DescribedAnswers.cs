using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// Compares what the api answers in every integration test with <c>docs/api/openapi.json</c> (ADR-0023). Only the tests do this: the
/// Api itself knows nothing about it.
/// </summary>
internal static class DescribedAnswers
{
    private static readonly Lazy<JsonObject> _document = new(() =>
        JsonNode.Parse(File.ReadAllText(Repository.PathOf("docs", "api", "openapi.json")))!.AsObject());

    // A path without a variable first: /customer-files/search is not a file.
    private static readonly Lazy<(Regex Path, JsonObject Item)[]> _paths = new(() =>
        [.. _document.Value["paths"]!.AsObject()
            .OrderBy(path => path.Key.Count(character => character == '{'))
            .Select(path => (
                new Regex($"^{path.Key.Replace("{id}", "[0-9a-fA-F-]{36}", StringComparison.Ordinal)}$", RegexOptions.None, TimeSpan.FromSeconds(1)),
                path.Value!.AsObject()))]);

    /// <summary>Middleware around the whole pipeline. An answer that the document does not have fails the request, and so the test.</summary>
    public static async Task CheckAsync(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path.Value!;
        if (!path.StartsWith("/api/v1/", StringComparison.Ordinal) && path is not ("/health" or "/alive"))
        {
            await next(context);
            return;
        }

        var method = context.Request.Method;
        var original = context.Response.Body;
        using var kept = new MemoryStream();
        context.Response.Body = kept;
        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = original;
        }

        var errors = Compare(method, path, context.Response.StatusCode, context.Response.ContentType, kept.ToArray());
        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"docs/api/openapi.json does not have this answer. {method} {path} {context.Response.StatusCode}: {string.Join(' ', errors)}");
        }

        await original.WriteAsync(kept.ToArray(), CancellationToken.None);
    }

    /// <returns>What is different. Empty for a path or a method that the api does not have.</returns>
    public static IReadOnlyList<string> Compare(string method, string path, int status, string? contentType, byte[] body)
    {
        var item = _paths.Value.FirstOrDefault(candidate => candidate.Path.IsMatch(path)).Item;
#pragma warning disable CA1308 // The document has the methods in lowercase.
        if (item?[method.ToLowerInvariant()] is not { } operation)
#pragma warning restore CA1308
        {
            return [];
        }

        if (operation["responses"]![status.ToString(CultureInfo.InvariantCulture)] is not { } described)
        {
            return ["The status is not there."];
        }

        var response = (string?)described["$ref"] is { } reference
            ? _document.Value["components"]!["responses"]![reference.Split('/')[^1]]!
            : described;
        var type = contentType?.Split(';')[0] ?? string.Empty;
        if (response["content"]?[type]?["schema"] is not { } schema)
        {
            return [$"The content type '{type}' is not there."];
        }

        var errors = new List<string>();
        Compare(schema, type == "text/plain" ? JsonValue.Create(System.Text.Encoding.UTF8.GetString(body)) : JsonNode.Parse(body), "$", errors);
        return errors;
    }

    private static void Compare(JsonNode described, JsonNode? value, string at, List<string> errors)
    {
        var schema = Resolve(described);
        if (schema["oneOf"] is JsonArray choices)
        {
            var results = choices.Select(choice =>
            {
                var found = new List<string>();
                Compare(choice!, value, at, found);
                return found;
            }).ToList();
            if (results.All(found => found.Count > 0))
            {
                errors.AddRange(results[^1]);
            }

            return;
        }

        var kind = value?.GetValueKind() ?? JsonValueKind.Null;
        var types = schema["type"] switch
        {
            JsonArray several => several.Select(type => (string)type!).ToArray(),
            JsonValue one => [(string)one!],
            _ => [],
        };
        if (types.Length > 0 && !types.Any(type => type switch
        {
            "null" => kind == JsonValueKind.Null,
            "string" => kind == JsonValueKind.String,
            "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
            "integer" => kind == JsonValueKind.Number && long.TryParse(value!.ToJsonString(), out _),
            "number" => kind == JsonValueKind.Number,
            "array" => kind == JsonValueKind.Array,
            "object" => kind == JsonValueKind.Object,
            _ => false,
        }))
        {
            errors.Add($"{at} is {kind}, not {string.Join(" or ", types)}.");
            return;
        }

        if (kind == JsonValueKind.String)
        {
            CompareText(schema, (string)value!, at, errors);
        }
        else if (value is JsonArray items)
        {
            foreach (var (index, item) in items.Index())
            {
                Compare(schema["items"]!, item, $"{at}[{index}]", errors);
            }
        }
        else if (value is JsonObject members)
        {
            var parts = (schema["allOf"]?.AsArray() ?? []).Select(part => Resolve(part!)).Append(schema).ToList();
            var properties = parts.SelectMany(part => part["properties"]?.AsObject() ?? []).ToDictionary(item => item.Key, item => item.Value!);
            errors.AddRange(parts.SelectMany(part => part["required"]?.AsArray() ?? [])
                .Where(name => !members.ContainsKey((string)name!))
                .Select(name => $"{at}.{name} is missing."));
            foreach (var (name, member) in members)
            {
                if (properties.TryGetValue(name, out var property))
                {
                    Compare(property, member, $"{at}.{name}", errors);
                }
                else
                {
                    errors.Add($"{at}.{name} is not described.");
                }
            }
        }
    }

    private static void CompareText(JsonObject schema, string text, string at, List<string> errors)
    {
        if (schema["enum"] is JsonArray values && !values.Any(value => (string?)value == text))
        {
            errors.Add($"{at} has the value '{text}', which is not in the list.");
        }

        var fits = (string?)schema["format"] switch
        {
            "uuid" => Guid.TryParseExact(text, "D", out _),
            "date" => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            "date-time" => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            _ => true,
        };
        if (!fits)
        {
            errors.Add($"{at} is not a {schema["format"]}.");
        }
    }

    private static JsonObject Resolve(JsonNode schema) =>
        (string?)schema["$ref"] is { } reference
            ? _document.Value["components"]!["schemas"]![reference.Split('/')[^1]]!.AsObject()
            : schema.AsObject();
}
