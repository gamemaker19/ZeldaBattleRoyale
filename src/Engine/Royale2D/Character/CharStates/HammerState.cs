using Shared;

namespace Royale2D
{
    public class HammerState : CharState
    {
        readonly NoAllocList<TileInstance> tilesTouching = new();

        public HammerState(Character character) : base(character)
        {
            baseSpriteName = "char_hammer";
            softCollidable = true;
            idleOnAnimEnd = true;
            damagerType = DamagerType.hammer;
            enterVoiceSound = "hammer";
        }

        public override void Update()
        {
            using var tilesTouchingContext = tilesTouching.Use();
            List<TileInstance> tilesTouchingResults = tilesTouchingContext.list;
            base.Update();

            FdPoint? poi = character.GetFirstPOIOrNull();

            if (poi != null && !once)
            {
                once = true;

                character.colliderComponent.GetTilesTouching(tilesTouchingResults, "hammer");

                TileData? waterTile = GetWaterTileTouching(tilesTouchingResults);
                if (waterTile != null)
                {
                    character.PlaySound("item in water");
                    new Anim(character, character.GetFirstPOI(), Assets.GetTileSpriteName("splash_object", waterTile));
                }
                else if (!IsOnlyOverPit(tilesTouchingResults))
                {
                    character.PlaySound("hammer");
                    new Anim(character, character.GetFirstPOI(), "hammer_hit");
                }

                TileClumpInstance? stake = character.baseLayer.GetTileClumpAt(GetHammerContactPos(character), TileClumpTags.Stake);
                if (stake != null)
                {
                    character.baseLayer.TransformTileClump(stake.Value);
                    character.PlaySound("stake");
                }

                TileClumpInstance? pot = character.baseLayer.GetTileClumpAt(GetHammerContactPos(character), TileClumpTags.Pot);
                if (pot != null)
                {
                    character.baseLayer.BreakTileClump(pot.Value, character);
                }
            }
        }

        public override void OnActorCollision(ActorCollision collision)
        {
            base.OnActorCollision(collision);
            if (collision.mine.collider.HasTag("hammer") && collision.other.actor is Bomb bomb)
            {
                bomb.TryHammerIntoLandMine(character);
            }
        }

        // Where a hammer swing checks for a stake to pound
        public static FdPoint GetHammerContactPos(Character character)
        {
            return character.GetCenterPos() + character.directionComponent.ForwardFdVec(12);
        }

        TileData? GetWaterTileTouching(List<TileInstance> tilesTouchingResults)
        {
            for (int i = 0; i < tilesTouchingResults.Count; i++)
            {
                TileData tileData = tilesTouchingResults[i].tileData;
                if (tileData.HasTag(TileTag.ShallowWater) || tileData.HasTag(TileTag.Water))
                {
                    return tileData;
                }
            }

            return null;
        }

        // Nothing to hit, so no clang or sparks
        static bool IsOnlyOverPit(List<TileInstance> tilesTouchingResults)
        {
            if (tilesTouchingResults.Count == 0) return false;
            for (int i = 0; i < tilesTouchingResults.Count; i++)
            {
                if (!tilesTouchingResults[i].tileData.HasTag(TileTag.Pit)) return false;
            }
            return true;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
