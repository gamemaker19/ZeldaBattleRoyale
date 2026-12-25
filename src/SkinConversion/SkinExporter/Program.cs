using SkinExporter;

// Exports asset_workspaces/skin_workspace into assets/skins. Takes no arguments, since both paths are fixed
if (args.Length == 3 && args[0] == SkinExport.EncodeVoiceArg) return SkinExport.EncodeVoice(args[1], args[2]);
if (args.Length > 0)
{
    Console.Error.WriteLine("Usage: SkinExporter (no arguments). Exports asset_workspaces/skin_workspace into assets/skins");
    return 1;
}

var export = new SkinExport();
bool success = export.Run();
foreach (string error in export.errors)
{
    Console.Error.WriteLine("Error: " + error);
}
return success ? 0 : 1;
