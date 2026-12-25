namespace Royale2D
{
    // A fake death: looks and plays out like a real one, but the character stays in the match and, after a countdown, comes back where
    // the magic mirror would warp them with their spawn loadout. Nothing can hurt them meanwhile. See Character.WillRespawnOnDeath
    public class RespawnState : DeathState
    {
        public const int RespawnFrames = 5 * 60;
        bool respawned;

        public RespawnState(Character character, DamagerType damagerType, Character? killer, bool vanish) : base(character, damagerType, killer, vanish)
        {
        }

        public string GetCountdownText()
        {
            int secondsLeft = Math.Max(1, (RespawnFrames - time + 59) / 60);
            return StringConcatCache.Get(StringConcatCache.Get("Respawn in ", secondsLeft), secondsLeft == 1 ? " second" : " seconds");
        }

        public override void Update()
        {
            base.Update();
            if (time >= RespawnFrames && !respawned) Respawn();
        }

        // Unlike the mirror's warp, no warp in anim, so the two can be told apart
        void Respawn()
        {
            if (MagicMirrorState.TryGetWarpDestination(character, out WorldSection? section, out FdPoint pos))
            {
                if (character.section != section) character.charMusic.baseMusicName = section.defaultMusicName;
                character.MoveToSection(section, pos);
            }
            for (int i = 0; i < disabledComponents.Count; i++)
            {
                disabledComponents[i].disabled = false;
            }
            // The death held the character at its height
            character.ResetComponent(new ZComponent(character), out character.zComponent);
            character.renderAirborneAbove = false;
            character.world.GiveRespawnLoadout(character);

            respawned = true;
            character.ChangeState(new IdleState(character));
            character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
            if (character.IsBotOrTakeover()) character.bot.DropBehaviorNode();
        }

        public override bool CanChangeTo(CharState newState)
        {
            return respawned && newState is IdleState or SwimState or SwimJumpState;
        }
    }
}
