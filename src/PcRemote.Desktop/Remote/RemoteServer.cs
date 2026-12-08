using System.Net.WebSockets;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PcRemote.Desktop.Settings;

namespace PcRemote.Desktop.Remote;

/// <summary>Serveur local auquel se connectent les téléphones (page de télécommande + WebSocket).</summary>
public sealed class RemoteServer(AppSettings settings, RemoteHub hub) : IAsyncDisposable
{
    /// <summary>Code de fermeture envoyé au téléphone quand sa clé d'appairage n'est pas (ou plus) valide.</summary>
    public const int UnpairedCloseCode = 4401;

    private WebApplication? _app;
    private CancellationTokenSource? _cts;

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseUrls($"http://0.0.0.0:{settings.Port}");
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

        app.MapGet("/", () => Results.Content(Page.Value, "text/html; charset=utf-8"));
        app.MapGet("/manifest.webmanifest", () => Embedded("manifest.webmanifest", "application/manifest+json"));
        app.MapGet("/fonts/{file}", (string file) => Resource($"fonts/{file}", "font/ttf"));
        app.MapGet("/apps/{file}", (string file) => Embedded($"apps/{file}", "image/svg+xml")); // icônes des applications
        app.MapGet("/ping", () => Results.Text("pcremote")); // l'app mobile s'en sert pour vérifier que le PC répond

        // Recherche faite par le PC pour le téléphone (ex. vidéos YouTube). Réservée aux téléphones associés.
        app.MapGet("/api/search/{name}", async (string name, HttpContext ctx) =>
        {
            if (!settings.IsValidToken(ctx.Request.Query["t"])) return Results.StatusCode(401);
            if (hub.GetSearch(name) is not { } search) return Results.NotFound();
            var query = ctx.Request.Query["q"].ToString().Trim();
            if (query.Length is 0 or > 200) return Results.BadRequest();
            try { return Results.Json(await search(query, ctx.RequestAborted)); }
            catch (Apps.SearchUnavailableException ex) { return Results.Problem(ex.Message, statusCode: 503); } // message affiché sur le téléphone
            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                return Results.Problem(L.T("search.failed"), statusCode: 502);
            }
        });

        // Explorateur de fichiers du PC (ex. choisir une vidéo à ouvrir dans VLC). Réservé aux téléphones associés.
        app.MapGet("/api/browse/{name}", async (string name, HttpContext ctx) =>
        {
            if (!settings.IsValidToken(ctx.Request.Query["t"])) return Results.StatusCode(401);
            if (hub.GetBrowse(name) is not { } browse) return Results.NotFound();
            var path = ctx.Request.Query["path"].ToString();
            var mode = ctx.Request.Query["mode"].ToString() is "folder" or "disc" ? ctx.Request.Query["mode"].ToString() : "file";
            if (path.Length > 1000) return Results.BadRequest();
            // Un dossier réseau ou un disque lent ne doit pas bloquer le serveur.
            var listing = Task.Run(() => browse(path, mode));
            if (await Task.WhenAny(listing, Task.Delay(TimeSpan.FromSeconds(8), ctx.RequestAborted)) != listing)
                return Results.Problem(L.T("browse.slow"), statusCode: 504);
            return Results.Json(await listing);
        });

        // Image fournie par le PC (ex. pochette du morceau en cours). Réservée aux téléphones associés.
        app.MapGet("/api/image/{name}", (string name, HttpContext ctx) =>
        {
            if (!settings.IsValidToken(ctx.Request.Query["t"])) return Results.StatusCode(401);
            if (hub.GetImage(name) is not { } bytes) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=86400"; // l'adresse change avec l'image (?v=...)
            var png = bytes.Length > 4 && bytes[0] == 0x89 && bytes[1] == 0x50;
            return Results.Bytes(bytes, png ? "image/png" : "image/jpeg");
        });

        app.Map("/ws", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            using var socket = await ctx.WebSockets.AcceptWebSocketAsync();

            if (!settings.IsValidToken(ctx.Request.Query["t"]))
            {
                await socket.CloseAsync((WebSocketCloseStatus)UnpairedCloseCode, "unpaired", CancellationToken.None);
                return;
            }
            await hub.HandleAsync(socket, ctx.RequestAborted);
        });

        _cts = new CancellationTokenSource();
        _ = Task.Run(() => hub.WatchStateAsync(_cts.Token));

        await app.StartAsync();
        _app = app;
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        if (_app is not null) await _app.DisposeAsync();
    }

    /// <summary>Page de télécommande, dans la langue du PC : ses textes (clés « phone.* ») y sont mis à la place de /*STRINGS*/{}.</summary>
    private static readonly Lazy<string> Page = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("wwwroot/index.html")!;
        var html = new System.IO.StreamReader(stream).ReadToEnd();
        return html
            .Replace("<html lang=\"fr\">", $"<html lang=\"{L.Language}\" dir=\"{(L.IsRightToLeft ? "rtl" : "ltr")}\">")
            .Replace("/*STRINGS*/{}", System.Text.Json.JsonSerializer.Serialize(L.Phone()));
    });

    private static IResult Embedded(string name, string contentType) => Resource($"wwwroot/{name}", contentType);

    private static IResult Resource(string logicalName, string contentType)
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(logicalName);
        return stream is null ? Results.NotFound() : Results.Stream(stream, contentType);
    }
}
