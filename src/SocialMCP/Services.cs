using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SocialMCP;

/// <summary>Base of the client's resources.</summary>
public abstract class Service
{
    private protected Service(SocialMCPClient client) => Client = client;

    private protected SocialMCPClient Client { get; }

    /// <summary>The list an answer must have (System.Text.Json leaves a missing one null).</summary>
    private protected static IReadOnlyList<T> Required<T>(IReadOnlyList<T>? list, string field) =>
        list ?? throw new SocialMCPException($"Could not read the API's answer: it has no \"{field}\" list.");
}

/// <summary>Networks you can post to.</summary>
public sealed class NetworkService : Service
{
    internal NetworkService(SocialMCPClient client) : base(client) { }

    /// <summary>Networks you can post to, with their character and image limits.</summary>
    public async Task<IReadOnlyList<NetworkInfo>> ListAsync(RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        Required((await Client.SendAsync(new ApiRequest(HttpMethod.Get, "/networks"), SocialMCPJsonContext.Default.NetworksResponse, options, cancellationToken).ConfigureAwait(false)).Networks, "networks");
}

/// <summary>Your posting settings.</summary>
public sealed class SettingsService : Service
{
    internal SettingsService(SocialMCPClient client) : base(client) { }

    /// <summary>Your posting settings.</summary>
    public Task<Settings> GetAsync(RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        Client.SendAsync(new ApiRequest(HttpMethod.Get, "/settings"), SocialMCPJsonContext.Default.Settings, options, cancellationToken);

    /// <summary>Change posting settings. Only what you set changes.</summary>
    public Task<Settings> UpdateAsync(SettingsUpdate update, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        var req = new ApiRequest(HttpMethod.Patch, "/settings") { Content = () => SocialMCPClient.Json(update, SocialMCPJsonContext.Default.SettingsUpdate) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Settings, options, cancellationToken);
    }
}

/// <summary>Your connected social accounts.</summary>
public sealed class AccountService : Service
{
    internal AccountService(SocialMCPClient client) : base(client) { }

    /// <summary>Your connected social accounts.</summary>
    public async Task<IReadOnlyList<Account>> ListAsync(RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        Required((await Client.SendAsync(new ApiRequest(HttpMethod.Get, "/accounts"), SocialMCPJsonContext.Default.AccountsResponse, options, cancellationToken).ConfigureAwait(false)).Accounts, "accounts");

    /// <summary>Change an account's settings.</summary>
    public Task<Account> UpdateAsync(string id, AccountUpdateParams update, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        var req = new ApiRequest(HttpMethod.Patch, $"/accounts/{ApiRequest.Escape(id)}") { Content = () => SocialMCPClient.Json(update, SocialMCPJsonContext.Default.AccountUpdateParams) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Account, options, cancellationToken);
    }

    /// <summary>A single-use link (10 minutes) that opens the dashboard to connect an account on this network.</summary>
    public Task<Link> ConnectAsync(Network network, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var req = new ApiRequest(HttpMethod.Post, "/accounts/connect") { Content = () => SocialMCPClient.Json(new ConnectBody(network), SocialMCPJsonContext.Default.ConnectBody) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Link, options, cancellationToken);
    }
}

/// <summary>Your posting slots: the times you like to post, filled like a queue.</summary>
public sealed class PostingTimeService : Service
{
    internal PostingTimeService(SocialMCPClient client) : base(client) { }

    /// <summary>Set your posting slots on some accounts (every connected account when none are given). An empty list turns them off.</summary>
    public Task<SetPostingTimesResult> SetAsync(SetPostingTimesParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var req = new ApiRequest(HttpMethod.Put, "/posting-times") { Content = () => SocialMCPClient.Json(parameters, SocialMCPJsonContext.Default.SetPostingTimesParams) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.SetPostingTimesResult, options, cancellationToken);
    }

    /// <summary>Upcoming posting slots with no post yet, each with the accounts it is open on. Up to about two months at a time.</summary>
    public async Task<IReadOnlyList<OpenPostingTime>> ListOpenAsync(DateTimeOffset from, DateTimeOffset to, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var req = new ApiRequest(HttpMethod.Get, "/posting-times/open") { Query = [new("from", Iso.Format(from)), new("to", Iso.Format(to))] };
        return Required((await Client.SendAsync(req, SocialMCPJsonContext.Default.OpenResponse, options, cancellationToken).ConfigureAwait(false)).Open, "open");
    }

    /// <summary>The next open slot of each account, as <see cref="PostingSlot.Next"/> would use them. Nothing is saved.</summary>
    public async Task<IReadOnlyList<OpenPostingTime>> ListNextAsync(IEnumerable<string> accounts, int? units = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var req = new ApiRequest(HttpMethod.Get, "/posting-times/next")
        {
            Query = [new("accounts", string.Join(',', accounts)), new("units", units?.ToString(CultureInfo.InvariantCulture))],
        };
        return Required((await Client.SendAsync(req, SocialMCPJsonContext.Default.NextResponse, options, cancellationToken).ConfigureAwait(false)).Next, "next");
    }
}

/// <summary>Links that open the dashboard already signed in.</summary>
public sealed class LoginLinkService : Service
{
    internal LoginLinkService(SocialMCPClient client) : base(client) { }

