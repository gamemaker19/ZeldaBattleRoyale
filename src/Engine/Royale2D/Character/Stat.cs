namespace Royale2D
{
    public enum StatType
    {
        Health,
        Magic,
        Rupee,
        Bomb,
        Arrow
    }

    public class Stat
    {
        public int value;
        public int maxValue;
        public int amountToAdd;
        public int addCooldown;
        public int addIncAmount;
        public int addTime;
        // The cooldown of the gain or deduction in progress, which a caller can set apart from the stat's default
        int currentAddCooldown;
        public int maxValueCap = 1000000;
        public StatType statType;
        public Character character;
        int soundTime;
        int deductRate;
        bool healGlow;

        // In countdown-display mode, value is always the true balance and changes instantly; only displayValue counts
        // toward it over time. This keeps logic (affordability, death drops, etc) from ever reading a mid-count value
        bool countdownDisplayOnly;
        public int displayValue;

        public Stat(StatType statType, Character character, int startValue, int maxValue, int addCooldown, int addIncAmount = 1, int maxValueCap = 1000000, bool countdownDisplayOnly = false)
        {
            this.statType = statType;
            this.character = character;
            this.value = startValue;
            this.displayValue = startValue;
            this.maxValue = maxValue;
            this.addCooldown = addCooldown;
            currentAddCooldown = addCooldown;
            this.addIncAmount = addIncAmount;
            this.maxValueCap = maxValueCap;
            this.countdownDisplayOnly = countdownDisplayOnly;
        }

        public void Update()
        {
            if (countdownDisplayOnly)
            {
                UpdateDisplayCountdown();
                return;
            }

            if (amountToAdd != 0)
            {
                addTime++;
                if (addTime >= currentAddCooldown)
                {
                    addTime = 0;
                    int valueBefore = value;
                    for (int i = 0; i < addIncAmount; i++)
                    {
                        if (amountToAdd > 0)
                        {
                            amountToAdd--;
                            value++;
                        }
                        else if (amountToAdd < 0)
                        {
                            amountToAdd++;
                            value--;
                        }
                        if (value > maxValue)
                        {
                            value = maxValue;
                            amountToAdd = 0;
                            break;
                        }
                        else if (value < 0)
                        {
                            value = 0;
                            amountToAdd = 0;
                            break;
                        }
                    }
                    if (statType == StatType.Health) character.PlaySoundIfMain("life refill");
                    else if (statType == StatType.Magic) character.PlaySoundIfMain("magic meter 1");
                    if (value > valueBefore && healGlow) character.OnStatGained(statType);
                    if (amountToAdd <= 0) healGlow = false;
                }
                PlayWalletSound();
            }
            else
            {
                soundTime = 0;
            }
        }

        void UpdateDisplayCountdown()
        {
            if (displayValue == value)
            {
                soundTime = 0;
                addTime = addCooldown;
                return;
            }

            addTime++;
            if (addTime >= addCooldown)
            {
                addTime = 0;
                int diff = value - displayValue;
                int step = Math.Min(addIncAmount, Math.Abs(diff));
                displayValue += diff > 0 ? step : -step;
            }
            PlayWalletSound();
        }

        void PlayWalletSound()
        {
            if (statType != StatType.Rupee) return;
            if (soundTime == 0)
            {
                character.PlaySoundIfMain("wallet 1");
            }
            soundTime++;
            if (soundTime > 5) soundTime = 0;
        }

        void ChangeValueClamped(int amount)
        {
            value = Math.Clamp(value + amount, 0, maxValue);
        }

        public void AddImmediate(int amount)
        {
            value += amount;
            if (value > maxValue) value = maxValue;
            displayValue = value;
        }

        public void AddOverTime(int amount, bool showHealGlow = false, int cooldown = -1)
        {
            if (countdownDisplayOnly)
            {
                ChangeValueClamped(amount);
                return;
            }
            if (showHealGlow) healGlow = true;
            StartAddCooldown(cooldown == -1 ? addCooldown : cooldown);
            amountToAdd += amount;
        }

        // A change joining one in progress keeps the slower cooldown, so a quick heal mid-potion doesn't speed up the potion's refill
        void StartAddCooldown(int cooldown)
        {
            currentAddCooldown = amountToAdd != 0 ? Math.Max(currentAddCooldown, cooldown) : cooldown;
            addTime = currentAddCooldown;
        }

        public void DeductImmediate(int amount)
        {
            value -= amount;
            if (value < 0) value = 0;
            displayValue = value;
        }

        public void DeductOverTime(int amount)
        {
            if (countdownDisplayOnly)
            {
                ChangeValueClamped(-amount);
                return;
            }
            StartAddCooldown(addCooldown);
            amountToAdd -= amount;
        }

        // Unlike DeductOverTime, this is to be called every frame
        public void DeductAtRate(int everyNFrames)
        {
            DeductAtRate(everyNFrames, ref deductRate);
        }

        // For a drain that can run alongside others, which would throw each other's timing off sharing one counter
        public void DeductAtRate(int everyNFrames, ref int frameCounter)
        {
            frameCounter++;
            if (frameCounter >= everyNFrames)
            {
                frameCounter = 0;
                DeductImmediate(1);
            }
        }

        public void Empty()
        {
            value = 0;
            displayValue = 0;
            amountToAdd = 0;
            healGlow = false;
        }

        public void FillMax(int cooldown = -1)
        {
            int rest = maxValue - value;
            AddOverTime(rest, cooldown: cooldown);
        }

        // Cancels any gain still being added over time. Pending deductions are left alone
        public void StopAddingOverTime()
        {
            if (amountToAdd > 0) amountToAdd = 0;
            healGlow = false;
        }

        // Where the value ends up once pending adds and deductions finish
        public int GetTargetValue()
        {
            return Math.Clamp(value + amountToAdd, 0, maxValue);
        }

        public bool IsMax()
        {
            return value == maxValue;
        }

        public bool IsChanging()
        {
            return amountToAdd > 0;
        }

        public bool IsHealGlowing()
        {
            return healGlow && amountToAdd > 0;
        }

        public void IncreaseMaxValue(int amount)
        {
            if (maxValue >= maxValueCap) return;
            maxValue += amount;
        }
    }
}
