namespace MapEditor;

public class HelpText
{
    const string CommonHotkeys =
@"K - Toggle Focus Canvas On Hover";

    public static string GetEditTileDataModeHotkeys(EditTileDataNumpadMode numpadMode)
    {
        string numpadHotkeys = numpadMode switch
        {
            EditTileDataNumpadMode.Ledge => NumpadLedgeHotkeys,
            EditTileDataNumpadMode.Slope => NumpadSlopeHotkeys,
            _ => NumpadDefaultHotkeys,
        };
        return EditTileDataHitboxHotkeys + numpadHotkeys + EditTileDataOtherHotkeys;
    }

    const string EditTileDataHitboxHotkeys =
@"S - FullTile Hitbox
D - No Hitbox

";

    const string NumpadDefaultHotkeys =
@"NumPad7 - DiagTopLeft Hitbox
NumPad9 - DiagTopRight Hitbox
NumPad1 - DiagBotLeft Hitbox
NumPad3 - DiagBotRight Hitbox

";

    const string NumpadLedgeHotkeys =
@"NumPad1-9 - Directional Ledge Tag (e.g. 2 = ledgedown, 7 = ledgeul). Replaces existing ledge direction tags

";

    const string NumpadSlopeHotkeys =
@"NumPad1-9 - Directional Slope Tag (e.g. 2 = slopedown, 7 = slopeul). Replaces existing slope tags

";

    const string EditTileDataOtherHotkeys =
@"= - Add Tile Variant

G - Add Tile Animation

R - Add Selected Drop Tiles
F - Remove Selected Drop Tiles

Q - Append Last Set Tile Tags, Else Clipboard's (Skips Existing)
W - Clear All Tile Tags

" + CommonHotkeys;

    public const string TilePaintModeHotkeys =
@"C - Place Tool (From Copy)
X - Place Tool (From Cut)
Ctrl+C - Copy Tiles To Clipboard
Ctrl+X - Cut Tiles To Clipboard
Ctrl+V - Paste Tiles From Clipboard
Shift+V - Paste And Replace Tiles (This Section)
Ctrl+Shift+V - Paste And Replace Tiles (All Sections)
NumPad1-9 - Align Place Tool To Mouse (e.g. 3 = Bottom Right)

D - Erase Selected Tiles
Shift+Click - Box Select To Click
Alt+Click - Line Select (Straight or 45°)
Arrows - Move Selected
H - Flip Selection Horizontal
T - Flip Selection Vertical
Esc - Unselect (In Select Tool)
Esc - To Select Tool (In Other Tools)

Q - Change To Layer Below
W - Enable All Layers
L - Toggle Unselected Layers Draw Order
E - Change To Layer Above
Ctrl+Q - Move Tiles To Layer Below
Ctrl+E - Move Tiles To Layer Above

] - Jump To Next Use Of Selected Tile
[ - Jump To Previous Use Of Selected Tile

" + CommonHotkeys;

    public const string EditEntityModeHotkeys =
@"Ctrl+C - Copy Instance
Ctrl+X - Cut Instance
Ctrl+V - Paste Instance At Mouse

Arrows - Move Instance
Arrows - Resize Zone (x1,y1)
Shift+Arrows - Resize Zone (x2,y2)
D - Delete Entity

W - Add Nav Mesh Node
E - Delete Nodes
C - Connect Nodes
V - Connect Nodes One Way
X - Disconnect Nodes
M - Toggle Snap To Nodes

" + CommonHotkeys;

}
