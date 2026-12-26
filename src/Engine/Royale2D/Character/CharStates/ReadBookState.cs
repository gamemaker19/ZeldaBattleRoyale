namespace Royale2D
{
    // Book of Mudora: reads a random tip in a dialog, holding the book up. Each page read refills some magic
    public class ReadBookState : DialogState
    {
        const int MagicRefillPerPage = 1;

        readonly List<string> tip;

        public ReadBookState(Character character) : this(character, character.world.tips.GetRandomTip())
        {
        }

        ReadBookState(Character character, List<string> tip) : base(character, new Dialog(tip.ToArray()), null)
        {
            this.tip = tip;
            baseSpriteName = "char_read_book";
            disableFlipX = true;
            enterVoiceSound = "";
        }

        // Skipped once full, so the refill sound doesn't play for nothing
        protected override void OnPageRead()
        {
            // Sorry Link, I can't give credit. Come back when you're a little, mmm, RICHER!
            if (tip == Tips.MorshuAdTip) return;

            Stat magic = character.magic;
            int refill = tip == Tips.FullMagicTip ? magic.maxValue : MagicRefillPerPage;
            if (magic.GetTargetValue() < magic.maxValue) magic.AddOverTime(refill);
        }
    }
}
