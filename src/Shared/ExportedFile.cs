using System.IO;
using System.IO.Compression;
using System.Text;

namespace Shared;

// Sprite and map exports store their JSON and PNG files encoded as <file>.bin (i.e. foo.json.bin), so players mod the workspaces instead
// of hand editing exports, which would break netcode and replays. Code that reads exported files goes through here with the plain path
// (i.e. foo.json), and gets the .bin if there is one, else the plain file. Not real security, only a deterrent: the format is in this file.
// To read an export yourself, use the ExportDecoder tool in src/ExportDecoder
public static class ExportedFile
{
    public const string EncodedExtension = ".bin";
    // Only these are encoded. Other files in an export (i.e. music, sentinels) stay plain
    static readonly string[] EncodedFileExtensions = ["json", "png"];
    static readonly byte[] Magic = "ZBRX"u8.ToArray();
    const byte FormatVersion = 1;
    static readonly byte[] Key = "Royale2D export, edit the workspace instead"u8.ToArray();

    public static FilePath GetEncodedPath(FilePath plainPath) => new FilePath(plainPath.fullPath + EncodedExtension);

    public static bool Exists(FilePath plainPath) => GetEncodedPath(plainPath).Exists() || plainPath.Exists();

    public static byte[] ReadAllBytes(FilePath plainPath)
    {
        FilePath encodedPath = GetEncodedPath(plainPath);
        if (!encodedPath.Exists()) return plainPath.ReadAllBytes();
        try
        {
            return Decode(encodedPath.ReadAllBytes());
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException($"{encodedPath.fullPath} is corrupt: {e.Message}", e);
        }
    }

    public static string ReadAllText(FilePath plainPath)
    {
        byte[] bytes = ReadAllBytes(plainPath);
        // Skips a UTF-8 BOM like File.ReadAllText does
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    public static T DeserializeJson<T>(FilePath plainPath) => JsonHelpers.DeserializeJson<T>(ReadAllText(plainPath));

    // The plain paths (i.e. foo.json) of every file in the folder with one of the extensions, whether it's stored plain or encoded
    public static List<FilePath> GetFiles(FolderPath folder, bool recursive, params string[] extensions)
    {
        List<FilePath> files = [];
        HashSet<string> fullPaths = [];
        foreach (FilePath filePath in folder.GetFiles(recursive))
        {
            string plainFullPath = filePath.fullPath;
            if (plainFullPath.EndsWith(EncodedExtension, StringComparison.OrdinalIgnoreCase))
            {
                plainFullPath = plainFullPath[..^EncodedExtension.Length];
                if (!HasExtension(plainFullPath, EncodedFileExtensions)) continue;
            }
            if (HasExtension(plainFullPath, extensions) && fullPaths.Add(plainFullPath)) files.Add(new FilePath(plainFullPath));
        }
        return files;
    }

    static bool HasExtension(string fullPath, string[] extensions)
    {
        return extensions.Any(extension => fullPath.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase));
    }

    // Replaces each plain JSON and PNG file an export just wrote in this folder (and its subfolders) with its .bin. Only call it on folders
    // the export owns or wrote into, since it deletes the plain files
    public static void EncodeFolderInPlace(FolderPath folder)
    {
        if (!folder.Exists()) return;
        foreach (FilePath filePath in folder.GetFiles(true, EncodedFileExtensions))
        {
            EncodeInPlace(filePath);
        }
    }

    // The .bin is written before the plain file is deleted, so a crash in between leaves both, and the .bin wins
    public static void EncodeInPlace(FilePath plainPath)
    {
        if (!plainPath.Exists()) return;
        GetEncodedPath(plainPath).WriteAllBytes(Encode(plainPath.ReadAllBytes()));
        plainPath.Delete();
    }

    public static byte[] Encode(byte[] bytes)
    {
        using MemoryStream stream = new();
        stream.Write(Magic);
        stream.WriteByte(FormatVersion);
        using (MemoryStream compressed = new())
        {
            using (DeflateStream deflateStream = new(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflateStream.Write(bytes);
            }
            byte[] payload = compressed.ToArray();
            Scramble(payload);
            stream.Write(payload);
        }
        return stream.ToArray();
    }

    public static bool IsEncoded(byte[] bytes) => bytes.Length > Magic.Length && bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic);

    public static byte[] Decode(byte[] encoded)
    {
        if (!IsEncoded(encoded))
        {
            throw new InvalidDataException("it isn't an encoded export file");
        }
        if (encoded[Magic.Length] != FormatVersion)
        {
            throw new InvalidDataException($"it's export format version {encoded[Magic.Length]}, but this version of the game reads version {FormatVersion}");
        }

        byte[] payload = encoded[(Magic.Length + 1)..];
        Scramble(payload);
        using MemoryStream compressed = new(payload);
        using DeflateStream deflateStream = new(compressed, CompressionMode.Decompress);
        using MemoryStream decoded = new();
        deflateStream.CopyTo(decoded);
        return decoded.ToArray();
    }

    // XOR with a repeating key, so it's its own inverse
    static void Scramble(byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] ^= Key[i % Key.Length];
        }
    }
}
