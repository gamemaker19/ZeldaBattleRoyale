using Shared;

namespace Royale2D
{
    // Temporary hot reloadable values for whatever is being polished right now, read from <field name>.json next to this file.
    // Each field and its class only live until the values are burned into code. Empty when nothing is being polished. See polish_mode.md
    public class PolishData
    {
        public static PolishData main = new();

        static PolishData Load()
        {
            return new PolishData
            {
            };
        }

        public static void Init()
        {
            main = Load();
        }

        public static void Reload()
        {
            try
            {
                main = Load();
            }
            catch (Exception e)
            {
                // Keeps the last good values, so a typo mid-edit doesn't crash the game
                Logger.Log($"Polish data didn't reload, keeping the old values: {e.Message}");
            }
        }

        // For PolishTweaker, which looks fields up by name
        public static object GetData(string fieldName)
        {
            return typeof(PolishData).GetField(fieldName)?.GetValue(main)
                ?? throw new ArgumentException($"PolishData has no field {fieldName}");
        }

#if DEBUG
        // Rewrites the whole JSON, which reformats it
        public static void Save(string fieldName)
        {
            JsonHelpers.SerializeToJsonFile(GetFilePath(fieldName), GetData(fieldName));
        }

        static FilePath GetFilePath(string fieldName)
        {
            return PathConstants.FromAppFolder("../../../Debugging").AppendFile(fieldName + ".json");
        }
#endif

        static T LoadJson<T>(string fieldName)
        {
#if DEBUG
            FilePath filePath = GetFilePath(fieldName);
            if (!filePath.Exists()) throw new Exception($"{filePath.fullPath} is missing. Recreate it, or burn in and remove PolishData.{fieldName}");
            return JsonHelpers.DeserializeJsonFile<T>(filePath);
#else
            throw new Exception($"PolishData.{fieldName} must be burned into code before a release build");
#endif
        }
    }
}
