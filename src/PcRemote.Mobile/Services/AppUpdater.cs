using System.Net.Http.Headers;
using System.Text.Json;

namespace PcRemote.Mobile.Services;

/// <summary>Une version de l'app publiée sur GitHub, plus récente que celle installée.</summary>
public sealed record AppRelease(Version Version, string ApkUrl, string PageUrl);

/// <summary>Mises à jour de l'app depuis les releases GitHub (fichier PcRemote.apk).</summary>
public static class AppUpdater
{
	public const string Repository = "stbn1699/pcRemote";
	private const string ApkAssetName = "PcRemote.apk";

	private static readonly HttpClient Http = CreateClient();

	public static Version CurrentVersion => Normalize(AppInfo.Current.Version);

	public static string DownloadPath => Path.Combine(FileSystem.CacheDirectory, "updates", "PcRemote.apk");

	/// <summary>Dernière release si elle est plus récente, sinon null (pas de réseau = pas de mise à jour).</summary>
	public static async Task<AppRelease?> CheckAsync(CancellationToken ct = default)
	{
		try
		{
			using var response = await Http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", ct);
			if (!response.IsSuccessStatusCode) return null;

			using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
			var root = doc.RootElement;
			var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V');
			if (!Version.TryParse(tag, out var parsed) || Normalize(parsed) <= CurrentVersion) return null;

			var apk = root.GetProperty("assets").EnumerateArray()
				.FirstOrDefault(a => string.Equals(a.GetProperty("name").GetString(), ApkAssetName, StringComparison.OrdinalIgnoreCase));
			if (apk.ValueKind == JsonValueKind.Undefined) return null;

			return new AppRelease(Normalize(parsed), apk.GetProperty("browser_download_url").GetString()!, root.GetProperty("html_url").GetString()!);
		}
		catch (Exception) { return null; }
	}

	public static async Task DownloadAsync(AppRelease release, IProgress<double> progress, CancellationToken ct)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(DownloadPath)!);
		using var response = await Http.GetAsync(release.ApkUrl, HttpCompletionOption.ResponseHeadersRead, ct);
		response.EnsureSuccessStatusCode();
		var total = response.Content.Headers.ContentLength;

		await using var input = await response.Content.ReadAsStreamAsync(ct);
		await using var output = File.Create(DownloadPath);
		var buffer = new byte[81920];
		long done = 0;
		int read;
		while ((read = await input.ReadAsync(buffer, ct)) > 0)
		{
			await output.WriteAsync(buffer.AsMemory(0, read), ct);
			done += read;
			if (total > 0) progress.Report((double)done / total.Value);
		}
	}

	private static Version Normalize(Version v) => new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));

	private static HttpClient CreateClient()
	{
		var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
		client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PcRemote-Android", "1.0"));
		client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
		return client;
	}
}
