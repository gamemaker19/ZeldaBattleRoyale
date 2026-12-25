namespace Royale2D
{
    public class WorldNumber : Actor
    {
        public int number;
        readonly string numberText;

        public WorldNumber(WorldSection section, FdPoint pos, int number) : base(section, pos, "empty")
        {
            this.number = number;
            numberText = number.ToString();
        }

        public override void Update()
        {
            base.Update();
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            drawer.DrawText(numberText, pos.x.floatVal, pos.y.floatVal, AlignX.Center, AlignY.Middle, FontType.NumberHUD);
        }
    }
}
