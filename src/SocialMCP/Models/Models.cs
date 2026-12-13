using System.Text.Json;
using System.Text.Json.Serialization;

namespace SocialMCP;

/// <summary>
/// Base of every object the API returns. Fields this version doesn't know yet are kept in
/// <see cref="AdditionalProperties"/>, so a newer API never breaks parsing.
/// </summary>
public abstract record ApiObject
{
    /// <summary>Fields the API sent that this version of the library has no property for.</summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

/// <summary>A network you can post to, with its limits.</summary>
public sealed record NetworkInfo : ApiObject
{
    /// <summary>The network.</summary>
    public Network Id { get; init; }
    /// <summary>Its name, e.g. LinkedIn.</summary>
    public string Name { get; init; } = "";
    /// <summary>Characters per post (per part in a thread).</summary>
    public int CharacterLimit { get; init; }
    /// <summary>Takes threads: several parts posted as a chain.</summary>
    public bool Threads { get; init; }
    /// <summary>Images per post (per part in a thread).</summary>
    public int MaxImages { get; init; }
    /// <summary>Takes a PDF document in a post (LinkedIn shows it as a carousel).</summary>
    public bool Documents { get; init; }
    /// <summary>Has Articles: long-form posts with a title, written in Markdown (X, for accounts with an X subscription).</summary>
    public bool Articles { get; init; }
}

/// <summary>Your posting settings.</summary>
public sealed record Settings : ApiObject
{
    /// <summary>e.g. Europe/London.</summary>
    public string Timezone { get; init; } = "";
    /// <summary>e.g. en.</summary>
    public string Locale { get; init; } = "";
    /// <summary>How late a delayed post may still go out: 30m, 2h, 6h, always, or ask (never post late).</summary>
    public string LatePolicy { get; init; } = "";
    /// <summary>LinkedIn has no threads: combine the parts into one post, or post the first part only (combine, first).</summary>
    [JsonPropertyName("linkedinThreads")]
    public string LinkedInThreads { get; init; } = "";
    /// <summary>Where posts go when no network is named; null = every connected account.</summary>
    public IReadOnlyList<Network>? DefaultNetworks { get; init; }
    /// <summary>auto, or ask_first: posts made by agents wait for approval in the dashboard.</summary>
    public string ApprovalMode { get; init; } = "";
}

/// <summary>Changes to your settings. Only what you set is sent.</summary>
[JsonConverter(typeof(SettingsUpdateJsonConverter))]
public sealed class SettingsUpdate
{
    private IReadOnlyList<Network>? _defaultNetworks;

    /// <summary>e.g. Europe/Berlin.</summary>
    public string? Timezone { get; init; }
    /// <summary>e.g. de.</summary>
    public string? Locale { get; init; }
    /// <summary>30m, 2h, 6h, always or ask.</summary>
    public string? LatePolicy { get; init; }
    /// <summary>combine or first.</summary>
    public string? LinkedInThreads { get; init; }
    /// <summary>auto or ask_first.</summary>
    public string? ApprovalMode { get; init; }

    /// <summary>Where posts go when no network is named. Set it to null to post to every connected account.</summary>
    public IReadOnlyList<Network>? DefaultNetworks
    {
        get => _defaultNetworks;
        init { _defaultNetworks = value; DefaultNetworksSet = true; }
    }

    internal bool DefaultNetworksSet { get; private set; }
}

/// <summary>A posting slot: a time of day (24-hour, in your timezone) on some days of the week.</summary>
public sealed record PostingTime : ApiObject
{
    /// <summary>Creates a posting slot.</summary>
    public PostingTime() { }

    /// <summary>Creates a posting slot, e.g. <c>new PostingTime("09:00", "mon", "wed", "fri")</c>.</summary>
    public PostingTime(string time, params string[] days)
    {
        Time = time;
        Days = days;
    }

