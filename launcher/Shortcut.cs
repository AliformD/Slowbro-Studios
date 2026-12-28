using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal record Shortcut(string Id, string Title, string Platform, string Target, string Directory, string Command, string SteamId, string Address, bool Warcraft)
{
	public string NewsPage
	{
		get
		{
			if (!(Platform == "Steam") || !(SteamId != ""))
			{
				if (!Warcraft)
				{
					if (!(Platform == "Battle.net"))
					{
						return "";
					}
					return "https://news.blizzard.com/en-us/";
				}
				return "https://worldofwarcraft.blizzard.com/en-us/content-update-notes";
			}
			return "https://store.steampowered.com/news/app/" + SteamId;
		}
	}

	public bool HasFeed
	{
		get
		{
			if (!Warcraft)
			{
				if (Platform == "Steam")
				{
					return SteamId != "";
				}
				return false;
			}
			return true;
		}
	}

	public string LaunchTarget
	{
		get
		{
			if (!(SteamId != ""))
			{
				return Target;
			}
			return "steam://rungameid/" + SteamId;
		}
	}

	public string Location
	{
		get
		{
			string text;
			if (!(Directory != ""))
			{
				text = Path.GetDirectoryName(Target);
				if (text == null)
				{
					return "";
				}
			}
			else
			{
				text = Directory;
			}
			return text;
		}
	}

	private static readonly HttpClient feeds = new HttpClient
	{
		DefaultRequestHeaders = { { "User-Agent", "Slowbro-Studios/1.0" } }
	};

	public static (string Id, string Name)? SteamDetails(string path)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.GetDirectoryName(path));
		while (directoryInfo.Parent != null && !directoryInfo.Parent.Name.Equals("common", StringComparison.OrdinalIgnoreCase))
		{
			directoryInfo = directoryInfo.Parent;
		}
		DirectoryInfo directoryInfo2 = directoryInfo.Parent?.Parent;
		if (directoryInfo2 == null || !directoryInfo2.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		foreach (FileInfo item in directoryInfo2.EnumerateFiles("appmanifest_*.acf"))
		{
			string text;
			if (item.Length <= 2000000)
			{
				text = File.ReadAllText(item.FullName);
				if (Field("installdir").Equals(directoryInfo.Name, StringComparison.OrdinalIgnoreCase) && uint.TryParse(Field("appid"), out var result))
				{
					return (result.ToString(), Field("name"));
				}
			}
			string Field(string key)
			{
				return Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase).Groups[1].Value;
			}
		}
		return null;
	}

	public Project AsGame()
	{
		string id = Id;
		string title = Title;
		string platform = Platform;
		string target = Target;
		return new Project(id, title, platform, target, Platform switch
		{
			"Steam" => "Launch through Steam. Manage downloads in the Steam client.", 
			"Battle.net" => "Launch from your PC. Manage updates through Battle.net.", 
			"Command" => "Run your saved command in " + Directory, 
			_ => "Launch this game directly from your PC.", 
		})
		{
			Link = this
		};
	}

	public void Validate(bool existing = false)
	{
		if (!Regex.IsMatch(Id, "^local-[0-9a-f]{32}$") || string.IsNullOrWhiteSpace(Title))
		{
			throw new ArgumentException("Give this shortcut a name.");
		}
		if (SteamId != "" && (Platform != "Steam" || !uint.TryParse(SteamId, out var result) || result == 0 || result.ToString() != SteamId))
		{
			throw new ArgumentException("Use the Steam App ID number or a Steam store URL.");
		}
		if (Platform == "Command")
		{
			if (!Path.IsPathFullyQualified(Directory) || (!existing && !System.IO.Directory.Exists(Directory)) || string.IsNullOrWhiteSpace(Command) || Command.Contains('\n'))
			{
				throw new ArgumentException("Choose a working folder and enter one launch command.");
			}
			if (!(Address != ""))
			{
				return;
			}
			if (Uri.TryCreate(Address, UriKind.Absolute, out Uri result2) && result2.IsLoopback)
			{
				string scheme = result2.Scheme;
				if ((scheme == "http" || scheme == "https") && !(result2.UserInfo != ""))
				{
					return;
				}
			}
			throw new ArgumentException("Use a localhost address such as http://localhost:5173.");
		}
		if ((SteamId == "" || Target != "") && (!Path.IsPathFullyQualified(Target) || !Regex.IsMatch(Target, "\\.(exe|lnk|cmd|bat)$", RegexOptions.IgnoreCase) || (!existing && !File.Exists(Target))))
		{
			throw new ArgumentException("Choose an existing executable, shortcut or Windows script.");
		}
	}

	public ProcessStartInfo StartInfo()
	{
		Validate();
		if (Platform == "Command")
		{
			return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /k \"" + Command + "\"")
			{
				WorkingDirectory = Directory,
				UseShellExecute = true
			};
		}
		return new ProcessStartInfo(LaunchTarget)
		{
			UseShellExecute = true,
			WorkingDirectory = Location
		};
	}

	public void OpenClient()
	{
		if (Platform == "Steam" && SteamId != "")
		{
			Process.Start(new ProcessStartInfo("steam://nav/games/details/" + SteamId)
			{
				UseShellExecute = true
			});
			return;
		}
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Battle.net", "Battle.net Launcher.exe");
		if (Platform == "Battle.net" && File.Exists(path))
		{
			Project.Open(path);
		}
		else
		{
			Project.Open((NewsPage != "") ? NewsPage : "https://store.steampowered.com/");
		}
	}

	public async Task<string> GetNews()
	{
		if (!HasFeed)
		{
			return "Updates are managed outside Slowbro Studios.";
		}
		using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12L));
		string requestUri = (Warcraft ? NewsPage : ("https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=" + SteamId + "&count=6&maxlength=350&feeds=steam_community_announcements,steam_updates"));
		string text = await feeds.GetStringAsync(requestUri, timeout.Token);
		List<string> list = new List<string>();
		if (Warcraft)
		{
			int num = text.IndexOf("model = {\"blogs\"", StringComparison.Ordinal);
			if (num < 0)
			{
				throw new IOException("Blizzard feed format changed.");
			}
			int num2 = text.IndexOf("</script>", num, StringComparison.Ordinal);
			int num3 = num + 8;
			using JsonDocument jsonDocument = JsonDocument.Parse(text.Substring(num3, num2 - num3).Trim().TrimEnd(';'));
			foreach (JsonElement item in jsonDocument.RootElement.GetProperty("blogs").EnumerateArray().Take(6))
			{
				list.Add(item.GetProperty("published").GetDateTimeOffset().ToLocalTime()
					.ToString("MMM d") + "   •   " + WebUtility.HtmlDecode(item.GetProperty("title").GetString()));
			}
		}
		else
		{
			using JsonDocument jsonDocument2 = JsonDocument.Parse(text);
			foreach (JsonElement item2 in jsonDocument2.RootElement.GetProperty("appnews").GetProperty("newsitems").EnumerateArray())
			{
				list.Add(DateTimeOffset.FromUnixTimeSeconds(item2.GetProperty("date").GetInt64()).ToLocalTime().ToString("MMM d") + "   •   " + WebUtility.HtmlDecode(item2.GetProperty("title").GetString()));
			}
		}
		return (list.Count == 0) ? "No recent announcements. Check the official news page." : string.Join("\n\n", list);
	}
}
