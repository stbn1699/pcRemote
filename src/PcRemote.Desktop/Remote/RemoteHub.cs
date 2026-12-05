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
    private readonly ConcurrentDictionary<string, Action> _actions = new();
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
    public void Register(string action, Action handler) => _actions[action] = handler;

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
        string? action;
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.GetProperty("type").GetString() != "action") return;
            action = doc.RootElement.GetProperty("action").GetString();
        }
        catch (Exception) { return; }

        if (action is null || !_actions.TryGetValue(action, out var run))
        {
            Console.WriteLine($"Action inconnue : {action}");
            return;
        }

        try { run(); }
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