    /// <summary>e.g. 09:00.</summary>
    public string Time { get; init; } = "";
    /// <summary>mon, tue, wed, thu, fri, sat, sun.</summary>
    public IReadOnlyList<string> Days { get; init; } = [];
}

/// <summary>A connected social account.</summary>
public sealed record Account : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    public Network Network { get; init; }
    public string? Username { get; init; }
    public string? DisplayName { get; init; }
    public string? AvatarUrl { get; init; }
    /// <summary>active, expiring, expired, revoked, error or disconnected.</summary>
    public string Status { get; init; } = "";
    public DateTimeOffset? TokenExpiresAt { get; init; }
    public DateTimeOffset ConnectedAt { get; init; }
    /// <summary>X only: the subscription and whether long posts are allowed.</summary>
    public AccountX? X { get; init; }
    /// <summary>When you usually post here. null: not set up yet; empty: none.</summary>
    public IReadOnlyList<PostingTime>? PostingTimes { get; init; }
#pragma warning restore CS1591
}

/// <summary>An X account's subscription and long-post setting.</summary>
public sealed record AccountX : ApiObject
{
#pragma warning disable CS1591
    public string? Subscription { get; init; }
    /// <summary>auto, on or off.</summary>
    public string LongPosts { get; init; } = "";
    public bool? AllowsLongPosts { get; init; }
    /// <summary>Whether the account can publish X Articles (it has an X subscription).</summary>
    public bool AllowsArticles { get; init; }
#pragma warning restore CS1591
}

/// <summary>Changes to an account.</summary>
public sealed class AccountUpdateParams
{
    /// <summary>Allow posts over 280 characters on X: auto (follow the X subscription), on or off.</summary>
    public string? XLongPosts { get; init; }
}

/// <summary>A single-use link (10 minutes).</summary>
public sealed record Link : ApiObject
{
#pragma warning disable CS1591
    public string Url { get; init; } = "";
    public DateTimeOffset ExpiresAt { get; init; }
#pragma warning restore CS1591
}

/// <summary>An upcoming posting slot with no post yet, and the accounts it is open on.</summary>
public sealed record OpenPostingTime : ApiObject
{
    /// <summary>The posting slot.</summary>
    public DateTimeOffset At { get; init; }
    /// <summary>Accounts the slot is open on.</summary>
    public IReadOnlyList<string> AccountIds { get; init; } = [];
}

/// <summary>Your posting slots, on some accounts.</summary>
public sealed class SetPostingTimesParams
{
    /// <summary>The slots. An empty list turns them off.</summary>
    public required IReadOnlyList<PostingTime> Times { get; init; }
    /// <summary>Account ids. Default: every connected account.</summary>
    public IReadOnlyList<string>? Accounts { get; init; }
}

/// <summary>The result of setting posting slots.</summary>
public sealed record SetPostingTimesResult : ApiObject
{
    /// <summary>The accounts, with their new slots.</summary>
    public IReadOnlyList<Account> Accounts { get; init; } = [];
    /// <summary>Upcoming posts moved to another slot.</summary>
    public int Moved { get; init; }
    /// <summary>Posts left with no slot that keep their time.</summary>
    public int Kept { get; init; }
}

/// <summary>Options for a login link.</summary>
public sealed class LoginLinkCreateParams
{
    /// <summary>/app, /app?post={id} or /app/settings.</summary>
    public string? Path { get; init; }
}

/// <summary>
/// Makes a part an X Article: a long-form post with a title, for X accounts with an X subscription. The part's
/// text is the body in Markdown: # and ## headings, **bold**, *italic*, ~~strikethrough~~, links, lists,
/// &gt; quotes, --- dividers, code blocks, tables, $$ LaTeX $$, an uploaded image as ![description](mediaId "caption")
/// on its own line, and a link to a post on X on its own line to embed it. An Article is a single part. Other
/// networks have no Articles: leave them out, or give them their own version in overrides.
/// </summary>
public sealed record Article : ApiObject
{
    /// <summary>Creates an empty article.</summary>
    public Article() { }

