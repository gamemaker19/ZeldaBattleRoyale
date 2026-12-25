using Shared;

namespace Royale2D
{
    // Sometimes leaps out of water that something was thrown into. Splashes back in and is gone unless caught with a net first
    public class Fish : Actor
    {
        const int LeapDelayFrames = 45;
        // Per rupee or arrow tossed in. Based on shop prices: 20 rupees buy a bottled fish or 10 arrows, so either amount is 100%
        const int RupeeSpawnPercent = 5;
        const int ArrowSpawnPercent = 10;
        // Only nettable this close to the water, so a catch has to be timed to when it leaps out or falls back in
        static readonly Fd MaxCatchZ = 16;

        readonly ZComponent zComponent;
        readonly BoneFormComponent boneFormComponent;
        readonly string splashSpriteName;
        int leapDelayLeft = LeapDelayFrames;

        Fish(Actor thrown, string splashSpriteName) : base(thrown, thrown.pos, "fish")
        {
            this.splashSpriteName = splashSpriteName;
            visible = false;
            AddComponent(new ColliderComponent(this));
            AddComponent(new ShadowComponent(this, ShadowType.Small));
            boneFormComponent = AddComponent(new BoneFormComponent(this, AddComponent(new PoofComponent(this)), poofOnFirstCheck: true));
            // Back down right as the animation ends
            Fd leapZVel = -ZComponent.Gravity * sprite.GetAnimDuration() / 2;
            zComponent = AddComponent(new ZComponent(this, zVel: leapZVel, useGravity: true));
        }

        public static void TrySpawnFromThrow(Actor landed, string splashSpriteName)
        {
            bool wasThrown = landed.GetComponent<LiftableComponent>()?.isThrown == true || landed is FieldItem { wasTossed: true } or Collectable { wasTossed: true };
            if (!wasThrown) return;
            if (landed.rng.RandomRange(0, 99) < GetSpawnPercent(landed) || Debug.main?.alwaysSpawnFish == true) new Fish(landed, splashSpriteName);
        }

        // Rarer items are better bait, and so are more rupees or arrows. By default rarity, so the item switch doesn't change it
        static int GetSpawnPercent(Actor thrown)
        {
            if (thrown is Collectable collectable) return (collectable.rupeeGain * RupeeSpawnPercent) + (collectable.arrowGain * ArrowSpawnPercent);
            if (thrown is not FieldItem fieldItem) return 25;
            if (fieldItem.inventoryItem.itemType == ItemType.triforce) return 100;
            return ItemRarityChart.GetDefaultFrequency(fieldItem.inventoryItem.itemType) switch
            {
                ItemFrequency.Common => 50,
                ItemFrequency.Uncommon => 75,
                ItemFrequency.Rare or ItemFrequency.VeryRare => 100,
                _ => 25
            };
        }

        public override void Update()
        {
            if (leapDelayLeft > 0)
            {
                leapDelayLeft--;
                if (leapDelayLeft > 0) return;
                visible = true;
                Splash();
            }

            // Also on the frame it leaps out, so one in the twilight is bones before anything can catch it
            base.Update();
            if (!isDestroyed) RefreshSpriteKeepingFrame();
        }

        public override string GetSpriteNameToUse()
        {
            return boneFormComponent.GetSpriteName(base.GetSpriteNameToUse());
        }

        // Changing into bones mid-leap carries on from the same frame, since a refresh on its own restarts the animation
        void RefreshSpriteKeepingFrame()
        {
            SpriteInstance prevSpriteInstance = spriteInstance;
            RefreshSprite();
            if (spriteInstance != prevSpriteInstance) spriteInstance.ContinueFrom(prevSpriteInstance);
        }

        void Splash()
        {
            new Anim(this, pos, splashSpriteName, new AnimOptions { soundName = "walk water" });
        }

        public bool CanBeCaught()
        {
            return !isDestroyed && !boneFormComponent.isBone && leapDelayLeft == 0 && zComponent.z <= MaxCatchZ;
        }

        // Not left to the usual water landing, since at the water's edge the fish may not count as in the water
        public override bool TryInterceptLand()
        {
            Splash();
            DestroySelf();
            return true;
        }
    }
}
