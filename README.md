# SocialMCP .NET SDK

[![NuGet](https://img.shields.io/nuget/v/SocialMCP.svg)](https://www.nuget.org/packages/SocialMCP)
[![CI](https://github.com/socialmcp/socialmcp-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/socialmcp/socialmcp-dotnet/actions/workflows/ci.yml)

Post and schedule to X (Twitter), LinkedIn and more from your .NET code. Write the post once; [SocialMCP](https://getsocialmcp.com) checks it fits every network, threads it where it can, and puts it on your calendar, where you can see and edit it before it goes out.

- Async all the way, with `CancellationToken` on every call
- No dependencies beyond .NET 8: `HttpClient` and `System.Text.Json` (trimming and AOT friendly)
- Safe retries: a post is never sent twice
- Large videos stream straight from disk
- Plays well with `IHttpClientFactory` and dependency injection

## Install

```bash
dotnet add package SocialMCP
```

## Get an API key

Sign up at [getsocialmcp.com](https://getsocialmcp.com) (start free, no card needed), connect your accounts, then create a key under [Settings → Developers](https://getsocialmcp.com/app/settings?section=developers).

```bash
export SOCIALMCP_API_KEY=smcp_...
```

## Post now

```csharp
using SocialMCP;

using var social = new SocialMCPClient(); // reads SOCIALMCP_API_KEY

var post = await social.Posts.CreateAsync(new PostCreateParams
{
    Text = "Shipped dark mode today 🌙",
    Networks = [Network.X, Network.LinkedIn],
});

foreach (var target in post.Targets)
    Console.WriteLine($"{target.Network}: {target.Status}");
```

## Examples

### A thread

On X, Bluesky and Threads each part is its own post in a chain. On LinkedIn the parts are joined into one post (you can change that in Settings).

```csharp
await social.Posts.CreateAsync(new PostCreateParams
{
    Parts =
    [
        new Part("We rebuilt our editor from scratch. Here is what we learned 🧵"),
        new Part("1. Start with the undo stack, not the toolbar."),
        new Part("2. Measure typing latency on the slowest laptop you can find."),
    ],
});
```

### Schedule it

```csharp
await social.Posts.CreateAsync(new PostCreateParams
{
    Text = "Our Black Friday sale starts now",
    ScheduledAt = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero),
});
```

### Put it in your next posting slot

Set the times you like to post once, and new posts fill the next free slot, like a queue.

```csharp
await social.PostingTimes.SetAsync(new SetPostingTimesParams
{
    Times = [new PostingTime("09:00", "mon", "tue", "wed", "thu", "fri")],
});

var post = await social.Posts.CreateAsync(new PostCreateParams
{
    Text = "Tip of the day: …",
    PostingTime = PostingSlot.Next,
});
Console.WriteLine(post.ScheduledAt);
```

### Images and videos

```csharp
var image = await social.Media.UploadAsync("screenshot.png", new UploadOptions { Alt = "The new dashboard in dark mode" });
var video = await social.Media.UploadAsync("demo.mp4", new UploadOptions { Alt = "A 30-second tour" }); // up to 1 GB

await social.Posts.CreateAsync(new PostCreateParams
{
    Parts = [new Part("Dark mode is here", image.Id)],
});

// Or from a link (Dropbox and Google Drive share links work too):
var fromLink = await social.Media.CreateAsync(new MediaCreateParams { Url = "https://example.com/launch.mp4" });
```

`Media.UploadAsync` takes a file path or any `Stream` (for a stream, pass `FileName` or `ContentType` so a video is recognised). Videos go up in parts, read from disk as they're sent, so a 1 GB file never sits in memory.

### An X Article

A long-form post with a title, written in Markdown: headings, bold, lists, quotes, code blocks, tables and images. Articles go to X only, on accounts with X Premium.

```csharp
var cover = await social.Media.UploadAsync("cover.png");

await social.Posts.CreateAsync(new PostCreateParams
{
    Article = new Article("How we cut our build time in half", cover.Id), // the cover is optional
    Text = "## The problem\n\nOur CI took **22 minutes**.\n\n- Cache the dependencies\n- Split the test suite",
    Networks = [Network.X],
});
```

To put an uploaded image in the body, give it a line of its own: `![What it shows]({image.Id} "Caption")`. `Accounts.ListAsync()` says which X accounts can publish Articles (`account.X.AllowsArticles`).

### A different version for each network

```csharp
await social.Posts.CreateAsync(new PostCreateParams
{
    Text = "v2.0 is out: faster sync, offline mode and a new API.",
    Overrides = new PostOverrides
    {
        LinkedIn = [new Part("Today we released v2.0. Three things our customers asked for most: …")],
    },
});
```

### List posts

```csharp
// One page
var page = await social.Posts.ListAsync(new PostListParams { Status = [PostStatus.Scheduled], Limit = 50 });

// Every page, fetched as you go
await foreach (var post in social.Posts.ListAutoPagingAsync(new PostListParams { Status = [PostStatus.Failed, PostStatus.Missed] }))
{
    await social.Posts.RetryAsync(post.Id);
}

// Catch every post that published or failed since you last checked
await foreach (var post in social.Posts.ListAutoPagingAsync(new PostListParams { UpdatedSince = lastChecked }))
{
    Console.WriteLine($"{post.Id}: {post.Status}");
    lastChecked = post.UpdatedAt; // least recently changed first, so this is where to pick up next time
}
```

### Edit, cancel, delete

```csharp
await social.Posts.UpdateAsync(post.Id, new PostUpdateParams
{
    Text = "Fixed a typo",
    ScheduledAt = DateTimeOffset.UtcNow.AddDays(1),
});
await social.Posts.CancelAsync(post.Id);
await social.Posts.DeleteAsync(post.Id, new PostDeleteParams { FromNetworks = true }); // also removes it from X, LinkedIn…
```

### Accounts, networks and settings

```csharp
var accounts = await social.Accounts.ListAsync();
var networks = await social.Networks.ListAsync(); // character limits, threads, images per post
var me = await social.GetMeAsync(); // you, your plan and what you've used this month
await social.Settings.UpdateAsync(new SettingsUpdate { Timezone = "Europe/Berlin" });

// A link that opens the dashboard to connect another account
var link = await social.Accounts.ConnectAsync(Network.LinkedIn);
```

### ASP.NET Core and dependency injection

```bash
dotnet add package SocialMCP.Extensions.DependencyInjection
```

```csharp
builder.Services.AddSocialMCP(options => options.ApiKey = builder.Configuration["SocialMCP:ApiKey"]);

app.MapPost("/announce", async (SocialMCPClient social, string text) =>
    await social.Posts.CreateAsync(new PostCreateParams { Text = text, PostingTime = PostingSlot.Next }));
```

`AddSocialMCP` registers the client on `IHttpClientFactory`, so connections are pooled and recycled for you. Without your own setup you can also pass any `HttpClient`: `new SocialMCPClient(httpClient, options)`.

## Errors

Every exception is a `SocialMCPException`. When the API says no, you get an `ApiException` with a stable `Code` to branch on:

```csharp
try
{
    await social.Posts.CreateAsync(new PostCreateParams { Text = longText, Networks = [Network.X] });
}
catch (RateLimitException)
{
    // A posting limit: the daily limit, or another post on that account too close in time
}
catch (ApiException e) when (e.Code == "too_long")
{
    Console.WriteLine($"{e.Message} {e.Details?["network"]}"); // "Too long for X (312/280)." x
}
```

| Status | Exception |
|---|---|
| 400 | `BadRequestException` |
| 401 | `AuthenticationException` |
| 403 | `PermissionDeniedException` |
| 404 | `NotFoundException` |
| 409 | `ConflictException` |
| 410 | `GoneException` |
| 413 | `PayloadTooLargeException` |
| 415 | `UnsupportedMediaTypeException` |
| 422 | `UnprocessableEntityException` |
| 429 | `RateLimitException` |
| 5xx | `InternalServerException` |
| no answer | `ApiConnectionException`, `ApiTimeoutException` |

`ApiException` also carries `StatusCode`, `Details` and the response `Headers`.

## Retries

Network errors, timeouts and 5xx answers are retried twice with backoff (and `Retry-After` is honoured). `Posts.CreateAsync` sends an idempotency key, so a retry never posts twice; set your own `IdempotencyKey` to make your own retries safe too. Posting limits (429) are not retried.

## Configuration

```csharp
using var social = new SocialMCPClient(new SocialMCPClientOptions
{
    ApiKey = "smcp_...", // default: SOCIALMCP_API_KEY
    BaseUrl = "https://getsocialmcp.com/api/v1", // default: SOCIALMCP_BASE_URL, then this
    Timeout = TimeSpan.FromSeconds(60), // per attempt
    MaxRetries = 2,
});

// Per call
await social.Posts.ListAsync(
    new PostListParams(),
    new RequestOptions { Timeout = TimeSpan.FromSeconds(5), MaxRetries = 0 },
    cancellationToken);
```

Objects the API returns are records. Fields this version doesn't know yet are kept in `AdditionalProperties`, so a newer API never breaks your code.

## Common questions

**Do I need my own X or LinkedIn developer app?**
No. You connect your accounts in [SocialMCP](https://getsocialmcp.com) once, with each network's normal sign-in, and the SDK posts to all of them with one SocialMCP API key. No developer accounts, app reviews or tokens to refresh.

**Which networks can I post to?**
X (Twitter), LinkedIn and Bluesky today, with more on the way. The API's networks list gives each one's character limit, thread support and images per post.

**What if a post is too long for one network?**
SocialMCP checks every part against each network's limits before it accepts the post, and the error says which network and part, and by how much. A post written in parts goes out as a thread where the network has threads, and as one post where it doesn't.

**Can I see or change a post before it goes out?**
Yes. Scheduled posts appear on your SocialMCP calendar, where you can edit, reschedule or cancel them, and the SDK can do the same from your code.

**Is it free?**
You can start free, no card needed. Paid plans are on the [pricing page](https://getsocialmcp.com/pricing).

**Can an AI agent post for me instead?**
Yes. Claude, ChatGPT, Cursor and other agents connect to the same account through the [SocialMCP MCP server](https://getsocialmcp.com/docs/mcp), so posts from your agent and from your code land on one calendar.

## Also available

[Node.js](https://github.com/socialmcp/socialmcp-node) · [Python](https://github.com/socialmcp/socialmcp-python) · [Go](https://github.com/socialmcp/socialmcp-go) · [PHP](https://github.com/socialmcp/socialmcp-php) · [Ruby](https://github.com/socialmcp/socialmcp-ruby) · [Java](https://github.com/socialmcp/socialmcp-java) · [Rust](https://github.com/socialmcp/socialmcp-rust) · [CLI](https://github.com/socialmcp/socialmcp-cli) · [n8n](https://github.com/socialmcp/n8n-nodes-socialmcp) · [Make](https://github.com/socialmcp/socialmcp-make) · [MCP server for AI agents](https://getsocialmcp.com/docs/mcp)

## Links

- [SocialMCP website](https://getsocialmcp.com)
- [API reference](https://getsocialmcp.com/docs/api)
- [Changelog](https://github.com/socialmcp/socialmcp-dotnet/blob/main/CHANGELOG.md)

## License

MIT