    /// <summary>Creates an article, e.g. <c>new Article("How we cut our build time in half", cover.Id)</c>.</summary>
    public Article(string title, string? cover = null)
    {
        Title = title;
        Cover = cover;
    }

    /// <summary>Up to 300 characters.</summary>
    public string Title { get; init; } = "";
    /// <summary>The cover image: an id from <see cref="MediaService"/>.</summary>
    public string? Cover { get; init; }
}

/// <summary>One post in a thread (or the only one).</summary>
public sealed record Part : ApiObject
{
    /// <summary>Creates an empty part.</summary>
    public Part() { }

    /// <summary>Creates a part, e.g. <c>new Part("Dark mode is here", image.Id)</c>.</summary>
    public Part(string text, params string[] mediaIds)
    {
        Text = text;
        MediaIds = mediaIds.Length > 0 ? mediaIds : null;
    }

    /// <summary>The text. For an Article, its body in Markdown.</summary>
    public string Text { get; init; } = "";
    /// <summary>
    /// Ids from <see cref="MediaService"/>: images, or one video. For an Article this is worked out for you: its
    /// cover and the images in its text.
    /// </summary>
    public IReadOnlyList<string>? MediaIds { get; init; }
    /// <summary>Publish this part as an X Article with this title.</summary>
    public Article? Article { get; init; }
}

/// <summary>TikTok posting options.</summary>
public sealed record TikTokOptions : ApiObject
{
#pragma warning disable CS1591
    /// <summary>PUBLIC_TO_EVERYONE, MUTUAL_FOLLOW_FRIENDS, FOLLOWER_OF_CREATOR or SELF_ONLY.</summary>
    public string Privacy { get; init; } = "";
    public bool AllowComment { get; init; }
    public bool AllowDuet { get; init; }
    public bool AllowStitch { get; init; }
    public bool OwnBrand { get; init; }
    public bool BrandedContent { get; init; }
    public bool AiGenerated { get; init; }
    /// <summary>Must be true.</summary>
    public bool Consent { get; init; }
#pragma warning restore CS1591
}

/// <summary>A network's own version of the post. LinkedIn takes a single part.</summary>
public sealed record PostOverrides : ApiObject
{
#pragma warning disable CS1591
    public IReadOnlyList<Part>? X { get; init; }
    [JsonPropertyName("linkedin")]
    public IReadOnlyList<Part>? LinkedIn { get; init; }
    public IReadOnlyList<Part>? Facebook { get; init; }
    public IReadOnlyList<Part>? Instagram { get; init; }
    public IReadOnlyList<Part>? Threads { get; init; }
    [JsonPropertyName("tiktok")]
    public IReadOnlyList<Part>? TikTok { get; init; }
#pragma warning restore CS1591
}

/// <summary>A post's result on one account.</summary>
public sealed record Target : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    public string AccountId { get; init; } = "";
    public Network Network { get; init; }
    /// <summary>The account's name.</summary>
    public string? Account { get; init; }
    /// <summary>pending, publishing, published, failed, missed or canceled.</summary>
    public string Status { get; init; } = "";
    public IReadOnlyList<Part> Parts { get; init; } = [];
    [JsonPropertyName("tiktok")]
    public TikTokOptions? TikTok { get; init; }
    /// <summary>Link to the live post (the first post of a thread).</summary>
    public string? Url { get; init; }
    public int PartsPublished { get; init; }
    public TargetError? Error { get; init; }
    public int Attempts { get; init; }
    public DateTimeOffset? NextAttemptAt { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
#pragma warning restore CS1591
}

/// <summary>Why a network said no.</summary>
public sealed record TargetError : ApiObject
{
#pragma warning disable CS1591
    public string Code { get; init; } = "";
    public string? Message { get; init; }
#pragma warning restore CS1591
}

