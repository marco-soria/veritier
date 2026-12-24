using System.Text.Json.Nodes;

namespace VeriTier.Api.IntegrationTests;

/// <summary>What the rest of the api shows of a file in review (VT-D-084). <see cref="PeriodicReviewTests"/> has the review itself.</summary>
public sealed class InReviewTests(AuditScene scene) : IClassFixture<AuditScene>
{
    [Fact]
    public async Task FileInReview_ReadAndDecided_IsShownAndRefused()
    {
        var database = await scene.CopyAsync();
        await using var factory = new ApiFactory(database);
        using var analyst = AuditScene.Client(factory, AuditScene.Preparer, "Analyst");
        using var reviewer = AuditScene.Client(factory, AuditScene.Reviewer, "Reviewer");
        var path = $"{AuditScene.Files}/{scene.Twice}";

        await AuditScene.SendAsync(analyst, HttpMethod.Post, $"{path}/reviews", new { version = 6, reason = "RequestedEarly" }, 200);

        // The lists.
        var before = await GetAsync(path);
        Assert.Equal(("InReview", 7), ((string?)before["status"], (int)before["version"]!));
        Assert.Equal([$"{scene.Waiting}:Submitted", $"{scene.Twice}:InReview"], await ItemsAsync(AuditScene.Files, "id", "status"));
        Assert.Equal([$"{scene.Twice}:InReview"], await ItemsAsync($"{AuditScene.Files}?status=InReview", "id", "status"));
        Assert.Equal([$"{scene.FirstCase}:InReview", $"{scene.SecondCase}:InReview"], await ItemsAsync(AuditScene.Cases, "id", "fileStatus"));
        Assert.Equal([$"{scene.Waiting}:"], await ItemsAsync("/api/v1/decisions", "id", "decision"));
        foreach (var state in new[] { "Approved", "Rejected", "InformationRequested" })
        {
            Assert.Empty(await ItemsAsync($"/api/v1/decisions?state={state}", "id", "decision"));
        }

        // What was compared may not be what the file has now.
        foreach (var id in new[] { scene.FirstCase, scene.SecondCase })
        {
            var details = await GetAsync($"{AuditScene.Cases}/{id}");
            Assert.Equal(("InReview", id == scene.FirstCase), ((string?)details["fileStatus"], (bool)details["isEarlierSubmission"]!));
            Assert.Null(details["customer"]);
            Assert.NotEmpty(details["hits"]!.AsArray());
            Assert.DoesNotContain("1990-02-03", details.ToJsonString(), StringComparison.Ordinal);
        }

        Assert.Equal(13, (await GetAsync($"{path}/timeline"))["items"]!.AsArray().Count);
        Assert.Equal(["Approve", "RequestInformation"], (await GetAsync($"{path}/decisions"))["items"]!.AsArray().Select(item => (string?)item!["kind"]));
        Assert.All((await GetAsync($"{path}/decision-options"))["options"]!.AsArray(), option => Assert.Equal("not_submitted", (string?)option!["refusal"]));

        Assert.Equal("not_submitted", (string?)(await AuditScene.SendAsync(
            reviewer, HttpMethod.Post, $"{path}/decisions", new { version = 7, kind = "Approve" }, 409))["code"]);
        Assert.True(JsonNode.DeepEquals(before, await GetAsync(path)));
        Assert.Equal(16, await Database.ScalarAsync<long>(database, "SELECT count(*) FROM audit_entries"));

        Task<JsonObject> GetAsync(string address) => AuditScene.SendAsync(analyst, HttpMethod.Get, address, null, 200);
        async Task<IEnumerable<string>> ItemsAsync(string address, string first, string second) =>
            (await GetAsync(address))["items"]!.AsArray().Select(item => $"{item![first]}:{item[second]}");
    }
}
