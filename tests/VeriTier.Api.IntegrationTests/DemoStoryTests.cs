using System.Text.Json.Nodes;
using VeriTier.Api.Security;

namespace VeriTier.Api.IntegrationTests;

/// <summary>What the videos and the pictures of the README depend on. A change of the policy, the rule or an edition fails here first.</summary>
public sealed class DemoStoryTests(PostgresFixture postgres)
{
    private const string Retention = "/api/v1/retention";
    private const string Screening = "/api/v1/reviews/screening";

    private sealed record Take(string GivenName, string FamilyName, string DateOfBirth, string Number, string Reference, double Score);

    private static readonly Take[] _takes =
    [
        new("Dravomund", "Sundovask", "1965-09-18", "VID-2026-A1", "SAN-0042", 0.9789),
        new("Olmeplo", "Quilumemira", "1971-02-23", "VID-2026-B2", "SAN-0087", 0.9789),
        new("Ulvebreck", "Mirviladova", "1974-11-19", "VID-2026-C3", "SAN-0080", 0.9907),
        new("Tarvechen", "Quilumestra", "1995-05-08", "VID-2026-D4", "SAN-0070", 0.9810),
        new("Wexiquist", "Grenatrel", "1940-07-14", "VID-2026-E5", "SAN-0049", 0.9789),
    ];

    [Fact]
    public async Task Story_WhenItIsReady_HasEveryRowOfItsTableAndACleanTrail()
    {
        var database = await postgres.CreateDatabaseAsync();
        await using var story = new DemoStory(database);
        await story.WriteAsync();
        var reviewer = story.Client(6, "Reviewer");
        var admin = story.Client(7, "Admin");

        Assert.Equal("Approved 12, Closed 1, Draft 20, Submitted 167", await Database.ScalarAsync<string>(database, """
            SELECT string_agg(status || ' ' || files, ', ' ORDER BY status) FROM (SELECT status, count(*) AS files FROM customer_files GROUP BY status) AS states
            """));
        Assert.Equal(474, await Database.ScalarAsync<long>(database, "SELECT count(*) FROM audit_entries"));
        // The closed one has a hit, a case and a decision.
        Assert.Equal(1, await Database.ScalarAsync<long>(database, """
            SELECT count(*) FROM customer_files f JOIN review_cases c ON c.customer_file_id = f.id JOIN customer_file_decisions d ON d.customer_file_id = f.id
            WHERE f.status = 'Closed' AND EXISTS (SELECT 1 FROM review_case_findings r WHERE r.review_case_id = c.id)
            """));
        var users = await Database.ScalarAsync<string>(database, "SELECT string_agg(DISTINCT actor_id::text, ',') FROM audit_entries");
        Assert.All(DevelopmentTokenIssuer.UserIds, user => Assert.DoesNotContain(user.ToString(), users, StringComparison.Ordinal));
        await CleanAsync(story);

        var retention = await SendAsync(admin, HttpMethod.Get, Retention, null);
        Assert.Equal("RejectedPeriodOver 0, ClosedPeriodOver 1, DraftPeriodOver 20",
            string.Join(", ", retention["periods"]!.AsArray().Select(period => $"{period!["basis"]} {period["due"]}")));

        // "Compare them now" is ready, and finds exactly the two.
        var before = await SendAsync(reviewer, HttpMethod.Get, Screening, null);
        Assert.Equal((2, 12, 0), ((int)before["listNumber"]!, (int)before["notCompared"]!, (int)before["withNewHits"]!));
        var compared = await SendAsync(reviewer, HttpMethod.Post, Screening, new { listNumber = 2 });
        Assert.Equal((12, 2, 0), ((int)compared["compared"]!, (int)compared["withNewHits"]!, (int)compared["left"]!));
        Assert.Equal($"{DemoStory.WithNewEntry} 1960-06-22 CL, {DemoStory.WithChangedEntry} 1962-03-02 UY", await Database.ScalarAsync<string>(database, """
            SELECT string_agg(concat_ws(' ', given_name, family_name, date_of_birth, nationality), ', ' ORDER BY given_name)
            FROM customer_files f JOIN file_comparisons c ON c.customer_file_id = f.id WHERE c.new_hits > 0
            """));

        await SubmitTakesAsync(story);
        await CleanAsync(story);
        var erased = await SendAsync(admin, HttpMethod.Post, Retention + "/erasures", new { });
        Assert.Equal((21, 0, 0), ((int)erased["erased"]!, erased["refused"]!.AsArray().Count, (int)erased["left"]!));
        await CleanAsync(story);
    }

    /// <summary>The story has the second edition active, and the first test submits them there.</summary>
    [Fact]
    public async Task Takes_WithTheFirstEdition_HaveTheSameResult()
    {
        await using var story = new DemoStory(await postgres.CreateDatabaseAsync());
        await story.PublishAsync(DemoStory.FirstEdition);
        await SubmitTakesAsync(story);
    }

    /// <summary>One strong hit because of the date of birth. The points alone would be Standard.</summary>
    private static async Task SubmitTakesAsync(DemoStory story)
    {
        var analyst = story.Client(8, "Analyst");
        foreach (var take in _takes)
        {
            var created = await SendAsync(analyst, HttpMethod.Post, AuditScene.Files, new
            {
                take.GivenName,
                take.FamilyName,
                take.DateOfBirth,
                nationality = "PE",
                countryOfResidence = "PE",
                documentType = "Passport",
                documentIssuingCountry = "PE",
                documentNumber = take.Number,
                occupation = "Salaried",
                expectedMonthlyVolumeUsd = "From5000To19999",
                sourceOfFunds = "Salary",
                isPoliticallyExposed = false,
            }, 201);
            var path = $"{AuditScene.Files}/{created["id"]}";
            await SendAsync(analyst, HttpMethod.Post, path + "/submission", new { version = 1 });
            var result = await SendAsync(analyst, HttpMethod.Get, path + "/assessment", null);
            Assert.Equal((50, "Enhanced", """["StrongHit"]"""), ((int)result["points"]!, (string?)result["tier"], result["rules"]!.ToJsonString()));
            var hit = Assert.Single(result["run"]!["hits"]!.AsArray())!;
            Assert.Equal(
                (take.Reference, "Strong", take.Score, true, false),
                ((string?)hit["reference"], (string?)hit["strength"], (double)hit["score"]!, (bool)hit["sameDateOfBirth"]!, (bool)hit["sameNationality"]!));
        }

        Assert.Equal(Domain.RiskScoring.DueDiligenceTier.Standard, Domain.RiskScoring.RiskPolicy.TierFor(50));
    }

    private static async Task CleanAsync(DemoStory story) => Assert.Empty(await AuditCheck.RunAsync(story.Factory.Services));

    private static Task<JsonObject> SendAsync(HttpClient client, HttpMethod method, string path, object? body, int expected = 200) =>
        AuditScene.SendAsync(client, method, path, body, expected);
}