/// <summary>A post and its result on each network.</summary>
public record Post : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    public PostStatus Status { get; init; }
    /// <summary>post, thread or article. Kinds the API adds later are kept as they come.</summary>
    public string Kind { get; init; } = "";
    public IReadOnlyList<Part> Parts { get; init; } = [];
    public DateTimeOffset ScheduledAt { get; init; }
    /// <summary>The posting slot this post was put in. null when the post has a time of its own.</summary>
    public DateTimeOffset? SlotAt { get; init; }
    /// <summary>Set when this post was split off another one because its accounts' posting slots differ.</summary>
    public string? SplitFrom { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    /// <summary>The last time anything about the post changed: edited, moved, or a network's result (published, failed…).</summary>
    public DateTimeOffset UpdatedAt { get; init; }
    /// <summary>mcp, api, cli, n8n, make or dashboard.</summary>
    public string CreatedVia { get; init; } = "";
    public string? CreatedByAgent { get; init; }
    public bool NeedsApproval { get; init; }
    /// <summary>Each network's result.</summary>
    public IReadOnlyList<Target> Targets { get; init; } = [];
#pragma warning restore CS1591
}

/// <summary>A new post.</summary>
public sealed record CreatedPost : Post
{
    /// <summary>With <see cref="PostingSlot.Next"/>: posts split off for accounts whose next slots differ.</summary>
    public IReadOnlyList<Post>? AlsoCreated { get; init; }
}

/// <summary>What to post, where and when.</summary>
public sealed class PostCreateParams
{
    /// <summary>Shorthand for a single-part post.</summary>
    public string? Text { get; init; }
    /// <summary>With <see cref="Text"/>: publish it as an X Article with this title (the text is its body in Markdown).</summary>
    public Article? Article { get; init; }
    /// <summary>One item per post in a thread, on networks that take threads.</summary>
    public IReadOnlyList<Part>? Parts { get; init; }
    /// <summary>Defaults to your default networks (Settings).</summary>
    public IReadOnlyList<Network>? Networks { get; init; }
    /// <summary>Specific account ids, instead of networks.</summary>
    public IReadOnlyList<string>? Accounts { get; init; }
    /// <summary>When to post. Leave it out to post now.</summary>
    public DateTimeOffset? ScheduledAt { get; init; }
    /// <summary><see cref="PostingSlot.Next"/> for each account's next open posting slot, or one open slot.</summary>
    public PostingSlot? PostingTime { get; init; }
    /// <summary>A network's own version of the post.</summary>
    public PostOverrides? Overrides { get; init; }
    /// <summary>Sending the same key again returns the first post instead of posting twice. Generated for you when left out.</summary>
    public string? IdempotencyKey { get; init; }
    /// <summary>TikTok options, by account id.</summary>
    [JsonPropertyName("tiktok")]
    public IReadOnlyDictionary<string, TikTokOptions>? TikTok { get; init; }
}

/// <summary>Changes to a post that hasn't gone out. Only what you set is sent.</summary>
public sealed class PostUpdateParams
{
#pragma warning disable CS1591
    /// <summary>New text. An Article keeps its title and cover; to change those, send <see cref="Parts"/> with an article.</summary>
    public string? Text { get; init; }
    public IReadOnlyList<Part>? Parts { get; init; }
    public DateTimeOffset? ScheduledAt { get; init; }
    /// <summary><see cref="PostingSlot.Next"/> for the next slot open on all its accounts, or one open slot.</summary>
    public PostingSlot? PostingTime { get; init; }
    public PostOverrides? Overrides { get; init; }
    [JsonPropertyName("tiktok")]
    public IReadOnlyDictionary<string, TikTokOptions>? TikTok { get; init; }
#pragma warning restore CS1591
}

