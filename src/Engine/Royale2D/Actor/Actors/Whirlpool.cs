using Shared;

namespace Royale2D
{
    // Placed in pairs sharing a name. Swimming into one spins you around and sends you out the other
    public class Whirlpool : Actor
    {
        public const string SpriteName = "whirlpool";
        // Per character across all whirlpools, so hopping between them can't chain the state's intangibility. Staying on the exit sends you back once it's up
        public const int ReentryCooldownFrames = 60;

        public readonly string pairName;
        public Whirlpool? partner;

        public Whirlpool(WorldSection section, FdPoint pos, string pairName, string? spriteName) :
            base(section, pos, Assets.GetMapSpriteName(spriteName.IsSet() ? spriteName : SpriteName))
        {
            this.pairName = pairName;
            AddComponent(new ColliderComponent(this));
            zLayerOffset = ZIndex.LayerOffsetGroundFx;
            renderYOverride = int.MinValue;
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (partner == null || collision.other.actor is not Character character || !collision.other.collider.isWallCollider) return;
            if (character.charState is not SwimState) return;
            if (world.frameNum - character.whirlpoolExitFrame < ReentryCooldownFrames) return;
            character.ChangeState(new WhirlpoolState(character, this, partner));
        }
    }
}
