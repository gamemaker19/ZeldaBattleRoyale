using Shared;

namespace Royale2D
{
    // Retrying can't fix a checksum mismatch, so callers that retry failed joins stop on this one
    public class AssetMismatchException : Exception
    {
        public AssetMismatchException(string message) : base(message) { }
    }

    // Tampered or outdated map/sprite files would desync an online match partway through, so they're checked against the host's before playing
    public static class AssetChecksums
    {
        // The host calls this whenever it creates or changes match settings, so its checksums are the reference everyone compares against
        public static void Stamp(MatchSettings settings)
        {
            settings.mapChecksum = Assets.maps.ContainsKey(settings.mapName) ? Assets.GetMapChecksum(settings.mapName) : "";
            settings.spritesChecksum = Assets.GetSpritesChecksum();
        }

        // Returns "" if this client's files match the host's, otherwise a message for the player
        public static string GetMismatchError(MatchSettings settings)
        {
            if (!Assets.maps.TryGetValue(settings.mapName, out MapWorkspace? map))
            {
                return $"You don't have the host's map \"{settings.mapName}\".";
            }

            if (settings.mapChecksum != Assets.GetMapChecksum(settings.mapName))
            {
                // Updating alone can't fix it when either side has a custom version of the map, since custom_assets survives updates
                return $"Your map files for {map.displayName} don't match the host's. Update the game, and make sure you both have the same version of any custom map in custom_assets, to join.";
            }

            if (settings.spritesChecksum != Assets.GetSpritesChecksum())
            {
                return "Your sprite files don't match the host's. Update the game, and make sure you both have the same custom sprites in custom_assets (or none), to join.";
            }

            return "";
        }
    }
}
