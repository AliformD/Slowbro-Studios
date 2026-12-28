using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

internal static class Locations
{
	private static string FileFor(string id)
	{
		return Path.GetFullPath(Path.Combine("Saves", id, "library-location.json"));
	}

	public static LibraryEntry Get(string id)
	{
		string path = FileFor(id);
		if (!File.Exists(path))
		{
			return new LibraryEntry();
		}
		LibraryEntry? libraryEntry = JsonSerializer.Deserialize<LibraryEntry>(File.ReadAllText(path)) ?? throw new IOException("Invalid library entry.");
		string path2 = libraryEntry.Path;
		if (path2 != null && (!Path.IsPathFullyQualified(path2) || !Path.GetFileName(path2).Equals(id, StringComparison.OrdinalIgnoreCase)))
		{
			throw new IOException("Invalid installation path for " + id);
		}
		return libraryEntry;
	}

	public static void Set(string id, LibraryEntry entry)
	{
		string text = FileFor(id);
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(entry));
		File.Move(text + ".tmp", text, overwrite: true);
	}

	public static string Root(string id)
	{
		return Get(id).Path ?? Path.GetFullPath("Library/" + id);
	}

	public static IEnumerable<string> Ids()
	{
		HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] array = new string[2] { "Library", "Saves" };
		foreach (string path in array)
		{
			if (!Directory.Exists(path))
			{
				continue;
			}
			string[] directories = Directory.GetDirectories(path, "gh-*");
			foreach (string path2 in directories)
			{
				if (ids.Add(Path.GetFileName(path2)))
				{
					yield return Path.GetFileName(path2);
				}
			}
		}
	}

	public static IEnumerable<(string Id, string Name)> Hidden()
	{
		if (!Directory.Exists("Saves"))
		{
			yield break;
		}
		string[] directories = Directory.GetDirectories("Saves");
		for (int i = 0; i < directories.Length; i++)
		{
			string fileName = Path.GetFileName(directories[i]);
			string hidden = Get(fileName).Hidden;
			if (hidden != null && (fileName.StartsWith("gh-") || Directory.Exists(Root(fileName))))
			{
				yield return (Id: fileName, Name: hidden);
			}
		}
	}

	private static bool Within(string path, string parent)
	{
		return Path.GetFullPath(path).TrimEnd('\\').StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
	}

	private static void RequirePlain(string path)
	{
		if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
		{
			throw new IOException("Linked folders or files cannot be relocated safely. " + path);
		}
	}

	private static void CopyVerified(string from, string to)
	{
		RequirePlain(from);
		Directory.CreateDirectory(to);
		foreach (string item in Directory.EnumerateFileSystemEntries(from))
		{
			RequirePlain(item);
			string text = Path.Combine(to, Path.GetFileName(item));
			if (Directory.Exists(item))
			{
				CopyVerified(item, text);
				continue;
			}
			using FileStream fileStream = File.OpenRead(item);
			using (FileStream destination = File.Open(text, FileMode.CreateNew, FileAccess.Write))
			{
				fileStream.CopyTo(destination);
			}
			fileStream.Position = 0L;
			using FileStream source = File.OpenRead(text);
			if (!SHA256.HashData(fileStream).SequenceEqual(SHA256.HashData(source)))
			{
				throw new IOException("Copy verification failed.");
			}
		}
	}

	public static void Unlink(Project p, Action<string>? uninstall = null)
	{
		if (!p.Managed || p.Updating || p.Running)
		{
			throw new IOException("Close the project before removing it.");
		}
		LibraryEntry libraryEntry = Get(p.Id);
		string root = p.Root;
		Set(p.Id, libraryEntry with
		{
			Hidden = ((uninstall != null && p.Imported != null) ? null : p.Title)
		});
		try
		{
			uninstall?.Invoke(root);
		}
		catch
		{
			Set(p.Id, libraryEntry);
			throw;
		}
	}

	public static string Relocate(Project game, string parent)
	{
		if (!game.Managed || game.Updating || game.Running)
		{
			throw new IOException("Close the managed game before moving it.");
		}
		string root = game.Root;
		string fullPath = Path.GetFullPath(Path.Combine(parent, game.Id));
		RequirePlain(root);
		if (!Directory.Exists(parent) || Directory.Exists(fullPath) || File.Exists(fullPath) || Within(fullPath, root) || Within(fullPath, "Saves") || (Within(fullPath, "Library") && !Path.GetFullPath(parent).TrimEnd('\\').Equals(Path.GetFullPath("Library"), StringComparison.OrdinalIgnoreCase)))
		{
			throw new IOException("Choose a different parent folder outside the game's files. Existing folders will not be overwritten.");
		}
		foreach (Project item in Project.All.Where((Project x) => x.Managed))
		{
			if (Within(fullPath, item.Root) || Within(item.Root, fullPath) || Within(item.Root, root))
			{
				throw new IOException("Choose a separate location for each game.");
			}
		}
		LibraryEntry entry = Get(game.Id) with
		{
			Path = (fullPath.Equals(Path.GetFullPath("Library/" + game.Id), StringComparison.OrdinalIgnoreCase) ? null : fullPath)
		};
		game.Backup();
		if (string.Equals(Path.GetPathRoot(root), Path.GetPathRoot(fullPath), StringComparison.OrdinalIgnoreCase))
		{
			Directory.Move(root, fullPath);
			try
			{
				Set(game.Id, entry);
			}
			catch
			{
				Directory.Move(fullPath, root);
				throw;
			}
		}
		else
		{
			string text = fullPath + ".partial-" + Guid.NewGuid().ToString("N");
			CopyVerified(root, text);
			Directory.Move(text, fullPath);
			try
			{
				Set(game.Id, entry);
			}
			catch
			{
				Directory.Move(fullPath, text);
				throw;
			}
			try
			{
				Directory.Delete(root, recursive: true);
			}
			catch
			{
				return "Moved and verified. Some original files remain at " + root;
			}
		}
		return "Moved to " + fullPath;
	}
}
