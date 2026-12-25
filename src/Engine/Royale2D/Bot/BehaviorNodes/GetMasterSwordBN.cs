using Pathfinding;
using Shared;

namespace Royale2D
{
    // Several bots rush the master sword at the start of a match (World.masterSwordRushers), up to World.maxMasterSwordRushers. They're
    // picked at match start and land near it. A dead rusher's slot goes to the next bot that comes close enough. Smart bots that hear an enemy
    // pulling it, or are armed and close by, join past the cap until the pull ends. Rushers don't give up when someone else starts pulling: they keep coming, and combat takes over
    // once the puller is in reach (see BotTargeter.IsLegendaryTarget). Rushers are always smart while the sword is in its pedestal (BotPrioritizer)
    public class GetMasterSwordBNEligibility
    {
        // How close a bot has to be to the master sword to take a free slot, in main section pixels
        const int MaxRusherDistance = 2000;
        const long MaxRusherDistanceSq = (long)MaxRusherDistance * MaxRusherDistance * LongFd.IntScale;
        // Rolled evenly from 1 to this
        const int MaxRushers = 3;
        // How far from the sword rushers pick their landing spot, in battle bus tiles, widening a ring at a time up to LandingAimRings rings
        public const int LandingAimRadiusTiles = 40;
        public const int LandingAimRings = 4;
        // Raiders loot chests for a while after landing before heading in, so they get there armed and the rush turns into a fight
        // rather than a line of unarmed bots. Racers go straight for it
        // For rushers past the first two, whose roles are fixed (see PickStartRushers)
        const int RaiderChancePercent = 50;
        const int RaiderLootFrames = 15 * 60;
        // Armed bots this close to the sword notice an enemy pulling it and come for them, wherever its pull music plays. In main section pixels
        const int PullNoticeDistance = 640;
        const long PullNoticeDistanceSq = (long)PullNoticeDistance * PullNoticeDistance * LongFd.IntScale;

        // Rolled once per match, before characters exist. Not character.rng (match.netcodeSafeRng), see EvadeStormBNEligibility.GetRng for why
        public static int RollMaxRushers(Match match)
        {
            int botCount = match.players.Count(player => player.isBot && !player.IsSpectator());
            return Math.Min(Debug.main?.forceMasterSwordRushers ?? Random.Shared.Next(1, MaxRushers + 1), botCount);
        }

        // Fills every slot up front, so the rush doesn't depend on who happens to land nearby (BattleBusBN aims rushers' landings at the sword)
        public static void PickStartRushers(World world)
        {
            if (world.masterSwordPedestal == null) return;

            Character[] bots = world.characters.Where(character => character.player.isBot && !IsSquadFollower(character)).ToArray();
            Random.Shared.Shuffle(bots);
            for (int i = 0; i < bots.Length && i < world.maxMasterSwordRushers; i++)
            {
                world.masterSwordRushers.Add(bots[i]);
                // The first always races so the sword is contested early, the second always raids so someone shows up armed, and the rest are random
                bool isRaider = i switch
                {
                    0 => false,
                    1 => true,
                    _ => Random.Shared.Next(100) < RaiderChancePercent,
                };
                bots[i].bot.getMasterSwordBNEligibility.isRaider = isRaider;
                bots[i].bot.BotLog($"Picked to rush the master sword as a {(isRaider ? "raider" : "racer")}");
            }
        }

        // Followers stay with their squad lead (MoveToSquadLeadBN comes first), so one would hold a slot without ever rushing
        public static bool IsSquadFollower(Character character)
        {
            return character.world.GetSquadLead(character) is Character squadLead && squadLead != character;
        }

        // Whether the character is a rusher that still has a sword to rush
        public static bool IsActiveRusher(Character character)
        {
            return character.world.masterSwordPedestal is MasterSwordPedestal { isPulled: false } && character.world.masterSwordRushers.Contains(character);
        }

