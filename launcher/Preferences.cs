using System.Collections.Generic;

internal class Preferences
{
	public bool Check { get; set; } = true;

	public bool Automatic { get; set; }

	public HashSet<string> Trusted { get; set; } = new HashSet<string>();

	public List<Shortcut> Links { get; set; } = new List<Shortcut>();

	public Dictionary<string, string> Seen { get; set; } = new Dictionary<string, string>();

	public string Last { get; set; } = "";
}
