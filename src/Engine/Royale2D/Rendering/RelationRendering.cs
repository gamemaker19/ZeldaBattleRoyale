using Color = SFML.Graphics.Color;

namespace Royale2D
{
    // How an actor relates to the viewer, by the character that owns it (characters own themselves)
    public enum ViewerRelation
    {
        Neutral,
        Self,
        Ally,
        Enemy
    }

    // Rendering that depends on whose side something is on, relative to the viewer (the spectated character). Tweak the rules in the switches below.
    // Relation:
    // - Owner is the actor's GetOwnerCharacter(): a character itself, else whoever shot/threw/placed it. No owner = Neutral
    // - Owner is the followed character = Ally when spectating a teammate after death, otherwise Self. Enemy if it AttacksOwner() (i.e. swarm cuccos coming for their provoker)
    // - Owner is on the viewer's team, in team modes = Ally. Anyone else = Enemy
    // Rules:
    // - Outline (non-characters only): Ally = green. Self, Enemy, Neutral = none
    // - Under-roof silhouette: Enemy = red, Ally = green, Self and Neutral = blue
    // Each rule has an on/off switch in PlaytestFlags, kept working either way since playtesting decides what ships
    public static class RelationRendering
    {
        public static ViewerRelation GetRelation(Actor actor)
        {
            Character? owner = actor.GetOwnerCharacter();
            if (owner == null) return ViewerRelation.Neutral;
            Character viewer = actor.world.specCharacter;
            if (owner == viewer)
            {
                if (actor.AttacksOwner()) return ViewerRelation.Enemy;
                return actor.world.IsSpectatingTeammate() ? ViewerRelation.Ally : ViewerRelation.Self;
            }
            if (actor.world.match.settings.isTeams && owner.IsAlliedWith(viewer)) return ViewerRelation.Ally;
            return ViewerRelation.Enemy;
        }

        // Outline around non-character actors' sprites. Characters have their own (mail) outlines
        public static OutlineStyle? GetOutlineStyle(Actor actor)
        {
            if (!PlaytestFlags.RelationOutlines) return null;
            Color? color = GetRelation(actor) switch
            {
                // Whether your own stuff is outlined too is undecided. Add "or ViewerRelation.Self" to turn it on
                ViewerRelation.Ally => Colors.AllyColor,
                _ => null
            };
            return color == null ? null : OutlineStyle.Get(color.Value);
        }

        // Silhouette color for an actor drawn on top of the higher layer (i.e. a roof) that's covering it
        public static ShaderInstance? GetUnderLayerRevealShader(Actor actor)
        {
            if (!PlaytestFlags.RelationSilhouetteColors) return SilhouetteShader.Get(Colors.NeutralUnderLayerReveal);
            Color color = GetRelation(actor) switch
            {
                ViewerRelation.Enemy => Colors.EnemyUnderLayerReveal,
                ViewerRelation.Ally => Colors.AllyUnderLayerReveal,
                _ => Colors.NeutralUnderLayerReveal
            };
            return SilhouetteShader.Get(color);
        }
    }
}
