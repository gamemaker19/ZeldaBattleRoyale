using Editor;
using Shared;

namespace MapEditor;

// Entrances link by name: each one should have exactly one match, in any section.
// Created on demand rather than kept in sync as entrances change
public class EntranceLinkData
{
    List<(string name, string sectionName)> entrances;

    public EntranceLinkData(IEnumerable<(string name, string sectionName)> entrances)
    {
        this.entrances = entrances.ToList();
    }

    public static EntranceLinkData FromModels(IEnumerable<MapSectionModel> mapSections)
    {
        return new(mapSections.SelectMany(s => s.instances.Where(i => i.entranceData != null).Select(i => (i.name, s.name))));
    }

    public string? GetLinkedSectionName(string entranceName, string sectionName)
    {
        foreach ((string name, string otherSectionName) in entrances)
        {
            if (name == entranceName && otherSectionName != sectionName) return otherSectionName;
        }
        return null;
    }

    public bool Validate()
    {
        string? error = GetEntranceErrors().FirstOrDefault();
        if (error != null)
        {
            Prompt.ShowSelectableError(error);
            return false;
        }
        return true;
    }

    public List<string> GetEntranceErrors()
    {
        List<string> errors = [];
        foreach (var group in entrances.GroupBy(entrance => entrance.name))
        {
            if (group.Count() == 1)
            {
                errors.Add($"Entrance '{group.Key}' in section '{group.First().sectionName}' is missing a matching entrance.");
            }
            else if (group.Count() > 2)
            {
                string allEntrances = string.Join("\n", group.Select(entrance => $"One in section '{entrance.sectionName}'"));
                errors.Add($"Entrance '{group.Key}' has more than two occurrances:\n{allEntrances}");
            }
        }
        return errors;
    }
}
