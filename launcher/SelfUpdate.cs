using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// A launcher release that is newer than the one running now.
internal record LauncherRelease(Version Version, string Url, string Sha256, long Size);

// Lets the launcher update itself. The order matters:
//   1. Find    - look for a newer "v1.2.3" release in the Slowbro-Studios repository
//   2. Prepare - download it into Updates, check it, and test that it starts
//   3. Install - swap the program files, keeping the old ones so they can be put back
// Library, Saves and settings are never touched. Only the files in IsProgramFile can be replaced.
internal static class SelfUpdate
{
	public const string ExeName = "Slowbro Studios.exe";

	private const string ZipName = "Slowbro-Studios-Windows-x64.zip";
	private const string Releases = "https://api.github.com/repos/AliformD/Slowbro-Studios/releases?per_page=100";
	private const string Downloads = "https://github.com/AliformD/Slowbro-Studios/releases/download/";
	private const long MaxDownload = 500_000_000;
	private const long MaxUnpacked = 1_500_000_000;

	private static readonly HttpClient web = CreateClient();

	private static HttpClient CreateClient()
	{
		var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
		client.DefaultRequestHeaders.Add("User-Agent", "Slowbro-Studios/1.0");
		return client;
	}

	public static Version Current
	{
		get
		{
			Version v = typeof(SelfUpdate).Assembly.GetName().Version!;
			return new Version(v.Major, v.Minor, v.Build);
		}
	}

	// ---------- 1. Find ----------

	public static async Task<LauncherRelease?> Find()
	{
		using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
		return Pick(await web.GetStringAsync(Releases, deadline.Token), Current);
	}

	// Game releases live in the same repository, so "the newest release" could be a game.
	// Only a tag that is exactly v + three numbers counts as a launcher release.
	public static LauncherRelease? Pick(string json, Version current)
	{
		LauncherRelease? best = null;
		using JsonDocument document = JsonDocument.Parse(json);
		foreach (JsonElement release in document.RootElement.EnumerateArray())
		{
			string tag = release.GetProperty("tag_name").GetString() ?? "";
			if (!Regex.IsMatch(tag, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")
				|| release.GetProperty("draft").GetBoolean()
				|| release.GetProperty("prerelease").GetBoolean())
			{
				continue;
			}
			Version version = Version.Parse(tag.Substring(1));
			if (version <= current || (best != null && version <= best.Version))
			{
				continue;
			}
			foreach (JsonElement asset in release.GetProperty("assets").EnumerateArray())
			{
				string digest = asset.TryGetProperty("digest", out JsonElement d) ? d.GetString() ?? "" : "";
				if (asset.GetProperty("name").GetString() == ZipName && Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
				{
					best = new LauncherRelease(version, Downloads + tag + "/" + ZipName, digest.Substring(7), asset.GetProperty("size").GetInt64());
				}
			}
		}
		return best;
	}

	// ---------- 2. Prepare ----------

	// Returns the folder holding the checked new version. Nothing in use has changed yet.
	public static async Task<string> Prepare(LauncherRelease release, string home)
	{
		string updates = Path.Combine(home, "Updates");
		Directory.CreateDirectory(updates);
		string zip = Path.Combine(updates, "download.zip");
		try
		{
			await Download(release, zip);
			return await Stage(zip, home);
		}
		finally
		{
			File.Delete(zip);
		}
	}

	// Unpacks a downloaded ZIP and test-starts it. The Windows test calls this with a ZIP it built itself.
	public static async Task<string> Stage(string zip, string home)
	{
		string staged = Path.Combine(home, "Updates", "new");
		if (Directory.Exists(staged))
		{
			Directory.Delete(staged, recursive: true);
		}
		Unpack(zip, staged);
		await CheckStarts(staged);
		return staged;
	}

	private static async Task Download(LauncherRelease release, string zip)
	{
		if (release.Size <= 0 || release.Size > MaxDownload)
		{
			throw new IOException("The launcher update has an unexpected size.");
		}
		using (HttpResponseMessage response = await web.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead))
		{
			response.EnsureSuccessStatusCode();
			using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(30));
			await using Stream input = await response.Content.ReadAsStreamAsync(deadline.Token);
			await using FileStream output = File.Create(zip);
			byte[] buffer = new byte[131072];
			int count;
			while ((count = await input.ReadAsync(buffer, deadline.Token)) > 0)
			{
				if (output.Length + count > release.Size)
				{
					throw new IOException("The launcher update is larger than expected.");
				}
				await output.WriteAsync(buffer.AsMemory(0, count), deadline.Token);
			}
		}
		VerifyHash(zip, release.Sha256);
	}

