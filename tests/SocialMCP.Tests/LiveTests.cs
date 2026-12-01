using Xunit;

namespace SocialMCP.Tests;

/// <summary>
/// Runs against a real SocialMCP API when SOCIALMCP_TEST_API_KEY is set (and SOCIALMCP_TEST_BASE_URL, e.g.
/// http://localhost:8787/api/v1). Schedules posts 30 days out and removes them: nothing goes live.
/// </summary>
public sealed class LiveTests
{
    private static readonly string? Key = Environment.GetEnvironmentVariable("SOCIALMCP_TEST_API_KEY");

    // A 1×1 PNG.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SocialMCPClient Client()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Key), "Set SOCIALMCP_TEST_API_KEY (and SOCIALMCP_TEST_BASE_URL) to run the live tests.");
        return new SocialMCPClient(new SocialMCPClientOptions
        {
            ApiKey = Key,
            BaseUrl = Environment.GetEnvironmentVariable("SOCIALMCP_TEST_BASE_URL"),
        });
    }

    [Fact]
    public async Task Schedules_finds_edits_cancels_and_deletes_a_post()
    {
        using var social = Client();
        var me = await social.GetMeAsync(cancellationToken: Ct);
        Assert.False(string.IsNullOrEmpty(me.User.Id));
        Assert.NotEmpty(await social.Networks.ListAsync(cancellationToken: Ct));
        var accounts = await social.Accounts.ListAsync(cancellationToken: Ct);
        Assert.True(accounts.Count > 0, "the test user needs a connected account");
        var account = accounts[0];

        // Clear what an earlier, interrupted run left behind.
        await foreach (var p in social.Posts.ListAutoPagingAsync(new PostListParams { Status = [PostStatus.Scheduled] }, cancellationToken: Ct))
            if (p.Parts.Count > 0 && p.Parts[0].Text.StartsWith("SDK live test", StringComparison.Ordinal))
                await social.Posts.DeleteAsync(p.Id, cancellationToken: Ct);

        var now = DateTimeOffset.UtcNow.AddDays(30);
        var when = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero);
        var created = await social.Posts.CreateAsync(new PostCreateParams
        {
            Text = "SDK live test (never published)",
            Accounts = [account.Id],
            ScheduledAt = when,
        }, cancellationToken: Ct);
        Assert.Equal(PostStatus.Scheduled, created.Status);
        Assert.Equal("api", created.CreatedVia);
        Assert.Equal(when, created.ScheduledAt);

        // The same idempotency key returns the same post (an hour later: posts on one account need space between them).
        var later = when.AddHours(1);
        var second = new PostCreateParams { Text = "SDK live test 2", Accounts = [account.Id], ScheduledAt = later, IdempotencyKey = $"live-{created.Id}" };
        var again = await social.Posts.CreateAsync(second, cancellationToken: Ct);
        var repeat = await social.Posts.CreateAsync(second, cancellationToken: Ct);
        Assert.Equal(again.Id, repeat.Id);

        try
        {
            // Just before the change (a little early, in case the API's clock is behind ours).
            var beforeEdit = DateTimeOffset.UtcNow.AddSeconds(-2);
            var edited = await social.Posts.UpdateAsync(created.Id, new PostUpdateParams { Text = "SDK live test, edited" }, cancellationToken: Ct);
            Assert.Equal("SDK live test, edited", edited.Parts[0].Text);
            Assert.True(edited.UpdatedAt >= beforeEdit, $"updatedAt {edited.UpdatedAt:O} is before the edit");

            var changed = new List<Post>();
            await foreach (var p in social.Posts.ListAutoPagingAsync(new PostListParams { UpdatedSince = beforeEdit }, cancellationToken: Ct))
                changed.Add(p);
            Assert.Contains(changed, p => p.Id == created.Id && p.Parts[0].Text == "SDK live test, edited");
            Assert.All(changed, p => Assert.True(p.UpdatedAt >= beforeEdit));

            var found = new List<string>();
            await foreach (var p in social.Posts.ListAutoPagingAsync(new PostListParams { From = when.AddDays(-1), To = when.AddDays(1) }, cancellationToken: Ct))
                found.Add(p.Id);
            Assert.Contains(created.Id, found);

            Assert.Equal(PostStatus.Canceled, (await social.Posts.CancelAsync(created.Id, cancellationToken: Ct)).Status);
        }
        finally
        {
            foreach (var id in new[] { created.Id, again.Id })
                await social.Posts.DeleteAsync(id, cancellationToken: Ct);
        }
        await Assert.ThrowsAsync<NotFoundException>(() => social.Posts.GetAsync(created.Id, cancellationToken: Ct));
    }

    [Fact]
    public async Task Uploads_an_image_directly_and_starts_an_upload_link()
    {
        using var social = Client();
        using var png = new MemoryStream(Png);
        var direct = await social.Media.UploadAsync(png, new UploadOptions { FileName = "dot.png", Alt = "A dot" }, Ct);
        Assert.Equal("image/png", direct.Mime);
        Assert.Equal("A dot", direct.Alt);
        var up = await social.Uploads.CreateAsync(new UploadCreateParams { Size = Png.Length }, cancellationToken: Ct);
        Assert.Equal(1, up.Parts);
    }

    [Fact]
    public async Task Uploads_a_video_in_parts_from_disk()
    {
        using var social = Client();
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "clip.mp4");
        var video = await social.Media.UploadAsync(path, new UploadOptions { Alt = "A one-second test pattern" }, Ct);
        Assert.Equal("video/mp4", video.Mime);
        Assert.Equal(new FileInfo(path).Length, video.Size);
        Assert.Equal("A one-second test pattern", video.Alt);
        Assert.True(video.DurationSeconds > 0);
    }

    [Fact]
    public async Task Reads_settings_and_posting_slots()
    {
        using var social = Client();
        var settings = await social.Settings.GetAsync(cancellationToken: Ct);
        Assert.False(string.IsNullOrEmpty(settings.Timezone));
        var from = DateTimeOffset.UtcNow.AddDays(30);
        var open = await social.PostingTimes.ListOpenAsync(from, from.AddDays(7), cancellationToken: Ct);
        Assert.NotNull(open);
    }
}
