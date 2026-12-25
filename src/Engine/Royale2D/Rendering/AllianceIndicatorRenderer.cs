using Color = SFML.Graphics.Color;

namespace Royale2D
{
    public static class AllianceIndicatorRenderer
    {
        const int TriangleHalfWidth = 4;
        const int TriangleHeight = 5;
        const int TriangleYOffset = 22;
        const int SelfTriangleYOffset = 16;
        const int SelfBushTriangleYDrop = 16;
        // Above everything in the world, roofs and the master sword over its holder included, so allies can always be found
        static readonly ZIndex IndicatorZIndex = ZIndex.FromLayerIndex(ZIndex.LayerIndexFxGlobal, ZIndex.LayerOffsetEverythingAbove);

        public static void Render(Drawer drawer, Character character)
        {
            bool isSelf = character == character.world.specCharacter && !character.world.IsSpectatingTeammate();
            if (!ShouldRender(character, isSelf)) return;

            Color color = isSelf ? Colors.SelfIndicatorColor : Colors.AllyColor;
            Point renderPos = character.GetRenderFloatPos();
            float x = renderPos.x;
            float y = renderPos.y - (isSelf ? SelfTriangleYOffset : TriangleYOffset);
            if (isSelf && character.IsHiddenInBush()) y += SelfBushTriangleYDrop;

            drawer.DrawPolygon(
                [
                    new Point(x, y),
                    new Point(x - TriangleHalfWidth, y - TriangleHeight),
                    new Point(x + TriangleHalfWidth, y - TriangleHeight)
                ],
                color,
                fill: true,
                IndicatorZIndex
            );
        }

        static bool ShouldRender(Character character, bool isSelf)
        {
            if (!character.IsAlive()) return false;
            if (Debug.main?.showAllAllianceIndicators == true) return true;
            if (isSelf)
            {
                return character.IsHiddenInBush() || ((character.world.IsGladiator() || character.world.monoSkinName != null) && AnotherCharacterSharesSkin(character));
            }
            return character.IsAlliedWith(character.world.specCharacter);
        }

        static bool AnotherCharacterSharesSkin(Character character)
        {
            foreach (Character other in character.world.characters)
            {
                if (other != character && other.skin == character.skin) return true;
            }
            return false;
        }
    }
}