	public static void VerifyHash(string file, string expected)
	{
		using FileStream stream = File.OpenRead(file);
		if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("The launcher update failed verification. Nothing was changed.");
		}
	}

	// The complete list of what an update may replace.
	public static bool IsProgramFile(string name)
	{
		return name == ExeName || name == "catalog.json" || Regex.IsMatch(name, @"\ABackdrops/[A-Za-z0-9][A-Za-z0-9_-]*\.png\z");
	}

	public static void Unpack(string zip, string staged)
	{
		using ZipArchive archive = ZipFile.OpenRead(zip);
		const string top = "Slowbro Studios/";
		List<ZipArchiveEntry> files = archive.Entries.Where(x => x.Name != "").ToList();
		if (files.Count > 1000 || files.Sum(x => x.Length) > MaxUnpacked)
		{
			throw new InvalidDataException("The launcher update is too large.");
		}
		foreach (ZipArchiveEntry entry in files)
		{
			string path = entry.FullName.Replace('\\', '/');
			string name = path.StartsWith(top, StringComparison.Ordinal) ? path.Substring(top.Length) : path;
			if (!IsProgramFile(name))
			{
				throw new InvalidDataException("The launcher update contains an unexpected file: " + name);
			}
			string target = Path.Combine(staged, name);
			Directory.CreateDirectory(Path.GetDirectoryName(target)!);
			entry.ExtractToFile(target);
		}
		if (!File.Exists(Path.Combine(staged, ExeName)) || !File.Exists(Path.Combine(staged, "catalog.json")))
		{
			throw new InvalidDataException("The launcher update is incomplete.");
		}
	}

	// Starts the new version hidden, inside its own folder, and asks it to open its window off screen and exit.
	private static async Task CheckStarts(string staged)
	{
		var info = new ProcessStartInfo(Path.Combine(staged, ExeName)) { WorkingDirectory = staged, UseShellExecute = false };
		info.ArgumentList.Add("--self-check");
		using Process process = Process.Start(info) ?? throw new IOException("The new launcher could not be tested.");
		using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
		try
		{
			await process.WaitForExitAsync(deadline.Token);
		}
		catch (OperationCanceledException)
		{
			process.Kill();
			await process.WaitForExitAsync();
			throw new IOException("The new launcher did not start correctly. Nothing was changed.");
		}
		if (process.ExitCode != 0)
		{
			throw new IOException("The new launcher did not start correctly. Nothing was changed.");
		}
	}

	// ---------- 3. Install ----------

	private static string Previous(string home) => Path.Combine(home, "Updates", "previous");

	// Exists from the moment files start changing until the new version has stayed open for 10 seconds.
	private static string Marker(string home) => Path.Combine(home, "Updates", "installing.json");

	// Windows allows a running .exe to be renamed (but not overwritten), so old files are moved aside.
	public static void Install(string staged, string home)
	{
		string previous = Previous(home);
		if (Directory.Exists(previous))
		{
			Directory.Delete(previous, recursive: true);
		}
		Directory.CreateDirectory(previous);
		// The exe goes last, so an interruption leaves a working program for as long as possible.
		string[] names = Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories)
			.Select(x => Path.GetRelativePath(staged, x).Replace('\\', '/'))
			.OrderBy(x => x == ExeName)
			.ToArray();
		if (!names.All(IsProgramFile))
		{
			throw new InvalidDataException("The launcher update contains an unexpected file.");
		}
		File.WriteAllText(Marker(home), JsonSerializer.Serialize(names));
		try
		{
			foreach (string name in names)
			{
				string target = Path.Combine(home, name);
				string backup = Path.Combine(previous, name);
				Directory.CreateDirectory(Path.GetDirectoryName(target)!);
				Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
				if (File.Exists(target))
				{
					File.Move(target, backup);
				}
				File.Move(Path.Combine(staged, name), target);
			}
		}
		catch
		{
			Restore(home);
			throw;
		}
	}

	// Puts the previous version back. Returns false when no update was in progress.
	public static bool Restore(string home)
	{
		if (!File.Exists(Marker(home)))
		{
			return false;
		}
		string[] names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Marker(home))) ?? Array.Empty<string>();
		string failed = Path.Combine(home, "Updates", "failed-" + DateTime.UtcNow.Ticks);
		foreach (string name in names.Where(IsProgramFile))
		{
			string target = Path.Combine(home, name);
			string backup = Path.Combine(Previous(home), name);
			if (!File.Exists(backup))
			{
				continue;
			}
			if (File.Exists(target))
			{
				string aside = Path.Combine(failed, name);
				Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
				File.Move(target, aside);
			}
			File.Move(backup, target);
		}
		File.Delete(Marker(home));
		return true;
	}

	// Called once the window has stayed open, which shows this version works.
	public static void Confirm(string home)
	{
		// A fresh install has no Updates folder, and File.Delete fails when the folder is missing.
		if (File.Exists(Marker(home)))
		{
			File.Delete(Marker(home));
		}
	}

	public static void Launch(string home, bool wait)
	{
		var info = new ProcessStartInfo(Path.Combine(home, ExeName)) { WorkingDirectory = home, UseShellExecute = false };
		if (wait)
		{
			info.ArgumentList.Add("--after-update");
			info.ArgumentList.Add(Environment.ProcessId.ToString());
		}
		using Process? process = Process.Start(info);
	}

	// The new version waits here for the old one to finish closing.
	public static void WaitForOldLauncher(string[] args)
	{
		int at = Array.IndexOf(args, "--after-update");
		if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], out int id))
		{
			return;
		}
		try
		{
			using Process old = Process.GetProcessById(id);
			old.WaitForExit(30000);
		}
		catch (ArgumentException)
		{
			// Already closed.
		}
	}
}
