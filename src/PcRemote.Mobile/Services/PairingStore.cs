using System.Text.Json;

namespace PcRemote.Mobile.Services;

/// <summary>Un PC associé : adresse, port, clé d'association et nom.</summary>
public sealed record PcInfo(string Host, int Port, string Token, string Name)
{
	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

	public string BaseUrl => $"http://{Host}:{Port}";

	/// <summary>Adresse de la télécommande : la clé passe dans le fragment (#), jamais envoyée dans l'URL.</summary>
	public string RemoteUrl => $"{BaseUrl}/#t={Uri.EscapeDataString(Token)}&app=1";

	/// <summary>Même PC Remote : même clé, ou même adresse et même port (la clé a pu changer, ou l'adresse IP).</summary>
	public bool SameAs(PcInfo other) => Token == other.Token || (Host == other.Host && Port == other.Port);

	/// <summary>Vrai si PC Remote répond sur ce PC.</summary>
	public async Task<bool> PingAsync()
	{
		try { return (await Http.GetStringAsync($"{BaseUrl}/ping")).Trim() == "pcremote"; }
		catch { return false; }
	}
}

/// <summary>
/// Les PC déjà associés, du plus récemment utilisé au plus ancien : une fois un QR code scanné,
/// on peut repasser d'un PC à l'autre (ou de la version normale à la version dev) sans le rescanner.
/// </summary>
public static class PairingStore
{
	private const string Key = "pcremote.pcs";
	private const string OldKey = "pcremote.pairing"; // avant la 1.9 : un seul PC

	public static List<PcInfo> All()
	{
		var raw = Preferences.Default.Get<string?>(Key, null);
		if (!string.IsNullOrEmpty(raw))
		{
			try { return JsonSerializer.Deserialize<List<PcInfo>>(raw) ?? []; }
			catch { return []; }
		}

		// Reprend le PC enregistré par les versions précédentes.
		var old = Preferences.Default.Get<string?>(OldKey, null);
		if (string.IsNullOrEmpty(old)) return [];
		try
		{
			var pc = JsonSerializer.Deserialize<PcInfo>(old);
			var list = pc is null ? new List<PcInfo>() : [pc];
			Write(list);
			return list;
		}
		catch { return []; }
		finally { Preferences.Default.Remove(OldKey); }
	}

	/// <summary>Le dernier PC utilisé.</summary>
	public static PcInfo? Last() => All().FirstOrDefault();

	/// <summary>Ajoute le PC (ou met à jour son adresse et sa clé) et le place en tête : c'est le dernier utilisé.</summary>
	public static void Use(PcInfo pc)
	{
		var list = All();
		list.RemoveAll(p => p.SameAs(pc));
		list.Insert(0, pc);
		Write(list);
	}

	public static void Forget(PcInfo pc)
	{
		var list = All();
		list.RemoveAll(p => p.SameAs(pc));
		Write(list);
	}

	private static void Write(List<PcInfo> list) => Preferences.Default.Set(Key, JsonSerializer.Serialize(list));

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
