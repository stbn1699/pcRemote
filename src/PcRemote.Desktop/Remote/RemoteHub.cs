using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using PcRemote.Desktop.Audio;

namespace PcRemote.Desktop.Remote;

/// <summary>
/// Gère les téléphones connectés : leur envoie l'écran à afficher et l'état (volume...),
/// et exécute les actions qu'ils déclenchent.
/// </summary>
public sealed class RemoteHub
{
    private const int VolumeStep = 2;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, Client> _clients = new();
    private readonly ConcurrentDictionary<string, Action<string?>> _actions = new();
    private readonly ConcurrentDictionary<string, Func<string, CancellationToken, Task<object>>> _searches = new();
    private readonly ConcurrentDictionary<string, Action<JsonElement>> _messages = new();
    private int _lastVolume = -1;
    private object _screen = Screens.Home();

    /// <summary>Nombre de téléphones connectés (déclenché à chaque connexion / déconnexion).</summary>
    public event Action<int>? ClientsChanged;
    public int ClientCount => _clients.Count;

    /// <summary>Volume modifié depuis un téléphone (nouvelle valeur 0-100) : le PC affiche sa jauge à l'écran.</summary>
    public event Action<int>? VolumeChangedByRemote;

    public RemoteHub()
    {
        Register("volume.up", () => VolumeChangedByRemote?.Invoke(SystemVolume.Change(+VolumeStep)));
        Register("volume.down", () => VolumeChangedByRemote?.Invoke(SystemVolume.Change(-VolumeStep)));
        Register("home", () => _ = ShowScreenAsync(Screens.Home()));
    }

    /// <summary>Associe une action (envoyée par un bouton du téléphone) à ce qu'elle fait sur le PC.</summary>
    public void Register(string action, Action handler) => _actions[action] = _ => handler();

    /// <summary>Action qui reçoit une valeur choisie sur le téléphone (ex. l'identifiant de la vidéo touchée).</summary>
    public void Register(string action, Action<string?> handler) => _actions[action] = handler;

    /// <summary>Recherche proposée au téléphone (ex. "youtube") : servie par /api/search/{name}?q=...</summary>
    public void RegisterSearch(string name, Func<string, CancellationToken, Task<object>> search) => _searches[name] = search;

    /// <summary>
    /// Message envoyé en continu par le téléphone (ex. "mouse" pour les mouvements du trackpad) : traité tel quel,
    /// sans renvoyer l'état aux téléphones à chaque message.
    /// </summary>
    public void RegisterMessage(string type, Action<JsonElement> handler) => _messages[type] = handler;

    public Func<string, CancellationToken, Task<object>>? GetSearch(string name) => _searches.GetValueOrDefault(name);

    /// <summary>Change l'écran affiché sur tous les téléphones (et celui des prochains qui se connectent).</summary>
    public async Task ShowScreenAsync(object screen)
    {
        _screen = screen;
        var message = new { type = "render", screen };
        foreach (var c in _clients.Values)
            try { await c.SendAsync(message, CancellationToken.None); } catch { /* client en cours de déconnexion */ }
    }

    private Dictionary<string, object?> CurrentState() => new() { ["volume"] = SafeVolume() };

    public async Task HandleAsync(WebSocket socket, CancellationToken ct)
    {
        var client = new Client(socket);
        _clients[client.Id] = client;
        ClientsChanged?.Invoke(_clients.Count);
        try
        {
            await client.SendAsync(new { type = "render", screen = _screen }, ct);
            await client.SendAsync(new { type = "state", values = CurrentState() }, ct);

            var buffer = new byte[4096];
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, ct);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                await OnMessageAsync(Encoding.UTF8.GetString(ms.ToArray()), ct);
            }
        }
        catch (WebSocketException) { /* téléphone déconnecté */ }
        catch (OperationCanceledException) { }
        finally
        {
            _clients.TryRemove(client.Id, out _);
            ClientsChanged?.Invoke(_clients.Count);
            if (socket.State == WebSocketState.Open)
                try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); } catch { }
        }
    }

    private async Task OnMessageAsync(string text, CancellationToken ct)
    {
        string? action, value = null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var type = doc.RootElement.GetProperty("type").GetString();
            if (type != "action")
            {
                if (type is not null && _messages.TryGetValue(type, out var handle))
                    try { handle(doc.RootElement); }
                    catch (Exception ex) { Console.WriteLine($"Erreur sur le message {type} : {ex.Message}"); }
                return;
            }
            action = doc.RootElement.GetProperty("action").GetString();
            if (doc.RootElement.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String) value = v.GetString();
        }
        catch (Exception) { return; }

        if (action is null || !_actions.TryGetValue(action, out var run))
        {
            Console.WriteLine($"Action inconnue : {action}");
            return;
        }

        try { run(value); }
        catch (Exception ex) { Console.WriteLine($"Erreur sur {action} : {ex.Message}"); }

        await BroadcastStateIfChangedAsync(ct, force: true);
    }

    /// <summary>Surveille le volume pour que le téléphone suive aussi les changements faits depuis le PC.</summary>
    public async Task WatchStateAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        while (await timer.WaitForNextTickAsync(ct))
            if (!_clients.IsEmpty) await BroadcastStateIfChangedAsync(ct);
    }

    private async Task BroadcastStateIfChangedAsync(CancellationToken ct, bool force = false)
    {
        var volume = SafeVolume();
        if (!force && volume == _lastVolume) return;
        _lastVolume = volume;

        var message = new { type = "state", values = new { volume } };
        foreach (var c in _clients.Values)
            try { await c.SendAsync(message, ct); } catch { /* client en cours de déconnexion */ }
    }

    /// <summary>Déconnecte tous les téléphones (ex. après changement de la clé d'appairage).</summary>
    public async Task DisconnectAllAsync(WebSocketCloseStatus status, string reason)
    {
        foreach (var c in _clients.Values)
            try { await c.CloseAsync(status, reason); } catch { }
    }

    private static int SafeVolume()
    {
        try { return SystemVolume.Get(); } catch { return -1; }
    }

    private sealed class Client(WebSocket socket)
    {
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        public Guid Id { get; } = Guid.NewGuid();

        public async Task SendAsync(object message, CancellationToken ct)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(message, Json);
            await _sendLock.WaitAsync(ct);
            try { await socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct); }
            finally { _sendLock.Release(); }
        }

        public Task CloseAsync(WebSocketCloseStatus status, string reason) =>
            socket.CloseOutputAsync(status, reason, CancellationToken.None);
    }
}