/// <summary>Filters for listing posts.</summary>
public sealed class PostListParams
{
    /// <summary>A calendar range: with it, posts come earliest first; otherwise newest first.</summary>
    public DateTimeOffset? From { get; init; }
    /// <summary>End of the calendar range.</summary>
    public DateTimeOffset? To { get; init; }
    /// <summary>
    /// Only posts changed at or after this time (see <see cref="Post.UpdatedAt"/>), least recently changed first:
    /// pass the <see cref="Post.UpdatedAt"/> of the last post you saw to catch everything that published, failed or changed since.
    /// </summary>
    public DateTimeOffset? UpdatedSince { get; init; }
    /// <summary>Only posts with these statuses.</summary>
    public IReadOnlyList<PostStatus>? Status { get; init; }
    /// <summary>1–500.</summary>
    public int? Limit { get; init; }
    /// <summary>From <see cref="PostPage.NextCursor"/>.</summary>
    public string? Cursor { get; init; }
}

/// <summary>One page of posts.</summary>
public sealed record PostPage : ApiObject
{
    /// <summary>The posts.</summary>
    public IReadOnlyList<Post> Posts { get; init; } = [];
    /// <summary>Pass it as <see cref="PostListParams.Cursor"/> for the next page; null on the last page.</summary>
    public string? NextCursor { get; init; }
}

/// <summary>Options for deleting a post.</summary>
public sealed class PostDeleteParams
{
    /// <summary>Also delete what already went out on the networks.</summary>
    public bool FromNetworks { get; init; }
}

/// <summary>A copy of a post on a network.</summary>
public sealed record LiveCopy : ApiObject
{
#pragma warning disable CS1591
    public Network Network { get; init; }
    public string AccountId { get; init; } = "";
    public string? Url { get; init; }
#pragma warning restore CS1591
}

/// <summary>The result of deleting a post.</summary>
public sealed record DeletedPost : ApiObject
{
    /// <summary>Always true.</summary>
    public bool Deleted { get; init; }
    /// <summary>Live copies that were removed from the networks.</summary>
    public IReadOnlyList<LiveCopy> DeletedFrom { get; init; } = [];
    /// <summary>Live copies still on the networks.</summary>
    public IReadOnlyList<LiveCopy> StillLive { get; init; } = [];
}

/// <summary>An image or video you can attach to posts.</summary>
public sealed record Media : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    public string Mime { get; init; } = "";
    public long Size { get; init; }
    public string? Alt { get; init; }
    /// <summary>Videos only, like the fields after it.</summary>
    public double? DurationSeconds { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public double? FrameRate { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
#pragma warning restore CS1591
}

/// <summary>An image or video from a public https link.</summary>
public sealed class MediaCreateParams
{
    /// <summary>A public https link (Dropbox and Google Drive share links work too).</summary>
    public required string Url { get; init; }
    /// <summary>What it shows, for people who can't see it.</summary>
    public string? Alt { get; init; }
}

/// <summary>A started upload.</summary>
public sealed record Upload : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    /// <summary>The id the media will have once the upload is complete.</summary>
    public string MediaId { get; init; } = "";
    public long Size { get; init; }
    /// <summary>Send the file in parts of this many bytes (the last one smaller).</summary>
    public long PartSize { get; init; }
    public int Parts { get; init; }
    /// <summary>PUT each part to {UploadUrl}/parts/{n}, then POST {UploadUrl}/complete. No API key: the link is the permission.</summary>
    public string UploadUrl { get; init; } = "";
    public DateTimeOffset ExpiresAt { get; init; }
#pragma warning restore CS1591

    /// <summary>The upload without its link: the link is the permission to send the file, so it stays out of logs.</summary>
    public override string ToString() =>
        $"Upload {{ Id = {Id}, MediaId = {MediaId}, Size = {Size}, PartSize = {PartSize}, Parts = {Parts}, ExpiresAt = {ExpiresAt:O} }}";
}

/// <summary>Start an upload.</summary>
public sealed class UploadCreateParams
{
    /// <summary>The file's size in bytes.</summary>
    public required long Size { get; init; }
    /// <summary>What it shows, for people who can't see it.</summary>
    public string? Alt { get; init; }
}

