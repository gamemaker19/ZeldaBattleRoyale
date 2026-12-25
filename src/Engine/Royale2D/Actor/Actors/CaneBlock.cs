namespace Royale2D
{
    public class CaneBlock : Actor
    {
        public Character owner;
        public InventoryItem item;
        public int health = 4;

        public ZComponent zComponent;
        public VelComponent velComponent;
        public ColliderComponent colliderComponent;
        public LiftableComponent liftableComponent;
        public DamagerComponent damagerComponent;
        public ShieldableComponent shieldableComponent;

        static readonly string[] slotNumberTexts = ["1", "2", "3", "4", "5", "6"];

        public CaneBlock(Character creator, InventoryItem item, FdPoint pos) : base(creator, pos, "somaria_block")
        {
            this.item = item;
            colliderComponent = AddComponent(new ColliderComponent(this, true, true));
            zComponent = AddComponent(new ZComponent(this, bounce: true, playLandSound: true));
            velComponent = AddComponent(new VelComponent(this));
            damagerComponent = AddComponent(new DamagerComponent(this, DamagerType.caneBlock, creator), true);
            liftableComponent = AddComponent(new LiftableComponent(this, zComponent, velComponent, colliderComponent, Fd.New(1, 50), 1, false, false));
            shieldableComponent = AddComponent(new ShieldableComponent(this, creator, false, velComponent));

            owner = creator;
        }

        public override void Update()
        {
            base.Update();
            if (health <= 0)
            {
                //onBreak();
            }

            if (!liftableComponent.isThrown)
            {
                damagerComponent.disabled = true;
                damagerComponent.attacker = owner;
                shieldableComponent.owner = owner;
            }
            else
            {
                damagerComponent.disabled = !liftableComponent.CanDamage;
                damagerComponent.attacker = liftableComponent.lastThrower;
                shieldableComponent.owner = liftableComponent.lastThrower;
            }

            // Resting blocks always render under other actors regardless of y. Lifted/thrown keep the liftable layering
            if (liftableComponent.CanBeLifted())
            {
                zLayerOffset = ZIndex.LayerOffsetActorBelow;
            }
            else if (liftableComponent.isLifted && zLayerOffset == ZIndex.LayerOffsetActorBelow)
            {
                zLayerOffset = ZIndex.LayerOffsetActor;
            }
        }

        // Which slot's cane splits this block. Only for the owner's view, since it's no use to anyone else
        public override void Render(Drawer drawer)
        {
            base.Render(drawer);
            if (!owner.IsSpecChar() || !HasOtherCane()) return;
            int slot = owner.inventory.items.IndexOf(item);
            if (slot == -1) return;

            FdPoint renderPos = GetRenderPos();
            drawer.DrawText(slotNumberTexts[slot], renderPos.x.floatVal, renderPos.y.floatVal, AlignX.Center, AlignY.Middle, FontType.NumberHUD, GetRenderZIndex(ZIndex.DrawboxOffsetUI));
        }

        bool HasOtherCane()
        {
            List<InventoryItem?> items = owner.inventory.items;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != item && items[i]?.itemType == ItemType.caneOfSomaria) return true;
            }
            return false;
        }

        // Dashing or rolling into a resting block knocks it forward in an arc, bonking the kicker like a wall
        public static bool TryKnock(ActorCollision collision, Character kicker, FdPoint dir, Fd speed, Fd speedUp)
        {
            if (!collision.mine.collider.isWallCollider || !collision.other.collider.isWallCollider) return false;
            if (collision.other.actor is not CaneBlock block || !block.liftableComponent.CanBeLifted()) return false;
            FdPoint unitDir = dir.Normalized();
            block.liftableComponent.Knock(kicker, unitDir * speed, speedUp);
            kicker.ChangeState(new BonkState(kicker, unitDir, isSmall: kicker.charState is RollState));
            return true;
        }

        public override void OnDamageDealt()
        {
            base.OnDamageDealt();
            colliderComponent.projMoveStrategy?.BounceBack();
        }

        public void Split()
        {
            DestroySelf(() => {
                Anim caneBreak = new Anim(this, pos, "somaria_spawn");
                Projectiles.CreateCaneBlockProj(owner, this, Direction.Left);
                Projectiles.CreateCaneBlockProj(owner, this, Direction.Right);
                Projectiles.CreateCaneBlockProj(owner, this, Direction.Up);
                Projectiles.CreateCaneBlockProj(owner, this, Direction.Down);
            });
        }

        // Gone without splitting, i.e. when its cane is tossed or its owner dies
        public void Break()
        {
            DestroySelf("somaria_break");
        }

        public override void OnShieldBlock()
        {
            colliderComponent.projMoveStrategy?.BounceBack();
        }

        /*
        public void onBreak()
        {
            Anim caneBreak = new Anim(owner, pos, "SomariaBreak");
            owner.caneBlock = null;
            DestroySelf();
        }

        public void deductHealth(int amount)
        {
            health -= amount;
            if (health <= 0)
            {
                onBreak();
            }
        }
        */
    }
}
