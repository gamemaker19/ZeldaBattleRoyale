#pragma warning disable CS8618
namespace Editor;

public class LaunchArgs
{
    public const string NewWorkspaceArg = "nw";
    public const string OpenWorkspaceArg = "ow";
    // workspace=<path> opens that workspace instead of the saved one
    public const string WorkspaceArgPrefix = "workspace=";
    // export=<path> exports the workspace there and exits, logging prompts to exportlog=<path> instead of showing them. Both are full paths
    public const string ExportArgPrefix = "export=";
    public const string ExportLogArgPrefix = "exportlog=";

    private static string[] startupArgs;

    public static void Init(string[] startupArgs)
    {
        LaunchArgs.startupArgs = startupArgs;
    }

    public static bool Contains(string arg)
    {
        return startupArgs.Contains(arg);
    }

    public static string? GetValue(string argPrefix)
    {
        string? arg = startupArgs.FirstOrDefault(a => a.StartsWith(argPrefix, StringComparison.OrdinalIgnoreCase));
        return arg?.Substring(argPrefix.Length);
    }

    public static string GetBundledArgs(params string[] args)
    {
        return string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
    }
}
