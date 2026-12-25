namespace Royale2D
{
    public class ShadowComponent : Component
    {
        public ShadowType shadow;
        public int? yOffset;
        // For actors whose frames are different sprites rather than animation, i.e. field items, so the shadow doesn't bob on animated ones
        bool useCurrentFrameHeight;

        public ShadowComponent(Actor actor, ShadowType shadow, int? yOffset = null, bool disabled = false, bool useCurrentFrameHeight = false) : base(actor)
        {
            this.shadow = shadow;
            this.yOffset = yOffset;
            this.disabled = disabled;
            this.useCurrentFrameHeight = useCurrentFrameHeight;
        }

        public override void Render(Drawer drawer)
        {
            string shadowSpriteName = "";
            if (shadow == ShadowType.Small) shadowSpriteName = "shadow_small";
            else if (shadow == ShadowType.Large)
            {
                // The palette shader shows mail color on the character itself, so the shadow only needs to when it didn't load
                int mailLevel = Assets.GetShader("palette") == null && actor is Character chr ? chr.inventory.MailLevel() : 0;
                shadowSpriteName = mailLevel switch
                {
                    2 => "shadow_red",
                    1 => "shadow_blue",
                    _ => "shadow"
                };
            }
            if (shadowSpriteName != "")
            {
                Point shadowPos = GetShadowPos();
                Assets.GetSprite(shadowSpriteName).Render(drawer, shadowPos, 0, ZIndex.FromLayerIndex(actor.GetBaseRenderLayerIndex(),actor.zLayerOffset - 1));
            }
        }

        // Shadow is special. Unlike most places, it renders at the "real" actor pos and not the render pos
        public Point GetShadowPos()
        {
            if (yOffset != null)
            {
                int yOff = 0;
                if (actor is Character chr && (chr.dir == Direction.Left || chr.dir == Direction.Right) && chr.charState is not LandState)
                {
                    yOff = 1;
                }

                return actor.pos.ToFloatPoint().AddXY(0, yOffset.Value + yOff);
            }
            Frame frame = useCurrentFrameHeight ? actor.spriteInstance.GetCurrentFrame() : actor.sprite.frames[0];
            return actor.pos.ToFloatPoint().AddXY(0, frame.rect.h / 2.0f);
        }
    }
}
