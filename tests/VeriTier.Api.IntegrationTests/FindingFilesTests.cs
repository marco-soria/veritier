using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VeriTier.Adapters.Persistence;
using VeriTier.Domain.Screening;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Search, filters, order and total of the lists (ADR-0019).</summary>
public sealed class FindingFilesTests(PostgresFixture postgres)
{
    private const string Files = "/api/v1/customer-files";
    private const string Cases = "/api/v1/cases";
    private const string Decisions = "/api/v1/decisions";
    private const string Reviews = "/api/v1/reviews";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Server_Collation_IsBuiltIn()
    {
        var version = await Database.ScalarAsync<string>(postgres.ConnectionString, "SELECT current_setting('server_version')");
        var hasIt = await Database.ScalarAsync<bool>(postgres.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM pg_collation WHERE collname = '{NameSearch.Collation}' AND collprovider = 'b')");
        var encoding = await Database.ScalarAsync<string>(postgres.ConnectionString, "SELECT current_setting('server_encoding')");

        Assert.True(hasIt, $"PostgreSQL {version} has no built-in collation {NameSearch.Collation}. "
            + "The search by name needs PostgreSQL 17 or later (ADR-0019).");
        Assert.True(encoding == "UTF8", $"The database has the encoding {encoding}. The search by name needs UTF8 (ADR-0019).");
    }

    [Fact]
    public async Task Search_EachNameAndText_FindsTheStartsOfItsWords()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = Factory(connection);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"]));
        await CreateAsync(client, 1, "Zyxwina");
        var wrong = new List<string>();
        foreach (var (given, family, text, isFound) in new[]
        {
            // The order of the words, and only their starts.
            ("Zorvan Aldrec", "Quillmar", "zorvan", true),
            ("Zorvan Aldrec", "Quillmar", "quill zor", true),
            ("Zorvan Aldrec", "Quillmar", "ald quillmar zorvan", true),
            ("Zorvan Aldrec", "Quillmar", "  ZORVAN   quillmar ", true),
            ("Zorvan Aldrec", "Quillmar", "orvan", false),
            ("Zorvan Aldrec", "Quillmar", "zorvan mar", false),
            ("Zorvan Aldrec", "Quillmar", "zorvanaldrec", false),
            ("Zorvan Aldrec", "Quillmar", "zorvan 7", false),
            // Accents, on either side, composed or not.
            ("Zórván", "Peñalquist", "zorvan penal", true),
            ("Zorvan", "Penalquist", "zórvan peñal", true),
            ("Zorvan", "Peñalquist", "pen\u0303al", true),
            ("Bjørvan", "Łuquist", "bjorvan luq", true),
            ("Æluk", "Straßquist", "aeluk STRASSQ", true),
            ("Zorvan", "Quillmar", "Ｚｏｒ", true),
            // Apostrophes join and the other signs separate.
            ("Zorvan", "O'Quillmar", "oquill", true),
            ("Zorvan", "O’Quillmar", "o'quill", true),
            ("Zorvan", "Quill-Mar", "mar", true),
            ("Zorvan", "Quill-Mar", "quill-mar", true),
            ("Zorvan", "Quill-Mar", "quillmar", false),
            // Other alphabets, with their upper case and the last letter of a Greek word.
            ("Зорван", "Квилмарс", "КВИЛ зор", true),
            ("Ζορβας", "Κουιλμαρ", "ΖΟΡΒΑΣ", true),
            // What LIKE and SQL would read as their own.
            ("Zorvan", "Quillmar", "z%r", false),
            ("Zorvan", "Quillmar", "zo_van", false),
            ("Zorvan", "Quillmar", "zor%", true),
            ("Zorvan", "Quillmar", "zor\\", true),
            ("Zorvan", "Quillmar", "zor' OR 'a'='a", false),
            ("Zorvan", "Quillmar", "zor\"{0}", false),
        })
        {
            await using (var database = Context(connection))
            {
                await database.Database.ExecuteSqlAsync(
                    $"UPDATE customer_files SET given_name = {given}, family_name = {family}", _cancellationToken);
            }

            var page = await SearchAsync(client, Files, new() { ["text"] = text });
            if (page["items"]!.AsArray().Count == 1 != isFound)
            {
                wrong.Add($"'{text}' in '{given} {family}' should be {(isFound ? "found" : "left out")}");
            }
        }

