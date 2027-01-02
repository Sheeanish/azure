namespace Azure.Infrastructure;

/// <summary>Where Azure keeps its local data. Set AZURE_DATA_DIR to use another folder, for example in tests.</summary>
public sealed record AppPaths(string Root)
{
    public const string OverrideVariable = "AZURE_DATA_DIR";

    /// <summary>Owned by the browser engine. Azure never reads or copies the files in it.</summary>
    public string BrowserData => Path.Combine(Root, "BrowserData");

    public string Database => Path.Combine(Root, "workspace.db");

    public string Logs => Path.Combine(Root, "Logs");

    public static AppPaths Resolve()
    {
        var overridden = Environment.GetEnvironmentVariable(OverrideVariable);
        var root = string.IsNullOrWhiteSpace(overridden)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AzureWorkspace")
            : Path.GetFullPath(overridden);
        Directory.CreateDirectory(root);
        return new AppPaths(root);
    }
}
