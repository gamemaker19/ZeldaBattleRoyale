using Editor;

namespace MapEditor;

public class InstanceTypes
{
    public static readonly InstanceType Entrance = new InstanceType("Entrance", new BitmapDrawer(Resources.EntranceInstanceImageUri), "masterSword, centerExit (comma separated, or blank)",
        "masterSword: sword rusher bots land near it\ncenterExit: going through this entrance drops you at the center of the linked entrance instead of keeping your offset along this one. Use when this side is wider than the linked side (i.e. under a bridge) so you don't pop out into a wall");
    public static readonly InstanceType Generic = new InstanceType("Generic", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Generic instance type");
    public static readonly InstanceType Fairy = new InstanceType("Fairy", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Fairy");
    public static readonly InstanceType BigFairy = new InstanceType("BigFairy", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Big Fairy");
    public static readonly InstanceType Cucco = new InstanceType("Cucco", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Cucco (chicken)");
    public static readonly InstanceType WorldNumber = new InstanceType("WorldNumber", new BitmapDrawer(Resources.DefaultInstanceImageUri), "World Number");
    public static readonly InstanceType FieldItem = new InstanceType("FieldItem", new BitmapDrawer(Resources.DefaultInstanceImageUri), "<ItemType enum name>[,invertedY]",
        "i.e. sword1,invertedY. invertedY draws it upside down and stuck in the ground");
    public static readonly InstanceType MasterSwordWoods = new InstanceType("MasterSwordWoods", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Master Sword Woods");
    public static readonly InstanceType ShopItem = new InstanceType("ShopItem", new BitmapDrawer(Resources.DefaultInstanceImageUri), "<ItemType enum name>,<price> (blank = random)",
        "i.e. redPotion,120. Blank sells a random item, priced by its rarity");
    public static readonly InstanceType Npc = new InstanceType("Npc", new BitmapDrawer(Resources.DefaultInstanceImageUri), "<sprite name>[,<role>][,options], dialog on the lines after",
        "First line: <sprite name>[,<role>][,stormImmune][,stormSprite=<sprite name>]\n" +
        "stormImmune: keeps its form and can be talked to in the storm\n" +
        "stormSprite: the sprite shown in the storm (default npc_dark_world)\n" +
        "Dialog goes on the lines after, and can use {price}. Write the yes/no line exactly as \"X: Yes, C: No\" to show the player their own keys\n" +
        "The itemSalesman role also takes item=<ItemType enum name>,price=<rupees>, and its dialog can use {item}");
    public static readonly InstanceType DropFloodFillMarker = new InstanceType("DropFloodFillMarker", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Auto-populate drop coords flood-fill marker");
    public static readonly InstanceType FluteDropFloodFillMarker = new InstanceType("FluteDropFloodFillMarker", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Auto-populate flute-only drop coords flood-fill marker (flute bird can drop here, battle bus can't)");
    public static readonly InstanceType SpawnPoint = new InstanceType("SpawnPoint", new BitmapDrawer(Resources.DefaultInstanceImageUri), "Facing direction: up/down/left/right (blank = down)");
    public static readonly InstanceType Whirlpool = new InstanceType("Whirlpool", new BitmapDrawer(Resources.DefaultInstanceImageUri), "[<sprite name>] (blank = whirlpool)",
        "i.e. whirlpool2. Pairs by name: each section needs exactly 2 whirlpools per name");
    public static readonly InstanceType MapSprite = new InstanceType("MapSprite", new BitmapDrawer(Resources.DefaultInstanceImageUri), "<sprite name>[,<z order>]",
        "Z order: ground/below/actor/above/top (blank = actor, y-sorted with characters)");

    public static readonly InstanceType[] all = 
    [
        Entrance,
        Generic,
        Fairy,
        BigFairy,
        Cucco,
        WorldNumber,
        FieldItem,
        MasterSwordWoods,
        ShopItem,
        Npc,
        DropFloodFillMarker,
        FluteDropFloodFillMarker,
        SpawnPoint,
        Whirlpool,
        MapSprite,
    ];

    public static InstanceType GetInstanceTypeObj(string instanceTypeName)
    {
        return all.First(instanceObj => instanceObj.name == instanceTypeName);
    }
    
}

public class InstanceType
{
    public string name;
    public Drawer drawer;
    public string propertyHelpText;
    public string? propertyHelpDetails;

    public InstanceType(string name, Drawer drawer, string propertyHelpText, string? propertyHelpDetails = null)
    {
        this.name = name;
        this.drawer = drawer;
        this.propertyHelpText = propertyHelpText;
        this.propertyHelpDetails = propertyHelpDetails;
    }

    public static InstanceType CreateFromUri(string name, Uri? iconResourceUri = null, string propertyHelpText = "")
    {
        return new InstanceType(name, new BitmapDrawer(iconResourceUri ?? Resources.DefaultInstanceImageUri), propertyHelpText);
    }

    public static InstanceType CreateFromEncoding(string name, string encodedIconPng, string propertyHelpText = "")
    {
        return new InstanceType(name, BitmapDrawer.FromBase64Encoding(encodedIconPng), propertyHelpText);
    }
}
