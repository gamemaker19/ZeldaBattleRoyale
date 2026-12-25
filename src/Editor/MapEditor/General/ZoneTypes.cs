using System.Drawing;

namespace MapEditor;

public class ZoneTypes
{
    public static readonly ZoneType GenericGridBased = new ZoneType("GenericGridBased", true, Color.Magenta);
    public static readonly ZoneType GenericPixelBased = new ZoneType("GenericPixelBased", false, Color.Orange);
    public static readonly ZoneType MusicChange = new ZoneType("MusicChange", false, Color.Orange);
    public static readonly ZoneType NoScroll = new ZoneType("NoScroll", false, Color.Magenta, "Max view width to apply in (blank: 256)");
    public static readonly ZoneType Upgrade = new ZoneType("Upgrade", true, Color.Cyan, "Direction to toss items in: up/down/left/right");

    public static readonly List<ZoneType> all = 
    [
        GenericGridBased,
        GenericPixelBased,
        MusicChange,
        NoScroll,
        Upgrade
    ];

    public static ZoneType GetZoneTypeObj(string zoneTypeName)
    {
        return all.First(zoneObj => zoneObj.name == zoneTypeName);
    }
}

public class ZoneType
{
    public string name;
    public bool isGridBased;
    public Color displayColor;
    public string propertyHelpText;

    public ZoneType(string name, bool isGridBased, Color displayColor, string propertyHelpText = "")
    {
        this.name = name;
        this.isGridBased = isGridBased;
        this.displayColor = displayColor;
        this.propertyHelpText = propertyHelpText;
    }
}
