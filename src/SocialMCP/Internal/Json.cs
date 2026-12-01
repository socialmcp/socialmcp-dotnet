using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SocialMCP;

/// <summary>Dates go out as ISO 8601 in UTC with milliseconds, like JavaScript's toISOString().</summary>
internal static class Iso
{
    public static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static DateTimeOffset Parse(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)
            ? date
            : throw new JsonException($"\"{value}\" is not a date.");
}

internal sealed class IsoDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Iso.Parse(reader.GetString() ?? throw new JsonException("Expected a date."));

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Iso.Format(value));
}

internal sealed class SettingsUpdateJsonConverter : JsonConverter<SettingsUpdate>
{
    public override SettingsUpdate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, SettingsUpdate value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.Timezone is not null) writer.WriteString("timezone", value.Timezone);
        if (value.Locale is not null) writer.WriteString("locale", value.Locale);
        if (value.LatePolicy is not null) writer.WriteString("latePolicy", value.LatePolicy);
        if (value.LinkedInThreads is not null) writer.WriteString("linkedinThreads", value.LinkedInThreads);
        if (value.ApprovalMode is not null) writer.WriteString("approvalMode", value.ApprovalMode);
        if (value.DefaultNetworksSet)
        {
            if (value.DefaultNetworks is null)
            {
                writer.WriteNull("defaultNetworks");
            }
            else
            {
                writer.WriteStartArray("defaultNetworks");
                foreach (var n in value.DefaultNetworks) writer.WriteStringValue(n.Value);
                writer.WriteEndArray();
            }
        }
        writer.WriteEndObject();
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = true,
    Converters = [typeof(IsoDateTimeOffsetConverter)])]
[JsonSerializable(typeof(NetworksResponse))]
[JsonSerializable(typeof(AccountsResponse))]
[JsonSerializable(typeof(OpenResponse))]
[JsonSerializable(typeof(NextResponse))]
[JsonSerializable(typeof(ConnectBody))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(SettingsUpdate))]
[JsonSerializable(typeof(Account))]
[JsonSerializable(typeof(AccountUpdateParams))]
[JsonSerializable(typeof(Link))]
[JsonSerializable(typeof(SetPostingTimesParams))]
[JsonSerializable(typeof(SetPostingTimesResult))]
[JsonSerializable(typeof(LoginLinkCreateParams))]
[JsonSerializable(typeof(Post))]
[JsonSerializable(typeof(CreatedPost))]
[JsonSerializable(typeof(PostCreateParams))]
[JsonSerializable(typeof(PostUpdateParams))]
[JsonSerializable(typeof(PostPage))]
[JsonSerializable(typeof(DeletedPost))]
[JsonSerializable(typeof(Media))]
[JsonSerializable(typeof(MediaCreateParams))]
[JsonSerializable(typeof(Upload))]
[JsonSerializable(typeof(UploadCreateParams))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class SocialMCPJsonContext : JsonSerializerContext;
