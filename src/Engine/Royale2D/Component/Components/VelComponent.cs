namespace Royale2D
{
    public class VelComponent : Component
    {
        public FdPoint vel;
        public FdPoint acc;
        public FdPoint distTravelled;
        // For a character's knockback or recoil, which then slides along walls, see Character.PushMove
        bool isCharPush;

        public VelComponent(Actor actor, FdPoint? vel = null, FdPoint? acc = null, bool isCharPush = false) : base(actor)
        {
            this.vel = vel ?? FdPoint.Zero;
            this.acc = acc ?? FdPoint.Zero;
            this.isCharPush = isCharPush;
        }

        public override void Update()
        {
            base.Update();
            if (isCharPush && actor is Character character) character.PushMove(vel);
            else actor.IncPos(vel);
            vel += acc;
            distTravelled += vel;
        }
    }
}
