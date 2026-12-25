using System.Diagnostics.CodeAnalysis;

namespace Royale2D
{
    // Warps back to the battle bus drop spot, or the storm's center if that's in the storm, leaving a portal behind that anyone can follow through.
    // Going through a portal enters this state too, warping to wherever its mirror user went
    public class MagicMirrorState : CharState
    {
        const int Duration = 90;
        const int WarpInFrames = 10;
        const int VisibleFrames = 10;
        static readonly Fd PortalPullRate = Fd.New(0, 35);
        const int PortalSnapDistance = 2;
        int? warpOutTime;

        // Held by reference since the selected slot can change mid-warp
        InventoryItem? mirror;
        public readonly MirrorPortal? portal;
        readonly WorldSection startSection;
        readonly FdPoint startPos;
        readonly GridCoords startCoords;

        public MagicMirrorState(Character character, MirrorPortal? portal = null) : base(character)
        {
            baseSpriteName = "char_idle";
            this.portal = portal;
            if (portal == null) mirror = character.inventory.selectedItem;
            canEnterAsBunny = true;
            startSection = character.section;
            startPos = character.pos;
            startCoords = character.GetGridCoords();
            intangible = true;
            immuneToBurn = true;
            banPickups = true;
            enterSound = "warp";
            enterVoiceSound = "mirror";
        }

        public override void Update()
        {
            base.Update();

            // Pulled onto the portal's center first, snapping on once close, and only then warping out
            if (warpOutTime == null && portal != null)
            {
                FdPoint toCenter = portal.pos - character.pos;
                if (toCenter.Magnitude() <= PortalSnapDistance) character.pos = portal.pos;
                else character.pos += toCenter * PortalPullRate;
            }
            if (warpOutTime == null && (portal == null || character.pos == portal.pos))
            {
                warpOutTime = time;
                new Anim(character, character.GetRenderPos(), "warp_out");
            }

            if (time - warpOutTime >= VisibleFrames) visible = false;

            if (time == Duration && TryGetDestination(out WorldSection? warpSection, out FdPoint warpPos))
            {
                if (character.section != warpSection)
                {
                    character.charMusic.baseMusicName = warpSection.defaultMusicName;
                }
                character.MoveToSection(warpSection, warpPos);
                new Anim(character, character.GetRenderPos(), "warp_in", new AnimOptions { host = character });
                if (portal == null)
                {
                    new MirrorPortal(startSection, startPos, startCoords, character, warpSection, warpPos);
                    if (mirror != null) character.inventory.BreakItem(mirror);
                }
            }
            else if (time >= Duration + WarpInFrames)
            {
                character.ChangeState(new IdleState(character));
                character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.ResetComponent(new VelComponent(character), out character.velComponent);
            character.ResetComponent(new ZComponent(character), out character.zComponent);
            character.colliderComponent.disabled = true;
            character.RemoveBryanaRing();
        }

        public override void OnExit()
        {
            base.OnExit();
            character.colliderComponent.disabled = false;
        }

        public override string GetChangeToError()
        {
            if (!TryGetDestination(out _, out _)) return "Can't use that now";
            return base.GetChangeToError();
        }

        bool TryGetDestination([NotNullWhen(true)] out WorldSection? section, out FdPoint pos)
        {
            if (portal != null)
            {
                section = portal.destSection;
                pos = portal.destPos;
                return true;
            }
            return TryGetWarpDestination(character, out section, out pos);
        }

        // The battle bus drop spot, or the center of the circle the storm is closing to if the drop spot is in the storm.
        // That center is always a drop tile inside the current circle, unlike the current center, which can pass over walls while it moves
        public static bool TryGetWarpDestination(Character character, [NotNullWhen(true)] out WorldSection? section, out FdPoint pos)
        {
            BattleBusData battleBusData = character.battleBusData;
            section = battleBusData.dropSection;
            pos = battleBusData.dropPos;
            if (section == null) return false;

            if (WarpsToStormCenter(character))
            {
                Storm storm = character.world.storm;
                section = StormCenterPathing.GetTargetSection(character.world, storm.nextStormCenter);
                // Lands like a drop on that tile, since only that footprint is known to be clear of walls
                GridCoords coords = StormCenterPathing.GetTargetCoordsInSection(storm.nextStormCenter, section);
                pos = character.GetDropLandingPos(coords.i, coords.j);
            }
            return true;
        }

        public static bool WarpsToStormCenter(Character character)
        {
            BattleBusData battleBusData = character.battleBusData;
            return battleBusData.dropSection != null && character.world.storm.IsPosInStorm(battleBusData.dropPos, battleBusData.dropSection);
        }

        public override bool CanChangeTo(CharState newState)
        {
            return newState is IdleState;
        }
    }
}