        // Bots that joined past the cap for an enemy's pull stop rushing once it ends without the sword coming out, so they don't stay rushers
        // (and kept smart outside the governor's budget) for the rest of the match. They can rejoin if another pull starts
        public static void ReleasePullJoiners(World world)
        {
            List<Character> joiners = world.masterSwordPullJoiners;
            if (joiners.Count == 0 || world.masterSwordPedestal?.puller != null) return;
            foreach (Character joiner in joiners)
            {
                world.masterSwordRushers.Remove(joiner);
                joiner.bot.BotLog($"The master sword pull ended, no longer rushing it");
            }
            joiners.Clear();
        }

        public static bool IsPulledByAllyOf(MasterSwordPedestal masterSword, Character character)
        {
            return masterSword.puller != null && masterSword.puller != character && character.IsAlliedWith(masterSword.puller);
        }

        readonly Bot bot;
        Character character => bot.character;
        readonly InventoryItem masterSwordItem = new(ItemType.sword2);
        readonly List<NavMeshNode> masterSwordNodePath = [];
        public int checkFrames = 15;
        readonly BotCooldown checkCooldown;
        public bool isRaider;
        // In bot time, set the first time a raider checks after landing
        int? raiderLootUntilFrame;

        public GetMasterSwordBNEligibility(Bot bot)
        {
            this.bot = bot;
            checkCooldown = new BotCooldown(bot, checkFrames);
        }

        bool IsOrBecomesRusher()
        {
            World world = bot.world;
            List<Character> rushers = world.masterSwordRushers;
            if (rushers.Contains(character)) return true;
            if (!character.player.isBot || world.masterSwordPedestal is not MasterSwordPedestal masterSword || masterSword.isPulled || IsSquadFollower(character)) return false;

            bool isEnemyPulling = masterSword.puller != null && masterSword.puller != character && !character.IsAlliedWith(masterSword.puller);
            if (!isEnemyPulling)
            {
                rushers.RemoveAll(rusher => rusher.isDestroyed || !rusher.IsAlive());
                if (rushers.Count >= world.maxMasterSwordRushers) return false;
            }

            FdPoint pos = character.section.GetMainSectionPos(character.GetCenterPos());
            FdPoint masterSwordPos = masterSword.section.GetMainSectionPos(masterSword.pos);
            long distanceSq = pos.SqeuDistanceTo(masterSwordPos).internalVal;

            if (isEnemyPulling)
            {
                // Uncapped, so only bots already smart join. Rushers are kept smart (BotPrioritizer), and making every bot nearby smart would
                // get around the governor's budget. Dumb bots don't fight anyway
                if (!bot.isSmart) return false;
                if (!masterSword.IsPullMusicSection(character.section) && (distanceSq > PullNoticeDistanceSq || !bot.inventoryManager.HasAttackingWeapon())) return false;
                rushers.Add(character);
                world.masterSwordPullJoiners.Add(character);
                bot.BotLog($"Noticed {masterSword.puller!.player.name} pulling the master sword, rushing it");
                return true;
            }

            if (distanceSq > MaxRusherDistanceSq) return false;

            rushers.Add(character);
            bot.BotLog($"Took a free master sword rusher slot");
            return true;
        }

        // Either the sword itself, or a chest to arm up at first (see ShouldArmUpFirst)
        public async ValueTask<BehaviorNode?> GetEligibleBehaviorAsync()
        {
            // Smart or dumb, though rushers are made smart
            if (bot.world.masterSwordPedestal is not { isPulled: false } || !IsOrBecomesRusher())
            {
                return null;
            }

            if (ShouldArmUpFirst())
            {
                // Its tier is below this one so it gets re-checked on every pick. Keep the running chest rather than pathfind a new one just to be discarded
                if (bot.behaviorNode is ChestBN currentChestBN) return currentChestBN;
                if (await bot.chestBNEligibility.GetEligibleBehaviorAsync() is ChestBN chestBN) return chestBN;
            }

            // A raider with no chest left falls through to the sword, but anyone unarmed can't do anything about an enemy mid pull
            if (IsUnarmedWhileEnemyPulls())
            {
                return null;
            }

            return await GetMasterSwordBNAsync();
        }

