using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

// The repository can be read, but it has nothing Discover can install.
internal class NoReleaseException(string message) : IOException(message);

// Picks the newest release from the list GitHub gives for one game's repository.
internal static class Releases
{
	public static Download Pick(string json, string repository)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		// Betas ("pre-releases") count. Drafts don't, because they aren't published yet.
		JsonElement[] published = document.RootElement.EnumerateArray()
			.Where(x => !x.GetProperty("draft").GetBoolean())
			.OrderByDescending(x => x.GetProperty("published_at").GetDateTimeOffset())
			.ToArray();
		if (published.Length == 0)
		{
			throw new NoReleaseException("This game has no release yet.");
		}
		JsonElement release = published[0];
		string version = release.GetProperty("tag_name").GetString()!;
		JsonElement[] zips = release.GetProperty("assets").EnumerateArray()
			.Where(x => Name(x).EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
			.OrderByDescending(x => Regex.IsMatch(Name(x), "win|x64", RegexOptions.IgnoreCase))
			.ToArray();
		if (zips.Length == 0)
		{
			throw new NoReleaseException("Release " + version + " has no ZIP attached yet.");
		}
		JsonElement zip = zips[0];
		string url = zip.GetProperty("browser_download_url").GetString() ?? "";
		if (!url.StartsWith("https://github.com/" + repository + "/releases/download/", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Unexpected download address.");
		}
		// GitHub's fingerprint of the file. Fetch compares it with what was downloaded.
		string digest = zip.TryGetProperty("digest", out JsonElement value) ? value.GetString() ?? "" : "";
		if (!Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
		{
			throw new NoReleaseException("Release " + version + " can't be verified. Upload its ZIP again.");
		}
		string? notes = release.GetProperty("body").GetString();
		return new Download(repository, version, "sha256-" + digest.Substring(7).ToUpperInvariant(), Name(zip), url,
			string.IsNullOrWhiteSpace(notes) ? "Version " + version : notes);
	}

	private static string Name(JsonElement asset) => asset.GetProperty("name").GetString() ?? "";
}
