using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SocialMCP;

/// <summary>
/// The SocialMCP API client. Create one and reuse it; it is safe to share between threads.
/// </summary>
/// <example>
/// <code>
/// var social = new SocialMCPClient(); // reads SOCIALMCP_API_KEY
/// await social.Posts.CreateAsync(new PostCreateParams { Text = "Shipped dark mode today", Networks = [Network.X, Network.LinkedIn] });
/// </code>
/// </example>
public sealed class SocialMCPClient : IDisposable
{
    /// <summary>The API's address when none is given.</summary>
    public const string DefaultBaseUrl = "https://getsocialmcp.com/api/v1";

    internal const string KeysUrl = "https://getsocialmcp.com/app/settings?section=developers";

    /// <summary>This library's version.</summary>
    public static string Version { get; } = ReadVersion();

    private static readonly HashSet<int> RetryStatuses = [408, 500, 502, 503, 504];

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly string _apiKey;
    private readonly KeyValuePair<string, string>[] _defaultHeaders;

    /// <summary>Creates a client that reads the API key from <c>SOCIALMCP_API_KEY</c>.</summary>
    public SocialMCPClient()
        : this(new SocialMCPClientOptions()) { }

    /// <summary>Creates a client with an API key.</summary>
    public SocialMCPClient(string apiKey)
        : this(new SocialMCPClientOptions { ApiKey = apiKey }) { }

    /// <summary>Creates a client with options.</summary>
    public SocialMCPClient(SocialMCPClientOptions options)
        : this(NewHttpClient(), options, ownsHttpClient: true) { }

