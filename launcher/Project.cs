using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

internal record Project(string Id, string Title, string Kind, string Entry, string Info, int Port = 0, string Work = ".")
{
	public Listing? Listing { get; init; }

	public bool Official => Imported?.Token.StartsWith("sha256-") ?? false;

	public static IEnumerable<Project> Discover => Catalog.Select((Project x) => All.FirstOrDefault((Project p) => p.Id == x.Id) ?? x);

	public static Project First => All.FirstOrDefault() ?? Catalog[0];

	public Listing? Details
	{
		get
		{
			Listing? listing = Listing;
			if ((object)listing == null)
			{
				if (Imported == null)
				{
					return null;
				}
				Project? project = Catalog.FirstOrDefault((Project x) => x.Id == Id);
				if ((object)project == null)
				{
					return null;
				}
				listing = project.Listing;
			}
			return listing;
		}
	}

	public GameBuild? Imported { get; init; }

	public string? Latest;

	public string? Installed;

	public bool Available
	{
		get
		{
			if (Latest != null)
			{
				return Latest != Installed;
			}
			return false;
		}
	}

	public string Creator
	{
		get
		{
			object obj = Link?.Platform;
			if (obj == null)
			{
				GameBuild? imported = Imported;
				obj = imported?.Repository.Split('/')[0] ?? Listing?.Owner ?? "AliformD";
			}
			return (string)obj;
		}
	}

	public string Channel
	{
		get
		{
			if (!(Imported == null) && !(Imported.Asset == ""))
			{
				return "releases";
			}
			return "commits";
		}
	}

	public int? SheetIndex { get; init; }

	public string Recipe { get; init; } = "";

	private WebApplication? host;

	private Process? process;

	private Process? browser;

	public string Group
	{
		get
		{
			if (!(Link != null))
			{
				if (!(Imported != null))
				{
					if (!(Kind == "WoW add-on"))
					{
						if ((SheetIndex ?? All.IndexOf(this)) >= 8)
						{
							return "Tools";
						}
						return "Games";
					}
					return "Add-ons";
				}
				return "Community";
			}
			return "Local";
		}
	}

	private string Pointer => Root + "/versions.json";

	public string Action
	{
		get
		{
			switch (Kind)
			{
			case "Source":
				return "Open solution";
			case "Blueprint":
				return "Open PDF";
			case "Spreadsheets":
			case "WoW add-on":
				return "Open folder";
			default:
			{
				string text = Group;
				return (text == "Games" || text == "Community") ? "Play" : "Launch";
			}
			}
		}
	}

	public string Root => Locations.Root(Id);

	public string Vault => Path.GetFullPath("Saves/" + Id);

	public string Url => "http://localhost:" + Port;

	public string Repo => "https://github.com/" + (Imported?.Repository ?? Listing?.Repository ?? ("AliformD/" + Id));

	public string[] Versions
	{
		get
		{
			if (!File.Exists(Pointer))
			{
				return new string[1] { "v1" };
			}
			return JsonSerializer.Deserialize<string[]>(File.ReadAllText(Pointer));
		}
	}

	public string Folder => Link?.Location ?? (Root + "/" + Versions[0]);

	private static int revision;

	public static Project[] Catalog = Offline();

	public bool Static => Entry.EndsWith("index.html", StringComparison.OrdinalIgnoreCase);

	public bool Running
	{
		get
		{
			if (host == null)
			{
				Process process = this.process;
				if (process == null || process.HasExited)
				{
					process = browser;
					if (process != null)
					{
						return !process.HasExited;
					}
					return false;
				}
			}
			return true;
		}
	}