/// <summary>Who you are, your settings, connected accounts, and your plan with what you've used.</summary>
public sealed record MeResponse : ApiObject
{
#pragma warning disable CS1591
    public MeUser User { get; init; } = new();
    public MeSession Session { get; init; } = new();
    public Settings Settings { get; init; } = new();
    public IReadOnlyList<Account> Accounts { get; init; } = [];
    /// <summary>Networks you can connect and post to now.</summary>
    public IReadOnlyList<Network> ConnectableNetworks { get; init; } = [];
    public PlanUsage Plan { get; init; } = new();
    public Billing Billing { get; init; } = new();
#pragma warning restore CS1591
}

/// <summary>You.</summary>
public sealed record MeUser : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Email { get; init; } = "";
    public string Plan { get; init; } = "";
    /// <summary>user or admin.</summary>
    public string Role { get; init; } = "";
    public bool Paused { get; init; }
#pragma warning restore CS1591
}

/// <summary>How you're signed in.</summary>
public sealed record MeSession : ApiObject
{
    /// <summary>Opened from a link an agent was given.</summary>
    public bool Limited { get; init; }
}

/// <summary>Your plan, its limits (null = no limit) and what you've used.</summary>
public sealed record PlanUsage : ApiObject
{
#pragma warning disable CS1591
    public PlanInfo Plan { get; init; } = new();
    public PlanLimits Limits { get; init; } = new();
    /// <summary>The day the usage counts (in your timezone).</summary>
    public string Day { get; init; } = "";
    /// <summary>The month the usage counts.</summary>
    public string Month { get; init; } = "";
    public PlanUsed Used { get; init; } = new();
#pragma warning restore CS1591
}

/// <summary>A plan.</summary>
public sealed record PlanInfo : ApiObject
{
#pragma warning disable CS1591
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
#pragma warning restore CS1591
}

/// <summary>Plan limits. null means no limit.</summary>
public sealed record PlanLimits : ApiObject
{
#pragma warning disable CS1591
    public int? ProfilesPerNetwork { get; init; }
    public IReadOnlyDictionary<string, int?>? PostsPerDayPerProfile { get; init; }
    public int? PostsPerDay { get; init; }
    public int? PostsPerMonthPerNetwork { get; init; }
    public int? XPostsPerMonth { get; init; }
    public int? XLinkPostsPerMonth { get; init; }
    public int? XPostsEver { get; init; }
    public bool Images { get; init; }
    /// <summary>Minutes between two posts on the same account, by network.</summary>
    public IReadOnlyDictionary<string, int?>? MinutesBetweenPosts { get; init; }
#pragma warning restore CS1591
}

/// <summary>What you've used.</summary>
public sealed record PlanUsed : ApiObject
{
#pragma warning disable CS1591
    public int Today { get; init; }
    public int XPostsThisMonth { get; init; }
    public int XLinkPostsThisMonth { get; init; }
    public IReadOnlyDictionary<string, int>? PostsThisMonthByNetwork { get; init; }
#pragma warning restore CS1591
}

/// <summary>Your subscription.</summary>
public sealed record Billing : ApiObject
{
#pragma warning disable CS1591
    /// <summary>Whether paid plans can be bought now.</summary>
    public bool Available { get; init; }
    public bool Subscribed { get; init; }
    /// <summary>e.g. active or past_due.</summary>
    public string? Status { get; init; }
    public DateTimeOffset? PeriodEnd { get; init; }
    public bool CancelAtPeriodEnd { get; init; }
#pragma warning restore CS1591
}

internal sealed record NetworksResponse(IReadOnlyList<NetworkInfo> Networks);
internal sealed record AccountsResponse(IReadOnlyList<Account> Accounts);
internal sealed record OpenResponse(IReadOnlyList<OpenPostingTime> Open);
internal sealed record NextResponse(IReadOnlyList<OpenPostingTime> Next);
internal sealed record ConnectBody(Network Network);
