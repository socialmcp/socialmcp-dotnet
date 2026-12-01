using System.Net;
using System.Text.Json;

namespace SocialMCP;

/// <summary>Every exception this library throws.</summary>
public class SocialMCPException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SocialMCPException(string message, Exception? innerException = null)
        : base(message, innerException) { }
}

/// <summary>
/// The API answered with an error. Branch on <see cref="Code"/>: it is stable
/// (for example <c>too_long</c> or <c>account_not_connected</c>).
/// </summary>
public class ApiException : SocialMCPException
{
    /// <summary>The HTTP status of the answer.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>A stable error code, or <c>unknown</c> when the body wasn't the usual error JSON.</summary>
    public string Code { get; }

    /// <summary>More about the error, when the API gives it (for example the network and length for <c>too_long</c>).</summary>
    public IReadOnlyDictionary<string, JsonElement>? Details { get; }

    /// <summary>The response headers (names are case-insensitive).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; }

    /// <summary>Creates the exception.</summary>
    public ApiException(
        HttpStatusCode statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, JsonElement>? details = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Details = details;
        Headers = headers ?? new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
    }

    internal static ApiException Create(HttpStatusCode status, string body, IReadOnlyDictionary<string, IReadOnlyList<string>> headers)
    {
        var code = "unknown";
        var message = string.IsNullOrEmpty(body) ? $"HTTP {(int)status}" : body;
        Dictionary<string, JsonElement>? details = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("code", out var c)
                && c.ValueKind == JsonValueKind.String)
            {
                code = c.GetString()!;
                if (error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                    message = m.GetString()!;
                if (error.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Object)
                {
                    details = new Dictionary<string, JsonElement>();
                    foreach (var p in d.EnumerateObject()) details[p.Name] = p.Value.Clone();
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON: keep the body as the message.
        }

        return (int)status switch
        {
            400 => new BadRequestException(status, code, message, details, headers),
            401 => new AuthenticationException(status, code, message, details, headers),
            403 => new PermissionDeniedException(status, code, message, details, headers),
            404 => new NotFoundException(status, code, message, details, headers),
            409 => new ConflictException(status, code, message, details, headers),
            410 => new GoneException(status, code, message, details, headers),
            413 => new PayloadTooLargeException(status, code, message, details, headers),
            415 => new UnsupportedMediaTypeException(status, code, message, details, headers),
            422 => new UnprocessableEntityException(status, code, message, details, headers),
            429 => new RateLimitException(status, code, message, details, headers),
            >= 500 => new InternalServerException(status, code, message, details, headers),
            _ => new ApiException(status, code, message, details, headers),
        };
    }
}

#pragma warning disable CS1591 // The subclasses are documented by their names and the status they map to.
/// <summary>HTTP 400.</summary>
public class BadRequestException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 401: the API key is missing, wrong or revoked.</summary>
public class AuthenticationException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 403.</summary>
public class PermissionDeniedException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 404.</summary>
public class NotFoundException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 409.</summary>
public class ConflictException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 410.</summary>
public class GoneException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 413.</summary>
public class PayloadTooLargeException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 415.</summary>
public class UnsupportedMediaTypeException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 422: the request was understood but can't be done (for example <c>too_long</c>).</summary>
public class UnprocessableEntityException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>
/// HTTP 429: a posting limit (the daily limit, or another post on that account too close in time).
/// Not retried: it won't clear in seconds.
/// </summary>
public class RateLimitException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
/// <summary>HTTP 5xx.</summary>
public class InternalServerException(HttpStatusCode statusCode, string code, string message, IReadOnlyDictionary<string, JsonElement>? details = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? headers = null) : ApiException(statusCode, code, message, details, headers);
#pragma warning restore CS1591

/// <summary>The request never got an answer (network down, DNS, connection reset…).</summary>
public class ApiConnectionException : SocialMCPException
{
    /// <summary>Creates the exception.</summary>
    public ApiConnectionException(string message, Exception? innerException = null)
        : base(message, innerException) { }
}

/// <summary>The request took longer than the timeout.</summary>
public class ApiTimeoutException : ApiConnectionException
{
    /// <summary>Creates the exception.</summary>
    public ApiTimeoutException(string message, Exception? innerException = null)
        : base(message, innerException) { }
}