	private static readonly HttpClient github = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(15L),
		DefaultRequestHeaders = { { "User-Agent", "Slowbro-Studios/1.0" } }
	};

	public static readonly List<Project> All = (from x in LoadPersonal()
		where Locations.Get(x.Id).Hidden == null
		select x).ToList();

	public bool BrowserOpen
	{
		get
		{
			Process process = browser;
			if (process != null)
			{
				return !process.HasExited;
			}
			return false;
		}
	}

	public Shortcut? Link { get; init; }

	public string? Headlines;

	private static readonly HttpClient client = new HttpClient(new HttpClientHandler
	{
		UseProxy = false
	})
	{
		Timeout = TimeSpan.FromSeconds(12L)
	};

	public bool NewPost;

	public bool Managed
	{
		get
		{
			if (Link == null)
			{
				return Listing == null;
			}
			return false;
		}
	}

	public Download? Preview;

	public string? Issue;

	public string? Pending;

	public bool Updating;

	public bool NeedsReview;

	private static Project[] ParseCatalog(string json, out int number)
	{
		Manifest manifest = JsonSerializer.Deserialize<Manifest>(json) ?? throw new InvalidDataException();
		number = manifest.Revision;
		Listing[] games = manifest.Games;
		if (games != null)
		{
			int num = games.Length;
			if (num != 0 && num <= 200)
			{
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				Listing[] array = games;
				foreach (Listing listing in array)
				{
					if (!Regex.IsMatch(listing.Owner ?? "", @"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}\z"))
					{
						throw new InvalidDataException("Invalid repository owner.");
					}
					if (!Regex.IsMatch(listing.Id, "\\A[A-Za-z0-9][A-Za-z0-9_-]{0,75}\\z") || !hashSet.Add(listing.Id) || string.IsNullOrWhiteSpace(listing.Title) || string.IsNullOrWhiteSpace(listing.Kind) || string.IsNullOrWhiteSpace(listing.Info))
					{
						throw new InvalidDataException();
					}
					if (!(listing.Entry == "index.html") && !Regex.IsMatch(listing.Entry ?? "", "\\A[\\w .-]+\\.exe\\z", RegexOptions.IgnoreCase))
					{
						throw new InvalidDataException();
					}
				}
				return games.Select((Listing g) => new Project(Key(g.Repository), g.Title, g.Kind, "", g.Info)
				{
					Listing = g
				}).ToArray();
			}
		}
		throw new InvalidDataException();
	}

	private static Project[] Offline()
	{
		Project[] array = null;
		string[] array2 = new string[2] { "catalog.json", "catalog.cache.json" };
		foreach (string path in array2)
		{
			try
			{
				Project[] array3 = ParseCatalog(File.ReadAllText(path), out var number);
				if (number > revision)
				{
					array = array3;
					revision = number;
				}
			}
			catch
			{
			}
		}
		return array ?? throw new IOException("Extract the complete launcher ZIP, including catalog.json.");
	}

	public static async Task<bool> Sync(bool fallback = false)
	{
		try
		{
			using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12L));
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, fallback ? "https://raw.githubusercontent.com/AliformD/Slowbro-Studios/main/catalog.json" : "https://api.github.com/repos/AliformD/Slowbro-Studios/contents/catalog.json");
			request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
			using HttpResponseMessage result = await github.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
			result.EnsureSuccessStatusCode();
			await result.Content.LoadIntoBufferAsync(1048576L, deadline.Token);
			string text = await result.Content.ReadAsStringAsync(deadline.Token);
			Project[] catalog = ParseCatalog(text, out var number);
			if (number < revision)
			{
				throw new IOException("Stale revision " + number + " vs " + revision);
			}
			if (number == revision)
			{
				return true;
			}
			File.WriteAllText("catalog.cache.json.tmp", text);
			File.Move("catalog.cache.json.tmp", "catalog.cache.json", overwrite: true);
			Catalog = catalog;
			revision = number;
			return true;
		}
		catch (Exception innerException)
		{
			if (!fallback)
			{
				return await Sync(fallback: true);
			}
			if (Environment.GetCommandLineArgs().Contains("--catalog-test"))
			{
				throw new IOException("Refresh failed", innerException);
			}
			return false;
		}
	}

	private static async Task<Download> Newest(Listing listing)
	{
		using JsonDocument? releases = await Get(listing.Repository + "/releases?per_page=20", optional: true);
		if (releases == null)
		{
			throw new NoReleaseException("This game isn't public yet.");
		}
		return Releases.Pick(releases.RootElement.GetRawText(), listing.Repository);
	}

	// Looks up the newest version of every Discover game. A failed check keeps the last answer.
	public static async Task FindNewest()
	{
		Project[] games = Catalog;
		Project[] found = await Task.WhenAll(games.Select(async (Project game) =>
		{
			Listing listing = game.Listing!;
			try
			{
				return game with { Listing = listing with { Newest = await Newest(listing), Problem = null } };
			}
			catch (NoReleaseException ex)
			{
				return game with { Listing = listing with { Newest = null, Problem = ex.Message } };
			}
			catch
			{
				return game;
			}
		}));
		if (Catalog == games)
		{
			Catalog = found;
		}
	}

	// The game may sit in a folder inside the ZIP, and that folder's name can change with each version.
	private static Choice FindEntry(List<Choice> choices, string entry)
	{
		return choices.FirstOrDefault((Choice x) => (x.Kind == "Web" || x.Kind == "Windows") && Path.GetFileName(x.File).Equals(entry, StringComparison.OrdinalIgnoreCase))
			?? throw new IOException("The newest release doesn't contain " + entry + ".");
	}

	private static Download Fixture(Listing listing)
	{
		string file = listing.Id + ".zip";
		string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine("Fixtures", file))));
		return new Download(listing.Repository, "Test", "sha256-" + hash, file, "", "Test build");
	}

	public static async Task<Project> GetGame(Listing listing, bool fixture = false)
	{
		Download item = fixture ? Fixture(listing) : await Newest(listing);
		string dir = await Fetch(item, fixture);
		Choice choice = FindEntry(Detect(dir), listing.Entry);
		return await Install(item, dir, choice, null);
	}

	public static string ParseRepo(string value)
	{
		string text = Regex.Replace(value.Trim(), "^https://github\\.com/", "", RegexOptions.IgnoreCase).TrimEnd('/');
		if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 4);
		}
		if (Regex.IsMatch(text, "^[a-zA-Z0-9][a-zA-Z0-9-]{0,38}/[a-zA-Z0-9_.-]{1,100}\\z"))
		{
			string text2 = text.Split('/')[1];
			if (!(text2 == ".") && !(text2 == ".."))
			{
				return text;
			}
		}
		throw new ArgumentException("Paste a public repository URL such as https://github.com/owner/game.");
	}

	private static string Key(string repo)
	{
		return "gh-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(repo.ToLowerInvariant()))).Substring(0, 20);
	}

	private static async Task<JsonDocument?> Get(string path, bool optional = false)
	{
		using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25L));
		using HttpResponseMessage result = await github.GetAsync("https://api.github.com/repos/" + path, deadline.Token);
		if (optional && result.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}
		int statusCode = (int)result.StatusCode;
		if (statusCode == 403 || statusCode == 429)
		{
			throw new IOException("GitHub limited this request. Try again later.");
		}
		if (result.StatusCode == HttpStatusCode.NotFound)
		{
			throw new IOException("Repository or version not found. Check that the game is public.");
		}
		result.EnsureSuccessStatusCode();
		return JsonDocument.Parse(await result.Content.ReadAsStringAsync());
	}

	public static async Task<List<Download>> Options(string repository, bool? source = null)
	{
		string repo = ParseRepo(repository);
		List<Download> choices = new List<Download>();
		if (source != true)
		{
			using JsonDocument jsonDocument = await Get(repo + "/releases/latest", optional: true);
			if (jsonDocument != null)
			{
				JsonElement rootElement = jsonDocument.RootElement;
				string version = rootElement.GetProperty("tag_name").GetString();
				foreach (JsonElement item in rootElement.GetProperty("assets").EnumerateArray())
				{
					string text = item.GetProperty("name").GetString();
					if (Regex.IsMatch(text, "\\.(zip|exe)$", RegexOptions.IgnoreCase))
					{
						string text2 = item.GetProperty("browser_download_url").GetString();
						if (text2.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
						{
							string token = rootElement.GetProperty("id").ToString() + "-" + item.GetProperty("id").ToString() + "-" + item.GetProperty("updated_at");
							choices.Add(new Download(repo, version, token, text, text2, rootElement.GetProperty("body").GetString() ?? ""));
						}
					}
				}
			}
			choices = choices.OrderByDescending((Download x) => Regex.IsMatch(x.Asset, "win|x64", RegexOptions.IgnoreCase)).ToList();
		}
		if (source != false)
		{
			using JsonDocument jsonDocument2 = await Get(repo + "/commits/HEAD");
			JsonElement rootElement2 = jsonDocument2.RootElement;
			string text3 = rootElement2.GetProperty("sha").GetString();
			choices.Add(new Download(repo, text3.Substring(0, 10), text3, "", "https://codeload.github.com/" + repo + "/zip/" + text3, rootElement2.GetProperty("commit").GetProperty("message").GetString() ?? ""));
		}
		if (choices.Count == 0)
		{
			throw new IOException("No ZIP or EXE in the latest release. The installed game is unchanged.");
		}
		return choices;
	}

	public async Task<List<Download>> Candidates()
	{
		GameBuild info = Imported;
		if (Official)
		{
			return new List<Download>(1) { await Newest(Details ?? throw new IOException("Game is no longer listed.")) };
		}
		return (await Options(info.Repository, info.Asset == "")).OrderByDescending((Download x) => (!(x.Asset == info.Asset)) ? ((Format(x.Asset) == Format(info.Asset)) ? 1 : 0) : 2).ToList();
		static string Format(string file)
		{
			return Regex.Replace(file, "\\d+(\\.\\d+)*", "#").ToLowerInvariant();
		}
	}

	public void SetLatest(Download download)
	{
		Preview = download;
		Installed = Imported.Version;
		ref string? latest = ref Latest;
		string? text;
		if (download.Token == Imported.Token)
		{
			text = Installed;
		}
		else
		{
			text = ((download.Version == Installed) ? (download.Version + " (revised)") : download.Version);
		}
		latest = text;
	}

	public async Task CheckLatest()
	{
		if (Imported != null)
		{
			SetLatest((await Candidates())[0]);
			return;
		}
		Installed = (await Run(Folder, "git", "rev-parse", "HEAD")).Substring(0, 10);
		Latest = (await Run(Root, "git", "ls-remote", Repo + ".git", "HEAD")).Substring(0, 10);
	}

	private static string SafePath(string root, string name)
	{
		if (name.Replace('\\', '/').Split('/').Any((string x) =>
		{
			switch (x)
			{
			default:
				if (!x.EndsWith('.') && !x.EndsWith(' ') && x.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
				{
					return Regex.IsMatch(x, "^(CON|PRN|AUX|NUL|COM\\d|LPT\\d)(\\.|$)", RegexOptions.IgnoreCase);
				}
				break;
			case "":
			case ".":
			case "..":
				break;
			}
			return true;
		}))
		{
			throw new InvalidDataException("Unsafe file name in archive.");
		}
		string fullPath = Path.GetFullPath(Path.Combine(root, name));
		if (!fullPath.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Path outside game folder.");
		}
		return fullPath;
	}

	private static void Extract(string archive, string dir)
	{
		using ZipArchive zipArchive = ZipFile.OpenRead(archive);
		long num = 0L;
		if (zipArchive.Entries.Count > 60000)
		{
			throw new InvalidDataException("Too many files.");
		}
		foreach (ZipArchiveEntry entry in zipArchive.Entries)
		{
			if (((entry.ExternalAttributes >> 16) & 0xF000) == 40960 || (entry.ExternalAttributes & 0x400) != 0)
			{
				throw new InvalidDataException("Linked files are unsupported.");
			}
			if (entry.Length > 8589934592L - num)
			{
				throw new InvalidDataException("Expanded game exceeds 8 GB.");
			}
			num += entry.Length;
			if (!(entry.Name == ""))
			{
				string text = SafePath(dir, entry.FullName);
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				entry.ExtractToFile(text);
			}
		}
	}

	private static string NewVersion()
	{
		return "v" + DateTime.UtcNow.Ticks;
	}

	public static Task<string> Fetch(Download item)
	{
		return Fetch(item, fixture: false);
	}

	private static async Task<string> Fetch(Download item, bool fixture)
	{
		string text = Locations.Root(Key(item.Repository));
		Directory.CreateDirectory(text);
		string dir = Path.Combine(text, NewVersion());
		Directory.CreateDirectory(dir);
		bool exe = item.Asset.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
		string path = (exe ? Path.Combine(dir, "Game.exe") : (dir + ".zip"));
		using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30L));
		if (fixture)
		{
			File.Copy(Path.Combine("Fixtures", item.Asset), path);
		}
		else
		{
			using HttpResponseMessage response = await github.GetAsync(item.Location, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
			response.EnsureSuccessStatusCode();
			await using Stream input = await response.Content.ReadAsStreamAsync();
			await using FileStream file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
			byte[] buffer = new byte[131072];
			int num;
			while ((num = await input.ReadAsync(buffer, timeout.Token)) > 0)
			{
				if (file.Length + num > 4294967296L)
				{
					throw new IOException("Download exceeds 4 GB.");
				}
				await file.WriteAsync(buffer.AsMemory(0, num), timeout.Token);
			}
		}
		if (item.Token.StartsWith("sha256-"))
		{
			using FileStream file = File.OpenRead(path);
			if (!Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(item.Token.Substring(7), StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("Game download failed verification.");
			}
		}
		if (!exe)
		{
			Extract(path, dir);
			File.Delete(path);
		}
		return dir;
	}

	private static IEnumerable<string> Files(string dir)
	{
		return from x in Directory.EnumerateFiles(dir, "*", new EnumerationOptions
			{
				RecurseSubdirectories = true,
				MaxRecursionDepth = 12,
				AttributesToSkip = FileAttributes.ReparsePoint
			})
			select Path.GetRelativePath(dir, x) into x
			where !Regex.IsMatch(x, "(^|\\\\)(node_modules|\\.git|\\.studio-env)(\\\\|$)", RegexOptions.IgnoreCase)
			select x;
	}

	public static List<Choice> Detect(string dir, bool allowArchives = true)
	{
		List<Choice> list = new List<Choice>();
		foreach (string item in from x in Files(dir)
			orderby x.Length
			select x)
		{
			string text = Path.GetFileName(item).ToLowerInvariant();
			string path = Path.Combine(dir, item);
			if (allowArchives && text.EndsWith(".zip"))
			{
				list.Add(new Choice("ZIP", item));
			}
			if (text.EndsWith(".exe") && !Regex.IsMatch(text, "unins|unitycrash|vcredist|crashreport|handler|redist|setup|installer"))
			{
				list.Add(new Choice("Windows", item));
			}
			if (text == "index.html")
			{
				string path2 = Path.Combine(Path.GetDirectoryName(path), "package.json");
				if (File.Exists(path2) && File.ReadAllText(path2).Contains("\"vite\""))
				{
					list.Add(new Choice("Vite", item));
				}
				else
				{
					list.Add(new Choice("Web", item));
				}
			}
			if (text.EndsWith(".csproj") && Regex.IsMatch(File.ReadAllText(path), "<OutputType>\\s*(Win)?Exe\\s*</OutputType>", RegexOptions.IgnoreCase))
			{
				list.Add(new Choice(".NET", item));
			}
			bool flag;
			switch (text)
			{
			case "main.py":
			case "game.py":
			case "__main__.py":
			case "app.py":
			case "run.py":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				list.Add(new Choice("Python", item));
			}
		}
		if (list.Count == 0)
		{
			string[] array = (from x in Files(dir)
				where x.EndsWith(".py", StringComparison.OrdinalIgnoreCase)
				select x).ToArray();
			if (array.Length == 1)
			{
				list.Add(new Choice("Python", array[0]));
			}
		}
		if (list.Count == 0)
		{
			throw new IOException("No playable entry found. Try a Windows release ZIP containing the compiled game. Unity and Godot source projects need an exported build.");
		}
		return list.OrderBy((Choice x) => x.Kind == "ZIP").ToList();
	}

	public static string UnpackGame(string dir, Choice archive)
	{
		string archive2 = SafePath(dir, archive.File);
		string text = Path.Combine(Path.GetDirectoryName(dir), NewVersion());
		Directory.CreateDirectory(text);
		Extract(archive2, text);
		return text;
	}

	private static async Task<string> Build(string dir, Choice choice)
	{
		string path = SafePath(dir, choice.File);
		string work = Path.GetDirectoryName(path);
		switch (choice.Kind)
		{
		case "Vite":
		{
			string text = (File.Exists(work + "/package-lock.json") ? "ci" : "install");
			await Run(work, "cmd.exe", "/d", "/c", "npm " + text + " --ignore-scripts --no-audit --no-fund");
			await Run(work, "node", "node_modules/vite/bin/vite.js", "build");
			return Path.GetRelativePath(dir, work + "/dist/index.html");
		}
		case ".NET":
		{
			string output = Path.Combine(dir, ".studio-build");
			await Run(work, "dotnet", "publish", path, "-c", "Release", "-o", output);
			string[] files = Directory.GetFiles(output, "*.exe");
			string text2 = files.FirstOrDefault((string x) => Path.GetFileNameWithoutExtension(x) == Path.GetFileNameWithoutExtension(path)) ?? files.SingleOrDefault();
			return Path.GetRelativePath(dir, text2 ?? throw new IOException("No Windows executable in publish output."));
		}
		case "Python":
		{
			string env = Path.Combine(dir, ".studio-env");
			if (Directory.Exists(env))
			{
				throw new IOException("Archive includes a reserved environment folder.");
			}
			await Run(work, "python", "-m", "venv", env);
			if (File.Exists(work + "/requirements.txt"))
			{
				await Run(work, env + "/Scripts/python.exe", "-m", "pip", "install", "-r", "requirements.txt");
			}
			break;
		}
		}
		return choice.File;
	}

	private static int PortFor(string id)
	{
		string path = Directory.CreateDirectory("Saves/" + id).FullName + "/port.txt";
		if (File.Exists(path))
		{
			return int.Parse(File.ReadAllText(path));
		}
		HashSet<string> ports = (from x in Directory.GetDirectories("Saves", "gh-*")
			select x + "/port.txt").Where(File.Exists).Select(File.ReadAllText).ToHashSet();
		int result = Enumerable.Range(18500, 10000).First((int x) => !ports.Contains(x.ToString()));
		File.WriteAllText(path, result.ToString());
		return result;
	}

	private static Project FromInfo(GameBuild data)
	{
		string text = ParseRepo(data.Repository);
		string id = Key(text);
		string text2 = text.Split('/')[1].Replace('-', ' ').Replace('_', ' ');
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(data.Entry);
		if (data.Kind == "Windows" && text2.Replace(" ", "").Equals(fileNameWithoutExtension + "game", StringComparison.OrdinalIgnoreCase))
		{
			text2 = fileNameWithoutExtension;
		}
		else if (text2 == text2.ToLowerInvariant())
		{
			text2 = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text2);
		}
		text2 = Catalog.FirstOrDefault((Project x) => x.Id == id)?.Title ?? text2;
		return new Project(id, text2, data.Kind, data.Entry, text + "  •  " + data.Version, data.Port)
		{
			Imported = data,
			Installed = data.Version
		};
	}

	private static Project ReadVersion(string root, string version)
	{
		if (!Regex.IsMatch(version, "^v[0-9]+$"))
		{
			throw new IOException("Invalid version.");
		}
		GameBuild gameBuild = JsonSerializer.Deserialize<GameBuild>(File.ReadAllText(root + "/" + version + ".json"));
		Project project = FromInfo(gameBuild);
		if (!Path.GetFullPath(root).Equals(project.Root, StringComparison.OrdinalIgnoreCase))
		{
			throw new IOException("Repository mismatch.");
		}
		SafePath(root + "/" + version, gameBuild.Entry);
		if (gameBuild.Cover != null)
		{
			SafePath(root + "/" + version, gameBuild.Cover);
		}
		return project;
	}

	public static List<string> LoadGames()
	{
		List<string> list = new List<string>();
		foreach (string item in Locations.Ids())
		{
			if (Locations.Get(item).Hidden != null)
			{
				continue;
			}
			string text = Locations.Root(item);
			if (!File.Exists(text + "/versions.json"))
			{
				continue;
			}
			try
			{
				string version = JsonSerializer.Deserialize<string[]>(File.ReadAllText(text + "/versions.json"))[0];
				Project game = ReadVersion(text, version);
				if (!All.Any((Project x) => x.Id == game.Id))
				{
					All.Add(game);
				}
			}
			catch (Exception ex)
			{
				list.Add(Path.GetFileName(text) + " " + ex.Message);
			}
		}
		return list;
	}

	private IEnumerable<string> SaveFolders()
	{
		foreach (string parent in new string[2]
		{
			"",
			Path.GetDirectoryName(Entry) ?? ""
		}.Distinct())
		{
			string[] array = new string[4] { "save", "saves", "savegames", "saved" };
			foreach (string text in array)
			{
				if (Directory.Exists(Path.Combine(Folder, parent, text)))
				{
					yield return Path.Combine(parent, text);
				}
			}
		}
	}

	private static async Task<Project> Commit(Project game, string version, Project? old, bool undo)
	{
		string target = Path.Combine(game.Root, version);
		string text = SafePath(target, game.Entry);
		if (!File.Exists(text) || new FileInfo(text).Length == 0L)
		{
			throw new IOException("Missing or empty game entry.");
		}
		if (game.Kind == "Python" && !File.Exists(target + "/.studio-env/Scripts/python.exe"))
		{
			throw new IOException("Python environment missing.");
		}
		if (game.Kind == "Windows" || game.Kind == ".NET")
		{
			using FileStream peStream = File.OpenRead(text);
			using PEReader pEReader = new PEReader((Stream)peStream);
			if (pEReader.PEHeaders.PEHeader == null || pEReader.PEHeaders.IsDll)
			{
				throw new IOException("Invalid Windows executable.");
			}
		}
		if (game.Official && game.Imported?.Repository == "AliformD/AdventureRogueLikeForm")
		{
			string text2 = Path.ChangeExtension(text, ".pck");
			if (!File.Exists(text2) || new FileInfo(text2).Length == 0L || !Directory.EnumerateFiles(target, "spells.json", SearchOption.AllDirectories).Any() || !Directory.EnumerateFiles(target, "AdventureRogueLikeGodot.dll", SearchOption.AllDirectories).Any())
			{
				throw new InvalidDataException("Incomplete Godot export. The Windows game needs its PCK, runtime and data folder.");
			}
		}
		if (game.Static)
		{
			await game.ProbeStatic(target);
		}
		if (old != null)
		{
			if (old.Id != game.Id)
			{
				throw new IOException("Repository mismatch.");
			}
			old.Backup();
			if (!undo && old.Port == 0 && game.Port == 0)
			{
				foreach (string item in old.SaveFolders())
				{
					string path = ((Path.GetDirectoryName(item) == Path.GetDirectoryName(old.Entry)) ? Path.Combine(Path.GetDirectoryName(game.Entry) ?? "", Path.GetFileName(item)) : item);
					CopyTree(Path.Combine(old.Folder, item), Path.Combine(target, path));
				}
			}
		}
		await game.SwitchVersion(version, old, undo);
		return game;
	}

	public static async Task<Project> Install(Download item, string dir, Choice choice, Project? old)
	{
		string id = Key(item.Repository);
		if (old == null && Locations.Get(id).Hidden != null)
		{
			throw new IOException("Use Settings to restore this project first.");
		}
		if (old == null && File.Exists(Locations.Root(id) + "/versions.json"))
		{
			throw new IOException("Already installed.");
		}
		string cover = (from x in Files(dir)
			where Regex.IsMatch(Path.GetFileName(x), "^(cover|header|banner|capsule|screenshot|logo|icon|preview|title|artwork)[-_0-9]*\\.(png|jpe?g)$", RegexOptions.IgnoreCase)
			orderby Regex.IsMatch(x, "(icon|logo)", RegexOptions.IgnoreCase), x.Length
			select x).FirstOrDefault();
		string entry = await Build(dir, choice);
		string kind = choice.Kind;
		int port = ((kind == "Web" || kind == "Vite") ? PortFor(id) : 0);
		GameBuild gameBuild = new GameBuild(item.Repository, item.Version, item.Token, item.Asset, choice.Kind, entry, port, cover, item.Notes);
		File.WriteAllText(dir + ".json", JsonSerializer.Serialize(gameBuild));
		return await Commit(FromInfo(gameBuild), Path.GetFileName(dir), old, undo: false);
	}

	public async Task<Project> Revert()
	{
		string version = Versions[1];
		return await Commit(ReadVersion(Root, version), version, this, undo: true);
	}

	public static async Task TestCommunity(bool online)
	{
		string original = Directory.GetCurrentDirectory();
		DirectoryInfo temp = Directory.CreateDirectory("Logs/import-" + Guid.NewGuid().ToString("N"));
		string text = "test-studio/web-game";
		string key = Key(text);
		try
		{
			Directory.SetCurrentDirectory(temp.FullName);
			Assert(ParseRepo("https://github.com/test-studio/web-game.git") == text, "URL parsing failed");
			try
			{
				ParseRepo("https://example.com/user/game");
				throw new Exception("Host accepted");
			}
			catch (ArgumentException)
			{
			}
			string dir = Version("1");
			using (ZipArchive zipArchive = ZipFile.Open("game.zip", ZipArchiveMode.Create))
			{
				using StreamWriter streamWriter = new StreamWriter(zipArchive.CreateEntry("first/index.html").Open());
				streamWriter.Write("<h1>Sample game</h1>");
			}
			Extract("game.zip", dir);
			Download item = new Download(text, "1", "sha1", "", "", "Notes");
			Project a = await Install(item, dir, Detect(dir).Single(), null);
			Assert(a.Port > 0 && a.Static, "Bad web configuration");
			await a.Start(test: true);
			try
			{
				Assert((await client.GetStringAsync(a.Url)).Contains("Sample game"), "Game not served");
			}
			finally
			{
				await a.Stop();
			}
			string root = a.Root;
			Locations.Relocate(parent: Directory.CreateDirectory("New library").FullName, game: a);
			Assert(!Directory.Exists(root) && File.Exists(Path.Combine(a.ExplorePath(), a.Entry)), "Move or folder lookup failed");
			try
			{
				Locations.Relocate(a, a.Folder);
				throw new Exception("Nested move accepted");
			}
			catch (IOException)
			{
			}
			Assert(LoadGames().Count == 0 && All.Any((Project p) => p.Id == key && p.Root == a.Root), "Moved game did not reload");
			All.RemoveAll((Project p) => p.Id == key);
			Locations.Unlink(a);
			Assert(LoadGames().Count == 0 && All.All((Project p) => p.Id != key) && Directory.Exists(a.Root), "Hidden game reappeared");
			a = RestoreEntry(key);
			Assert(a.ExplorePath() == a.Folder, "Restore failed");
			All.RemoveAll((Project p) => p.Id == key);
			DirectoryInfo storage = Directory.CreateDirectory(a.Vault + "/Edge/Default/Local Storage");
			File.WriteAllText(storage.FullName + "/sample.txt", "progress");
			BuildNotes initialNotes = await a.NotesFor("v1");
			Assert(initialNotes.Event == "Installed" && initialNotes.Body == "Notes", "Missing install notes");
			Download next = item with
			{
				Token = "sha2",
				Version = "2",
				Notes = "New game mode"
			};
			a.SetLatest(next);
			Assert(a.Available, "Missing update badge");
			string v2 = Version("2");
			File.WriteAllText(v2 + "/index.html", "New game");
			Project b = await a.Upgrade((Download _) => Task.FromResult(v2));
			BuildNotes patch = await b.NotesFor("v2");
			Assert(patch.Event == "Last updated" && patch.When >= initialNotes.When && patch.Body == "New game mode", "Missing update details");
			Assert(b.Port == a.Port && Directory.GetFiles(a.Vault, "*.zip").Length == 1, "Save backup or port failed");
			string text2 = Version("3");
			File.WriteAllText(text2 + "/index.html", "");
			try
			{
				await Install(next, text2, Detect(text2).Single(), b);
				throw new Exception("Bad game installed");
			}
			catch (IOException)
			{
			}
			Assert(b.Versions[0] == "v2", "Failed update replaced active game");
			Assert(await b.NotesFor(b.Versions[0]) == patch, "Failed update changed notes");
			Project first = await b.Revert();
			Assert(await first.NotesFor(first.Versions[0]) == initialNotes, "Rollback lost original timestamp");
			Assert(first.Installed == "1" && first.Versions[0] == "v1", "Rollback failed");
			Assert(LoadGames().Count == 0 && All.Any((Project x) => x.Id == key), "Library reload failed");
			All.RemoveAll((Project x) => x.Id == key);
			try
			{
				Locations.Unlink(first, (string _) =>
				{
					throw new OperationCanceledException();
				});
			}
			catch (OperationCanceledException)
			{
			}
			Assert(Locations.Get(key).Hidden == null && Directory.Exists(first.Root), "Canceled uninstall changed state");
			first.Backup();
			Locations.Unlink(first, (string sourceDirName) =>
			{
				Directory.Move(sourceDirName, Path.Combine(first.Vault, "Removed-test"));
			});
			Assert(!Directory.Exists(first.Root) && File.Exists(storage.FullName + "/sample.txt"), "Uninstall lost storage");
			using (ZipArchive zipArchive2 = ZipFile.Open("invalid.zip", ZipArchiveMode.Create))
			{
				zipArchive2.CreateEntry("../outside");
			}
			try
			{
				Extract("invalid.zip", Version("4"));
				throw new Exception("Unsafe path accepted");
			}
			catch (InvalidDataException)
			{
			}
			string sample = Version("5");
			File.Copy("game.zip", sample + "/windows.zip");
			Assert(Detect(UnpackGame(sample, Detect(sample).Single()), allowArchives: false).Single().Kind == "Web", "Nested archive failed");
			File.WriteAllText(sample + "/main.py", "pass");
			File.WriteAllText(sample + "/Game.csproj", "<OutputType>WinExe</OutputType>");
			File.WriteAllText(sample + "/index.html", "game");
			File.WriteAllText(sample + "/package.json", "{\"dependencies\":{\"vite\":\"1\"}}");
			File.WriteAllText(sample + "/Game.exe", "test");
			Assert((from x in Detect(sample, allowArchives: false)
				select x.Kind).ToHashSet().SetEquals(new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "Windows", "Python", "Vite", ".NET" })), "Entry detection failed");
			Download native = item with
			{
				Asset = "win-x64.zip",
				Version = "5",
				Token = "asset5"
			};
			Choice choice = Detect(sample).Single((Choice x) => x.Kind == "Windows");
			File.Copy(Environment.ProcessPath, sample + "/Game.exe", overwrite: true);
			Project installed = await Install(native, sample, choice, null);
			Assert((await installed.NotesFor("v5")).Source == "Release notes", "Missing release notes");
			Directory.CreateDirectory(sample + "/Saves");
			File.WriteAllText(sample + "/Saves/game.sav", "slot one");
			string updated = Version("6");
			File.Copy(Environment.ProcessPath, updated + "/Game.exe");
			installed.SetLatest(native with
			{
				Version = "6",
				Token = "asset6",
				Asset = "win-arm.zip"
			});
			try
			{
				await installed.Upgrade((Download _) => Task.FromResult(updated));
				throw new Exception("Changed asset accepted");
			}
			catch (IOException)
			{
			}
			installed.SetLatest(native with
			{
				Version = "6",
				Token = "asset6"
			});
			Assert(File.ReadAllText((await installed.Upgrade((Download _) => Task.FromResult(updated))).Folder + "/Saves/game.sav") == "slot one", "Windows save migration failed");
			Shortcut custom = new Shortcut("local-" + Guid.NewGuid().ToString("N"), "Test command", "Command", "", temp.FullName, "echo studio-command-ok > command-result.txt", "", "", Warcraft: false);
			Preferences preferences = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(new Preferences
			{
				Links = new List<Shortcut>(1) { custom }
			}));
			Assert(!preferences.Automatic && !preferences.Links[0].AsGame().Managed, "Local entry or auto-update defaults failed");
			ProcessStartInfo processStartInfo = custom.StartInfo();
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.Arguments = processStartInfo.Arguments.Replace("/k ", "/c ");
			using (Process child = Process.Start(processStartInfo))
			{
				await child.WaitForExitAsync();
			}
			Assert(File.ReadAllText("command-result.txt").Trim() == "studio-command-ok", "Working folder or command failed");
			Shortcut shortcut = custom with
			{
				Platform = "Steam",
				SteamId = "570",
				Directory = "",
				Command = ""
			};
			DirectoryInfo directoryInfo = Directory.CreateDirectory("steamapps/common/Game/bin");
			File.WriteAllText("steamapps/appmanifest_570.acf", "\"appid\" \"570\"\n\"installdir\" \"Game\"\n\"name\" \"Sample game\"");
			string path = Path.Combine(directoryInfo.FullName, "game.exe");
			File.WriteAllText(path, "sample");
			(string, string)? tuple = Shortcut.SteamDetails(path);
			bool hasValue = tuple.HasValue;
			int condition;
			if (!hasValue)
			{
				condition = 0;
			}
			else if (!hasValue)
			{
				condition = 1;
			}
			else
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				condition = ((valueOrDefault.Item1 == "570" && valueOrDefault.Item2 == "Sample game") ? 1 : 0);
			}
			Assert((byte)condition != 0, "Steam manifest lookup failed");
			Assert(shortcut.StartInfo().FileName == "steam://rungameid/570", "Steam launch failed");
			Shortcut battle = shortcut with
			{
				Platform = "Battle.net",
				SteamId = "",
				Target = Environment.ProcessPath,
				Warcraft = true
			};
			Assert(battle.StartInfo().FileName == Environment.ProcessPath, "Battle.net shortcut failed");
			if (online)
			{
				string posts = await shortcut.GetNews();
				string text3 = await battle.GetNews();
				Assert(posts.Contains('•') && text3.Contains('•'), "Store news unavailable");
				Assert(Files(await Fetch((await Options("AliformD/Slowbro-Studios")).Single((Download x) => x.Source))).Any((string x) => Path.GetFileName(x) == "README.md"), "GitHub ZIP failed");
			}
		}
		finally
		{
			All.RemoveAll((Project x) => x.Id == key);
			Directory.SetCurrentDirectory(original);
		}
		static void Assert(bool flag, string message)
		{
			if (!flag)
			{
				throw new Exception(message);
			}
		}
		string Version(string text4)
		{
			return Directory.CreateDirectory(Locations.Root(key) + "/v" + text4).FullName;
		}
	}

	private static List<Project> LoadPersonal()
	{
		if (!File.Exists("personal-library.json"))
		{
			return new List<Project>();
		}
		return JsonSerializer.Deserialize<List<Project>>(File.ReadAllText("personal-library.json"));
	}

	public static void Open(string path)
	{
		Process.Start(new ProcessStartInfo(path.StartsWith("https://") ? path : Path.GetFullPath(path))
		{
			UseShellExecute = true
		});
	}

	private static ProcessStartInfo StartInfo(string dir, string exe, params string[] args)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			WorkingDirectory = dir,
			UseShellExecute = false,
			CreateNoWindow = true
		};
		foreach (string item in args)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		return processStartInfo;
	}

	private static async Task<string> Run(string dir, string exe, params string[] args)
	{
		ProcessStartInfo processStartInfo = StartInfo(dir, exe, args);
		if (exe == "git")
		{
			processStartInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
			processStartInfo.Environment["GCM_INTERACTIVE"] = "never";
		}
		bool redirectStandardError = (processStartInfo.RedirectStandardOutput = true);
		processStartInfo.RedirectStandardError = redirectStandardError;
		using Process p = Process.Start(processStartInfo);
		Task<string> output = p.StandardOutput.ReadToEndAsync();
		Task<string> error = p.StandardError.ReadToEndAsync();
		try
		{
			await p.WaitForExitAsync().WaitAsync((exe == "git" && args.Contains("ls-remote")) ? TimeSpan.FromSeconds(25L) : TimeSpan.FromMinutes(30L));
		}
		catch (TimeoutException)
		{
			if (!p.HasExited)
			{
				p.Kill(entireProcessTree: true);
			}
			throw;
		}
		string result = await output;
		string text = result;
		string text2 = text + await error;
		if (p.ExitCode != 0)
		{
			string message;
			if (text2.Length <= 1600)
			{
				message = text2;
			}
			else
			{
				message = text2.Substring(text2.Length - 1600);
			}
			throw new Exception(message);
		}
		return result.Trim();
	}

	public void Check(string dir)
	{
		string path = dir + "/" + Entry;
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			throw new IOException($"Missing {Entry} in {Id}.");
		}
	}

	public async Task Prepare(string dir)
	{
		if (Entry.StartsWith("dist/"))
		{
			await Run(dir, "cmd.exe", "/d", "/c", "npm ci --ignore-scripts --no-audit --no-fund");
			await Run(dir, "node", "node_modules/vite/bin/vite.js", "build");
		}
		else if (Recipe == "preview")
		{
			await Run(dir, "cmd.exe", "/d", "/c", "Preview\\Build.cmd");
		}
		else if (Id == "CityTycoon")
		{
			await Run(dir + "/" + Work, "dotnet", "publish", "-c", "Release", "-p:PublishTrimmed=false");
		}
		else if (Entry.EndsWith(".exe"))
		{
			await Run(dir + "/" + Work, "dotnet", "build", "-c", "Release");
		}
		Check(dir);
	}

	public async Task<string> Update(bool undo)
	{
		if (!Managed)
		{
			throw new InvalidOperationException("Local shortcuts are managed externally.");
		}
		if (Imported != null)
		{
			throw new InvalidOperationException("Use the community installer.");
		}
		if (Running)
		{
			throw new Exception("Close the project and stop its server first.");
		}
		string[] versions = Versions;
		string old = Folder;
		string next;
		if (undo)
		{
			if (versions.Length < 2)
			{
				return "No previous version yet.";
			}
			next = versions[1];
		}
		else
		{
			string text = (await Run(Root, "git", "ls-remote", Repo + ".git", "HEAD")).Split('\t')[0];
			if (text == await Run(old, "git", "rev-parse", "HEAD"))
			{
				return "Already up to date.";
			}
			next = "v" + DateTime.UtcNow.Ticks;
			await Run(Root, "git", "clone", "--depth", "31", "--filter=blob:none", Repo + ".git", next);
			await Prepare(Root + "/" + next);
		}
		return await Activate(next, undo);
	}

	private async Task<string> Activate(string next, bool undo)
	{
		string old = Folder;
		_ = Versions;
		string target = Root + "/" + next;
		Check(target);
		if (Static)
		{
			await ProbeStatic(target);
		}
		if (Port > 0 && !Static)
		{
			try
			{
				await Start(test: true, target);
			}
			finally
			{
				await Stop();
			}
		}
		Backup();
		if (!undo && Recipe == "agent")
		{
			string[] array = new string[3] { "results", "logs", "cache" };
			foreach (string text in array)
			{
				if (Directory.Exists(old + "/" + text))
				{
					CopyTree(old + "/" + text, target + "/" + text);
				}
			}
		}
		if (!undo && Recipe == "forms")
		{
			string directoryName = Path.GetDirectoryName(old + "/" + Entry);
			string directoryName2 = Path.GetDirectoryName(target + "/" + Entry);
			foreach (string item in Directory.EnumerateFiles(directoryName, "*_settings.json"))
			{
				File.Copy(item, directoryName2 + "/" + Path.GetFileName(item));
			}
			if (Directory.Exists(directoryName + "/Saves"))
			{
				CopyTree(directoryName + "/Saves", directoryName2 + "/Saves");
			}
		}
		await SwitchVersion(next, this, undo);
		return undo ? "Switched versions. The other copy remains available." : "Updated. Previous copy retained.";
	}

	private static void CopyTree(string src, string dst)
	{
		Directory.CreateDirectory(dst);
		string[] files = Directory.GetFiles(src);
		foreach (string text in files)
		{
			File.Copy(text, dst + "/" + Path.GetFileName(text));
		}
		files = Directory.GetDirectories(src);
		foreach (string text2 in files)
		{
			CopyTree(text2, dst + "/" + Path.GetFileName(text2));
		}
	}

	public string Backup()
	{
		if (Running)
		{
			throw new Exception("Close the app and stop its server before backing up.");
		}
		Directory.CreateDirectory(Vault);
		List<(string, string)> files = new List<(string, string)>();
		string[] array = new string[3] { "Local Storage", "IndexedDB", "File System" };
		foreach (string text in array)
		{
			Include(Vault + "/Edge/Default/" + text, "Edge/Default/" + text);
		}
		Include(Vault, "Data", "*.db*");
		if (Official && Imported?.Repository == "AliformD/AdventureRogueLikeForm")
		{
			InlineArray5<string> buffer = default;
			buffer[0] = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			buffer[1] = "Godot";
			buffer[2] = "app_userdata";
			buffer[3] = "Adventure Rogue-Like";
			buffer[4] = "Saves";
			Include(Path.Combine(buffer), "Godot/Saves");
		}
		if (Recipe == "forms")
		{
			string? directoryName = Path.GetDirectoryName(Folder + "/" + Entry);
			Include(directoryName + "/Saves", "Saves");
			Include(directoryName, "Settings", "*_settings.json");
		}
		if (Recipe == "preview")
		{
			Include(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "/" + Id, Id, "*.ini");
		}
		if (Recipe == "tracker")
		{
			Include(Folder + "/tracker", "tracker");
		}
		if (Imported != null && Port == 0)
		{
			foreach (string item in SaveFolders())
			{
				Include(Path.Combine(Folder, item), item);
			}
		}
		if (Recipe == "agent")
		{
			array = new string[3] { "results", "logs", "cache" };
			foreach (string text2 in array)
			{
				Include(Folder + "/" + text2, text2);
			}
		}
		if (files.Count == 0)
		{
			return "No recognized saves yet.";
		}
		string text3 = Vault + "/" + DateTime.Now.ToString("yyyyMMdd-HHmmss-ffff") + ".zip";
		using (ZipArchive destination = ZipFile.Open(text3 + ".partial", ZipArchiveMode.Create))
		{
			foreach (var (sourceFileName, entryName) in files)
			{
				destination.CreateEntryFromFile(sourceFileName, entryName);
			}
		}
		File.Move(text3 + ".partial", text3);
		return "Backup saved to " + Path.GetFileName(text3);
		void Include(string dir, string prefix, string pattern = "*")
		{
			if (Directory.Exists(dir))
			{
				foreach (string item2 in Directory.EnumerateFiles(dir, pattern, new EnumerationOptions
				{
					RecurseSubdirectories = true,
					AttributesToSkip = FileAttributes.ReparsePoint,
					IgnoreInaccessible = false
				}))
				{
					files.Add((item2, prefix + "/" + Path.GetRelativePath(dir, item2).Replace('\\', '/')));
				}
			}
		}
	}

	private async Task<WebApplication> Serve(string dir, int port)
	{
		WebApplicationBuilder webApplicationBuilder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			Args = Array.Empty<string>()
		});
		webApplicationBuilder.Logging.ClearProviders();
		webApplicationBuilder.WebHost.UseUrls("http://127.0.0.1:" + port);
		WebApplication app = webApplicationBuilder.Build();
		PhysicalFileProvider physicalFileProvider = new PhysicalFileProvider(Path.GetDirectoryName(dir + "/" + Entry));
		app.Lifetime.ApplicationStopped.Register(physicalFileProvider.Dispose);
		app.Use(async (HttpContext ctx, Func<Task> next) =>
		{
			string text = ctx.Request.Host.Host;
			if ((!(text == "localhost") && !(text == "127.0.0.1")) || ctx.Request.Path.Value.Split('/').Any((string x) => x.StartsWith('.')))
			{
				ctx.Response.StatusCode = 404;
			}
			else
			{
				ctx.Response.Headers.CacheControl = "no-store";
				if (ctx.Request.Path == (PathString)"/")
				{
					ctx.Request.Path = "/index.html";
				}
				await next();
			}
		});
		FileExtensionContentTypeProvider fileExtensionContentTypeProvider = new FileExtensionContentTypeProvider();
		fileExtensionContentTypeProvider.Mappings[".dat"] = "application/octet-stream";
		fileExtensionContentTypeProvider.Mappings[".webmanifest"] = "application/manifest+json";
		app.UseStaticFiles(new StaticFileOptions
		{
			FileProvider = physicalFileProvider,
			ContentTypeProvider = fileExtensionContentTypeProvider
		});
		await app.StartAsync();
		return app;
	}

	private async Task ProbeStatic(string dir)
	{
		await using WebApplication server = await Serve(dir, 0);
		try
		{
			await client.GetStringAsync(server.Urls.First());
		}
		finally
		{
			await server.StopAsync();
		}
	}

	public async Task Start(bool test = false, string? candidate = null)
	{
		if (Link != null)
		{
			if (!test)
			{
				await StartShortcut();
			}
			return;
		}
		string dir = candidate ?? Folder;
		Check(dir);
		string path = Path.GetFullPath(dir + "/" + Entry);
		if (Port == 0)
		{
			if (test)
			{
				return;
			}
			if (Running)
			{
				throw new Exception("Already running.");
			}
			await Task.Run((Func<string>)Backup);
			if (Imported != null)
			{
				ProcessStartInfo processStartInfo = StartInfo(Path.GetDirectoryName(path), path);
				processStartInfo.CreateNoWindow = false;
				if (Kind == "Python")
				{
					processStartInfo.FileName = Path.Combine(dir, ".studio-env", "Scripts", "python.exe");
					processStartInfo.ArgumentList.Add(path);
				}
				this.process = Process.Start(processStartInfo);
			}
			else if (!Entry.EndsWith(".exe"))
			{
				Open(path);
			}
			else
			{
				this.process = Process.Start(new ProcessStartInfo(path)
				{
					WorkingDirectory = dir,
					UseShellExecute = true
				});
			}
			return;
		}
		if (host == null)
		{
			Process process = this.process;
			if (process == null || process.HasExited)
			{
				if (!test)
				{
					await Task.Run((Func<string>)Backup);
				}
				using (TcpListener tcpListener = new TcpListener(IPAddress.Loopback, Port))
				{
					tcpListener.ExclusiveAddressUse = true;
					tcpListener.Start();
				}
				if (Static)
				{
					host = await Serve(dir, Port);
				}
				else
				{
					ProcessStartInfo processStartInfo2 = StartInfo(dir + "/" + Work, path, "--urls", "http://127.0.0.1:" + Port);
					processStartInfo2.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
					processStartInfo2.Environment["DOTNET_ROLL_FORWARD"] = "Major";
					processStartInfo2.Environment["AllowedHosts"] = "localhost;127.0.0.1";
					if (Recipe == "database")
					{
						processStartInfo2.Environment["ConnectionStrings__Default"] = "Data Source=" + (test ? ":memory:" : (Vault + "/" + Id.Replace("-", "").ToLowerInvariant() + ".db"));
						if (test)
						{
							processStartInfo2.Environment["Ingestion__DataSource"] = "Fixture";
							processStartInfo2.Environment["ConnectionStrings__Default"] = "Data Source=" + Path.GetFullPath("Logs/test.db");
						}
					}
					this.process = Process.Start(processStartInfo2);
				}
			}
		}
		try
		{
			int i = 0;
			Process process;
			while (true)
			{
				process = this.process;
				if (process != null && process.HasExited)
				{
					throw new Exception("Web server exited during startup.");
				}
				try
				{
					using HttpResponseMessage response = await client.GetAsync(Url);
					if (!response.IsSuccessStatusCode)
					{
						string text = await response.Content.ReadAsStringAsync();
						throw new IOException(text.Substring(0, Math.Min(1200, text.Length)));
					}
				}
				catch (HttpRequestException) when (i < 60)
				{
					await Task.Delay(250);
					goto IL_06e5;
				}
				break;
				IL_06e5:
				i++;
			}
			if (test)
			{
				return;
			}
			string exe = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) + "\\Microsoft\\Edge\\Application\\msedge.exe";
			Process process2 = Process.Start(StartInfo(dir, exe, "--no-first-run", "--disable-background-mode", "--user-data-dir=" + Path.Combine(Vault, "Edge"), "--app=" + Url));
			process = browser;
			if (process == null || process.HasExited)
			{
				browser = process2;
			}
		}
		catch
		{
			await Stop();
			throw;
		}
	}

	public async Task Stop()
	{
		if (Port != 0)
		{
			if (host != null)
			{
				await host.StopAsync();
				await host.DisposeAsync();
				host = null;
			}
			Process process = this.process;
			if (process != null && !process.HasExited)
			{
				this.process.Kill(entireProcessTree: true);
				await this.process.WaitForExitAsync();
			}
			this.process = null;
		}
	}

	internal void TestNativeRefresh(Action refresh)
	{
		if (Port != 0 || Running)
		{
			throw new InvalidOperationException();
		}
		using Process process = Process.GetCurrentProcess();
		this.process = process;
		try
		{
			refresh();
		}
		finally
		{
			this.process = null;
		}
	}

	public static async Task TestStorage()
	{
		string root = Directory.GetCurrentDirectory();
		DirectoryInfo directoryInfo = Directory.CreateDirectory("Logs/storage-" + Guid.NewGuid().ToString("N"));
		try
		{
			Directory.SetCurrentDirectory(directoryInfo.FullName);
			Project p = new Project("sample", "Test", "RPG", "sample.exe", "")
			{
				Recipe = "forms"
			};
			string[] array = new string[2] { "v1", "v2" };
			foreach (string text in array)
			{
				string path = p.Root + "/" + text + "/" + p.Entry;
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, "placeholder");
			}
			Directory.CreateDirectory(Path.GetDirectoryName(Save()));
			File.WriteAllText(Save(), "first");
			await p.Activate("v2", undo: false);
			if (File.ReadAllText(Save()) != "first")
			{
				throw new Exception("Migration failed");
			}
			File.WriteAllText(Save(), "second");
			await p.Update(undo: true);
			if (p.Versions[0] != "v1" || File.ReadAllText(Save()) != "first")
			{
				throw new Exception("Rollback failed");
			}
			try
			{
				await p.Activate("broken", undo: false);
				throw new Exception("Invalid version accepted");
			}
			catch (IOException) when (p.Versions[0] == "v1")
			{
			}
			HashSet<string> hashSet = new HashSet<string>();
			array = Directory.GetFiles(p.Vault, "*.zip");
			for (int i = 0; i < array.Length; i++)
			{
				using ZipArchive zipArchive = ZipFile.OpenRead(array[i]);
				using StreamReader streamReader = new StreamReader(zipArchive.GetEntry("Saves/slot.json").Open());
				hashSet.Add(streamReader.ReadToEnd());
			}
			if (!hashSet.SetEquals(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "first", "second" })))
			{
				throw new Exception("Backup recovery failed");
			}
			string Save()
			{
				return Path.GetDirectoryName(p.Folder + "/" + p.Entry) + "/Saves/slot.json";
			}
		}
		finally
		{
			Directory.SetCurrentDirectory(root);
		}
	}

	public async Task StartShortcut()
	{
		if (Link == null)
		{
			return;
		}
		if (Running)
		{
			throw new InvalidOperationException("This shortcut is already running.");
		}
		Process process = Process.Start(Link.StartInfo());
		if (Link.SteamId == "" && process != null)
		{
			this.process = process;
		}
		if (Link.Address == "")
		{
			return;
		}
		Uri uri = new Uri(Link.Address);
		for (int i = 0; i < 60; i++)
		{
			try
			{
				using TcpClient socket = new TcpClient();
				await socket.ConnectAsync(uri.Host, uri.Port).WaitAsync(TimeSpan.FromMilliseconds(400L));
				Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
				{
					UseShellExecute = true
				});
				return;
			}
			catch (SocketException)
			{
			}
			catch (TimeoutException)
			{
			}
			await Task.Delay(350);
		}
		throw new IOException("Command started. The local server isn't ready yet. Check its console.");
	}

	public static string AssetDate(string? token, string? asset)
	{
		if (!string.IsNullOrEmpty(asset))
		{
			string[] array = token?.Split('-', 3);
			if (array != null && array.Length == 3)
			{
				string input = array[2];
				if (DateTimeOffset.TryParse(input, out var result))
				{
					return (asset.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "ZIP" : "EXE") + " updated   " + result.ToLocalTime().ToString("MMM d, yyyy  ·  h:mm tt");
				}
			}
		}
		return "";
	}

	private string NotePath(string version)
	{
		return Path.Combine(Root, version + ".notes.json");
	}

	private BuildNotes? SavedNotes(string version)
	{
		try
		{
			string path = NotePath(version);
			return File.Exists(path) ? JsonSerializer.Deserialize<BuildNotes>(File.ReadAllText(path)) : null;
		}
		catch
		{
			return null;
		}
	}

	private BuildNotes Legacy(string version)
	{
		string path = Path.Combine(Root, version);
		if (Versions.Length > 1 && Versions[0] == version && string.CompareOrdinal(version, Versions[1]) > 0)
		{
			return new BuildNotes(File.GetLastWriteTimeUtc(Pointer), "Last updated (estimated)", "", "");
		}
		return new BuildNotes(Directory.GetCreationTimeUtc(path), "Installed (estimated)", "", "");
	}

	public string DateLabel()
	{
		if (Link != null)
		{
			return Link.Platform + "   •   External updates";
		}
		string version = Versions[0];
		if (!Directory.Exists(Folder))
		{
			return "Installation folder missing";
		}
		return (SavedNotes(version) ?? Legacy(version)).Label;
	}

	private static string Summary(string message)
	{
		string[] array = message.Trim().Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (array.Length == 0)
		{
			return "";
		}
		if (array[0].StartsWith("Merge pull request ") && array.Length > 1)
		{
			return array[1];
		}
		return array[0];
	}

	private static string Bullets(IEnumerable<string> messages)
	{
		return string.Join("\n\n", from x in (from x in messages.Select(Summary)
				where x.Length > 0
				select x).Distinct().Take(30)
			select "•  " + x);
	}

	private static async Task<(string, string)> GitNotes(string folder, string? previous)
	{
		string range = "HEAD";
		string heading = "Recent commits in this version";
		if (previous != null && Directory.Exists(previous + "/.git"))
		{
			string before = await Run(previous, "git", "rev-parse", "HEAD");
			try
			{
				await Run(folder, "git", "merge-base", "--is-ancestor", before, "HEAD");
				range = before + "..HEAD";
				heading = "Changes since " + before.Substring(0, 10);
			}
			catch
			{
			}
		}
		string text = await Run(folder, "git", "log", "--no-merges", "-30", "--format=%B%x1e", range);
		if (string.IsNullOrWhiteSpace(text))
		{
			text = await Run(folder, "git", "log", "-10", "--format=%B%x1e", range);
		}
		string[] array = text.Split('\u001e', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (array.Length == 1)
		{
			string text2 = array[0];
			if (text2.StartsWith("Merge pull request ") && text2.Contains('\n'))
			{
				text2 = text2.Substring(text2.IndexOf('\n') + 1).Trim();
			}
			return (heading, text2);
		}
		return (heading, Bullets(array));
	}

	private static async Task<(string, string)> CommunityNotes(GameBuild data, GameBuild? previous)
	{
		if (data.Asset != "" && !string.IsNullOrWhiteSpace(data.Notes))
		{
			return ("Release notes", data.Notes);
		}
		if (previous != null && ((data.Asset == "" && previous.Asset == "" && Regex.IsMatch(previous.Token, "^[a-f0-9]{40}$") && Regex.IsMatch(data.Token, "^[a-f0-9]{40}$")) || (data.Asset != "" && previous.Asset != "" && previous.Version != data.Version)))
		{
			try
			{
				string text = ((data.Asset == "") ? previous.Token : Uri.EscapeDataString(previous.Version));
				string text2 = ((data.Asset == "") ? data.Token : Uri.EscapeDataString(data.Version));
				using JsonDocument jsonDocument = await Get(data.Repository + "/compare/" + text + "..." + text2);
				string text3 = Bullets(from c in jsonDocument.RootElement.GetProperty("commits").EnumerateArray().Reverse()
					select c.GetProperty("commit").GetProperty("message").GetString() ?? "");
				if (text3.Length > 0)
				{
					return ("Changes since " + previous.Version, text3);
				}
			}
			catch
			{
			}
		}
		if (!string.IsNullOrWhiteSpace(data.Notes))
		{
			return ("Commit message", data.Notes);
		}
		return ("Release notes", "The developer did not publish notes for this release.");
	}

	private async Task SwitchVersion(string version, Project? previous, bool undo)
	{
		string[] versions = ((!(previous == null)) ? new string[2]
		{
			version,
			previous.Versions[0]
		} : new string[1] { version });
		if (!undo)
		{
			string source;
			string body;
			try
			{
				if (!(Imported == null))
				{
					(source, body) = await CommunityNotes(Imported, previous?.Imported);
				}
				else
				{
					(source, body) = await GitNotes(Path.Combine(Root, version), previous?.Folder);
				}
			}
			catch
			{
				source = "Repository history";
				body = "Commit details were unavailable for this build.";
			}
			BuildNotes value = new BuildNotes(DateTimeOffset.UtcNow, (previous == null) ? "Installed" : "Last updated", source, body);
			File.WriteAllText(NotePath(version), JsonSerializer.Serialize(value));
		}
		File.WriteAllText(Pointer + ".tmp", JsonSerializer.Serialize(versions));
		File.Move(Pointer + ".tmp", Pointer, overwrite: true);
	}

	public async Task<BuildNotes> NotesFor(string version, bool deepen = false)
	{
		BuildNotes buildNotes = SavedNotes(version);
		if (buildNotes != null && !deepen)
		{
			return buildNotes;
		}
		string folder = Path.Combine(Root, version);
		BuildNotes stamp = buildNotes ?? Legacy(version);
		string previous = Versions.Skip(1).FirstOrDefault();
		if (deepen && Imported == null)
		{
			string text = await Run(folder, "git", "rev-parse", "HEAD");
			await Run(folder, "git", "fetch", "--no-write-fetch-head", "--no-tags", "--depth=31", Repo + ".git", text);
		}
		string source;
		string body;
		if (!(Imported == null))
		{
			(source, body) = await CommunityNotes(ReadVersion(Root, version).Imported, null);
		}
		else
		{
			(source, body) = await GitNotes(folder, (previous != null && version == Versions[0] && string.CompareOrdinal(version, previous) > 0) ? Path.Combine(Root, previous) : null);
		}
		BuildNotes buildNotes2 = stamp with
		{
			Source = source,
			Body = body
		};
		if (deepen)
		{
			File.WriteAllText(NotePath(version), JsonSerializer.Serialize(buildNotes2));
		}
		return buildNotes2;
	}

	public static Project RestoreEntry(string id)
	{
		LibraryEntry libraryEntry = Locations.Get(id);
		Project project = LoadPersonal().FirstOrDefault((Project p) => p.Id == id);
		if (project == null)
		{
			string text = Locations.Root(id);
			string version = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(text, "versions.json")))[0];
			project = ReadVersion(text, version);
		}
		if (!Directory.Exists(project.Folder))
		{
			throw new IOException("Reconnect the drive containing " + project.Root);
		}
		Locations.Set(id, libraryEntry with
		{
			Hidden = null
		});
		if (!All.Any((Project p) => p.Id == id))
		{
			All.Add(project);
		}
		return project;
	}

	public string? ExplorePath()
	{
		if (Link == null)
		{
			if (!Directory.Exists(Folder))
			{
				if (!Directory.Exists(Root))
				{
					return null;
				}
				return Root;
			}
			return Folder;
		}
		if (Directory.Exists(Link.Location))
		{
			return Link.Location;
		}
		if (Link.Platform != "Steam" || Link.SteamId == "")
		{
			return null;
		}
		if (!(Registry.GetValue("HKEY_CURRENT_USER\\Software\\Valve\\Steam", "SteamPath", null) is string text))
		{
			return null;
		}
		List<string> list = new List<string> { text };
		string path = Path.Combine(text, "steamapps", "libraryfolders.vdf");
		if (File.Exists(path))
		{
			foreach (string item in File.ReadLines(path))
			{
				string text2 = Value(item, "path");
				if (text2 != null)
				{
					list.Add(text2);
				}
			}
		}
		foreach (string item2 in list)
		{
			string path2 = Path.Combine(item2, "steamapps", "appmanifest_" + Link.SteamId + ".acf");
			if (!File.Exists(path2))
			{
				continue;
			}
			foreach (string item3 in File.ReadLines(path2))
			{
				string text3 = Value(item3, "installdir");
				if (text3 != null && Path.GetFileName(text3) == text3)
				{
					string text4 = Path.Combine(item2, "steamapps", "common", text3);
					if (Directory.Exists(text4))
					{
						return text4;
					}
				}
			}
		}
		return null;
		static string? Value(string line, string key)
		{
			string[] array = line.Split('"');
			if (array.Length < 4 || !array[1].Equals(key, StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			return array[3].Replace("\\\\", "\\");
		}
	}

	private static string Normalize(string name)
	{
		return Regex.Replace(name.ToLowerInvariant(), "\\d+(?:\\.\\d+)*", "#");
	}

	public static Choice MatchEntry(string dir, GameBuild build)
	{
		List<Choice> list = (from x in Detect(dir)
			where x.Kind == build.Kind
			select x).ToList();
		Choice choice = list.FirstOrDefault((Choice x) => x.File.Equals(build.Entry, StringComparison.OrdinalIgnoreCase));
		if (choice != null)
		{
			return choice;
		}
		List<Choice> list2 = list.Where((Choice x) => Path.GetFileName(x.File).Equals(Path.GetFileName(build.Entry), StringComparison.OrdinalIgnoreCase)).ToList();
		if (list2.Count == 1)
		{
			return list2[0];
		}
		if (list.Count == 1 && build.Kind == ".NET")
		{
			return list[0];
		}
		throw new InvalidOperationException("Entry changed. Choose the download manually.");
	}

	public async Task<Project> Upgrade(Func<Download, Task<string>>? download = null)
	{
		if (Running || !Managed)
		{
			throw new InvalidOperationException("Close the game before updating.");
		}
		if (Imported == null)
		{
			await Update(undo: false);
			Installed = (await Run(Folder, "git", "rev-parse", "HEAD")).Substring(0, 10);
			Latest = Installed;
			Pending = null;
			return this;
		}
		Download item = Preview ?? throw new IOException("Check for a release first.");
		if (item.Repository != Imported.Repository || (!Official && Normalize(item.Asset) != Normalize(Imported.Asset)))
		{
			NeedsReview = true;
			throw new IOException("Release package changed. Choose a download manually.");
		}
		string dir = await (download ?? new Func<Download, Task<string>>(Fetch))(item);
		Choice choice;
		try
		{
			List<Choice> list = Detect(dir);
			if (list.Count == 1 && list[0].Kind == "ZIP")
			{
				dir = UnpackGame(dir, list[0]);
			}
			choice = (Official ? FindEntry(list, Details?.Entry ?? Path.GetFileName(Imported.Entry)) : MatchEntry(dir, Imported));
		}
		catch
		{
			NeedsReview = true;
			throw;
		}
		Project project = await Install(item, dir, choice, this);
		project.Latest = project.Installed;
		return project;
	}

	public async Task Inspect()
	{
		Issue = null;
		await CheckLatest();
		if (!Available)
		{
			Pending = null;
			return;
		}
		if (Imported != null && Preview != null)
		{
			Pending = (await CommunityNotes(Imported with
			{
				Version = Preview.Version,
				Token = Preview.Token,
				Notes = Preview.Notes,
				Asset = Preview.Asset
			}, Imported)).Item2;
			return;
		}
		try
		{
			string before = await Run(Folder, "git", "rev-parse", "HEAD");
			string after = (await Run(Root, "git", "ls-remote", Repo + ".git", "HEAD")).Split('\t')[0];
			if (Regex.IsMatch(after, "^[a-f0-9]{40}$"))
			{
				await Run(Folder, "git", "fetch", "--no-tags", "--no-write-fetch-head", "--depth=18", "--filter=blob:none", Repo + ".git", after);
				Pending = Bullets((await Run(Folder, "git", "log", "--no-merges", "-12", "--format=%s", before + ".." + after)).Split('\n'));
			}
		}
		catch
		{
			Pending = null;
		}
	}
}
