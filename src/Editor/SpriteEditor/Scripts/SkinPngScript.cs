using Editor;
using Shared;
using SkinConversion;
using System.IO;

namespace SpriteEditor;

public partial class State
{
    [Script("zpng", "Extract the ALTTPR skin PNG from a .zspr to the desktop's skin_pngs folder. Pass f to pick a folder and extract every .zspr in it (subfolders included)", "Skins")]
    public void ExtractSkinPngScript(string[] args)
    {
        bool pickFolder = args.Length > 0 && args[0] == "f";
        List<FilePath> zsprPaths;
        if (pickFolder)
        {
            string folder = Prompt.SelectFolder("Pick a folder of .zspr skins", "");
            if (folder == "") return;
            zsprPaths = FolderPath.New(folder).GetFiles(true, ".zspr");
        }
        else
        {
            string file = Prompt.SelectFile("Pick a .zspr skin", "", "zspr");
            if (file == "") return;
            zsprPaths = [new FilePath(file)];
        }

        if (zsprPaths.Count == 0)
        {
            Prompt.ShowError("No .zspr files in that folder.");
            return;
        }

        FolderPath outputFolder = PathConstants.debugFolderPath.AppendFolder("skin_pngs");
        outputFolder.CreateIfNotExists();

        HashSet<string> usedNames = new(StringComparer.OrdinalIgnoreCase);
        List<string> errors = [];
        foreach (FilePath zsprPath in zsprPaths)
        {
            // Skin folders always hold a skin.zspr, so name those after the folder
            string name = zsprPath.fileNameNoExt.Equals("skin", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileName(Path.GetDirectoryName(zsprPath.fullPath)) ?? zsprPath.fileNameNoExt
                : zsprPath.fileNameNoExt;
            string uniqueName = name;
            for (int i = 2; !usedNames.Add(uniqueName); i++) uniqueName = $"{name}_{i}";

            try
            {
                SavePng(new ZSprite(zsprPath.ReadAllBytes()).ToAlttprPng(), outputFolder.AppendFile(uniqueName, "png"));
            }
            catch (Exception e)
            {
                errors.Add($"{zsprPath.fullPath}: {e.Message}");
            }
        }

        string message = $"Extracted {zsprPaths.Count - errors.Count} of {zsprPaths.Count} skin PNGs to:\n{outputFolder.fullPath}";
        if (errors.Count > 0) message += "\n\nFailed:\n" + string.Join("\n", errors);
        Prompt.ShowScrollableMessage(message);
        Prompt.OpenFolderInExplorer(outputFolder.fullPath);
    }
}
