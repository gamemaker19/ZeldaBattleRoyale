namespace Royale2D
{
    public enum ParentPosition
    {
        Center,
        FirstPOI
    }

    public class ParentData
    {
        public Actor parentActor;
        public ParentPosition parentPositionType;
        public string childSpriteTag;   // optional parent child sprite tag to match z-index of
        public FdPoint posOffset;       // optional extra offset applied on top of the computed parent position
        public bool blinkWithParent;
        public bool shakeWithParent;

        public ParentData(Actor parent, ParentPosition parentPositionType, string childSpriteTag, FdPoint posOffset, bool blinkWithParent, bool shakeWithParent)
        {
            this.parentActor = parent;
            this.parentPositionType = parentPositionType;
            this.childSpriteTag = childSpriteTag;
            this.posOffset = posOffset;
            this.blinkWithParent = blinkWithParent;
            this.shakeWithParent = shakeWithParent;
        }
    }

    public class ParentComponent : Component
    {
        public List<Actor> children = [];

        public ParentComponent(Actor actor) : base(actor)
        {
        }

        public override void PostUpdate()
        {
            base.PostUpdate();
            for (int i = children.Count - 1; i >= 0; i--)
            {
                Actor child = children[i];
                if (child.isDestroyed)
                {
                    children.Remove(child);
                }
                else
                {
                    child.pos = GetChildPosition(child);
                }
            }
        }

        // By default children shake with the parent, like something held, but stay solid while it blinks
        public void AddChild(Actor child, ParentPosition parentPosition, string childSpriteTag = "", FdPoint posOffset = default, bool blinkWithParent = false, bool shakeWithParent = true)
        {
            if (children.Contains(child))
            {
                throw new Exception("Can't add same child twice!");
            }
            child.parent = new ParentData(actor, parentPosition, childSpriteTag, posOffset, blinkWithParent, shakeWithParent);
            children.Add(child);
        }

        public void RemoveChild(Actor child, bool destroy)
        {
            children.Remove(child);
            child.parent = null;
            if (destroy) child.DestroySelf();
        }

        public FdPoint GetChildPosition(Actor child)
        {
            FdPoint posOffset = child.parent?.posOffset ?? FdPoint.Zero;

            if (child.parent?.parentPositionType == ParentPosition.Center)
            {
                return actor.GetRenderPos() + posOffset;
            }
            else if (child.parent?.parentPositionType == ParentPosition.FirstPOI)
            {
                return actor.GetFirstPOI(useRenderOffset: true) + posOffset;
            }
            return actor.GetRenderPos() + posOffset;
        }

        public override void OnDestroy()
        {
            for (int i = children.Count - 1; i >= 0; i--)
            {
                Actor child = children[i];
                child.DestroySelf();
                children.Remove(child);
            }
        }
    }
}
