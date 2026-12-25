using Shared;

namespace Royale2D
{
    public class MasterSwordPullState : CharState
    {
        Actor? origSword;
        Actor? spark1;
        Actor? spark2;
        Actor? sword;
        int iterCount;
        bool frameAlt;
        int state;
        int stateTime;
        MasterSwordPedestal masterSwordPedestal;
        float iterTime;
        // The character turns right once the sword is out, mid-blast
        bool pulledFacingUp;
        const int CancelableTime = 60;

        public MasterSwordPullState(Character character, MasterSwordPedestal masterSwordPedestal) : base(character)
        {
            baseSpriteName = "char_msword_pull";
            this.masterSwordPedestal = masterSwordPedestal;
            superArmor = true;
            enterVoiceSound = "pull";
        }

        public override void Update()
        {
            base.Update();
            stateTime++;

            // Bots never cancel, since their combat can press Attack mid-pull. The wait, hint included, keeps the pull music from being spammed
            if (PlaytestFlags.MasterSwordPullCancelable && state < 4 && time >= CancelableTime && !character.IsBotOrTakeover() && UpdateCancel()) return;

            // The jingle's notes are 72 frames (1.2s) apart, starting with the second note 216 frames (3.6s) after the pull starts
            if (state == 0)
            {
                // The second note of the jingle
                if (stateTime >= 216)
                {
                    state = 1;
                    stateTime = 0;
                    spark1?.DestroySelf();
                    spark1 = null;
                    spark2 = CreateSparkle("particle_pull_sword_2");
                }
            }
            else if (state == 1)
            {
                // The third note of the jingle
                if (stateTime >= 72)
                {
                    state = 2;
                    stateTime = 0;
                }
            }
            else if (state == 2)
            {
                // The fourth note of the jingle
                if (stateTime >= 72)
                {
                    state = 3;
                    stateTime = 0;
                }
            }
            else if (state == 3)
            {
                // The fifth (last) note of the jingle
                if (stateTime >= 72)
                {
                    state = 4;
                    stateTime = 0;
                    character.frameSpeed = 1;
                    swordGetFrame = character.sprite.GetAnimDuration();
                }
            }
            else if (state == 4)
            {
                if (stateTime >= swordGetFrame && sword == null && !once)
                {
                    once = true;
                    origSword?.DestroySelf();
                    origSword = null;
                    spark2?.DestroySelf();
                    spark2 = null;
                    character.PlaySound("sword shine 1");
                    sword = new Actor(character, character.pos.AddXY(5, -12), "master_sword_flash");
                    // The pull can start facing any direction, but always ends the same way
                    character.directionComponent.Change(Direction.Right);
                    baseSpriteName = "char_item_get";
                    masterSwordPedestal.Pull();
                    int slot = character.inventory.ClaimCollectSlot(ItemType.sword2);
                    InventoryItem masterSword = new InventoryItem(ItemType.sword2);
                    character.world.masterSwordTracker.item = masterSword;
                    character.inventory.AddItem(masterSword, slot);
                    character.world.hud.AddEventEntry(character.player.displayName + " claimed the Master Sword", character);
                }
                if (stateTime > swordGetFrame + 29)
                {
                    state = 5;
                    stateTime = 0;
                }
            }
            else if (state == 5)
            {
                if (stateTime > PlaytestFlags.MasterSwordPullEndHoldFrames)
                {
                    state = 6;
                    stateTime = 0;
                    ChangeState(new IdleState(character));
                }
            }
        }

        // On the fifth note, the char_msword_pull anim plays (frameSpeed is 0 before), then the sword is pulled out with a ching
        // once it ends, and the dazzle blasts outward like shrapnel just before
        int swordGetFrame;
        int FifthNoteBlastStartFrame => swordGetFrame - 3;
        const int FifthNoteBlastFrames = 15;
        const float DazzleBlastSpeed = 16;

        // Lines reach up to 4x the mag, so 25/50/75/100px on the second to fifth notes
        static float GetDazzleMag(int note)
        {
            return 6.25f * (note - 1);
        }

        // States 1-3 start on the second to fourth notes of the jingle, state 4 on the fifth, which flickers until the blast
        bool ShowsFlickeringDazzleLines()
        {
            return state is >= 1 and <= 3 || (state == 4 && stateTime < FifthNoteBlastStartFrame);
        }