    // A long-lived client: recycle pooled connections now and then so DNS changes are picked up.
    private static HttpClient NewHttpClient() =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }, disposeHandler: true)
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };

    /// <summary>
    /// Creates a client on an <see cref="HttpClient"/> you manage, for example one from <c>IHttpClientFactory</c>.
    /// The client never changes it, and doesn't dispose it.
    /// </summary>
    public SocialMCPClient(HttpClient httpClient, SocialMCPClientOptions? options = null)
        : this(httpClient, options ?? new SocialMCPClientOptions(), ownsHttpClient: false) { }

    private SocialMCPClient(HttpClient httpClient, SocialMCPClientOptions options, bool ownsHttpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        var apiKey = Env(options.ApiKey) ?? Env(Environment.GetEnvironmentVariable("SOCIALMCP_API_KEY"));
        if (apiKey is null)
        {
            if (ownsHttpClient) httpClient.Dispose();
            throw new SocialMCPException(
                $"No API key. Pass one to new SocialMCPClient(apiKey) or set the SOCIALMCP_API_KEY environment variable. Create a key at {KeysUrl}");
        }

        _apiKey = apiKey;
        _http = httpClient;
        _ownsHttp = ownsHttpClient;
        BaseUrl = (Env(options.BaseUrl) ?? Env(Environment.GetEnvironmentVariable("SOCIALMCP_BASE_URL")) ?? DefaultBaseUrl).TrimEnd('/');
        Timeout = options.Timeout ?? TimeSpan.FromSeconds(60);
        MaxRetries = options.MaxRetries ?? 2;
        if (Timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options), "Timeout must be positive.");
        if (MaxRetries < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxRetries can't be negative.");
        _defaultHeaders = [.. options.DefaultHeaders];

        Networks = new NetworkService(this);
        Settings = new SettingsService(this);
        Accounts = new AccountService(this);
        PostingTimes = new PostingTimeService(this);
        LoginLinks = new LoginLinkService(this);
        Posts = new PostService(this);
        Media = new MediaService(this);
        Uploads = new UploadService(this);
    }

    /// <summary>The API's address, e.g. https://getsocialmcp.com/api/v1.</summary>
    public string BaseUrl { get; }

    /// <summary>How long one attempt may take.</summary>
    public TimeSpan Timeout { get; }

    /// <summary>Retries after a network error, a timeout or a 5xx answer.</summary>
    public int MaxRetries { get; }

    /// <summary>Networks you can post to, with their limits.</summary>
    public NetworkService Networks { get; }

    /// <summary>Your posting settings.</summary>
    public SettingsService Settings { get; }

    /// <summary>Your connected social accounts.</summary>
    public AccountService Accounts { get; }

    /// <summary>Your posting slots: the times you like to post, filled like a queue.</summary>
    public PostingTimeService PostingTimes { get; }

    /// <summary>Links that open the dashboard already signed in.</summary>
    public LoginLinkService LoginLinks { get; }

    /// <summary>Post now, schedule, list, edit, cancel and delete posts.</summary>
    public PostService Posts { get; }

    /// <summary>Images and videos for your posts.</summary>
    public MediaService Media { get; }

    /// <summary>The raw upload API. Most people want <see cref="MediaService.UploadAsync(string, UploadOptions?, CancellationToken)"/>.</summary>
    public UploadService Uploads { get; }

    /// <summary>Who you are, your settings, connected accounts, and your plan with what you've used.</summary>
    public Task<MeResponse> GetMeAsync(RequestOptions? options = null, CancellationToken cancellationToken = default) =>
        SendAsync(new ApiRequest(HttpMethod.Get, "/me"), SocialMCPJsonContext.Default.MeResponse, options, cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    internal static HttpContent Json<T>(T body, JsonTypeInfo<T> typeInfo) =>
        new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, typeInfo))
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" } },
        };

    internal async Task<T> SendAsync<T>(ApiRequest req, JsonTypeInfo<T> typeInfo, RequestOptions? options, CancellationToken cancellationToken)
    {
        var text = await SendAsync(req, options, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(text))
            throw new SocialMCPException($"The API sent an empty answer to {req.Method} {req.Target}.");
        try
        {
            return JsonSerializer.Deserialize(text, typeInfo)
                ?? throw new SocialMCPException($"The API sent null to {req.Method} {req.Target}.");
        }
        catch (JsonException e)
        {
            throw new SocialMCPException($"Could not read the API's answer to {req.Method} {req.Target}: {e.Message}", e);
        }
    }

    internal async Task<string> SendAsync(ApiRequest req, RequestOptions? options, CancellationToken cancellationToken)
    {
        var maxRetries = options?.MaxRetries ?? MaxRetries;
        var timeout = options?.Timeout ?? Timeout;
        var url = req.Url ?? BaseUrl + req.Path + req.QueryString();

        for (var attempt = 0; ; attempt++)
        {
            SocialMCPException failure;
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                cts.CancelAfter(timeout);
                try
                {
                    using var message = Build(req, url);
                    using var res = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                    var text = await res.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                    if (res.IsSuccessStatusCode) return text;

                    var headers = CopyHeaders(res);
                    if (attempt < maxRetries && RetryStatuses.Contains((int)res.StatusCode))
                    {
                        await Task.Delay(RetryAfter(res) ?? Backoff(attempt), cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                    throw ApiException.Create(res.StatusCode, text, headers);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException e)
                {
                    // Our timeout, or the HttpClient's own Timeout.
                    failure = new ApiTimeoutException($"Request timed out after {timeout.TotalMilliseconds:0} ms.", e);
                }
                catch (HttpRequestException e)
                {
                    failure = new ApiConnectionException($"Could not reach SocialMCP: {e.Message}", e);
                }
                catch (IOException e)
                {
                    failure = new ApiConnectionException($"Could not reach SocialMCP: {e.Message}", e);
                }
            }

            if (attempt >= maxRetries) throw failure;
            await Task.Delay(Backoff(attempt), cancellationToken).ConfigureAwait(false);
        }
    }

    private HttpRequestMessage Build(ApiRequest req, string url)
    {
        var message = new HttpRequestMessage(req.Method, url) { Content = req.Content?.Invoke() };
        message.Headers.Accept.ParseAdd("application/json");
        // Upload links take no key and no client headers: the link is the permission.
        if (req.Url is null)
        {
            foreach (var (name, value) in _defaultHeaders)
            {
                message.Headers.Remove(name);
                message.Headers.TryAddWithoutValidation(name, value);
            }
            // Ours come last and win over default headers of the same name.
            message.Headers.Remove("User-Agent");
            message.Headers.TryAddWithoutValidation("User-Agent", $"socialmcp-dotnet/{Version}");
            message.Headers.Remove("X-SocialMCP-Client");
            message.Headers.TryAddWithoutValidation("X-SocialMCP-Client", $"dotnet/{Version}");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        }
        return message;
    }

    private static Dictionary<string, IReadOnlyList<string>> CopyHeaders(HttpResponseMessage res)
    {
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in res.Headers) headers[name] = [.. values];
        foreach (var (name, values) in res.Content.Headers) headers[name] = [.. values];
        return headers;
    }

    private static TimeSpan Backoff(int attempt)
    {
        var ms = Math.Min(500 * Math.Pow(2, attempt), 8000);
#pragma warning disable CA5394 // Jitter, not security.
        return TimeSpan.FromMilliseconds(ms * (0.75 + Random.Shared.NextDouble() * 0.25));
#pragma warning restore CA5394
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage res)
    {
        var h = res.Headers.RetryAfter;
        TimeSpan? wait = h?.Delta ?? (h?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
        if (wait is null) return null;
        var max = TimeSpan.FromSeconds(60);
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > max ? max : wait;
    }

    private static string? Env(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string ReadVersion()
    {
        var v = typeof(SocialMCPClient).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = v.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? v : v[..plus];
    }
}

internal sealed class ApiRequest(HttpMethod method, string path)
{
    public HttpMethod Method { get; } = method;
    public string Path { get; } = path;
    /// <summary>A full URL that takes no API key (upload links).</summary>
    public string? Url { get; init; }
    public IReadOnlyList<KeyValuePair<string, string?>>? Query { get; init; }
    /// <summary>Made fresh for every attempt, so a retry sends the body again.</summary>
    public Func<HttpContent>? Content { get; init; }

    public string Target => Url ?? Path;

    public string QueryString()
    {
        if (Query is null) return "";
        var sb = new StringBuilder();
        foreach (var (k, v) in Query)
        {
            if (v is null) continue;
            sb.Append(sb.Length == 0 ? '?' : '&').Append(Uri.EscapeDataString(k)).Append('=').Append(Uri.EscapeDataString(v));
        }
        return sb.ToString();
    }

    public static string Escape(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        return Uri.EscapeDataString(id);
    }
}
