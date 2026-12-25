namespace Royale2D
{
    // Asleep in a bed, healing over time. Stays hittable, and left or right hops out
    public class SleepState : CharState
    {
        const int HealIntervalFrames = 60;
        const int ZSpawnIntervalFrames = 45;
        const int ZHeadOffsetY = -12;
        // Relative to the bed's center, to line the sleep sprite up with the bed tiles
        const int SleepPosOffsetY = -7;
        static readonly int HealAmount = Damager.GetDamageFromStr("0.5");

        public readonly TileClumpInstance bed;
        readonly WorldSectionLayer layer;
        readonly BedExit bedExit;

        public SleepState(Character character, TileClumpInstance bed, FdPoint entryPos) : base(character)
        {
            this.bed = bed;
            layer = character.baseLayer;
            bedExit = new BedExit(bed, layer, entryPos);
            baseSpriteName = "char_sleep";
            disableFlipX = true;
            banPickups = true;
            enterVoiceSound = "sleep";
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.colliderComponent.disableWallCollider = true;
        }

        public override void OnExit()
        {
            base.OnExit();
            character.colliderComponent.disableWallCollider = false;
            layer.TransformTileClump(bed);
            // The used bed walls them in, so being knocked out of sleep leaves them to hop out once they can move
            if (newState is not BedHopState) character.bedExit = bedExit;
        }

        public override void Update()
        {
            base.Update();

            if (time > 0 && time % HealIntervalFrames == 0 && character.health.value < character.health.maxValue)
            {
                character.health.AddOverTime(HealAmount, showHealGlow: true);
            }

            if (time % ZSpawnIntervalFrames == 0)
            {
                RisingParticle.Spawn(character, character.pos.AddXY(0, ZHeadOffsetY), "particle_sleep");
            }

            bedExit.TryHopOutFromInput(character, useHeld: false);
        }

        // Not TileClumpInstance.GetCenterPos, which rounds odd tile sizes down and would be half a tile off on a 3 tall bed
        public static FdPoint GetSleepPos(TileClumpInstance bed)
        {
            return FdPoint.FromXY((bed.j1 * 8) + (bed.GetPixelWidth() / 2), (bed.i1 * 8) + (bed.GetPixelHeight() / 2) + SleepPosOffsetY);
        }

        public static bool IsBedOccupied(Character character, TileClumpInstance bed)
        {
            for (int i = 0; i < character.world.characters.Count; i++)
            {
                Character other = character.world.characters[i];
                if (other == character || other.baseLayer != character.baseLayer) continue;

                TileClumpInstance? otherBed = other.charState switch
                {
                    SleepState sleeping => sleeping.bed,
                    BedHopState { hopIn: true } hopping => hopping.bed,
                    _ => null,
                };
                if (otherBed is TileClumpInstance taken && taken.i1 == bed.i1 && taken.j1 == bed.j1) return true;
            }
            return false;
        }
    }

    // How a character hops out of a bed, whether waking up or knocked out of sleep and left standing in it
    public class BedExit
    {
        public readonly TileClumpInstance bed;
        readonly WorldSectionLayer layer;
        readonly FdPoint entryPos;

        public BedExit(TileClumpInstance bed, WorldSectionLayer layer, FdPoint entryPos)
        {
            this.bed = bed;
            this.layer = layer;
            this.entryPos = entryPos;
        }

        public bool TryHopOutFromInput(Character character, bool useHeld)
        {
            if (IsInputDown(character, Control.Left, useHeld) && TryHopOut(character, Direction.Left)) return true;
            if (IsInputDown(character, Control.Right, useHeld) && TryHopOut(character, Direction.Right)) return true;
            // Bots press left or right themselves to get up early, otherwise they rest until healed. Knocked out of sleep, they hop straight out
            return character.IsBotOrTakeover() && !IsBotResting(character) && TryHopOutAnySide(character);
        }

        static bool IsBotResting(Character character)
        {
            return character.charState is SleepState && character.health.value < character.health.maxValue;
        }

        static bool IsInputDown(Character character, string control, bool useHeld)
        {
            return useHeld ? character.input.IsHeld(control) : character.input.IsPressed(control);
        }

        // A walled off side does nothing, unless both are, where they go back where they got in so no bed can trap them
        bool TryHopOut(Character character, Direction dir)
        {
            Direction otherDir = dir == Direction.Left ? Direction.Right : Direction.Left;
            if (IsSideOpen(dir)) return HopOut(character, GetExitPos(BushHideState.GetExitTopLeft(bed, dir)), dir);
            if (!IsSideOpen(otherDir)) return HopOut(character, entryPos, dir);
            return false;
        }

        bool TryHopOutAnySide(Character character)
        {
            return TryHopOut(character, IsSideOpen(Direction.Right) ? Direction.Right : Direction.Left);
        }

        public bool IsCharacterInBed(Character character)
        {
            int x = character.pos.x.intVal;
            int y = character.pos.y.intVal;
            return character.baseLayer == layer
                && x >= bed.j1 * 8 && x < (bed.j2 + 1) * 8
                && y >= bed.i1 * 8 && y < (bed.i2 + 1) * 8;
        }

        bool IsSideOpen(Direction dir)
        {
            return BushHideState.IsExitOpen(layer, BushHideState.GetExitTopLeft(bed, dir));
        }

        bool HopOut(Character character, FdPoint endPos, Direction dir)
        {
            if (!character.ChangeState(new BedHopState(character, bed, endPos, hopIn: false))) return false;
            character.directionComponent.Change(dir);
            return true;
        }

        static FdPoint GetExitPos(GridCoords topLeft)
        {
            int halfExitPixels = BushHideState.ExitTiles * 4;
            return FdPoint.FromXY((topLeft.j * 8) + halfExitPixels - Character.CenterOffset.x, (topLeft.i * 8) + halfExitPixels - Character.CenterOffset.y);
        }
    }
}
