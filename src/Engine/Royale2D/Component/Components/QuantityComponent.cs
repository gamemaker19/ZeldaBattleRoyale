namespace Royale2D
{
    public class QuantityComponent : Component
    {
        public int quantity;
        string quantityText;

        public QuantityComponent(Actor actor, int quantity) : base(actor)
        {
            this.quantity = quantity;
            quantityText = quantity.ToString();
        }

        public void SetQuantity(int quantity)
        {
            if (this.quantity == quantity) return;
            this.quantity = quantity;
            quantityText = quantity.ToString();
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            Point renderPos = actor.GetRenderFloatPos();
            drawer.DrawText(quantityText, renderPos.x + 1, renderPos.y + 3, fontType: FontType.NumberWorld, zIndex: actor.GetRenderZIndex(ZIndex.DrawboxOffsetUI));
        }
    }
}
