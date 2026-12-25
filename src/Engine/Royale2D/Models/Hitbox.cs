

namespace Royale2D
{
    public class Hitbox
    {
        public string tags = ""; // This can come from two places: the hitbox tags in editor, or if this is generated from child sprite at run-time, the child sprite tag
        public IntRect rect;

        Collider? _cachedCollider;
        
        public Hitbox()
        {
        }

        public Collider ToCollider()
        {
            if (_cachedCollider != null) return _cachedCollider;

            _cachedCollider = new Collider(rect, tags);

            if (tags.Contains("sword") || tags.Contains("hammer") || tags.Contains("fist"))
            {
                _cachedCollider.isDamager = true;
            }

            // Fists only take part in blocks as the attacker, since nothing checks for a fist on the blocking side
            if (tags.Contains("sword") || tags.Contains("shield") || tags.Contains("fist"))
            {
                _cachedCollider.isBlocker = true;
            }

            return _cachedCollider;
        }
    }
}
