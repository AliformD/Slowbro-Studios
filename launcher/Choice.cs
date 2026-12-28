internal record Choice(string Kind, string File)
{
	public bool Build
	{
		get
		{
			string kind = Kind;
			return kind == "Vite" || kind == "Python" || kind == ".NET";
		}
	}

	public override string ToString()
	{
		return Kind + "   /   " + File;
	}
}
