using Shared;

namespace Royale2D
{
    public class HookshotState : CharState
    {
        const int MinFrames = 10;

        public HookshotHook? hook;
        public bool IsPulling => hook?.hooked == true;

        public HookshotState(Character character) : base(character)
        {
            baseSpriteName = "char_hookshot";
            enterVoiceSound = "hookshot";
            // The hook comes out on the second frame of the animation
            pivotFrames = 1;
        }

        public override void Update()
        {
            base.Update();

            FdPoint? poi = character.GetFirstPOIOrNull();
            if (poi != null && !once)
            {
                hook = new HookshotHook(character, poi.Value);
                once = true;
            }

            if (hook?.reverseDir == false && input.IsPressed(Control.Item) && character.selectedItem?.itemType == ItemType.hookshot)
            {
                hook.DoReverseDir();
            }

            if (hook != null)
            {
                character.PlaySound("hookshot", true);
            }

            if (hook != null && hook.hooked)
            {
                superArmor = true;
                character.colliderComponent.disableWallCollider = true;
                hook.MoveOwner();
            }

            if (hook != null && hook.returnedToUser)
            {
                if (hook.hooked)
                {
                    if (!TryLandInHazard(hook.pullStartPos)) character.ChangeState(new IdleState(character));
                }
                else
                {
                    hook.OnRemove();
                    hook.DestroySelf();
                    hook = null;
                }
            }

            // A hook that comes straight back, i.e. fired point blank into a wall, still leaves a recovery before the next shot
            if (once && hook == null && time >= MinFrames)
            {
                character.ChangeState(new IdleState(character));
            }
        }

        // Like a ledge jump landing: a pull that ends in water or a pit drops you in, then returns you to where the pull started.
        // Pits with a fall entrance are left to the pit pull, which drops you through it
        bool TryLandInHazard(FdPoint pullStartPos)
        {
            ColliderComponent cc = character.colliderComponent;
            cc.disableWallCollider = false;
            if (cc.IsInTileWithTag(TileTag.Water))
            {
                return character.ChangeState(character.CanSwim() ? new SwimState(character) : new SwimJumpState(character, pullStartPos, true));
            }
            if (cc.IsInTileWithTag(TileTag.Pit) && character.world.entranceSystem.GetCollidingEntrance(character)?.fall != true)
            {
                return character.ChangeState(new PitFallState(character, pullStartPos));
            }
            cc.disableWallCollider = true;
            return false;
        }

        public override void OnExit()
        {
            base.OnExit();
            hook?.OnRemove();
            hook?.DestroySelf();
            character.colliderComponent.disableWallCollider = false;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }

        // Once hooked, only death or the pull finishing can end the state, so hits deal damage without knockback/stun/freeze
        public override bool CanChangeTo(CharState newState)
        {
            if (!IsPulling) return true;
            return newState is DeathState || (hook!.returnedToUser && newState is IdleState or SwimState or SwimJumpState or PitFallState);
        }
    }
}
