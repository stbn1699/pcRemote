namespace PcRemote.Mobile.Services;

/// <summary>Le PC associé : adresse, port, clé d'association et nom.</summary>
public sealed record PcInfo(string Host, int Port, string Token, string Name)
{
	public string BaseUrl => $"http://{Host}:{Port}";

	/// <summary>Adresse de la télécommande : la clé passe dans le fragment (#), jamais envoyée dans l'URL.</summary>
	public string RemoteUrl => $"{BaseUrl}/#t={Uri.EscapeDataString(Token)}&app=1";
}

public static class PairingStore
{
	private const string Key = "pcremote.pairing";

	public static PcInfo? Load()
	{
		var raw = Preferences.Default.Get<string?>(Key, null);
		if (string.IsNullOrEmpty(raw)) return null;
		try { return System.Text.Json.JsonSerializer.Deserialize<PcInfo>(raw); }
		catch { return null; }
	}

	public static void Save(PcInfo pc) => Preferences.Default.Set(Key, System.Text.Json.JsonSerializer.Serialize(pc));

	public static void Clear() => Preferences.Default.Remove(Key);

	/// <summary>Lit le QR code affiché par PC Remote : http://192.168.1.2:8765/#t=CLE&amp;n=NOM-DU-PC</summary>
	public static PcInfo? Parse(string? qr)
	{
		if (!Uri.TryCreate(qr?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp) return null;

		var fragment = uri.Fragment.TrimStart('#').Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Select(p => p.Split('=', 2))
			.Where(p => p.Length == 2)
			.ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

		if (!fragment.TryGetValue("t", out var token) || string.IsNullOrWhiteSpace(token)) return null;
		var name = fragment.TryGetValue("n", out var n) && !string.IsNullOrWhiteSpace(n) ? n : uri.Host;
		return new PcInfo(uri.Host, uri.Port, token, name);
	}
}
