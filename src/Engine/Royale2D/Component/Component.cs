namespace Royale2D
{
    public abstract class Component
    {
        bool _disabled;
        public bool disabled
        {
            get => _disabled;
            set
            {
                if (value && !_disabled)
                {
                    _disabled = true;
                    OnDisabled();
                    return;
                }
                _disabled = value;
            }
        }
        public Actor actor;
        // Whether Render is skipped while the actor is blinked out, see Actor.IsBlinkedOut
        public bool blinksWithActor = true;
        // Positions in componentUpdateOrder/componentRenderOrder, looked up once here. Every actor sorts its components several times a
        // frame, and looking the types up on each sort was one of the main thread's bigger costs with many actors
        readonly int updateOrderIndex;
        readonly int renderOrderIndex;

        // public int time;     // Uncomment if at least 3 places are definitively using this

        public Component(Actor actor)
        {
            this.actor = actor;
            updateOrderIndex = componentUpdateOrder.IndexOf(GetType());
            renderOrderIndex = componentRenderOrder.IndexOf(GetType());
        }

        public virtual void Update()
        {
            // time++;
        }

        public virtual void PostUpdate()
        {
        }

        protected virtual void OnDisabled()
        {
        }

        public virtual void Render(Drawer drawer)
        {
        }

        public virtual void OnActorCollision(ActorCollision collision)
        {
        }

        public virtual void OnTileCollision(TileCollision collision)
        {
        }

        public virtual void OnDamageDealt()
        {
        }

        public virtual void OnLand()
        {
        }

        public virtual void OnDestroy()
        {
        }

        public T? GetComponent<T>()
        {
            return actor.GetComponent<T>();
        }

        internal static void SortComponentsForUpdate(List<Component> components)
        {
            SortComponentsInPlace(components, componentUpdateOrder);
        }

        internal static void SortComponentsForRender(List<Component> components)
        {
            SortComponentsInPlace(components, componentRenderOrder);
        }

        int GetOrderIndex(List<Type> order)
        {
            return order == componentRenderOrder ? renderOrderIndex : updateOrderIndex;
        }

        static void SortComponentsInPlace(List<Component> components, List<Type> order)
        {
            for (int i = 1; i < components.Count; i++)
            {
                Component component = components[i];
                int componentOrder = component.GetOrderIndex(order);
                int j = i - 1;

                while (j >= 0 && components[j].GetOrderIndex(order) > componentOrder)
                {
                    components[j + 1] = components[j];
                    j--;
                }

                components[j + 1] = component;
            }
        }

        // Despite the name this is NOT render-only. Game logic reads it through Actor.GetRenderPos, so an override must return the same
        // value on every client: no local RNG like Helpers.RandomRange, and nothing else that's local to this client
        public virtual FdPoint GetRenderOffset()
        {
            return FdPoint.Zero;
        }

        // If ANY component is not visible, the actor is considered not visible
        public virtual bool IsVisible()
        {
            return true;
        }

        // If ANY component blinks the actor out, it's blinked out, see Actor.IsBlinkedOut
        public virtual bool BlinksActorOut()
        {
            return false;
        }

        // These two vars below must have all components for netcode safety to avoid unpredictable execution orders

        public static readonly List<Type> componentUpdateOrder = new List<Type>
        {
            typeof(ColliderComponent),
            typeof(DirectionComponent),
            typeof(ShadowComponent),
            typeof(WadeComponent),
            typeof(ZComponent),
            typeof(LiftableComponent),
            typeof(ParentComponent),
            typeof(BlastComponent)
        };

        public static readonly List<Type> componentRenderOrder = new List<Type>
        {
            typeof(ColliderComponent),
            typeof(DirectionComponent),
            typeof(ShadowComponent),
            typeof(WadeComponent),
            typeof(ZComponent),
            typeof(LiftableComponent),
            typeof(ParentComponent),
            typeof(BlastComponent)
        };
    }
}
