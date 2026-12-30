using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Azure.TestSite;

/// <summary>
/// Local websites under full control of the tests. Every "name.localhost" address is a separate site to
/// the browser and reaches this server without any network.
/// </summary>
public sealed class TestSiteServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    private int _port;

    private TestSiteServer(WebApplication app) => _app = app;

    /// <summary>Every page request in order, without background calls.</summary>
    public ConcurrentQueue<string> PageRequests { get; } = new();

    /// <summary>The persistent visitor cookie seen by each request to /visit.</summary>
    public ConcurrentQueue<string> Visitors { get; } = new();

    /// <summary>How many times each workload page has reported that its timer ran.</summary>
    public ConcurrentDictionary<string, int> Beats { get; } = new();

    public static async Task<TestSiteServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var site = new TestSiteServer(app);
        site.Map();
        await app.StartAsync();
        site._port = new Uri(app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First()).Port;
        return site;
    }

    public Uri Url(string site, string pathAndQuery) => new($"http://{site}.localhost:{_port}{pathAndQuery}");

    public async ValueTask DisposeAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await _app.StopAsync(stop.Token);
        await _app.DisposeAsync();
    }

    private void Map()
    {
        _app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                PageRequests.Enqueue($"{context.Request.Host.Host}{context.Request.Path}");
            }

            await next();
        });
        _app.MapGet("/plain", () => Html("Plain", """
            <input id="typed"><a id="new" target="_blank" href="/plain?new">new page</a>
            <script>
              window.clicks = 0; window.frames_ = 0; window.ticks = 0;
              addEventListener('mousedown', () => window.clicks++);
              setInterval(() => window.ticks++, 100);
              (function draw() { window.frames_++; requestAnimationFrame(draw); })();
            </script>
            """));
        _app.MapGet("/login", (HttpContext context, string @as) =>
        {
            context.Response.Cookies.Append("account", @as, new CookieOptions { MaxAge = TimeSpan.FromDays(30) });
            return Html("Signed in", $$"""
                <script>
                  localStorage.setItem('account', '{{@as}}');
                  const open = indexedDB.open('site', 1);
                  open.onupgradeneeded = () => open.result.createObjectStore('kv');
                  open.onsuccess = async () => {
                    const write = open.result.transaction('kv', 'readwrite');
                    write.objectStore('kv').put('{{@as}}', 'account');
                    write.oncomplete = async () => {
                      const cache = await caches.open('site');
                      await cache.put('/account', new Response('{{@as}}'));
                      window.stored = true;
                    };
                  };
                </script>
                """);
        });
        _app.MapGet("/whoami", (HttpContext context) => Html("Who am I", $$"""
            <script>
              window.answer = null;
              const open = indexedDB.open('site', 1);
              open.onupgradeneeded = () => open.result.createObjectStore('kv');
              open.onsuccess = () => {
                const read = open.result.transaction('kv').objectStore('kv').get('account');
                read.onsuccess = async () => {
                  const cached = await caches.match('/account');
                  window.answer = [
                    '{{context.Request.Cookies["account"] ?? "none"}}',
                    localStorage.getItem('account') ?? 'none',
                    read.result ?? 'none',
                    cached ? await cached.text() : 'none',
                  ].join(' ');
                };
              };
            </script>
            """));
        _app.MapGet("/visit", (HttpContext context) =>
        {
            var visitor = context.Request.Cookies["visitor"] ?? Guid.NewGuid().ToString("N")[..8];
            context.Response.Cookies.Append("visitor", visitor, new CookieOptions { MaxAge = TimeSpan.FromDays(30) });
            Visitors.Enqueue(visitor);
            var hue = Convert.ToInt32(visitor[..4], 16) % 360;
            return Html($"Visitor {visitor}", $$"""
                <style>body { background: hsl({{hue}} 60% 30%); color: white; font: 20px sans-serif }</style>
                <h1>Visitor {{visitor}}</h1><p id="clock"></p>
                <script>setInterval(() => clock.textContent = new Date().toLocaleTimeString(), 250)</script>
                """);
        });
        _app.MapGet("/status/{code:int}", (int code) => Results.Content($"<h1>{code}</h1>", "text/html", statusCode: code));
        _app.MapGet("/unfinished", async (HttpContext context) =>
        {
            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync("<h1>Still coming</h1>");
            await context.Response.Body.FlushAsync();
            await Task.Delay(Timeout.Infinite, context.RequestAborted).ContinueWith(_ => { });
        });
        _app.MapGet("/file.zip", () => Results.File("not really a zip"u8.ToArray(), "application/zip", "file.zip"));
        _app.MapGet("/work/{kind}", (string kind, string id) => Html($"{kind} {id}", Workloads.Get(kind, id)));
        _app.MapGet("/api/beat", (string id) =>
        {
            Beats.AddOrUpdate(id, 1, (_, n) => n + 1);
            return Results.NoContent();
        });
        _app.MapGet("/api/stream", async (HttpContext context) =>
        {
            context.Response.ContentType = "text/event-stream";
            string[] words = ["one", "page", "among", "many", "keeps", "talking", "while", "others", "load"];
            for (var i = 0; !context.RequestAborted.IsCancellationRequested; i++)
            {
                await context.Response.WriteAsync($"data: {words[i % words.Length]}\n\n");
                await context.Response.Body.FlushAsync();
                await Task.Delay(100, context.RequestAborted).ContinueWith(_ => { });
            }
        });
    }

    private static IResult Html(string title, string body) => Results.Content(
        $"<!doctype html><meta charset=utf-8><title>{title}</title><link rel=icon href=data:,><body>{body}</body>",
        "text/html; charset=utf-8");
}
