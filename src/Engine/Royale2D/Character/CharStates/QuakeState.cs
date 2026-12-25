using Shared;

namespace Royale2D
{
    public class QuakeState : CharState
    {
        public const int Radius = 128;
        public const int MagicCost = 8;
        const int BunnySeconds = 8;
        const int StunSeconds = 2;
        // Durations scale down linearly with distance, reaching these percents of full duration at the edge of the radius
        const int BunnyEdgePercent = 10;
        const int StunEdgePercent = 50;

        Actor? quakeLightning;
        readonly NoAllocList<ColliderComponent> nearbyColliderComponents = new();

        public QuakeState(Character character) : base(character)
        {
            baseSpriteName = "char_quake";
            disableFlipX = true;
            magicCost = MagicCost;
            enterSound = "medallion";
            enterVoiceSound = "quake";
            enterSoundTiedToState = true;
            superArmor = true;
        }

        public override void Update()
        {
            base.Update();

            intangible = character.frameIndex >= 11 && character.frameIndex <= 41;
            character.zComponent.z = character.spriteInstance.GetCurrentFrame().GetZTagHeight() ?? 0;

            if (character.IsAnimOver())
            {
                if (quakeLightning == null)
                {
                    character.PlaySound("ram");
                    PlayStateSound("quake 1");
                    quakeLightning = new Anim(character, character.pos.AddXY(-13, -6), "quake_lightning", new AnimOptions { renderFxAbove = true });
                    ShakeNearbyTrees();
                    character.shakeComponent.disabled = false;
                }
                else
                {
                    character.cameraShakeComponent.Shake(1, 1, 3);
                }
            }
            if (quakeLightning != null)
            {
                ApplyQuakeToFoes();
                if (quakeLightning.IsAnimOver())
                {
                    Complete();
                }
            }
        }

        public override void AddBotDanger(BotDangerZones botDangerZones)
        {
            botDangerZones.AddMedallion(character, Radius, DamagerType.quake);
        }

        // Applied every frame while the quake lasts, keeping foes stuck in place until it ends
        void ApplyQuakeToFoes()
        {
            using var nearbyContext = nearbyColliderComponents.Use();
            List<ColliderComponent> nearbyResults = nearbyContext.list;

            int x = character.pos.x.intVal;
            int y = character.pos.y.intVal;
            IntRect queryRect = new IntRect(x - Radius, y - Radius, x + Radius, y + Radius);
            character.section.colliderGrid.GetColliderComponents(nearbyResults, queryRect, character.section);

            Damager damager = Damagers.damagers[DamagerType.quake];
            foreach (ColliderComponent cc in nearbyResults)
            {
                if (cc.actor is not Character foe) continue;
                if (foe.IsAlliedWith(character)) continue;
                if (!foe.CanReceiveHitNow(damager)) continue;

                int dist = character.pos.DistanceTo(foe.GetRenderPos()).intVal;
                if (dist > Radius) continue;

                foe.bunnyComponent.Bunnify(GetFalloffDuration(BunnySeconds * 60, dist, BunnyEdgePercent), character, keepLonger: true);

                int stunTime = GetFalloffDuration(StunSeconds * 60, dist, StunEdgePercent);
                if (foe.charState is StunState stunState)
                {
                    stunState.ResetStunTime(stunTime);
                }
                else
                {
                    foe.ChangeState(new StunState(foe, FdPoint.Zero, stunTime));
                }
            }
        }

        void ShakeNearbyTrees()
        {
            List<ShakableTree> trees = character.section.shakableTrees;
            for (int i = 0; i < trees.Count; i++)
            {
                if (character.pos.DistanceTo(trees[i].clumpInstance.GetCenterPos()).intVal > Radius) continue;
                trees[i].Shake(character, allowItem: true);
            }
        }

        static int GetFalloffDuration(int fullDuration, int dist, int edgePercent)
        {
            int percent = 100 - ((100 - edgePercent) * dist / Radius);
            return fullDuration * percent / 100;
        }

        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            RenderSpellRadius(drawer, Radius, new SFML.Graphics.Color(160, 32, 240));
        }

        public override void OnExit()
        {
            base.OnExit();
            character.zComponent.z = 0;
            if (quakeLightning != null)
            {
                quakeLightning.DestroySelf();
                character.shakeComponent.disabled = true;
            }
        }

        public override bool CanChangeFrom(CharState oldState)
        {
            return oldState is IdleState;
        }

        public override string GetChangeToError()
        {
            if (character.inventory.SwordLevel() == 0)
            {
                return "Quake requires a sword";
            }
            return base.GetChangeToError();
        }
    }
}
