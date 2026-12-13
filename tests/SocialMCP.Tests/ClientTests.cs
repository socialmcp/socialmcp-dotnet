using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace SocialMCP.Tests;

public sealed class ClientTests : IAsyncLifetime
{
    private FakeApi _api = null!;
    private SocialMCPClient _social = null!;

    public async ValueTask InitializeAsync()
    {
        _api = await FakeApi.StartAsync();
        _social = new SocialMCPClient(new SocialMCPClientOptions { ApiKey = "smcp_test", BaseUrl = _api.Url, MaxRetries = 2 });
    }

    public async ValueTask DisposeAsync()
    {
        _social.Dispose();
        await _api.DisposeAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------------------------------------------------------------- client

    [Fact]
    public async Task Sends_the_api_key_and_client_headers()
    {
        _api.On("GET", "/api/v1/me", 200, new { user = new { id = "u1" }, surprise = new { nested = true } });
        var me = await _social.GetMeAsync(cancellationToken: Ct);
        Assert.Equal("u1", me.User.Id);
        var seen = _api.Seen[0];
        Assert.Equal("Bearer smcp_test", seen.Header("Authorization"));
        Assert.Equal($"socialmcp-dotnet/{SocialMCPClient.Version}", seen.Header("User-Agent"));
        Assert.Equal($"dotnet/{SocialMCPClient.Version}", seen.Header("X-SocialMCP-Client"));
        Assert.Equal("application/json", seen.Header("Accept"));
        Assert.Equal("0.1.0", SocialMCPClient.Version);
        // Unknown fields don't break parsing and stay reachable.
        Assert.True(me.AdditionalProperties!["surprise"].GetProperty("nested").GetBoolean());
    }

    [Fact]
    public async Task Reads_the_key_and_base_url_from_the_environment()
    {
        Environment.SetEnvironmentVariable("SOCIALMCP_API_KEY", "smcp_env");
        Environment.SetEnvironmentVariable("SOCIALMCP_BASE_URL", _api.Url);
        try
        {
            _api.On("GET", "/api/v1/settings", 200, new { timezone = "UTC" });
            using var social = new SocialMCPClient();
            Assert.Equal("UTC", (await social.Settings.GetAsync(cancellationToken: Ct)).Timezone);
            Assert.Equal("Bearer smcp_env", _api.Seen[0].Header("Authorization"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("SOCIALMCP_API_KEY", null);
            Environment.SetEnvironmentVariable("SOCIALMCP_BASE_URL", null);
        }
    }

    [Fact]
    public void Explains_a_missing_api_key()
    {
        Environment.SetEnvironmentVariable("SOCIALMCP_API_KEY", null);
        var e = Assert.Throws<SocialMCPException>(() => new SocialMCPClient());
        Assert.Matches("SOCIALMCP_API_KEY.*section=developers", e.Message);
        Assert.Throws<SocialMCPException>(() => new SocialMCPClient(new HttpClient()));
    }

    [Fact]
    public async Task Works_on_an_HttpClient_you_pass_and_from_dependency_injection()
    {
        _api.On("GET", "/api/v1/networks", 200, new { networks = new[] { new { id = "x", name = "X", characterLimit = 280, threads = true, maxImages = 4 } } });

        using var http = new HttpClient();
        using var social = new SocialMCPClient(http, new SocialMCPClientOptions { ApiKey = "smcp_http", BaseUrl = _api.Url });
        var networks = await social.Networks.ListAsync(cancellationToken: Ct);
        Assert.Equal(Network.X, networks[0].Id);
        Assert.Equal(280, networks[0].CharacterLimit);

        var services = new ServiceCollection();
        services.AddSocialMCP(o =>
        {
            o.ApiKey = "smcp_di";
            o.BaseUrl = _api.Url;
            o.DefaultHeaders["X-Extra"] = "yes";
        });
        await using var provider = services.BuildServiceProvider();
        var fromDi = provider.GetRequiredService<SocialMCPClient>();
        await fromDi.Networks.ListAsync(cancellationToken: Ct);

        Assert.Equal("Bearer smcp_http", _api.Seen[0].Header("Authorization"));
        Assert.Equal("Bearer smcp_di", _api.Seen[1].Header("Authorization"));
        Assert.Equal("yes", _api.Seen[1].Header("X-Extra"));
    }

    [Fact]
    public async Task Keeps_its_own_authorization_user_agent_and_client_headers_over_default_headers()
    {
        _api.On("GET", "/api/v1/settings", 200, new { timezone = "UTC" });
        var options = new SocialMCPClientOptions { ApiKey = "smcp_mine", BaseUrl = _api.Url };
        options.DefaultHeaders["Authorization"] = "Bearer someone_else";
        options.DefaultHeaders["User-Agent"] = "my-app/1.0";
        options.DefaultHeaders["X-SocialMCP-Client"] = "spoofed/9";
        options.DefaultHeaders["X-Extra"] = "yes";
        using var social = new SocialMCPClient(options);
        await social.Settings.GetAsync(cancellationToken: Ct);

        var seen = _api.Seen[0];
        Assert.Equal("Bearer smcp_mine", seen.Header("Authorization"));
        Assert.Equal($"socialmcp-dotnet/{SocialMCPClient.Version}", seen.Header("User-Agent"));
        Assert.Equal($"dotnet/{SocialMCPClient.Version}", seen.Header("X-SocialMCP-Client"));
        Assert.Equal("yes", seen.Header("X-Extra"));
    }

    // ---------------------------------------------------------------- resources

    [Fact]
    public async Task Calls_every_endpoint_with_the_right_method_path_query_and_body()
    {
        _api.On("GET", "/api/v1/networks", 200, new { networks = new[] { new { id = "x" } } });
        _api.On("PATCH", "/api/v1/settings", 200, new { timezone = "Europe/Paris", linkedinThreads = "first" });
        _api.On("GET", "/api/v1/accounts", 200, new { accounts = new[] { new { id = "acc_1", network = "linkedin", connectedAt = "2030-01-01T00:00:00.000Z" } } });
        _api.On("PATCH", "/api/v1/accounts/acc_1", 200, new { id = "acc_1" });
        _api.On("POST", "/api/v1/accounts/connect", 200, new { url = "https://c", expiresAt = "2030-01-01T00:10:00.000Z" });
        _api.On("PUT", "/api/v1/posting-times", 200, new { accounts = Array.Empty<object>(), moved = 1, kept = 0 });
        _api.On("GET", "/api/v1/posting-times/open", 200, new { open = new[] { new { at = "2030-01-02T09:00:00.000Z", accountIds = Array.Empty<string>() } } });
        _api.On("GET", "/api/v1/posting-times/next", 200, new { next = new[] { new { at = "2030-01-03T09:00:00.000Z", accountIds = new[] { "acc_1" } } } });
        _api.On("POST", "/api/v1/login-links", 200, new { url = "https://l", expiresAt = "2030-01-01T00:10:00.000Z" });
        _api.On("GET", "/api/v1/posts/pst_1", 200, FakeApi.Post());
        _api.On("PATCH", "/api/v1/posts/pst_1", 200, FakeApi.Post());
        _api.On("DELETE", "/api/v1/posts/pst_1", 200, new { deleted = true, deletedFrom = Array.Empty<object>(), stillLive = Array.Empty<object>() });
        _api.On("POST", "/api/v1/posts/pst_1/cancel", 200, FakeApi.Post(status: "canceled"));
        _api.On("POST", "/api/v1/posts/pst_1/retry", 200, FakeApi.Post());
        _api.On("POST", "/api/v1/media", 201, new { id = "med_1", mime = "image/png", size = 1, alt = "A cat" });
        _api.On("POST", "/api/v1/uploads", 201, new { id = "upl_1", mediaId = "med_2", size = 10, partSize = 10, parts = 1, uploadUrl = "https://u", expiresAt = "2030-01-01T00:00:00.000Z" });

        Assert.Equal(Network.X, (await _social.Networks.ListAsync(cancellationToken: Ct)).Single().Id);
        var settings = await _social.Settings.UpdateAsync(new SettingsUpdate { Timezone = "Europe/Paris", DefaultNetworks = null }, cancellationToken: Ct);
        Assert.Equal("first", settings.LinkedInThreads);
        var account = (await _social.Accounts.ListAsync(cancellationToken: Ct)).Single();
        Assert.Equal(Network.LinkedIn, account.Network);
        Assert.Equal(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), account.ConnectedAt);
        await _social.Accounts.UpdateAsync("acc_1", new AccountUpdateParams { XLongPosts = "on" }, cancellationToken: Ct);
        await _social.Accounts.ConnectAsync(Network.LinkedIn, cancellationToken: Ct);
        var set = await _social.PostingTimes.SetAsync(new SetPostingTimesParams { Times = [new PostingTime("09:00", "mon")] }, cancellationToken: Ct);
        Assert.Equal(1, set.Moved);
        var open = await _social.PostingTimes.ListOpenAsync(
            new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 8, 1, 0, 0, TimeSpan.FromHours(1)), cancellationToken: Ct);
        Assert.Single(open);
        var next = await _social.PostingTimes.ListNextAsync(["acc_1", "acc_2"], units: 3, cancellationToken: Ct);
        Assert.Equal(["acc_1"], next[0].AccountIds);
        await _social.LoginLinks.CreateAsync(new LoginLinkCreateParams { Path = "/app/settings" }, cancellationToken: Ct);
        await _social.Posts.GetAsync("pst_1", cancellationToken: Ct);
        await _social.Posts.UpdateAsync("pst_1", new PostUpdateParams { Text = "new", ScheduledAt = new DateTimeOffset(2030, 2, 1, 10, 0, 0, TimeSpan.Zero) }, cancellationToken: Ct);
        Assert.True((await _social.Posts.DeleteAsync("pst_1", new PostDeleteParams { FromNetworks = true }, cancellationToken: Ct)).Deleted);
        Assert.Equal(PostStatus.Canceled, (await _social.Posts.CancelAsync("pst_1", cancellationToken: Ct)).Status);
        await _social.Posts.RetryAsync("pst_1", cancellationToken: Ct);
        Assert.Equal("A cat", (await _social.Media.CreateAsync(new MediaCreateParams { Url = "https://example.com/a.png", Alt = "A cat" }, cancellationToken: Ct)).Alt);
        Assert.Equal(1, (await _social.Uploads.CreateAsync(new UploadCreateParams { Size = 10 }, cancellationToken: Ct)).Parts);

        var calls = _api.Seen.Select(s => $"{s.Method} {s.Path}{(s.Query.Length > 0 ? "?" + s.Query : "")}").ToArray();
        Assert.Equal(
        [
            "GET /api/v1/networks",
            "PATCH /api/v1/settings",
            "GET /api/v1/accounts",
            "PATCH /api/v1/accounts/acc_1",
            "POST /api/v1/accounts/connect",
            "PUT /api/v1/posting-times",
            "GET /api/v1/posting-times/open?from=2030-01-01T00%3A00%3A00.000Z&to=2030-01-08T00%3A00%3A00.000Z",
            "GET /api/v1/posting-times/next?accounts=acc_1%2Cacc_2&units=3",
            "POST /api/v1/login-links",
            "GET /api/v1/posts/pst_1",
            "PATCH /api/v1/posts/pst_1",
            "DELETE /api/v1/posts/pst_1?fromNetworks=true",
            "POST /api/v1/posts/pst_1/cancel",
            "POST /api/v1/posts/pst_1/retry",
            "POST /api/v1/media",
            "POST /api/v1/uploads",
        ], calls);

        var bodies = _api.Seen.Select(s => s.Json?.ToJsonString()).ToArray();
        Assert.Equal("""{"timezone":"Europe/Paris","defaultNetworks":null}""", bodies[1]);
        Assert.Equal("""{"xLongPosts":"on"}""", bodies[3]);
        Assert.Equal("""{"network":"linkedin"}""", bodies[4]);
        Assert.Equal("""{"times":[{"time":"09:00","days":["mon"]}]}""", bodies[5]);
        Assert.Equal("""{"path":"/app/settings"}""", bodies[8]);
        Assert.Equal("""{"text":"new","scheduledAt":"2030-02-01T10:00:00.000Z"}""", bodies[10]);
        Assert.Equal("""{"url":"https://example.com/a.png","alt":"A cat"}""", bodies[14]);
        Assert.Equal("""{"size":10}""", bodies[15]);
        Assert.Null(bodies[0]); // GET sends no body
    }

    [Fact]
    public async Task Creates_a_post_with_a_generated_idempotency_key_and_iso_dates()
    {
        _api.On("POST", "/api/v1/posts", 201, FakeApi.Post());
        var post = await _social.Posts.CreateAsync(new PostCreateParams
        {
            Text = "Shipped",
            Networks = [Network.X],
            ScheduledAt = new DateTimeOffset(2030, 1, 1, 10, 0, 0, TimeSpan.FromHours(1)),
        }, cancellationToken: Ct);
        Assert.Equal("pst_1", post.Id);
        Assert.Equal(PostStatus.Scheduled, post.Status);
        var body = _api.Seen[0].Json!;
        Assert.Equal("Shipped", (string?)body["text"]);
        Assert.Equal("x", (string?)body["networks"]![0]);
        Assert.Equal("2030-01-01T09:00:00.000Z", (string?)body["scheduledAt"]);
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", (string?)body["idempotencyKey"]);
    }

    [Fact]
    public async Task Sends_an_empty_list_of_accounts_or_networks_as_is_so_it_is_never_read_as_everywhere()
    {
        _api.On("POST", "/api/v1/posts", 422, new { error = new { code = "invalid_request", message = "accounts: at least one" } }, times: 2);
        _api.On("PUT", "/api/v1/posting-times", 422, new { error = new { code = "invalid_request", message = "accounts: at least one" } });
        await Assert.ThrowsAsync<UnprocessableEntityException>(() => _social.Posts.CreateAsync(new PostCreateParams { Text = "Hi", Accounts = [] }, cancellationToken: Ct));
        await Assert.ThrowsAsync<UnprocessableEntityException>(() => _social.Posts.CreateAsync(new PostCreateParams { Text = "Hi", Networks = [] }, cancellationToken: Ct));
        await Assert.ThrowsAsync<UnprocessableEntityException>(() => _social.PostingTimes.SetAsync(new SetPostingTimesParams { Times = [], Accounts = [] }, cancellationToken: Ct));
        Assert.Equal("[]", _api.Seen[0].Json!["accounts"]!.ToJsonString());
        Assert.Equal("[]", _api.Seen[1].Json!["networks"]!.ToJsonString());
        Assert.Equal("""{"times":[],"accounts":[]}""", _api.Seen[2].Json!.ToJsonString());

        // Left unset, they are left out: the API's default (your default networks, every account) applies.
        _api.On("POST", "/api/v1/posts", 201, FakeApi.Post());
        await _social.Posts.CreateAsync(new PostCreateParams { Text = "Hi" }, cancellationToken: Ct);
        Assert.False(_api.Seen[3].Json!.AsObject().ContainsKey("accounts"));
        Assert.False(_api.Seen[3].Json!.AsObject().ContainsKey("networks"));
    }

    [Fact]
    public async Task Never_shows_an_upload_link_as_text()
    {
        _api.On("POST", "/api/v1/uploads", 201, new { id = "upl_9", mediaId = "med_9", size = 10, partSize = 10, parts = 1, uploadUrl = $"{_api.Origin}/api/uploads/upl_9/s3cr3t_link", expiresAt = "2030-01-01T00:00:00.000Z" });
        var up = await _social.Uploads.CreateAsync(new UploadCreateParams { Size = 10 }, cancellationToken: Ct);
        Assert.EndsWith("/s3cr3t_link", up.UploadUrl, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cr3t_link", up.ToString(), StringComparison.Ordinal);
        Assert.Contains("upl_9", up.ToString(), StringComparison.Ordinal);
        Assert.Contains("med_9", up.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_an_answer_missing_its_list_as_a_SocialMCPException()
    {
        _api.On("GET", "/api/v1/accounts", 200, new { surprise = true });
        _api.On("GET", "/api/v1/networks", 200, new { networks = (object?)null });
        var e = await Assert.ThrowsAsync<SocialMCPException>(() => _social.Accounts.ListAsync(cancellationToken: Ct));
        Assert.Contains("\"accounts\"", e.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<SocialMCPException>(() => _social.Networks.ListAsync(cancellationToken: Ct));
    }

    [Fact]
    public void Never_shows_the_api_key_as_text()
    {
        var options = new SocialMCPClientOptions { ApiKey = "smcp_secret_key", BaseUrl = _api.Url };
        using var social = new SocialMCPClient(options);
        Assert.DoesNotContain("smcp_secret_key", options.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("smcp_secret_key", social.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("smcp_secret_key", social.Posts.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_a_given_idempotency_key_and_sends_overrides_threads_and_posting_time_next()
    {
        _api.On("POST", "/api/v1/posts", 201, FakeApi.Post());
        await _social.Posts.CreateAsync(new PostCreateParams { Text = "Hi", PostingTime = PostingSlot.Next, IdempotencyKey = "mine" }, cancellationToken: Ct);
        await _social.Posts.CreateAsync(new PostCreateParams
        {
            Parts = [new Part("One"), new Part("Two", "med_1")],
            PostingTime = new DateTimeOffset(2030, 1, 2, 9, 0, 0, TimeSpan.Zero),
            Overrides = new PostOverrides { LinkedIn = [new Part("Long version")], TikTok = [new Part("Tok")] },
            IdempotencyKey = "k2",
        }, cancellationToken: Ct);
        Assert.Equal("""{"text":"Hi","postingTime":"next","idempotencyKey":"mine"}""", _api.Seen[0].Json!.ToJsonString());
        Assert.Equal(
            """{"parts":[{"text":"One"},{"text":"Two","mediaIds":["med_1"]}],"postingTime":"2030-01-02T09:00:00.000Z","overrides":{"linkedin":[{"text":"Long version"}],"tiktok":[{"text":"Tok"}]},"idempotencyKey":"k2"}""",
            _api.Seen[1].Json!.ToJsonString());
    }

    [Fact]
    public async Task Publishes_an_X_Article_the_title_and_cover_go_beside_the_Markdown_text_and_on_the_part_when_editing()
    {
        const string markdown = "# Why\n\nIt was **slow**.";
        _api.On("POST", "/api/v1/posts", 201, new
        {
            id = "pst_1",
            status = "scheduled",
            kind = "article",
            parts = new[] { new { text = markdown, article = new { title = "How we cut our build time in half", cover = "med_cover" }, mediaIds = new[] { "med_cover" } } },
            scheduledAt = "2030-01-01T09:00:00.000Z",
            updatedAt = "2030-01-01T08:15:00.000Z",
            targets = new[] { new { id = "tgt_1", accountId = "acc_1", network = "x", status = "pending", parts = new[] { new { text = markdown, article = new { title = "How we cut our build time in half", cover = "med_cover" } } } } },
        }, times: 1);
        _api.On("PATCH", "/api/v1/posts/pst_1", 200, new
        {
            id = "pst_1",
            status = "scheduled",
            kind = "article",
            parts = new[] { new { text = "Shorter.", article = new { title = "A new title" } } },
            scheduledAt = "2030-01-01T09:00:00.000Z",
            updatedAt = "2030-01-01T08:20:00.000Z",
        });

        var created = await _social.Posts.CreateAsync(new PostCreateParams
        {
            Article = new Article("How we cut our build time in half", "med_cover"),
            Text = markdown,
            Networks = [Network.X],
            IdempotencyKey = "k",
        }, cancellationToken: Ct);
        Assert.Equal(
            """{"text":"# Why\n\nIt was **slow**.","article":{"title":"How we cut our build time in half","cover":"med_cover"},"networks":["x"],"idempotencyKey":"k"}""",
            _api.Seen[0].Json!.ToJsonString());
        Assert.Equal("article", created.Kind);
        Assert.Equal("How we cut our build time in half", created.Parts[0].Article!.Title);
        Assert.Equal("med_cover", created.Parts[0].Article!.Cover);
        Assert.Equal(["med_cover"], created.Parts[0].MediaIds);
        Assert.Equal("How we cut our build time in half", created.Targets[0].Parts[0].Article!.Title);

        // Editing: the article goes on the part, and a cover left unset is left out (never sent as null).
        var edited = await _social.Posts.UpdateAsync("pst_1", new PostUpdateParams
        {
            Parts = [new Part("Shorter.") { Article = new Article("A new title") }],
        }, cancellationToken: Ct);
        Assert.Equal("""{"parts":[{"text":"Shorter.","article":{"title":"A new title"}}]}""", _api.Seen[1].Json!.ToJsonString());
        Assert.Equal("A new title", edited.Parts[0].Article!.Title);
        Assert.Null(edited.Parts[0].Article!.Cover);

        // A network's own version can be an Article too; a post without one sends no article at all.
        _api.On("POST", "/api/v1/posts", 201, FakeApi.Post());
        var plain = await _social.Posts.CreateAsync(new PostCreateParams
        {
            Text = "We wrote up how we halved our build time.",
            Overrides = new PostOverrides { X = [new Part(markdown) { Article = new Article { Title = "Build time, halved" } }] },
            IdempotencyKey = "k2",
        }, cancellationToken: Ct);
        Assert.Equal(
            """{"text":"We wrote up how we halved our build time.","overrides":{"x":[{"text":"# Why\n\nIt was **slow**.","article":{"title":"Build time, halved"}}]},"idempotencyKey":"k2"}""",
            _api.Seen[2].Json!.ToJsonString());
        Assert.Equal("post", plain.Kind);
        Assert.Null(plain.Parts[0].Article);
    }

    [Fact]
    public async Task Says_which_networks_have_articles_and_documents_and_which_X_accounts_can_publish_articles()
    {
        _api.On("GET", "/api/v1/networks", 200, new
        {
            networks = new object[]
            {
                new { id = "x", name = "X", characterLimit = 280, threads = true, maxImages = 4, documents = false, articles = true },
                new { id = "linkedin", name = "LinkedIn", characterLimit = 3000, threads = false, maxImages = 9, documents = true, articles = false },
                // An older API that doesn't send the new fields yet.
                new { id = "bluesky", name = "Bluesky", characterLimit = 300, threads = true, maxImages = 4 },
            },
        });
        _api.On("GET", "/api/v1/accounts", 200, new
        {
            accounts = new object[]
            {
                new { id = "acc_1", network = "x", status = "active", connectedAt = "2030-01-01T00:00:00.000Z", x = new { subscription = "Premium", longPosts = "auto", allowsLongPosts = true, allowsArticles = true } },
                new { id = "acc_2", network = "x", status = "active", connectedAt = "2030-01-01T00:00:00.000Z", x = new { subscription = (string?)null, longPosts = "auto", allowsLongPosts = false } },
            },
        });

        var networks = await _social.Networks.ListAsync(cancellationToken: Ct);
        Assert.True(networks[0].Articles);
        Assert.False(networks[0].Documents);
        Assert.False(networks[1].Articles);
        Assert.True(networks[1].Documents);
        Assert.False(networks[2].Articles);
        Assert.False(networks[2].Documents);

        var accounts = await _social.Accounts.ListAsync(cancellationToken: Ct);
        Assert.True(accounts[0].X!.AllowsArticles);
        Assert.False(accounts[1].X!.AllowsArticles);
    }

    [Fact]
    public async Task Lists_one_page_with_filters_and_auto_paging_follows_next_cursor()
    {
        _api.On("GET", "/api/v1/posts", (s, ctx) =>
        {
            var cursor = ctx.Request.Query["cursor"].ToString();
            return cursor switch
            {
                "" => FakeApi.Send(ctx, 200, new { posts = new[] { FakeApi.Post("a"), FakeApi.Post("b") }, nextCursor = "c2" }),
                "c2" => FakeApi.Send(ctx, 200, new { posts = new[] { FakeApi.Post("c") }, nextCursor = (string?)null }),
                _ => FakeApi.Send(ctx, 400, new { error = new { code = "bad_cursor", message = cursor } }),
            };
        });

        var page = await _social.Posts.ListAsync(new PostListParams { Limit = 2 }, cancellationToken: Ct);
        Assert.Equal("c2", page.NextCursor);

        var ids = new List<string>();
        await foreach (var p in _social.Posts.ListAutoPagingAsync(new PostListParams { Status = [PostStatus.Failed, PostStatus.Missed], Limit = 2 }, cancellationToken: Ct))
            ids.Add(p.Id);
        Assert.Equal(["a", "b", "c"], ids);
        Assert.Equal(
            ["limit=2", "status=failed%2Cmissed&limit=2", "status=failed%2Cmissed&limit=2&cursor=c2"],
            _api.Seen.Select(s => s.Query).ToArray());
    }

    [Fact]
    public async Task Auto_paging_stops_on_an_empty_next_cursor()
    {
        _api.On("GET", "/api/v1/posts", 200, new { posts = new[] { FakeApi.Post("a") }, nextCursor = "" });
        var ids = new List<string>();
        await foreach (var p in _social.Posts.ListAutoPagingAsync(cancellationToken: Ct))
            ids.Add(p.Id);
        Assert.Equal(["a"], ids);
        Assert.Single(_api.Seen);
    }

    [Fact]
    public async Task Lists_posts_changed_since_a_time_and_auto_paging_keeps_it_on_every_page()
    {
        _api.On("GET", "/api/v1/posts", (s, ctx) => ctx.Request.Query["cursor"].ToString() switch
        {
            "" => FakeApi.Send(ctx, 200, new { posts = new[] { FakeApi.Post("a") }, nextCursor = "c2" }),
            _ => FakeApi.Send(ctx, 200, new { posts = new[] { FakeApi.Post("b") }, nextCursor = (string?)null }),
        });
        var since = new DateTimeOffset(2030, 1, 1, 10, 30, 0, TimeSpan.FromHours(1));

        var page = await _social.Posts.ListAsync(new PostListParams { UpdatedSince = since }, cancellationToken: Ct);
        Assert.Equal(new DateTimeOffset(2030, 1, 1, 8, 15, 0, TimeSpan.Zero), page.Posts[0].UpdatedAt);

        var ids = new List<string>();
        await foreach (var p in _social.Posts.ListAutoPagingAsync(new PostListParams { UpdatedSince = since, Limit = 1 }, cancellationToken: Ct))
            ids.Add(p.Id);
        Assert.Equal(["a", "b"], ids);
        Assert.Equal(
        [
            "updatedSince=2030-01-01T09%3A30%3A00.000Z",
            "updatedSince=2030-01-01T09%3A30%3A00.000Z&limit=1",
            "updatedSince=2030-01-01T09%3A30%3A00.000Z&limit=1&cursor=c2",
        ], _api.Seen.Select(s => s.Query).ToArray());
    }

    // ---------------------------------------------------------------- errors

    [Fact]
    public async Task Reports_a_success_answer_that_is_not_json_as_a_SocialMCPException_without_retrying()
    {
        _api.On("GET", "/api/v1/settings", async (_, ctx) =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/html";
            await ctx.Response.WriteAsync("<html>Sign in to the proxy</html>");
        });
        _api.On("GET", "/api/v1/posts/pst_1", 200, new { id = "pst_1", scheduledAt = "not a date" });

        var e = await Assert.ThrowsAsync<SocialMCPException>(() => _social.Settings.GetAsync(cancellationToken: Ct));
        Assert.Contains("GET /settings", e.Message, StringComparison.Ordinal);
        var badDate = await Assert.ThrowsAsync<SocialMCPException>(() => _social.Posts.GetAsync("pst_1", cancellationToken: Ct));
        Assert.Contains("GET /posts/pst_1", badDate.Message, StringComparison.Ordinal);
        Assert.Equal(2, _api.Seen.Count);
    }

    [Fact]
    public async Task Turns_error_bodies_into_typed_exceptions_with_code_message_and_details()
    {
        _api.On("POST", "/api/v1/posts", 422, new { error = new { code = "too_long", message = "Too long for X (312/280).", details = new { network = "x", length = 312 } } },
            new() { ["X-Request-Id"] = "req_1" });
        var e = await Assert.ThrowsAsync<UnprocessableEntityException>(() => _social.Posts.CreateAsync(new PostCreateParams { Text = new string('x', 312) }, cancellationToken: Ct));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, e.StatusCode);
        Assert.Equal("too_long", e.Code);
        Assert.Equal("Too long for X (312/280).", e.Message);
        Assert.Equal("x", e.Details!["network"].GetString());
        Assert.Equal(312, e.Details["length"].GetInt32());
        Assert.Equal("req_1", e.Headers["x-request-id"][0]);
        Assert.IsAssignableFrom<ApiException>(e);
        Assert.IsAssignableFrom<SocialMCPException>(e);
        Assert.Single(_api.Seen);
    }

    [Theory]
    [InlineData(400, typeof(BadRequestException))]
    [InlineData(401, typeof(AuthenticationException))]
    [InlineData(403, typeof(PermissionDeniedException))]
    [InlineData(404, typeof(NotFoundException))]
    [InlineData(409, typeof(ConflictException))]
    [InlineData(410, typeof(GoneException))]
    [InlineData(413, typeof(PayloadTooLargeException))]
    [InlineData(415, typeof(UnsupportedMediaTypeException))]
    [InlineData(422, typeof(UnprocessableEntityException))]
    [InlineData(429, typeof(RateLimitException))]
    [InlineData(500, typeof(InternalServerException))]
    [InlineData(503, typeof(InternalServerException))]
    [InlineData(418, typeof(ApiException))]
    public async Task Maps_statuses_to_exception_classes(int status, Type type)
    {
        _api.On("GET", "/api/v1/me", status, new { error = new { code = "c", message = "m" } });
        var e = await Assert.ThrowsAnyAsync<ApiException>(() => _social.GetMeAsync(new RequestOptions { MaxRetries = 0 }, Ct));
        Assert.Equal(type, e.GetType());
        Assert.Equal(status, (int)e.StatusCode);
    }

    [Fact]
    public async Task Copes_with_an_error_body_that_is_not_json()
    {
        _api.On("GET", "/api/v1/posts/nope", async (_, ctx) =>
        {
            ctx.Response.StatusCode = 404;
            ctx.Response.ContentType = "text/plain";
            await ctx.Response.WriteAsync("Not here");
        });
        var e = await Assert.ThrowsAsync<NotFoundException>(() => _social.Posts.GetAsync("nope", cancellationToken: Ct));
        Assert.Equal("unknown", e.Code);
        Assert.Equal("Not here", e.Message);
    }

    // ---------------------------------------------------------------- retries

    [Fact]
    public async Task Retries_503_honouring_retry_after_and_sends_the_same_idempotency_key()
    {
        _api.On("POST", "/api/v1/posts", 503, new { error = new { code = "busy", message = "Busy" } }, new() { ["Retry-After"] = "0" }, times: 1);
        _api.On("POST", "/api/v1/posts", 201, FakeApi.Post());
        var watch = Stopwatch.StartNew();
        await _social.Posts.CreateAsync(new PostCreateParams { Text = "Hi" }, cancellationToken: Ct);
        Assert.True(watch.ElapsedMilliseconds < 350, $"took {watch.ElapsedMilliseconds} ms"); // Backoff alone would wait ≥ 375 ms.
        Assert.Equal(2, _api.Seen.Count);
        Assert.Equal((string?)_api.Seen[0].Json!["idempotencyKey"], (string?)_api.Seen[1].Json!["idempotencyKey"]);
    }

    [Fact]
    public async Task Waits_as_long_as_retry_after_says()
    {
        _api.On("GET", "/api/v1/settings", 503, new { error = new { code = "busy", message = "Busy" } }, new() { ["Retry-After"] = "1" }, times: 1);
        _api.On("GET", "/api/v1/settings", 200, new { timezone = "UTC" });
        var watch = Stopwatch.StartNew();
        await _social.Settings.GetAsync(cancellationToken: Ct);
        Assert.InRange(watch.ElapsedMilliseconds, 950, 5000);
    }

    [Theory]
    [InlineData("soon")]
    [InlineData("1.5")]
    [InlineData("Infinity")]
    [InlineData("99999999999999999999")]
    public async Task Falls_back_to_backoff_when_retry_after_is_not_a_number_of_seconds_or_a_date(string retryAfter)
    {
        _api.On("GET", "/api/v1/settings", 503, new { error = new { code = "busy", message = "Busy" } }, new() { ["Retry-After"] = retryAfter }, times: 1);
        _api.On("GET", "/api/v1/settings", 200, new { timezone = "UTC" });
        var watch = Stopwatch.StartNew();
        Assert.Equal("UTC", (await _social.Settings.GetAsync(cancellationToken: Ct)).Timezone);
        Assert.InRange(watch.ElapsedMilliseconds, 350, 5000); // The first backoff waits 375–500 ms.
        Assert.Equal(2, _api.Seen.Count);
    }

    [Fact]
    public async Task Gives_up_after_max_retries_with_the_last_error()
    {
        _api.On("GET", "/api/v1/me", 500, new { error = new { code = "internal", message = "Oops" } }, new() { ["Retry-After"] = "0" });
        var e = await Assert.ThrowsAsync<InternalServerException>(() => _social.GetMeAsync(cancellationToken: Ct));
        Assert.Equal("internal", e.Code);
        Assert.Equal(3, _api.Seen.Count);
    }

    [Theory]
    [InlineData(429, "daily_limit")]
    [InlineData(422, "too_long")]
    [InlineData(400, "invalid")]
    public async Task Never_retries_429_or_other_4xx(int status, string code)
    {
        _api.On("POST", "/api/v1/posts", status, new { error = new { code, message = "No" } }, new() { ["Retry-After"] = "0" });
        var e = await Assert.ThrowsAnyAsync<ApiException>(() => _social.Posts.CreateAsync(new PostCreateParams { Text = "Hi" }, cancellationToken: Ct));
        Assert.Equal(code, e.Code);
        Assert.Single(_api.Seen);
    }

    [Fact]
    public async Task Retries_a_dropped_connection_then_reports_it()
    {
        _api.On("GET", "/api/v1/me", (_, ctx) =>
        {
            ctx.Abort();
            return Task.CompletedTask;
        });
        var e = await Assert.ThrowsAsync<ApiConnectionException>(() => _social.GetMeAsync(new RequestOptions { MaxRetries = 1 }, Ct));
        Assert.IsNotType<ApiTimeoutException>(e);
        Assert.Equal(2, _api.Seen.Count);
    }

    [Fact]
    public async Task Recovers_when_a_retry_succeeds_after_a_dropped_connection()
    {
        _api.On("GET", "/api/v1/settings", (_, ctx) =>
        {
            ctx.Abort();
            return Task.CompletedTask;
        }, times: 1);
        _api.On("GET", "/api/v1/settings", 200, new { timezone = "UTC" });
        Assert.Equal("UTC", (await _social.Settings.GetAsync(cancellationToken: Ct)).Timezone);
        Assert.Equal(2, _api.Seen.Count);
    }

    [Fact]
    public async Task Times_out()
    {
        _api.On("GET", "/api/v1/me", (_, ctx) => Task.Delay(Timeout.Infinite, ctx.RequestAborted));
        await Assert.ThrowsAsync<ApiTimeoutException>(() =>
            _social.GetMeAsync(new RequestOptions { Timeout = TimeSpan.FromMilliseconds(100), MaxRetries = 0 }, Ct));
    }

    [Fact]
    public async Task Times_out_while_the_body_is_still_coming()
    {
        _api.On("GET", "/api/v1/me", async (_, ctx) =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync("{\"user\":", ctx.RequestAborted);
            await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
            await Task.Delay(Timeout.Infinite, ctx.RequestAborted);
        });
        await Assert.ThrowsAsync<ApiTimeoutException>(() =>
            _social.GetMeAsync(new RequestOptions { Timeout = TimeSpan.FromMilliseconds(300), MaxRetries = 0 }, Ct));
    }

    [Fact]
    public async Task Cancelling_stops_the_call_without_retrying()
    {
        _api.On("GET", "/api/v1/me", (_, ctx) => Task.Delay(Timeout.Infinite, ctx.RequestAborted));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _social.GetMeAsync(cancellationToken: cts.Token));
        Assert.Single(_api.Seen);
    }

    // ---------------------------------------------------------------- media

    [Fact]
    public async Task Sends_an_image_as_multipart_with_alt_text()
    {
        _api.On("POST", "/api/v1/media", 201, new { id = "med_img", mime = "image/png", size = 4, alt = "Logo" });
        var dir = Directory.CreateTempSubdirectory("smcp-");
        try
        {
            var file = Path.Combine(dir.FullName, "logo.png");
            await File.WriteAllBytesAsync(file, [0x89, 0x50, 0x4e, 0x47], Ct);
            var media = await _social.Media.UploadAsync(file, new UploadOptions { Alt = "Logo" }, Ct);
            Assert.Equal("med_img", media.Id);
        }
        finally
        {
            dir.Delete(true);
        }

        var s = _api.Seen[0];
        Assert.StartsWith("multipart/form-data; boundary=", s.Header("Content-Type"));
        Assert.Equal("Bearer smcp_test", s.Header("Authorization"));
        var text = Encoding.Latin1.GetString(s.Body);
        Assert.Contains("name=\"file\"; filename=\"logo.png\"", text);
        Assert.Contains("Content-Type: image/png", text);
        Assert.Contains("name=\"alt\"", text);
        Assert.Contains("\r\n\r\nLogo\r\n", text);
        Assert.Contains("\r\n\r\n\u0089PNG\r\n", text);
    }

    [Fact]
    public async Task Sends_a_video_in_parts_to_the_upload_link_without_the_api_key_then_completes()
    {
        const int size = 25;
        _api.On("POST", "/api/v1/uploads", (_, ctx) => FakeApi.Send(ctx, 201,
            new { id = "upl_1", mediaId = "med_vid", size, partSize = 10, parts = 3, uploadUrl = $"{_api.Origin}/u/upl_1", expiresAt = "2030-01-01T00:00:00.000Z" }));
        var failedOnce = false;
        _api.On("PUT", new Regex(@"^/u/upl_1/parts/\d$"), (s, ctx) =>
        {
            if (s.Path.EndsWith("/2", StringComparison.Ordinal) && !failedOnce)
            {
                failedOnce = true;
                return FakeApi.Send(ctx, 503, new { error = new { code = "busy", message = "Busy" } }, new() { ["Retry-After"] = "0" });
            }
            return FakeApi.Send(ctx, 200, new { ok = true });
        });
        _api.On("POST", "/u/upl_1/complete", 200, new { id = "med_vid", mime = "video/mp4", size, alt = "Demo", durationSeconds = 1.5, width = 1920, height = 1080 });

        var bytes = Enumerable.Range(0, size).Select(i => (byte)i).ToArray();
        using var stream = new MemoryStream(bytes);
        var media = await _social.Media.UploadAsync(stream, new UploadOptions { FileName = "demo.mp4", Alt = "Demo" }, Ct);
        Assert.Equal("med_vid", media.Id);
        Assert.Equal(1.5, media.DurationSeconds);

        Assert.Equal("""{"size":25,"alt":"Demo"}""", _api.Seen[0].Json!.ToJsonString());
        var parts = _api.Seen.Where(s => s.Method == "PUT").ToArray();
        Assert.Equal(["/u/upl_1/parts/1", "/u/upl_1/parts/2", "/u/upl_1/parts/2", "/u/upl_1/parts/3"], parts.Select(p => p.Path).ToArray());
        foreach (var p in parts)
        {
            Assert.Null(p.Header("Authorization"));
            Assert.Null(p.Header("X-SocialMCP-Client"));
            Assert.Equal("application/octet-stream", p.Header("Content-Type"));
        }
        Assert.Equal(bytes[..10], parts[0].Body);
        Assert.Equal(bytes[10..20], parts[1].Body);
        Assert.Equal(bytes[10..20], parts[2].Body); // the retry sends the same bytes again
        Assert.Equal(bytes[20..], parts[3].Body);
        Assert.Equal("10", parts[0].Header("Content-Length"));
        var complete = _api.Seen[^1];
        Assert.Equal("/u/upl_1/complete", complete.Path);
        Assert.Null(complete.Header("Authorization"));
    }

    [Fact]
    public async Task Streams_a_video_file_from_disk_and_a_stream_that_cannot_seek()
    {
        var bytes = Enumerable.Range(0, 30).Select(i => (byte)(i * 7)).ToArray();
        _api.On("POST", "/api/v1/uploads", (_, ctx) => FakeApi.Send(ctx, 201,
            new { id = "upl_3", mediaId = "med_3", size = 30, partSize = 16, parts = 2, uploadUrl = $"{_api.Origin}/u/upl_3", expiresAt = "2030-01-01T00:00:00.000Z" }));
        _api.On("PUT", new Regex(@"^/u/upl_3/parts/\d$"), (_, ctx) => FakeApi.Send(ctx, 200, new { }));
        _api.On("POST", "/u/upl_3/complete", 200, new { id = "med_3", mime = "video/quicktime", size = 30, alt = (string?)null });

        var dir = Directory.CreateTempSubdirectory("smcp-");
        try
        {
            var file = Path.Combine(dir.FullName, "clip.MOV");
            await File.WriteAllBytesAsync(file, bytes, Ct);
            Assert.Equal("med_3", (await _social.Media.UploadAsync(file, cancellationToken: Ct)).Id);
            using var pipe = new NonSeekableStream(bytes);
            Assert.Equal("med_3", (await _social.Media.UploadAsync(pipe, new UploadOptions { ContentType = "video/quicktime" }, Ct)).Id);
        }
        finally
        {
            dir.Delete(true);
        }

        var puts = _api.Seen.Where(s => s.Method == "PUT").ToArray();
        Assert.Equal(4, puts.Length);
        foreach (var round in new[] { puts[..2], puts[2..] })
            Assert.Equal(bytes, round[0].Body.Concat(round[1].Body).ToArray());
        Assert.Equal(2, _api.Seen.Count(s => s.Path == "/api/v1/uploads"));
    }

    [Fact]
    public async Task Sends_an_image_whose_name_has_quotes()
    {
        _api.On("POST", "/api/v1/media", 201, new { id = "med_q", mime = "image/png", size = 4, alt = (string?)null });
        // A name with quotes (Windows can't store one on disk, so it comes with the stream, as from a web form).
        using var image = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);
        var media = await _social.Media.UploadAsync(image, new UploadOptions { FileName = "my \"best\" shot.png" }, Ct);
        Assert.Equal("med_q", media.Id);
        Assert.Contains("filename=\"my %22best%22 shot.png\"", Encoding.Latin1.GetString(_api.Seen[0].Body));
    }

    [Fact]
    public async Task Refuses_an_empty_file_before_sending_anything()
    {
        var dir = Directory.CreateTempSubdirectory("smcp-");
        try
        {
            var file = Path.Combine(dir.FullName, "empty.mp4");
            await File.WriteAllBytesAsync(file, [], Ct);
            var e = await Assert.ThrowsAsync<SocialMCPException>(() => _social.Media.UploadAsync(file, cancellationToken: Ct));
            Assert.Contains("empty.mp4 is empty", e.Message, StringComparison.Ordinal);
            using var nothing = new MemoryStream();
            var fromStream = await Assert.ThrowsAsync<SocialMCPException>(() => _social.Media.UploadAsync(nothing, new UploadOptions { FileName = "dot.png" }, Ct));
            Assert.Contains("dot.png is empty", fromStream.Message, StringComparison.Ordinal);
        }
        finally
        {
            dir.Delete(true);
        }
        Assert.Empty(_api.Seen);
    }

    [Fact]
    public async Task Sends_an_image_over_5_MB_through_the_upload_link()
    {
        _api.On("POST", "/api/v1/uploads", (s, ctx) => FakeApi.Send(ctx, 201,
            new { id = "upl_2", mediaId = "med_big", size = (long)s.Json!["size"]!, partSize = 8 * 1024 * 1024, parts = 1, uploadUrl = $"{_api.Origin}/u/upl_2", expiresAt = "2030-01-01T00:00:00.000Z" }));
        _api.On("PUT", "/u/upl_2/parts/1", 200, new { });
        _api.On("POST", "/u/upl_2/complete", 200, new { id = "med_big", mime = "image/png", size = 1, alt = (string?)null });
        using var big = new MemoryStream(new byte[5 * 1024 * 1024 + 1]);
        Assert.Equal("med_big", (await _social.Media.UploadAsync(big, new UploadOptions { FileName = "huge.png" }, Ct)).Id);
        Assert.Equal(5 * 1024 * 1024 + 1, _api.Seen.Single(s => s.Method == "PUT").Body.Length);
    }

    [Theory]
    [InlineData("application/octet-stream")]
    [InlineData("binary/octet-stream")]
    [InlineData("")]
    public async Task Goes_by_the_file_extension_when_the_content_type_says_nothing(string contentType)
    {
        _api.On("POST", "/api/v1/uploads", (_, ctx) => FakeApi.Send(ctx, 201,
            new { id = "upl_g", mediaId = "med_g", size = 4, partSize = 10, parts = 1, uploadUrl = $"{_api.Origin}/u/upl_g", expiresAt = "2030-01-01T00:00:00.000Z" }));
        _api.On("PUT", "/u/upl_g/parts/1", 200, new { });
        _api.On("POST", "/u/upl_g/complete", 200, new { id = "med_g", mime = "video/mp4", size = 4 });
        _api.On("POST", "/api/v1/media", 201, new { id = "med_i", mime = "image/png", size = 4 });

        using var video = new MemoryStream([1, 2, 3, 4]);
        Assert.Equal("med_g", (await _social.Media.UploadAsync(video, new UploadOptions { FileName = "clip.mp4", ContentType = contentType }, Ct)).Id);
        using var image = new MemoryStream([1, 2, 3, 4]);
        Assert.Equal("med_i", (await _social.Media.UploadAsync(image, new UploadOptions { FileName = "dot.png", ContentType = contentType }, Ct)).Id);
        Assert.Contains("Content-Type: image/png", Encoding.Latin1.GetString(_api.Seen[^1].Body));

        // An explicit video type wins over the name.
        using var named = new MemoryStream([1, 2, 3, 4]);
        Assert.Equal("med_g", (await _social.Media.UploadAsync(named, new UploadOptions { FileName = "recording.bin", ContentType = "video/mp4" }, Ct)).Id);
        Assert.Equal(2, _api.Seen.Count(s => s.Path == "/api/v1/uploads"));
    }

    [Theory]
    [InlineData(5, 10, 1)] // for another size
    [InlineData(25, 10, 2)] // too few parts: the end would be cut
    [InlineData(25, 10, 4)] // too many parts
    [InlineData(25, 0, 1)] // no part size
    public async Task Refuses_an_upload_link_that_does_not_fit_the_file(long size, long partSize, int parts)
    {
        _api.On("POST", "/api/v1/uploads", (_, ctx) => FakeApi.Send(ctx, 201,
            new { id = "upl_x", mediaId = "med_x", size, partSize, parts, uploadUrl = $"{_api.Origin}/u/upl_x", expiresAt = "2030-01-01T00:00:00.000Z" }));
        using var stream = new MemoryStream(new byte[25]);
        var e = await Assert.ThrowsAsync<SocialMCPException>(() => _social.Media.UploadAsync(stream, new UploadOptions { FileName = "demo.mp4" }, Ct));
        Assert.Contains("doesn't fit", e.Message, StringComparison.Ordinal);
        Assert.Equal(["/api/v1/uploads"], _api.Seen.Select(s => s.Path).ToArray());
    }

    [Fact]
    public async Task Gives_each_part_and_complete_ten_minutes_unless_the_upload_sets_its_own_timeout()
    {
        _api.On("POST", "/api/v1/uploads", (_, ctx) => FakeApi.Send(ctx, 201,
            new { id = "upl_s", mediaId = "med_s", size = 4, partSize = 10, parts = 1, uploadUrl = $"{_api.Origin}/u/upl_s", expiresAt = "2030-01-01T00:00:00.000Z" }));
        _api.On("PUT", "/u/upl_s/parts/1", async (_, ctx) =>
        {
            await Task.Delay(600, ctx.RequestAborted);
            await FakeApi.Send(ctx, 200, new { });
        });
        _api.On("POST", "/u/upl_s/complete", async (_, ctx) =>
        {
            await Task.Delay(600, ctx.RequestAborted);
            await FakeApi.Send(ctx, 200, new { id = "med_s", mime = "video/mp4", size = 4 });
        });

        // A client timeout made for quick API calls doesn't cut a slow part or complete short.
        using var quick = new SocialMCPClient(new SocialMCPClientOptions { ApiKey = "smcp_test", BaseUrl = _api.Url, Timeout = TimeSpan.FromMilliseconds(300), MaxRetries = 0 });
        using var video = new MemoryStream([1, 2, 3, 4]);
        Assert.Equal("med_s", (await quick.Media.UploadAsync(video, new UploadOptions { FileName = "clip.mp4" }, Ct)).Id);

        // A timeout set for this upload is kept.
        video.Position = 0;
        await Assert.ThrowsAsync<ApiTimeoutException>(() =>
            _social.Media.UploadAsync(video, new UploadOptions { FileName = "clip.mp4", Timeout = TimeSpan.FromMilliseconds(300), MaxRetries = 0 }, Ct));
    }

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
