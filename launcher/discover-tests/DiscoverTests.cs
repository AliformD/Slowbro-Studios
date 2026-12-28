using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

// Checks how Discover finds, installs and updates games.
// Run in an empty folder that holds a catalog.json. "live" also contacts GitHub.
internal static class DiscoverTests
{
	private static int failed;

	private static void Ok(string name, bool passed)
	{
		Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
		if (!passed) failed++;
	}

	private static bool Refused(Action action)
	{
		try { action(); return false; }
		catch (NoReleaseException) { return true; }
	}

	private static string Release(string tag, string date, string file = "game.zip", bool draft = false, bool beta = false, bool digest = true, string repo = "AliformD/Test", string? body = "Notes")
	{
		return JsonSerializer.Serialize(new
		{
			tag_name = tag, draft, prerelease = beta, published_at = draft ? null : date, body,
			assets = file == "" ? Array.Empty<object>() : new object[] { new { name = file, digest = digest ? "sha256:" + new string('a', 64) : null, browser_download_url = $"https://github.com/{repo}/releases/download/{tag}/{file}" } }
		});
	}

	private static string Version(params string[] releases) => Releases.Pick("[" + string.Join(",", releases) + "]", "AliformD/Test").Version;

	private static async Task<int> Main(string[] args)
	{
		string old = Release("v1", "2026-01-01T00:00:00Z");
		Ok("newest date wins, whatever the order", Version(old, Release("v2", "2026-02-01T00:00:00Z")) == "v2");
		Ok("betas count", Version(old, Release("v2-beta", "2026-02-01T00:00:00Z", beta: true)) == "v2-beta");
		Ok("drafts are ignored", Version(old, Release("v3", "", draft: true)) == "v1");
		Ok("no releases is explained", Refused(() => Version()));
		Ok("missing ZIP is explained, not skipped", Refused(() => Version(old, Release("v2", "2026-02-01T00:00:00Z", file: ""))));
		Ok("missing fingerprint is refused", Refused(() => Version(Release("v1", "2026-01-01T00:00:00Z", digest: false))));
		Ok("empty notes still show something", Releases.Pick("[" + Release("v1", "2026-01-01T00:00:00Z", body: null) + "]", "AliformD/Test").Notes == "Version v1");
		bool wrong = false;
		try { Version(Release("v1", "2026-01-01T00:00:00Z", repo: "someone/else")); } catch (InvalidDataException) { wrong = true; }
		Ok("download from another repository is refused", wrong);
		Ok("catalog still loads", Project.Catalog.Length == 5 && Project.Catalog.All(x => x.Listing!.Newest == null));
		if (args.Contains("live"))
		{
			await Project.FindNewest();
			foreach (Project game in Project.Catalog)
			{
				Listing listing = game.Listing!;
				Console.WriteLine($"  {listing.Title}: {listing.Status} {listing.Problem}");
				try
				{
					Project installed = await Project.GetGame(listing);
					Ok(listing.Title + " installs", File.Exists(Path.Combine(installed.Folder, installed.Entry)) && installed.Official && installed.Title == listing.Title);
					await installed.CheckLatest();
					Ok(listing.Title + " is then up to date", !installed.Available);
				}
				catch (Exception ex) { Ok(listing.Title + ": " + ex.Message, false); }
			}
		}
		if (args.Contains("upgrade"))
		{
			// Library holds games installed by launcher 0.1.2, each with a save in Saves/<id>.
			Project.LoadGames();
			foreach (Project before in Project.All.ToArray())
			{
				string save = Path.Combine(before.Vault, "Edge/Default/Local Storage/save.txt");
				string oldFolder = before.Folder;
				await before.Inspect();
				Ok(before.Title + ": update offered (" + before.Installed + " to " + before.Latest + ")", before.Available);
				Project after = await before.Upgrade();
				Ok(before.Title + ": updated", File.Exists(Path.Combine(after.Folder, after.Entry)) && after.Folder != oldFolder && !after.Available);
				Ok(before.Title + ": save and web address kept", File.ReadAllText(save) == "progress" && after.Port == before.Port && Directory.GetFiles(before.Vault, "*.zip").Length > 0);
				Project back = await after.Revert();
				Ok(before.Title + ": can roll back", back.Folder == oldFolder && File.Exists(Path.Combine(back.Folder, back.Entry)));
			}
		}
		Console.WriteLine(failed + " failed");
		return failed;
	}
}
