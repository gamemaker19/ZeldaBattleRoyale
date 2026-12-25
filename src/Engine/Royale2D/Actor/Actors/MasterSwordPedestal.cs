namespace Royale2D
{
    public class MasterSwordPedestal : Actor
    {
        // Whoever is in the middle of pulling it, set by MasterSwordPullState
        public Character? puller;
        public bool isPulling => puller != null;
        public bool isPulled;

        public MasterSwordPedestal(WorldSection section, FdPoint pos) : base(section, pos, "master_sword_woods")
        {
            components.Add(new ColliderComponent(this));
        }

        // Hand measured character offsets from the sword (inclusive) it can be pulled from, per facing. Left mirrors right
        static readonly IntRect PullRangeDown = new(-4, -8, 4, 0);
        static readonly IntRect PullRangeUp = new(-4, 0, 4, 8);
        static readonly IntRect PullRangeRight = new(-10, -8, -2, 0);
        static readonly IntRect PullRangeLeft = new(2, -8, 10, 0);

        public bool IsInPullRange(Character character)
        {
            // Bots always stand in the facing down range, whichever way they face, so approaching it from below doesn't make them flip-flop
            Direction dir = character.IsBotOrTakeover() ? Direction.Down : character.dir;
            IntRect range = dir switch
            {
                Direction.Down => PullRangeDown,
                Direction.Up => PullRangeUp,
                Direction.Right => PullRangeRight,
                _ => PullRangeLeft,
            };
            FdPoint delta = character.pos - pos;
            return delta.x >= range.x1 && delta.x <= range.x2 && delta.y >= range.y1 && delta.y <= range.y2;
        }

        // Where bots stand to pull it, facing down
        public FdPoint GetBotPullPos()
        {
            return pos.AddXY((PullRangeDown.x1 + PullRangeDown.x2) / 2, (PullRangeDown.y1 + PullRangeDown.y2) / 2);
        }

        public bool IsPullMusicSection(WorldSection otherSection)
        {
            return otherSection == section || otherSection.hearsMasterSwordPullMusic;
        }

        public void Pull()
        {
            isPulled = true;
            visible = false;
            foreach (WorldSection section in world.sections)
            {
                if (section.IsWoods())
                {
                    WoodsFogFxLayer? fogFxLayer = section.fxLayers.FirstOrDefault(fxLayer => fxLayer is WoodsFogFxLayer) as WoodsFogFxLayer;
                    if (fogFxLayer != null)
                    {
                        fogFxLayer.fadeOut = true;
                    }
                    if (section.name != "woods_grove")
                    {
                        section.fxLayers.Add(new WoodsShadowFxLayer());
                    }
                }
            }
        }
    }
}
