using Microsoft.Win32;
using Shared;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Editor;

public static class Prompt
{
    // Set when the editor runs unattended (i.e. an automated export), so prompts are logged here instead of blocking. Questions answer No
    public static FilePath? unattendedLogFile;

    public static void LogUnattended(string title, string message)
    {
        unattendedLogFile?.AppendAllText($"[{title}] {message}\n");
    }

    static bool LogIfUnattended(string title, string message)
    {
        if (unattendedLogFile == null) return false;
        LogUnattended(title, message);
        return true;
    }

    // Without a usable path, release builds start in the program folder
    static string GetInitialDirectory(string initialDirectory)
    {
        if (!Path.Exists(initialDirectory) || initialDirectory.StartsWith("."))
        {
#if DEBUG
            initialDirectory = "";
#else
            initialDirectory = PathConstants.appFolderPath.fullPath;
#endif
        }
        return initialDirectory.Replace("/", "\\");
    }

    public static string SelectFile(string title, string initialDirectory, string fileExtensionFilter)
    {
        if (LogIfUnattended("Select file", title)) return "";
        initialDirectory = GetInitialDirectory(initialDirectory);

        var fileDialog = new OpenFileDialog
        {
            Title = title,
            InitialDirectory = initialDirectory,
            Filter = $"{fileExtensionFilter.ToUpperInvariant()} files (*.{fileExtensionFilter})|*.{fileExtensionFilter}|All files (*.*)|*.*"
        };

        if (fileDialog.ShowDialog() == true)
        {
            string fileName = fileDialog.FileName;
            return fileName;
        }

        return "";
    }

    public static string SelectFolder(string title, string initialDirectory)
    {
        if (LogIfUnattended("Select folder", title)) return "";
        initialDirectory = GetInitialDirectory(initialDirectory);

        var folderDialog = new OpenFolderDialog
        {
            Title = title,
            InitialDirectory = initialDirectory
        };

        if (folderDialog.ShowDialog() == true)
        {
            var folderName = folderDialog.FolderName;
            return folderName;
        }

        return "";
    }

    public static void OpenFolderInExplorer(string folderPath)
    {
        if (!string.IsNullOrEmpty(folderPath) && System.IO.Directory.Exists(folderPath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = folderPath,
                UseShellExecute = true, // Ensures Explorer is used
                Verb = "open" // Optional, explicitly specifies the action
            });
        }
        else
        {
            ShowError("The folder path does not exist.");
        }
    }

    public static void OpenFileInImageEditor(FilePath filePath)
    {
        if (!filePath.Exists())
        {
            ShowError("The file does not exist: " + filePath.fullPath);
            return;
        }

        // The "edit" verb is what Explorer's right click > Edit uses (Paint for pngs by default), but it isn't always registered
        try
        {
            Process.Start(new ProcessStartInfo { FileName = filePath.fullPath, UseShellExecute = true, Verb = "edit" });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = filePath.fullPath, UseShellExecute = true, Verb = "open" });
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                ShowError("Couldn't open " + filePath.fullPath + ": " + ex.Message);
            }
        }
    }

    public static void ShowMessage(string message, string title = "Attention")
    {
        if (LogIfUnattended(title, message)) return;
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public static void ShowScrollableMessage(string message, string title = "Attention")
    {
        if (LogIfUnattended(title, message)) return;
        Window window = new()
        {
            Title = title,
            Width = 700,
            Height = 500,
            MinWidth = 450,
            MinHeight = 300,
        };

        TextBox textBox = new()
        {
            TextWrapping = TextWrapping.NoWrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
        };

        ShowTextWindow(window, textBox, message);
    }

    // Like ShowError/ShowWarning, but the text can be selected and copied, i.e. grid coords or section names to paste into scripts
    public static string ShowSelectableError(string error, string title = "Error")
    {
        ShowSelectableText(error, title);
        return error;
    }

    public static void ShowSelectableWarning(string message, string title = "Warning")
    {
        ShowSelectableText(message, title);
    }

    static void ShowSelectableText(string message, string title)
    {
        if (LogIfUnattended(title, message)) return;
        Window window = new()
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 300,
            MaxWidth = 700,
            MaxHeight = 600,
        };

        TextBox textBox = new()
        {
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
        };

        ShowTextWindow(window, textBox, message);
    }

    static void ShowTextWindow(Window window, TextBox textBox, string message)
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.Owner = Application.Current?.MainWindow;
        window.WindowStyle = WindowStyle.SingleBorderWindow;
        window.ResizeMode = ResizeMode.CanResize;

        textBox.Text = message;
        textBox.IsReadOnly = true;
        textBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        textBox.Margin = new Thickness(0, 0, 0, 10);

        DockPanel dockPanel = new()
        {
            Margin = new Thickness(10),
        };

        Button closeButton = new()
        {
            Content = "Close",
            Width = 75,
            Padding = new Thickness(10, 5, 10, 5),
            HorizontalAlignment = HorizontalAlignment.Right,
            IsDefault = true,
            IsCancel = true,
        };
        closeButton.Click += (sender, args) => window.Close();

        DockPanel.SetDock(closeButton, Dock.Bottom);
        dockPanel.Children.Add(closeButton);
        dockPanel.Children.Add(textBox);

        window.Content = dockPanel;
        window.ShowDialog();
    }

    public static void ShowWarning(string message, string title = "Warning")
    {
        if (LogIfUnattended(title, message)) return;
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public static string ShowError(string error, string title = "Error")
    {
        if (LogIfUnattended(title, error)) return error;
        MessageBox.Show(error, title, MessageBoxButton.OK, MessageBoxImage.Error);
        return error;
    }

    public static MessageBoxResult ShowYesNoQuestion(string message, string title, MessageBoxResult defaultSelection = MessageBoxResult.Yes)
    {
        if (LogIfUnattended(title, message + "\n(answered No)")) return MessageBoxResult.No;
        return MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, defaultSelection);
    }

    public static MessageBoxResult ShowExitConfirmPrompt()
    {
        return ShowYesNoQuestion("You have unsaved changes. Are you sure you want to exit?", "Attention: unsaved changes", MessageBoxResult.No);
    }
}
