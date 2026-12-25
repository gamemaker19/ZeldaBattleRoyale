using Editor;

namespace SpriteEditor;

public partial class State
{
    [Script("cropdedupe", "Crop all images in folder to a rect (any size), dedupe, append horizontally to desktop. Usage: cropdedupe <folderPath> <startX> <startY> <endX> <endY>")]
    public void CropDedupeImages(string[] args)
    {
        CropDedupe.Run(args, "cropdedupe", false);
    }
}
