using Shared;

namespace Royale2D
{
    public class ZoneType
    {
        public const string MusicChange = "MusicChange";
        public const string NoScroll = "NoScroll";
        public const string Upgrade = "Upgrade";
    }

    public class Zone
    {
        public string name = "";
        public string zoneType;
        public GridRect? gridRect;
        public Rect? rect;

        public Zone(ZoneModel zoneModel)
        {
            name = zoneModel.name ?? "";
            zoneType = zoneModel.zoneType ?? "";
            if (zoneModel.gridRect != null)
                gridRect = new GridRect(zoneModel.gridRect.Value);
            if (zoneModel.rect != null)
                rect = new Rect(zoneModel.rect.Value);
        }
    }

    // Items tossed from in here while facing direction go in to be upgraded, see FieldItem
    public class UpgradeZone
    {
        public IntRect rect;
        public Direction direction;

        public UpgradeZone(ZoneModel zone)
        {
            rect = new GridRect(zone.gridRect!.Value).GetIntRect();
            direction = Helpers.ParseDirection(zone.properties);
        }
    }

    public class NoScrollZone
    {
        public Rect rect;
        public NoScrollZoneProperties properties;

        public NoScrollZone(ZoneModel zone)
        {
            rect = new Rect(zone.rect!.Value);
            properties = NoScrollZoneProperties.TryParse(zone.properties) ?? throw new Exception($"NoScroll zone \"{zone.name}\" has invalid properties \"{zone.properties}\"");
        }
    }

    public class PixelZone
    {
        public string name = "";
        public string zoneType;
        public Rect rect;
        public PixelZone(Zone zone)
        {
            name = zone.name ?? "";
            zoneType = zone.zoneType ?? "";
            rect = zone.rect!.Value;
        }
    }
}
