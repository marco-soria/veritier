using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Trace;
using VeriTier.Adapters.Persistence;
using VeriTier.Adapters.ScreeningLists;

namespace VeriTier.Api.IntegrationTests;

/// <summary>Sends synthetic personal values everywhere a caller can put them and looks for them in everything that leaves.</summary>
public sealed class PrivacyTests(PostgresFixture postgres)
{
    private static readonly string[] _personal =
        ["Zyxwina Testperson", "zyxwina.testperson@example.invalid", "ZZ-SYNTH-987654", "1901-02-03"];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Requests_WithPersonalValues_LeaveNoneInLogsTracesOrResponses()
    {
        using var output = new CapturedOutput();
        await using var factory = Factory(output);
        // Kestrel, because it is Kestrel that would log an exception thrown after the response started.
        factory.UseKestrel(0);
        using var client = factory.CreateClient();
        using var signedIn = factory.CreateClient().WithToken(TestTokens.Create(extraClaims: PersonalClaims()));

        // Accepted, refused by validation, refused by policy, unknown path and unhandled exception.
        await SendAsync(signedIn, HttpMethod.Get, "/api/v1/me", output);
        await SendAsync(client, HttpMethod.Get, "/api/v1/me", output);
        using var expired = factory.CreateClient().WithToken(
            TestTokens.Create(age: TimeSpan.FromHours(2), extraClaims: PersonalClaims()));
        await SendAsync(expired, HttpMethod.Get, "/api/v1/me", output);
        using var noScope = factory.CreateClient().WithToken(TestTokens.Create(scope: null, extraClaims: PersonalClaims()));
        await SendAsync(noScope, HttpMethod.Get, "/api/v1/me", output);
        await SendAsync(signedIn, HttpMethod.Post, "/api/v1/nothing", output);
        Assert.Equal(
            HttpStatusCode.InternalServerError, await SendAsync(signedIn, HttpMethod.Post, TestRoutes.Throw, output));
        await Assert.ThrowsAnyAsync<HttpRequestException>(
            () => SendAsync(signedIn, HttpMethod.Post, TestRoutes.ThrowLate, output));

        await factory.DisposeAsync();

        // Both exceptions were logged, by type, and requests were traced: the capture was not empty.
        Assert.Equal(2, output.Entries.Count(entry =>
            entry.StartsWith("log:", StringComparison.Ordinal) && entry.Contains("System.InvalidOperationException", StringComparison.Ordinal)));
        Assert.Contains(output.Entries, entry => entry.StartsWith("console:{", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.StartsWith("trace:", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(_personal));
    }

    [Fact]
    public async Task CustomerFiles_EveryOutcome_LeavesNoneOutsideSuccessBodies()
    {
        const string files = "/api/v1/customer-files";
        string[] personal = ["Zyxwina", "Testperson", "ZZ-SYNTH-987654", "ZZSYNTH987654", "1931-02-03", "RaceSynth", "ZZRACE987654"];
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using var factory = Factory(output, database);
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"], extraClaims: PersonalClaims()));

        var location = (await SendFileAsync(HttpMethod.Post, files, Body(), HttpStatusCode.Created)).Headers.Location!.ToString();
        await SendFileAsync(HttpMethod.Put, location, Body(version: 1), HttpStatusCode.OK);
        await SendFileAsync(HttpMethod.Get, location, null, HttpStatusCode.OK);
        await SendFileAsync(HttpMethod.Get, files, null, HttpStatusCode.OK);
        await SendFileAsync(HttpMethod.Put, location, Body(version: 1), HttpStatusCode.Conflict);
        await SendFileAsync(HttpMethod.Post, files, Body(), HttpStatusCode.Conflict);
        await Database.ExecuteAsync(database, "UPDATE customer_files SET status = 'Submitted'");
        await SendFileAsync(HttpMethod.Put, location, Body(version: 2), HttpStatusCode.Conflict);
        await SendFileAsync(HttpMethod.Post, files, Body(givenName: "Zyxwina 7"), HttpStatusCode.BadRequest);
        await SendFileAsync(HttpMethod.Post, files, Body()[..^1], HttpStatusCode.BadRequest);
        // The value where a boolean belongs, as a property name and as half of a surrogate pair.
        await SendFileAsync(HttpMethod.Post, files,
            Body().Replace("false", "\"Zyxwina\"", StringComparison.Ordinal), HttpStatusCode.BadRequest);
        await SendFileAsync(HttpMethod.Post, files, "{ \"Zyxwina\": \"Testperson\" }", HttpStatusCode.BadRequest);
        foreach (var escape in new[] { "\\ud800", "\\udc00" })
        {
            await SendFileAsync(HttpMethod.Post, files,
                Body().Replace("Zyxwina", $"Zyxwina{escape}", StringComparison.Ordinal), HttpStatusCode.BadRequest);
            await SendFileAsync(HttpMethod.Post, files,
                Body().Replace("Passport", escape, StringComparison.Ordinal), HttpStatusCode.BadRequest);
        }

        var race = Body("ZZ-RACE-987654", givenName: "RaceSynth");
        var raced = await Database.RaceAsync(database, UnitOfWork.AdvisoryLockKey,
            () => SendFileAsync(HttpMethod.Post, files, race, null), () => SendFileAsync(HttpMethod.Post, files, race, null));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], raced.Select(response => response.StatusCode).Order());

        await factory.DisposeAsync();

        // The refused race was logged and the requests were traced: the capture was not empty.
        Assert.Contains(output.Entries, entry =>
            entry.StartsWith("log:", StringComparison.Ordinal) && entry.Contains("23505", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.StartsWith("trace:", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(personal));

        // Every column of every table, as text and as the hexadecimal form of bytea.
        Assert.True(await AnyRowContainsAsync(database, "Testperson"));
        foreach (var number in new[] { "ZZ-SYNTH-987654", "ZZSYNTH987654", "ZZ-RACE-987654", "ZZRACE987654" })
        {
            Assert.False(await AnyRowContainsAsync(database, number));
            Assert.False(await AnyRowContainsAsync(database, Convert.ToHexString(Encoding.UTF8.GetBytes(number))));
        }

        static string Body(string number = "ZZ-SYNTH-987654", int? version = null, string givenName = "Zyxwina")
        {
            var body = SyntheticFile.Body(number, version, givenName);
            body["dateOfBirth"] = "1931-02-03";
            return body.ToJsonString();
        }

        async Task<HttpResponseMessage> SendFileAsync(HttpMethod method, string path, string? body, HttpStatusCode? expected)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            var response = await client.SendAsync(request, _cancellationToken);
            if (expected is not null)
            {
                Assert.Equal(expected, response.StatusCode);
            }

            // A success body holds what the caller may read; everything else must be clean.
            var text = response.IsSuccessStatusCode ? string.Empty : await response.Content.ReadAsStringAsync(_cancellationToken);
            output.Entries.Enqueue($"response:{response.Headers}{response.Content.Headers}{text}");
            return response;
        }
    }

    [Fact]
    public async Task ScreeningLists_PublishedReadAndRefused_LeaveNoListNameOutsideSuccessBodies()
    {
        const string lists = "/api/v1/screening-lists";
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using var factory = Factory(output, database);
        factory.UseKestrel(0);
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        var edition = (await new EmbeddedScreeningListSource().GetEditionsAsync(_cancellationToken))[0];
        var names = edition.Entries.SelectMany(entry => entry.OtherNames.Append(entry.Name)).ToArray();
        var body = $"{{ \"edition\": \"{edition.Edition}\" }}";

        // The first insert of the entries fails, after EF Core has seen every name.
        await SendAsync(HttpMethod.Get, $"{lists}/available", null, 200);
        await Database.ExecuteAsync(database, "ALTER TABLE screening_entries ADD CONSTRAINT synthetic_failure CHECK (kind = 'None')");
        await SendAsync(HttpMethod.Post, lists, body, 500);
        await Database.ExecuteAsync(database, "ALTER TABLE screening_entries DROP CONSTRAINT synthetic_failure");
        await SendAsync(HttpMethod.Post, lists, body, 201);
        await SendAsync(HttpMethod.Post, lists, body, 409);
        var id = await Database.ScalarAsync<Guid>(database, "SELECT id FROM screening_lists");
        await SendAsync(HttpMethod.Get, lists, null, 200);
        await SendAsync(HttpMethod.Get, $"{lists}/{id}/entries", null, 200);
        await SendAsync(HttpMethod.Get, $"{lists}/{id}/entries?after=PEP-0050", null, 200);
        // Names where a caller must not put them.
        await SendAsync(HttpMethod.Post, lists, $"{{ \"edition\": \"{names[0]}\" }}", 409);
        await SendAsync(HttpMethod.Post, lists, $"{{ \"edition\": [\"{names[0]}\"] }}", 400);

        await factory.DisposeAsync();

        Assert.True(await AnyRowContainsAsync(database, names[0]));
        Assert.Contains(output.Entries, entry => entry.StartsWith("trace:", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.Contains("INSERT INTO screening_entries", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(names));

        async Task SendAsync(HttpMethod method, string path, string? json, int expected)
        {
            using var request = new HttpRequestMessage(method, path);
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var response = await admin.SendAsync(request, _cancellationToken);
            Assert.Equal(expected, (int)response.StatusCode);
            var text = response.IsSuccessStatusCode ? string.Empty : await response.Content.ReadAsStringAsync(_cancellationToken);
            output.Entries.Enqueue($"response:{response.Headers}{response.Content.Headers}{text}");
        }
    }

    [Fact]
    public async Task Submissions_HitsAndRefusals_LeaveNoNameOutsideSuccessBodies()
    {
        const string files = "/api/v1/customer-files";
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using var factory = Factory(output, database);
        factory.UseKestrel(0);
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        using var analyst = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"], extraClaims: PersonalClaims()));
        // Invented names of the edition: a strong hit and a weak one through another name.
        string[] personal = ["Velumeplo", "Oskustra", "Quiladran", "Quileriquist", "Wexustra", "1964-05-28", "1931-02-03",
            "Blorihask", "Jaskihask", "1971-09-14"];

        var strong = await CreateAsync("Velumeplo", "Oskustra", "1964-05-28", "ZZ000001");
        var weak = await CreateAsync("Quiladran", "Wexustra-Besomiro", "1931-02-03", "ZZ000002");
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/submission", "{ \"version\": 1 }", 409);
        await SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", "{ \"edition\": \"2026-12\" }", 201);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/submission", "{ \"version\": 2 }", 409);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/submission", "{ }", 400);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/submission", "{ \"version\": \"Velumeplo\" }", 400);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{Guid.CreateVersion7()}/submission", "{ \"version\": 1 }", 404);
        await SendAsync(admin, HttpMethod.Post, $"{files}/{strong}/submission", "{ \"version\": 1 }", 403);
        await SendAsync(analyst, HttpMethod.Get, $"{files}/{strong}/assessment", null, 404);
        // The insert of the hits fails, after EF Core has seen the file.
        await Database.ExecuteAsync(
            database, "ALTER TABLE screening_run_hits ADD CONSTRAINT synthetic_failure CHECK (reference = 'NONE') NOT VALID");
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/submission", "{ \"version\": 1 }", 500);
        await Database.ExecuteAsync(database, "ALTER TABLE screening_run_hits DROP CONSTRAINT synthetic_failure");
        foreach (var id in new[] { strong, weak })
        {
            await SendAsync(analyst, HttpMethod.Post, $"{files}/{id}/submission", "{ \"version\": 1 }", 200);
            await SendAsync(analyst, HttpMethod.Post, $"{files}/{id}/submission", "{ \"version\": 2 }", 409);
            await SendAsync(analyst, HttpMethod.Get, $"{files}/{id}/assessment", null, 200);
        }

        // Their cases: read, refused with a name where it does not belong, and finished.
        const string cases = "/api/v1/cases";
        await SendAsync(admin, HttpMethod.Get, cases, null, 200);
        foreach (var id in new[] { strong, weak })
        {
            await SendAsync(analyst, HttpMethod.Get, $"{files}/{id}/case", null, 200);
            var reviewCase = await Database.ScalarAsync<Guid>(database, $"SELECT id FROM review_cases WHERE customer_file_id = '{id}'");
            var references = await Database.ScalarAsync<string>(database, $"""
                SELECT string_agg('"' || reference || '"', ',') FROM screening_run_hits JOIN screening_runs ON id = screening_run_id
                WHERE customer_file_id = '{id}'
                """);
            await SendAsync(analyst, HttpMethod.Post, $"{cases}/{reviewCase}/start", "{ \"version\": 1 }", 200);
            await SendAsync(analyst, HttpMethod.Post, $"{cases}/{reviewCase}/findings",
                "{ \"version\": 2, \"findings\": [{ \"reference\": \"Velumeplo\", \"finding\": \"Oskustra\", \"reason\": \"Quiladran\" }] }", 400);
            await SendAsync(analyst, HttpMethod.Post, $"{cases}/{reviewCase}/findings",
                "{ \"version\": 2, \"findings\": [{ \"reference\": \"Velumeplo\", \"finding\": \"Unclear\" }] }", 400);
            var findings = string.Join(',', references.Split(',').Select(reference =>
                $"{{ \"reference\": {reference}, \"finding\": \"Unclear\" }}"));
            await SendAsync(analyst, HttpMethod.Post, $"{cases}/{reviewCase}/findings", $"{{ \"version\": 2, \"findings\": [{findings}] }}", 200);
            await SendAsync(analyst, HttpMethod.Get, $"{cases}/{reviewCase}", null, 200);
        }

        await SendAsync(admin, HttpMethod.Get, $"{cases}?status=Velumeplo", null, 400);

        // The decisions: read, refused with a name where it does not belong, and one of each kind that sends back and approves.
        using var reviewer = factory.CreateClient().WithToken(TestTokens.Create(
            "00000000-0000-4000-8000-0000000000ab", roles: ["Reviewer"], extraClaims: PersonalClaims()));
        await SendAsync(admin, HttpMethod.Get, "/api/v1/decisions", null, 200);
        await SendAsync(admin, HttpMethod.Get, "/api/v1/decisions?tier=Velumeplo", null, 400);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/decisions", "{ \"version\": 2, \"kind\": \"Approve\" }", 403);
        await SendAsync(reviewer, HttpMethod.Post, $"{files}/{strong}/decisions",
            "{ \"version\": 2, \"kind\": \"Velumeplo\", \"reason\": \"Oskustra\" }", 400);
        await SendAsync(reviewer, HttpMethod.Post, $"{files}/{strong}/decisions", "{ \"statement\": \"Velumeplo\" }", 400);
        await SendAsync(reviewer, HttpMethod.Post, $"{files}/{strong}/decisions",
            "{ \"version\": 2, \"kind\": \"Approve\", \"statement\": true }", 200);
        await SendAsync(reviewer, HttpMethod.Post, $"{files}/{weak}/decisions",
            "{ \"version\": 2, \"kind\": \"RequestInformation\", \"reason\": \"Identity\" }", 200);
        foreach (var id in new[] { strong, weak })
        {
            await SendAsync(reviewer, HttpMethod.Get, $"{files}/{id}/decision-options", null, 200);
            await SendAsync(reviewer, HttpMethod.Get, $"{files}/{id}/decisions", null, 200);
        }

        // Another approved one, which the next edition has a new entry for. The insert of its hit fails first.
        const string screening = "/api/v1/reviews/screening";
        var found = await CreateAsync("Blorihask", "Jaskihask", "1960-06-22", "ZZ000003");
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{found}/submission", "{ \"version\": 1 }", 200);
        await SendAsync(reviewer, HttpMethod.Post, $"{files}/{found}/decisions", "{ \"version\": 2, \"kind\": \"Approve\" }", 200);
        await SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", "{ \"edition\": \"2026-12-24\" }", 201);
        await SendAsync(analyst, HttpMethod.Post, screening, "{ \"listNumber\": \"Blorihask\" }", 400);
        await SendAsync(analyst, HttpMethod.Post, screening, "{ \"listNumber\": 1 }", 409);
        await Database.ExecuteAsync(
            database, "ALTER TABLE file_comparison_hits ADD CONSTRAINT synthetic_failure CHECK (reference = 'NONE') NOT VALID");
        await SendAsync(analyst, HttpMethod.Post, screening, "{ \"listNumber\": 2 }", 500);
        await Database.ExecuteAsync(database, "ALTER TABLE file_comparison_hits DROP CONSTRAINT synthetic_failure");
        await SendAsync(analyst, HttpMethod.Post, screening, "{ \"listNumber\": 2 }", 200);
        await SendAsync(admin, HttpMethod.Get, screening, null, 200);
        await SendAsync(admin, HttpMethod.Get, "/api/v1/reviews?status=NewHits", null, 200);
        await SendAsync(analyst, HttpMethod.Get, $"{files}/{found}/review-options", null, 200);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{found}/reviews", "{ \"version\": 3, \"reason\": \"Due\" }", 400);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{found}/reviews", "{ \"version\": 3, \"reason\": \"NewScreeningList\" }", 200);

        // The review of the approved one, then edited and submitted again.
        await SendAsync(admin, HttpMethod.Get, "/api/v1/reviews", null, 200);
        await SendAsync(admin, HttpMethod.Get, "/api/v1/reviews?tier=Velumeplo&after=Oskustra", null, 400);
        await SendAsync(admin, HttpMethod.Post, $"{files}/{strong}/reviews", "{ \"version\": 3, \"reason\": \"Velumeplo\" }", 403);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/reviews", "{ \"version\": 3, \"reason\": \"Velumeplo\" }", 400);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/reviews", "{ \"version\": \"Velumeplo\" }", 400);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/reviews", "{ \"version\": 3, \"reason\": \"RequestedEarly\" }", 200);
        await SendAsync(analyst, HttpMethod.Get, $"{files}/{strong}/review-options", null, 200);
        await SendAsync(analyst, HttpMethod.Post, $"{files}/{strong}/submission", "{ \"version\": 4 }", 200);

        await using (var printed = new StringWriter())
        {
            Assert.Equal(0, await OpenCasesCommand.RunAsync(factory.Services, dryRun: false, printed));
            output.Entries.Enqueue($"command:{printed}");
        }

        await factory.DisposeAsync();

        Assert.Equal("t,t", await Database.ScalarAsync<string>(database,
            "SELECT concat_ws(',', bool_or(same_date_of_birth OR same_nationality), bool_or(NOT (same_date_of_birth OR same_nationality))) "
            + "FROM screening_run_hits"));
        Assert.Contains(output.Entries, entry => entry.Contains("INSERT INTO screening_run_hits", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.Contains("INSERT INTO file_comparison_hits", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.StartsWith("trace:", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(personal));

        // What explains the result, and the audit trail, hold no name, date of birth or document.
        foreach (var table in new[] { "screening_runs", "screening_run_hits", "risk_assessments", "risk_contributions", "review_cases", "review_case_findings", "customer_file_decisions", "file_reviews",
            "file_comparisons", "file_comparison_hits", "audit_entries" })
        {
            foreach (var value in personal.Append("ZZ000001"))
            {
                Assert.False(await Database.ScalarAsync<bool>(
                    database, $"SELECT EXISTS (SELECT 1 FROM {table} AS stored WHERE stored::text ILIKE '%{value}%')"));
            }
        }

        async Task<Guid> CreateAsync(string given, string family, string born, string number)
        {
            var body = SyntheticFile.Body(number, givenName: given);
            body["familyName"] = family;
            body["dateOfBirth"] = born;
            using var response = await analyst.PostAsJsonAsync(files, body, _cancellationToken);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>(_cancellationToken))!["id"]!.GetValue<Guid>();
        }

        async Task SendAsync(HttpClient client, HttpMethod method, string path, string? json, int expected)
        {
            using var request = new HttpRequestMessage(method, path);
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, _cancellationToken);
            Assert.Equal(expected, (int)response.StatusCode);
            var text = response.IsSuccessStatusCode ? string.Empty : await response.Content.ReadAsStringAsync(_cancellationToken);
            output.Entries.Enqueue($"response:{response.Headers}{response.Content.Headers}{text}");
        }
    }

    /// <summary>The text of a search is a name. Here it is one that no file has, so nothing at all may hold it.</summary>
    [Fact]
    public async Task Searches_EveryOutcome_LeaveTheTextNowhere()
    {
        string[] lists = ["/api/v1/customer-files/search", "/api/v1/cases/search", "/api/v1/decisions/search", "/api/v1/reviews/search"];
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using var factory = Factory(output, database);
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(extraClaims: PersonalClaims()));

        foreach (var list in lists)
        {
            await SearchAsync(list, "{ \"text\": \"Quiladran\" }", 200);
            await SearchAsync(list, "{ \"text\": \"Quiladran\\u0000\" }", 400);
            await SearchAsync(list, "{ \"text\": \"Quiladran\\ud800\" }", 400);
            await SearchAsync(list, $"{{ \"text\": \"{string.Concat(Enumerable.Repeat("Quiladran", 12))}\" }}", 400);
            await SearchAsync(list, "{ \"text\": [\"Quiladran\"] }", 400);
            await SearchAsync(list, "{ \"text\": \"Quiladran\", \"order\": \"Quiladran\", \"tier\": \"Quiladran\" }", 400);
            await SearchAsync(list, "{ \"text\": \"Quiladran\", \"after\": \"Quiladran\" }", 400);
            await SearchAsync(list, "{ \"text\": \"Quiladran\"", 400);
        }

        // Cancelled by the browser while the statement waits.
        await using (var holder = await Database.OpenAsync(database))
        {
            await using var transaction = await holder.BeginTransactionAsync(_cancellationToken);
            await using var hold = new Npgsql.NpgsqlCommand("LOCK TABLE customer_files IN ACCESS EXCLUSIVE MODE", holder, transaction);
            await hold.ExecuteNonQueryAsync(_cancellationToken);
            foreach (var list in lists)
            {
                using var leaving = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken);
                var running = client.PostAsync(new Uri(list, UriKind.Relative), Json("{ \"text\": \"Quiladran\" }"), leaving.Token);
                await WaitingAsync(1);
                await leaving.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
                await WaitingAsync(0);
            }
        }

        // Refused by the database, and then without one.
        await Database.ExecuteAsync(database, "ALTER TABLE customer_files RENAME COLUMN given_name TO other_name");
        foreach (var list in lists)
        {
            await SearchAsync(list, "{ \"text\": \"Quiladran\" }", 500);
        }

        await Database.ExecuteAsync(
            postgres.ConnectionString, $"DROP DATABASE {new Npgsql.NpgsqlConnectionStringBuilder(database).Database} WITH (FORCE)");
        foreach (var list in lists)
        {
            // The connections that were open were ended, which is an outage. That the database does not exist is a fault.
            await SearchAsync(list, "{ \"text\": \"Quiladran\" }", 500, 503);
        }

        await factory.DisposeAsync();

        Assert.Contains(output.Entries, entry =>
            entry.StartsWith("log:", StringComparison.Ordinal) && entry.Contains("regexp_split_to_table", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry =>
            entry.StartsWith("trace:", StringComparison.Ordinal) && entry.Contains("/search", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(["Quiladran"]));

        static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

        async Task SearchAsync(string path, string body, params int[] expected)
        {
            using var response = await client.PostAsync(new Uri(path, UriKind.Relative), Json(body), _cancellationToken);
            Assert.Contains((int)response.StatusCode, expected);
            output.Entries.Enqueue(
                $"response:{response.Headers}{response.Content.Headers}{await response.Content.ReadAsStringAsync(_cancellationToken)}");
        }

        async Task WaitingAsync(long count)
        {
            while (await Database.ScalarAsync<long>(
                database, "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'") != count)
            {
                await Task.Delay(20, _cancellationToken);
            }
        }
    }

    /// <summary>Somebody wrote a name where a closed list belongs. EF Core would repeat it in the log when it cannot convert it.</summary>
    [Fact]
    public async Task Audit_PersonalValuesInTheWrongColumns_LeaveNoneInLogsOrAnswers()
    {
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using var factory = Factory(output, database);
        factory.UseKestrel(0);
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin", "Analyst"], extraClaims: PersonalClaims()));
        await AuditScene.SendAsync(admin, HttpMethod.Post, "/api/v1/screening-lists", new { edition = "2026-12" }, 201);
        var file = (string?)(await AuditScene.SendAsync(admin, HttpMethod.Post, AuditScene.Files, AuditScene.Body("ZZ000001"), 201))["id"];
        await AuditScene.SendAsync(admin, HttpMethod.Post, $"{AuditScene.Files}/{file}/submission", new { version = 1 }, 200);
        await Database.ExecuteAsync(database, """
            SET session_replication_role = replica;
            UPDATE customer_files SET status = 'Quiladran', occupation = 'Quiladran', nationality = 'QX';
            UPDATE risk_assessments SET tier = 'Quiladran', rules = '{Quiladran}';
            UPDATE risk_contributions SET factor = 'Quiladran', value = 'Quiladran';
            UPDATE review_cases SET status = 'Quiladran';
            UPDATE audit_entries SET action = 'Quiladran', state_after = 'Quiladran', state_before = 'Quiladran', entity_type = 'Quiladran',
                actor_roles = 'Quiladran' WHERE sequence > 1
            """);

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, "/api/v1/audit/check", null),
            (HttpMethod.Post, "/api/v1/audit/check", new { sequence = 1, hash = "Quiladran" }),
            (HttpMethod.Post, "/api/v1/audit/check", new { sequence = "Quiladran" }),
            (HttpMethod.Get, "/api/v1/audit/entries", null),
            (HttpMethod.Get, $"{AuditScene.Files}/{file}/timeline", null),
        })
        {
            using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
            using var response = await admin.SendAsync(request, _cancellationToken);
            Assert.True((int)response.StatusCode is 200 or 400, $"{path}: {response.StatusCode}");
            output.Entries.Enqueue($"response:{response.Headers}{await response.Content.ReadAsStringAsync(_cancellationToken)}");
        }

        await factory.DisposeAsync();

        Assert.Contains(output.Entries, entry => entry.Contains("unreadable_value", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.StartsWith("trace:", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(["Quiladran", "Wexustra", "QX", "1990-02-03", "ZZ000001"]));
    }

    /// <summary>Closed, erased, refused because of a value in the wrong column, and a cleanup that PostgreSQL does not allow.</summary>
    [Fact]
    public async Task Retention_ErasedRefusedAndNotCleaned_LeavesNoValueInLogsTracesOrAnswers()
    {
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using (var world = new RetentionWorld(database, Capture))
        {
            await world.PublishAsync("first");
            var file = await world.ApprovedWithHitAsync("QK73194628");
            Keep(await RetentionWorld.CloseAsync(world.Analyst, file, 3, "Quiladran", 400));
            await RetentionWorld.CloseAsync(world.Analyst, file, 3);
            Keep(await RetentionWorld.CloseAsync(world.Analyst, file, 4, expected: 409));
            var changed = await world.CreateAsync("Quiladran", "Wexustra");
            await Database.ExecuteAsync(database, $"""
                UPDATE customer_files SET occupation = 'Quiladran' WHERE id = '{changed}'
                """);
            world.Clock.Advance(TimeSpan.FromDays(31));
            Keep(await RetentionWorld.PostAsync(world.Admin, "/api/v1/retention/erasures", new { after = "Quiladran" }, 400));
            Keep(await RetentionWorld.PostAsync(world.Admin, $"/api/v1/customer-files/{changed}/erasure", new { version = 1 }, 409));
            var run = await RetentionWorld.PostAsync(world.Admin, "/api/v1/retention/erasures", new { });
            Assert.Equal((1, 1), ((int)run["erased"]!, run["refused"]!.AsArray().Count));
            Keep(run);
            Keep(await AuditScene.SendAsync(world.Admin, HttpMethod.Get, "/api/v1/retention", null, 200));
            Keep(await world.FileAsync(file));
            Keep(await world.GetAsync($"{RetentionWorld.Files}/{file}/timeline"));
        }

        // As if the last cleanup had not finished. The role is not the owner of the tables.
        var role = $"app_{Guid.NewGuid():N}";
        await Database.ExecuteAsync(database, $"""
            UPDATE file_erasures SET erased_at = now() + interval '1 day';
            CREATE ROLE {role} LOGIN PASSWORD 'synthetic'; GRANT ALL ON SCHEMA public TO {role};
            GRANT ALL ON ALL TABLES IN SCHEMA public TO {role}; REVOKE MAINTAIN ON ALL TABLES IN SCHEMA public FROM {role}
            """);
        var limited = new NpgsqlConnectionStringBuilder(database) { Username = role, Password = "synthetic" }.ConnectionString;
        await using (var world = new RetentionWorld(limited, Capture))
        {
            var run = await RetentionWorld.PostAsync(world.Admin, "/api/v1/retention/erasures", new { });
            Assert.True((bool)run["isCleanupPending"]!);
        }

        Assert.Contains(output.Entries, entry => entry.Contains("The cleanup after an erasure did not finish (", StringComparison.Ordinal));
        Assert.Contains(output.Entries, entry => entry.StartsWith("trace:", StringComparison.Ordinal));
        Assert.Empty(output.Leaks(["Quiladran", "Wexustra", "QK73194628", "1990-02-03", "K-7731"]));

        void Capture(IServiceCollection services)
        {
            services.AddSingleton<ILoggerProvider>(provider => output.Attach(provider));
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(new TraceCapture(output)));
        }

        void Keep(JsonObject answer) => output.Entries.Enqueue($"response:{answer.ToJsonString()}");
    }

    [Fact]
    public async Task Seed_CompleteStoppedAndRefused_LeavesNoCustomerInItsOutputOrLogs()
    {
        var database = await postgres.CreateDatabaseAsync();
        using var output = new CapturedOutput();
        await using var written = new StringWriter();
        await using var factory = Factory(output, database);
        using var admin = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Admin"]));
        Assert.Equal(SeedCommand.Incomplete, await SeedCommand.RunAsync(factory.Services, dryRun: false, written));
        using (var published = await admin.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        // The insert of a hit fails, after EF Core has seen the file.
        await Database.ExecuteAsync(
            database, "ALTER TABLE screening_run_hits ADD CONSTRAINT synthetic_failure CHECK (reference = 'NONE') NOT VALID");
        Assert.Equal(SeedCommand.Incomplete, await SeedCommand.RunAsync(factory.Services, dryRun: false, written));
        await Database.ExecuteAsync(database, "ALTER TABLE screening_run_hits DROP CONSTRAINT synthetic_failure");
        // Another customer has the document of a draft that the stopped run left.
        await Database.ExecuteAsync(
            database, "UPDATE customer_files SET given_name = 'Zyxwina' WHERE id = (SELECT max(id::text)::uuid FROM customer_files WHERE status = 'Draft')");
        Assert.Equal(SeedCommand.Incomplete, await SeedCommand.RunAsync(factory.Services, dryRun: false, written));
        await factory.DisposeAsync();

        output.Entries.Enqueue($"written:{written}");
        Assert.Contains("Refused: no screening list", written.ToString(), StringComparison.Ordinal);
        Assert.Contains("Stopped by an unexpected", written.ToString(), StringComparison.Ordinal);
        Assert.Contains("Left alone", written.ToString(), StringComparison.Ordinal);
        Assert.Contains(output.Entries, entry => entry.Contains("INSERT INTO screening_run_hits", StringComparison.Ordinal));
        var personal = (await Database.ScalarAsync<string>(database,
            "SELECT string_agg(concat_ws('|', given_name, family_name, date_of_birth), '|') FROM customer_files")).Split('|');
        Assert.Empty(output.Leaks([.. personal.Distinct(), "DEMO0"]));
    }

    [Fact]
    public async Task Detector_ValueLoggedOnPurpose_IsFound()
    {
        using var output = new CapturedOutput();
        await using var factory = Factory(output);
        using var client = factory.CreateClient().WithToken(TestTokens.Create());

        await SendAsync(client, HttpMethod.Post, TestRoutes.Log, output);

        var leaks = output.Leaks(_personal);
        Assert.Contains(leaks, entry => entry.StartsWith("log:", StringComparison.Ordinal));
        Assert.Contains(leaks, entry => entry.StartsWith("console:", StringComparison.Ordinal));
    }

    private static Dictionary<string, object> PersonalClaims() => new()
    {
        ["name"] = _personal[0],
        ["email"] = _personal[1],
        ["document_number"] = _personal[2],
        ["birthdate"] = _personal[3],
    };

    private static async Task<bool> AnyRowContainsAsync(string database, string value)
    {
        var tables = (await Database.ScalarAsync<string>(database,
            "SELECT string_agg(format('%I', table_name), ' ') FROM information_schema.tables WHERE table_schema = 'public'")).Split(' ');
        Assert.Contains("customer_files", tables);
        foreach (var table in tables)
        {
            if (await Database.ScalarAsync<bool>(
                database, $"SELECT EXISTS (SELECT 1 FROM {table} AS stored WHERE stored::text ILIKE '%{value}%')"))
            {
                return true;
            }
        }

        return false;
    }

    [Theory]
    [InlineData(nameof(LineState.Cut))]
    [InlineData(nameof(LineState.Starting))]
    [InlineData(nameof(LineState.LosesCommit))]
    public async Task Outage_EveryRequest_LeavesOneLineWithoutValuesOrConnectionDetails(string state)
    {
        const string files = "/api/v1/customer-files";
        await using var line = new DatabaseLine(await postgres.CreateDatabaseAsync());
        var connection = new NpgsqlConnectionStringBuilder(line.ConnectionString);
        using var output = new CapturedOutput();
        await using var factory = Factory(output, line.ConnectionString);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst"]));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri(files, UriKind.Relative), _cancellationToken)).StatusCode);
        output.Entries.Clear();
        line.Set(Enum.Parse<LineState>(state));

        using var response = await client.PostAsJsonAsync(files, SyntheticFile.Body("ZZ-SYNTH-987654"), _cancellationToken);
        output.Entries.Enqueue($"response:{response.Headers}{await response.Content.ReadAsStringAsync(_cancellationToken)}");
        // Its trace ends after the answer.
        await factory.DisposeAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var written = Assert.Single(output.Entries, entry => entry.StartsWith("console:{", StringComparison.Ordinal)
            && !entry.Contains("Microsoft.Hosting.Lifetime", StringComparison.Ordinal));
        Assert.Contains("The database is not available", written, StringComparison.Ordinal);
        Assert.Empty(output.Leaks(["Zyxwina", "Testperson", "ZZ-SYNTH-987654", connection.Database!]));
        Assert.DoesNotContain(output.Entries, entry =>
            entry.Contains($"127.0.0.1:{connection.Port}", StringComparison.Ordinal)
            || entry.Contains("tcp://", StringComparison.Ordinal) || entry.Contains("INSERT", StringComparison.Ordinal));
    }

    private ApiFactory Factory(CapturedOutput output, string? database = null) => new(database ?? postgres.ConnectionString)
    {
        ConfigureServices = services =>
        {
            services.AddSingleton<ILoggerProvider>(provider => output.Attach(provider));
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(new TraceCapture(output)));
        },
    };

    private async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path, CapturedOutput output)
    {
        var query = string.Join('&', _personal.Select((value, index) => $"q{index}={Uri.EscapeDataString(value)}"));
        using var request = new HttpRequestMessage(method, $"{path}?{query}");
        for (var index = 0; index < _personal.Length; index++)
        {
            request.Headers.TryAddWithoutValidation($"X-Synthetic-{index}", _personal[index]);
        }

        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(PersonalClaims());
        }

