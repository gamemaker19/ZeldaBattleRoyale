namespace Royale2D
{
    public class BugNetState : CharState
    {
        public BugNetState(Character character) : base(character)
        {
            baseSpriteName = "char_bug_net";
            softCollidable = true;
            idleOnAnimEnd = true;
            enterSound = "bug net";
            enterVoiceSound = "net";
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (collision.mine.collider.HasTag("net"))
            {
                if (collision.other.actor is Fairy fairy && !fairy.isDestroyed && CanCatch(ItemType.bottledFairy) && character.inventory.TransformFirstItem(ItemType.emptyBottle, ItemType.bottledFairy))
                {
                    fairy.DestroySelf();
                }
                else if (collision.other.actor is Bee bee && !bee.isDestroyed && !bee.isDead && CanCatch(ItemType.bottledBee) && character.inventory.TransformFirstItem(ItemType.emptyBottle, ItemType.bottledBee))
                {
                    bee.StopBuzz();
                    bee.DestroySelf();
                }
                else if (collision.other.actor is Fish fish && fish.CanBeCaught() && CanCatch(ItemType.bottledFish) && character.inventory.TransformFirstItem(ItemType.emptyBottle, ItemType.bottledFish))
                {
                    fish.DestroySelf();
                }
            }
        }

        // Catching makes the bottled item, so it can't if the item switch turned that off
        bool CanCatch(ItemType bottledType)
        {
            return !Items.IsSwitchedOff(character.world.match.settings.gameModeSettings, bottledType);
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
