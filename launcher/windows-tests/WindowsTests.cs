using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

// Runs real launcher updates on Windows. Arguments: old launcher ZIP, new launcher ZIP, new version,
// a ZIP of a launcher built to crash as soon as its window opens, and the published 0.1.2 ZIP.
internal static class WindowsTests
{
	private static int failed;

	private static void Ok(string name, bool passed)
	{
		Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
		if (!passed) failed++;
	}

	private static bool Until(Func<bool> done, int seconds = 60)
	{
		for (int i = 0; i < seconds * 4; i++)
		{
			if (done()) return true;
			Thread.Sleep(250);
		}
		return false;
	}

	// Only finds launchers inside this test's own folder.
	private static Process? Running(string home)
	{
		return Process.GetProcessesByName("Slowbro Studios").FirstOrDefault(x =>
		{
			try { return x.MainModule!.FileName.StartsWith(home, StringComparison.OrdinalIgnoreCase); }
			catch { return false; }
		});
	}

	// Opening isn't enough: the launcher must still be there after its first update check.
	private static bool StaysOpen(string home)
	{
		Thread.Sleep(15000);
		return Running(home) is { Responding: true } && !File.Exists(Path.Combine(home, "launcher-error.txt"));
	}

	private static string Title(string home)
	{
		Process? process = Running(home);
		return process == null ? "" : process.MainWindowTitle;
	}

	private static void Stop(string home)
	{
		Process? process = Running(home);
		if (process != null)
		{
			process.Kill();
			process.WaitForExit();
		}
	}

	private static string ExeVersion(string home) => FileVersionInfo.GetVersionInfo(Path.Combine(home, SelfUpdate.ExeName)).FileVersion ?? "";

	private static string NewInstall(string zip)
	{
		string parent = Directory.CreateTempSubdirectory("slowbro-test").FullName;
		ZipFile.ExtractToDirectory(zip, parent);
		string home = Path.Combine(parent, "Slowbro Studios");
		foreach (string folder in new[] { "Library/test-game/v1", "Saves/test-game" })
		{
			Directory.CreateDirectory(Path.Combine(home, folder));
		}
		File.WriteAllText(Path.Combine(home, "Library/test-game/v1/index.html"), "game");
		File.WriteAllText(Path.Combine(home, "Saves/test-game/save.json"), "save");
		File.WriteAllText(Path.Combine(home, "favorites.txt"), "test-game");
		return home;
	}

	private static bool PlayerFilesKept(string home)
	{
		return File.ReadAllText(Path.Combine(home, "Library/test-game/v1/index.html")) == "game"
			&& File.ReadAllText(Path.Combine(home, "Saves/test-game/save.json")) == "save"
			&& File.ReadAllText(Path.Combine(home, "favorites.txt")) == "test-game";
	}

