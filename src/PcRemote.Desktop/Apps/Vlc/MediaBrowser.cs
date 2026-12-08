using System.IO;
using System.Runtime.InteropServices;

namespace PcRemote.Desktop.Apps.Vlc;

/// <summary>Un élément de l'explorateur du téléphone.</summary>
/// <param name="Kind">"place", "drive", "disc", "folder", "video", "audio", "image" ou "playlist".</param>
/// <param name="Info">Ligne sous le nom (ex. « Disque local · 120 Go libres », « DVD vidéo »).</param>
/// <param name="Disabled">Visible mais pas ouvrable (ex. lecteur sans disque).</param>
public sealed record BrowseEntry(string Name, string Path, string Kind, string? Info = null, bool Disabled = false);

/// <summary>Contenu d'un dossier, ou la racine (Path vide) : emplacements usuels et lecteurs.</summary>
/// <param name="Parent">Dossier parent ("" : la racine), ou null à la racine.</param>
/// <param name="Info">Ex. « 12 vidéos · 3 dossiers ».</param>
public sealed record BrowseResult(string Path, string Title, string? Parent, string? Info, IReadOnlyList<BrowseEntry> Entries);

/// <summary>Média reconnu à son extension.</summary>
public enum MediaKind { None, Video, Audio, Image, Playlist }

/// <summary>
/// Explorateur de fichiers du PC pour le téléphone : on y choisit un fichier, un dossier ou un disque à ouvrir dans VLC.
/// Il ne montre que les dossiers et les médias (vidéo, musique, images, listes de lecture), jamais le contenu des fichiers.
/// </summary>
public static class MediaBrowser
{
    private const int MaxEntries = 1500;

    private static readonly HashSet<string> Video = Set("mp4 m4v mkv avi mov wmv flv webm mpg mpeg mpe ts m2ts mts vob 3gp 3g2 ogv divx xvid rm rmvb asf f4v");
    private static readonly HashSet<string> Audio = Set("mp3 flac wav ogg oga opus m4a aac wma alac aiff aif ape mka mid midi wv ac3 dts");
    private static readonly HashSet<string> Image = Set("jpg jpeg png gif bmp webp tif tiff");
    private static readonly HashSet<string> Playlist = Set("m3u m3u8 pls xspf cue");

    private static HashSet<string> Set(string list) => new(list.Split(' ').Select(e => "." + e), StringComparer.OrdinalIgnoreCase);

    public static MediaKind KindOf(string? pathOrUri)
    {
        if (string.IsNullOrEmpty(pathOrUri)) return MediaKind.None;
        var ext = System.IO.Path.GetExtension(Uri.UnescapeDataString(pathOrUri.Split('?', '#')[0]));
        return Video.Contains(ext) ? MediaKind.Video : Audio.Contains(ext) ? MediaKind.Audio
             : Image.Contains(ext) ? MediaKind.Image : Playlist.Contains(ext) ? MediaKind.Playlist : MediaKind.None;
    }

    /// <param name="mode">"file" : dossiers et médias ; "folder" : dossiers seulement ; "disc" : lecteurs de disques.</param>
    public static BrowseResult Browse(string? path, string mode)
    {
        if (string.IsNullOrWhiteSpace(path)) return Root(mode);
        if (Normalize(path) is not { } dir || !Directory.Exists(dir)) return Root(mode);

        var entries = new List<BrowseEntry>();
        int folders = 0, media = 0;
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, RecurseSubdirectories = false };
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", options).OrderBy(p => p, NaturalOrder.Instance))
            {
                if (entries.Count >= MaxEntries) break;
                if (System.IO.Path.GetFileName(sub).StartsWith('.')) continue; // dossiers cachés à la mode Unix (.git, .cache...)
                entries.Add(new BrowseEntry(System.IO.Path.GetFileName(sub), sub, "folder"));
                folders++;
            }
            foreach (var file in Directory.EnumerateFiles(dir, "*", options).OrderBy(p => p, NaturalOrder.Instance))
            {
                var kind = KindOf(file);
                if (kind == MediaKind.None) continue;
                media++;
                if (mode == "folder" || entries.Count >= MaxEntries) continue; // en mode dossier, on compte seulement
                entries.Add(new BrowseEntry(System.IO.Path.GetFileName(file), file, kind.ToString().ToLowerInvariant(), Size(file)));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }

