using System.IO;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace PcRemote.Desktop.Apps;

/// <summary>Le morceau en cours d'une application, tel que Windows le connaît.</summary>
/// <param name="Position">Position au moment de la lecture de l'état.</param>
public sealed record NowPlaying(string Title, string Artist, string Album, TimeSpan Position, TimeSpan Duration, bool Playing);

/// <summary>
/// Pilote une application de musique par les commandes multimédia de Windows (celles du panneau de volume
/// et des touches multimédia du clavier) : lecture, morceau suivant, position, pochette...
/// L'application reste où elle est : elle n'a jamais besoin d'être au premier plan.
/// </summary>
public sealed class MediaSession(Func<string, bool> appMatches)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private string? _coverKey;
    private byte[]? _cover;

    /// <summary>Pochette du morceau en cours (JPEG ou PNG), ou null.</summary>
    public byte[]? Cover => _cover;

    /// <summary>Change à chaque nouvelle pochette (sert à l'adresse de l'image, pour que le téléphone la recharge).</summary>
    public int CoverVersion { get; private set; }

    private async Task<GlobalSystemMediaTransportControlsSession?> SessionAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        return _manager.GetSessions().FirstOrDefault(s => appMatches(s.SourceAppUserModelId));
    }

    public async Task<bool> IsRunningAsync() => await SessionAsync() is not null;

    public async Task PlayPauseAsync() { if (await SessionAsync() is { } s) await s.TryTogglePlayPauseAsync(); }
    public async Task PlayAsync() { if (await SessionAsync() is { } s) await s.TryPlayAsync(); }
    public async Task NextAsync() { if (await SessionAsync() is { } s) await s.TrySkipNextAsync(); }
    public async Task PreviousAsync() { if (await SessionAsync() is { } s) await s.TrySkipPreviousAsync(); }

    /// <summary>Avance (ou recule si négatif) dans le morceau en cours.</summary>
    public async Task SeekByAsync(TimeSpan delta)
    {
        if (await SessionAsync() is not { } s) return;
        var t = s.GetTimelineProperties();
        await SeekAsync(s, CurrentPosition(t, s.GetPlaybackInfo()) + delta, t);
    }

    /// <summary>Va à une position du morceau en cours.</summary>
    public async Task SeekToAsync(TimeSpan position)
    {
        if (await SessionAsync() is { } s) await SeekAsync(s, position, s.GetTimelineProperties());
    }

    private static async Task SeekAsync(GlobalSystemMediaTransportControlsSession s, TimeSpan target, GlobalSystemMediaTransportControlsSessionTimelineProperties t)
    {
        var max = t.MaxSeekTime > TimeSpan.Zero ? t.MaxSeekTime : t.EndTime;
        if (max > TimeSpan.FromSeconds(1)) max -= TimeSpan.FromSeconds(1); // jamais tout au bout : le morceau passerait au suivant
        var clamped = target < t.MinSeekTime ? t.MinSeekTime : target > max ? max : target;
        await s.TryChangePlaybackPositionAsync(clamped.Ticks);
    }

    /// <summary>État du morceau en cours (et met à jour la pochette s'il a changé), ou null si l'application ne joue rien.</summary>
    public async Task<NowPlaying?> ReadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (await SessionAsync() is not { } s) return null;
            var media = await s.TryGetMediaPropertiesAsync();
            if (media is null) return null;
            var playback = s.GetPlaybackInfo();
            var t = s.GetTimelineProperties();

            var key = $"{media.Title}\n{media.Artist}\n{media.AlbumTitle}";
            if (key != _coverKey)
            {
                var cover = await ReadThumbnailAsync(media.Thumbnail);
                if (cover is not null || string.IsNullOrEmpty(media.Title))
                {
                    _coverKey = key;
                    _cover = cover;
                    CoverVersion++;
                }
            }

            var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            return new NowPlaying(media.Title ?? "", media.Artist ?? "", media.AlbumTitle ?? "",
                CurrentPosition(t, playback), t.EndTime - t.StartTime, playing);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Windows donne la position au moment de sa dernière mise à jour par l'application :
    /// pendant la lecture, on y ajoute le temps écoulé depuis.
    /// </summary>
    private static TimeSpan CurrentPosition(GlobalSystemMediaTransportControlsSessionTimelineProperties t, GlobalSystemMediaTransportControlsSessionPlaybackInfo playback)
    {
        var position = t.Position;
        if (playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && t.LastUpdatedTime.Year > 2000)
            position += DateTimeOffset.Now - t.LastUpdatedTime;
        var end = t.EndTime - t.StartTime;
        if (end > TimeSpan.Zero && position > end) position = end;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position;
    }

    private static async Task<byte[]?> ReadThumbnailAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            if (stream.Size is 0 or > 8_000_000) return null;
            using var input = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await input.CopyToAsync(ms);
            return ms.ToArray();
        }
        catch { return null; }
    }
}
