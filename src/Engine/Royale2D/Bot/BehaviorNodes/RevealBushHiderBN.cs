namespace Royale2D
{
    // Run by CombatBN when its target hides in a bush: walks into the bush and cuts or lifts it to get them out.
    // Bots that weren't already fighting the hider never start this, so to them hiding works
    public class RevealBushHiderBN : BehaviorNode
    {
        readonly Character target;
        readonly WorldSection section;
        BotClumpBreaker breaker;
        MoveBN moveBN;

        public RevealBushHiderBN(Bot bot, Character target, TileClumpInstance bush) : base(bot)
        {
            this.target = target;
            section = bot.character.section;
            StartOn(bush, out breaker, out moveBN);
        }

        void StartOn(TileClumpInstance bush, out BotClumpBreaker breaker, out MoveBN moveBN)
        {
            breaker = new BotClumpBreaker(bot, bush);
            moveBN = new MoveBN(bot, BotClumpBreaker.GetFarSideCoords(character, bush), section, debugReason: "reveal bush hider");
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (target.charState is not BushHideState hiding)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            // Bunnies can't swing or lift, so there's no way in
            if (character.section != section || target.section != section || character.bunnyComponent.isBunny)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            // The target hopped to another bush
            if (hiding.bush.i1 != breaker.clump.i1 || hiding.bush.j1 != breaker.clump.j1)
            {
                StartOn(hiding.bush, out breaker, out moveBN);
            }

            if (breaker.TryAddInputs(inputs)) return inputs;

            if (breaker.UpdateGivenUp(moveBN))
            {
                bot.BotLog($"Gave up on {target.player.name}, couldn't get them out of their bush");
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            return moveBN.status == BehaviorStatus.Done ? inputs : moveBN.Update();
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }
    }
}
