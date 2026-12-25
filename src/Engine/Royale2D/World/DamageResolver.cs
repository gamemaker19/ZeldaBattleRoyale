namespace Royale2D
{
    public struct PendingHit
    {
        public Character victim;
        public Damager damager;
        public Character? attacker;
        public FdPoint recoilUnitVec;
        public bool selfInflicted;
        // Thaws a frozen victim instead of hitting them
        public bool melts;
    }

    // Hits on characters are queued during the frame and applied together at the end of it, so actor update order doesn't
    // decide who wins same-frame trades, and so a hit set that would leave nobody standing can be resolved with a tiebreak
    public class DamageResolver
    {
        struct ProjectedDeath
        {
            public Character character;
            public bool selfInflicted;
        }

        readonly World world;
        readonly List<PendingHit> pendingHits = new(32);
        readonly List<ProjectedDeath> projectedDeaths = new(8);
        readonly List<Character> spared = new(4);

        public DamageResolver(World world)
        {
            this.world = world;
        }

        public void QueueHit(PendingHit hit)
        {
            pendingHits.Add(hit);
        }

        public void Resolve()
        {
            if (pendingHits.Count == 0) return;

            spared.Clear();
            if (AllCompetitorsWouldDie())
            {
                SpareTiebreakWinners();
            }

            // Burns go last, so a freeze or shatter landing on the same frame decides what they do regardless of update order
            ApplyHits(burns: false);
            ApplyHits(burns: true);

            pendingHits.Clear();
            projectedDeaths.Clear();
        }

        void ApplyHits(bool burns)
        {
            for (int i = 0; i < pendingHits.Count; i++)
            {
                PendingHit hit = pendingHits[i];
                if (hit.damager.meltsFrozen != burns || IsSpared(hit.victim)) continue;
                hit.victim.ApplyPendingHit(hit);
            }
        }

        bool AllCompetitorsWouldDie()
        {
            projectedDeaths.Clear();
            List<Character> characters = world.characters;
            // Solo matches have no one to win a tie, and sparing would block testing the death state locally
            if (characters.Count < 2) return false;

            bool anyCompeting = false;
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (!character.IsCompeting()) continue;
                anyCompeting = true;

                if (!TryGetProjectedDeath(character, out bool selfInflicted)) return false;
                projectedDeaths.Add(new ProjectedDeath { character = character, selfInflicted = selfInflicted });
            }

            return anyCompeting;
        }

        bool TryGetProjectedDeath(Character character, out bool selfInflicted)
        {
            selfInflicted = false;
            // A fairy clamps every killing blow this frame to half a heart, and a respawn isn't out of the match
            if (character.CanFairyRevive() || character.WillRespawnOnDeath()) return false;
            int health = character.health.value;
            for (int i = 0; i < pendingHits.Count; i++)
            {
                PendingHit hit = pendingHits[i];
                if (hit.victim != character || hit.melts || !character.CanReceiveHitNow(hit.damager)) continue;

                int damage = Character.IsHazardDamage(hit.damager.damagerType) ? hit.damager.damage : character.GetFinalDamage(hit.damager.damage);
                health = character.GetHealthAfterHit(health, damage, hit.damager.damagerType);
                if (health <= 0)
                {
                    selfInflicted = hit.selfInflicted;
                    return true;
                }
            }

            return false;
        }

        void SpareTiebreakWinners()
        {
            ProjectedDeath best = projectedDeaths[0];
            for (int i = 1; i < projectedDeaths.Count; i++)
            {
                if (ComparePriority(projectedDeaths[i], best) < 0)
                {
                    best = projectedDeaths[i];
                }
            }

            for (int i = 0; i < projectedDeaths.Count; i++)
            {
                Character character = projectedDeaths[i].character;
                if (character == best.character || (world.match.settings.isTeams && character.alliance == best.character.alliance))
                {
                    spared.Add(character);
                }
            }
        }

        bool IsSpared(Character character)
        {
            for (int i = 0; i < spared.Count; i++)
            {
                if (spared[i] == character) return true;
            }
            return false;
        }

        // Negative means a has priority over b
        static int ComparePriority(ProjectedDeath a, ProjectedDeath b)
        {
            if (a.selfInflicted != b.selfInflicted) return a.selfInflicted ? 1 : -1;
            Character ac = a.character;
            Character bc = b.character;
            if (ac.kills != bc.kills) return bc.kills.CompareTo(ac.kills);
            if (ac.rupees.value != bc.rupees.value) return bc.rupees.value.CompareTo(ac.rupees.value);
            if (ac.health.maxValue != bc.health.maxValue) return bc.health.maxValue.CompareTo(ac.health.maxValue);
            return ac.playerId.CompareTo(bc.playerId);
        }
    }
}