    /// <summary>A single-use link (10 minutes) that opens the dashboard already signed in.</summary>
    public Task<Link> CreateAsync(LoginLinkCreateParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var body = parameters ?? new LoginLinkCreateParams();
        var req = new ApiRequest(HttpMethod.Post, "/login-links") { Content = () => SocialMCPClient.Json(body, SocialMCPJsonContext.Default.LoginLinkCreateParams) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Link, options, cancellationToken);
    }
}

/// <summary>Post now, schedule, list, edit, cancel and delete posts.</summary>
public sealed class PostService : Service
{
    internal PostService(SocialMCPClient client) : base(client) { }

    /// <summary>
    /// Post now, schedule, or put the post in your next posting slot. Length and limits are checked for every
    /// network before it's accepted. Safe to retry: an idempotency key is generated when you don't pass one,
    /// and the same key is sent on every retry.
    /// </summary>
    public Task<CreatedPost> CreateAsync(PostCreateParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var body = JsonSerializer.SerializeToNode(parameters, SocialMCPJsonContext.Default.PostCreateParams)!.AsObject();
        body["idempotencyKey"] = parameters.IdempotencyKey ?? Guid.NewGuid().ToString();
        var json = body.ToJsonString();
        var req = new ApiRequest(HttpMethod.Post, "/posts")
        {
            Content = () => new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.CreatedPost, options, cancellationToken);
    }

    /// <summary>
    /// One page of posts. Newest first; with <see cref="PostListParams.From"/> (a calendar range), earliest first;
    /// with <see cref="PostListParams.UpdatedSince"/>, least recently changed first.
    /// </summary>
    public Task<PostPage> ListAsync(PostListParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        ListAsync(parameters, parameters?.Cursor, options, cancellationToken);

    /// <summary>
    /// Every post matching <paramref name="parameters"/>, fetching pages as you go.
    /// <code>
    /// await foreach (var post in social.Posts.ListAutoPagingAsync(new() { Status = [PostStatus.Failed] }))
    ///     Console.WriteLine(post.Id);
    /// </code>
    /// </summary>
    public async IAsyncEnumerable<Post> ListAutoPagingAsync(
        PostListParams? parameters = null,
        RequestOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var cursor = parameters?.Cursor;
        do
        {
            var page = await ListAsync(parameters, cursor, options, cancellationToken).ConfigureAwait(false);
            foreach (var post in page.Posts) yield return post;
            cursor = page.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));
    }

    private Task<PostPage> ListAsync(PostListParams? p, string? cursor, RequestOptions? options, CancellationToken cancellationToken)
    {
        var req = new ApiRequest(HttpMethod.Get, "/posts")
        {
            Query =
            [
                new("from", p?.From is { } from ? Iso.Format(from) : null),
                new("to", p?.To is { } to ? Iso.Format(to) : null),
                new("updatedSince", p?.UpdatedSince is { } since ? Iso.Format(since) : null),
                new("status", p?.Status is { Count: > 0 } s ? string.Join(',', s.Select(x => x.Value)) : null),
                new("limit", p?.Limit?.ToString(CultureInfo.InvariantCulture)),
                new("cursor", cursor),
            ],
        };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.PostPage, options, cancellationToken);
    }

    /// <summary>A post and its result on each network.</summary>
    public Task<Post> GetAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        Client.SendAsync(new ApiRequest(HttpMethod.Get, $"/posts/{ApiRequest.Escape(id)}"), SocialMCPJsonContext.Default.Post, options, cancellationToken);

    /// <summary>Edit or reschedule a post that hasn't gone out.</summary>
    public Task<Post> UpdateAsync(string id, PostUpdateParams update, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        var req = new ApiRequest(HttpMethod.Patch, $"/posts/{ApiRequest.Escape(id)}") { Content = () => SocialMCPClient.Json(update, SocialMCPJsonContext.Default.PostUpdateParams) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Post, options, cancellationToken);
    }

    /// <summary>Remove a post from your calendar. With <see cref="PostDeleteParams.FromNetworks"/>, also delete what already went out.</summary>
    public Task<DeletedPost> DeleteAsync(string id, PostDeleteParams? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var req = new ApiRequest(HttpMethod.Delete, $"/posts/{ApiRequest.Escape(id)}")
        {
            Query = [new("fromNetworks", parameters is { FromNetworks: true } ? "true" : null)],
        };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.DeletedPost, options, cancellationToken);
    }

    /// <summary>Cancel what hasn't gone out yet.</summary>
    public Task<Post> CancelAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        Client.SendAsync(new ApiRequest(HttpMethod.Post, $"/posts/{ApiRequest.Escape(id)}/cancel"), SocialMCPJsonContext.Default.Post, options, cancellationToken);

    /// <summary>Post failed or missed networks now.</summary>
    public Task<Post> RetryAsync(string id, RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        Client.SendAsync(new ApiRequest(HttpMethod.Post, $"/posts/{ApiRequest.Escape(id)}/retry"), SocialMCPJsonContext.Default.Post, options, cancellationToken);
}

/// <summary>The raw upload API. Most people want <see cref="MediaService.UploadAsync(string, UploadOptions?, CancellationToken)"/>.</summary>
public sealed class UploadService : Service
{
    internal UploadService(SocialMCPClient client) : base(client) { }

    /// <summary>Start an upload: you get a link to send the file to in parts.</summary>
    public Task<Upload> CreateAsync(UploadCreateParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var req = new ApiRequest(HttpMethod.Post, "/uploads") { Content = () => SocialMCPClient.Json(parameters, SocialMCPJsonContext.Default.UploadCreateParams) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Upload, options, cancellationToken);
    }
}