        public override void RenderUpdate()
        {
            base.RenderUpdate();
            if (ShowsFlickeringDazzleLines())
            {
                iterTime += Game.spfConst;
                if (iterTime > 0.1)
                {
                    iterCount++;
                    if (iterCount > 2) iterCount = 0;
                    frameAlt = !frameAlt;
                    iterTime = 0;
                }
            }
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            if (ShowsFlickeringDazzleLines())
            {
                // Grows with each note for drama
                RenderDazzleLines(drawer, GetDazzleMag(state + 1));
            }
            if (state == 4)
            {
                int blastTime = stateTime - FifthNoteBlastStartFrame;
                float blastDist = blastTime * DazzleBlastSpeed;
                if (blastTime >= 0 && blastTime < FifthNoteBlastFrames && blastDist < GetDistToFarthestScreenCorner(GetDazzleOrigin()))
                {
                    // Starts at the fifth note's full line length
                    RenderDazzleRays(drawer, blastDist, GetDazzleMag(5) * 4);
                }

                float flashSeconds = stateTime / 60f;
                float alpha = -1;
                if (flashSeconds < 0.5f)
                {
                    alpha = flashSeconds * 2;
                }
                else if (flashSeconds < 1)
                {
                    alpha = (1 - flashSeconds) * 2;
                }
                if (alpha != -1)
                {
                    if (character.IsSpecChar())
                    {
                        Rect screenRect = drawer.GetScreenRect();
                        drawer.DrawRect(
                            screenRect.x1,
                            screenRect.y1,
                            screenRect.x2,
                            screenRect.y2,
                            true,
                            new SFML.Graphics.Color(255, 255, 255, (byte)(int)(alpha * 255)),
                            1,
                            zIndex: ZIndex.FxGlobalAbove
                        );
                    }
                }
            }
        }

        // Facing up, the character's body is in front of the sword, so the sparkle goes behind them
        Anim CreateSparkle(string spriteName)
        {
            var sparkle = new Anim(character, GetEffectOrigin(), spriteName, new AnimOptions { destroyOnAnimOver = false });
            if (character.dir == Direction.Up) sparkle.zLayerOffset = ZIndex.LayerOffsetActorBelow;
            return sparkle;
        }

        ZIndex GetDazzleZIndex()
        {
            return pulledFacingUp ? character.GetRenderZIndex(-1) : ZIndex.FxGlobalAbove;
        }

        FdPoint GetEffectOrigin()
        {
            return masterSwordPedestal.pos.AddXY(0, 8);
        }

        Point GetDazzleOrigin()
        {
            return GetEffectOrigin().ToFloatPoint();
        }

        // Half the 8 directions at a time, alternating, each line growing out in steps of mag
        void RenderDazzleLines(Drawer drawer, float mag)
        {
            Point origin = GetDazzleOrigin();
            ZIndex zIndex = GetDazzleZIndex();
            for (int i = 0; i < 8; i++)
            {
                if (i % 2 != (frameAlt ? 1 : 0)) continue;
                float xDist = mag * MyMath.CosD(i * 45);
                float yDist = mag * MyMath.SinD(i * 45);
                int iters = iterCount + (i % 2);
                Point end = new Point(origin.x + xDist * (iters + 1), origin.y + yDist * (iters + 1));

                drawer.DrawLine(origin.x, origin.y, end.x, end.y, SFML.Graphics.Color.White, 1, zIndex: zIndex);
            }
        }

        // All 8 directions at once with no flicker, each a same length segment starting startDist out from the origin
        // Once the rays start past this they're all off screen
        float GetDistToFarthestScreenCorner(Point origin)
        {
            Camera camera = character.world.camera;
            Point camPos = camera.pos;
            float dx = Math.Abs(origin.x - camPos.x) + camera.halfViewW;
            float dy = Math.Abs(origin.y - camPos.y) + camera.halfViewH;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        void RenderDazzleRays(Drawer drawer, float startDist, float length)
        {
            Point origin = GetDazzleOrigin();
            ZIndex zIndex = GetDazzleZIndex();
            for (int i = 0; i < 8; i++)
            {
                float cos = MyMath.CosD(i * 45);
                float sin = MyMath.SinD(i * 45);
                drawer.DrawLine(origin.x + cos * startDist, origin.y + sin * startDist, origin.x + cos * (startDist + length), origin.y + sin * (startDist + length),
                    SFML.Graphics.Color.White, 1, zIndex: zIndex);
            }
        }

        public override void OnEnter()
        {
            base.OnEnter();
            pulledFacingUp = character.dir == Direction.Up;
            // Lines up with the blade, which is centered on the pedestal. From the side, the feet line up with the pedestal's base
            if (character.dir is Direction.Up or Direction.Down)
            {
                character.ChangePos(new FdPoint(masterSwordPedestal.pos.x, character.pos.y));
            }
            else
            {
                character.ChangePos(new FdPoint(character.pos.x, masterSwordPedestal.pos.y));
            }
            spark1 =CreateSparkle("particle_pull_sword_1");
            // The new sprite instance is otherwise only created in PostUpdate, which would reset frameSpeed back to 1
            character.RefreshSprite();
            character.frameSpeed = 0;
            masterSwordPedestal.puller = character;
        }

        public override void OnExit()
        {
            base.OnExit();
            spark1?.DestroySelf();
            spark2?.DestroySelf();
            sword?.DestroySelf();
            masterSwordPedestal.puller = null;
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }
    }
}
