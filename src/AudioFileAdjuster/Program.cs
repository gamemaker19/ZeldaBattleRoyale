using System.Diagnostics;
using SFML.Graphics;
using SFML.Window;

namespace AudioFileAdjuster;

public static class Program
{
    public static int cellWidth = 360;
    public static int cellHeight = 150;
    public static int loopRowHeight = 200;
    public static int cellSpacing = 8;
    public static int cellInnerPadding = 8;
    public static int scrollbarWidth = 12;
    public static int filterBoxWidth = 400;
    public static int exportButtonWidth = 220;
    public static int topButtonWidth = 160;
    public static float scrollSpeed = 60;

    public static int Main(string[] args)
    {
        if (args.Length > 0) return MusicExport.RunCommandLine(args);

        var window = new RenderWindow(new VideoMode(1280, 720), "AudioFileAdjuster");
        window.SetFramerateLimit(60);
        window.Closed += (_, _) => window.Close();
        window.Resized += (_, e) => window.SetView(new View(new FloatRect(0, 0, e.Width, e.Height)));
        WindowHelpers.Maximize(window);
        DrawHelpers.window = window;
        Input.Init(window);

        var configProblems = new List<string>();
        Config config = Config.Load(configProblems);
        if (configProblems.Count > 0) Popup.Show(string.Join('\n', configProblems), "OK");

        List<SoundEntry> sounds = config.loopFinderMode ? [] : FileHelpers.LoadSounds(config.soundFolders);
        List<MusicEntry>? musics = config.loopFinderMode ? FileHelpers.LoadMusic(config.loopMusicFolders, !config.skipAutoTrim) : [];
        if (musics == null)
        {
            window.Close();
            return 0;
        }
        List<SoundEntry> filteredSounds = sounds;
        List<MusicEntry> filteredMusics = musics;
        var filterBox = new TextBox { placeholder = "Filter..." };
        MusicExport? musicExport = null;
        Task<bool>? musicExportTask = null;

        while (window.IsOpen)
        {
            window.DispatchEvents();
            Input.Update();

            // The top and bottom bars are handled before the content so their clicks don't reach the cells scrolled under them
            float barHeight = GetBarHeight();
            float barWidth = window.Size.X - scrollbarWidth;
            var filterBoxRect = new FloatRect(cellSpacing, cellSpacing, filterBoxWidth, barHeight - cellSpacing);
            if (filterBox.Update(filterBoxRect))
            {
                filteredSounds = sounds.Where(sound => MatchesFilter(sound.displayName, filterBox.text)).ToList();
                filteredMusics = musics.Where(music => MatchesFilter(music.displayName, filterBox.text)).ToList();
            }
            Input.keyboardCaptured = filterBox.focused;

            var reloadButtonRect = new FloatRect(barWidth - cellSpacing - topButtonWidth, cellSpacing, topButtonWidth, barHeight - cellSpacing);
            var openConfigButtonRect = new FloatRect(reloadButtonRect.Left - cellSpacing - topButtonWidth, cellSpacing, topButtonWidth, barHeight - cellSpacing);
            if (Input.mouseClicked && openConfigButtonRect.Contains(Input.mousePos.X, Input.mousePos.Y))
            {
                Input.mouseClicked = false;
                Config.OpenInTextEditor();
            }
            if (Input.mouseClicked && reloadButtonRect.Contains(Input.mousePos.X, Input.mousePos.Y))
            {
                Input.mouseClicked = false;
                int unsavedCount = sounds.Count(sound => sound.IsDirty()) + musics.Count(music => music.IsDirty());
                if (musicExportTask != null)
                {
                    Popup.Show("Wait for the music export to finish before reloading.", "OK");
                }
                else if (unsavedCount == 0 || Popup.Show($"Reloading discards {unsavedCount} unexported changes.", "Reload", "Cancel") == 0)
                {
                    // Restarting the process is simpler than resetting every entry's audio and state in place
                    Process.Start(GetStartSelfInfo());
                    window.Close();
                    return 0;
                }
            }

            float bottomBarTop = window.Size.Y - barHeight;
            var exportButtonRect = new FloatRect(cellSpacing, bottomBarTop, exportButtonWidth, barHeight - cellSpacing);
            int dirtyCount = sounds.Count(sound => sound.IsDirty()) + musics.Count(music => music.IsDirty());
            if (dirtyCount > 0 && Input.mouseClicked && exportButtonRect.Contains(Input.mousePos.X, Input.mousePos.Y))
            {
                Input.mouseClicked = false;
                Export(sounds, musics);
                dirtyCount = sounds.Count(sound => sound.IsDirty()) + musics.Count(music => music.IsDirty());
            }

            var musicExportButtonRect = new FloatRect(cellSpacing * 2 + exportButtonWidth, bottomBarTop, exportButtonWidth, barHeight - cellSpacing);
            if (musicExportTask == null && Input.mouseClicked && musicExportButtonRect.Contains(Input.mousePos.X, Input.mousePos.Y))
            {
                Input.mouseClicked = false;
                // The export reads the settings from the names on disk
                if (dirtyCount > 0)
                {
                    Export(sounds, musics);
                    dirtyCount = sounds.Count(sound => sound.IsDirty()) + musics.Count(music => music.IsDirty());
                }
                MusicExport startedExport = new(null, _ => { });
                musicExport = startedExport;
                musicExportTask = Task.Run(startedExport.Run);
            }
            if (musicExportTask?.IsCompleted == true)
            {
                string report = musicExportTask.IsFaulted ? "Music export failed: " + musicExportTask.Exception!.InnerException!.Message : musicExport!.GetReport();
                musicExportTask = null;
                Popup.Show(report, "OK");
            }

            bool inBar = Input.mousePos.Y < barHeight || Input.mousePos.Y >= bottomBarTop;
            if (Input.mouseClicked && inBar && Input.mousePos.X < barWidth)
            {
                Input.mouseClicked = false;
            }

            Focus.Update();
            foreach (MusicEntry music in musics)
            {
                music.UpdateLoop();
            }

            window.Clear(DrawHelpers.backgroundColor);
            if (config.loopFinderMode) DrawMusicList(filteredMusics, window.Size.X, window.Size.Y);
            else DrawSoundGrid(filteredSounds, window.Size.X, window.Size.Y);
            DrawHelpers.DrawRect(0, 0, barWidth, barHeight, DrawHelpers.backgroundColor);
            filterBox.Draw(filterBoxRect);
            DrawHelpers.LabeledButton(openConfigButtonRect, "Open config");
            DrawHelpers.LabeledButton(reloadButtonRect, "Reload");
            DrawHelpers.DrawRect(0, bottomBarTop, barWidth, barHeight, DrawHelpers.backgroundColor);
            if (dirtyCount > 0) DrawHelpers.LabeledButton(exportButtonRect, $"Export {dirtyCount} changed");
            DrawHelpers.LabeledButton(musicExportButtonRect, musicExportTask != null ? $"Exporting {musicExport!.GetProgress()}" : "Export music");
            Input.EndFrame();
            window.Display();
        }
        return 0;
    }