        var parent = Directory.GetParent(dir)?.FullName ?? "";
        var title = System.IO.Path.GetFileName(dir.TrimEnd('\\')) is { Length: > 0 } name ? name : DriveTitle(dir);
        var info = string.Join(" · ", new[] { Count(media, "browse.media"), Count(folders, "browse.folders") }.Where(s => s is not null));
        return new BrowseResult(dir, title, parent, info.Length > 0 ? info : L.T("browse.noMedia"), entries);
    }

    /// <summary>Dossier demandé par le téléphone, vérifié : chemin complet sur un lecteur du PC (pas d'adresse réseau \\serveur).</summary>
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\") || path.Contains('\0')) return null;
        try
        {
            var full = System.IO.Path.GetFullPath(path);
            return System.IO.Path.IsPathRooted(full) && full.Length >= 3 && full[1] == ':' ? full : null;
        }
        catch { return null; }
    }

    // ---- Racine -------------------------------------------------------------

    private static BrowseResult Root(string mode)
    {
        var entries = new List<BrowseEntry>();
        if (mode != "disc")
        {
            foreach (var (name, folder) in Places())
                if (folder is not null && Directory.Exists(folder)) entries.Add(new BrowseEntry(name, folder, "place"));
        }
        foreach (var drive in DriveInfo.GetDrives())
        {
            var root = drive.Name;
            if (drive.DriveType == DriveType.CDRom)
            {
                entries.Add(Disc(drive));
                continue;
            }
            if (mode == "disc") continue;
            string info = drive.DriveType switch
            {
                DriveType.Fixed => L.T("browse.localDisk"),
                DriveType.Removable => L.T("browse.removable"),
                DriveType.Network => L.T("browse.networkDrive"),
                _ => L.T("browse.drive"),
            };
            string? label = null;
            if (drive.DriveType != DriveType.Network) // un lecteur réseau peut mettre longtemps à répondre
                try { if (drive.IsReady) { label = drive.VolumeLabel; info += " · " + L.T("browse.free", Gigabytes(drive.AvailableFreeSpace)); } else continue; }
                catch { continue; }
            entries.Add(new BrowseEntry(string.IsNullOrWhiteSpace(label) ? root.TrimEnd('\\') : $"{label} ({root.TrimEnd('\\')})", root, "drive", info));
        }
        var title = L.T(mode == "disc" ? "browse.discs" : mode == "folder" ? "browse.chooseFolder" : "browse.chooseFile");
        var none = mode == "disc" && entries.Count == 0 ? L.T("browse.noDiscDrive") : null;
        return new BrowseResult("", title, null, none, entries);
    }

    /// <summary>Lecteur de disques : ce qu'il contient (DVD vidéo, Blu-ray, CD audio, disque de données) ou vide.</summary>
    private static BrowseEntry Disc(DriveInfo drive)
    {
        var root = drive.Name;
        var name = root.TrimEnd('\\');
        try
        {
            if (!drive.IsReady) return new BrowseEntry(L.T("browse.driveNamed", name), root, "disc", L.T("browse.noDisc"), Disabled: true);
            var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? L.T("browse.discNamed", name) : $"{drive.VolumeLabel} ({name})";
            return new BrowseEntry(label, root, "disc", DiscType(root) switch
            {
                "dvd" => L.T("browse.dvd"),
                "bluray" => "Blu-ray",
                "cdda" => L.T("browse.audioCd"),
                _ => L.T("browse.dataDisc"),
            });
        }
        catch { return new BrowseEntry(L.T("browse.driveNamed", name), root, "disc", L.T("browse.unreadable"), Disabled: true); }
    }

    /// <summary>
    /// Les images du dossier de <paramref name="file"/>, à la suite : elle d'abord, puis les suivantes, puis celles d'avant
    /// (« image suivante » fait ainsi le tour du dossier).
    /// </summary>
    public static IReadOnlyList<string> ImagesBeside(string file, int max = 300)
    {
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            var all = Directory.EnumerateFiles(System.IO.Path.GetDirectoryName(file)!, "*", options)
                .Where(f => KindOf(f) == MediaKind.Image).OrderBy(f => f, NaturalOrder.Instance).ToList();
            var at = all.FindIndex(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase));
            if (at < 0) return [file];
            return all.Skip(at).Concat(all.Take(at)).Take(max).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return [file]; }
    }

    /// <summary>"dvd", "bluray", "cdda" (CD audio) ou "data".</summary>
    public static string DiscType(string root)
    {
        try
        {
            if (Directory.Exists(System.IO.Path.Combine(root, "VIDEO_TS"))) return "dvd";
            if (Directory.Exists(System.IO.Path.Combine(root, "BDMV"))) return "bluray";
            if (Directory.EnumerateFiles(root, "*.cda").Any()) return "cdda";
        }
        catch { }
        return "data";
    }

    private static IEnumerable<(string, string?)> Places() =>
    [
        (L.T("browse.videos"), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
        (L.T("browse.music"), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
        (L.T("browse.pictures"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
        (L.T("browse.downloads"), KnownFolder(new Guid("374DE290-123F-4565-9164-39C4925E467B"))),
        (L.T("browse.desktop"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
        (L.T("browse.documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
    ];

    private static string DriveTitle(string root) => L.T("browse.driveNamed", root.TrimEnd('\\'));

    /// <summary>« 1 dossier », « 3 dossiers » : clés <paramref name="key"/>.one et <paramref name="key"/>.many.</summary>
    private static string? Count(int n, string key) => n == 0 ? null : L.T(n == 1 ? key + ".one" : key + ".many", n);

    private static string Gigabytes(long bytes) =>
        bytes >= 1L << 40 ? L.T("unit.tb", (bytes / (double)(1L << 40)).ToString("0.#")) : L.T("unit.gb", (bytes / (double)(1L << 30)).ToString("0"));

    private static string? Size(string file)
    {
        try
        {
            var bytes = new FileInfo(file).Length;
            return bytes >= 1L << 30 ? L.T("unit.gb", (bytes / (double)(1L << 30)).ToString("0.0")) : bytes >= 1L << 20 ? L.T("unit.mb", (bytes / (double)(1L << 20)).ToString("0")) : L.T("unit.kb", Math.Max(1, bytes >> 10));
        }
        catch { return null; }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    private static string? KnownFolder(Guid id)
    {
        if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>Ordre de l'Explorateur Windows : « Épisode 2 » avant « Épisode 10 ».</summary>
    private sealed class NaturalOrder : IComparer<string>
    {
        public static readonly NaturalOrder Instance = new();
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int StrCmpLogicalW(string a, string b);
        public int Compare(string? x, string? y) => StrCmpLogicalW(System.IO.Path.GetFileName(x ?? ""), System.IO.Path.GetFileName(y ?? ""));
    }
}
