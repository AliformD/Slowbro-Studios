using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

internal class Studio : Window
{
	private string? largeKey;

	private BitmapSource? largeImage;

	private const string side = "161820";

	private const string line = "2C303D";

	private const string soft = "272B37";

	private const string clear = "00000000";

	private readonly TextBlock section = Label("", 23.0, "F6F7FA", bold: true);

	private readonly TextBlock total = Label("", 13.0, "A1A7B7", bold: true);

	private readonly StackPanel layouts = new StackPanel
	{
		Orientation = Orientation.Horizontal
	};

	private readonly Dictionary<string, BuildNotes> cache = new Dictionary<string, BuildNotes>();

	private bool compact;

	private static readonly string[] modes = new string[5] { "GitHub repository", "Windows game or shortcut", "Folder + launch command", "Steam", "Battle.net" };

	private readonly Dictionary<string, string> fullArt = new Dictionary<string, string>();
	private readonly Dictionary<string, DateTime> backdropTimes = new();

	private bool playing = true;

	private readonly Grid stage = new Grid();

	private readonly Grid pages = new Grid();

	private readonly StackPanel icons = new StackPanel
	{
		Orientation = Orientation.Horizontal
	};

	private readonly ScrollViewer ribbon = new ScrollViewer
	{
		HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
		VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
	};

	private readonly DockPanel library = new DockPanel();

	private readonly WrapPanel filters = new WrapPanel();

	private readonly StackPanel nav = Row();

	private readonly Dictionary<string, BitmapSource> appIcons = new Dictionary<string, BitmapSource>();

	private const string white = "F6F7FA";

	private const string muted = "A1A7B7";

	private const string accent = "70E8C0";

	private const string panel = "1C1F29";

	private const string bg = "101218";

	private readonly WrapPanel tiles = new WrapPanel();

	private readonly TextBox query = new TextBox
	{
		Background = Brushes.Transparent,
		Foreground = ColorOf("F6F7FA"),
		CaretBrush = ColorOf("F6F7FA"),
		BorderThickness = new Thickness(0.0),
		Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
		FontSize = 14.0
	};

	private readonly TextBlock status = Label("", 13.0, "A1A7B7");

	private readonly ScrollViewer scroll = new ScrollViewer
	{
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto
	};