        Assert.Empty(wrong);
    }

    /// <summary>The unfiltered lists say what each file is; every filter must give exactly those, in both orders and with their number.</summary>
    [Fact]
    public async Task Lists_EveryFilterAloneInPairsAndWithAText_GiveExactlyWhatMatches()
    {
        await using var factory = await SeededAsync();
        using var guest = factory.CreateClient().WithToken(TestTokens.Create());

        var files = await AllAsync(guest, Files, []);
        await CompareAsync(guest, Files, files, "NewestFirst", new()
        {
            ["status"] = (["Draft", "Submitted", "Approved", "Rejected", "InformationRequested"], (item, value) => Text(item, "status") == value),
            ["tier"] = (["Simplified", "Standard", "Enhanced"], (item, value) => Text(item, "tier") == value),
        });

        var cases = await AllAsync(guest, Cases, []);
        await CompareAsync(guest, Cases, cases, "OldestFirst", new()
        {
            ["status"] = (["Open", "InProgress", "Dismissed", "Escalated"], (item, value) => Text(item, "status") == value),
            ["tier"] = (["Simplified", "Standard", "Enhanced"], (item, value) => Text(item, "tier") == value),
            ["hits"] = (["Strong", "OnlyWeak", "None"], (item, value) => value == ((int)item["strongHits"]! > 0
                ? "Strong" : (int)item["weakHits"]! > 0 ? "OnlyWeak" : "None")),
        });

        var waiting = await AllAsync(guest, Decisions, []);
        await CompareAsync(guest, Decisions, waiting, "OldestFirst", new()
        {
            ["tier"] = (["Simplified", "Standard", "Enhanced"], (item, value) => Text(item, "tier") == value),
            ["ending"] = (["NoCase", "Dismissed", "Escalated"], (item, value) => (Text(item, "caseOutcome") ?? "NoCase") == value),
        });

        // decision-options is the rule itself. A guest is refused for the role only when the file can be decided on.
        var canBeDecided = new HashSet<string>();
        foreach (var id in files.Select(file => Text(file, "id")!))
        {
            var options = await JsonAsync(await guest.GetAsync(Relative($"{Files}/{id}/decision-options"), _cancellationToken));
            if (Text(options["options"]![0]!, "refusal") == "read_only")
            {
                canBeDecided.Add(id);
            }
        }

        Assert.Equal(canBeDecided.Order(StringComparer.Ordinal), Ids(waiting).Order(StringComparer.Ordinal));
        Assert.All(waiting, item => Assert.Null(item["decision"]));

        foreach (var state in new[] { "Approved", "Rejected", "InformationRequested" })
        {
            var decided = await AllAsync(guest, Decisions, new() { ["state"] = state });
            Assert.Equal(
                files.Where(file => Text(file, "status") == state).Select(file => Text(file, "id")).Order(StringComparer.Ordinal),
                Ids(decided).Order(StringComparer.Ordinal));
            await CompareAsync(guest, Decisions, decided, "NewestFirst", new()
            {
                ["tier"] = (["Simplified", "Standard", "Enhanced"], (item, value) => Text(item, "tier") == value),
            }, new() { ["state"] = state });
            foreach (var item in decided)
            {
                var newest = await JsonAsync(await guest.GetAsync(Relative($"{Files}/{item["id"]}/decisions"), _cancellationToken));
                Assert.True(JsonNode.DeepEquals(newest["items"]![0], item["decision"]));
            }

            Assert.Equal(decided.Select(item => (DateTimeOffset)item["decision"]!["decidedAt"]!).OrderDescending(),
                decided.Select(item => (DateTimeOffset)item["decision"]!["decidedAt"]!));
        }

        // "By you", and never by whom.
        using var reviewer = Reviewer(factory);
        Assert.All(await AllAsync(reviewer, Decisions, new() { ["state"] = "Approved" }), item => Assert.True((bool)item["decision"]!["byYou"]!));
        Assert.All(await AllAsync(guest, Decisions, new() { ["state"] = "Approved" }), item => Assert.False((bool)item["decision"]!["byYou"]!));
    }

    /// <summary>Many files share a date, so pages end between equal ones. The dates are at and beside each border of a filter.</summary>
    [Fact]
    public async Task Reviews_EveryFilterOrderAndPage_GiveExactlyWhatMatches()
    {
        await using var factory = await SeededAsync();
        using var guest = factory.CreateClient().WithToken(TestTokens.Create());
        using var worker = factory.CreateClient().WithToken(TestTokens.Create("00000000-0000-4000-8000-0000000000aa", roles: ["Analyst"]));
        await Database.ExecuteAsync(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("veritier")!, """
            UPDATE customer_files AS file SET status = 'Approved', next_review_on = (now() AT TIME ZONE 'UTC')::date
                + (ARRAY[-400, -1, 0, 1, 89, 90, 91, 1000])[1 + numbered.number % 8]
            FROM (SELECT id, (row_number() OVER (ORDER BY id))::int AS number FROM customer_files WHERE tier IS NOT NULL) AS numbered
            WHERE file.id = numbered.id
            """);
        var approved = await AllAsync(guest, Reviews, []);
        Assert.Equal((await AllAsync(guest, Files, new() { ["status"] = "Approved" })).Count, approved.Count);
        foreach (var item in approved.Where((_, index) => index % 9 == 0))
        {
            var version = (int)(await JsonAsync(await guest.GetAsync(Relative($"{Files}/{item["id"]}"), _cancellationToken)))["version"]!;
            var reason = (int)item["daysUntilDue"]! <= 0 ? "Due" : "RequestedEarly";
            await AuditScene.SendAsync(worker, HttpMethod.Post, $"{Files}/{item["id"]}/reviews", new { version, reason }, 200);
        }

        var all = await AllAsync(guest, Reviews, []);

        Assert.Equal(Ids(approved), Ids(all));
        Assert.True(all.Count > 2 * 50, $"Only {all.Count} files.");
        Assert.Equal(all.Select(item => (Text(item, "dueOn"), Text(item, "id"))).Order(), all.Select(item => (Text(item, "dueOn"), Text(item, "id"))));
        Assert.Equal([-400, -1, 0, 1, 89, 90, 91, 1000], all.Select(item => (int)item["daysUntilDue"]!).Distinct());
        await CompareAsync(guest, Reviews, all, "OldestFirst", new()
        {
            ["status"] = (["Overdue", "Within90Days", "Later", "InReview"], (item, value) => value == (item["startedAt"] is not null
                ? "InReview" : (int)item["daysUntilDue"]! switch { <= 0 => "Overdue", <= 90 => "Within90Days", _ => "Later" })),
            ["tier"] = (["Simplified", "Standard", "Enhanced"], (item, value) => Text(item, "tier") == value),
        });

        // A cursor is a position, also for a file that is not there or in the other order.
        foreach (var cursor in new[] { $"0001-01-01_{Guid.Empty}", $"9999-12-31_{Guid.AllBitsSet}" })
        {
            var forward = await JsonAsync(await guest.GetAsync(Relative($"{Reviews}?after={cursor}"), _cancellationToken));
            var back = await JsonAsync(await guest.GetAsync(Relative($"{Reviews}?order=NewestFirst&after={cursor}"), _cancellationToken));
            Assert.NotEqual(forward["items"]!.AsArray().Count == 0, back["items"]!.AsArray().Count == 0);
            Assert.Null(forward["total"] ?? forward["nextDueOn"] ?? back["total"] ?? back["nextDueOn"]);
        }
    }

    [Theory]
    [InlineData("NewestFirst")]
    [InlineData("OldestFirst")]
    public async Task Search_FileCreatedWhileSomebodyPages_RepeatsAndSkipsNone(string order)
    {
        var database = await postgres.CreateDatabaseAsync();
        await using var factory = Factory(database);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"]));
        for (var index = 0; index < 120; index++)
        {
            await CreateAsync(client, index, index % 10 == 0 ? "Bestrane" : "Zórvan");
        }

        var seen = new List<string>();
        var totals = new List<int?>();
        string? next = null;
        do
        {
            var page = await SearchAsync(client, Files, new() { ["text"] = "test zor", ["order"] = order, ["after"] = next });
            seen.AddRange(page["items"]!.AsArray().Select(item => Text(item!, "id")!));
            totals.Add((int?)page["total"]);
            next = (string?)page["next"];
            await CreateAsync(client, 1000 + totals.Count, "Zorvan");
        }
        while (next is not null);

        Assert.Equal([108, null, null], totals);
        Assert.Equal(seen.Count, seen.Distinct().Count());
        var direction = order == "NewestFirst" ? "DESC" : "ASC";
        // Newest first ends with the files that were there; oldest first also reaches those that were added on the way.
        Assert.Equal(string.Join(',', seen), await Database.ScalarAsync<string>(database, $"""
            SELECT string_agg(id::text, ',' ORDER BY id {direction}) FROM (SELECT id FROM customer_files
            WHERE given_name IN ('Zórvan', 'Zorvan') ORDER BY id LIMIT {(order == "NewestFirst" ? 108 : 110)}) AS files
            """));
    }

    /// <summary>A cursor is a position, so a wrong mix gives the other side of it and never an error.</summary>
    [Fact]
    public async Task Cursor_OfAnotherOrderListOrNowhere_IsAPosition()
    {
        await using var factory = await SeededAsync();
        using var guest = factory.CreateClient().WithToken(TestTokens.Create());
        var newest = await AllAsync(guest, Files, []);
        var first = await JsonAsync(await guest.GetAsync(Relative(Files), _cancellationToken));
        var mixed = await AllAsync(guest, Files, new() { ["order"] = "OldestFirst", ["after"] = (string?)first["next"] });

        // The 49 files of the first page that are newer than its last one.
        Assert.Equal(Ids(newest).Take(49).Reverse(), Ids(mixed));
        foreach (var list in new[] { Files, Cases, Decisions, $"{Decisions}?state=Approved" })
        {
            // Decisions go by a time, and then by the id of the file.
            var time = list.StartsWith(Decisions, StringComparison.Ordinal) ? "2027-01-01T00:00:00.000000Z_" : "";
            foreach (var id in new[] { (string?)first["next"], Guid.Empty.ToString(), Guid.AllBitsSet.ToString() })
            {
                var cursor = time + id;
                foreach (var order in new[] { "NewestFirst", "OldestFirst" })
                {
                    var query = $"{list}{(list.Contains('?', StringComparison.Ordinal) ? '&' : '?')}order={order}&after={cursor}";
                    Assert.Null((await JsonAsync(await guest.GetAsync(Relative(query), _cancellationToken)))["total"]);
                }
            }
        }
    }

    [Theory]
    [InlineData(Files, "{ \"text\": \"z\" }", "text too_short")]
    [InlineData(Files, "{ \"text\": \"\", \"tier\": \"Quiladran\" }", "text too_short,tier invalid")]
    [InlineData(Files, "{ \"text\": \"%%\", \"order\": \"newestfirst\" }", "text invalid,order invalid")]
    [InlineData(Cases, "{ \"text\": \"..\", \"hits\": \"Weak\" }", "text invalid,hits invalid")]
    [InlineData(Decisions, "{ \"state\": \"Draft\" }", "state invalid")]
    [InlineData(Decisions, "{ \"ending\": \"Open\" }", "ending invalid")]
    [InlineData(Decisions, "{ \"after\": \"01990000-0000-7000-8000-000000000001\" }", "after invalid")]
    [InlineData(Decisions, "{ \"state\": \"Approved\", \"ending\": \"NoCase\" }", "ending invalid")]
    [InlineData(Reviews, "{ \"status\": \"Approved\", \"after\": \"01990000-0000-7000-8000-000000000001\" }", "status invalid,after invalid")]
    [InlineData(Reviews, "{ \"text\": \"z\", \"tier\": \"0\", \"after\": \"\" }", "text too_short,tier invalid,after invalid")]
    public async Task Search_InvalidCriteria_GetFieldCodesWithoutTheValues(string list, string body, string expected)
    {
        await using var factory = Factory(postgres.ConnectionString);
        using var guest = factory.CreateClient().WithToken(TestTokens.Create());
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await guest.PostAsync(Relative($"{list}/search"), content, _cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await JsonAsync(response, isSuccess: false);
        Assert.Equal("invalid_fields", (string?)problem["code"]);
        Assert.Equal(expected, string.Join(',', problem["errors"]!.AsArray().Select(error => $"{error!["field"]} {error["code"]}")));
        Assert.DoesNotContain("Quiladran", problem.ToJsonString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("", 200)]
    [InlineData("Analyst", 200)]
    [InlineData("Reviewer", 200)]
    [InlineData("Admin", 200)]
    public async Task Endpoints_EachRole_ReadAndSearch(string? roles, int expected)
    {
        await using var factory = Factory(await postgres.CreateDatabaseAsync());
        using var client = factory.CreateClient();
        if (roles is not null)
        {
            client.WithToken(TestTokens.Create(roles: roles.Split(',', StringSplitOptions.RemoveEmptyEntries)));
        }

        foreach (var list in new[] { Files, Cases, Decisions, Reviews })
        {
            using var read = await client.GetAsync(Relative(list), _cancellationToken);
            using var search = await client.PostAsJsonAsync($"{list}/search", new { text = "zorvan" }, _cancellationToken);
            Assert.Equal((expected, expected), ((int)read.StatusCode, (int)search.StatusCode));
            Assert.True(roles is null || (read.Headers.CacheControl!.NoStore && search.Headers.CacheControl!.NoStore));
        }

        using var old = await client.GetAsync(Relative($"{Files}/waiting"), _cancellationToken);
        Assert.Equal(roles is null ? 401 : 404, (int)old.StatusCode);
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    private static string? Text(JsonNode item, string name) => (string?)item[name];

    private static IEnumerable<string> Ids(IEnumerable<JsonNode> items) => items.Select(item => Text(item, "id")!);

    private static VeriTierDbContext Context(string connection) =>
        new(new DbContextOptionsBuilder<VeriTierDbContext>().UseNpgsql(connection).Options);

    private static ApiFactory Factory(string connection) =>
        new(connection, settings: new() { ["RateLimiting:SignedInPerMinute"] = "1000000" });

    private static HttpClient Reviewer(ApiFactory factory) =>
        factory.CreateClient().WithToken(TestTokens.Create("00000000-0000-4000-8000-0000000000ab", roles: ["Reviewer"]));

    /// <summary>The 200 demo files, with cases in each state and decisions of each kind.</summary>
    private async Task<ApiFactory> SeededAsync()
    {
        var factory = Factory(await postgres.CreateDatabaseAsync());
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        await AuditScene.SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition = "2026-12" }, 201);
        await using var log = new StringWriter();
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, log));

        using var worker = factory.CreateClient().WithToken(TestTokens.Create("00000000-0000-4000-8000-0000000000aa", roles: ["Analyst"]));
        var cases = await AllAsync(worker, Cases, []);
        foreach (var (item, index) in cases.Select((item, index) => (item, index)).Where(row => row.index % 4 != 0))
        {
            var path = $"{Cases}/{item["id"]}";
            await AuditScene.SendAsync(worker, HttpMethod.Post, $"{path}/start", new { version = 1 }, 200);
            if (index % 4 == 1)
            {
                continue;
            }

            var hits = (await JsonAsync(await worker.GetAsync(Relative(path), _cancellationToken)))["hits"]!.AsArray();
            // A false positive needs a reason that is true for the hit, so only a hit without the date is one here.
            var findings = hits.Select(hit => (bool)hit!["sameDateOfBirth"]! || hit["dateOfBirth"] is null
                ? new { reference = (string?)hit["reference"], finding = "Unclear", reason = (string?)null }
                : new { reference = (string?)hit["reference"], finding = "FalsePositive", reason = (string?)"DifferentDateOfBirth" }).ToArray();
            await AuditScene.SendAsync(worker, HttpMethod.Post, $"{path}/findings", new { version = 2, findings }, 200);
        }

        using var reviewer = Reviewer(factory);
        var waiting = await AllAsync(reviewer, Decisions, []);
        Assert.True(waiting.Select(item => Text(item, "caseOutcome")).Distinct().Count() == 3);
        foreach (var (item, index) in waiting.Select((item, index) => (item, index)).Where(row => row.index % 3 == 0))
        {
            var (kind, reason) = (index % 9) switch
            {
                0 => ("Approve", null),
                3 => ("Reject", "RiskTooHigh"),
                _ => ("RequestInformation", "Identity"),
            };
            var options = await JsonAsync(await reviewer.GetAsync(Relative($"{Files}/{item["id"]}/decision-options"), _cancellationToken));
            var statement = kind == "Approve" && (bool)options["options"]![0]!["needsStatement"]!;
            await AuditScene.SendAsync(
                reviewer, HttpMethod.Post, $"{Files}/{item["id"]}/decisions", new { version = 2, kind, reason, statement }, 200);
        }

        return factory;
    }

    private async Task CompareAsync(
        HttpClient client,
        string list,
        List<JsonNode> all,
        string defaultOrder,
        Dictionary<string, (string[] Values, Func<JsonNode, string, bool> Has)> filters,
        Dictionary<string, string?>? always = null)
    {
        Assert.NotEmpty(all);
        var choices = new List<Dictionary<string, string>> { new() };
        foreach (var (name, (values, _)) in filters)
        {
            choices.AddRange([.. choices.SelectMany(choice => values.Select(value => new Dictionary<string, string>(choice) { [name] = value }))]);
        }

        // Two starts of words of the first customer, turned round, and a text that nobody has.
        var name1 = $"{Text(all[0], "familyName")![..3]} {Text(all[0], "givenName")![..2]}";
        foreach (var choice in choices)
        {
            foreach (var text in new[] { null, name1, "zz zz" })
            {
                var expected = all.Where(item =>
                    choice.All(filter => filters[filter.Key].Has(item, filter.Value)) && (text is null || HasName(item, text))).ToList();
                Assert.True(choice.Count > 0 || text != name1 || expected.Count > 0);
                foreach (var order in new[] { null, "NewestFirst", "OldestFirst" })
                {
                    var body = new Dictionary<string, string?>(always ?? []) { ["text"] = text, ["order"] = order };
                    foreach (var (key, value) in choice)
                    {
                        body[key] = value;
                    }

                    var ids = Ids(expected);
                    Assert.Equal(order is null || order == defaultOrder ? ids : ids.Reverse(), Ids(await AllAsync(client, list, body)));
                }
            }
        }
    }

    private static bool HasName(JsonNode item, string text)
    {
        var words = NormalizedName.From($"{item["givenName"]} {item["familyName"]}").Tokens;
        return NormalizedName.From(text).Tokens.All(part => words.Any(word => word.StartsWith(part, StringComparison.Ordinal)));
    }

    /// <summary>Every page. The total of the first one must be what the pages give, unless it starts at a cursor.</summary>
    private async Task<List<JsonNode>> AllAsync(HttpClient client, string list, Dictionary<string, string?> criteria)
    {
        var items = new List<JsonNode>();
        int? total = null;
        var isFirst = !criteria.ContainsKey("after");
        var body = new Dictionary<string, string?>(criteria);
        do
        {
            var page = await SearchAsync(client, list, body);
            if (isFirst && items.Count == 0)
            {
                total = (int)page["total"]!;
            }
            else
            {
                Assert.Null(page["total"]);
            }

            items.AddRange(page["items"]!.AsArray().Select(item => item!));
            body["after"] = (string?)page["next"];
        }
        while (body["after"] is not null);

        Assert.True(total is null || total == items.Count, $"{list}: the total is {total}, and the pages have {items.Count}.");
        return items;
    }

    /// <summary>By the address when there is no text, as the pages do.</summary>
    private async Task<JsonObject> SearchAsync(HttpClient client, string list, Dictionary<string, string?> criteria)
    {
        var set = criteria.Where(item => item.Value is not null).ToDictionary(item => item.Key, item => item.Value);
        using var response = set.ContainsKey("text")
            ? await client.PostAsJsonAsync($"{list}/search", set, _cancellationToken)
            : await client.GetAsync(Relative($"{list}?{string.Join('&', set.Select(item => $"{item.Key}={item.Value}"))}"), _cancellationToken);
        return await JsonAsync(response);
    }

    private async Task<JsonObject> JsonAsync(HttpResponseMessage response, bool isSuccess = true)
    {
        var text = await response.Content.ReadAsStringAsync(_cancellationToken);
        Assert.True(response.IsSuccessStatusCode == isSuccess, $"{response.RequestMessage!.RequestUri}: {response.StatusCode} {text}");
        Assert.DoesNotContain("00000000-0000-4000-8000-0000000000a", text, StringComparison.Ordinal);
        return JsonNode.Parse(text)!.AsObject();
    }

    private async Task CreateAsync(HttpClient client, int number, string given)
    {
        using var response = await client.PostAsJsonAsync(Files, SyntheticFile.Body($"ZZ{number:000000}", givenName: given), _cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
