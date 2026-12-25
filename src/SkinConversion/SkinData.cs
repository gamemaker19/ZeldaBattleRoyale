namespace SkinConversion;

using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Shared;

// The files in data/ that every project including SkinConversion embeds (see SkinConversion.projitems)
public static class SkinData
{
    public const string RomAnimationDataFileName = "rom_animation_data.json";
    public const string SpriteTrimDataFileName = "sprite_trim_data.json";
    public const string BaseLinkSkinFileName = "base_link_skin.png";

    public static byte[] ReadEmbeddedFile(string fileName)
    {
        // A shared project compiles into each project that includes it, so the resources are in this same assembly
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("skin_data/" + fileName)
            ?? throw new Exception($"Skin data {fileName} is not embedded in the exe");
        using MemoryStream memoryStream = new();
        stream.CopyTo(memoryStream);
        return memoryStream.ToArray();
    }

    // dataHash identifies the link frame data, so cached conversions can tell when it changes
    public static SkinConverter CreateConverter(out string dataHash)
    {
        byte[] romAnimationData = ReadEmbeddedFile(RomAnimationDataFileName);
        byte[] spriteTrimData = ReadEmbeddedFile(SpriteTrimDataFileName);
        dataHash = Convert.ToHexString(SHA256.HashData([.. romAnimationData, .. spriteTrimData]));
        return new SkinConverter(
            RomData.ParseRomSprites(System.Text.Encoding.UTF8.GetString(romAnimationData)),
            JsonHelpers.DeserializeJson<Dictionary<string, SpriteTrimData>>(System.Text.Encoding.UTF8.GetString(spriteTrimData)));
    }
}
