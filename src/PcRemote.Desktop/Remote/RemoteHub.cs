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
    private readonly Dictionary<string, Action> _actions;
    private int _lastVolume = -1;

    /// <summary>Nombre de téléphones connectés (déclenché à chaque connexion / déconnexion).</summary>
    public event Action<int>? ClientsChanged;
    public int ClientCount => _clients.Count;

    /// <summary>Volume modifié depuis un téléphone (nouvelle valeur 0-100) : le PC affiche sa jauge à l'écran.</summary>
    public event Action<int>? VolumeChangedByRemote;

    public RemoteHub()
    {
        _actions = new()
        {
            ["volume.up"] = () => VolumeChangedByRemote?.Invoke(SystemVolume.Change(+VolumeStep)),
            ["volume.down"] = () => VolumeChangedByRemote?.Invoke(SystemVolume.Change(-VolumeStep)),
        };
    }

    /// <summary>Écran d'accueil envoyé au téléphone.</summary>
    private static object HomeScreen() => Ui.Screen(
        id: "home",
        title: "PC Remote",
        theme: Ui.Theme(font: "/fonts/JosefinSlab-Bold.ttf"),
        Ui.Group("Volume", icon: "volume",
            Ui.Button("volume.down", "Baisser le volume", icon: "−", repeat: true),
            Ui.Button("volume.up", "Monter le volume", icon: "+", repeat: true)));

    private Dictionary<string, object?> CurrentState() => new() { ["volume"] = SafeVolume() };

    public async Task HandleAsync(WebSocket socket, CancellationToken ct)
    {
        var client = new Client(socket);
        _clients[client.Id] = client;
        ClientsChanged?.Invoke(_clients.Count);
        try
        {
            await client.SendAsync(new { type = "render", screen = HomeScreen() }, ct);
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
