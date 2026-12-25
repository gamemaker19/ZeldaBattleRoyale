namespace Shared;

public static class PathConstants
{
    public const string DocumentsFolderName = Versions.GameName;
    public const string OptionsFileName = "options.txt";

    // Where debug output (logs, screenshots, exported images, etc) is written. Currently the desktop
    public static readonly FolderPath debugFolderPath = new(GetDesktopRawFolderPath());

    // Where profiler captures (.diagsession) and their analyzer reports go
    public static readonly FolderPath diagsessionsFolderPath = debugFolderPath.AppendFolder("diagsessions");

    public static readonly FolderPath appFolderPath = new(AppContext.BaseDirectory);

    // Set to true to keep the dev tools' configs (Debug builds of the editors, and AudioFileAdjuster) on the desktop instead of next to each tool
    static readonly bool saveDevConfigsOnDesktop = false;
    public static readonly FolderPath devConfigFolderPath = saveDevConfigsOnDesktop ? debugFolderPath : appFolderPath;

    // Resolves a path relative to the application folder. Use this instead of a bare relative path, which resolves against the
    // working directory and so depends on how the program was launched (i.e. "../../assets" from a shallow one landed in C:/assets)
    public static FolderPath FromAppFolder(string relativePath)
    {
        return new FolderPath(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relativePath)));
    }

    // The game's folder in the user's documents, whether or not it exists yet. Null if the system has no documents folder
    public static readonly FolderPath? documentsFolderPath = GetDocumentsFolderPath();

    // Where release output (settings, controls, release/crash logs, etc) is written. documentsFolderPath if that folder exists (on Mac, if Documents
    // access was granted), the application folder otherwise
    public static FolderPath gameOutputFolderPath { get; private set; }

    // False on a fresh install until the player picks whether to save in documents. Anything written before then goes to the application folder
    public static bool isGameOutputFolderChosen { get; private set; } = true;

    static PathConstants()
    {
        gameOutputFolderPath = appFolderPath;
#if !DEBUG
        // Mac asks the player for Documents access itself (on first access, even just checking for the folder), so there's no
        // save location menu: Documents is used if access was granted, the application folder otherwise
        if (OperatingSystem.IsMacOS())
        {
            TryUseDocumentsFolder();
            return;
        }

        if (documentsFolderPath?.Exists() == true)
        {
            gameOutputFolderPath = documentsFolderPath;
            return;
        }

        isGameOutputFolderChosen = documentsFolderPath == null || appFolderPath.AppendFile(OptionsFileName).Exists();
#endif
    }

    public static void ChooseGameOutputFolder(bool useDocuments)
    {
        if (useDocuments)
        {
            TryUseDocumentsFolder();
        }

        isGameOutputFolderChosen = true;
    }

    static void TryUseDocumentsFolder()
    {
        if (documentsFolderPath == null) return;

        try
        {
            documentsFolderPath.CreateIfNotExists();
            gameOutputFolderPath = documentsFolderPath;
        }
        catch
        {
            // Also where a Mac player who denied Documents access ends up
            Logger.LogRelease("Could not create the documents directory, using the application folder instead");
        }
    }

    static FolderPath? GetDocumentsFolderPath()
    {
        try
        {
            // .NET's MyDocuments folder is the home directory on Mac, so build ~/Documents explicitly
            string documentsPath = OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents")
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(documentsPath))
            {
                return null;
            }

            return new FolderPath(documentsPath).AppendFolder(DocumentsFolderName);
        }
        catch
        {
            return null;
        }
    }

    static string GetDesktopRawFolderPath()
    {
        try
        {
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrEmpty(desktopPath))
            {
                return desktopPath;
            }
        }
        catch
        {
            // Fall through to the application folder below
        }

        return AppContext.BaseDirectory;
    }
}
