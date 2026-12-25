namespace Royale2D
{
    public enum BotAimType
    {
        // Can't hit or line up from here, so move toward the target normally
        None,
        // The target is in a hit zone, attack now facing dir
        Fire,
        // Close to a hit zone, step moveDir to line up
        Align
    }

    // The aimer's verdict for one weapon against one target this frame
    public readonly struct BotAim
    {
        public readonly BotAimType type;
        // The way to face and hold while attacking, for Fire
        public readonly BotAimDir dir;
        // The way to step to line up, for Align
        public readonly BotAimDir moveDir;
        public readonly int correctionSize;

        public BotAim(BotAimType type, BotAimDir dir, BotAimDir moveDir, int correctionSize)
        {
            this.type = type;
            this.dir = dir;
            this.moveDir = moveDir;
            this.correctionSize = correctionSize;
        }

        public static BotAim None => new(BotAimType.None, default, default, 0);
    }

    // Decides, for any weapon, whether the target can be hit right now, which way to face, or which way to step to line up
    // Known limitation: ranged line-ups can deadlock. CombatBN steers with two things that don't share a goal: the path, which always heads for the
    // target's own tile even with only a bow, and the align step here, a 1px step toward whichever lane is closest this frame, only within
    // MaxAlignCorrection of it. When that lane is the other way from where the path is going, they pull against each other and the bot
    // jitters in place, and the align's no progress backoff (CombatBN.AlignNoProgressFrames) never fires because the jitter keeps it moving.
    // Or the path finishes next to the target with no lane in reach, and since a finished path is only rebuilt once the target moves, the
    // bot stands there. Both showed up in bot stuck runs (2026-11-22, see src/Engine/documentation/bots/bot_stuck_runs.txt) against targets
    // standing still, which is mostly dumb bots holding position, so it's likely rarer against players and bots that move. This could be
    // improved by picking a tile to shoot from (target in a lane with line of sight, nearest by walking) and pathing there, so the path and
    // the align agree, but it may not be worth the added complexity and pathfinding cost given how rarely it matters
    public static class BotAimer
    {
        // Furthest a bot will sidestep to line up an attack. Beyond this it paths toward the target normally
        const int MaxAlignCorrection = 24;
        const int LineOfSightStepPixels = 4;
        const int AlignStepProbePixels = 2;
        // Below this on either axis a diagonal step (~1.1px per axis) would overshoot it, so the bot steps along the other axis alone
        const int AlignDiagonalMinCorrection = 2;

        public static BotAim Evaluate(Character user, BotWeapon weapon, Character target)
        {
            IntPoint rel = GetRel(user, target);
            BotAimDir preferred = BotAimDir.FromOffset(rel);
            BotHitZone[] zones = weapon.GetZones(user).zones;

            bool canFire = false;
            BotAimDir fireDir = default;
            IntPoint bestCorrection = default;
            int bestCorrectionSize = int.MaxValue;
            BotHitZone bestZone = default;
            for (int i = 0; i < zones.Length; i++)
            {
                BotHitZone zone = zones[i];
                if (zone.Contains(rel))
                {
                    if (weapon.needsLineOfSight && !HasLineOfSight(user, IntPoint.Zero, target, zone, weapon))
                    {
                        continue;
                    }

                    // Any direction that already lines up beats walking around to the preferred one, but the preferred one wins ties
                    if (!canFire || zone.dir.Equals(preferred))
                    {
                        canFire = true;
                        fireDir = zone.dir;
                    }
                    continue;
                }

                IntPoint correction = zone.GetCorrection(rel);
                int correctionSize = Math.Max(Math.Abs(correction.x), Math.Abs(correction.y));
                // Lining up with a lane that's blocked, or that's on the far side of a wall, would just flip flop between aligning into it
                // and pathing out of it. The whole wall collider must be able to slide there in a straight line, the same check the align
                // step makes, or the bot would accept a spot its body can't reach and stall flush against the wall
                if (correctionSize < bestCorrectionSize
                    && CanSlide(user, correction)
                    && (!weapon.needsLineOfSight || HasLineOfSight(user, correction, target, zone, weapon)))
                {
                    bestCorrection = correction;
                    bestCorrectionSize = correctionSize;
                    bestZone = zone;
                }
            }

            if (canFire)
            {
                return new BotAim(BotAimType.Fire, fireDir, default, 0);
            }

            if (bestCorrectionSize <= MaxAlignCorrection && TryGetAlignStep(user, rel, bestZone, bestCorrection, out BotAimDir moveDir))
            {
                return new BotAim(BotAimType.Align, default, moveDir, bestCorrectionSize);
            }

            return BotAim.None;
        }

        // The zone the target is in, or else the closest one. For keeping aim held during attacks that read it late
        public static BotAimDir GetAimDir(Character user, BotWeapon weapon, Character target)
        {
            IntPoint rel = GetRel(user, target);
            BotHitZone[] zones = weapon.GetZones(user).zones;
            BotAimDir bestDir = BotAimDir.FromOffset(rel);
            int bestCorrectionSize = int.MaxValue;
            for (int i = 0; i < zones.Length; i++)
            {
                IntPoint correction = zones[i].GetCorrection(rel);
                int correctionSize = Math.Max(Math.Abs(correction.x), Math.Abs(correction.y));
                if (correctionSize < bestCorrectionSize)
                {
                    bestDir = zones[i].dir;
                    bestCorrectionSize = correctionSize;
                }
            }
            return bestDir;
        }

        // slot is the inventory slot to use, -1 for the equipped sword, BotWeaponSlot.LiftedSlot to throw what's carried, or RollSlot to roll
        public static void AddFireInputs(BehaviorInputs inputs, int slot, BotAimDir dir)
        {
            inputs.Clear();
            dir.AddHeldInputs(inputs.held);
            if (slot == -1)
            {
                inputs.pressed.Add(Control.Attack);
            }
            else if (slot == BotWeaponSlot.LiftedSlot)
            {
                inputs.pressed.Add(Control.Action);
            }
            else if (slot == BotWeaponSlot.RollSlot)
            {
                inputs.pressed.Add(Control.Roll);
            }
            else
            {
                inputs.pressed.Add(Control.GetSelectItemControl(slot));
                inputs.pressed.Add(Control.Item);
            }
        }

        static IntPoint GetRel(Character user, Character target)
        {
            return (target.pos - user.pos).ToIntPoint();
        }

        // Steps diagonally when both axes are off, else along the axis that's furthest off, or the other one if a wall is in the way.
        // Single axis steps on a diagonal approach would flip axes every frame as each step makes the other axis the furthest off.
        // A step must also bring the target closer to the zone, or the next frame's step would undo it, i.e. near a diagonal lane's
        // corner, where one axis fixes the along offset but pushes the target out across, and stepping back does the opposite
        static bool TryGetAlignStep(Character user, IntPoint rel, BotHitZone zone, IntPoint correction, out BotAimDir moveDir)
        {
            BotAimDir xStep = new(Math.Sign(correction.x), 0);
            BotAimDir yStep = new(0, Math.Sign(correction.y));
            BotAimDir diagonalStep = new(xStep.x, yStep.y);
            if (Math.Min(Math.Abs(correction.x), Math.Abs(correction.y)) >= AlignDiagonalMinCorrection && IsAlignStepUseful(user, rel, zone, diagonalStep, correction))
            {
                moveDir = diagonalStep;
                return true;
            }

            bool xFirst = Math.Abs(correction.x) >= Math.Abs(correction.y);
            BotAimDir first = xFirst ? xStep : yStep;
            BotAimDir second = xFirst ? yStep : xStep;

            if (IsAlignStepUseful(user, rel, zone, first, correction))
            {
                moveDir = first;
                return true;
            }
            if (IsAlignStepUseful(user, rel, zone, second, correction))
            {
                moveDir = second;
                return true;
            }

            moveDir = default;
            return false;
        }

        // Moving the attacker by step moves the target's offset from it the opposite way
        static bool IsAlignStepUseful(Character user, IntPoint rel, BotHitZone zone, BotAimDir step, IntPoint correction)
        {
            if ((step.x == 0 && step.y == 0) || !IsWalkable(user, step, correction)) return false;
            return zone.GetOffsetSize(new IntPoint(rel.x - step.x, rel.y - step.y)) < zone.GetOffsetSize(rel);
        }

        // Probes the whole wall collider, not just pos. A point check passes when the collider's edge is already flush against a tile,
        // and the bot would hold the step into it forever. Never further than the correction left on each axis though: with the lane
        // 1px away and a wall 1px past it, a 2px probe fails, the path takes over and steps back, and the next align steps in again, forever
        static bool IsWalkable(Character user, BotAimDir step, IntPoint correction)
        {
            int probeX = step.x * Math.Min(AlignStepProbePixels, Math.Max(Math.Abs(correction.x), 1));
            int probeY = step.y * Math.Min(AlignStepProbePixels, Math.Max(Math.Abs(correction.y), 1));
            return IsRectClear(user, user.colliderComponent.GetWallColliderBoundingRect().Clone(probeX, probeY));
        }

        // Whether the wall collider can move by offset in a straight line without overlapping a wall tile
        public static bool CanSlide(Character user, IntPoint offset)
        {
            IntRect rect = user.colliderComponent.GetWallColliderBoundingRect();
            int distance = Math.Max(Math.Abs(offset.x), Math.Abs(offset.y));
            for (int step = LineOfSightStepPixels; step < distance; step += LineOfSightStepPixels)
            {
                if (!IsRectClear(user, rect.Clone(offset.x * step / distance, offset.y * step / distance)))
                {
                    return false;
                }
            }
            return IsRectClear(user, rect.Clone(offset.x, offset.y));
        }

        // Also has to be walkable by the bot's pathfinding rules, or aligning would step into a pit, or water mid fight. Both checks are
        // needed: the pathfinder counts a bush the bot can lift as walkable, but it still can't step into one. Spikes are walkable but
        // off limits too, since pathfinding only makes them costly and a step has no cheaper way around. Only new ones though, or a bot
        // already on spikes could never line up a shot
        static bool IsRectClear(Character user, IntRect rect)
        {
            IntRect currentRect = user.colliderComponent.GetWallColliderBoundingRect();
            for (int i = rect.y1 / 8; i <= (rect.y2 - 1) / 8; i++)
            {
                for (int j = rect.x1 / 8; j <= (rect.x2 - 1) / 8; j++)
                {
                    TileInstance? tileInstance = user.baseLayer.GetTileInstance(i, j);
                    if (tileInstance?.collider != null)
                    {
                        return false;
                    }
                    if (tileInstance?.tileData.hasBotHazardTag == true && user.bot != null && !IsTileInRect(currentRect, i, j))
                    {
                        return false;
                    }
                    if (tileInstance != null && user.bot != null && !user.bot.IsTilePathableForPathfinding(tileInstance.Value.tileData, new GridCoords(i, j)))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        static bool IsTileInRect(IntRect rect, int i, int j)
        {
            return i >= rect.y1 / 8 && i <= (rect.y2 - 1) / 8 && j >= rect.x1 / 8 && j <= (rect.x2 - 1) / 8;
        }

        // userOffset is where the user would be relative to where it is now, for checking a spot it could align to
        static bool HasLineOfSight(Character user, IntPoint userOffset, Character target, BotHitZone zone, BotWeapon weapon)
        {
            bool hitsHookable = weapon.itemType == ItemType.hookshot;
            if (zone.projectileSpawnBox is IntRect spawnBox)
            {
                return HasProjectileLineOfSight(user, userOffset, target, zone.dir, spawnBox, hitsHookable);
            }
            return HasTraceLineOfSight(user, user.GetCenterPos().AddXY(userOffset.x, userOffset.y), target, zone.dir, hitsHookable);
        }

        // Projectiles and thrown boomerangs fly over ledges and projflyover tiles (i.e. a used bed's sides), except the hookshot,
        // which still latches onto hookable ones
        static bool BlocksShot(TileInstance tileInstance, bool hitsHookable)
        {
            TileData tileData = tileInstance.tileData;
            return tileInstance.collider != null && !tileInstance.IsLedge() && (!tileData.hasProjFlyOverTag || (hitsHookable && tileData.hasHookableTag));
        }

        // Sweeps the projectile's whole hitbox from where it spawns until it reaches the target's hurtbox, since a wide one (i.e. the
        // hookshot) clips walls a line through the target misses
        static bool HasProjectileLineOfSight(Character user, IntPoint userOffset, Character target, BotAimDir dir, IntRect spawnBox, bool hitsHookable)
        {
            IntRect start = spawnBox.AddXY(user.pos.x.intVal + userOffset.x, user.pos.y.intVal + userOffset.y);
            IntRect hurtbox = Character.DamagableRect.Clone(target.pos.x.intVal, target.pos.y.intVal);
            int reach = dir.x > 0 ? hurtbox.x1 - start.x2
                : dir.x < 0 ? start.x1 - hurtbox.x2
                : dir.y > 0 ? hurtbox.y1 - start.y2
                : start.y1 - hurtbox.y2;
            IntRect end = start.AddXY(dir.x * Math.Max(0, reach), dir.y * Math.Max(0, reach));
            IntRect swept = new(Math.Min(start.x1, end.x1), Math.Min(start.y1, end.y1), Math.Max(start.x2, end.x2), Math.Max(start.y2, end.y2));

            for (int i = swept.y1 / 8; i <= (swept.y2 - 1) / 8; i++)
            {
                for (int j = swept.x1 / 8; j <= (swept.x2 - 1) / 8; j++)
                {
                    TileInstance? tileInstance = user.baseLayer.GetTileInstance(i, j);
                    if (tileInstance is TileInstance tile && BlocksShot(tile, hitsHookable))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        // Traced back from the target along the shot's line, since that's where the shot actually travels near it. Stops level with the
        // user along the aim, since past that the trace would test tiles behind the user when the target is off the aim's exact line
        static bool HasTraceLineOfSight(Character user, FdPoint userCenter, Character target, BotAimDir dir, bool hitsHookable)
        {
            FdPoint end = target.GetCenterPos();
            FdPoint delta = userCenter.DirTo(end);
            int distance = ((delta.x.intVal * dir.x) + (delta.y.intVal * dir.y)) / ((dir.x * dir.x) + (dir.y * dir.y));
            for (int offset = LineOfSightStepPixels; offset < distance; offset += LineOfSightStepPixels)
            {
                if (IsSolid(user, end.AddXY(-offset * dir.x, -offset * dir.y), hitsHookable))
                {
                    return false;
                }
            }
            return true;
        }

        static bool IsSolid(Character user, FdPoint pos, bool hitsHookable)
        {
            TileInstance? tileInstance = user.baseLayer.GetTileInstance(pos.y.intVal / 8, pos.x.intVal / 8);
            return tileInstance is TileInstance tile && BlocksShot(tile, hitsHookable);
        }
    }
}