	private static int Main(string[] args)
	{
		string oldZip = args[0], newZip = args[1], newVersion = args[2], crashZip = args[3];
		string home = NewInstall(oldZip);
		string marker = Path.Combine(home, "Updates", "installing.json");
		string oldVersion = ExeVersion(home);
		bool refused;
		try
		{
			// Launcher 0.1.2 can't update itself, so people extract this version over it by hand.
			string published = NewInstall(args[4]);
			SelfUpdate.Launch(published, wait: false);
			Ok("0.1.2 opens", Until(() => Title(published).Contains("Slowbro Studios")));
			Stop(published);
			// Windows can briefly hold the old image open even after WaitForExit.
			// Retry only transient file errors and let the last attempt fail normally.
			for (int attempt = 0; ; attempt++)
			{
				try
				{
					ZipFile.ExtractToDirectory(oldZip, Directory.GetParent(published)!.FullName, overwriteFiles: true);
					break;
				}
				catch (Exception ex) when (attempt < 10 && (ex is UnauthorizedAccessException || ex is IOException))
				{
					Thread.Sleep(500);
				}
			}
			SelfUpdate.Launch(published, wait: false);
			Ok("this version opens over 0.1.2", Until(() => Title(published).EndsWith(oldVersion.Substring(0, oldVersion.LastIndexOf('.')))) && StaysOpen(published));
			Ok("games, saves and favorites kept over 0.1.2", PlayerFilesKept(published));
			Stop(published);

			// A normal update, while the old launcher is open.
			SelfUpdate.Launch(home, wait: false);
			Ok("old launcher opens", Until(() => Title(home).Contains("Slowbro Studios")));
			string staged = SelfUpdate.Stage(newZip, home).GetAwaiter().GetResult();
			Ok("new launcher passes its test start", true);
			SelfUpdate.Install(staged, home);
			Ok("files swap while the old launcher is open", ExeVersion(home).StartsWith(newVersion));
			// Start the new launcher first, as the real update does. It must wait for the old one to close.
			Process old = Running(home)!;
			using (Process next = Process.Start(new ProcessStartInfo(Path.Combine(home, SelfUpdate.ExeName), "--after-update " + old.Id) { WorkingDirectory = home })!)
			{
				Thread.Sleep(3000);
				Ok("new launcher waits for the old one", !next.HasExited && File.Exists(marker));
				old.Kill();
				old.WaitForExit();
			}
			Ok("new launcher opens", Until(() => Title(home).EndsWith(newVersion)));
			Ok("new launcher stays open", StaysOpen(home));
			Ok("update is marked as finished", Until(() => !File.Exists(marker)));
			Ok("games, saves and favorites kept", PlayerFilesKept(home));
			Stop(home);

			// A new version that cannot open must put the old one back.
			home = NewInstall(oldZip);
			staged = SelfUpdate.Stage(newZip, home).GetAwaiter().GetResult();
			SelfUpdate.Install(staged, home);
			File.WriteAllText(Path.Combine(home, "catalog.json"), "broken");
			SelfUpdate.Launch(home, wait: false);
			Ok("broken update is undone", Until(() => ExeVersion(home) == oldVersion && !File.Exists(Path.Combine(home, "Updates", "installing.json"))));
			Ok("old game list is back", File.ReadAllText(Path.Combine(home, "catalog.json")).Contains("Revision"));
			Ok("player files kept after undo", PlayerFilesKept(home));
			Stop(home);
			SelfUpdate.Launch(home, wait: false);
			Ok("old launcher opens again", Until(() => Title(home).Contains("Slowbro Studios")));
			Stop(home);

			// A new version that crashes after its window appears must also put the old one back.
			home = NewInstall(oldZip);
			refused = false;
			try { SelfUpdate.Stage(crashZip, home).GetAwaiter().GetResult(); }
			catch (IOException) { refused = true; }
			Ok("version that crashes on opening is refused", refused && ExeVersion(home) == oldVersion);
			string forced = Path.Combine(home, "Updates", "forced");
			SelfUpdate.Unpack(crashZip, forced);
			SelfUpdate.Install(forced, home);
			SelfUpdate.Launch(home, wait: false);
			Ok("crash after opening is undone", Until(() => ExeVersion(home) == oldVersion && !File.Exists(Path.Combine(home, "Updates", "installing.json"))));
			Ok("player files kept after crash", PlayerFilesKept(home));
			Stop(home);

			// A download that will not start must be refused before anything changes.
			home = NewInstall(oldZip);
			string bad = Path.Combine(home, "..", "bad.zip");
			File.Copy(newZip, bad);
			using (ZipArchive archive = ZipFile.Open(bad, ZipArchiveMode.Update))
			{
				archive.GetEntry("Slowbro Studios/catalog.json")!.Delete();
				using var writer = new StreamWriter(archive.CreateEntry("Slowbro Studios/catalog.json").Open());
				writer.Write("broken");
			}
			refused = false;
			try { SelfUpdate.Stage(bad, home).GetAwaiter().GetResult(); }
			catch (IOException) { refused = true; }
			Ok("version that cannot start is refused", refused);
			Ok("nothing changed after refusal", ExeVersion(home) == oldVersion && PlayerFilesKept(home));
		}
		finally
		{
			Stop(home);
		}
		Console.WriteLine(failed + " failed");
		return failed;
	}
}
