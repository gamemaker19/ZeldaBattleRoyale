using Shared;

namespace Royale2D
{
    // Hidden inside a bush: no collider, nothing drawn, and only the storm and the bush burning can hurt. A fresh direction press steps out
    // if the spot there is clear. Losing the bush (lifted or broken) drops the character out with a short invuln that also blocks attacking,
    // though whatever broke it hurts them first
    public class BushHideState : CharState
    {
        public const int EnterFrames = 60;
        const int SlideFrames = 8;
        public const int ExitTiles = 2;

        // Entering and exiting slide over a few frames rather than snapping, so the camera doesn't jump
        FdPoint slideStartPos;
        FdPoint slideEndPos;
        int slideStartTime;
        Direction? exitDir;

        readonly WorldSectionLayer layer;
        public readonly TileClumpInstance bush;
        // Came from an adjacent bush rather than from outside. Bots that see the hop notice who's inside
        public readonly bool hoppedIn;

        public BushHideState(Character character, TileClumpInstance bush, bool hoppedIn = false) : base(character)
        {
            this.bush = bush;
            this.hoppedIn = hoppedIn;
            layer = character.baseLayer;
            baseSpriteName = "char_idle";
            visible = false;
            // Storm bunnifying keeps the character hidden
            canEnterAsBunny = true;
            canTransitionToWinState = true;
            banPickups = true;
            // Taking the cape off would play its sound and give the hiding spot away
            keepsCape = true;
            enterVoiceSound = "hide";
        }

        public override void OnEnter()
        {
            base.OnEnter();
            PlayBushAnim();
            if (character.bryanaRing != null) character.parentComponent.RemoveChild(character.bryanaRing, true);
            StartSlide(character.pos + bush.GetCenterPos() - GetWallColliderCenter());
            character.colliderComponent.disabled = true;
            if (character.burnableComponent.burnTime > 0) character.burnableComponent.IgniteClump(bush);
        }

        void StartSlide(FdPoint endPos)
        {
            slideStartPos = character.pos;
            slideEndPos = endPos;
            slideStartTime = time;
        }

        // True once the slide has reached its end
        bool UpdateSlide()
        {
            int slideTime = Math.Min(time - slideStartTime, SlideFrames);
            character.pos = slideStartPos + (slideEndPos - slideStartPos) * slideTime / SlideFrames;
            return slideTime == SlideFrames;
        }

        public override void OnExit()
        {
            base.OnExit();
            character.colliderComponent.disabled = false;
            if (!IsBushStillThere()) character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
        }

        // Only leaving the bush, lifting it, hopping to another, dying and winning take a character out of it, unless it's gone
        public override bool CanChangeTo(CharState newState)
        {
            return newState is IdleState or LiftState or BushHideState or DeathState or WinState || !IsBushStillThere();
        }

        public bool CanBeHitBy(Damager damager)
        {
            return damager.damagerType == DamagerType.bushfire || !IsBushStillThere();
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState or BushHideState;
        }

        public override void Update()
        {
            base.Update();

            if (!IsBushStillThere())
            {
                character.ChangeState(new IdleState(character));
                return;
            }

            if (layer.GetTileFire(bush) is TileFire fire)
            {
                character.damagableComponent.ApplyDamage(Damagers.damagers[DamagerType.bushfire], fire.arsonist, null);
            }

            if (!UpdateSlide()) return;

            if (exitDir is Direction dir)
            {
                FinishExit(dir);
                return;
            }

            if (input.IsPressed(Control.Action))
            {
                LiftOut();
                return;
            }

            if (input.IsPressed(Control.Up)) TryExit(Direction.Up);
            else if (input.IsPressed(Control.Down)) TryExit(Direction.Down);
            else if (input.IsPressed(Control.Left)) TryExit(Direction.Left);
            else if (input.IsPressed(Control.Right)) TryExit(Direction.Right);
        }

        bool IsBushStillThere() => layer.IsTileClumpStillThere(bush);

        // Steps out onto the 2x2 tiles right next to the bush on that side, centered on them, if none of them are solid.
        // The slide there stays hidden, and the character only shows up once it's done
        void TryExit(Direction dir)
        {
            if (TryGetAdjacentBush(dir, out TileClumpInstance nextBush))
            {
                character.directionComponent.Change(dir);
                PlayBushAnim();
                character.ChangeState(new BushHideState(character, nextBush, hoppedIn: true));
                return;
            }

            GridCoords exitTopLeft = GetExitTopLeft(bush, dir);
            if (!IsExitOpen(layer, exitTopLeft)) return;

            FdPoint exitCenter = FdPoint.FromXY((exitTopLeft.j * 8) + (ExitTiles * 4), (exitTopLeft.i * 8) + (ExitTiles * 4));
            exitDir = dir;
            character.directionComponent.Change(dir);
            StartSlide(character.pos + exitCenter - GetWallColliderCenter());
            PlayBushAnim();
        }