        // Raiders loot first for a while. Anyone unarmed arms up rather than stand by while an enemy pulls it, since they can't stop them anyway
        bool ShouldArmUpFirst()
        {
            if (bot.inventoryManager.HasAttackingWeapon()) return false;
            if (IsUnarmedWhileEnemyPulls()) return true;
            if (!isRaider) return false;

            raiderLootUntilFrame ??= bot.updateFrame + RaiderLootFrames;
            return bot.updateFrame < raiderLootUntilFrame;
        }

        bool IsUnarmedWhileEnemyPulls()
        {
            return bot.world.masterSwordPedestal?.puller is Character puller && puller != character && !character.IsAlliedWith(puller)
                && !bot.inventoryManager.HasAttackingWeapon();
        }

        async ValueTask<GetMasterSwordBN?> GetMasterSwordBNAsync()
        {
            if (!checkCooldown.IsReady())
            {
                if (bot.behaviorNode is GetMasterSwordBN current)
                {
                    return current;
                }

                return null;
            }

            MasterSwordPedestal? masterSword = bot.world.masterSwordPedestal;
            bool foundPath = IsValidMasterSword(masterSword) && bot.inventoryManager.CanCollect(masterSwordItem) && !bot.inventoryManager.IsRedundant(masterSwordItem) && await TryFindNodePathToMasterSwordAsync(masterSwordNodePath);
            checkCooldown.MarkChecked();
            if (!foundPath)
            {
                return null;
            }

            GridCoords actionCoords = bot.world.GetMasterSwordTipGridCoords(masterSword!);
            MoveBN moveBN = new MoveBN(bot, masterSwordNodePath, actionCoords, masterSword!.section, debugReason: "master sword");
            return new GetMasterSwordBN(bot, masterSword, moveBN);
        }

        bool IsValidMasterSword(MasterSwordPedestal? masterSword)
        {
            return masterSword != null
                && !masterSword.isDestroyed
                && !masterSword.isPulled
                && masterSword.puller != character
                && !IsPulledByAllyOf(masterSword, character)
                && !bot.IsPointInStormOrRiskZone(masterSword.section, masterSword.pos);
        }

        async ValueTask<bool> TryFindNodePathToMasterSwordAsync(List<NavMeshNode> nodePath)
        {
            nodePath.Clear();

            NavMeshNode? startNode = await bot.FindClosestNodeToCharacterAsync();
            if (startNode == null)
            {
                return false;
            }

            if (bot.world.masterSwordEndNodeCache == null)
            {
                bot.BotLog($"master sword end node was null, this indicates a bad placement");
                return false;
            }

            await new NodePathfinder(bot.world.pathfinderNoAllocObjectPool.BorrowNodePathfinderNoAllocCache()).FindBestPathAsync(bot, "GetMasterSwordBN", nodePath, startNode, bot.world.masterSwordEndNodeCache, bot.GetPathfindingCostToNode, isLinkPathable: bot.IsNavMeshLinkWalkable);
            return nodePath.Count > 0 && (!StormCenterPathing.CanCling(bot) || StormCenterPathing.IsRouteSurvivable(bot, "GetMasterSwordBN", nodePath));
        }
    }

    public class GetMasterSwordBN : BehaviorNode
    {
        const int MaxPullAttemptFrames = 120;
        const int MoveToSwordCenterThreshold = 2;

        readonly MasterSwordPedestal masterSword;
        readonly MoveBN moveBN;
        readonly InventoryItem masterSwordItem = new(ItemType.sword2);
        DropItemBN? dropItemBN;
        int pullAttemptFrames;

        public GetMasterSwordBN(Bot bot, MasterSwordPedestal masterSword, MoveBN moveBN) : base(bot)
        {
            this.masterSword = masterSword;
            this.moveBN = moveBN;
        }

