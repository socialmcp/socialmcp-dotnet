namespace SocialMCP;

/// <summary>How a <see cref="SocialMCPClient"/> connects. Every setting has a sensible default.</summary>
public sealed class SocialMCPClientOptions
{
    /// <summary>Your API key. Defaults to the <c>SOCIALMCP_API_KEY</c> environment variable.</summary>
    [System.Diagnostics.DebuggerBrowsable(System.Diagnostics.DebuggerBrowsableState.Never)]
    public string? ApiKey { get; set; }

    /// <summary>Defaults to <c>SOCIALMCP_BASE_URL</c>, then <c>https://getsocialmcp.com/api/v1</c>.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>How long one attempt may take before it is abandoned. Default 60 seconds.</summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>Retries after a network error, a timeout or a 5xx answer. Default 2.</summary>
    public int? MaxRetries { get; set; }

    /// <summary>Extra headers sent with every API request.</summary>
    public IDictionary<string, string> DefaultHeaders { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Settings for one call, overriding the client's.</summary>
public class RequestOptions
{
    /// <summary>How long one attempt may take.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Retries after a network error, a timeout or a 5xx answer.</summary>
    public int? MaxRetries { get; init; }
}

/// <summary>Options for <see cref="MediaService.UploadAsync(string, UploadOptions?, CancellationToken)"/>.</summary>
public class UploadOptions : RequestOptions
{
    /// <summary>What the image or video shows, for people who can't see it.</summary>
    public string? Alt { get; init; }

    /// <summary>Defaults to the file's name (needed for a <see cref="Stream"/> to tell image from video).</summary>
    public string? FileName { get; init; }

    /// <summary>Defaults from the file name (jpg, png, webp, gif, mp4, mov), as does a generic type like application/octet-stream. A video/* type means a video.</summary>
    public string? ContentType { get; init; }
}
