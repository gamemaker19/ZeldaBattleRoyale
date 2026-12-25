namespace Royale2D
{
    // Paths treat cracked walls as passable for bots with bombs, like liftable rocks for bots with a glove. Walking one into the wall
    // brings the bot here, which plants a bomb against it. The bomb's danger zone then sends the bot into DodgeBN until it blows the wall open
    public class BombWallReflex : BotReflex
    {
        const int CooldownFrames = 60;

        readonly BotCooldown cooldown;

        public BombWallReflex(Bot bot) : base(bot)
        {
            cooldown = new BotCooldown(bot, CooldownFrames);
        }

        public override bool TryAddInputs(BehaviorInputs inputs)
        {
            if (inputs.pressed.Count > 0 || character.charState is not IdleState || !character.CanUseItems() || !cooldown.IsReady()
                || bot.behaviorNode is DodgeBN or BattleBusBN || Bomb.HasUnexplodedBomb(character))
            {
                return false;
            }

            BotAimDir facing = BotAimDir.FromOffset(Helpers.DirToFdVec(character.dir).ToIntPoint());
            if (!IsHeld(inputs, facing) || GetCrackedWallWherePlanted() is not TileClump wall) return false;

            int slot = wall.HasTag(TileClumpTags.SuperCrackedWall) ? character.inventory.GetFirstSelectableItemSlot(ItemType.superBomb) : Bomb.GetFirstBombSlot(character.inventory);
            if (slot < 0) return false;

            BotAimer.AddFireInputs(inputs, slot, facing);
            cooldown.MarkChecked();
            bot.BotLog($"Bombing a cracked wall in the way");
            return true;
        }

        // Only while the BN is walking into it, not when the bot just happens to face one
        static bool IsHeld(BehaviorInputs inputs, BotAimDir dir)
        {
            string control = dir.x < 0 ? Control.Left : dir.x > 0 ? Control.Right : dir.y < 0 ? Control.Up : Control.Down;
            return inputs.held.Contains(control);
        }

        TileClump? GetCrackedWallWherePlanted()
        {
            FdPoint plantPos = character.pos + Bomb.GetPlantOffset(character.dir).ToFdPoint();
            GridCoords coords = new(plantPos.y.intVal / 8, plantPos.x.intVal / 8);
            TileClump? clump = character.baseLayer.GetTileClumpInstance(coords)?.tileClump;
            if (clump == null || (!clump.HasTag(TileClumpTags.CrackedWall) && !clump.HasTag(TileClumpTags.SuperCrackedWall))) return null;
            return clump;
        }
    }
}
