using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using VeriTier.Adapters.Persistence;

namespace VeriTier.Api.IntegrationTests;

/// <summary>
/// Times on a seeded database, for baseline section 5, VT-R-014 and ADR-0019. Not a check, so a normal run leaves it out:
/// <c>dotnet test --project tests/VeriTier.Api.IntegrationTests -c Release --explicit only --output Detailed</c>.
/// </summary>
public sealed class SeededMeasurement(PostgresFixture postgres, ITestOutputHelper output)
{
    private const string Files = "/api/v1/customer-files";

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task SeededDatabase_ListAndWrites_Percentiles()
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(connection, settings: new() { ["RateLimiting:SignedInPerMinute"] = "1000000" });
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Admin"]));
        using (var published = await client.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        await using var log = new StringWriter();
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, log));
        output.WriteLine(log.ToString());

        foreach (var query in new[] { "", "?status=Draft", "?status=Submitted", "?tier=Simplified", "?tier=Standard", "?tier=Enhanced", "?status=Submitted&tier=Enhanced" })
        {
            await MeasureAsync("warm-up", 50, 1, _ => client.GetAsync(new Uri(Files + query, UriKind.Relative), _cancellationToken), HttpStatusCode.OK);
            await MeasureAsync($"list {query}", 500, 1, _ => client.GetAsync(new Uri(Files + query, UriKind.Relative), _cancellationToken), HttpStatusCode.OK);
        }

        foreach (var atOnce in new[] { 1, 10 })
        {
            await MeasureAsync(
                $"create, {atOnce} at once",
                300,
                atOnce,
                index => client.PostAsJsonAsync(Files, SyntheticFile.Body($"ZZ{atOnce:00}{index:000000}"), _cancellationToken),
                HttpStatusCode.Created);
        }

        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>The numbers of ADR-0019: each list with 20,000 files, with a name, filters and the total, and without.</summary>
    [Fact(Explicit = true)]
    public async Task HundredTimesTheSeededFiles_Lists_Percentiles()
    {
        await MeasureListsAsync(decide: false,
        [
            ("/api/v1/customer-files", "", new() { ["status"] = "Submitted", ["tier"] = "Standard" }),
            ("/api/v1/cases", "", new() { ["status"] = "Open", ["tier"] = "Standard", ["hits"] = "OnlyWeak" }),
            ("/api/v1/decisions", "", new() { ["tier"] = "Simplified", ["ending"] = "NoCase" }),
        ]);
    }

    /// <summary>The same for files with a decision. The seed command writes none, so the files without a case get one first.</summary>
    [Fact(Explicit = true)]
    public async Task HundredTimesTheSeededFiles_DecidedFiles_Percentiles()
    {
        await MeasureListsAsync(decide: true,
        [
            ("/api/v1/decisions", "Approved", new() { ["tier"] = "Simplified" }),
            ("/api/v1/decisions", "Rejected", new() { ["tier"] = "Simplified" }),
            ("/api/v1/decisions", "InformationRequested", new() { ["tier"] = "Simplified" }),
        ]);
    }

    /// <summary>
    /// The queue of ADR-0020 at its largest: every submitted file is approved, with dates from 100 days ago to almost three years
    /// ahead, and one in 20 is in review.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task HundredTimesTheSeededFiles_Reviews_Percentiles()
    {
        await MeasureListsAsync(decide: false,
        [
            ("/api/v1/reviews", "", new() { ["status"] = "Overdue", ["tier"] = "Standard" }),
            ("/api/v1/reviews", "", new() { ["status"] = "Later", ["order"] = "NewestFirst" }),
        ], """
            WITH numbered AS (SELECT id, (row_number() OVER (ORDER BY md5(id::text)))::int AS number FROM customer_files WHERE tier IS NOT NULL)
            UPDATE customer_files AS file SET next_review_on = (now() AT TIME ZONE 'UTC')::date - 100 + number % 1095,
                status = CASE WHEN number % 20 = 0 THEN 'InReview' ELSE 'Approved' END
            FROM numbered WHERE file.id = numbered.id;
            INSERT INTO file_reviews (id, customer_file_id, risk_assessment_id, reason, due_on, started_by, started_at)
            SELECT gen_random_uuid(), file.id, assessment.id, 'RequestedEarly', file.next_review_on, gen_random_uuid(), now()
            FROM customer_files AS file JOIN risk_assessments AS assessment ON assessment.customer_file_id = file.id
            WHERE file.status = 'InReview';
            """);
    }

    /// <summary>
    /// The numbers of ADR-0021: every submitted file is approved, and all of them are compared with the next edition. "Reviews" sends
    /// its two requests together, as the page does.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task HundredTimesTheSeededFiles_Comparison_TimesAndLock()
    {
        var connection = await postgres.CreateDatabaseAsync();
        var locks = new LockTimes();
        await using var factory = new ApiFactory(connection, settings: new() { ["RateLimiting:SignedInPerMinute"] = "1000000" })
        {
            ConfigureServices = services => services.ConfigureDbContext<VeriTierDbContext>(options => options.AddInterceptors(locks)),
        };
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Admin"]));
        await PublishAsync("2026-12");
        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, TextWriter.Null));
        await CopySeededFilesAsync(connection);
        await Database.ExecuteAsync(connection, "UPDATE customer_files SET status = 'Approved', next_review_on = '2028-01-01' WHERE tier IS NOT NULL");
        await PublishAsync("2026-12-24");
        await Database.ExecuteAsync(connection, "vacuum analyze");
        await MeasurePageAsync("before");

        locks.Times.Clear();
        var requests = new List<double>();
        var (compared, withNewHits, left) = (0, 0, -1);
        var started = Stopwatch.GetTimestamp();
        while (left != 0)
        {
            var sent = Stopwatch.GetTimestamp();
            using var response = await client.PostAsJsonAsync("/api/v1/reviews/screening", new { listNumber = 2 }, _cancellationToken);
            var answer = await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken);
            requests.Add(Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
            compared += answer.GetProperty("compared").GetInt32();
            withNewHits += answer.GetProperty("withNewHits").GetInt32();
            left = answer.GetProperty("left").GetInt32();
        }

        output.WriteLine($"whole run: {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s, {compared} files, {withNewHits} with new hits");
        Write("one request", [.. requests]);
        Write("lock held by one commit", [.. locks.Times]);
        await Database.ExecuteAsync(connection, "vacuum analyze");
        await MeasurePageAsync("after");
        await MeasureAsync("filter of new hits", 200, 1, _ => GetAsync("/api/v1/reviews?status=NewHits"), HttpStatusCode.OK);
        await MeasureAsync("audit check", 5, 1, _ => client.PostAsync(new Uri("/api/v1/audit/check", UriKind.Relative), null, _cancellationToken), HttpStatusCode.OK);
        NpgsqlConnection.ClearAllPools();

        Task<HttpResponseMessage> GetAsync(string path) => client.GetAsync(new Uri(path, UriKind.Relative), _cancellationToken);
        async Task PublishAsync(string edition)
        {
            using var published = await client.PostAsJsonAsync("/api/v1/screening-lists", new { edition }, _cancellationToken);
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        async Task MeasurePageAsync(string when)
        {
            await MeasureAsync("warm-up", 30, 1, _ => GetAsync("/api/v1/reviews/screening"), HttpStatusCode.OK);
            await MeasureAsync($"numbers alone, {when}", 200, 1, _ => GetAsync("/api/v1/reviews/screening"), HttpStatusCode.OK);
            await MeasureAsync($"Reviews with its numbers, {when}", 200, 1, async _ =>
            {
                var list = GetAsync("/api/v1/reviews");
                using var numbers = await GetAsync("/api/v1/reviews/screening");
                return await list;
            }, HttpStatusCode.OK);
        }
    }

    /// <param name="change">SQL for what the api would need years for. After the copies.</param>
    private async Task MeasureListsAsync(
        bool decide, (string Path, string State, Dictionary<string, string> Filters)[] lists, string? change = null)
    {
        var connection = await postgres.CreateDatabaseAsync();
        await using var factory = new ApiFactory(connection, settings: new() { ["RateLimiting:SignedInPerMinute"] = "1000000" });
        factory.UseKestrel(0);
        using var client = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Analyst", "Admin"]));
        using (var published = await client.PostAsJsonAsync("/api/v1/screening-lists", new { edition = "2026-12" }, _cancellationToken))
        {
            Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        }

        Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, dryRun: false, TextWriter.Null));
        if (decide)
        {
            using var reviewer = factory.CreateClient().WithToken(TestTokens.Create(roles: ["Reviewer"]));
            await DecideAsync(reviewer);
        }

        await CopySeededFilesAsync(connection);
        if (change is not null)
        {
            await Database.ExecuteAsync(connection, change);
            await Database.ExecuteAsync(connection, "vacuum analyze");
        }

        foreach (var (path, state, filters) in lists)
        {
            var start = state.Length == 0 ? path : $"{path}?state={state}";
            using var response = await client.GetAsync(new Uri(start, UriKind.Relative), _cancellationToken);
            var page = await response.Content.ReadFromJsonAsync<JsonElement>(_cancellationToken);
            var after = page.GetProperty("next").GetString();
            // The start of a name of the first page, so that something matches.
            var word = page.GetProperty("items")[0].GetProperty("familyName").GetString()![..3];
            var text = new Dictionary<string, string> { ["text"] = word };
            if (state.Length > 0)
            {
                filters["state"] = text["state"] = state;
            }

            var query = string.Join('&', filters.Select(filter => $"{filter.Key}={filter.Value}"));
            output.WriteLine($"{start}: total {page.GetProperty("total")}, text of {word.Length} letters");
            await MeasureAsync("warm-up", 30, 1, _ => Search(text), HttpStatusCode.OK);
            await MeasureAsync($"{start}, first page and total", 200, 1, _ => Get(start), HttpStatusCode.OK);
            await MeasureAsync($"{start}, second page", 200, 1, _ => Get($"{start}{(state.Length == 0 ? '?' : '&')}after={after}"), HttpStatusCode.OK);
            await MeasureAsync($"{start}, filters and total", 200, 1, _ => Get($"{path}?{query}"), HttpStatusCode.OK);
            await MeasureAsync($"{start}, text and total", 200, 1, _ => Search(text), HttpStatusCode.OK);
            var all = new Dictionary<string, string>(filters) { ["text"] = word };
            await MeasureAsync($"{start}, text, filters and total", 200, 1, _ => Search(all), HttpStatusCode.OK);

            Task<HttpResponseMessage> Get(string address) => client.GetAsync(new Uri(address, UriKind.Relative), _cancellationToken);
            Task<HttpResponseMessage> Search(Dictionary<string, string> body) => client.PostAsJsonAsync($"{path}/search", body, _cancellationToken);
        }

        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>A half of the waiting files is approved, a quarter rejected and a quarter sent back.</summary>
    private async Task DecideAsync(HttpClient reviewer)
    {
        var ids = new List<string>();
        for (string? after = "", next; after is not null; after = next)
        {
            var page = await reviewer.GetFromJsonAsync<JsonElement>(
                new Uri($"/api/v1/decisions?ending=NoCase{(after.Length == 0 ? "" : $"&after={after}")}", UriKind.Relative), _cancellationToken);
            ids.AddRange(page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString()!));
            next = page.GetProperty("next").GetString();
        }

        foreach (var (index, id) in ids.Index())
        {
            object decision = (index % 4) switch
            {
                0 or 1 => new { version = 2, kind = "Approve" },
                2 => new { version = 2, kind = "Reject", reason = "RiskTooHigh" },
                _ => new { version = 2, kind = "RequestInformation", reason = "Identity" },
            };
            using var response = await reviewer.PostAsJsonAsync($"{Files}/{id}/decisions", decision, _cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    /// <summary>99 copies of everything that the seed command wrote for a file. The first digits of an id say which copy it is.</summary>
    private async Task CopySeededFilesAsync(string connection)
    {
        await using var source = NpgsqlDataSource.Create(connection);
        await using (var copy = source.CreateCommand(
            """
            create function pg_temp.copy_of(id uuid, i int) returns uuid language sql immutable
              as $$ select (lpad(to_hex(i), 4, '0') || substr(id::text, 5))::uuid $$;
            do $$ declare t text; c text; s text; begin
              foreach t in array array['customer_files', 'screening_runs', 'screening_run_hits', 'risk_assessments', 'review_cases', 'customer_file_decisions', 'file_reviews'] loop
                select string_agg(quote_ident(column_name), ',' order by ordinal_position), string_agg(case
                  when column_name in ('id', 'customer_file_id', 'screening_run_id', 'risk_assessment_id') then format('pg_temp.copy_of(x.%I, i)', column_name)
                  when column_name = 'document_fingerprint' then 'sha256(x.document_fingerprint || int4send(i))'
                  else format('x.%I', column_name) end, ',' order by ordinal_position)
                into c, s from information_schema.columns where table_schema = 'public' and table_name = t and is_generated = 'NEVER';
                execute format('create temp table seeded on commit drop as select * from %I', t);
                execute format('insert into %I(%s) select %s from seeded x, generate_series(4096, 4194) i', t, c, s);
                drop table seeded;
              end loop;
            end $$;
            """))
        {
            await copy.ExecuteNonQueryAsync(_cancellationToken);
        }

        await using var analyze = source.CreateCommand("vacuum analyze");
        await analyze.ExecuteNonQueryAsync(_cancellationToken);
        await using var count = source.CreateCommand("select count(*) from customer_files");
        output.WriteLine($"files: {await count.ExecuteScalarAsync(_cancellationToken)}");
    }

    private async Task MeasureAsync(
        string what, int count, int atOnce, Func<int, Task<HttpResponseMessage>> send, HttpStatusCode expected)
    {
        var times = new double[count];
        await Parallel.ForAsync(0, count, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, async (index, _) =>
        {
            var started = Stopwatch.GetTimestamp();
            using var response = await send(index);
            await response.Content.ReadAsByteArrayAsync(_cancellationToken);
            times[index] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Assert.Equal(expected, response.StatusCode);
        });
        Write(what, times);
    }

    private void Write(string what, double[] times)
    {
        Array.Sort(times);
        output.WriteLine(
            $"{what}: p50 {times[times.Length / 2]:0.0} ms, p95 {times[times.Length * 95 / 100]:0.0} ms, max {times[^1]:0.0} ms, n {times.Length}");
    }

    /// <summary>From the answer of <c>pg_advisory_xact_lock</c> to the end of its transaction.</summary>
    internal sealed class LockTimes : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private readonly ConcurrentDictionary<DbConnection, long> _taken = [];

        public ConcurrentBag<double> Times { get; } = [];

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal))
            {
                _taken[command.Connection!] = Stopwatch.GetTimestamp();
            }

            return ValueTask.FromResult(result);
        }

        public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (_taken.TryRemove(eventData.Context!.Database.GetDbConnection(), out var taken))
            {
                Times.Add(Stopwatch.GetElapsedTime(taken).TotalMilliseconds);
            }

            return Task.CompletedTask;
        }
    }
}
