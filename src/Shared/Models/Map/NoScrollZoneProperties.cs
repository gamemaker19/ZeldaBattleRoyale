namespace Shared;

// A NoScroll zone's properties: the widest view it applies in, in map pixels (so a 2x camera size view counts double).
// Blank is the SNES's 256 wide view
public record NoScrollZoneProperties(int maxViewW)
{
    public const int DefaultMaxViewW = 256;

    public static NoScrollZoneProperties? TryParse(string? properties)
    {
        string text = (properties ?? "").Trim();
        if (text.Length == 0) return new NoScrollZoneProperties(DefaultMaxViewW);
        if (!int.TryParse(text, out int maxViewW) || maxViewW < DefaultMaxViewW) return null;
        return new NoScrollZoneProperties(maxViewW);
    }
}
