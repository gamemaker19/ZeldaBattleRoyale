namespace Royale2D
{
    public class BattleBusBNEligibility
    {
        Bot bot;

        public BattleBusBNEligibility(Bot bot)
        {
            this.bot = bot;
        }

        public bool IsEligible(out BattleBusBN? battleBusBN)
        {
            battleBusBN = null;

            if (bot.character.battleBusData.dropped)
            {
                return false;
            }

            battleBusBN = bot.behaviorNode as BattleBusBN ?? new BattleBusBN(bot);
            return true;
        }
    }

    public class BattleBusBN : BehaviorNode
    {
        const int RandomLandingAttempts = 512;
        const int SquadFollowerDropDistanceTiles = 16;
        const int SquadFollowerDropSearchLimitTiles = 50;
        const int EntranceAimMinTiles = 3;
        // About a screen
        const int EntranceAimMaxTiles = 32;

        Random? rng;
        bool hasTarget;
        int targetI;
        int targetJ;
        int targetIDir;
        int targetJDir;
        bool targetIReached;
        bool targetJReached;

        // Only runs before landing. Maps without a battle bus screen are Gladiator maps, which start everyone landed
        BattleBusScreen battleBusScreen => world.battleBusScreen!;

        public BattleBusBN(Bot bot) : base(bot)
        {
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();
            BattleBusData battleBusData = character.battleBusData;
            if (battleBusData.dropped)
            {
                hasTarget = false;
                status = BehaviorStatus.Done;
                return inputs;
            }

            if (battleBusData.droppingTime == 0)
            {
                if (TryUpdateSquadFollowerInputs(battleBusData))
                {
                    return inputs;
                }

                EnsureTarget();
                UpdateTargetReached(battleBusData);

                if (TargetReached() && !battleBusScreen.CanBotLand(battleBusData.dropI, battleBusData.dropJ))
                {
                    hasTarget = false;
                    EnsureTarget();
                    UpdateTargetReached(battleBusData);
                }

                if (ShouldLand(battleBusData))
                {
                    inputs.pressed.Add(Control.Action);
                }
                else
                {
                    AddMoveInputs(battleBusData);
                }
            }

            return inputs;
        }

        bool TryUpdateSquadFollowerInputs(BattleBusData battleBusData)
        {
            if (!world.match.settings.isTeams || !character.IsBotOrTakeover() || character.isSquadLead)
            {
                return false;
            }

            Character? squadLead = world.GetSquadLead(character);
            if (squadLead == null || squadLead == character)
            {
                return false;
            }

            BattleBusData squadLeadBattleBusData = squadLead.battleBusData;
            bool leadCommitted = squadLeadBattleBusData.droppingTime > 0 || squadLeadBattleBusData.dropped;

            if (!leadCommitted)
            {
                // Stick close to the squad lead while they're still choosing a spot. Never wander off to land
                // somewhere on our own, even if our formation slot isn't currently landable -- just keep following.
                GetSquadFollowerTarget(squadLeadBattleBusData, out int squadTargetI, out int squadTargetJ);
                SetTarget(squadTargetI, squadTargetJ);
                AddMoveInputs(battleBusData);
                return true;
            }

            // The lead has committed to a spot, so drop right away. Bots snap to the nearest droppable tile on drop
            // no matter how far it is, so there's no need to steer to one first
            inputs.pressed.Add(Control.Action);
            return true;
        }

        void GetSquadFollowerTarget(BattleBusData squadLeadBattleBusData, out int squadTargetI, out int squadTargetJ)
        {
            int followerIndex = GetSquadFollowerIndex();
            if (TryGetSquadFollowerOffsetTarget(squadLeadBattleBusData, followerIndex, out squadTargetI, out squadTargetJ))
            {
                return;
            }

            squadTargetI = squadLeadBattleBusData.dropI;
            squadTargetJ = squadLeadBattleBusData.dropJ;
        }

        int GetSquadFollowerIndex()
        {
            int followerIndex = 0;
            for (int i = 0; i < world.characters.Count; i++)
            {
                Character candidate = world.characters[i];
                if (!candidate.IsBotOrTakeover() || candidate.isSquadLead || candidate.alliance != character.alliance)
                {
                    continue;
                }

                if (candidate == character)
                {
                    return followerIndex;
                }

                followerIndex++;
            }

            return 0;
        }

        bool TryGetSquadFollowerOffsetTarget(BattleBusData squadLeadBattleBusData, int followerIndex, out int squadTargetI, out int squadTargetJ)
        {
            int axisIndex = followerIndex % 4;
            for (int distance = SquadFollowerDropDistanceTiles; distance <= SquadFollowerDropSearchLimitTiles; distance++)
            {
                if (TryGetSquadFollowerOffset(axisIndex, distance, directionIndex: 0, out int iOffset, out int jOffset)
                    && TryGetSquadFollowerOffsetTarget(squadLeadBattleBusData, iOffset, jOffset, out squadTargetI, out squadTargetJ))
                {
                    return true;
                }

                if (TryGetSquadFollowerOffset(axisIndex, distance, directionIndex: 1, out iOffset, out jOffset)
                    && TryGetSquadFollowerOffsetTarget(squadLeadBattleBusData, iOffset, jOffset, out squadTargetI, out squadTargetJ))
                {
                    return true;
                }
            }

            squadTargetI = 0;
            squadTargetJ = 0;
            return false;
        }

        bool TryGetSquadFollowerOffset(int axisIndex, int distance, int directionIndex, out int iOffset, out int jOffset)
        {
            int direction = directionIndex == 0 ? -1 : 1;
            switch (axisIndex)
            {
                case 0:
                    iOffset = direction * distance;
                    jOffset = 0;
                    return true;
                case 1:
                    iOffset = 0;
                    jOffset = direction * distance;
                    return true;
                case 2:
                    iOffset = direction * distance;
                    jOffset = direction * distance;
                    return true;
                case 3:
                    iOffset = direction * distance;
                    jOffset = -direction * distance;
                    return true;
                default:
                    iOffset = 0;
                    jOffset = 0;
                    return false;
            }
        }

        bool TryGetSquadFollowerOffsetTarget(BattleBusData squadLeadBattleBusData, int iOffset, int jOffset, out int squadTargetI, out int squadTargetJ)
        {
            squadTargetI = squadLeadBattleBusData.dropI + iOffset;
            squadTargetJ = squadLeadBattleBusData.dropJ + jOffset;
            return battleBusScreen.InBounds(squadTargetI, squadTargetJ)
                && battleBusScreen.CanBotLand(squadTargetI, squadTargetJ);
        }

        void EnsureTarget()
        {
            if (hasTarget)
            {
                return;
            }

            Random random = GetRng();
            if (GetMasterSwordBNEligibility.IsActiveRusher(character) && TrySetMasterSwordTarget(random))
            {
                return;
            }

            (int minI, int maxI, int minJ, int maxJ) = battleBusScreen.GetBotLandingBounds();
            int height = maxI - minI;
            int width = maxJ - minJ;
            for (int attempt = 0; attempt < RandomLandingAttempts; attempt++)
            {
                int i = random.Next(minI, maxI);
                int j = random.Next(minJ, maxJ);
                if (Debug.main?.unbiasedBotLandings != true && random.NextSingle() * LandingHeatmap.MaxWeight >= battleBusScreen.landingHeatmap.GetWeight(i, j)) continue;
                if (TrySetTarget(i, j))
                {
                    return;
                }
            }

            int startI = random.Next(0, height);
            int startJ = random.Next(0, width);
            for (int iOffset = 0; iOffset < height; iOffset++)
            {
                int i = minI + (startI + iOffset) % height;
                for (int jOffset = 0; jOffset < width; jOffset++)
                {
                    int j = minJ + (startJ + jOffset) % width;
                    if (TrySetTarget(i, j))
                    {
                        return;
                    }
                }
            }

            throw new InvalidOperationException("No bot battle bus landing target found. This should never happen unless map is misconfigured.");
        }

        bool TrySetMasterSwordTarget(Random random)
        {
            if (world.masterSwordPedestal is not MasterSwordPedestal masterSword || masterSword.isPulled) return false;

            return TrySetMasterSwordEntranceTarget(random) || TrySetNearMasterSwordTarget(random, masterSword);
        }

        // Near a random main section entrance tagged as leading to the sword, a few tiles to about a screen away, so rushers don't
        // all pile onto the same tile
        bool TrySetMasterSwordEntranceTarget(Random random)
        {
            List<Entrance> mainEntrances = world.entranceSystem.sectionNameToEntrances[world.mainSection.name];
            int anchorCount = 0;
            foreach (Entrance entrance in mainEntrances)
            {
                if (entrance.leadsToMasterSword) anchorCount++;
            }
            if (anchorCount == 0) return false;

            int anchorIndex = random.Next(anchorCount);
            Entrance? anchor = null;
            foreach (Entrance entrance in mainEntrances)
            {
                if (entrance.leadsToMasterSword && anchorIndex-- == 0)
                {
                    anchor = entrance;
                    break;
                }
            }

            int anchorI = anchor!.pos.y.intVal / 8;
            int anchorJ = anchor.pos.x.intVal / 8;
            for (int attempt = 0; attempt < RandomLandingAttempts; attempt++)
            {
                int iOffset = random.Next(-EntranceAimMaxTiles, EntranceAimMaxTiles + 1);
                int jOffset = random.Next(-EntranceAimMaxTiles, EntranceAimMaxTiles + 1);
                if (Math.Max(Math.Abs(iOffset), Math.Abs(jOffset)) < EntranceAimMinTiles) continue;

                int i = anchorI + iOffset;
                int j = anchorJ + jOffset;
                if (battleBusScreen.InBounds(i, j) && TrySetTarget(i, j))
                {
                    bot.BotLog($"Aiming landing at {i},{j}, near master sword entrance {anchor.entranceId} at {anchorI},{anchorJ}");
                    return true;
                }
            }
            bot.BotLog($"No landable spot near master sword entrance {anchor.entranceId} at {anchorI},{anchorJ}");
            return false;
        }

        // A random spot around the sword. The woods around it are mostly tree canopy that can't be landed under, so the search widens
        // until it finds somewhere
        bool TrySetNearMasterSwordTarget(Random random, MasterSwordPedestal masterSword)
        {
            FdPoint masterSwordPos = masterSword.section.GetMainSectionPos(masterSword.pos);
            int centerI = masterSwordPos.y.intVal / 8;
            int centerJ = masterSwordPos.x.intVal / 8;
            for (int ring = 1; ring <= GetMasterSwordBNEligibility.LandingAimRings; ring++)
            {
                int radius = ring * GetMasterSwordBNEligibility.LandingAimRadiusTiles;
                for (int attempt = 0; attempt < RandomLandingAttempts / GetMasterSwordBNEligibility.LandingAimRings; attempt++)
                {
                    int i = centerI + random.Next(-radius, radius + 1);
                    int j = centerJ + random.Next(-radius, radius + 1);
                    if (battleBusScreen.InBounds(i, j) && TrySetTarget(i, j))
                    {
                        bot.BotLog($"Aiming landing at {i},{j}, within {radius} tiles of the master sword at {centerI},{centerJ}");
                        return true;
                    }
                }
            }
            bot.BotLog($"No landable spot near the master sword at {centerI},{centerJ}, landing at random");
            return false;
        }

        bool TrySetTarget(int i, int j)
        {
            if (!battleBusScreen.CanBotLand(i, j))
            {
                return false;
            }

            SetTarget(i, j);
            return true;
        }

        void SetTarget(int i, int j)
        {
            targetI = i;
            targetJ = j;
            BattleBusData battleBusData = character.battleBusData;
            targetIDir = Math.Sign(targetI - battleBusData.dropI);
            targetJDir = Math.Sign(targetJ - battleBusData.dropJ);
            targetIReached = targetIDir == 0;
            targetJReached = targetJDir == 0;
            hasTarget = true;
        }

        void AddMoveInputs(BattleBusData battleBusData)
        {
            if (!targetJReached)
            {
                inputs.held.Add(targetJDir > 0 ? Control.Right : Control.Left);
            }

            if (!targetIReached)
            {
                inputs.held.Add(targetIDir > 0 ? Control.Down : Control.Up);
            }
        }

        bool ShouldLand(BattleBusData battleBusData)
        {
            return TargetReached()
                && CanDropAtCurrentSpot(battleBusData);
        }

        bool CanDropAtCurrentSpot(BattleBusData battleBusData)
        {
            return battleBusScreen.immediateDropGuard > 5
                && battleBusScreen.CanBotLand(battleBusData.dropI, battleBusData.dropJ);
        }

        void UpdateTargetReached(BattleBusData battleBusData)
        {
            if (targetIDir > 0 && battleBusData.dropI >= targetI)
            {
                targetIReached = true;
            }
            else if (targetIDir < 0 && battleBusData.dropI <= targetI)
            {
                targetIReached = true;
            }

            if (targetJDir > 0 && battleBusData.dropJ >= targetJ)
            {
                targetJReached = true;
            }
            else if (targetJDir < 0 && battleBusData.dropJ <= targetJ)
            {
                targetJReached = true;
            }
        }

        bool TargetReached()
        {
            return targetIReached && targetJReached;
        }

        Random GetRng()
        {
            if (rng != null)
            {
                return rng;
            }

            unchecked
            {
                int seed = world.match.settings.rngSeed;
                seed = (seed * 397) ^ character.playerId;
                seed = (seed * 397) ^ world.mainSection.gridWidth;
                seed = (seed * 397) ^ world.mainSection.gridHeight;
                if (seed == 0)
                {
                    seed = character.playerId + 1;
                }
                rng = new Random(seed);
            }

            return rng;
        }
    }
}