        // Lifts the bush from inside, a way out that always works however the bush is surrounded.
        // Bunnies can't lift, so they break it instead
        void LiftOut()
        {
            if (character.bunnyComponent.isBunny)
            {
                layer.BreakTileClump(bush, character);
                if (character.ChangeState(new IdleState(character)))
                {
                    character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
                }
                return;
            }

            bool isBurning = layer.GetTileFire(bush) != null;
            if (!layer.TransformTileClump(bush))
            {
                character.section.TryCreateTileClumpPickup(bush, character.GetCenterPos());
            }
            var liftedTile = new LiftedTile(character, bush.GetCenterPos(), bush.tileClump, isBurning);
            if (character.ChangeState(new LiftState(character, liftedTile.liftableComponent)))
            {
                character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
            }
        }

        void FinishExit(Direction dir)
        {
            if (!character.ChangeState(new IdleState(character))) return;
            character.directionComponent.Change(dir);
            character.damagableComponent.StartAttackPreventingInvuln(DamagableComponent.RevealInvulnFrames);
        }

        // A free bush touching this one on that side and exactly lined up with it, so even a 1 tile offset doesn't count
        bool TryGetAdjacentBush(Direction dir, out TileClumpInstance nextBush)
        {
            GridCoords neighborCoords = dir switch
            {
                Direction.Up => new GridCoords(bush.i1 - 1, bush.j1),
                Direction.Down => new GridCoords(bush.i2 + 1, bush.j1),
                Direction.Left => new GridCoords(bush.i1, bush.j1 - 1),
                _ => new GridCoords(bush.i1, bush.j2 + 1),
            };

            nextBush = default;
            if (layer.GetTileClumpInstance(neighborCoords) is not TileClumpInstance neighbor) return false;

            bool linedUp = dir is Direction.Up or Direction.Down
                ? neighbor.j1 == bush.j1 && neighbor.j2 == bush.j2
                : neighbor.i1 == bush.i1 && neighbor.i2 == bush.i2;
            if (!linedUp || !neighbor.tileClump.HasTag(TileClumpTags.Bush) || GetHider(layer, neighbor, character) != null) return false;

            nextBush = neighbor;
            return true;
        }

        // Lined up with the clump's middle along the other axis
        public static GridCoords GetExitTopLeft(TileClumpInstance clump, Direction dir)
        {
            int middleI = clump.i1 + ((clump.GetTileHeight() - ExitTiles) / 2);
            int middleJ = clump.j1 + ((clump.GetTileWidth() - ExitTiles) / 2);
            return dir switch
            {
                Direction.Up => new GridCoords(clump.i1 - ExitTiles, middleJ),
                Direction.Down => new GridCoords(clump.i2 + 1, middleJ),
                Direction.Left => new GridCoords(middleI, clump.j1 - ExitTiles),
                _ => new GridCoords(middleI, clump.j2 + 1),
            };
        }

        public static bool IsExitOpen(WorldSectionLayer layer, GridCoords topLeft)
        {
            for (int i = topLeft.i; i < topLeft.i + ExitTiles; i++)
            {
                for (int j = topLeft.j; j < topLeft.j + ExitTiles; j++)
                {
                    if (layer.GetTileInstance(i, j) is not TileInstance tile || tile.collider != null) return false;
                    // No collider but not standable either: the water check would bounce the character back and forth, and pits would just pull them in
                    if (tile.tileData.HasTag(TileTag.Water) || tile.tileData.HasTag(TileTag.Pit) || tile.tileData.HasTag(TileTag.PitEntrance)) return false;
                }
            }
            return true;
        }

        FdPoint GetWallColliderCenter()
        {
            IntRect colliderRect = character.colliderComponent.GetWallColliderBoundingRect();
            return FdPoint.FromXY((colliderRect.x1 + colliderRect.x2) / 2, (colliderRect.y1 + colliderRect.y2) / 2);
        }

        void PlayBushAnim()
        {
            new Anim(character, bush.GetCenterPos(), bush.tileClump.GetBreakSpriteName(), new AnimOptions { soundName = bush.tileClump.breakSound });
        }

        // An idle character holding into a bush they could lift, with no one already hiding in it
        public static bool CanHideIn(Character character, TileClumpInstance bush)
        {
            return bush.tileClump.HasTag(TileClumpTags.Bush) && !character.IsBotOrTakeover() && GetHider(character.baseLayer, bush, character) == null;
        }

        public static Character? GetHider(WorldSectionLayer layer, TileClumpInstance bush, Character? ignoredCharacter = null)
        {
            List<Character> characters = layer.section.world.characters;
            for (int i = 0; i < characters.Count; i++)
            {
                Character other = characters[i];
                if (other != ignoredCharacter && other.charState is BushHideState hiding && hiding.layer == layer &&
                    hiding.bush.i1 == bush.i1 && hiding.bush.j1 == bush.j1)
                {
                    return other;
                }
            }
            return null;
        }
    }
}
