namespace Shared
{
    // The approach for versions ignores the version of the actual C#/.NET csproj, assembly, and such intentionally. These are buried away, hidden, and awkward to interact with.
    // Instead, versions are defined in this shared file as consts for consolidation/ease of access, and are custom-tailored to the unique needs of a multiplayer game-dev ecosystem.
    // documentation/versioning.md lists every version in the project and when to bump it
    public static class Versions
    {
        // Unique identifier for the game, useful for delineating between forks, special debug/insider testing versions, etc.
        // This "namespaces" the game for things like maps, netcode match, and replay compatibility.
        // If forking the code into your own repo/mod/edition, I suggest changing this to something likely to be unique
        public const string AppId = ShortGameName;

        // The game's name as players see it, its short form (which names the relay server and editor builds, and the Linux exe), and the name of the exe, Mac app and game build (Linux builds use underscores for its spaces).
        // Royale2D.csproj and the engine and editor build.ps1 scripts read these lines by regex, so keep them plain string literals
        public const string GameName = "Zelda Battle Royale";
        public const string ShortGameName = "ZBR";
        public const string ExeName = "Zelda Battle Royale";

        // Both the engine version and relay server version are BREAK.PATCH
        // BREAK = backcompat/contract breaking update for netcode and/or replays, PATCH = changes that don't break backcompat.
        // So players can tell compatibility by comparing the first number. A fork may put a big update number in front (MAJOR.BREAK.PATCH), see documentation/versioning.md
        // NOTE: both the engine version and relay server version MUST share everything but PATCH. This is enforced by the build script.
        // This invariant solves a lot of backcompat problems. It makes it very easy to detect when a replay or netcode compatibility will no longer work between components.
        // Any time you make a change that affects replay or netcode compatibility, you MUST bump BREAK. Error on the safe side if unsure.
        public const string EngineVersion = "1.0";
        public const string RelayServerVersion = "1.0";

        // Everything but PATCH of the engine version (identical to the relay server's, per the invariant above)
        public static readonly string EngineRelaySharedVersionPrefix = EngineVersion.Substring(0, EngineVersion.LastIndexOf('.'));

        public static string BackCompatId => AppId + "_" + EngineRelaySharedVersionPrefix;

        // The map and sprite editors ship together (with a shared help guide) under this one MAJOR.MINOR version, independent of the engine's.
        // It doesn't track netcode/replay contract breaks, so custom maps and editor usage aren't affected by those bumps. Its MAJOR is
        // stamped into map exports, and the engine refuses maps exported with a different one
        public const string EditorVersion = "1.0";
    }
}
