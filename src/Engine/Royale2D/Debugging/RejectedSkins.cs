using Shared;

namespace Royale2D
{
    // Debug-only denylist of skins that shouldn't ship, toggled from the skins menu and saved in the skin workspace. The skin export
    // leaves them out, but Debug.showRejectedSkins loads them from the workspace
    public static class RejectedSkins
    {
        static readonly FilePath filePath = PathConstants.FromAppFolder("../../../../../../asset_workspaces/skin_workspace").AppendFile("rejected_skins.json");
        static HashSet<string>? names;

        static HashSet<string> GetNames()
        {
            names ??= filePath.Exists() ? new HashSet<string>(filePath.DeserializeJson<List<string>>()) : new HashSet<string>();
            return names;
        }

        public static int count => GetNames().Count;

        public static bool IsRejected(string skinName)
        {
            return GetNames().Contains(skinName);
        }

        public static void Toggle(string skinName)
        {
            HashSet<string> rejectedNames = GetNames();
            if (!rejectedNames.Remove(skinName))
            {
                rejectedNames.Add(skinName);
            }

            List<string> sortedNames = rejectedNames.ToList();
            sortedNames.Sort(string.CompareOrdinal);
            JsonHelpers.SerializeToJsonFile(filePath, sortedNames);
        }
    }
}
