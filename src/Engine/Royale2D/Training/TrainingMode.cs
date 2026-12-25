using Shared;

namespace Royale2D
{
    public enum TrainingBotBehavior
    {
        Idle,
        Loot,
        Attack
    }

    public enum TrainingStormSpeed
    {
        Paused,
        Normal,
        Fast
    }

    // A training match's state. Training is offline only and never saved as a replay, so this changes the world directly instead of
    // through synced inputs. Everyone respawns on death (see RespawnState), so the match never ends
    public class TrainingMode
    {
        public const int StartRupees = 500;
        public const int StartArrows = 50;
        public const int MoonPearlSeconds = 999;
        // Times normal speed, like replays' fastest playback
        public const int FastStormSpeed = 16;

        readonly World world;
        public TrainingStormSpeed stormSpeed = TrainingStormSpeed.Paused;
        public TrainingBotBehavior botBehavior { get; private set; }

        public TrainingMode(World world)
        {
            this.world = world;
        }

        // Idle bots get no AI at all, see Bot.UpdateCore
        public ForceBehaviorNode? forcedBehaviorNode => botBehavior switch
        {
            TrainingBotBehavior.Loot => ForceBehaviorNode.CollectItem,
            TrainingBotBehavior.Attack => ForceBehaviorNode.Combat,
            _ => null
        };

        public void SetBotBehavior(TrainingBotBehavior value)
        {
            if (botBehavior == value) return;
            botBehavior = value;
            // So the new behavior takes over right away rather than once the current behavior node finishes
            foreach (Character character in world.characters)
            {
                if (character.player.isBot) character.bot.DropBehaviorNode();
            }
        }

        public void OnCharacterCreated(Character character)
        {
            // Immediate, so the rupee counter doesn't count up from 0 on landing
            character.rupees.AddImmediate(StartRupees - character.rupees.value);
            character.arrows.AddImmediate(StartArrows - character.arrows.value);
        }

        // Tossed out in front of the main character. Returns an error, or "" if spawned
        public string SpawnItem(ItemType itemType)
        {
            Character? character = world.mainCharacter;
            if (character == null || character.IsDying()) return "Can't spawn items while dead.";
            if (!character.battleBusData.dropped) return "Land first to spawn items.";

            var fieldItem = new FieldItem(character, character.GetCenterPos(), CreateFullInventoryItem(itemType), Helpers.DirToFdVec(character.dir), true);
            fieldItem.MarkTossedBy(character);
            return "";
        }

        // The storm closes in on wherever the main character lands. Main section grid coords, since a drop can land in a child section
        public void OnMainCharacterLanded(int mainSectionDropI, int mainSectionDropJ)
        {
            world.storm.CenterScheduleOn(new GridCoords(mainSectionDropI, mainSectionDropJ).ToFdPoint());
            if (world.storm.isBattleBusPhase) world.storm.EndTrainingBattleBusPhase();
        }

        // Quantity items come full
        public static InventoryItem CreateFullInventoryItem(ItemType itemType)
        {
            Item item = Items.items[itemType];
            if (itemType == ItemType.moonPearl) return new InventoryItem(itemType, item.maxQuantity);
            return new InventoryItem(itemType, item.usesQuantity ? Math.Min(99, item.maxQuantity) : 1);
        }
    }
}
