using System.IO.Compression;
using System.Xml.Linq;

namespace DiagsessionCommon;

// Resolved contents of a diagsession input: the .etl trace(s) to analyze, plus a human-readable
// description of what resources the capture contains (for the report header).
public class DiagsessionContents(List<string> etlFiles, List<string> resourceDescriptions)
{
    public List<string> etlFiles = etlFiles;
    public List<string> resourceDescriptions = resourceDescriptions;
}

public static class DiagsessionLocator
{
    static readonly XNamespace MetadataNamespace = "urn:diagnosticshub-package-metadata-2-1";

    // Accepts a path to a .diagsession file (zip), an already-extracted diagsession folder, or a
    // direct .etl file, and resolves it down to the .etl file(s) to analyze.
    public static DiagsessionContents Resolve(string inputPath)
    {
        if (File.Exists(inputPath) && inputPath.EndsWith(".etl", StringComparison.OrdinalIgnoreCase))
        {
            return new DiagsessionContents([inputPath], []);
        }

        string root;
        if (Directory.Exists(inputPath))
        {
            root = inputPath;
        }
        else if (File.Exists(inputPath))
        {
            root = ExtractToTempDir(inputPath);
        }
        else
        {
            throw new FileNotFoundException($"Input path not found: {inputPath}");
        }

        List<string> etlFiles = Directory.GetFiles(root, "*.etl", SearchOption.AllDirectories).ToList();
        List<string> resourceDescriptions = DescribeResources(root);
        return new DiagsessionContents(etlFiles, resourceDescriptions);
    }

    static string ExtractToTempDir(string diagsessionPath)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "Diagsession_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        ZipFile.ExtractToDirectory(diagsessionPath, tempRoot);
        return tempRoot;
    }

    // Diagsession packages hold a metadata.xml listing what resources (ETL trace, counters file,
    // symbol cache, etc) were captured. Surfacing this gives the report header useful context on
    // what kind of profiling data is actually present.
    static List<string> DescribeResources(string root)
    {
        List<string> lines = [];
        string metadataPath = Path.Combine(root, "metadata.xml");
        if (!File.Exists(metadataPath))
        {
            return lines;
        }

        XDocument doc = XDocument.Load(metadataPath);
        foreach (XElement resource in doc.Descendants(MetadataNamespace + "Resource"))
        {
            string? type = resource.Attribute("Type")?.Value;
            string? name = resource.Attribute("Name")?.Value;
            if (type == null)
            {
                continue;
            }

            string shortType = type.Contains('.') ? type[(type.LastIndexOf('.') + 1)..] : type;
            lines.Add($"{shortType}: {name}");
        }

        return lines;
    }
}