	private readonly Dictionary<string, BitmapSource> art = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);

	private readonly HashSet<string> favorites = (File.Exists("favorites.txt") ? new HashSet<string>(File.ReadAllLines("favorites.txt")) : new HashSet<string>());

	private Project selected = Project.First;

	private string group = "All";

	private bool busy;

	private bool closing;

	private Preferences settings = new Preferences();

	private readonly HashSet<string> requested = new HashSet<string>();

	private bool scanning;

	private bool preferencesLocked;

	private LauncherRelease? launcherUpdate;

	private readonly TextBlock launcherLabel = Label("", 14.0, "70E8C0", bold: true);

	private Button launcherButton = null!;

	private string SettingsFile => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Environment.ProcessPath), "studio-settings.json");

	private BitmapSource BackdropFor(Project p)
	{
		if (!fullArt.TryGetValue(p.Id, out string value))
		{
			return art[p.Id];
		}
		if (largeKey == p.Id && largeImage != null)
		{
			return largeImage;
		}
		try
		{
			largeImage = ReadArt(value);
			largeKey = p.Id;
			return largeImage;
		}
		catch (IOException)
		{
			return art[p.Id];
		}
		catch (NotSupportedException)
		{
			return art[p.Id];
		}
		catch (FormatException)
		{
			return art[p.Id];
		}
	}

	private async Task<string> DownloadGame(Project p)
	{
		status.Text = "Downloading and verifying " + p.Title + "…";
		Project project = await Task.Run(() => Project.GetGame(p.Listing));
		Replace(null, project);
		settings.Last = project.Id;
		return project.Title + " installed   ·   Ready to play";
	}

	private Border CatalogNews(Listing g)
	{
		Border border = Box(Viewer(new StackPanel
		{
			Children = 
			{
				(UIElement)Label(g.Status, 20.0, "70E8C0", bold: true),
				(UIElement)new TextBlock
				{
					Text = (g.Newest?.Notes ?? g.Problem ?? "Install downloads the newest version. Check for updates to see what’s in it."),
					FontSize = 15.0,
					LineHeight = 23.0,
					Foreground = ColorOf("F6F7FA"),
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0.0, 15.0, 0.0, 0.0)
				}
			}
		}), "EA141820", 16.0, "404956");
		border.Padding = new Thickness(20.0);
		return border;
	}

	private async Task CheckLauncher()
	{
		try
		{
			launcherUpdate = await SelfUpdate.Find();
		}
		catch
		{
			// Offline or GitHub is busy. The next check tries again, and games are still checked.
			return;
		}
		launcherLabel.Text = "Update launcher to " + launcherUpdate?.Version;
		launcherButton.Visibility = launcherUpdate == null ? Visibility.Collapsed : Visibility.Visible;
	}

	private async Task<string> UpdateLauncher()
	{
		LauncherRelease? release = launcherUpdate;
		if (release == null)
		{
			return "The launcher is up to date.";
		}
		if (scanning || Project.All.Any(x => x.Running || x.Updating))
		{
			return "Close your games and wait for update checks to finish, then update the launcher.";
		}
		if (!Confirm("Update the launcher to " + release.Version + "? It will restart when it is ready.\n\nYour games, saves and settings stay where they are."))
		{
			return "Launcher update cancelled.";
		}
		string home = Directory.GetCurrentDirectory();
		status.Text = "Downloading and testing launcher " + release.Version + "…";
		string staged = await Task.Run(() => SelfUpdate.Prepare(release, home));
		if (!preferencesLocked)
		{
			SaveSettings();
		}
		SelfUpdate.Install(staged, home);
		try
		{
			SelfUpdate.Launch(home, wait: true);
		}
		catch
		{
			SelfUpdate.Restore(home);
			throw;
		}
		closing = true;
		_ = Dispatcher.BeginInvoke(new Action(Close));
		return "Restarting…";
	}

	private async Task<bool> SyncCatalog()
	{
		bool flag = await Project.Sync();
		if (flag && !closing)
		{
			ApplyCatalog();
		}
		return flag;
	}

	private void ApplyCatalog()
	{
		Project[] catalog = Project.Catalog;
		foreach (Project project in catalog)
		{
			if (!art.ContainsKey(project.Id))
			{
				LoadArt(project);
			}
		}
		if (selected.Listing != null)
		{
			selected = Project.Discover.FirstOrDefault((Project x) => x.Id == selected.Id) ?? Project.First;
		}
	}

	private Button More(Project p)
	{
		StackPanel options = new StackPanel
		{
			Width = 220.0
		};
		Popup menu = new Popup
		{
			Placement = PlacementMode.Bottom,
			StaysOpen = false,
			AllowsTransparency = true,
			VerticalOffset = 4.0,
			PopupAnimation = PopupAnimation.Fade
		};
		Border border = Box(new ScrollViewer
		{
			Content = options,
			MaxHeight = Math.Max(275.0, Math.Min(535.0, ActualHeight - 120.0)),
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		}, "1C1F29", 11.0, "2C303D");
		border.Padding = new Thickness(6.0);
		menu.Child = border;
		Button button = ButtonFor(Symbol("\ue712", "F6F7FA", 19), () =>
		{
			menu.IsOpen = true;
		}, "EF272B37");
		menu.PlacementTarget = button;
		button.ToolTip = "Manage game, saves and artwork";
		if (p.Link != null)
		{
			Add("\ue70f", "Edit shortcut", () => Task.FromResult(ConfigureShortcut(p.Kind, p)));
			Add("\ue8b7", "Open folder", () => Explore(p));
			Add("\ueb9f", "Change artwork", () => ChooseArt(p));
			Add("\ue74d", "Remove shortcut", () => RemoveShortcut(p));
			return button;
		}
		if (p.Imported != null && !p.Official)
		{
			Add("\ue896", "Choose download", () => Import(p));
		}
		if (p.Versions.Length > 1)
		{
			Add("\ue7a7", "Roll back", () => Change(p, undo: true));
		}
		Add("\ue74e", "Back up saves", () => Task.Run((Func<string>)p.Backup));
		Add("\ue838", "Open saves", () =>
		{
			Directory.CreateDirectory(p.Vault);
			Project.Open(p.Vault);
			return Task.FromResult(p.Vault);
		});
		Add("\ue8b7", "Open folder", () => Explore(p));
		Add("\ue8de", "Move installation", () => MoveFiles(p));
		Add("\ueb9f", "Change artwork", () => ChooseArt(p));
		Add("\ue8a7", "Patch notes", () => ShowNotes(p));
		if (!p.Official)
		{
			Add("\ue8a7", "Open on GitHub", () =>
			{
				Project.Open(p.Repo);
				return Task.FromResult(p.Repo);
			});
		}
		Add("\ue738", "Remove from library", () => Detach(p, uninstall: false));
		Add("\ue74d", "Uninstall", () => Detach(p, uninstall: true));
		return button;
		void Add(string glyph, string text, Func<Task<string>> work)
		{
			Button action = ButtonFor(Caption(glyph, text, (text == "Uninstall") ? "FFABA7" : "F6F7FA", 13), () =>
			{
				menu.IsOpen = false;
				Do(work);
			});
			action.Margin = new Thickness(0.0);
			action.HorizontalContentAlignment = HorizontalAlignment.Left;
			action.MouseEnter += (object _, MouseEventArgs _) =>
			{
				action.Background = ColorOf("272B37");
			};
			action.MouseLeave += (object _, MouseEventArgs _) =>
			{
				action.Background = ColorOf("1C1F29");
			};
			options.Children.Add(action);
		}
	}

	private Border News(Project p)
	{
		if (p.Link != null)
		{
			return LocalNews(p);
		}
		DockPanel dockPanel = new DockPanel();
		Border border = Box(dockPanel, "EA141820", 16.0, "404956");
		border.Padding = new Thickness(19.0, 18.0, 19.0, 16.0);
		DockPanel dockPanel2 = new DockPanel();
		string text = p.Installed ?? LocalVersion(p);
		Border border2 = Box(Label(text, 11.0, "70E8C0", bold: true), "243B39", 6.0);
		border2.Padding = new Thickness(8.0, 4.0, 8.0, 4.0);
		border2.MaxWidth = 106.0;
		border2.ToolTip = "Installed " + text;
		DockItem(dockPanel2, border2, Dock.Right);
		dockPanel2.Children.Add(Label(p.Available ? "Update ready" : "What’s new", 20.0, "F6F7FA", bold: true));
		DockItem(dockPanel, dockPanel2);
		TextBlock textBlock = Label(p.DateLabel().Replace(" (estimated)", " ~").Replace("   •   ", "   ")
			.Replace("  ·  ", "  "), 12.0, "A1A7B7");
		textBlock.Margin = new Thickness(0.0, 7.0, 0.0, 14.0);
		textBlock.ToolTip = p.DateLabel();
		DockItem(dockPanel, textBlock);
		DockItem(dockPanel, new Border
		{
			Height = 1.0,
			Background = ColorOf("2C303D"),
			Margin = new Thickness(0.0, 0.0, 0.0, 13.0)
		});
		Button button = ButtonFor(Caption("\ue8a5", "View patch notes", "70E8C0", 13), () =>
		{
			Do(() => ShowNotes(p));
		}, "253632");
		button.Height = 37.0;
		button.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		DockItem(dockPanel, button, Dock.Bottom);
		string text2 = Project.AssetDate(p.Imported?.Token, p.Imported?.Asset);
		string text3;
		if (p.Available)
		{
			text3 = ((p.Pending != null) ? ("Coming in " + p.Latest) : ("Latest " + p.Latest + "   ·   Installed notes"));
		}
		else if (text2 != "")
		{
			text3 = text2;
		}
		else
		{
			text3 = ((p.Latest != null) ? "Up to date" : "Recent changes");
		}
		TextBlock textBlock2 = Label(text3, 12.0, p.Available ? "70E8C0" : "BFC4D2", bold: true);
		textBlock2.Margin = new Thickness(0.0, 0.0, 0.0, 7.0);
		DockItem(dockPanel, textBlock2);
		TextBlock textBlock3 = new TextBlock
		{
			Foreground = ColorOf("DFE2EA"),
			FontSize = 14.0,
			LineHeight = 21.0,
			TextWrapping = TextWrapping.Wrap,
			TextTrimming = TextTrimming.WordEllipsis,
			Text = "Loading history…"
		};
		dockPanel.Children.Add(textBlock3);
		FillNews(p, textBlock3);
		return border;
	}

	private static string Clean(string text)
	{
		return Regex.Replace(text, "\\*\\*([^*\\n]+)\\*\\*", "$1").Replace("\r", "").Trim();
	}

	private async void FillNews(Project p, TextBlock text)
	{
		try
		{
			string key = p.Folder;
			if (!cache.TryGetValue(key, out BuildNotes record))
			{
				record = await Task.Run(() => p.NotesFor(p.Versions[0]));
				await Dispatcher.InvokeAsync(() => cache[key] = record);
			}
			string copy = Clean((p.Available && p.Pending != null) ? p.Pending : record.Body);
			if (copy.StartsWith("Merge pull request") && !copy.Contains('\n'))
			{
				copy += "\n\nOpen patch notes to load more commits.";
			}
			copy = Regex.Replace(copy, "(?m)^[-*] ", "•  ").Replace("\n\n•", "\n•");
			if (Dispatcher.CheckAccess())
			{
				text.Text = copy;
				return;
			}
			await Dispatcher.InvokeAsync(() => text.Text = copy);
		}
		catch
		{
			if (!Dispatcher.HasShutdownStarted)
			{
				Dispatcher.BeginInvoke((Func<string>)(() => text.Text = "No local notes available. Open the repository for more details."));
			}
		}
	}

	private void CapturePreview()
	{
		FrameworkElement ui = (FrameworkElement)Content;
		Content = null;
		if (Project.All.Count < 8)
		{
			playing = false;
			group = "Discover";
			Render(1370, 870, "discover");
			playing = true;
			Render(1000, 680, "game");
			foreach (Project tile in Project.Discover.Where(p => p.Details?.Id is "titan-game" or "Thalassophobia" or "gem-crawler"))
			{
				selected = tile;
				Render(1280, 800, tile.Details!.Id);
			}
			return;
		}
		selected = Project.All[0];
		Render(1370, 870, "view");
		if (Environment.GetCommandLineArgs().Contains("--artwork"))
		{
			foreach (Project item in Project.All.Where((Project p) => fullArt.ContainsKey(p.Id)))
			{
				BitmapSource bitmapSource = BackdropFor(item);
				if (bitmapSource.PixelWidth < 1000 && fullArt[item.Id].StartsWith("Backdrops"))
				{
					throw new IOException("Missing full artwork for " + item.Id);
				}
				double[] array = new double[3] { 1.0, 1.5, 2.0 };
				foreach (double num2 in array)
				{
					if (PlayBackdrop.Bounds(new Size(3840.0 / num2, 2160.0 / num2), bitmapSource.PixelWidth, bitmapSource.PixelHeight, num2).Width * num2 > (double)bitmapSource.PixelWidth * 1.161)
					{
						throw new Exception("Backdrop exceeded scaling limit.");
					}
				}
				File.AppendAllText("Logs/check.txt", item.Id + "   " + bitmapSource.PixelWidth + " × " + bitmapSource.PixelHeight + "   OK\n");
			}
			Render(3840, 2160, "wide");
			selected = Project.All[3];
			Render(1920, 1080, "small-cover");
		}
		selected = Project.All.FirstOrDefault((Project p) => p.Imported != null) ?? Project.All[7];
		playing = true;
		Render(1000, 665, "compact");
		ShowNotes(selected, previewOnly: true).GetAwaiter().GetResult();
		compact = false;
		selected = Project.All[0];
		playing = false;
		Render(1370, 870, "library");
		playing = true;
		void Render(int width, int height, string file)
		{
			Project p = selected;
			if (p.Listing == null)
			{
				cache[p.Folder] = Task.Run(() => p.NotesFor(p.Versions[0])).GetAwaiter().GetResult();
			}
			double num3 = ((file == "wide" || file == "small-cover") ? VisualTreeHelper.GetDpi(ui).DpiScaleX : 1.0);
			Size size = new Size((double)width / num3, (double)height / num3);
			Refresh();
			ui.Measure(size);
			ui.Arrange(new Rect(size));
			ui.UpdateLayout();
			ResizeCards();
			ui.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(width, height, 96.0 * num3, 96.0 * num3, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(ui);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create("Logs/" + file + ".png");
			pngBitmapEncoder.Save(stream);
		}
	}

	private static StackPanel Row(params UIElement[] children)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		foreach (UIElement element in children)
		{
			stackPanel.Children.Add(element);
		}
		return stackPanel;
	}

	private static TextBlock Symbol(string glyph, string color = "F6F7FA", int size = 16)
	{
		TextBlock textBlock = Label(glyph, size, color);
		textBlock.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
		textBlock.TextTrimming = TextTrimming.None;
		return textBlock;
	}

	private static StackPanel Caption(string glyph, string title, string color = "F6F7FA", int size = 14)
	{
		TextBlock textBlock = Symbol(glyph, color);
		textBlock.Margin = new Thickness(0.0, 0.0, 9.0, 0.0);
		return Row(textBlock, Label(title, size, color, bold: true));
	}

	private static Border Box(UIElement child, string color, double radius = 12.0, string stroke = "00000000")
	{
		return new Border
		{
			Child = child,
			CornerRadius = new CornerRadius(radius),
			Background = ColorOf(color),
			BorderBrush = ColorOf(stroke),
			BorderThickness = new Thickness((!(stroke == "00000000")) ? 1 : 0)
		};
	}

	private static Border Photo(BitmapSource source, double radius)
	{
		return new Border
		{
			Background = new ImageBrush(source)
			{
				Stretch = Stretch.UniformToFill
			},
			CornerRadius = new CornerRadius(radius)
		};
	}

	private Button Card(Project p)
	{
		Border child = Photo(art[p.Id], compact ? 8 : 11);
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = (compact ? new Thickness(14.0, 0.0, 0.0, 0.0) : new Thickness(3.0, 9.0, 3.0, 2.0))
		};
		stackPanel.Children.Add(Label(p.Title, 16.0, "F6F7FA", bold: true));
		string text;
		if (p.Listing != null && Locations.Get(p.Id).Hidden != null)
		{
			text = "Restore from disk";
		}
		else if (p.Listing != null)
		{
			text = ((p.Listing.Problem == null) ? ("↓  Install   ·   " + p.Listing.Status) : "Coming soon");
		}
		else if (p.Updating)
		{
			text = "Updating…";
		}
		else if (p.Available)
		{
			text = "↑  Update available";
		}
		else if (p.NewPost)
		{
			text = "●  New post";
		}
		else if (p.Issue != null)
		{
			text = "Check failed";
		}
		else
		{
			text = ((p.Link != null) ? p.Kind : (p.Kind + "   ·   " + p.Creator));
		}
		TextBlock textBlock = Label(text, 12.0, p.Available ? "70E8C0" : "A1A7B7");
		textBlock.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		DockPanel dockPanel = new DockPanel();
		Border border = Box(child, "00000000", compact ? 10 : 14, (!compact && p == selected) ? "70E8C0" : "00000000");
		border.Padding = new Thickness(2.0);
		border.BorderThickness = new Thickness(2.0);
		if (compact)
		{
			border.Width = 96.0;
			border.Height = 62.0;
			DockItem(dockPanel, border, Dock.Left);
			TextBlock textBlock2 = Label(p.Listing?.Status ?? p.DateLabel(), 12.0, "A1A7B7");
			textBlock2.Margin = new Thickness(10.0, 0.0, 15.0, 0.0);
			DockItem(dockPanel, textBlock2, Dock.Right);
		}
		else
		{
			Grid grid = new Grid();
			grid.Children.Add(border);
			if (p.Available || p.NewPost || p.Updating)
			{
				grid.Children.Add(Marker(p));
			}
			if (favorites.Contains(p.Id))
			{
				Border border2 = Box(Symbol("\ue735", "FFE19F", 13), "C013151D", 14.0);
				border2.Width = 27.0;
				border2.Height = 27.0;
				border2.Padding = new Thickness(7.0);
				border2.HorizontalAlignment = HorizontalAlignment.Right;
				border2.VerticalAlignment = VerticalAlignment.Top;
				border2.Margin = new Thickness(12.0);
				grid.Children.Add(border2);
			}
			DockItem(dockPanel, grid);
		}
		dockPanel.Children.Add(stackPanel);
		Action click = () =>
		{
			Select(p);
		};
		string color;
		if (compact)
		{
			color = ((p == selected) ? "233731" : "1C1F29");
		}
		else
		{
			color = "00000000";
		}
		Button button = ButtonFor(dockPanel, click, color);
		button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
		button.Padding = (compact ? new Thickness(5.0) : new Thickness(0.0));
		button.Margin = new Thickness(7.0, 0.0, 7.0, compact ? 7 : 17);
		button.Tag = border;
		button.ToolTip = p.Title + "   •   " + (p.Listing?.Status ?? p.DateLabel());
		return button;
	}

	private void ResizeCards()
	{
		double viewportWidth = scroll.ViewportWidth;
		int num = compact ? 1 : group == "Discover"
			? Math.Clamp((int)(viewportWidth / 305.0), 2, 5)
			: Math.Clamp((int)(viewportWidth / 220.0), 3, 6);
		foreach (Button item in tiles.Children.OfType<Button>())
		{
			item.Width = Math.Max(100.0, Math.Floor(viewportWidth / (double)num) - 14.0);
			if (!compact)
			{
				((Border)item.Tag).Height = Math.Clamp(item.Width * 0.57, 110.0, (group == "Discover") ? 285 : 205);
			}
		}
	}

	private async Task<string> AddGame()
	{
		int num = Pick("Add game", "Connect a public repository or launch something already on this PC.", modes, "Continue");
		if (num < 0)
		{
			return "Canceled.";
		}
		if (num == 0)
		{
			return await Import(null);
		}
		return ConfigureShortcut((new string[5] { "", "Windows", "Command", "Steam", "Battle.net" })[num], null);
	}

	private static string? ExePicker(Window owner)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = "Programs and shortcuts|*.exe;*.lnk;*.cmd;*.bat",
			DereferenceLinks = false
		};
		if (openFileDialog.ShowDialog(owner) != true)
		{
			return null;
		}
		return openFileDialog.FileName;
	}

	private string ConfigureShortcut(string type, Project? old)
	{
		Shortcut existing = old?.Link;
		StackPanel body = new StackPanel
		{
			Margin = new Thickness(26.0)
		};
		Window dialog = new Window
		{
			Title = type + " shortcut",
			Owner = this,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Width = 600.0,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			Content = body,
			Background = ColorOf("101218")
		};
		body.Children.Add(Label((type == "Command") ? "Launch from a folder" : (type + " game"), 24.0, "F6F7FA", bold: true));
		TextBlock textBlock = Label(type switch
		{
			"Command" => "Enter a trusted Command Prompt command. It runs only when you press Play. Leave its console open while playing.", 
			"Steam" => "Paste a Steam store link or App ID to launch through Steam. Optionally choose the game EXE for its icon. An EXE alone launches directly.", 
			"Battle.net" => "Choose the game EXE or a Battle.net shortcut. Sign-in, repairs and patches stay with the official client.", 
			_ => "Select a local program, Windows shortcut or script. Your files stay where they are.", 
		}, 14.0, "A1A7B7");
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 9.0, 0.0, 10.0);
		body.Children.Add(textBlock);
		TextBox name = Field("Display name", existing?.Title ?? "");
		TextBox steam = ((type == "Steam") ? Field("Steam App ID or store URL", existing?.SteamId ?? "") : null);
		TextBox file = Field((type == "Command") ? "Working directory" : "Program or shortcut", (!(type == "Command")) ? (existing?.Target ?? "") : (existing?.Directory ?? ""), browse: true);
		file.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (name.Text == "" && System.IO.Path.IsPathFullyQualified(file.Text))
			{
				name.Text = System.IO.Path.GetFileNameWithoutExtension(file.Text);
			}
		};
		TextBox command = ((type == "Command") ? Field("Command, e.g. npm run dev", existing?.Command ?? "") : null);
		TextBox address = ((type == "Command") ? Field("Optional localhost URL to open when ready", existing?.Address ?? "") : null);
		CheckBox wow = new CheckBox
		{
			Content = "Show official World of Warcraft update news",
			Margin = new Thickness(0.0, 15.0, 0.0, 0.0),
			IsChecked = (existing?.Warcraft ?? false)
		};
		if (type == "Battle.net")
		{
			body.Children.Add(wow);
		}
		file.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (type == "Battle.net" && Regex.IsMatch(file.Text, "(world of warcraft|\\\\wow(B|T|Classic)?\\.exe$)", RegexOptions.IgnoreCase))
			{
				wow.IsChecked = true;
			}
			if (steam == null || steam.Text != "")
			{
				return;
			}
			try
			{
				(string, string)? tuple = Shortcut.SteamDetails(file.Text);
				if (tuple.HasValue)
				{
					(string, string) valueOrDefault = tuple.GetValueOrDefault();
					steam.Text = valueOrDefault.Item1;
					if (name.Text == System.IO.Path.GetFileNameWithoutExtension(file.Text) && valueOrDefault.Item2 != "")
					{
						name.Text = valueOrDefault.Item2;
					}
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		};
		TextBlock error = Label("", 13.0, "FFB3AB");
		error.TextWrapping = TextWrapping.Wrap;
		error.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		body.Children.Add(error);
		Shortcut saved = null;
		Button button = ButtonFor("Save shortcut", () =>
		{
			string text = steam?.Text.Trim() ?? "";
			Match match = Regex.Match(text, "store\\.steampowered\\.com/app/(\\d+)", RegexOptions.IgnoreCase);
			if (match != null && match.Success)
			{
				text = match.Groups[1].Value;
			}
			string text2 = file.Text.Trim().Trim('"');
			Shortcut shortcut = new Shortcut(existing?.Id ?? ("local-" + Guid.NewGuid().ToString("N")), name.Text.Trim(), type, (type == "Command") ? "" : text2, (type == "Command") ? text2 : "", command?.Text.Trim() ?? "", text, address?.Text.Trim() ?? "", wow.IsChecked == true);
			try
			{
				shortcut.Validate();
				saved = shortcut;
				dialog.DialogResult = true;
			}
			catch (Exception ex)
			{
				error.Text = ex.Message;
			}
		}, "70E8C0", "101218", modal: true);
		Button button2 = ButtonFor("Cancel", dialog.Close, "272B37", "F6F7FA", modal: true);
		button2.IsCancel = true;
		StackPanel stackPanel = Row(button2, button);
		stackPanel.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		stackPanel.HorizontalAlignment = HorizontalAlignment.Right;
		body.Children.Add(stackPanel);
		if (dialog.ShowDialog() != true || saved == null)
		{
			return "Canceled.";
		}
		settings.Links.RemoveAll((Shortcut x) => x.Id == saved.Id);
		settings.Links.Add(saved);
		SaveSettings();
		Project project = saved.AsGame();
		if (old == null)
		{
			Project.All.Add(project);
		}
		else
		{
			Project.All[Project.All.IndexOf(old)] = project;
		}
		LoadArt(project);
		group = "All";
		query.Clear();
		Select(project);
		if (saved.HasFeed)
		{
			RefreshFeed(project);
		}
		return "Shortcut saved. Your game files are unchanged.";
		TextBox Field(string label, string value, bool browse = false)
		{
			TextBlock textBlock2 = Label(label, 13.0, "F6F7FA", bold: true);
			textBlock2.Margin = new Thickness(0.0, 10.0, 0.0, 5.0);
			body.Children.Add(textBlock2);
			DockPanel dockPanel = new DockPanel();
			body.Children.Add(dockPanel);
			TextBox box = new TextBox
			{
				Text = value,
				Padding = new Thickness(8.0),
				FontSize = 14.0,
				Background = ColorOf("1C1F29"),
				Foreground = ColorOf("F6F7FA")
			};
			if (browse)
			{
				Button button3 = ButtonFor("Browse", () =>
				{
					if (type == "Command")
					{
						OpenFolderDialog openFolderDialog = new OpenFolderDialog();
						if (openFolderDialog.ShowDialog(dialog) == true)
						{
							box.Text = openFolderDialog.FolderName;
						}
					}
					else
					{
						string text = ExePicker(dialog);
						if (text != null)
						{
							box.Text = text;
						}
					}
				}, "272B37", "F6F7FA", modal: true);
				button3.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
				DockItem(dockPanel, button3, Dock.Right);
			}
			dockPanel.Children.Add(box);
			return box;
		}
	}

	private Task<string> RemoveShortcut(Project game)
	{
		settings.Links.RemoveAll((Shortcut x) => x.Id == game.Id);
		SaveSettings();
		Project.All.Remove(game);
		art.Remove(game.Id);
		selected = Project.First;
		group = "All";
		return Task.FromResult("Shortcut removed. Local files untouched.");
	}

	private static string LocalVersion(Project p)
	{
		try
		{
			string text = p.Folder + "/.git/";
			string text2 = File.ReadAllText(text + "HEAD").Trim();
			if (text2.StartsWith("ref: refs/"))
			{
				text2 = File.ReadAllText(text + text2.Substring(5)).Trim();
			}
			return text2.Substring(0, 10);
		}
		catch
		{
			return p.Versions[0];
		}
	}

	private static BitmapSource ReadArt(string file, int maxWidth = 8192)
	{
		if (new FileInfo(file).Length > 64000000)
		{
			throw new IOException("Choose an image under 64 MB.");
		}
		using FileStream fileStream = File.OpenRead(file);
		BitmapFrame bitmapFrame = BitmapDecoder.Create(fileStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
		double num = Math.Min(maxWidth, Math.Min(8192.0 * (double)bitmapFrame.PixelWidth / (double)bitmapFrame.PixelHeight, Math.Sqrt(36000000.0 * (double)bitmapFrame.PixelWidth / (double)bitmapFrame.PixelHeight)));
		int pixelWidth = bitmapFrame.PixelWidth;
		fileStream.Position = 0L;
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.StreamSource = fileStream;
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		if ((double)pixelWidth > num)
		{
			bitmapImage.DecodePixelWidth = Math.Max(1, (int)num);
		}
		bitmapImage.EndInit();
		bitmapImage.Freeze();
		return bitmapImage;
	}

	private void LoadArt(Project p)
	{
		FindIcon(p);
		backdropTimes.Remove(p.Id);
		fullArt.Remove(p.Id);
		if (largeKey == p.Id)
		{
			largeKey = null;
		}
		string[] array = new string[2]
		{
			p.Vault + "/cover.img",
			null
		};
		object obj;
		if (!p.Official && p.Details == null)
		{
			string text = p.Imported?.Cover;
			if (text != null)
			{
				obj = System.IO.Path.Combine(p.Folder, text);
				goto IL_00ae;
			}
		}
		obj = null;
		goto IL_00ae;
		IL_00ae:
		array[1] = (string)obj;
		string[] array2 = array;
		foreach (string text2 in array2)
		{
			if (text2 != null && File.Exists(text2))
			{
				try
				{
					art[p.Id] = ReadArt(text2, 640);
					fullArt[p.Id] = text2;
					return;
				}
				catch
				{
				}
			}
		}
		string text3 = System.IO.Path.Combine("Backdrops", (p.Details?.Id ?? p.Id) + ".png");
		if (File.Exists(text3))
		{
			try
			{
				DateTime modified = File.GetLastWriteTimeUtc(text3);
				art[p.Id] = ReadArt(text3, 640);
				fullArt[p.Id] = text3;
				backdropTimes[p.Id] = modified;
				return;
			}
			catch
			{
			}
		}
		if (p.Managed && p.Imported == null && art.ContainsKey(p.Id))
		{
			return;
		}
		string fileNameWithoutExtension = System.IO.Path.GetFileNameWithoutExtension(p.Entry);
		if (p.Imported != null && p.Kind == "Windows" && !fileNameWithoutExtension.Equals("Game", StringComparison.OrdinalIgnoreCase))
		{
			foreach (Project item in Project.All.Where((Project g) => g.Imported != null && g.Creator == p.Creator))
			{
				array2 = new string[3] { ".jpg", ".png", ".jpeg" };
				foreach (string text4 in array2)
				{
					string text5 = System.IO.Path.Combine(item.Folder, "Covers", fileNameWithoutExtension + text4);
					if (File.Exists(text5))
					{
						try
						{
							art[p.Id] = ReadArt(text5, 640);
							fullArt[p.Id] = text5;
							return;
						}
						catch
						{
						}
					}
				}
			}
		}
		DrawingVisual drawingVisual = new DrawingVisual();
		using (DrawingContext drawingContext = drawingVisual.RenderOpen())
		{
			int num = StringComparer.Ordinal.GetHashCode(p.Id) & 0xFF;
			LinearGradientBrush brush = new LinearGradientBrush(Color.FromRgb(21, 38, 70), Color.FromRgb((byte)(50 + num / 2), (byte)(190 - num / 3), 190), 40.0);
			drawingContext.DrawRectangle(brush, null, new Rect(0.0, 0.0, 720.0, 400.0));
			for (int num2 = 1; num2 <= 12; num2++)
			{
				drawingContext.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue)), 4.0), new Point(550.0, 210.0), 42 * num2, 22 * num2);
			}
			FormattedText formattedText = new FormattedText(p.Title.Substring(0, Math.Min(p.Title.Length, 2)).ToUpperInvariant(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Black"), 132.0, Brushes.White, 1.0);
			if (appIcons.TryGetValue(p.Id, out BitmapSource value))
			{
				drawingContext.DrawImage(value, new Rect(426.0, 68.0, 122.0, 122.0));
			}
			else
			{
				drawingContext.DrawText(formattedText, new Point(500.0 - formattedText.Width / 2.0, 42.0));
			}
		}
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(720, 400, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(drawingVisual);
		art[p.Id] = renderTargetBitmap;
	}

	private Task<string> ChooseArt(Project p)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "Choose library artwork",
			Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp"
		};
		if (openFileDialog.ShowDialog(this) != true)
		{
			return Task.FromResult("Canceled.");
		}
		BitmapSource value = ReadArt(openFileDialog.FileName, 640);
		Directory.CreateDirectory(p.Vault);
		File.Copy(openFileDialog.FileName, p.Vault + "/cover.img", overwrite: true);
		art[p.Id] = value;
		appIcons.Remove(p.Id);
		fullArt[p.Id] = p.Vault + "/cover.img";
		backdropTimes.Remove(p.Id);
		largeKey = null;
		return Task.FromResult("Artwork saved.");
	}

	private int Dialog(string title, string hint, Control field, string action)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0)
		};
		Window dialog = new Window
		{
			Owner = this,
			Title = title,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Background = ColorOf("101218"),
			Width = 590.0,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			Content = stackPanel
		};
		stackPanel.Children.Add(Label(title, 24.0, "F6F7FA", bold: true));
		TextBlock textBlock = Label(hint, 14.0, "A1A7B7");
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 8.0, 0.0, 18.0);
		stackPanel.Children.Add(textBlock);
		field.FontSize = 15.0;
		field.Padding = new Thickness(9.0);
		stackPanel.Children.Add(field);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0.0, 20.0, 0.0, 0.0)
		};
		Button button = ButtonFor("Cancel", () =>
		{
			dialog.DialogResult = false;
		}, "272B37", "F6F7FA", modal: true);
		button.IsCancel = true;
		Button button2 = ButtonFor(action, () =>
		{
			dialog.DialogResult = true;
		}, "70E8C0", "101218", modal: true);
		button2.IsDefault = true;
		stackPanel2.Children.Add(button);
		stackPanel2.Children.Add(button2);
		stackPanel.Children.Add(stackPanel2);
		dialog.Loaded += (object _, RoutedEventArgs _) =>
		{
			field.Focus();
		};
		if (dialog.ShowDialog() != true)
		{
			return -1;
		}
		if (!(field is ListBox listBox))
		{
			return 0;
		}
		return listBox.SelectedIndex;
	}

	private int Pick(string title, string hint, string[] labels, string action)
	{
		ListBox field = new ListBox
		{
			ItemsSource = labels,
			SelectedIndex = 0,
			MaxHeight = 260.0
		};
		return Dialog(title, hint, field, action);
	}

	private void Replace(Project? old, Project game)
	{
		if (old == null)
		{
			Project.All.Add(game);
		}
		else
		{
			Project.All[Project.All.IndexOf(old)] = game;
		}
		foreach (Project item in Project.All.Where((Project p) => p.Creator == game.Creator))
		{
			LoadArt(item);
		}
		selected = game;
		playing = true;
		if (old == null)
		{
			group = "Community";
			query.Clear();
			scroll.ScrollToTop();
		}
	}

	private async Task<string> Import(Project? old)
	{
		if (old?.Running ?? false)
		{
			return "Close the game and stop its server before updating.";
		}
		string repo;
		if (old == null)
		{
			TextBox textBox = new TextBox();
			if (Dialog("Add a community game", "Paste a public GitHub repository URL or owner/game. Choose a repository you trust. Windows releases are usually the easiest way to play.", textBox, "Find downloads") < 0)
			{
				return "Canceled. Your library is unchanged.";
			}
			repo = Project.ParseRepo(textBox.Text);
			Project project = Project.All.FirstOrDefault((Project p) => p.Repo.Equals("https://github.com/" + repo, StringComparison.OrdinalIgnoreCase));
			if (project != null)
			{
				selected = project;
				playing = true;
				group = "All";
				query.Clear();
				return "Already installed. Select Update to check this game.";
			}
		}
		else
		{
			repo = old.Imported.Repository;
		}
		status.Text = "Checking " + repo + "…";
		List<Download> list = ((!(old == null)) ? (await old.Candidates()) : (await Project.Options(repo)));
		List<Download> list2 = list;
		if (old != null)
		{
			old.SetLatest(list2[0]);
			if (!old.Available)
			{
				return "Already up to date • " + old.Installed;
			}
		}
		int num = Pick((old == null) ? "Choose a download" : ("Update " + old.Title), repo + ((old == null) ? "" : ("   •   Installed " + old.Installed)) + "\nChoose a portable Windows ZIP or a standalone game EXE. Avoid installers. Default branch downloads source code.", list2.Select((Download x) => x.Label).ToArray(), "Download");
		if (num < 0)
		{
			return "Canceled. Your library is unchanged.";
		}
		Download item = list2[num];
		if (item.Token == old?.Imported?.Token)
		{
			return "Already installed.";
		}
		status.Text = "Downloading " + item.Label + "…";
		string dir = await Task.Run(() => Project.Fetch(item));
		List<Choice> list3 = await Task.Run(() => Project.Detect(dir));
		string text = ((item.Notes.Length > 220) ? (item.Notes.Substring(0, 220) + "…") : item.Notes);
		int num2 = Pick("Choose game entry", repo + "   •   " + item.Version + "\n" + text + "\n\nOnly install games you trust. Executables and game code run with your Windows account's permissions.", list3.Select((Choice x) => x.ToString()).ToArray(), "Install");
		if (num2 < 0)
		{
			return "Canceled. Your library is unchanged.";
		}
		Choice choice = list3[num2];
		if (choice.Kind == "ZIP")
		{
			status.Text = "Extracting game archive…";
			dir = await Task.Run(() => Project.UnpackGame(dir, choice));
			list3 = await Task.Run(() => Project.Detect(dir, allowArchives: false));
			num2 = Pick("Choose game entry", repo + "   •   " + choice.File + "\nChoose the game inside this archive.", list3.Select((Choice x) => x.ToString()).ToArray(), "Install");
			if (num2 < 0)
			{
				return "Canceled. Your library is unchanged.";
			}
			choice = list3[num2];
		}
		if (choice.Build && !Confirm($"Build {repo} using {choice.Kind}? This can install dependencies and execute third-party code on your computer. Only continue if you trust this version."))
		{
			return "Canceled. Your library is unchanged.";
		}
		status.Text = "Preparing " + repo + " • " + choice.Kind + "…";
		Project project2 = await Task.Run(() => Project.Install(item, dir, choice, old));
		Replace(old, project2);
		return project2.Title + "   •   Installed " + item.Version;
	}

	private async Task<string> Change(Project p, bool undo)
	{
		if (p.Running || p.Updating)
		{
			return "Close the game and stop the server first.";
		}
		if (p.Imported != null && !undo)
		{
			return await Import(p);
		}
		if (!Confirm(undo ? "Switch back to the previous copy and its native saves? Browser storage and external saves stay shared." : "Check GitHub and build the latest default branch? This can run build scripts. Close project files first. The old copy will be kept."))
		{
			return "Canceled.";
		}
		if (p.Imported != null)
		{
			if (settings.Trusted.Remove(p.Id))
			{
				SaveSettings();
			}
			Project project = await Task.Run((Func<Task<Project>?>)p.Revert);
			project.Latest = p.Latest ?? p.Installed;
			Replace(p, project);
			return "Switched to " + project.Installed;
		}
		if (undo && settings.Trusted.Remove(p.Id))
		{
			SaveSettings();
		}
		string result = await Task.Run(() => p.Update(undo));
		p.Installed = LocalVersion(p);
		if (!undo)
		{
			p.Latest = p.Installed;
		}
		return result;
	}

	private async Task<string> ShowNotes(Project game, bool previewOnly = false)
	{
		string version = game.Versions[0];
		BuildNotes buildNotes = ((!previewOnly) ? (await Task.Run(() => game.NotesFor(version))) : cache[game.Folder]);
		BuildNotes installed = buildNotes;
		DockPanel dockPanel = new DockPanel
		{
			Background = ColorOf("101218")
		};
		Border border = Box(dockPanel, "101218", 0.0);
		border.Padding = new Thickness(24.0);
		Window window = new Window
		{
			Title = "Patch notes",
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Width = 680.0,
			Height = Math.Min(660.0, SystemParameters.WorkArea.Height - 40.0),
			MinWidth = 470.0,
			MinHeight = 360.0,
			Background = ColorOf("101218"),
			Content = border
		};
		DockPanel dockPanel2 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 20.0)
		};
		Border border2 = Photo(art[game.Id], 12.0);
		border2.Width = 111.0;
		border2.Height = 78.0;
		border2.Margin = new Thickness(0.0, 0.0, 17.0, 0.0);
		DockItem(dockPanel2, border2, Dock.Left);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Label("PATCH NOTES", 11.0, "70E8C0", bold: true));
		stackPanel.Children.Add(Label(game.Title, 25.0, "F6F7FA", bold: true));
		TextBlock textBlock = Label(game.Creator + "   /   " + (game.Installed ?? LocalVersion(game)) + "    •    " + installed.Label, 13.0, "A1A7B7");
		textBlock.Margin = new Thickness(0.0, 5.0, 0.0, 0.0);
		textBlock.ToolTip = textBlock.Text;
		stackPanel.Children.Add(textBlock);
		dockPanel2.Children.Add(stackPanel);
		DockItem(dockPanel, dockPanel2);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 16.0, 0.0, 0.0)
		};
		DockItem(dockPanel, wrapPanel, Dock.Bottom);
		WrapPanel tabs = new WrapPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		DockItem(dockPanel, tabs);
		DockPanel dockPanel3 = new DockPanel();
		TextBlock noteTitle = Label("", 17.0, "F6F7FA", bold: true);
		noteTitle.Margin = new Thickness(0.0, 0.0, 0.0, 12.0);
		DockItem(dockPanel3, noteTitle);
		RichTextBox notes = new RichTextBox
		{
			IsReadOnly = true,
			Background = Brushes.Transparent,
			Foreground = ColorOf("DDE1EA"),
			FontSize = 15.0,
			BorderThickness = new Thickness(0.0),
			Padding = new Thickness(0.0),
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto
		};
		notes.Document.PagePadding = new Thickness(0.0, 0.0, 12.0, 0.0);
		dockPanel3.Children.Add(notes);
		Border border3 = Box(dockPanel3, "1C1F29", 15.0, "2C303D");
		border3.Padding = new Thickness(19.0);
		dockPanel.Children.Add(border3);
		Current();
		if (game.Available && game.Pending != null)
		{
			Display("Available   •   " + game.Latest, game.Pending);
		}
		Button button = Option(tabs, "Installed", Current);
		button.Background = ColorOf("214039");
		button.Foreground = ColorOf("70E8C0");
		if (game.Available && game.Pending != null)
		{
			button.Background = ColorOf("272B37");
			button.Foreground = ColorOf("F6F7FA");
			Button button2 = Option(tabs, "Available  " + game.Latest, () =>
			{
				Display(WithDate("Available  •  " + game.Latest, game.Preview?.Token, game.Preview?.Asset), game.Pending);
			});
			button2.Background = ColorOf("214039");
			button2.Foreground = ColorOf("70E8C0");
		}
		if (game.Versions.Length > 1)
		{
			string other = game.Versions[1];
			Option(tabs, "Other version", async () =>
			{
				try
				{
					BuildNotes buildNotes2 = await Task.Run(() => game.NotesFor(other));
					Display(buildNotes2.Label, buildNotes2.Source + "\n\n" + buildNotes2.Body);
				}
				catch (Exception ex)
				{
					Display("History unavailable", ex.Message);
				}
			});
		}
		if (game.Imported == null)
		{
			Button more = null;
			more = Option(wrapPanel, "Load recent commits", async () =>
			{
				more.IsEnabled = false;
				try
				{
					Display("Checking GitHub…", "Reading history for the installed commit.");
					BuildNotes buildNotes2 = await Task.Run(() => game.NotesFor(version, deepen: true));
					installed = buildNotes2;
					cache[game.Folder] = installed;
					Current();
				}
				catch (Exception ex)
				{
					Display("Could not load more commits", ex.Message + "\n\n" + installed.Body);
				}
				finally
				{
					more.IsEnabled = true;
				}
			});
		}
		Option(wrapPanel, "View on GitHub", () =>
		{
			try
			{
				Project.Open(game.Repo + "/" + game.Channel);
			}
			catch (Exception ex)
			{
				MessageBox.Show(window, ex.Message);
			}
		});
		Option(wrapPanel, "Close", window.Close).IsCancel = true;
		if (previewOnly)
		{
			window.Content = null;
			border.Measure(new Size(680.0, 620.0));
			border.Arrange(new Rect(0.0, 0.0, 680.0, 620.0));
			border.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(680, 620, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(border);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
			using FileStream stream = File.Create("Logs/notes.png");
			pngBitmapEncoder.Save(stream);
		}
		else
		{
			window.Owner = this;
			window.ShowDialog();
		}
		return game.Title + "   •   " + installed.Label;
		void Current()
		{
			Display(WithDate(installed.Source, game.Imported?.Token, game.Imported?.Asset), installed.Body);
		}
		void Display(string title, string content)
		{
			noteTitle.Text = title;
			noteTitle.ToolTip = title;
			notes.Document.Blocks.Clear();
			string[] array = content.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			foreach (string text in array)
			{
				bool flag = text.StartsWith("#") || (text.StartsWith("**") && text.EndsWith("**"));
				string text2 = Clean(text.TrimStart(new char[2] { '#', ' ' }));
				bool flag2 = Regex.IsMatch(text2, "^[-*•] ");
				Paragraph paragraph = new Paragraph
				{
					Margin = new Thickness(flag2 ? 16 : 0, flag ? 9 : 0, 0.0, 8.0),
					TextIndent = (flag2 ? (-16) : 0),
					LineHeight = 22.0,
					FontSize = (flag ? 16.0 : 14.5),
					FontWeight = (flag ? FontWeights.SemiBold : FontWeights.Normal),
					Foreground = ColorOf(flag ? "F6F7FA" : "DFE2EA")
				};
				if (flag2)
				{
					paragraph.Inlines.Add(new Run("•  ")
					{
						Foreground = ColorOf("70E8C0")
					});
				}
				paragraph.Inlines.Add(new Run(flag2 ? text2.Substring(2) : text2));
				notes.Document.Blocks.Add(paragraph);
			}
			notes.ScrollToHome();
		}
		Button Option(Panel parent, string title, Action click)
		{
			Button button3 = ButtonFor(title, click, (title == "Close") ? "70E8C0" : "272B37", (title == "Close") ? "101218" : "F6F7FA", modal: true);
			button3.Margin = new Thickness(0.0, 0.0, 8.0, 4.0);
			button3.FontSize = 13.0;
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				if (parent == tabs)
				{
					foreach (Button child in tabs.Children)
					{
						child.Background = ColorOf((child == button3) ? "214039" : "272B37");
						child.Foreground = ColorOf((child == button3) ? "70E8C0" : "F6F7FA");
					}
				}
			};
			parent.Children.Add(button3);
			return button3;
		}
		static string WithDate(string title, string? token, string? asset)
		{
			string text = Project.AssetDate(token, asset);
			if (!(text == ""))
			{
				return title + "   ·   " + text;
			}
			return title;
		}
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern uint ExtractIconExW(string path, int index, nint[] large, nint[] small, uint count);

	[DllImport("user32.dll")]
	private static extern bool DestroyIcon(nint icon);

	private void FindIcon(Project p)
	{
		appIcons.Remove(p.Id);
		string text = p.Link?.Target ?? System.IO.Path.Combine(p.Folder, p.Entry);
		nint[] array = new nint[1];
		nint[] array2 = new nint[1];
		try
		{
			if (!File.Exists(p.Vault + "/cover.img") && text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(text))
			{
				ExtractIconExW(text, 0, array, array2, 1u);
				nint num = ((array[0] != IntPtr.Zero) ? array[0] : array2[0]);
				if (num != IntPtr.Zero)
				{
					BitmapSource bitmapSource = Imaging.CreateBitmapSourceFromHIcon(num, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
					bitmapSource.Freeze();
					appIcons[p.Id] = bitmapSource;
				}
			}
		}
		catch
		{
		}
		finally
		{
			foreach (nint item in array.Concat(array2).Distinct())
			{
				if (item != IntPtr.Zero)
				{
					DestroyIcon(item);
				}
			}
		}
	}

	private void BuildLayout()
	{
		DockPanel dockPanel = (DockPanel)(Content = new DockPanel
		{
			Background = ColorOf("101218")
		});
		DockPanel dockPanel3 = new DockPanel
		{
			Height = 74.0,
			Background = ColorOf("12151D")
		};
		DockItem(dockPanel, dockPanel3);
		System.Windows.Shapes.Path path = new System.Windows.Shapes.Path
		{
			Data = Geometry.Parse("M 9,0 H 37 L 30,9 H 10 L 7,13 H 29 L 23,21 H 1 L 0,14 Z M 6,25 H 27 L 30,21 H 36 L 35,27 L 28,34 H 0 Z"),
			Fill = new LinearGradientBrush(ColorOf("ACFFE1").Color, ColorOf("3FCB9F").Color, 70.0),
			Width = 35.0,
			Height = 34.0,
			Stretch = Stretch.Fill,
			Margin = new Thickness(0.0, 0.0, 11.0, 0.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(Label("Slowbro", 21.0, "F6F7FA", bold: true));
		stackPanel.Children.Add(Label("S T U D I O S", 10.0, "70E8C0", bold: true));
		StackPanel stackPanel2 = Row(path, stackPanel);
		stackPanel2.Margin = new Thickness(20.0, 0.0, 18.0, 0.0);
		DockItem(dockPanel3, stackPanel2, Dock.Left);
		Button button = ButtonFor(Symbol("\ue713", "F6F7FA", 20), Settings, "00000000");
		button.ToolTip = "Update settings";
		button.Margin = new Thickness(4.0, 16.0, 15.0, 16.0);
		DockItem(dockPanel3, button, Dock.Right);
		Button button2 = ButtonFor(Caption("\ue710", "Add game", "101218"), () =>
		{
			Do(AddGame);
		}, "70E8C0", "101218");
		button2.Margin = new Thickness(10.0, 17.0, 0.0, 17.0);
		DockItem(dockPanel3, button2, Dock.Right);
		Button button3 = ButtonFor(Caption("\ue72c", "Check for updates"), () =>
		{
			Scan();
		}, "00000000");
		button3.Margin = new Thickness(0.0, 17.0, 0.0, 17.0);
		DockItem(dockPanel3, button3, Dock.Right);
		launcherButton = ButtonFor(launcherLabel, () =>
		{
			Do(UpdateLauncher);
		}, "272B37");
		launcherButton.Margin = new Thickness(0.0, 17.0, 6.0, 17.0);
		launcherButton.Visibility = Visibility.Collapsed;
		DockItem(dockPanel3, launcherButton, Dock.Right);
		dockPanel3.Children.Add(nav);
		DockPanel dockPanel4 = new DockPanel
		{
			Height = 32.0,
			Background = ColorOf("12151D")
		};
		status.Margin = new Thickness(21.0, 0.0, 16.0, 0.0);
		dockPanel4.Children.Add(status);
		DockItem(dockPanel, dockPanel4, Dock.Bottom);
		dockPanel.Children.Add(pages);
		pages.Children.Add(stage);
		pages.Children.Add(library);
		DockPanel dockPanel5 = new DockPanel
		{
			Margin = new Thickness(30.0, 24.0, 30.0, 16.0)
		};
		DockItem(library, dockPanel5);
		DockPanel dockPanel6 = new DockPanel();
		TextBlock textBlock = Symbol("\ue721", "A1A7B7");
		textBlock.Margin = new Thickness(11.0, 0.0, 0.0, 0.0);
		DockItem(dockPanel6, textBlock, Dock.Left);
		Button item = ButtonFor(Symbol("\ue711", "A1A7B7", 12), query.Clear, "00000000");
		DockItem(dockPanel6, item, Dock.Right);
		Grid grid = new Grid
		{
			Children = { (UIElement)query }
		};
		TextBlock hint = Label("Search your library", 14.0, "A1A7B7");
		hint.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		hint.IsHitTestVisible = false;
		grid.Children.Add(hint);
		dockPanel6.Children.Add(grid);
		Border border = Box(dockPanel6, "1C1F29", 10.0, "2C303D");
		border.Width = 300.0;
		DockItem(dockPanel5, border, Dock.Right);
		Border border2 = Box(layouts, "1C1F29", 10.0);
		border2.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		DockItem(dockPanel5, border2, Dock.Right);
		total.Margin = new Thickness(14.0, 3.0, 0.0, 0.0);
		dockPanel5.Children.Add(Row(section, total));
		query.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			hint.Visibility = ((query.Text.Length != 0) ? Visibility.Hidden : Visibility.Visible);
			Refresh();
			scroll.ScrollToTop();
		};
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
			{
				playing = false;
				group = "All";
				Refresh();
				query.Focus();
				query.SelectAll();
				e.Handled = true;
			}
			else if (e.Key == Key.Escape && !playing)
			{
				playing = true;
				Refresh();
			}
		};
		filters.Margin = new Thickness(30.0, 0.0, 30.0, 17.0);
		DockItem(library, filters);
		scroll.Margin = new Thickness(20.0, 0.0, 20.0, 0.0);
		scroll.Content = tiles;
		scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
		scroll.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			ResizeCards();
		};
		scroll.ScrollChanged += (object _, ScrollChangedEventArgs e) =>
		{
			if (e.ViewportWidthChange != 0.0)
			{
				ResizeCards();
			}
		};
		library.Children.Add(scroll);
		ribbon.Content = icons;
		ribbon.PreviewMouseWheel += (object _, MouseWheelEventArgs e) =>
		{
			ribbon.ScrollToHorizontalOffset(ribbon.HorizontalOffset - (double)e.Delta);
			e.Handled = true;
		};
	}

	private void Select(Project game)
	{
		selected = game;
		playing = true;
		settings.Last = game.Id;
		Refresh();
		status.Text = game.Issue ?? (game.Title + "    /    " + game.Creator + ((game.Port > 0) ? ("    •    localhost:" + game.Port) : ""));
	}

	private Border Marker(Project p)
	{
		string glyph;
		if (p.Updating)
		{
			glyph = "\ue895";
		}
		else
		{
			glyph = (p.NewPost ? "\ue715" : "\ue896");
		}
		Border border = Box(Symbol(glyph, "101218", 12), p.NewPost ? "FFD787" : "70E8C0");
		border.Padding = new Thickness(5.0);
		border.Margin = new Thickness(5.0);
		border.VerticalAlignment = VerticalAlignment.Top;
		border.HorizontalAlignment = HorizontalAlignment.Left;
		string toolTip;
		if (p.Updating)
		{
			toolTip = "Updating";
		}
		else
		{
			toolTip = (p.NewPost ? "New announcement" : "Update available");
		}
		border.ToolTip = toolTip;
		return border;
	}

	// Refresh the thumbnail and full-size image together when a bundled PNG changes.
	private void RefreshBackdrops()
	{
		foreach (var (id, previous) in backdropTimes.ToArray())
		{
			string path = fullArt[id];
			try
			{
				if (!File.Exists(path)) continue;
				DateTime modified = File.GetLastWriteTimeUtc(path);
				if (modified == previous) continue;
				BitmapSource thumbnail = ReadArt(path, 640);
				if (ReferenceEquals(Icon, art[id])) Icon = thumbnail;
				art[id] = thumbnail;
				if (largeKey == id) largeKey = null;
				backdropTimes[id] = modified;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
			{
				// A copy may still be in progress. Keep the last good image and retry on navigation.
			}
		}
	}

	private void Refresh()
	{
		RefreshBackdrops();
		nav.Children.Clear();
		int num = Enumerable.Count(Project.All, (Project p) => p.Available);
		Tab("Play", playing, () =>
		{
			playing = true;
		});
		Tab("Discover", !playing && group == "Discover", () =>
		{
			playing = false;
			group = "Discover";
			query.Clear();
		});
		Tab("Library", !playing && group != "Discover" && group != "Updates", () =>
		{
			playing = false;
			group = "All";
			query.Clear();
		});
		Tab("Updates" + ((num > 0) ? ("  " + num) : ""), !playing && group == "Updates", () =>
		{
			playing = false;
			group = "Updates";
			query.Clear();
		});
		stage.Visibility = ((!playing) ? Visibility.Collapsed : Visibility.Visible);
		library.Visibility = (playing ? Visibility.Collapsed : Visibility.Visible);
		if (playing)
		{
			ShowHero();
			return;
		}
		filters.Children.Clear();
		layouts.Children.Clear();
		tiles.Children.Clear();
		if (group != "Discover")
		{
			string[] array = new string[8] { "All", "Games", "Community", "Local", "Tools", "Add-ons", "★ Favorites", "Updates" };
			foreach (string key in array)
			{
				string content;
				if (key == "All")
				{
					content = "All projects";
				}
				else
				{
					content = ((key == "Local") ? "On this PC" : key);
				}
				Button button = ButtonFor(content, () =>
				{
					group = key;
					Refresh();
					scroll.ScrollToTop();
				}, (group == key) ? "21423A" : "1C1F29", (group == key) ? "70E8C0" : "F6F7FA");
				button.Margin = new Thickness(0.0, 0.0, 7.0, 5.0);
				button.Padding = new Thickness(13.0, 7.0, 13.0, 7.0);
				filters.Children.Add(button);
			}
		}
		bool[] array2 = new bool[2] { false, true };
		foreach (bool list in array2)
		{
			Button button2 = ButtonFor(Symbol(list ? "\ue8fd" : "\uf0e2", (compact == list) ? "70E8C0" : "A1A7B7"), () =>
			{
				compact = list;
				Refresh();
			}, (compact == list) ? "303542" : "00000000");
			button2.Margin = new Thickness(2.0);
			button2.Padding = new Thickness(10.0, 6.0, 10.0, 6.0);
			layouts.Children.Add(button2);
		}
		IEnumerable<Project> source;
		if (!(group == "Discover"))
		{
			IEnumerable<Project> all = Project.All;
			source = all;
		}
		else
		{
			source = Project.Discover;
		}
		Project[] array3 = source.Where((Project p) => (group == "Discover" || group == "All" || group == p.Group || (group == "★ Favorites" && favorites.Contains(p.Id)) || (group == "Updates" && (p.Available || p.Updating || p.Issue != null || p.NewPost))) && (p.Title + " " + p.Creator + " " + p.Kind + " " + (p.Managed ? p.Repo : "")).Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
		TextBlock textBlock = section;
		string text;
		if (group == "Discover")
		{
			text = "Discover games";
		}
		else
		{
			text = ((group == "Updates") ? "Updates & news" : "Your library");
		}
		textBlock.Text = text;
		total.Text = array3.Length.ToString();
		Project[] array4 = array3;
		foreach (Project project in array4)
		{
			if (!art.ContainsKey(project.Id))
			{
				LoadArt(project);
			}
			Button button3 = Card(project);
			if (project.Issue != null)
			{
				button3.ToolTip = project.Issue;
			}
			tiles.Children.Add(button3);
		}
		if (array3.Length == 0)
		{
			TextBlock textBlock2 = Label((group == "Updates") ? "No updates flagged. Check for updates to refresh this list." : "No matching games or projects.", 16.0, "A1A7B7");
			textBlock2.Margin = new Thickness(12.0, 30.0, 0.0, 0.0);
			tiles.Children.Add(textBlock2);
		}
		ResizeCards();
		void Tab(string text2, bool on, Action select)
		{
			Button button4 = ButtonFor(Label(text2, 16.0, on ? "F6F7FA" : "A1A7B7", bold: true), () =>
			{
				select();
				Refresh();
			}, "00000000");
			button4.Padding = new Thickness(6.0, 0.0, 6.0, 0.0);
			button4.Margin = new Thickness(0.0);
			Border border = new Border
			{
				Child = button4,
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0),
				BorderThickness = new Thickness(0.0, 3.0, 0.0, 3.0),
				BorderBrush = Brushes.Transparent
			};
			if (on)
			{
				border.BorderThickness = new Thickness(0.0, 0.0, 0.0, 3.0);
				border.BorderBrush = ColorOf("70E8C0");
			}
			nav.Children.Add(border);
		}
	}

	private DockPanel Switcher()
	{
		if (ribbon.Parent is Panel panel)
		{
			panel.Children.Remove(ribbon);
		}
		icons.Children.Clear();
		DockPanel rail = new DockPanel
		{
			Height = 82.0,
			Margin = new Thickness(23.0, 14.0, 23.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		Arrow(back: true);
		Arrow(back: false);
		Button active = null;
		foreach (Project game in from x in Project.All.Concat(Project.Discover.Where((Project x) => x.Listing != null))
			orderby favorites.Contains(x.Id) descending
			select x)
		{
			if (!art.ContainsKey(game.Id))
			{
				LoadArt(game);
			}
			bool flag = game == selected;
			Grid grid = new Grid
			{
				Width = 61.0,
				Height = 61.0
			};
			if (appIcons.TryGetValue(game.Id, out BitmapSource value) && (game.Link != null || game.Imported != null))
			{
				grid.Children.Add(Box(new Image
				{
					Source = value,
					Width = 40.0,
					Height = 40.0
				}, "1C1F29", 11.0));
			}
			else
			{
				grid.Children.Add(Photo(art[game.Id], 11.0));
			}
			if (game.Available || game.Updating || game.NewPost)
			{
				grid.Children.Add(Marker(game));
			}
			Button button = ButtonFor(grid, () =>
			{
				Select(game);
			}, "00000000");
			button.Padding = new Thickness(0.0);
			button.Margin = new Thickness(0.0);
			button.ToolTip = game.Title + (game.Available ? "  •  Update available" : "");
			Border border = Box(button, flag ? "291C3435" : "5C0B0F17", 14.0, flag ? "70E8C0" : "38FFFFFF");
			border.BorderThickness = new Thickness((!flag) ? 1 : 2);
			border.Padding = new Thickness(flag ? 2 : 3);
			border.Margin = new Thickness(5.0, 2.0, 5.0, 2.0);
			border.VerticalAlignment = VerticalAlignment.Center;
			icons.Children.Add(border);
			if (flag)
			{
				active = button;
			}
		}
		rail.Children.Add(ribbon);
		if (active != null && IsLoaded)
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				active.BringIntoView();
			}));
		}
		return rail;
		void Arrow(bool back)
		{
			Button button2 = ButtonFor(Symbol(back ? "\ue76b" : "\ue76c", "F6F7FA", 15), () =>
			{
				ribbon.ScrollToHorizontalOffset(ribbon.HorizontalOffset + (double)(back ? (-470) : 470));
			}, "99131720");
			button2.VerticalAlignment = VerticalAlignment.Center;
			button2.Padding = new Thickness(9.0, 12.0, 9.0, 12.0);
			button2.Margin = new Thickness(4.0, 0.0, 4.0, 0.0);
			DockItem(rail, button2, (!back) ? Dock.Right : Dock.Left);
		}
	}

	private static Border Fade(double angle, params (string, double)[] stops)
	{
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, angle);
		linearGradientBrush.GradientStops.Clear();
		for (int i = 0; i < stops.Length; i++)
		{
			var (hex, offset) = stops[i];
			linearGradientBrush.GradientStops.Add(new GradientStop(ColorOf(hex).Color, offset));
		}
		return new Border
		{
			Background = linearGradientBrush,
			IsHitTestVisible = false
		};
	}

	private void Launch(Project p)
	{
		if (!p.Updating)
		{
			Do(async () =>
			{
				await p.Start();
				return (p.Port > 0) ? (p.Url + "    •    Keep Slowbro Studios open while playing.") : ("Opened " + p.Title);
			});
		}
	}

	private void ShowHero()
	{
		if (!playing)
		{
			return;
		}
		Project p = selected;
		stage.Children.Clear();
		stage.Children.Add(new PlayBackdrop(BackdropFor(p)));
		stage.Children.Add(Fade(90.0, ("DA0B1019", 0.0), ("30091018", 0.27), ("130B1019", 0.42), ("F40B0F17", 1.0)));
		stage.Children.Add(Fade(0.0, ("920B1019", 0.0), ("3B091018", 0.38), ("00081018", 0.64), ("680B1019", 1.0)));
		stage.Children.Add(Switcher());
		Grid grid = new Grid
		{
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(45.0, 0.0, 38.0, 36.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(0.5, GridUnitType.Star),
			MinWidth = 316.0,
			MaxWidth = 405.0
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(0.0, 0.0, 28.0, 0.0)
		};
		grid.Children.Add(stackPanel);
		StackPanel element = Row(Label(p.Kind.ToUpperInvariant(), 13.0, "70E8C0", bold: true), Label("    /    " + p.Creator, 13.0, "E2E7EF", bold: true));
		stackPanel.Children.Add(element);
		TextBlock textBlock = Label(p.Title, (p.Title.Length > 21) ? 39 : ((p.Title.Length > 14) ? 50 : 62), "F6F7FA", bold: true);
		textBlock.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
		textBlock.FontWeight = FontWeights.Bold;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.MaxHeight = 130.0;
		textBlock.Margin = new Thickness(0.0, 3.0, 0.0, 6.0);
		stackPanel.Children.Add(textBlock);
		TextBlock textBlock2 = Label(p.Details?.Info ?? ((p.Imported == null) ? p.Info : ("Community game    ·    " + p.Imported.Repository)), 17.0, "E3E6ED");
		textBlock2.TextWrapping = TextWrapping.Wrap;
		textBlock2.MaxWidth = 560.0;
		textBlock2.MaxHeight = 54.0;
		textBlock2.HorizontalAlignment = HorizontalAlignment.Left;
		textBlock2.Margin = new Thickness(0.0, 0.0, 0.0, 22.0);
		stackPanel.Children.Add(textBlock2);
		StackPanel stackPanel2 = Row();
		stackPanel.Children.Add(stackPanel2);
		bool restore = p.Listing != null && Locations.Get(p.Id).Hidden != null;
		string title;
		if (restore)
		{
			title = "Restore";
		}
		else if (p.Listing != null)
		{
			title = ((p.Listing.Problem != null) ? "Coming soon" : "Install");
		}
		else if (p.Updating)
		{
			title = "Updating…";
		}
		else if (p.Kind == "Source")
		{
			title = "View in Discover";
		}
		else
		{
			title = ((p.Link != null) ? "Play" : p.Action);
		}
		Button button = ButtonFor(Caption("\ue768", title, "101218", 19), () =>
		{
			if (restore)
			{
				Do(() => Task.FromResult(Restore(p.Id)));
			}
			else if (p.Listing != null)
			{
				Do(() => DownloadGame(p));
			}
			else if (p.Kind == "Source")
			{
				Select(Project.Discover.FirstOrDefault((Project x) => x.Details?.Id == p.Id) ?? p);
			}
			else
			{
				Launch(p);
			}
		}, "70E8C0", "101218");
		button.MinWidth = 182.0;
		int isEnabled;
		if (!p.Updating)
		{
			if (!restore)
			{
				Listing listing = p.Listing;
				isEnabled = (((object)listing == null || listing.Problem == null) ? 1 : 0);
			}
			else
			{
				isEnabled = 1;
			}
		}
		else
		{
			isEnabled = 0;
		}
		button.IsEnabled = (byte)isEnabled != 0;
		stackPanel2.Children.Add(button);
		if (p.Port > 0 && p.Running)
		{
			stackPanel2.Children.Add(ButtonFor(Caption("\ue71a", "Stop server"), () =>
			{
				Do(async () =>
				{
					if (p.BrowserOpen)
					{
						return "Close the Edge game window before stopping.";
					}
					await p.Stop();
					return "Server stopped. " + await Task.Run((Func<string>)p.Backup);
				});
			}, "DE232A37"));
		}
		else if (p.Managed)
		{
			string title2;
			if (p.NeedsReview)
			{
				title2 = "Review";
			}
			else
			{
				title2 = (p.Available ? "Update now" : "Update");
			}
			Button button2 = ButtonFor(Caption("\ue72c", title2, p.Available ? "70E8C0" : "F6F7FA"), () =>
			{
				if (p.NeedsReview)
				{
					Do(() => Import(p));
				}
				else
				{
					ApplyUpdate(p);
				}
			}, "DE232A37");
			button2.IsEnabled = !p.Updating;
			stackPanel2.Children.Add(button2);
		}
		else
		{
			string kind = p.Kind;
			if (kind == "Steam" || kind == "Battle.net")
			{
				stackPanel2.Children.Add(ButtonFor("Open " + p.Kind, () =>
				{
					Do(() =>
					{
						p.Link.OpenClient();
						return Task.FromResult("Opened " + p.Kind);
					});
				}, "DE232A37"));
			}
		}
		Button button3 = ButtonFor(Symbol(favorites.Contains(p.Id) ? "\ue735" : "\ue734", favorites.Contains(p.Id) ? "FFE19F" : "F6F7FA", 18), () =>
		{
			Do(() =>
			{
				if (!favorites.Add(p.Id))
				{
					favorites.Remove(p.Id);
				}
				File.WriteAllLines("favorites.txt", favorites);
				return Task.FromResult("Favorites saved.");
			});
		}, "DE232A37");
		button3.ToolTip = "Pin to the front of the game bar";
		stackPanel2.Children.Add(button3);
		if (p.Listing == null)
		{
			Button button4 = ButtonFor(Symbol("\ue8b7", "F6F7FA", 19), () =>
			{
				Do(() => Explore(p));
			}, "DE232A37");
			button4.ToolTip = "Open installation folder in File Explorer";
			stackPanel2.Children.Add(button4);
			Button button5 = More(p);
			button5.IsEnabled = !p.Updating;
			stackPanel2.Children.Add(button5);
		}
		foreach (Button child in stackPanel2.Children)
		{
			child.Height = 53.0;
		}
		string text;
		if (restore)
		{
			text = "Files retained   ·   Restore to play";
		}
		else if (p.Listing != null)
		{
			text = (p.Listing.Problem ?? "Available to download");
		}
		else if (p.Updating)
		{
			text = "Downloading and verifying update…";
		}
		else
		{
			text = (p.Running ? ("Running" + ((p.Port > 0) ? ("    ·    " + p.Url) : "")) : (p.Issue ?? ((p.Link != null) ? p.Link.Location : (p.Available ? ("Update available    ·    " + p.Latest) : ((p.Latest != null) ? ("Up to date    ·    " + p.Installed) : ("Installed    ·    " + (p.Installed ?? LocalVersion(p))))))));
		}
		string text2 = text;
		string color;
		if (p.Issue != null)
		{
			color = "FFD49F";
		}
		else
		{
			color = ((p.Available || p.Running) ? "70E8C0" : "B7C0CE");
		}
		TextBlock textBlock3 = Label(text2, 13.0, color);
		textBlock3.ToolTip = text;
		textBlock3.Margin = new Thickness(1.0, 14.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock3);
		Border border = ((p.Listing != null) ? CatalogNews(p.Listing) : News(p));
		border.Height = 312.0;
		border.VerticalAlignment = VerticalAlignment.Bottom;
		Grid.SetColumn(border, 1);
		grid.Children.Add(border);
		stage.Children.Add(grid);
	}

	private Border LocalNews(Project p)
	{
		Shortcut link = p.Link;
		DockPanel dockPanel = new DockPanel();
		Border border = Box(dockPanel, "ED151A23", 16.0, "404956");
		border.Padding = new Thickness(21.0);
		DockItem(dockPanel, Label(link.HasFeed ? "Official news" : "Launch details", 21.0, "F6F7FA", bold: true));
		TextBlock textBlock = Label(link.HasFeed ? ("Announcements   ·   " + (link.Warcraft ? "World of Warcraft" : "Steam")) : link.Platform, 13.0, "70E8C0", bold: true);
		textBlock.Margin = new Thickness(0.0, 5.0, 0.0, 17.0);
		DockItem(dockPanel, textBlock);
		Button button = ButtonFor((link.NewsPage != "") ? "Open official news" : "Edit shortcut", () =>
		{
			Do(() =>
			{
				if (link.NewsPage != "")
				{
					ReadNews(p);
					return Task.FromResult("Opened official news.");
				}
				return Task.FromResult(ConfigureShortcut(link.Platform, p));
			});
		}, "253632", "70E8C0");
		button.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		DockItem(dockPanel, button, Dock.Bottom);
		TextBlock textBlock2 = Label(p.Headlines ?? p.Issue ?? (link.HasFeed ? "Check for updates to load announcements." : (link.Location + "\n\n" + ((link.Platform == "Command") ? ("Command Prompt   ·   " + link.Address) : "Files and updates are managed outside Slowbro Studios."))), 14.0, "DDE3ED");
		textBlock2.VerticalAlignment = VerticalAlignment.Top;
		textBlock2.TextWrapping = TextWrapping.Wrap;
		textBlock2.LineHeight = 20.0;
		dockPanel.Children.Add(Viewer(textBlock2));
		return border;
	}

	private Task<string> Explore(Project p)
	{
		string? text = p.ExplorePath() ?? throw new IOException("Installation folder unavailable. Check the drive or shortcut.");
		Project.Open(text);
		return Task.FromResult(text);
	}

	private async Task<string> MoveFiles(Project p)
	{
		if (scanning || p.Running || p.Updating)
		{
			return "Wait for updates to finish and close the game before moving it.";
		}
		OpenFolderDialog picker = new OpenFolderDialog
		{
			Title = "Choose a new parent folder for " + p.Title
		};
		if (picker.ShowDialog(this) != true)
		{
			return "Canceled.";
		}
		if (!Confirm("Move all installed versions from\n" + p.Root + "\nto\n" + System.IO.Path.Combine(picker.FolderName, p.Id) + "\n\nClose external tools first. Saves and backups stay in place."))
		{
			return "Canceled.";
		}
		status.Text = "Moving " + p.Title + "…";
		string result = await Task.Run(() => Locations.Relocate(p, picker.FolderName));
		LoadArt(p);
		return result;
	}

	private string Restore(string id)
	{
		Project project = Project.RestoreEntry(id);
		LoadArt(project);
		Select(project);
		return "Restored " + project.Title;
	}

	private void RestorePicker()
	{
		Do(() =>
		{
			(string, string)[] array = Locations.Hidden().ToArray();
			if (array.Length == 0)
			{
				return Task.FromResult("No removed projects to restore.");
			}
			int num = Pick("Restore a project", "Restore a local entry without contacting GitHub.", array.Select(((string Id, string Name) x) => x.Name).ToArray(), "Restore");
			return Task.FromResult((num < 0) ? "Canceled." : Restore(array[num].Item1));
		});
	}

	private async Task<string> Detach(Project p, bool uninstall)
	{
		if (!p.Managed || p.Updating || p.Running)
		{
			return "Close the game and wait for any update to finish.";
		}
		string root = p.Root;
		if (uninstall && scanning)
		{
			return "Wait for the current scan to finish before uninstalling.";
		}
		if (!Confirm(uninstall ? ("Uninstall " + p.Title + "?\n\nAll versions in " + root + " will be sent to the Recycle Bin. Windows may permanently delete large folders. Recognized saves are backed up first.") : ("Remove " + p.Title + " from the library and stop checking for updates?\n\nAll files stay in place. Restore the entry from Settings.")))
		{
			return "Canceled.";
		}
		if (uninstall)
		{
			if (!Directory.Exists(root))
			{
				return "Location unavailable. Use Remove from library to unlink it.";
			}
			if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 || !Directory.Exists(p.Folder))
			{
				return "Cannot verify installation. Use Remove from library instead.";
			}
			await Task.Run((Func<string>)p.Backup);
		}
		Locations.Unlink(p, uninstall ? ((Action<string>)((string path) =>
		{
			FileSystem.DeleteDirectory(path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
		})) : null);
		settings.Trusted.Remove(p.Id);
		requested.Remove(p.Id);
		Project.All.Remove(p);
		art.Remove(p.Id);
		foreach (Project item in Project.Catalog.Where((Project x) => x.Id == p.Id))
		{
			LoadArt(item);
		}
		selected = Project.First;
		settings.Last = selected.Id;
		playing = false;
		group = "All";
		query.Clear();
		if (!preferencesLocked)
		{
			SaveSettings();
		}
		return uninstall ? ("Uninstalled. Save backups remain in " + p.Vault) : ("Removed from library. Files kept at " + root);
	}

	private static SolidColorBrush ColorOf(string hex)
	{
		return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + hex));
	}

	private static TextBlock Label(string text, double size = 14.0, string color = "F6F7FA", bool bold = false)
	{
		return new TextBlock
		{
			Text = text,
			Foreground = ColorOf(color),
			FontSize = size,
			FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal),
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
	}

	private Button ButtonFor(object content, Action click, string color = "1C1F29", string foreground = "F6F7FA", bool modal = false)
	{
		Button b = new Button
		{
			Content = content,
			Background = ColorOf(color),
			Foreground = ColorOf(foreground),
			FontSize = 14.0,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			Padding = new Thickness(14.0, 9.0, 14.0, 9.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(0.0, 0.0, 7.0, 0.0),
			BorderThickness = new Thickness(0.0),
			HorizontalContentAlignment = HorizontalAlignment.Center,
			FontWeight = FontWeights.SemiBold
		};
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border));
		frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(9.0));
		frameworkElementFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
		frameworkElementFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		b.Template = new ControlTemplate(typeof(Button))
		{
			VisualTree = frameworkElementFactory
		};
		b.MouseEnter += (object _, MouseEventArgs _) =>
		{
			b.Opacity = 0.79;
		};
		b.MouseLeave += (object _, MouseEventArgs _) =>
		{
			b.Opacity = 1.0;
		};
		b.Click += (object _, RoutedEventArgs _) =>
		{
			if (modal || !busy)
			{
				click();
			}
		};
		return b;
	}

	private static void DockItem(DockPanel d, UIElement item, Dock side = Dock.Top)
	{
		DockPanel.SetDock(item, side);
		d.Children.Add(item);
	}

	private static ScrollViewer Viewer(UIElement content)
	{
		return new ScrollViewer
		{
			Content = content,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
	}

	public Studio()
	{
		Title = "Slowbro Studios  •  " + SelfUpdate.Current;
		Width = 1370.0;
		Height = 900.0;
		MinWidth = 1000.0;
		MinHeight = 665.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		if (SystemParameters.WorkArea.Height < Height || SystemParameters.WorkArea.Width < Width)
		{
			WindowState = WindowState.Maximized;
		}
		FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
		UseLayoutRounding = true;
		Background = ColorOf("101218");
		for (int i = 0; i < Project.All.Count; i++)
		{
			int num = Project.All[i].SheetIndex ?? i;
			if (num >= 0 && num < 18)
			{
				string text = ((num < 9) ? "games.png" : "tools.png");
				if (File.Exists(text))
				{
					BitmapSource bitmapSource = ReadArt(text);
					int num2 = bitmapSource.PixelWidth / 3;
					int num3 = bitmapSource.PixelHeight / 3;
					art[Project.All[i].Id] = new CroppedBitmap(bitmapSource, new Int32Rect(num % 3 * num2 + 4, num % 9 / 3 * num3 + 4, num2 - 8, num3 - 8));
				}
			}
		}
		Project[] catalog = Project.Catalog;
		foreach (Project p in catalog)
		{
			LoadArt(p);
		}
		List<string> list = Project.LoadGames();
		InitPreferences(list);
		foreach (Project item in Project.All)
		{
			LoadArt(item);
		}
		if (Project.All.Count == 0)
		{
			playing = false;
			group = "Discover";
		}
		Icon = art[selected.Id];
		BuildLayout();
		Refresh();
		status.Text = ((list.Count > 0) ? string.Join(" • ", list) : "");
		DispatcherTimer dispatcherTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2L)
		};
		bool running = false;
		dispatcherTimer.Tick += (object? _, EventArgs _) =>
		{
			if (!busy && playing && running != selected.Running)
			{
				running = selected.Running;
				ShowHero();
			}
		};
		dispatcherTimer.Start();
		Closing += async (object? _, CancelEventArgs e) =>
		{
			if (!closing)
			{
				e.Cancel = true;
				if (busy || Project.All.Any((Project project) => project.Updating))
				{
					status.Text = "Please wait for the current action to finish.";
				}
				else if (!Project.All.Any((Project project) => project.Running && project.Port > 0) || Confirm("Close the launcher? Localhost servers will stop. Save your progress and close project windows first."))
				{
					if (!preferencesLocked)
					{
						try
						{
							SaveSettings();
						}
						catch (Exception ex)
						{
							status.Text = ex.Message;
						}
					}
					busy = true;
					foreach (Project item2 in Project.All)
					{
						await item2.Stop();
					}
					closing = true;
					_ = Dispatcher.BeginInvoke(new Action(Close));
				}
			}
		};
	}

	private bool Confirm(string msg)
	{
		return MessageBox.Show(this, msg, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
	}

	private async void Do(Func<Task<string>> work)
	{
		if (busy)
		{
			return;
		}
		busy = true;
		query.IsEnabled = false;
		status.Text = "Working on " + selected.Title + "…";
		try
		{
			TextBlock textBlock = status;
			textBlock.Text = await work();
		}
		catch (Exception ex)
		{
			status.Text = "Could not complete action.";
			MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		finally
		{
			busy = false;
			query.IsEnabled = true;
			Refresh();
		}
	}

	[STAThread]
	private static void Main(string[] args)
	{
		Directory.SetCurrentDirectory(System.IO.Path.GetDirectoryName(Environment.ProcessPath));
		string home = Directory.GetCurrentDirectory();
		SelfUpdate.WaitForOldLauncher(args);
		bool selfCheck = args.Contains("--self-check");
		// A crash inside the open window skips the "catch" below, so it needs its own handler.
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs e) =>
		{
			ReportCrash((Exception)e.ExceptionObject, home, quiet: args.Contains("--test") || selfCheck);
			Environment.Exit(1);
		};
		bool createdNew;
		using (new Mutex(initiallyOwned: true, selfCheck ? "Local\\SlowbroStudiosSelfCheck" : args.Contains("--test") ? "Local\\SlowbroStudiosTests" : "Local\\SlowbroStudiosLauncher", out createdNew))
		{
			if (!createdNew)
			{
				MessageBox.Show("Slowbro Studios is already running.");
				return;
			}
			try
			{
				Application application = new Application
				{
					ThemeMode = ThemeMode.Dark
				};
				Studio studio = new Studio();
				if (selfCheck)
				{
					studio.OpenOffScreen(application);
					return;
				}
				if (args.Contains("--test"))
				{
					Directory.CreateDirectory("Logs");
					File.WriteAllText("Logs/check.txt", "");
					studio.CapturePreview();
					if (args.Contains("--catalog-test"))
					{
						bool fixture = args.Contains("--fixture");
						if (!fixture && !Task.Run(() => Project.Sync()).GetAwaiter().GetResult())
						{
							throw new IOException("Catalog refresh failed");
						}
						studio.ApplyCatalog();
						{
							foreach (Project entry in Project.Catalog.Where((Project x) => x.Listing != null))
							{
								Project game = Task.Run(() => Project.GetGame(entry.Listing, fixture)).GetAwaiter().GetResult();
								studio.Replace(null, game);
								try
								{
									Task.Run(() => game.Start(test: true)).GetAwaiter().GetResult();
									studio.Select(game);
									File.AppendAllText("Logs/check.txt", game.Title + " installed and checked\n");
								}
								finally
								{
									Task.Run((Func<Task?>)game.Stop).GetAwaiter().GetResult();
								}
							}
							return;
						}
					}
					if (args.Contains("--preview"))
					{
						return;
					}
					Task.Run((Func<Task?>)Project.TestStorage).GetAwaiter().GetResult();
					Task.Run(() => Project.TestCommunity(args.Contains("--online"))).GetAwaiter().GetResult();
					File.AppendAllText("Logs/check.txt", "Move, reload, unlink, restore, uninstall, update match and refusal, shortcut persistence, terminal command, Steam and Battle.net launch targets OK" + (args.Contains("--online") ? " • both live feeds OK" : "") + "\n");
					foreach (Project game2 in Project.All.Where((Project x) => x.Managed))
					{
						BuildNotes result = Task.Run(() => game2.NotesFor(game2.Versions[0])).GetAwaiter().GetResult();
						if (string.IsNullOrWhiteSpace(result.Body))
						{
							throw new Exception("Empty notes for " + game2.Title);
						}
						File.AppendAllText("Logs/check.txt", game2.Title + " • " + result.Label + " • " + result.Source + " OK\n");
					}
					File.AppendAllText("Logs/check.txt", "Community ZIP, detection, launch, update, rollback, reload, save retention and path checks OK" + (args.Contains("--online") ? " • live GitHub ZIP OK" : "") + "\n");
					File.AppendAllText("Logs/check.txt", "Migration, rollback, missing build rejection and ZIP recovery OK\n");
					Project[] array = Project.All.Where((Project x) => x.Imported == null && x.Managed).ToArray();
					foreach (Project project in array)
					{
						Project p = ((project.Port > 0) ? (project with
						{
							Port = project.Port + 12000
						}) : project);
						Project.All[Project.All.IndexOf(project)] = p;
						try
						{
							Task.Run(() => p.Start(test: true)).GetAwaiter().GetResult();
							studio.Select(p);
							if (p.Port > 0 && !p.Running)
							{
								throw new Exception("Server stopped before UI refresh.");
							}
							if (p.Recipe == "preview")
							{
								p.TestNativeRefresh(() =>
								{
									studio.Select(p);
								});
							}
							File.AppendAllText("Logs/check.txt", p.Id + " OK\n");
						}
						catch (Exception ex)
						{
							Environment.ExitCode = 1;
							File.AppendAllText("Logs/check.txt", p.Id + " " + ex?.ToString() + "\n");
						}
						finally
						{
							Task.Run((Func<Task?>)p.Stop).GetAwaiter().GetResult();
							studio.Refresh();
						}
					}
				}
				else
				{
					application.Run(studio);
				}
			}
			catch (Exception ex2)
			{
				Environment.ExitCode = 1;
				ReportCrash(ex2, home, quiet: args.Contains("--test") || selfCheck);
			}
		}
	}

	// Saves the details. If an update was just installed, also puts the previous version back.
	private static void ReportCrash(Exception error, string home, bool quiet)
	{
		File.WriteAllText(System.IO.Path.Combine(home, "launcher-error.txt"), error.ToString());
		if (quiet)
		{
			return;
		}
		if (SelfUpdate.Restore(home))
		{
			MessageBox.Show("The launcher update did not work, so the previous version was put back.\n\n" + error.Message);
			SelfUpdate.Launch(home, wait: true);
			return;
		}
		MessageBox.Show(error.Message);
	}

	// An update runs this before installing. It opens the real window where nobody sees it, then closes it.
	private void OpenOffScreen(Application application)
	{
		WindowStartupLocation = WindowStartupLocation.Manual;
		WindowState = WindowState.Normal;
		Left = -20000.0;
		Top = -20000.0;
		ShowInTaskbar = false;
		ShowActivated = false;
		ContentRendered += (object? _, EventArgs _) =>
		{
			// Skips the normal closing steps, which would save settings.
			closing = true;
			Close();
		};
		application.Run(this);
	}

	private void SaveSettings()
	{
		if (preferencesLocked)
		{
			throw new IOException("Could not read studio-settings.json. The existing file was preserved.");
		}
		File.WriteAllText(SettingsFile + ".tmp", JsonSerializer.Serialize(settings, new JsonSerializerOptions
		{
			WriteIndented = true
		}));
		File.Move(SettingsFile + ".tmp", SettingsFile, overwrite: true);
	}

	private void InitPreferences(List<string> errors)
	{
		if (File.Exists(SettingsFile))
		{
			try
			{
				settings = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsFile)) ?? new Preferences();
				foreach (Shortcut link in settings.Links)
				{
					link.Validate(existing: true);
					Project.All.Add(link.AsGame());
				}
			}
			catch
			{
				preferencesLocked = true;
				errors.Add("Unable to load settings. Check studio-settings.json.");
				settings = new Preferences();
			}
		}
		selected = Project.All.FirstOrDefault((Project x) => x.Id == settings.Last) ?? Project.First;
		if (Environment.GetCommandLineArgs().Contains("--test"))
		{
			return;
		}
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(60L)
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			if (settings.Check || settings.Automatic)
			{
				Scan();
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
#if CRASH_ON_OPEN
			throw new InvalidOperationException("Test build that always crashes when it opens.");
#endif
			if (Environment.GetCommandLineArgs().Contains("--self-check"))
			{
				return;
			}
			// An update counts as working once the window has stayed open for a while.
			DispatcherTimer settled = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(10L)
			};
			settled.Tick += (object? _, EventArgs _) =>
			{
				settled.Stop();
				SelfUpdate.Confirm(Directory.GetCurrentDirectory());
			};
			settled.Start();
			timer.Start();
			if (settings.Check || settings.Automatic)
			{
				Scan();
			}
		};
	}

	private void Settings()
	{
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(24.0)
		};
		Window window = new Window
		{
			Title = "Updates",
			Owner = this,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Width = 565.0,
			Height = Math.Min(695.0, SystemParameters.WorkArea.Height - 50.0),
			Background = ColorOf("101218"),
			Content = dockPanel
		};
		DockItem(dockPanel, Label("Update settings", 24.0, "F6F7FA", bold: true));
		CheckBox checkBox = Toggle("Check on startup and hourly while open", settings.Check);
		CheckBox checkBox2 = Toggle("Automatically update the repositories selected below", settings.Automatic);
		DockItem(dockPanel, checkBox);
		DockItem(dockPanel, checkBox2);
		TextBlock textBlock = Label("Only select repositories you trust. Updates can download executable files and run builds. Games in use are skipped. Steam and Battle.net handle their own downloads.", 13.0, "A1A7B7");
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 7.0, 0.0, 14.0);
		DockItem(dockPanel, textBlock);
		Button button = ButtonFor("Restore removed project", () =>
		{
			window.Close();
			RestorePicker();
		}, "272B37", "F6F7FA", modal: true);
		button.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		DockItem(dockPanel, button, Dock.Bottom);
		StackPanel stackPanel = Row(ButtonFor("Save settings", () =>
		{
			window.DialogResult = true;
		}, "70E8C0", "101218", modal: true), ButtonFor("Cancel", window.Close, "272B37", "F6F7FA", modal: true));
		stackPanel.Margin = new Thickness(0.0, 15.0, 0.0, 0.0);
		DockItem(dockPanel, stackPanel, Dock.Bottom);
		StackPanel stackPanel2 = new StackPanel();
		Dictionary<string, CheckBox> dictionary = new Dictionary<string, CheckBox>();
		foreach (Project item in from x in Project.All
			where x.Managed
			orderby x.Title
			select x)
		{
			CheckBox checkBox3 = Toggle(item.Title + "   ·   " + item.Creator, settings.Trusted.Contains(item.Id));
			checkBox3.ToolTip = item.Repo;
			dictionary[item.Id] = checkBox3;
			stackPanel2.Children.Add(checkBox3);
		}
		dockPanel.Children.Add(Viewer(stackPanel2));
		if (window.ShowDialog() != true)
		{
			return;
		}
		settings.Check = checkBox.IsChecked == true;
		settings.Automatic = checkBox2.IsChecked == true;
		settings.Trusted = (from x in dictionary
			where x.Value.IsChecked == true
			select x.Key).ToHashSet();
		try
		{
			SaveSettings();
			status.Text = "Saved update preferences.";
			if (settings.Automatic || settings.Check)
			{
				Scan();
			}
		}
		catch (Exception ex)
		{
			status.Text = ex.Message;
		}
		static CheckBox Toggle(string text, bool on)
		{
			return new CheckBox
			{
				Content = text,
				IsChecked = on,
				FontSize = 14.0,
				Margin = new Thickness(0.0, 8.0, 0.0, 4.0),
				Foreground = ColorOf("F6F7FA")
			};
		}
	}

	private async Task RefreshFeed(Project game)
	{
		try
		{
			game.Headlines = await game.Link.GetNews();
			string text = game.Headlines.Split('\n')[0];
			game.NewPost = settings.Seen.TryGetValue(game.Id, out string value) && value != text;
			if (value == null)
			{
				settings.Seen[game.Id] = text;
				SaveSettings();
			}
			game.Issue = null;
		}
		catch
		{
			game.Issue = "News unavailable. Open the official page to check for updates.";
		}
		if (!closing && selected == game)
		{
			ShowHero();
		}
	}

	private void ReadNews(Project game)
	{
		Shortcut link = game.Link;
		if (game.Headlines != null)
		{
			settings.Seen[game.Id] = game.Headlines.Split('\n')[0];
			SaveSettings();
			game.NewPost = false;
		}
		if (link.NewsPage != "")
		{
			Project.Open(link.NewsPage);
		}
		else
		{
			link.OpenClient();
		}
		Refresh();
	}

	private async Task Scan()
	{
		if (scanning || busy || closing)
		{
			return;
		}
		scanning = true;
		status.Text = "Checking for updates…";
		try
		{
			_ = 2;
			try
			{
				bool online = await SyncCatalog();
				if (online)
				{
					await Project.FindNewest();
					ApplyCatalog();
				}
				await CheckLauncher();
				Project[] all = Project.All.ToArray();
				SemaphoreSlim gate = new SemaphoreSlim(3);
				try
				{
					await Task.WhenAll(((IEnumerable<Project>)all).Select((Func<Project, Task>)(async (Project p) =>
					{
						await gate.WaitAsync();
						try
						{
							if (!p.Updating)
							{
								if (p.Managed)
								{
									await Task.Run((Func<Task?>)p.Inspect);
								}
								else if (p.Link.HasFeed)
								{
									await RefreshFeed(p);
								}
							}
						}
						catch (Exception ex2)
						{
							p.Issue = "Check failed • " + ex2.Message;
						}
						finally
						{
							gate.Release();
						}
					})));
					if (closing)
					{
						goto end_IL_0119;
					}
					if (!busy)
					{
						Refresh();
					}
					int count = 0;
					Project[] array = all;
					foreach (Project project in array)
					{
						if (!settings.Automatic || busy || closing)
						{
							break;
						}
						if (Project.All.Contains(project) && settings.Trusted.Contains(project.Id) && project.Available && project.Issue == null && !project.Running && !project.Updating && project.Managed && !project.NeedsReview)
						{
							requested.Remove(project.Id);
							if (await ApplyUpdate(project, auto: true))
							{
								count++;
							}
						}
					}
					if (!busy && !closing)
					{
						int num2 = Enumerable.Count(Project.All, (Project x) => x.Issue != null);
						status.Text = (online ? "" : "Using offline catalog   •   ") + $"{DateTime.Now:t}    •    {Enumerable.Count(Project.All, (Project x) => x.Available)} updates available" + ((count > 0) ? ("    •    " + count + " installed") : "") + ((num2 > 0) ? ("    •    " + num2 + " need attention") : "");
						Refresh();
					}
					goto end_IL_0078;
					end_IL_0119:;
				}
				finally
				{
					if (gate != null)
					{
						((IDisposable)gate).Dispose();
					}
				}
			}
			catch (Exception ex)
			{
				status.Text = "Update check paused • " + ex.Message;
				goto end_IL_0078;
			}
			end_IL_0078:;
		}
		finally
		{
			scanning = false;
			string[] array2 = requested.ToArray();
			foreach (string id in array2)
			{
				requested.Remove(id);
				Project project2 = Project.All.FirstOrDefault((Project x) => x.Id == id);
				if (project2 != null && !busy && !closing)
				{
					await ApplyUpdate(project2);
				}
			}
		}
	}

	private async Task<bool> ApplyUpdate(Project game, bool auto = false)
	{
		if (game.Updating || busy || game.Running)
		{
			status.Text = "Close this game and its server before updating.";
			return false;
		}
		if (!auto && scanning)
		{
			requested.Add(game.Id);
			status.Text = game.Title + " will update when the current check finishes.";
			return false;
		}
		game.Updating = true;
		game.Issue = null;
		status.Text = "Updating " + game.Title + "…";
		Refresh();
		try
		{
			if (!auto)
			{
				bool flag = game.Official;
				if (flag)
				{
					flag = !(await SyncCatalog());
				}
				if (flag)
				{
					throw new IOException("Catalog unavailable.");
				}
				await Task.Run((Func<Task?>)game.Inspect);
			}
			if (!game.Available)
			{
				status.Text = game.Title + " is up to date.";
				return false;
			}
			if (!auto)
			{
				switch (game.Imported?.Kind)
				{
				case "Python":
				case "Vite":
				case ".NET":
					if (!settings.Trusted.Contains(game.Id))
					{
						game.NeedsReview = true;
						status.Text = "Review the build under Manage → Choose download.";
						return false;
					}
					break;
				}
			}
			Project project = await Task.Run(() => game.Upgrade());
			if ((object)game != project)
			{
				Project.All[Project.All.IndexOf(game)] = project;
				LoadArt(project);
				if (selected == game)
				{
					selected = project;
				}
			}
			status.Text = "Updated " + game.Title + "    •    Previous version retained.";
			return true;
		}
		catch (Exception ex)
		{
			game.Issue = ex.Message;
			status.Text = game.Title + "   •   " + ex.Message;
			return false;
		}
		finally
		{
			game.Updating = false;
			if (!closing)
			{
				Refresh();
			}
		}
	}
}
