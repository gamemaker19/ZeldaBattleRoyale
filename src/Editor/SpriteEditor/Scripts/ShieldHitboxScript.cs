using Editor;
using Shared;

namespace SpriteEditor;

public partial class State
{
    static readonly string[] shieldTags = ["shield1", "shield2", "shield3"];

    [Script("shb", "Replace shield hitboxes with ones matching each frame's shield drawboxes. Selected sprite, or \"shb all\" for every sprite")]
    public void ShieldHitboxesFromDrawboxesScript(string[] args)
    {
        bool all = args.Length > 0 && args[0] == "all";
        List<Sprite> targetSprites = all ? sprites.ToList() : [selectedSprite];
        int changedSprites = 0;

        context.ApplyCodeCommit(RedrawData.All, [], () =>
        {
            if (selection is Hitbox selectedHitbox && shieldTags.Contains(selectedHitbox.tags))
            {
                selection = null;
            }

            foreach (Sprite sprite in targetSprites)
            {
                bool changed = false;
                foreach (Frame frame in sprite.frames)
                {
                    List<Hitbox> newHitboxes = frame.hitboxes.Where(h => !shieldTags.Contains(h.tags)).ToList();
                    foreach (Drawbox drawbox in frame.drawboxes.Where(d => shieldTags.Contains(d.tags)))
                    {
                        MyRect rect = MyRect.CreateWH(drawbox.pos.x, drawbox.pos.y, drawbox.rect.w, drawbox.rect.h);
                        newHitboxes.Add(new Hitbox(context, new HitboxModel(drawbox.tags, rect)));
                    }

                    if (newHitboxes.Select(h => (h.tags, h.rect.ToModel())).SequenceEqual(frame.hitboxes.Select(h => (h.tags, h.rect.ToModel())))) continue;
                    frame.hitboxes.Replace(newHitboxes);
                    changed = true;
                }

                if (changed)
                {
                    sprite.isDirty = true;
                    changedSprites++;
                }
            }
        });

        Prompt.ShowMessage($"Updated shield hitboxes in {changedSprites} sprite(s)");
    }
}
