using System.Net.Http.Headers;

namespace SocialMCP;

/// <summary>Images and videos for your posts.</summary>
public sealed class MediaService : Service
{
    /// <summary>Images up to this size go in one request; bigger files and videos go through an upload link in parts.</summary>
    public const long ImageLimit = 5 * 1024 * 1024;

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".mov"] = "video/quicktime",
    };

    // Content types that say nothing about the file: go by its extension instead.
    private static readonly HashSet<string> GenericTypes = new(StringComparer.OrdinalIgnoreCase) { "", "application/octet-stream", "binary/octet-stream" };

    // Sending a part takes as long as the connection needs.
    private static readonly TimeSpan PartTimeout = TimeSpan.FromMinutes(10);

    internal MediaService(SocialMCPClient client) : base(client) { }

    /// <summary>Add an image or video from a public https link (Dropbox and Google Drive share links work too).</summary>
    public Task<Media> CreateAsync(MediaCreateParams parameters, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var req = new ApiRequest(HttpMethod.Post, "/media") { Content = () => SocialMCPClient.Json(parameters, SocialMCPJsonContext.Default.MediaCreateParams) };
        return Client.SendAsync(req, SocialMCPJsonContext.Default.Media, options, cancellationToken);
    }

    /// <summary>
    /// Upload an image (JPG, PNG, WebP, GIF up to 5 MB) or a video (MP4 or MOV up to 1 GB) from disk and get its
    /// media id for posts. Videos are streamed in parts, so large files never sit in memory.
    /// </summary>
    /// <example>
    /// <code>
    /// var video = await social.Media.UploadAsync("demo.mp4", new() { Alt = "A 30-second demo of dark mode" });
    /// await social.Posts.CreateAsync(new() { Parts = [new Part("Dark mode is here", video.Id)] });
    /// </code>
    /// </example>
    public async Task<Media> UploadAsync(string path, UploadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var size = new FileInfo(path).Length; // Throws FileNotFoundException with the path.
        var name = options?.FileName ?? Path.GetFileName(path);
        Stream Open(long start, long length)
        {
            var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            fs.Seek(start, SeekOrigin.Begin);
            return new SliceStream(fs, length, ownsInner: true);
        }
        return await UploadAsync(Open, size, name, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Upload an image or a video from a stream, from its current position to its end. Pass
    /// <see cref="UploadOptions.FileName"/> or <see cref="UploadOptions.ContentType"/> so videos are recognised.
    /// A stream that can't seek is first copied to a temporary file. The stream is not disposed.
    /// </summary>
    public async Task<Media> UploadAsync(Stream stream, UploadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("The stream can't be read.", nameof(stream));
        var name = options?.FileName ?? (stream is FileStream fs ? Path.GetFileName(fs.Name) : "file");

        if (!stream.CanSeek)
        {
            // Retries and parts need to read the bytes again: keep them on disk, not in memory.
            var temp = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920,
                FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            await using (temp.ConfigureAwait(false))
            {
                await stream.CopyToAsync(temp, cancellationToken).ConfigureAwait(false);
                temp.Position = 0;
                return await UploadAsync(temp, options is null ? new UploadOptions { FileName = name } : Rename(options, name), cancellationToken).ConfigureAwait(false);
            }
        }

        var origin = stream.Position;
        Stream Open(long start, long length)
        {
            stream.Position = origin + start;
            return new SliceStream(stream, length, ownsInner: false);
        }
        return await UploadAsync(Open, stream.Length - origin, name, options, cancellationToken).ConfigureAwait(false);
    }

    private static UploadOptions Rename(UploadOptions o, string name) =>
        new() { Alt = o.Alt, ContentType = o.ContentType, FileName = name, MaxRetries = o.MaxRetries, Timeout = o.Timeout };

    private async Task<Media> UploadAsync(Func<long, long, Stream> open, long size, string name, UploadOptions? options, CancellationToken cancellationToken)
    {
        if (size == 0) throw new SocialMCPException($"{name} is empty (0 bytes): there is nothing to upload.");
        var type = Specific(options?.ContentType) ?? (Types.TryGetValue(Path.GetExtension(name), out var t) ? t : "");

        if (!type.StartsWith("video/", StringComparison.OrdinalIgnoreCase) && size <= ImageLimit)
        {
            var direct = new ApiRequest(HttpMethod.Post, "/media")
            {
                Content = () =>
                {
                    var form = new MultipartFormDataContent();
                    var file = new StreamContent(open(0, size));
                    file.Headers.ContentType = new MediaTypeHeaderValue(type.Length > 0 ? type : "application/octet-stream");
                    file.Headers.ContentLength = size;
                    file.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"file\"", FileName = Quote(name) };
                    form.Add(file);
                    if (options?.Alt is { } alt)
                    {
                        var altPart = new StringContent(alt);
                        altPart.Headers.ContentType = null;
                        altPart.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"alt\"" };
                        form.Add(altPart);
                    }
                    return form;
                },
            };
            return await Client.SendAsync(direct, SocialMCPJsonContext.Default.Media, options, cancellationToken).ConfigureAwait(false);
        }

        var upload = await Client.Uploads.CreateAsync(new UploadCreateParams { Size = size, Alt = options?.Alt }, options, cancellationToken).ConfigureAwait(false);
        CheckFits(upload, size);
        var link = upload.UploadUrl.TrimEnd('/');
        // Unless you set a timeout for this upload, each part (and complete, which puts the video together) gets
        // 10 minutes, or the client's timeout if that's longer.
        var partOptions = new RequestOptions
        {
            Timeout = options?.Timeout ?? (Client.Timeout > PartTimeout ? Client.Timeout : PartTimeout),
            MaxRetries = options?.MaxRetries,
        };
        for (var n = 1; n <= upload.Parts; n++)
        {
            var start = (n - 1) * upload.PartSize;
            var length = Math.Min(upload.PartSize, size - start);
            var part = new ApiRequest(HttpMethod.Put, "")
            {
                Url = $"{link}/parts/{n}",
                Content = () =>
                {
                    var content = new StreamContent(open(start, length));
                    content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    content.Headers.ContentLength = length;
                    return content;
                },
            };
            await Client.SendAsync(part, partOptions, cancellationToken).ConfigureAwait(false);
        }
        return await Client.SendAsync(new ApiRequest(HttpMethod.Post, "") { Url = $"{link}/complete" }, SocialMCPJsonContext.Default.Media, partOptions, cancellationToken).ConfigureAwait(false);
    }

    private static string? Specific(string? type) =>
        type is not null && !GenericTypes.Contains(type.Split(';')[0].Trim()) ? type : null;

    // The upload link must be for this file: its parts have to cover it exactly, or the video would be cut or padded.
    private static void CheckFits(Upload upload, long size)
    {
        if (upload.Size != size || upload.PartSize <= 0 || upload.Parts != (size + upload.PartSize - 1) / upload.PartSize)
            throw new SocialMCPException(
                $"The upload link doesn't fit this file ({size} bytes): it is for {upload.Size} bytes in {upload.Parts} parts of {upload.PartSize}. Nothing was sent.");
    }

    // .NET refuses a quote inside the quoted name (ArgumentException), so encode quotes and line breaks the way
    // browsers do.
    private static string Quote(string name) =>
        "\"" + name
            .Replace("\"", "%22", StringComparison.Ordinal)
            .Replace("\r", "%0D", StringComparison.Ordinal)
            .Replace("\n", "%0A", StringComparison.Ordinal)
            .Replace("\\", "\\\\", StringComparison.Ordinal) + "\"";
}

/// <summary>A read-only window of <c>length</c> bytes from the inner stream's current position.</summary>
internal sealed class SliceStream(Stream inner, long length, bool ownsInner) : Stream
{
    private long _read;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => length;
    public override long Position { get => _read; set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var n = inner.Read(buffer[..Clamp(buffer.Length)]);
        _read += n;
        return n;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var n = await inner.ReadAsync(buffer[..Clamp(buffer.Length)], cancellationToken).ConfigureAwait(false);
        _read += n;
        return n;
    }

    private int Clamp(int want) => (int)Math.Min(want, length - _read);

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && ownsInner) inner.Dispose();
        base.Dispose(disposing);
    }
}
