using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Shared;

// Checksums gameplay-relevant workspace text files (by their plain paths, see ExportedFile), so online players and replays can confirm they have identical data before a desync can happen
public static class WorkspaceChecksum
{
    // Carriage returns are skipped so CRLF and LF checkouts of the same text files produce the same checksum
    public static string Compute(FolderPath baseFolderPath, List<FilePath> textFilePaths)
    {
        return Compute(textFilePaths.Select(filePath => (filePath.GetRelativeFilePath(baseFolderPath).fullPath, filePath)).ToList());
    }

    // For files gathered from several folders. Each relative path is what identifies the file in the checksum, so the same files give the same checksum wherever they're stored
    public static string Compute(List<(string relativePath, FilePath filePath)> textFiles)
    {
        List<(string relativePath, FilePath filePath)> sortedFiles = new(textFiles);
        sortedFiles.Sort((a, b) => string.CompareOrdinal(a.relativePath, b.relativePath));

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach ((string relativePath, FilePath filePath) in sortedFiles)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(relativePath));
            hash.AppendData([0]);

            // Decoded, so a plain file and its encoded export (see ExportedFile) have the same checksum
            byte[] bytes = ExportedFile.ReadAllBytes(filePath);
            int start = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] != '\r') continue;
                hash.AppendData(bytes, start, i - start);
                start = i + 1;
            }
            hash.AppendData(bytes, start, bytes.Length - start);
            hash.AppendData([0]);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
