using Editor;

namespace MapEditor;

public partial class State
{
    [Script("cropdedupe", "Crop all images in folder to a rect (multiple of 8 size), dedupe, append horizontally to desktop", "Import/Export")]
    public void CropDedupeImages(string[] args)
    {
        CropDedupe.Run(args, "cropdedupe", true);
    }
}
