using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Api.Description;

namespace VeriTier.Api.IntegrationTests;

/// <summary>The document itself (ADR-0023). <see cref="DescribedAnswers"/> compares it with the answers of all the other tests.</summary>
public sealed partial class ApiDescriptionTests(PostgresFixture postgres)
{
    private static readonly string _file = Repository.PathOf("docs", "api", "openapi.json");

    // Text that has no closed list. A new one is added here on purpose, or gets its list in ClosedLists.
    private static readonly string[] _freeText =
    [
        "after", "documentLast4", "documentNumber", "edition", "familyName", "field", "givenName", "hash", "name", "next", "otherNames",
        "reference", "sha", "text", "title", "traceId", "type",
    ];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>
    /// Not a check: it writes the file. <c>dotnet test --project tests/VeriTier.Api.IntegrationTests --explicit only --filter-method
    /// VeriTier.Api.IntegrationTests.ApiDescriptionTests.Write</c>
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        await File.WriteAllTextAsync(_file, await GenerateAsync(), _cancellationToken);
    }

    [Fact]
    public async Task File_ComparedWithTheCode_IsTheGeneratedDocument()
    {
        var expected = await GenerateAsync();
        var actual = (await File.ReadAllTextAsync(_file, _cancellationToken)).ReplaceLineEndings("\n");

        Assert.True(expected == actual, "docs/api/openapi.json is old. The summary of ApiDescriptionTests.Write has the command that writes it.");
    }

    [Fact]
    public async Task Document_EveryEndpoint_HasASentenceItsCallersAndItsAnswers()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        var expected = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>().Select(endpoint =>
            $"{endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Single() ?? "GET"} "
            + endpoint.RoutePattern.RawText!.Replace(":guid", string.Empty, StringComparison.Ordinal));
        var operations = Operations(await DocumentAsync()).ToList();

        Assert.Equal(expected.Order(StringComparer.Ordinal), operations.Select(item => item.Name).Order(StringComparer.Ordinal));
        Assert.All(operations, item =>
        {
            Assert.EndsWith(".", (string?)item.Operation["summary"], StringComparison.Ordinal);
            Assert.StartsWith("Who may call it: ", (string?)item.Operation["description"], StringComparison.Ordinal);
            var responses = item.Operation["responses"]!.AsObject();
            Assert.Single(responses, response => response.Key[0] == '2');
            Assert.All(responses.Where(response => response.Value!["$ref"] is null), response =>
                Assert.NotNull(response.Value!["content"]!.AsObject().Single().Value!["schema"]));
            // The only ones without a code are those that every endpoint can give.
            Assert.All(responses.Where(response => response.Key is "400" or "404" or "409"), response =>
                Assert.NotEmpty(response.Value!["content"]!["application/problem+json"]!["schema"]!["properties"]!["code"]!["enum"]!.AsArray()));
        });
    }

    [Fact]
    public async Task Document_CallersOfEveryEndpoint_AreWhomItsPolicyLetsIn()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();
        var described = Operations(await DocumentAsync()).ToDictionary(item => item.Name, item => item.Operation);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null).Cast<RouteEndpoint>().ToList();

        Assert.NotEmpty(endpoints);
        foreach (var endpoint in endpoints)
        {
            var allowed = new List<string>();
            foreach (var role in (string[])["Guest", "Analyst", "Reviewer", "Admin"])
            {
                var user = new ClaimsPrincipal(new ClaimsIdentity(
                    [new("oid", TestTokens.UserId), new("scp", "access_as_user"), new("roles", role)], "test"));
                if ((await authorization.AuthorizeAsync(user, null, endpoint.Metadata.GetMetadata<IAuthorizeData>()!.Policy!)).Succeeded)
                {
                    allowed.Add(role);
                }
            }

            var name = $"{endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single()} "
                + endpoint.RoutePattern.RawText!.Replace(":guid", string.Empty, StringComparison.Ordinal);
            Assert.Equal(
                string.Join(',', allowed) switch
                {
                    "Guest,Analyst,Reviewer,Admin" => "Who may call it: everyone who is signed in.",
                    "Analyst,Reviewer" => "Who may call it: an Analyst or a Reviewer.",
                    "Admin" => "Who may call it: an Admin.",
                    var other => $"No words for {other}.",
                },
                (string?)described[name]["description"]);
            Assert.NotNull(described[name]["security"]);
        }
    }

    [Fact]
    public async Task Document_EveryText_HasItsValuesOrIsKnownAsFree()
    {
        var document = await DocumentAsync();
        var schemas = document["components"]!["schemas"]!.AsObject();

        var open = schemas.SelectMany(schema => schema.Value!["properties"]?.AsObject() ?? [])
            .Where(property => IsOpenText(property.Value!) || (property.Value!["items"] is { } items && IsOpenText(items)))
            .Select(property => property.Key).Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(_freeText, open);
        var parameters = Operations(document).SelectMany(item => item.Operation["parameters"]?.AsArray() ?? []);
        Assert.Equal(["after"], parameters.Where(item => IsOpenText(item!["schema"]!)).Select(item => (string)item!["name"]!).Distinct());
        // A list or a type that nothing uses says that a name in ClosedLists is wrong.
        var text = document.ToJsonString();
        Assert.All(schemas, schema => Assert.Contains($"\"#/components/schemas/{schema.Key}\"", text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Document_Whole_IsOpenApi31WithoutExamplesOrAddresses()
    {
        var document = await DocumentAsync();

        Assert.StartsWith("3.1.", (string?)document["openapi"], StringComparison.Ordinal);
        Assert.Null(document["servers"]);
        Assert.Equal("bearer", (string?)document["components"]!["securitySchemes"]!["Bearer"]!["scheme"]);
        var text = document.ToJsonString();
        Assert.DoesNotContain("\"example", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"default\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("://", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Description_OutsideDevelopment_IsNotThere(string environment)
    {
        IServiceCollection registered = null!;
        await using var factory = new ApiFactory(postgres.ConnectionString, environment) { ConfigureServices = services => registered = services };
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));

        foreach (var path in (string[])[ApiDescription.DocumentPath, ApiDescription.ScalarPath, ApiDescription.ScalarPath + "/", ApiDescription.ScalarPath + "/scalar.js"])
        {
            await ProblemAssert.IsProblemAsync(await client.GetAsync(new Uri(path, UriKind.Relative), _cancellationToken), HttpStatusCode.NotFound);
        }

        Assert.NotEmpty(registered);
        Assert.DoesNotContain(registered, service => IsOfTheDescription(service.ServiceType));
        // The control: Development does register them.
        await using var development = new ApiFactory(postgres.ConnectionString, "Development") { ConfigureServices = services => registered = services };
        _ = development.Server;
        Assert.Contains(registered, service => IsOfTheDescription(service.ServiceType));

        static bool IsOfTheDescription(Type type) =>
            type.Assembly.GetName().Name is "Microsoft.AspNetCore.OpenApi" or "Microsoft.OpenApi" or "Scalar.AspNetCore"
            || type.GenericTypeArguments.Any(IsOfTheDescription);
    }

    /// <summary>What the page asks for in a browser is in <c>e2e/app/apiDescription.spec.ts</c>.</summary>
    [Fact]
    public async Task Scalar_InDevelopment_AnswersWithoutATokenAndNamesNoOtherHost()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, "Development");
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync(new Uri(ApiDescription.ScalarPath + "/", UriKind.Relative), _cancellationToken);

        Assert.Contains("openapi/v1.json", page, StringComparison.Ordinal);
        Assert.DoesNotMatch(OtherHost(), page);
    }

    /// <summary>The codes that no other test provokes, so that every declared one was an answer once.</summary>
    [Theory]
    [InlineData("PUT", "/api/v1/customer-files/{id}", "{}", 400, "invalid_fields")]
    [InlineData("PUT", "/api/v1/customer-files/{id}", "{", 400, "malformed_request")]
    [InlineData("GET", "/api/v1/cases?after=x", null, 400, "malformed_request")]
    [InlineData("POST", "/api/v1/cases/{id}/start", "{", 400, "malformed_request")]
    [InlineData("POST", "/api/v1/customer-files/{id}/closure", "{", 400, "malformed_request")]
    [InlineData("POST", "/api/v1/retention/erasures", "{", 400, "malformed_request")]
    [InlineData("POST", "/api/v1/customer-files/{id}/erasure", "{}", 400, "invalid_fields")]
    [InlineData("POST", "/api/v1/customer-files/{id}/erasure", "{", 400, "malformed_request")]
    [InlineData("POST", "/api/v1/customer-files/{id}/erasure", "{\"version\":1}", 404, "customer_file_not_found")]
    [InlineData("GET", "/api/v1/customer-files/{id}/timeline?after=x", null, 400, "malformed_request")]
    [InlineData("GET", "/api/v1/audit/entries?after=x", null, 400, "malformed_request")]
    public async Task Answer_OfARequestThatNoOtherTestSends_HasItsCode(string method, string path, string? body, int status, string code)
    {
        await using var factory = new ApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Admin"]));
        using var request = new HttpRequestMessage(
            new HttpMethod(method), path.Replace("{id}", $"{Guid.NewGuid()}", StringComparison.Ordinal))
        {
            Content = body is null ? null : new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

        var problem = await ProblemAssert.IsProblemAsync(await client.SendAsync(request, _cancellationToken), (HttpStatusCode)status);

        Assert.Equal(code, (string?)JsonNode.Parse(problem)!["code"]);
    }

    /// <summary>The control of the comparison: each of these answers is wrong in one way.</summary>
    [Theory]
    [InlineData(200, "application/json", """{"sha":"dev"}""", null)]
    [InlineData(200, "application/json", """{"sha":1}""", "$.sha is Number, not string.")]
    [InlineData(200, "application/json", """{"sha":"dev","more":1}""", "$.more is not described.")]
    [InlineData(200, "application/json", "{}", "$.sha is missing.")]
    [InlineData(200, "text/html", "{}", "The content type 'text/html' is not there.")]
    [InlineData(404, "application/json", "{}", "The status is not there.")]
    public void Compare_AnswerOfTheVersion_SaysWhatIsDifferent(int status, string type, string body, string? expected) =>
        Assert.Equal(
            expected is null ? [] : [expected],
            DescribedAnswers.Compare("GET", "/api/v1/version", status, type, System.Text.Encoding.UTF8.GetBytes(body)));

    [Theory]
    [InlineData("case_not_found", "$.code has the value 'case_not_found', which is not in the list.")]
    [InlineData("customer_file_not_found", null)]
    public void Compare_CodeOfAProblem_MustBeOneOfTheEndpoint(string code, string? expected) =>
        Assert.Equal(
            expected is null ? [] : [expected],
            DescribedAnswers.Compare(
                "GET", $"/api/v1/customer-files/{Guid.Empty}", 404, "application/problem+json",
                System.Text.Encoding.UTF8.GetBytes($$"""{"type":"t","title":"t","status":404,"traceId":"t","code":"{{code}}"}""")));

    private static bool IsOpenText(JsonNode schema) =>
        schema["$ref"] is null && schema["enum"] is null && schema["format"] is null
        && (schema["type"] is JsonArray several ? several.Any(type => (string?)type == "string") : (string?)schema["type"] == "string");

    private static IEnumerable<(string Name, JsonNode Operation)> Operations(JsonObject document) =>
        document["paths"]!.AsObject().SelectMany(path =>
            path.Value!.AsObject().Select(operation => ($"{operation.Key.ToUpperInvariant()} {path.Key}", operation.Value!)));

    private async Task<JsonObject> DocumentAsync() => JsonNode.Parse(await File.ReadAllTextAsync(_file, _cancellationToken))!.AsObject();

    private async Task<string> GenerateAsync()
    {
        await using var factory = new ApiFactory(postgres.ConnectionString, "Development");
        using var client = factory.CreateClient();
        var text = await client.GetStringAsync(new Uri(ApiDescription.DocumentPath, UriKind.Relative), _cancellationToken);
        return text.ReplaceLineEndings("\n").TrimEnd('\n') + "\n";
    }

    [GeneratedRegex("(src|href)=\"(https?:)?//|https?://(?!localhost)")]
    private static partial Regex OtherHost();
}
