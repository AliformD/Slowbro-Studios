using System;

internal record BuildNotes(DateTimeOffset When, string Event, string Source, string Body)
{
	public string Label => Event + "   •   " + When.ToLocalTime().ToString("MMM d, yyyy  ·  h:mm tt");
}