        public override BehaviorInputs Update()
        {
            inputs.Clear();

            if (masterSword.isPulled || character.charState is MasterSwordPullState)
            {
                status = BehaviorStatus.Done;
                return inputs;
            }

            // i.e. released after joining for a pull that ended, see ReleasePullJoiners
            if (!IsMasterSwordStillValid() || !GetMasterSwordBNEligibility.IsActiveRusher(character))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            // Unarmed, there's no stopping an enemy mid pull, so it's dropped to arm up instead (see GetMasterSwordBNEligibility.ShouldArmUpFirst).
            // An ally pulling was already handled by IsMasterSwordStillValid
            if (moveBN.status == BehaviorStatus.Aborted || (masterSword.isPulling && !bot.inventoryManager.HasAttackingWeapon()))
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            if (dropItemBN != null)
            {
                BehaviorInputs dropInputs = dropItemBN.Update();
                if (dropItemBN.status == BehaviorStatus.Done)
                {
                    dropItemBN = null;
                }
                else if (dropItemBN.status == BehaviorStatus.Aborted)
                {
                    status = BehaviorStatus.Aborted;
                }

                return dropInputs;
            }

            if (moveBN.status != BehaviorStatus.Done)
            {
                BehaviorInputs moveInputs = moveBN.Update();
                // Only once already in range: steering straight at the sword from nearby walks into the pedestal's corners
                if (!masterSword.isPulling && CanPullWithoutDropping() && character.section == masterSword.section && masterSword.IsInPullRange(character))
                {
                    AddPullInputs(moveInputs);
                }
                return moveInputs;
            }

            // An enemy is pulling it. Wait here for combat to go after them, then try again if they're stopped
            if (masterSword.isPulling)
            {
                pullAttemptFrames = 0;
                return inputs;
            }

            pullAttemptFrames++;
            if (pullAttemptFrames > MaxPullAttemptFrames)
            {
                status = BehaviorStatus.Aborted;
                return inputs;
            }

            AddPullInputs(inputs);
            return inputs;
        }

        public override GridCoordsPathData? GetCurrentPathData()
        {
            return moveBN.GetCurrentPathData();
        }

        bool IsMasterSwordStillValid()
        {
            return !masterSword.isDestroyed
                && !masterSword.isPulled
                && !GetMasterSwordBNEligibility.IsPulledByAllyOf(masterSword, character)
                && bot.IsPointOfInterestSafe(masterSword.section, masterSword.pos);
        }

        // The pull itself needs a real free slot, so a full inventory tosses a lower sword tier (or another item) first
        bool CanPullWithoutDropping()
        {
            return character.inventory.HasRoomFor(ItemType.sword2) && !bot.inventoryManager.NeedsDropBeforeCollect(masterSwordItem);
        }

        void AddPullInputs(BehaviorInputs inputs)
        {
            if (character.charState is not IdleState)
            {
                return;
            }

            inputs.held.Clear();
            if (!CanPullWithoutDropping())
            {
                dropItemBN = new DropItemBN(bot, masterSword.pos, masterSwordItem);
                return;
            }

            bool canTryAction = AddInputsTowardMasterSword(inputs.held);
            if (canTryAction)
            {
                inputs.held.Add(Control.Down);
                inputs.pressed.Add(Control.Action);
            }
        }

        bool AddInputsTowardMasterSword(List<string> heldInputs)
        {
            FdPoint delta = character.pos.DirTo(masterSword.GetBotPullPos());

            if (delta.x < -MoveToSwordCenterThreshold) heldInputs.Add(Control.Left);
            else if (delta.x > MoveToSwordCenterThreshold) heldInputs.Add(Control.Right);

            if (delta.y < -MoveToSwordCenterThreshold)
            {
                heldInputs.Add(Control.Up);
                return false;
            }

            return true;
        }
    }
}