        using var response = await client.SendAsync(request, _cancellationToken);
        output.Entries.Enqueue($"response:{response.Headers}{await response.Content.ReadAsStringAsync(_cancellationToken)}");
        return response.StatusCode;
    }

    /// <summary>Every log entry as written, the same entry as the configured console formatter prints it, and trace tags.</summary>
    private sealed class CapturedOutput : ILoggerProvider
    {
        private ConsoleFormatter? _formatter;

        public ConcurrentQueue<string> Entries { get; } = new();

        public CapturedOutput Attach(IServiceProvider services)
        {
            var name = services.GetRequiredService<IOptions<ConsoleLoggerOptions>>().Value.FormatterName;
            _formatter = services.GetServices<ConsoleFormatter>().Single(formatter => formatter.Name == name);
            return this;
        }

        public string[] Leaks(string[] values)
        {
            SearchedValue.AssertNotByChance(values);
            return [.. Entries.Where(entry => values.Any(value =>
                entry.Contains(value, StringComparison.OrdinalIgnoreCase)
                || entry.Contains(Uri.EscapeDataString(value), StringComparison.OrdinalIgnoreCase)))];
        }

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(CapturedOutput output, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                output.Entries.Enqueue($"log:{category} {formatter(state, exception)} {exception}");
                using var console = new StringWriter();
                output._formatter!.Write(
                    new LogEntry<TState>(logLevel, category, eventId, state, exception, formatter), null, console);
                output.Entries.Enqueue($"console:{console}");
            }
        }
    }

    private sealed class TraceCapture(CapturedOutput output) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data)
        {
            var tags = data.TagObjects.Concat(data.Events.SelectMany(item => item.Tags)).Concat(data.Baggage.Select(
                item => new KeyValuePair<string, object?>(item.Key, item.Value)));
            output.Entries.Enqueue(
                $"trace:{data.DisplayName} {data.StatusDescription} {string.Join(' ', tags.Select(tag => $"{tag.Key}={tag.Value}"))}");
        }
    }
}
