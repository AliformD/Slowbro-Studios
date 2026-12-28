internal record Download(string Repository, string Version, string Token, string Asset, string Location, string Notes)
{
	public bool Source => Asset == "";

	public string Label
	{
		get
		{
			if (!Source)
			{
				return Version + "  •  " + Asset;
			}
			return "Default branch  •  " + Version;
		}
	}
}
