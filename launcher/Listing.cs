using System.Text.Json.Serialization;

// One game in Discover, as written in catalog.json. It says which game to recommend, not which version:
// the newest version is always looked up in the game's own GitHub repository.
internal record Listing(string Id, string Title, string Kind, string Info, string Entry, string Owner = "AliformD")
{
	public string Repository => Owner + "/" + Id;

	// The newest release found by the last check. Null until a check has worked.
	[JsonIgnore]
	public Download? Newest { get; init; }

	// Why the game can't be installed right now, such as a repository with no release.
	[JsonIgnore]
	public string? Problem { get; init; }

	[JsonIgnore]
	public string Status => Newest?.Version ?? (Problem == null ? "Newest version" : "Coming soon");
}
