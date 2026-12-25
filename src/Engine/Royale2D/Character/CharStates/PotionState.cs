namespace Royale2D
{
    public class PotionState : CharState
    {
        // So mashing Attack mid-fight doesn't throw away a potion just drunk
        const int CancelableTime = 10;

        bool healMagic;
        bool healLife;
        readonly string[] potionDrawboxTags;
        string potionDrawboxTag;
        // Fixed when drinking starts, so gaining or losing health/magic mid-drink doesn't refill the bottle
        int estimatedDrinkTime;
        const int StartFrames = 60;
        bool drinking;
        int drinkStartTime;
        // The potion isn't used up until the drink starts, so being hit during the start keeps it
        public InventoryItem? unusedPotion;

        public PotionState(Character character, bool healMagic, bool healLife) : base(character)
        {
            baseSpriteName = PlaytestFlags.PotionStartAnim ? "char_potion_start" : "char_potion";
            softCollidable = true;
            this.healMagic = healMagic;
            this.healLife = healLife;
            potionDrawboxTags = healMagic && healLife ? BlueTags : healMagic ? GreenTags : RedTags;
            potionDrawboxTag = potionDrawboxTags[0];
            if (PlaytestFlags.PotionStartAnim) unusedPotion = character.inventory.selectedItem;
            enterVoiceSound = "potion";
        }

        static readonly string[] GreenTags = ["green", "green2", "green3"];
        static readonly string[] RedTags = ["red", "red2", "red3"];
        static readonly string[] BlueTags = ["blue", "blue2", "blue3"];

        public override void Update()
        {
            base.Update();
            if (!drinking)
            {
                // Canceling here keeps the potion, since it isn't used up until the drink starts
                if (PlaytestFlags.PotionCancelable && UpdateCancel(CancelableTime)) return;
                if (time < StartFrames) return;
                // Checked again since something else (i.e. a fairy) may have filled health/magic during the start, which would waste the potion
                string? useError = unusedPotion?.item.getUseError?.Invoke(character);
                if (!string.IsNullOrEmpty(useError)) character.AddErrorText(useError);
                // i.e. gone from the inventory during the start
                if (unusedPotion == null || useError != null || !character.inventory.UseUpItem(unusedPotion))
                {
                    ChangeState(new IdleState(character));
                    return;
                }
                unusedPotion = null;
                StartDrinking();
                return;
            }
            UpdatePotionDrawbox();
            if (PlaytestFlags.PotionCancelable && UpdateCancel(drinkStartTime + CancelableTime)) return;
            if (healMagic && character.magic.IsChanging())
            {
                return;
            }
            if (healLife && character.health.IsChanging())
            {
                return;
            }
            ChangeState(new IdleState(character));
        }

        public override void OnEnter()
        {
            base.OnEnter();
            character.tagsToHide.Remove(potionDrawboxTag);
            // The refill would keep the ring up, and the drink couldn't be interrupted
            if (healMagic) character.RemoveBryanaRing();
            if (!PlaytestFlags.PotionStartAnim) StartDrinking();
        }

        void StartDrinking()
        {
            drinking = true;
            drinkStartTime = time;
            baseSpriteName = "char_potion";
            if (healMagic)
            {
                estimatedDrinkTime = Math.Max(estimatedDrinkTime, GetFillTime(character.magic));
                character.magic.FillMax();
            }
            if (healLife)
            {
                int cooldown = PlaytestFlags.SlowPotionHeal ? SlowHealthRefillCooldown : -1;
                estimatedDrinkTime = Math.Max(estimatedDrinkTime, GetFillTime(character.health, cooldown));
                character.health.FillMax(cooldown);
            }
        }

        const int SlowHealthRefillCooldown = 15;

        static int GetFillTime(Stat stat, int cooldown = -1)
        {
            if (cooldown == -1) cooldown = stat.addCooldown;
            int ticks = (stat.maxValue - stat.value + stat.addIncAmount - 1) / stat.addIncAmount;
            // The first tick lands on the first frame
            return ticks == 0 ? 0 : (ticks - 1) * cooldown + 1;
        }

        void UpdatePotionDrawbox()
        {
            if (estimatedDrinkTime <= 0) return;
            int stage = Math.Min((time - drinkStartTime) * potionDrawboxTags.Length / estimatedDrinkTime, potionDrawboxTags.Length - 1);
            string tag = potionDrawboxTags[stage];
            if (tag == potionDrawboxTag) return;
            character.tagsToHide.Add(potionDrawboxTag);
            character.tagsToHide.Remove(tag);
            potionDrawboxTag = tag;
        }

        public override void OnExit()
        {
            base.OnExit();
            character.tagsToHide.Add(potionDrawboxTag);
            // Left alone before the drink starts, since any refill then is from something else, i.e. a fairy
            if (!drinking) return;
            // Only matters if interrupted (i.e. hit) before the refill finished, since a normal exit waits for it to complete
            character.health.StopAddingOverTime();
            character.magic.StopAddingOverTime();
        }
    }
}
