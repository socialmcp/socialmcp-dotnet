using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SocialMCP.Tests;

/// <summary>A request the fake API received.</summary>
public sealed record Seen(string Method, string Path, string Query, IHeaderDictionary Headers, byte[] Body)
{
    public JsonNode? Json => Headers.ContentType.ToString().StartsWith("application/json", StringComparison.Ordinal)
        ? JsonNode.Parse(Body)
        : null;

    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v.ToString() : null;
}

/// <summary>A real HTTP server (Kestrel on a free local port) standing in for the SocialMCP API.</summary>
public sealed class FakeApi : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly List<Route> _routes = [];
    private readonly object _lock = new();

    public ConcurrentQueue<Seen> SeenQueue { get; } = new();
    public IReadOnlyList<Seen> Seen => [.. SeenQueue];
    public string Origin { get; }
    public string Url => Origin + "/api/v1";

    private sealed class Route(string method, Func<string, bool> match, Func<Seen, HttpContext, Task> handler, int times)
    {
        public string Method { get; } = method;
        public Func<string, bool> Match { get; } = match;
        public Func<Seen, HttpContext, Task> Handler { get; } = handler;
        public int Times { get; set; } = times;
    }

    private FakeApi(WebApplication app, string origin)
    {
        _app = app;
        Origin = origin;
    }

    public static async Task<FakeApi> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        FakeApi? api = null;
        app.Run(ctx => api!.HandleAsync(ctx));
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        api = new FakeApi(app, address.TrimEnd('/'));
        return api;
    }

    private async Task HandleAsync(HttpContext ctx)
    {
        using var ms = new MemoryStream();
        await ctx.Request.Body.CopyToAsync(ms);
        var seen = new Seen(ctx.Request.Method, ctx.Request.Path.Value ?? "", ctx.Request.QueryString.Value?.TrimStart('?') ?? "",
            new HeaderDictionary(ctx.Request.Headers.ToDictionary(h => h.Key, h => h.Value)), ms.ToArray());
        SeenQueue.Enqueue(seen);
        Route? route;
        lock (_lock)
        {
            route = _routes.FirstOrDefault(r => r.Method == seen.Method && r.Match(seen.Path));
            if (route is not null && --route.Times <= 0) _routes.Remove(route);
        }
        if (route is null)
        {
            await Send(ctx, 404, new { error = new { code = "no_route", message = $"{seen.Method} {seen.Path}" } });
            return;
        }
        await route.Handler(seen, ctx);
    }

    /// <summary>Answer <paramref name="times"/> requests (default: all) to method + path with a handler.</summary>
    public void On(string method, string path, Func<Seen, HttpContext, Task> handler, int times = int.MaxValue) =>
        Add(method, p => p == path, handler, times);

    public void On(string method, Regex path, Func<Seen, HttpContext, Task> handler, int times = int.MaxValue) =>
        Add(method, path.IsMatch, handler, times);

    /// <summary>Answer with a status, a JSON body and headers.</summary>
    public void On(string method, string path, int status, object body, Dictionary<string, string>? headers = null, int times = int.MaxValue) =>
        On(method, path, (_, ctx) => Send(ctx, status, body, headers), times);

    private void Add(string method, Func<string, bool> match, Func<Seen, HttpContext, Task> handler, int times)
    {
        lock (_lock) _routes.Add(new Route(method, match, handler, times));
    }

    public static async Task Send(HttpContext ctx, int status, object body, Dictionary<string, string>? headers = null)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json";
        foreach (var (k, v) in headers ?? []) ctx.Response.Headers[k] = v;
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(body), Encoding.UTF8);
    }

    public static object Post(string id = "pst_1", string status = "scheduled") => new
    {
        id,
        status,
        kind = "post",
        parts = new[] { new { text = "hello" } },
        scheduledAt = "2030-01-01T09:00:00.000Z",
        slotAt = (string?)null,
        splitFrom = (string?)null,
        publishedAt = (string?)null,
        updatedAt = "2030-01-01T08:15:00.000Z",
        createdVia = "api",
        createdByAgent = (string?)null,
        needsApproval = false,
        targets = Array.Empty<object>(),
    };

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
