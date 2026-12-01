using System.Text.Json;
using System.Text.Json.Serialization;

namespace SocialMCP;

/// <summary>
/// A social network. Use the known values (<see cref="X"/>, <see cref="LinkedIn"/>…), or any string the API
/// adds later: unknown values are kept, never rejected.
/// </summary>
[JsonConverter(typeof(NetworkJsonConverter))]
public readonly record struct Network(string Value)
{
    /// <summary>X (Twitter).</summary>
    public static Network X { get; } = new("x");
    /// <summary>LinkedIn.</summary>
    public static Network LinkedIn { get; } = new("linkedin");
    /// <summary>Bluesky.</summary>
    public static Network Bluesky { get; } = new("bluesky");
    /// <summary>Facebook.</summary>
    public static Network Facebook { get; } = new("facebook");
    /// <summary>Instagram.</summary>
    public static Network Instagram { get; } = new("instagram");
    /// <summary>Threads.</summary>
    public static Network Threads { get; } = new("threads");
    /// <summary>TikTok.</summary>
    public static Network TikTok { get; } = new("tiktok");

    /// <summary>The value on the wire, e.g. <c>linkedin</c>.</summary>
    public override string ToString() => Value ?? string.Empty;

    /// <summary>A network from its wire value.</summary>
    public static implicit operator Network(string value) => new(value);
}

/// <summary>Where a post is in its life. Unknown values the API adds later are kept.</summary>
[JsonConverter(typeof(PostStatusJsonConverter))]
public readonly record struct PostStatus(string Value)
{
#pragma warning disable CS1591
    public static PostStatus Scheduled { get; } = new("scheduled");
    public static PostStatus Publishing { get; } = new("publishing");
    public static PostStatus Published { get; } = new("published");
    public static PostStatus Partial { get; } = new("partial");
    public static PostStatus Failed { get; } = new("failed");
    public static PostStatus Missed { get; } = new("missed");
    public static PostStatus Canceled { get; } = new("canceled");
#pragma warning restore CS1591

    /// <summary>The value on the wire, e.g. <c>scheduled</c>.</summary>
    public override string ToString() => Value ?? string.Empty;

    /// <summary>A status from its wire value.</summary>
    public static implicit operator PostStatus(string value) => new(value);
}

/// <summary>
/// Which posting slot a post goes in: <see cref="Next"/> (each account's next open slot), or one open slot
/// from <see cref="PostingTimeService.ListOpenAsync"/>.
/// </summary>
[JsonConverter(typeof(PostingSlotJsonConverter))]
public readonly record struct PostingSlot
{
    private PostingSlot(DateTimeOffset? at) => At = at;

    /// <summary>The slot's time, or null for <see cref="Next"/>.</summary>
    public DateTimeOffset? At { get; }

    /// <summary>Each account's next open posting slot.</summary>
    public static PostingSlot Next { get; } = new(null);

    /// <summary>One open posting slot.</summary>
    public static PostingSlot Slot(DateTimeOffset at) => new(at);

    /// <summary>One open posting slot.</summary>
    public static implicit operator PostingSlot(DateTimeOffset at) => new(at);

    /// <summary><c>next</c>, or the slot as ISO 8601.</summary>
    public override string ToString() => At is { } at ? Iso.Format(at) : "next";
}

internal sealed class NetworkJsonConverter : JsonConverter<Network>
{
    public override Network Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetString() ?? string.Empty);
    public override void Write(Utf8JsonWriter writer, Network value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value);
}

internal sealed class PostStatusJsonConverter : JsonConverter<PostStatus>
{
    public override PostStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetString() ?? string.Empty);
    public override void Write(Utf8JsonWriter writer, PostStatus value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value);
}

internal sealed class PostingSlotJsonConverter : JsonConverter<PostingSlot>
{
    public override PostingSlot Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var s = reader.GetString();
        return s is null or "next" ? PostingSlot.Next : PostingSlot.Slot(Iso.Parse(s));
    }

    public override void Write(Utf8JsonWriter writer, PostingSlot value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
