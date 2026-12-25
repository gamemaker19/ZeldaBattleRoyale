using Shared;

// Decodes encoded export files (<file>.bin, see Shared/ExportedFile.cs) so they can be read. A JSON file is printed to stdout. A folder is
// decoded into a new folder, keeping its layout, with plain files copied as is
if (args.Length == 0 || args.Length > 2)
{
    Console.Error.WriteLine("Usage: <full path to an encoded .json.bin file>");
    Console.Error.WriteLine("       <full path to an export folder> <full path to a new folder to decode it into>");
    return 1;
}

foreach (string arg in args)
{
    if (!Path.IsPathFullyQualified(arg))
    {
        Console.Error.WriteLine($"Use a full path, not \"{arg}\"");
        return 1;
    }
}

if (args.Length == 1)
{
    FilePath filePath = new(args[0]);
    if (!filePath.Exists() || !filePath.fullPath.EndsWith(".json" + ExportedFile.EncodedExtension, StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine($"Not an existing .json{ExportedFile.EncodedExtension} file: {filePath.fullPath}. To decode images, decode the whole folder");
        return 1;
    }
    Console.Out.Write(ExportedFile.ReadAllText(new FilePath(filePath.fullPath[..^ExportedFile.EncodedExtension.Length])));
    return 0;
}

FolderPath sourceFolder = new(args[0]);
FolderPath outputFolder = new(args[1]);
if (!sourceFolder.Exists())
{
    Console.Error.WriteLine($"Folder not found: {sourceFolder.fullPath}");
    return 1;
}
// Refused rather than overwritten, so a wrong path can't clobber anything
if (outputFolder.Exists())
{
    Console.Error.WriteLine($"Output folder already exists, pick a new one: {outputFolder.fullPath}");
    return 1;
}
if (sourceFolder.Overlaps(outputFolder))
{
    Console.Error.WriteLine("The output folder can't be inside the folder being decoded, or contain it");
    return 1;
}

int decodedCount = 0;
foreach (FilePath filePath in sourceFolder.GetFiles(true))
{
    string relativePath = filePath.GetRelativeFilePath(sourceFolder).fullPath;
    byte[] bytes = filePath.ReadAllBytes();
    // Other .bin files (i.e. a skin's generated.bin) aren't exports, so they're copied as is
    if (relativePath.EndsWith(ExportedFile.EncodedExtension, StringComparison.OrdinalIgnoreCase) && ExportedFile.IsEncoded(bytes))
    {
        new FilePath(outputFolder.fullPath + "/" + relativePath[..^ExportedFile.EncodedExtension.Length]).WriteAllBytes(ExportedFile.Decode(bytes));
        decodedCount++;
    }
    else
    {
        new FilePath(outputFolder.fullPath + "/" + relativePath).WriteAllBytes(bytes);
    }
}
Console.WriteLine($"Decoded {decodedCount} files into {outputFolder.fullPath}");
return 0;
