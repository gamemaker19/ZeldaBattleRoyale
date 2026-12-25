namespace Royale2D
{
    public class CollectableComponent : Component
    {
        public int healthGain;
        public int magicGain;
        public int rupeeGain;
        public int arrowGain;

        public int hideTime;
        public bool shouldFade;
        public int delay;
        public bool collected = false;
        public bool mustLandBeforeCollect;
        bool landed;

        public int time;
        
        public CollectableComponent(Actor actor, bool shouldFade, int delay = 0, int healthGain = 0, int magicGain = 0, int rupeeGain = 0, int arrowGain = 0)
            : base(actor)
        {
            this.shouldFade = shouldFade;
            this.healthGain = healthGain;
            this.magicGain = magicGain;
            this.rupeeGain = rupeeGain;
            this.arrowGain = arrowGain;
            this.delay = delay;
        }

        public override void Update()
        {
            base.Update();

            time++;

            // Latched here in the simulation, which also keeps a later bounce from making it uncollectable again
            if (mustLandBeforeCollect && !landed && actor.GetComponent<ZComponent>()?.HasLanded() != false)
            {
                landed = true;
            }

            if (shouldFade)
            {
                if (time > 10 * 60)
                {
                    hideTime++;
                    if (hideTime > 1)
                    {
                        actor.visible = !actor.visible;
                        hideTime = 0;
                    }
                }
                if (time > 13 * 60)
                {
                    actor.DestroySelf();
                }
            }
        }

        public void Collect(Character character)
        {
            if (!CanCollect() || !character.CanCollect(this)) return;
            collected = true;
            character.Collect(this);
            // Only part of it fit, so the rest stays on the ground
            if (rupeeGain > 0 || arrowGain > 0)
            {
                collected = false;
                actor.GetComponent<QuantityComponent>()?.SetQuantity(rupeeGain + arrowGain);
                return;
            }
            actor.DestroySelf();
        }

        public bool CanCollect()
        {
            if (time < delay) return false;
            if (collected) return false;
            ZComponent? zComponent = actor.GetComponent<ZComponent>();
            if (zComponent != null && zComponent.IsRising()) return false;
            if (mustLandBeforeCollect && !landed) return false;
            return true;
        }
    }
}
