using Editor;

namespace MapEditor;

public partial class State
{
    // The game's 21:9 max widescreen width
    public const int MaxWidescreenW = 522;

    [Script("widescreen", "Set the widescreen width that Shift+B's bounds show, in pixels at 1x camera size. Usage: widescreen [width, default 522]", "General")]
    public void SetCameraBoundsWidescreenWScript(string[] args)
    {
        int width = MaxWidescreenW;
        if (args.Length > 0 && (!int.TryParse(args[0], out width) || width <= 0))
        {
            Prompt.ShowError($"\"{args[0]}\" isn't a positive whole number.");
            return;
        }
        WorkspacePreferences.main.cameraBoundsWidescreenW = width;
        if (!showBiggerCameraBounds) showBiggerCameraBounds = true;
        Redraw(RedrawData.ToolingAll);
    }
}
