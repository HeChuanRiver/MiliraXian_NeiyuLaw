using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraXian.Characters.Zhaoli
{
    public class HediffCompProperties_ZhaoliKarmaLinks : HediffCompProperties
    {
        public int maxLinks = 20;
        public int linkDurationTicks = 1800000;

        public HediffCompProperties_ZhaoliKarmaLinks()
        {
            compClass = typeof(HediffComp_ZhaoliKarmaLinks);
        }
    }

    public class HediffComp_ZhaoliKarmaLinks : HediffComp
    {
        private List<Pawn> linkedPawns = new();
        private List<Pawn> suspendedPlayerLinks;
        private int balanceRevision = -1;

        public bool CanUseSubstitute() => !ZhaoliPowerBalance.Sealed && !ZhaoliDingshuUtility.RevivalLocked(Pawn);

        public HediffCompProperties_ZhaoliKarmaLinks PropsLinks => (HediffCompProperties_ZhaoliKarmaLinks)props;

        public int ActiveLinkCount
        {
            get
            {
                CleanupInvalidLinks();
                return linkedPawns.Count;
            }
        }

        public override string CompLabelInBracketsExtra => "MX_ZL_LinkLabelExtra".Translate(ActiveLinkCount, PropsLinks.maxLinks).ToString();

        public override string CompTipStringExtra => "MX_ZL_LinkTipExtra".Translate(ActiveLinkCount, PropsLinks.maxLinks).ToString();

        public override string CompDescriptionExtra => BuildLinkSummary();

        public override void CompExposeData()
        {
            Scribe_Collections.Look(ref linkedPawns, "linkedPawns", LookMode.Reference);
            Scribe_Collections.Look(ref suspendedPlayerLinks, "suspendedPlayerLinks", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                CleanupInvalidLinks();
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (ZhaoliKarmaUtility.IsZhaoli(Pawn) && Pawn.Faction == Faction.OfPlayer)
                yield return ZhaoliPlayerChallengeUtility.CreateGizmo(Pawn);
        }

        internal void SuspendPlayerLinksForChallenge()
        {
            if (suspendedPlayerLinks != null) return;
            CleanupInvalidLinks();
            suspendedPlayerLinks = linkedPawns;
            linkedPawns = new List<Pawn>();
        }

        internal void RestorePlayerLinksAfterChallenge()
        {
            if (suspendedPlayerLinks == null) return;
            LimitActiveLinks(0);
            // 旧档在等待归队时可能只保存了挂起名单，原目标的剩余期限仍在。
            foreach (Pawn target in suspendedPlayerLinks)
            {
                if (target == null || target.Dead || target.Destroyed) continue;
                var link = ZhaoliKarmaUtility.GetLinkTargetComp(target);
                if (link != null && link.Zhaoli == null && link.parent.TryGetComp<HediffComp_Disappears>()?.ticksToDisappear > 0)
                    link.SetZhaoli(Pawn);
            }
            linkedPawns = suspendedPlayerLinks;
            suspendedPlayerLinks = null;
            LimitActiveLinks(PropsLinks.maxLinks);
        }

        internal void LimitActiveLinks(int limit)
        {
            limit = System.Math.Max(0, limit);
            CleanupInvalidLinks();
            while (linkedPawns.Count > limit) BreakLink(linkedPawns[^1]);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (balanceRevision != ZhaoliPowerBalance.Profile.Revision)
            {
                balanceRevision = ZhaoliPowerBalance.Profile.Revision;
                // 读入旧档和切换档位时都要执行一次容量限制。
                LimitActiveLinks(PropsLinks.maxLinks);
                if (ZhaoliPowerBalance.Sealed)
                {
                    foreach (Pawn target in linkedPawns)
                    {
                        var duration = target?.health?.hediffSet?.GetFirstHediffOfDef(
                            DefDatabase<HediffDef>.GetNamed(ZhaoliKarmaUtility.LinkTargetHediffDefName))?.TryGetComp<HediffComp_Disappears>();
                        if (duration != null && duration.ticksToDisappear > PropsLinks.linkDurationTicks)
                            duration.SetDuration(PropsLinks.linkDurationTicks);
                    }
                }
            }
            if (ZhaoliPowerBalance.Sealed) return;
            if (Pawn != null && Pawn.IsHashIntervalTick(250))
            {
                CleanupInvalidLinks();
            }
        }

        public bool CanLinkTarget(Pawn target, out string failureReason)
        {
            failureReason = null;
            if (ZhaoliPowerBalance.Sealed) { failureReason = "MX_Power_AbilitiesSealed".Translate(); return false; }
            if (!ZhaoliKarmaUtility.CanCarryKarmaLink(target) || target.health?.hediffSet == null || target.Dead || target.Destroyed)
            {
                failureReason = "MX_ZL_LinkTargetInvalid".Translate().ToString();
                return false;
            }

            if (target == Pawn)
            {
                failureReason = "MX_ZL_LinkCannotTargetSelf".Translate().ToString();
                return false;
            }

            return CanAllocateLink(target, out failureReason);
        }

        internal bool CanAllocateLink(Pawn target, out string failureReason)
        {
            failureReason = null;
            CleanupInvalidLinks();
            HediffComp_ZhaoliKarmaLinkTarget targetComp = ZhaoliKarmaUtility.GetLinkTargetComp(target);
            if ((targetComp?.Zhaoli != null && targetComp.Zhaoli != Pawn) || suspendedPlayerLinks?.Contains(target) == true)
            {
                failureReason = "MX_ZL_LinkTargetAlreadyLinkedOther".Translate().ToString();
                return false;
            }

            if (targetComp?.Zhaoli == Pawn && linkedPawns.Contains(target))
            {
                return true;
            }

            if (linkedPawns.Count >= PropsLinks.maxLinks)
            {
                failureReason = "MX_ZL_LinkLimitReached".Translate().ToString();
                return false;
            }

            return true;
        }

        public bool TryAddOrRefreshLink(Pawn target, out bool createdNewLink, out string failureReason)
        {
            createdNewLink = false;
            if (!CanLinkTarget(target, out failureReason))
            {
                return false;
            }

            HediffDef linkDef = DefDatabase<HediffDef>.GetNamedSilentFail(ZhaoliKarmaUtility.LinkTargetHediffDefName);
            if (linkDef == null || target?.health == null)
            {
                failureReason = "MX_ZL_LinkHediffDefMissing".Translate().ToString();
                return false;
            }

            Hediff hediff = target.health.GetOrAddHediff(linkDef);
            HediffWithComps hediffWithComps = hediff as HediffWithComps;
            if (hediffWithComps == null)
            {
                failureReason = "MX_ZL_LinkHediffCreateFailed".Translate().ToString();
                return false;
            }

            HediffComp_ZhaoliKarmaLinkTarget linkTargetComp = hediffWithComps.GetComp<HediffComp_ZhaoliKarmaLinkTarget>();
            if (linkTargetComp == null)
            {
                failureReason = "MX_ZL_LinkHediffCompMissing".Translate().ToString();
                return false;
            }

            linkTargetComp.SetZhaoli(Pawn);
            hediffWithComps.GetComp<HediffComp_Disappears>()?.SetDuration(PropsLinks.linkDurationTicks);
            if (!linkedPawns.Contains(target))
            {
                linkedPawns.Add(target);
                createdNewLink = true;
            }
            target.health.Notify_HediffChanged(hediff);

            return true;
        }

        public void RemoveLinkReference(Pawn target)
        {
            if (target == null)
            {
                return;
            }

            linkedPawns.RemoveAll(pawn => pawn == null || pawn == target);
            suspendedPlayerLinks?.RemoveAll(pawn => pawn == null || pawn == target);
        }

        public void BreakLink(Pawn target)
        {
            if (target == null)
            {
                return;
            }

            RemoveLinkReference(target);
            ZhaoliKarmaUtility.RemoveTargetLinkHediff(target, Pawn);
            ZhaoliKarmaUtility.RemoveOverflowBurden(target);
        }

        public bool TryDistributeOverflow(int overflowCount)
        {
            if (overflowCount <= 0)
            {
                return true;
            }

            List<Pawn> eligiblePawns = GetEligibleOverflowPawns();
            if (eligiblePawns.Count < overflowCount)
            {
                return false;
            }

            for (int i = 0; i < overflowCount; i++)
            {
                int index = Rand.Range(0, eligiblePawns.Count);
                Pawn selectedPawn = eligiblePawns[index];
                eligiblePawns.RemoveAt(index);
                ZhaoliKarmaUtility.ApplyOverflowBurden(selectedPawn);
            }

            return true;
        }

        public Pawn GetRandomLiveLinkedPawn()
        {
            if (!CanUseSubstitute()) return null;
            List<Pawn> liveLinkedPawns = new();
            CleanupInvalidLinks();
            for (int i = 0; i < linkedPawns.Count; i++)
            {
                Pawn linkedPawn = linkedPawns[i];
                if (linkedPawn == null || linkedPawn.Dead || linkedPawn.Destroyed)
                {
                    continue;
                }

                liveLinkedPawns.Add(linkedPawn);
            }

            if (liveLinkedPawns.Count == 0)
            {
                return null;
            }

            return liveLinkedPawns[Rand.Range(0, liveLinkedPawns.Count)];
        }

        internal bool TryResurrectWithSubstitute(Pawn substitute)
        {
            if (!CanUseSubstitute() || !Pawn.Dead || Pawn.Discarded
                || substitute == null || substitute.Dead || substitute.Destroyed
                || !linkedPawns.Contains(substitute) || !ZhaoliKarmaUtility.HasLinkFrom(substitute, Pawn))
            {
                return false;
            }

            substitute.Kill(null);
            if (!substitute.Dead) return false;

            BreakLink(substitute);
            bool returned = Pawn.Dead && ResurrectionUtility.TryResurrect(Pawn, new ResurrectionParams
            {
                gettingScarsChance = 0f,
                canKidnap = false,
                canTimeoutOrFlee = false,
                useAvoidGridSmart = true,
                canSteal = false,
                noLord = true,
                invisibleStun = true,
                removeDiedThoughts = true
            });
            if (returned) ZhaoliReactions.Get(Pawn)?.SubstituteDied(substitute);
            return returned;
        }

        private List<Pawn> GetEligibleOverflowPawns()
        {
            List<Pawn> eligiblePawns = new();
            CleanupInvalidLinks();
            for (int i = 0; i < linkedPawns.Count; i++)
            {
                Pawn linkedPawn = linkedPawns[i];
                if (linkedPawn == null || linkedPawn.Dead || linkedPawn.Destroyed)
                {
                    continue;
                }

                if (ZhaoliKarmaUtility.HasOverflowBurden(linkedPawn))
                {
                    continue;
                }

                eligiblePawns.Add(linkedPawn);
            }

            return eligiblePawns;
        }

        private void CleanupInvalidLinks()
        {
            HashSet<Pawn> seenPawns = new();
            for (int i = linkedPawns.Count - 1; i >= 0; i--)
            {
                Pawn linkedPawn = linkedPawns[i];
                if (linkedPawn == null || linkedPawn.Destroyed || !seenPawns.Add(linkedPawn))
                {
                    linkedPawns.RemoveAt(i);
                    continue;
                }
                if (ZhaoliKarmaUtility.HasLinkFrom(linkedPawn, Pawn)) continue;
                // 已转交的链接及其代偿归新施法者所有。
                if (ZhaoliKarmaUtility.GetLinkTargetComp(linkedPawn)?.Zhaoli == null)
                    ZhaoliKarmaUtility.RemoveOverflowBurden(linkedPawn);
                linkedPawns.RemoveAt(i);
            }
        }

        private string BuildLinkSummary()
        {
            CleanupInvalidLinks();
            StringBuilder stringBuilder = new();
            stringBuilder.Append("MX_ZL_LinkTipExtra".Translate(ActiveLinkCount, PropsLinks.maxLinks).ToString());
            if (linkedPawns.Count == 0)
            {
                stringBuilder.AppendLine();
                stringBuilder.Append("MX_ZL_LinkListNone".Translate().ToString());
                return stringBuilder.ToString();
            }

            stringBuilder.AppendLine();
            stringBuilder.Append("MX_ZL_LinkListHeader".Translate().Colorize(ZhaoliText.Violet));
            for (int i = 0; i < linkedPawns.Count; i++)
            {
                Pawn linkedPawn = linkedPawns[i];
                if (linkedPawn == null)
                {
                    continue;
                }

                stringBuilder.AppendLine();
                stringBuilder.Append("  - ");
                stringBuilder.Append(linkedPawn.LabelShortCap);
                if (ZhaoliKarmaUtility.HasOverflowBurden(linkedPawn))
                {
                    stringBuilder.Append("MX_ZL_LinkOverflowBurdenSuffix".Translate().Colorize(ZhaoliText.Plum));
                }
            }

            return stringBuilder.ToString();
        }
    }

    public class HediffCompProperties_ZhaoliKarmaLinkTarget : HediffCompProperties
    {
        public HediffCompProperties_ZhaoliKarmaLinkTarget()
        {
            compClass = typeof(HediffComp_ZhaoliKarmaLinkTarget);
        }
    }

    public class HediffComp_ZhaoliKarmaLinkTarget : HediffComp
    {
        private Pawn zhaoli;

        public Pawn Zhaoli => zhaoli;

        // Also expires old animal links that are no longer present in the caster's list.
        public override bool CompShouldRemove => Pawn?.def?.race?.Animal == true;

        public override string CompLabelInBracketsExtra => zhaoli?.LabelShortCap;

        public override string CompTipStringExtra
        {
            get
            {
                if (zhaoli == null)
                {
                    return "MX_ZL_LinkTargetTipGeneric".Translate().ToString();
                }

                return "MX_ZL_LinkTargetTipNamed".Translate(zhaoli.LabelShortCap).ToString();
            }
        }

        public override void CompExposeData()
        {
            // 挑战战败后，原角色由 WorldPawns 保管到次日归队。
            Scribe_References.Look(ref zhaoli, "zhaoli", saveDestroyedThings: zhaoli is { Destroyed: true, Discarded: false }
                && zhaoli.IsWorldPawn());
        }

        public override void CompPostPostRemoved()
        {
            ZhaoliKarmaUtility.GetLinkComp(zhaoli)?.RemoveLinkReference(Pawn);
            // 死亡时由代偿自身的移除组件清理，避免在死亡通知中同时删除两个状态。
            if (!Pawn.Dead) ZhaoliKarmaUtility.RemoveOverflowBurden(Pawn);
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            Pawn.health.RemoveHediff(parent);
        }

        public void SetZhaoli(Pawn pawn)
        {
            zhaoli = pawn;
        }
    }

    public class GameComponent_ZhaoliKarma : GameComponent
    {
        private List<Pawn> pendingResurrectionPawns = new();
        private List<ZhaoliPendingDingshuLink> pendingDingshuLinks = new();
        private List<ZhaoliPendingRebirth> pendingRebirths = new();
        private int nextRebirthCheckTick = int.MaxValue;

        public GameComponent_ZhaoliKarma(Game game)
        {
        }

        public override void LoadedGame()
        {
            // The lock lives in the manager, not in this save, so it must be reapplied.
            foreach (var pending in pendingRebirths) ZhaoliSCMActivity.Sync(pending?.pawn);
        }

        public void RegisterPendingResurrection(Pawn pawn)
        {
            pendingResurrectionPawns ??= new();

            if (pawn == null || pendingResurrectionPawns.Contains(pawn))
            {
                return;
            }

            pendingResurrectionPawns.Add(pawn);
        }

        public void RegisterPendingDingshuLink(Pawn zhaoli, Pawn targetPawn, int expireTick)
        {
            pendingDingshuLinks ??= new();

            if (zhaoli == null || targetPawn == null)
            {
                return;
            }

            for (int i = 0; i < pendingDingshuLinks.Count; i++)
            {
                ZhaoliPendingDingshuLink pendingLink = pendingDingshuLinks[i];
                if (pendingLink?.zhaoli == zhaoli && pendingLink.targetPawn == targetPawn)
                {
                    pendingLink.expireTick = expireTick;
                    return;
                }
            }

            pendingDingshuLinks.Add(new ZhaoliPendingDingshuLink(zhaoli, targetPawn, expireTick));
        }

        public bool IsPending(Pawn pawn)
        {
            if (pendingRebirths == null)
            {
                return false;
            }

            if (pawn == null)
            {
                return false;
            }

            for (int i = 0; i < pendingRebirths.Count; i++)
            {
                if (pendingRebirths[i]?.pawn == pawn)
                {
                    return true;
                }
            }

            return false;
        }

        public void RegisterPendingRebirth(Pawn pawn, int rebirthTick)
        {
            pendingRebirths ??= new();

            if (pawn == null)
            {
                return;
            }

            for (int i = 0; i < pendingRebirths.Count; i++)
            {
                if (pendingRebirths[i]?.pawn == pawn)
                {
                    pendingRebirths[i].rebirthTick = rebirthTick;
                    pendingRebirths[i].retryAfterTick = 0;
                    nextRebirthCheckTick = System.Math.Min(nextRebirthCheckTick, rebirthTick);
                    return;
                }
            }

            pendingRebirths.Add(new ZhaoliPendingRebirth(pawn, rebirthTick));
            ZhaoliSCMActivity.Sync(pawn);
            nextRebirthCheckTick = System.Math.Min(nextRebirthCheckTick, rebirthTick);
        }

        public override void GameComponentTick()
        {
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            pendingResurrectionPawns ??= new();

            pendingDingshuLinks ??= new();

            pendingRebirths ??= new();

            if (pendingResurrectionPawns.Count == 0 && pendingDingshuLinks.Count == 0 && pendingRebirths.Count == 0)
            {
                return;
            }

            for (int i = pendingResurrectionPawns.Count - 1; i >= 0; i--)
            {
                Pawn pawn = pendingResurrectionPawns[i];
                pendingResurrectionPawns.RemoveAt(i);
                ProcessPendingResurrection(pawn);
            }

            int currentTick = Find.TickManager.TicksGame;
            for (int i = pendingDingshuLinks.Count - 1; i >= 0; i--)
            {
                ZhaoliPendingDingshuLink pendingLink = pendingDingshuLinks[i];
                if (pendingLink?.zhaoli == null || pendingLink.targetPawn == null || pendingLink.zhaoli.Discarded || pendingLink.targetPawn.Discarded)
                {
                    pendingDingshuLinks.RemoveAt(i);
                    continue;
                }

                if (currentTick > pendingLink.expireTick)
                {
                    pendingDingshuLinks.RemoveAt(i);
                    continue;
                }

                if (pendingLink.targetPawn.Dead || pendingLink.targetPawn.Destroyed)
                {
                    continue;
                }

                HediffComp_ZhaoliKarmaLinks linkComp = ZhaoliKarmaUtility.GetLinkComp(pendingLink.zhaoli);
                if (linkComp == null)
                {
                    pendingDingshuLinks.RemoveAt(i);
                    continue;
                }

                linkComp.TryAddOrRefreshLink(pendingLink.targetPawn, out _, out _);
                pendingDingshuLinks.RemoveAt(i);
            }

            if (pendingRebirths.Count == 0 || currentTick < nextRebirthCheckTick)
            {
                return;
            }

            nextRebirthCheckTick = int.MaxValue;
            for (int i = pendingRebirths.Count - 1; i >= 0; i--)
            {
                ZhaoliPendingRebirth pendingRebirth = pendingRebirths[i];
                if (pendingRebirth?.pawn == null || pendingRebirth.pawn.Discarded)
                {
                    pendingRebirths.RemoveAt(i);
                    ZhaoliSCMActivity.Sync(pendingRebirth?.pawn);
                    continue;
                }

                if (!pendingRebirth.pawn.Dead)
                {
                    ZhaoliScenarioUtility.GetRaidStateComp(pendingRebirth.pawn)?.FinishPlayerChallengeReturn();
                    pendingRebirths.RemoveAt(i);
                    ZhaoliSCMActivity.Sync(pendingRebirth.pawn);
                    continue;
                }

                if (currentTick < pendingRebirth.NextAttemptTick)
                {
                    nextRebirthCheckTick = System.Math.Min(nextRebirthCheckTick, pendingRebirth.NextAttemptTick);
                    continue;
                }

                ZhaoliRebirthUtility.PreparePawnForPendingRebirth(pendingRebirth.pawn);

                if (!ZhaoliRebirthUtility.TryFindRebirthLocation(out Map map, out IntVec3 cell))
                {
                    pendingRebirth.retryAfterTick = currentTick + 600;
                    nextRebirthCheckTick = System.Math.Min(nextRebirthCheckTick, pendingRebirth.NextAttemptTick);
                    continue;
                }

                if (!ResurrectionUtility.TryResurrect(pendingRebirth.pawn, new ResurrectionParams
                {
                    gettingScarsChance = 0f,
                    canKidnap = false,
                    canTimeoutOrFlee = false,
                    sappers = false,
                    useAvoidGridSmart = true,
                    canSteal = false,
                    breachers = false,
                    canPickUpOpportunisticWeapons = false,
                    restoreMissingParts = true,
                    noLord = true,
                    dontSpawn = true,
                    invisibleStun = true,
                    removeDiedThoughts = false
                }))
                {
                    pendingRebirth.retryAfterTick = currentTick + 600;
                    nextRebirthCheckTick = System.Math.Min(nextRebirthCheckTick, pendingRebirth.NextAttemptTick);
                    continue;
                }

                if (pendingRebirth.pawn.IsWorldPawn())
                {
                    Find.WorldPawns.RemovePawn(pendingRebirth.pawn);
                }

                ZhaoliScenarioUtility.GetRaidStateComp(pendingRebirth.pawn)?.FinishPlayerChallengeReturn();
                GenSpawn.Spawn(pendingRebirth.pawn, cell, map);
                ZhaoliRebirthUtility.FinalizeReturnedPawn(pendingRebirth.pawn);
                ZhaoliScenarioUtility.EnsureDefaultLoadout(pendingRebirth.pawn);
                ZhaoliRebirthUtility.NotifyApparelResurrected(pendingRebirth.pawn);
                Messages.Message("MX_ZL_RebirthReturned".Translate(), pendingRebirth.pawn, MessageTypeDefOf.PositiveEvent);
                pendingRebirths.RemoveAt(i);
                ZhaoliSCMActivity.Sync(pendingRebirth.pawn);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref pendingResurrectionPawns, "pendingResurrectionPawns", LookMode.Reference);
            Scribe_Collections.Look(ref pendingDingshuLinks, "pendingDingshuLinks", LookMode.Deep);
            Scribe_Collections.Look(ref pendingRebirths, "pendingRebirths", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                pendingResurrectionPawns ??= new();

                pendingDingshuLinks ??= new();

                pendingRebirths ??= new();

                pendingResurrectionPawns.RemoveAll(pawn => pawn == null || pawn.Discarded);
                pendingDingshuLinks.RemoveAll(entry => entry == null || entry.zhaoli == null || entry.targetPawn == null || entry.zhaoli.Discarded || entry.targetPawn.Discarded);
                pendingRebirths.RemoveAll(entry => entry == null || entry.pawn == null || entry.pawn.Discarded);
                RecalculateNextRebirthCheckTick();
            }
        }

        private void RecalculateNextRebirthCheckTick()
        {
            nextRebirthCheckTick = int.MaxValue;
            for (int index = 0; index < pendingRebirths.Count; index++)
            {
                ZhaoliPendingRebirth entry = pendingRebirths[index];
                if (entry != null)
                {
                    nextRebirthCheckTick = System.Math.Min(nextRebirthCheckTick, entry.NextAttemptTick);
                }
            }
        }

        private static void ProcessPendingResurrection(Pawn pawn)
        {
            if (ZhaoliPowerBalance.Sealed) return;
            if (pawn == null || pawn.Discarded || !pawn.Dead)
            {
                return;
            }

            HediffComp_ZhaoliKarmaLinks linkComp = ZhaoliKarmaUtility.GetLinkComp(pawn);
            if (linkComp?.TryResurrectWithSubstitute(linkComp.GetRandomLiveLinkedPawn()) != true)
            {
                ZhaoliRebirthUtility.TryScheduleAfterDeath(pawn);
                return;
            }

            ZhaoliRebirthUtility.FinalizeReturnedPawn(pawn);
            ZhaoliScenarioUtility.EnsureDefaultLoadout(pawn);
            ZhaoliRebirthUtility.NotifyApparelResurrected(pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_Pawn_Kill_ZhaoliSubstitute
    {
        private static readonly Dictionary<Pawn, Pawn> pendingSubstitutePawns = new();

        public static bool HasPendingSubstitute(Pawn pawn)
        {
            return pawn != null && pendingSubstitutePawns.ContainsKey(pawn);
        }

        public static void Prefix(Pawn __instance)
        {
            if (!ZhaoliKarmaUtility.IsZhaoli(__instance) || __instance.health == null || __instance.Dead)
            {
                return;
            }

            HediffComp_ZhaoliKarmaLinks linkComp = ZhaoliKarmaUtility.GetLinkComp(__instance);
            Pawn sacrificePawn = linkComp?.GetRandomLiveLinkedPawn();
            if (sacrificePawn == null)
            {
                pendingSubstitutePawns.Remove(__instance);
                return;
            }

            pendingSubstitutePawns[__instance] = sacrificePawn;
        }

        public static void Postfix(Pawn __instance)
        {
            if (!ZhaoliKarmaUtility.IsZhaoli(__instance)) return;
            if (!pendingSubstitutePawns.Remove(__instance, out Pawn sacrificePawn)
                || __instance.health == null || !__instance.Dead) return;

            bool isRaidState = ZhaoliScenarioUtility.IsRaidState(__instance);
            HediffComp_ZhaoliKarmaLinks linkComp = ZhaoliKarmaUtility.GetLinkComp(__instance);
            if (linkComp?.TryResurrectWithSubstitute(sacrificePawn) != true) return;

            ZhaoliScenarioUtility.EnsureDefaultLoadout(__instance);
            ZhaoliRebirthUtility.NotifyApparelResurrected(__instance);
            if (isRaidState)
            {
                ZhaoliRebirthUtility.RemoveRebirthHediff(__instance);
                ZhaoliScenarioUtility.GetRaidStateComp(__instance)?.NotifySubstituteTriggered();
                return;
            }

            ZhaoliRebirthUtility.RegisterRecruitGrowthDeath(__instance);
        }
    }
}