    public static ProcessStartInfo GetStartSelfInfo()
    {
        string processPath = Environment.ProcessPath!;
        var startInfo = new ProcessStartInfo(processPath);
        // Run as "dotnet AudioFileAdjuster.dll" (i.e. dotnet run), the process is dotnet itself
        if (Path.GetFileNameWithoutExtension(processPath) == "dotnet") startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
        return startInfo;
    }

    static float GetBarHeight()
    {
        return cellSpacing + DrawHelpers.fontSize + cellInnerPadding * 2;
    }

    // Settings live in the file names, so exporting is just renaming the changed files
    static void Export(List<SoundEntry> sounds, List<MusicEntry> musics)
    {
        int renamedCount = 0;
        var errors = new List<string>();
        foreach (SoundEntry sound in sounds.Where(sound => sound.IsDirty()))
        {
            string? newPath = TryRename(sound.fullPath, sound.GetExportFileName(), errors);
            if (newPath == null) continue;
            sound.SetPath(newPath);
            renamedCount++;
        }
        foreach (MusicEntry music in musics.Where(music => music.IsDirty()))
        {
            string? newPath = TryRename(music.fullPath, music.GetExportFileName(), errors);
            if (newPath == null) continue;
            music.OnExported(newPath);
            renamedCount++;
        }

        string message = $"Exported: renamed {renamedCount} files.";
        if (errors.Count > 0) message += $"\n\n{errors.Count} failed:\n" + string.Join('\n', errors);
        Popup.Show(message, "OK");
    }

    static string? TryRename(string path, string newFileName, List<string> errors)
    {
        string newPath = Path.Combine(Path.GetDirectoryName(path)!, newFileName);
        try
        {
            File.Move(path, newPath);
            return newPath;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            errors.Add($"  {Path.GetFileName(path)} -> {newFileName}: {e.Message}");
            return null;
        }
    }

    static bool MatchesFilter(string name, string filter)
    {
        return name.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    static void DrawSoundGrid(List<SoundEntry> sounds, float windowWidth, float windowHeight)
    {
        int columns = Math.Max(1, (int)((windowWidth - scrollbarWidth - cellSpacing) / (cellWidth + cellSpacing)));
        int rows = (sounds.Count + columns - 1) / columns;
        float top = GetBarHeight();
        float contentHeight = top + rows * (cellHeight + cellSpacing) + cellSpacing + GetBarHeight();
        Scrollbar.Update(contentHeight, windowWidth, windowHeight);

        for (int i = 0; i < sounds.Count; i++)
        {
            float x = cellSpacing + (i % columns) * (cellWidth + cellSpacing);
            float y = top + cellSpacing + (i / columns) * (cellHeight + cellSpacing) - Scrollbar.scrollY;
            if (y + cellHeight < 0 || y > windowHeight) continue;
            sounds[i].Draw(x, y, cellWidth, cellHeight);
        }

        Scrollbar.Draw(contentHeight, windowWidth, windowHeight);
    }

    static void DrawMusicList(List<MusicEntry> musics, float windowWidth, float windowHeight)
    {
        float top = GetBarHeight();
        float contentHeight = top + musics.Count * (loopRowHeight + cellSpacing) + cellSpacing + GetBarHeight();
        Scrollbar.Update(contentHeight, windowWidth, windowHeight);

        float rowWidth = windowWidth - scrollbarWidth - cellSpacing * 2;
        for (int i = 0; i < musics.Count; i++)
        {
            float y = top + cellSpacing + i * (loopRowHeight + cellSpacing) - Scrollbar.scrollY;
            if (y + loopRowHeight < 0 || y > windowHeight) continue;
            musics[i].Draw(cellSpacing, y, rowWidth, loopRowHeight);
        }

        Scrollbar.Draw(contentHeight, windowWidth, windowHeight);
    }
}
