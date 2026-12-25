namespace Shared;

public enum NpcRole
{
    none,
    itemSalesman,
    fortuneTeller,
    itemSlotFairy,
    smithy,
    shootingGallery,
}

// Parsers for instance properties that name items. Items are named by their ItemType enum name, i.e. sword1
public static class InstanceItemNames
{
    // Returns the error, or "" if it's an item maps can place
    public static string TryParse(string? name, out ItemType itemType)
    {
        itemType = default;
        if (name == null || !Enum.IsDefined(typeof(ItemType), name)) return $"unknown item \"{name}\" (use an ItemType enum name, i.e. sword1)";
        itemType = Enum.Parse<ItemType>(name);
        // There's only ever one Master Sword, in its pedestal or randomized into chests and shops
        if (itemType is ItemType.sword2 or ItemType.sword3 or ItemType.sword4) return $"\"{name}\" is the Master Sword or one of its upgrades, which maps can't place";
        // Moon pearls are handed out by the game, i.e. by moon pearl mode, and extra ones would break it
        if (itemType == ItemType.moonPearl) return $"\"{name}\" is the Moon Pearl, which maps can't place";
        return "";
    }

    public static bool TryParsePrice(string? text, out int price)
    {
        return int.TryParse(text, out price) && price >= 0;
    }
}

// A FieldItem instance's properties: <ItemType>[,invertedY]
public record FieldItemProperties(ItemType itemType, bool invertedY)
{
    public static FieldItemProperties? TryParse(string? properties, out string error)
    {
        string[] pieces = (properties ?? "").Split(',', StringSplitOptions.TrimEntries);
        error = InstanceItemNames.TryParse(pieces[0], out ItemType itemType);
        if (error != "") return null;
        if (pieces.Length > 2 || (pieces.Length == 2 && pieces[1] != "invertedY"))
        {
            error = "use <ItemType>[,invertedY]";
            return null;
        }
        error = "";
        return new FieldItemProperties(itemType, pieces.Length == 2);
    }
}

// A curated ShopItem instance's properties: <ItemType>,<price>. Blank properties mean a random item instead
public record ShopItemProperties(ItemType itemType, int price)
{
    public static ShopItemProperties? TryParse(string? properties, out string error)
    {
        string[] pieces = (properties ?? "").Split(',', StringSplitOptions.TrimEntries);
        if (pieces.Length != 2)
        {
            error = "use <ItemType>,<price>, or leave blank for a random item";
            return null;
        }
        error = InstanceItemNames.TryParse(pieces[0], out ItemType itemType);
        if (error != "") return null;
        if (!InstanceItemNames.TryParsePrice(pieces[1], out int price))
        {
            error = $"invalid price \"{pieces[1]}\"";
            return null;
        }
        error = "";
        return new ShopItemProperties(itemType, price);
    }
}

// An Npc instance's properties. First line: <sprite name>[,<NpcRole>][,stormImmune][,stormSprite=<sprite name>][,item=<ItemType>][,price=<rupees>],
// with item and price only for itemSalesman (and required by it). stormSprite is the monster form's sprite. The lines after are the dialog
public record NpcProperties(string spriteName, NpcRole role, bool stormImmune, string? stormSpriteName, ItemType? saleItemType, int? salePrice, string dialogText)
{
    public const string DefaultStormSpriteName = "npc_dark_world";

    public static NpcProperties? TryParse(string? properties, out string error)
    {
        string[] lines = (properties ?? "").Split(["\r\n", "\n"], StringSplitOptions.None);
        string[] header = lines[0].Split(',', StringSplitOptions.TrimEntries);
        string spriteName = header[0];
        if (spriteName.Length == 0)
        {
            error = "missing sprite name";
            return null;
        }

        bool stormImmune = false;
        string? roleName = null;
        string? itemName = null;
        string? priceText = null;
        string? stormSpriteName = null;
        foreach (string option in header.Skip(1))
        {
            if (option == "stormImmune") stormImmune = true;
            else if (option.StartsWith("stormSprite=", StringComparison.Ordinal) && stormSpriteName == null) stormSpriteName = option["stormSprite=".Length..];
            else if (option.StartsWith("item=", StringComparison.Ordinal) && itemName == null) itemName = option["item=".Length..];
            else if (option.StartsWith("price=", StringComparison.Ordinal) && priceText == null) priceText = option["price=".Length..];
            else if (roleName == null && !option.Contains('=')) roleName = option;
            else
            {
                error = $"unexpected option \"{option}\"";
                return null;
            }
        }

        NpcRole role = NpcRole.none;
        if (roleName != null && (!Enum.IsDefined(typeof(NpcRole), roleName) || (role = Enum.Parse<NpcRole>(roleName)) == NpcRole.none))
        {
            error = $"unknown role \"{roleName}\" (roles: {string.Join(", ", Enum.GetNames<NpcRole>().Skip(1))})";
            return null;
        }

        ItemType? saleItemType = null;
        int? salePrice = null;
        if (role == NpcRole.itemSalesman)
        {
            if (itemName == null)
            {
                error = "itemSalesman needs item=<ItemType>";
                return null;
            }
            error = InstanceItemNames.TryParse(itemName, out ItemType itemType);
            if (error != "") return null;
            if (!InstanceItemNames.TryParsePrice(priceText, out int price))
            {
                error = priceText == null ? "itemSalesman needs price=<rupees>" : $"invalid price \"{priceText}\"";
                return null;
            }
            saleItemType = itemType;
            salePrice = price;
        }
        else if (itemName != null || priceText != null)
        {
            error = "item= and price= are only for the itemSalesman role";
            return null;
        }

        if (stormSpriteName == "")
        {
            error = "stormSprite= needs a sprite name";
            return null;
        }
        if (stormSpriteName != null && stormImmune)
        {
            error = "stormSprite= does nothing on a stormImmune npc";
            return null;
        }

        error = "";
        return new NpcProperties(spriteName, role, stormImmune, stormSpriteName, saleItemType, salePrice, string.Join('\n', lines.Skip(1)));
    }
}
