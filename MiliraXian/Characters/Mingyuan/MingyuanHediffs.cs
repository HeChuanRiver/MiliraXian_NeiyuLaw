using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using MiliraXian.Characters.Common;

namespace MiliraXian.Characters.Mingyuan
{
    public class HediffCompProperties_MingyuanLifeBurn : HediffCompProperties
    {
        public int tickInterval = 120;
        public float baseDamage = 10f;
        public float damagePer100Layers = 2.5f;
        public float transferRadius = 30f;
        public float deathTransferProgressFraction = 0.1f;
        public float burnSelfStackFraction = 0.05f;
        public int decayDelayTicks = 600;
        public float decayFraction = 0.1f;
        public float removeBelowLayers = 0.5f;
        public int transferVisualLimit = 3;
        public int maxTransferTargets = 8;
        public int maxBurstExecutionsPerTick = 4;
        public int burstRetryTicks = 15;
        public int burstRetryJitterTicks = 45;
        public int maxDeathTransfersPerTick = 4;
        public int deathTransferTargetCooldownTicks = 300;

        public HediffCompProperties_MingyuanLifeBurn()
        {
            compClass = typeof(HediffComp_MingyuanLifeBurn);
        }
    }

    public class HediffComp_MingyuanLifeBurn : HediffComp
    {
        private static int burstBudgetTick = -1;
        private static int burstExecutionsThisTick;
        private static int deathTransferBudgetTick = -1;
        private static int deathTransfersThisTick;
        private static readonly Dictionary<int, int> DeathTransferLastReceivedTicks = new(256);
        private static readonly List<int> DeathTransferCooldownCleanupKeys = new(64);

        private Pawn instigator;
        private int ticksToNextDamage;
        private int lastExternalStackTick;
        private bool burstVisualSpawnedForDeath;
        private int pendingBurstTick;
        private bool executingBurst;
        private bool lastStackWasPropagation;
        internal void RecordEmberSource(bool propagation) => lastStackWasPropagation = propagation;
        private int EmberDecayDelay => PropsLifeBurn.decayDelayTicks
            + Mathf.RoundToInt(MingyuanEmberBook.Value(instigator, EmberEffect.DecayDelay) * 60f);
        private float EmberTransferRadius => PropsLifeBurn.transferRadius + MingyuanEmberBook.Value(instigator, EmberEffect.SpreadRadius);
        private bool DecayHeld => Current.Game?.GetComponent<GameComponent_MingyuanTimeBurn>()?.HoldsLifeBurn(Pawn) == true;

        public HediffCompProperties_MingyuanLifeBurn PropsLifeBurn => (HediffCompProperties_MingyuanLifeBurn)props;

        public float CurrentLayers => Mathf.Max(0f, parent?.Severity ?? 0f);

        public float ExecuteThreshold => MingyuanUtility.GetLifeBurnExecuteThreshold(Pawn);

        public float RemainingToExecute => Mathf.Max(0f, ExecuteThreshold - CurrentLayers);

        public float ExecuteProgress => Mathf.Clamp01(CurrentLayers / ExecuteThreshold);

        public float BurstDamage => MingyuanPowerBalance.Sealed ? 0f : ExecuteThreshold;

        public override string CompLabelInBracketsExtra => Mathf.RoundToInt(CurrentLayers) + "/" + Mathf.RoundToInt(ExecuteThreshold);

        public override string CompTipStringExtra
        {
            get
            {
                if (Pawn == null || CurrentLayers <= 0f)
                {
                    return null;
                }

                if (MingyuanPowerBalance.Sealed) return null;
                float layers = CurrentLayers;
                float moveAndWork = Mathf.Min(60f, layers / 100f * 5f);
                float combat = MingyuanStatUtility.LifeBurnCombatChange(layers) * 100f;
                float periodicDamage = PeriodicDamageFor(layers);
                float selfStack = layers * Mathf.Max(0f, PropsLifeBurn.burnSelfStackFraction);
                int waitSeconds = Mathf.CeilToInt(Mathf.Max(0, EmberDecayDelay - (CurrentTick - lastExternalStackTick)) / 60f);

                StringBuilder builder = new();
                if (MingyuanEmberBook.Has(instigator, EmberEffect.BurnInsight))
                    builder.AppendLine(EmberText.Get("StackSource", "最近叠层来源：")
                        + (lastStackWasPropagation ? EmberText.Get("Propagation", "死亡传播") : EmberText.Get("DirectStack", "直接施加"))
                        + " · " + (instigator?.LabelShort ?? ""));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipCurrentLayers".Translate(FormatNumber(layers).Colorize(EmberText.Flame)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipExecuteThreshold".Translate(FormatNumber(ExecuteThreshold)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipRemaining".Translate(FormatNumber(RemainingToExecute)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipProgress".Translate(FormatPercent(ExecuteProgress * 100f).Colorize(EmberText.Amber)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipBurstDamage".Translate(FormatNumber(BurstDamage)));
                builder.AppendLine();
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipPeriodicDamage".Translate(FormatNumber(periodicDamage)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipSelfStack".Translate(FormatNumber(selfStack)));
                builder.AppendLine(DecayHeld ? EmberText.Get("TimeEmberHoldTip", "时燃封存：老化期间，生命燃烧暂停衰减。").Colorize(EmberText.TimeBurn) : waitSeconds > 0
                    ? "MX_Mingyuan_LifeBurn_TipDecayWait".Translate(waitSeconds, FormatPercent(PropsLifeBurn.decayFraction * 100f))
                    : "MX_Mingyuan_LifeBurn_TipDecaying".Translate(FormatPercent(PropsLifeBurn.decayFraction * 100f)));
                builder.AppendLine();
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipDebuffMoveWork".Translate(FormatPercent(moveAndWork)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipDebuffDown".Translate(FormatPercent(combat)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipDebuffUp".Translate(FormatPercent(combat)));
                builder.AppendLine("MX_Mingyuan_LifeBurn_TipTransfer".Translate(
                    FormatPercent(PropsLifeBurn.deathTransferProgressFraction * 100f),
                    EmberTransferRadius.ToString("F0"),
                    Mathf.Max(1, PropsLifeBurn.maxTransferTargets).ToString(),
                    Mathf.CeilToInt(Mathf.Max(0, PropsLifeBurn.deathTransferTargetCooldownTicks) / 60f).ToString()));
                return builder.ToString().TrimEnd('\r', '\n');
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_References.Look(ref instigator, "instigator", false);
            Scribe_Values.Look(ref ticksToNextDamage, "ticksToNextDamage", 0);
            Scribe_Values.Look(ref pendingBurstTick, "pendingBurstTick", 0);
            Scribe_Values.Look(ref lastExternalStackTick, "lastExternalStackTick", 0);
            Scribe_Values.Look(ref lastStackWasPropagation, "emberLastStackWasPropagation");
        }

        public void SetInstigator(Pawn pawn)
        {
            if (pawn != null)
            {
                instigator = pawn;
            }
        }

        public void NotifyLifeBurnStack(Pawn pawn, bool refreshDecayTimer)
        {
            SetInstigator(pawn);
            int tick = CurrentTick;
            if (refreshDecayTimer || lastExternalStackTick <= 0)
            {
                lastExternalStackTick = tick;
            }
        }

        public bool TryTriggerBurstNow(Pawn burstInstigator)
        {
            if (MingyuanPowerBalance.Sealed) return false;
            if (Pawn == null
                || Pawn.Dead
                || Pawn.Destroyed
                || parent == null
                || MingyuanUtility.IsLifeBurnImmunePawn(Pawn))
            {
                return false;
            }

            if (executingBurst || pendingBurstTick > 0) return true;
            SetInstigator(burstInstigator);
            ExecuteOrQueueBurst();
            return true;
        }

        private void ExecuteOrQueueBurst()
        {
            if (TryUseTickBudget(ref burstBudgetTick, ref burstExecutionsThisTick, PropsLifeBurn.maxBurstExecutionsPerTick))
            {
                pendingBurstTick = 0;
                TriggerBurstDamage();
            }
            else
            {
                pendingBurstTick = CurrentTick + BurstRetryDelayTicks();
            }
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            ticksToNextDamage = Mathf.Max(1, PropsLifeBurn.tickInterval);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null || Pawn.Dead)
            {
                return;
            }

            if (MingyuanUtility.IsLifeBurnImmunePawn(Pawn) || MingyuanPowerBalance.Sealed)
            {
                Pawn.health.RemoveHediff(parent);
                return;
            }

            if (lastExternalStackTick <= 0)
            {
                lastExternalStackTick = CurrentTick;
            }

            if (pendingBurstTick > 0)
            {
                if (CurrentTick >= pendingBurstTick) ExecuteOrQueueBurst();
                return;
            }

            ticksToNextDamage--;
            if (ticksToNextDamage > 0)
            {
                return;
            }

            ticksToNextDamage = Mathf.Max(1, PropsLifeBurn.tickInterval);
            ApplyPeriodicEffects();
        }

        private void ApplyPeriodicEffects()
        {
            float layers = CurrentLayers;
            if (layers <= 0f)
            {
                Pawn.health.RemoveHediff(parent);
                return;
            }

            var periodicResult = MingyuanUtility.ApplyTrueDamage(Pawn, DamageDefOf.Burn, PeriodicDamageFor(layers), instigator);
            if (instigator != null && Pawn.HostileTo(instigator))
                MingyuanEmberBook.For(instigator)?.NotifyBurnDamage(periodicResult?.totalDamageDealt ?? 0f);
            if (Pawn.Dead || !Pawn.health.hediffSet.hediffs.Contains(parent)) return;

            float updated = CurrentLayers + layers * Mathf.Max(0f, PropsLifeBurn.burnSelfStackFraction);
            if (!DecayHeld && CurrentTick - lastExternalStackTick >= EmberDecayDelay)
                updated *= 1f - Mathf.Clamp01(PropsLifeBurn.decayFraction);
            if (updated <= PropsLifeBurn.removeBelowLayers)
            {
                Pawn.health.RemoveHediff(parent);
                return;
            }

            parent.Severity = Mathf.Min(parent.def.maxSeverity, updated);
            Pawn.health.Notify_HediffChanged(parent);
            if (CurrentLayers >= ExecuteThreshold) ExecuteOrQueueBurst();
        }

        private void LeaveEmbers()
        {
            if (!MingyuanEmberBook.Has(instigator, EmberEffect.EmberGround) || Pawn.MapHeld is not { } map) return;
            var node = MingyuanEmberBook.Config.Node(EmberEffect.EmberGround);
            Thing_MingyuanAscendantFlameScorch.IgniteArea(map, Pawn.PositionHeld, instigator, node.radius, node.durationTicks);
        }

        private void TriggerBurstDamage()
        {
            executingBurst = true;
            try
            {
                burstVisualSpawnedForDeath = true;
                SpawnBurstMote(Pawn.MapHeld, Pawn.PositionHeld);
                LeaveEmbers();
                var burstResult = MingyuanUtility.ApplyTrueDamage(Pawn, DamageDefOf.Burn, BurstDamage, instigator);
                if (instigator != null && Pawn.HostileTo(instigator))
                    MingyuanEmberBook.For(instigator)?.NotifyBurnDamage(burstResult?.totalDamageDealt ?? 0f);
                if (!Pawn.Dead && Pawn.health.hediffSet.hediffs.Contains(parent))
                    Pawn.health.RemoveHediff(parent);
            }
            finally
            {
                executingBurst = false;
            }
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            try
            {
                if (instigator != null && Pawn.HostileTo(instigator))
                    MingyuanEmberBook.For(instigator)?.NotifyBurnDeath();
                if (dinfo?.Instigator is Pawn killer && Pawn.HostileTo(killer))
                    MingyuanUtility.AddSelfBurn(killer, MingyuanEmberBook.Value(killer, EmberEffect.KillRecovery));
                if (MingyuanUtility.IsPillarDeath(Pawn, dinfo) && !burstVisualSpawnedForDeath)
                {
                    burstVisualSpawnedForDeath = true;
                    SetInstigator(dinfo.Value.Instigator as Pawn);
                    SpawnBurstMote(Pawn.MapHeld, Pawn.PositionHeld);
                    LeaveEmbers();
                }
                TransferLifeBurnOnDeath();
            }
            finally
            {
                MingyuanLifeBurnDeathVisualUtility.ReplacePersistentCorpseMark(Pawn, parent);
            }
        }

        private void TransferLifeBurnOnDeath()
        {
            if (MingyuanPowerBalance.Sealed) return;
            Map map = Pawn?.MapHeld;
            if (map == null || parent.Severity <= 0f)
            {
                return;
            }

            if (!TryUseTickBudget(ref deathTransferBudgetTick, ref deathTransfersThisTick, PropsLifeBurn.maxDeathTransfersPerTick))
            {
                return;
            }

            float transferProgress = Mathf.Max(0f, PropsLifeBurn.deathTransferProgressFraction);
            if (transferProgress <= 0f)
            {
                return;
            }

            IntVec3 originCell = Pawn.PositionHeld;
            int radiusSquared = Mathf.CeilToInt(EmberTransferRadius * EmberTransferRadius);
            List<Pawn> transferTargets = CombatTargetSnapshot.Rent(System.Array.Empty<Pawn>());
            try
            {
                IReadOnlyList<Pawn> spawnedPawns = map.mapPawns.AllPawnsSpawned;

                for (int i = 0; i < spawnedPawns.Count; i++)
                {
                    Pawn target = spawnedPawns[i];
                    if (target == null || target == Pawn || target.Dead || !target.Spawned)
                    {
                        continue;
                    }

                    if (target.PositionHeld.DistanceToSquared(originCell) <= radiusSquared
                        && MingyuanUtility.IsHostilePawn(target, instigator, out Pawn hostileTarget))
                    {
                        transferTargets.Add(hostileTarget);
                    }
                }

                if (transferTargets.Count == 0)
                {
                    return;
                }

                if (!burstVisualSpawnedForDeath)
                {
                    SpawnBurstMote(map, originCell);
                }
                transferTargets.Sort(delegate(Pawn left, Pawn right)
                {
                    int leftDistance = left.PositionHeld.DistanceToSquared(originCell);
                    int rightDistance = right.PositionHeld.DistanceToSquared(originCell);
                    return leftDistance.CompareTo(rightDistance);
                });

                int currentTick = CurrentTick;
                for (int i = transferTargets.Count - 1; i >= 0; i--)
                {
                    if (!CanReceiveDeathTransfer(transferTargets[i], currentTick))
                    {
                        transferTargets.RemoveAt(i);
                    }
                }

                if (transferTargets.Count == 0)
                {
                    return;
                }

                int transferCount = Mathf.Min(transferTargets.Count, Mathf.Max(1, PropsLifeBurn.maxTransferTargets));
                int visualCount = Mathf.Min(transferCount, Mathf.Max(0, PropsLifeBurn.transferVisualLimit));
                for (int i = 0; i < transferCount; i++)
                {
                    Pawn target = transferTargets[i];
                    if (target.Dead || target.Destroyed || !target.Spawned || target.Map != map
                        || !CanReceiveDeathTransfer(target, currentTick))
                    {
                        continue;
                    }

                    MarkDeathTransferReceived(target, currentTick);
                    float beforeTransfer = MingyuanUtility.GetLifeBurnLayers(target);
                    MingyuanUtility.AddLifeBurn(target, instigator, MingyuanUtility.GetLifeBurnExecuteThreshold(target) * transferProgress, fromPropagation: true);
                    if (MingyuanUtility.GetLifeBurnLayers(target) > beforeTransfer)
                        MingyuanEmberBook.For(instigator)?.NotifySpread();
                    if (i < visualCount)
                    {
                        SpawnTransferTrail(map, originCell, target);
                    }
                }
            }
            finally
            {
                CombatTargetSnapshot.Return(transferTargets);
            }
        }

        internal static void SpawnBurstMote(Map map, IntVec3 cell)
        {
            ThingDef burstDef = MX_MingyuanDefOf.MX_Mingyuan_Mote_LifeBurnBurst ?? DefDatabase<ThingDef>.GetNamedSilentFail("MX_Mingyuan_Mote_LifeBurnBurst");
            if (map != null && burstDef != null && cell.IsValid)
            {
                MoteMaker.MakeStaticMote(cell.ToVector3Shifted(), map, burstDef, 1f);
            }
        }

        private void SpawnTransferTrail(Map map, IntVec3 originCell, Pawn target)
        {
            FleckDef lineDef = MX_MingyuanDefOf.MX_Mingyuan_Fleck_LifeBurnTransferLine ?? DefDatabase<FleckDef>.GetNamedSilentFail("MX_Mingyuan_Fleck_LifeBurnTransferLine");
            if (map == null || lineDef == null || target == null || !target.Spawned)
            {
                return;
            }

            FleckMaker.ConnectingLine(originCell.ToVector3Shifted(), target.DrawPos, lineDef, map, 0.10f);
        }

        private float PeriodicDamageFor(float layers)
        {
            return Mathf.Max(0f, PropsLifeBurn.baseDamage + (layers / 100f) * PropsLifeBurn.damagePer100Layers);
        }

        private static int CurrentTick => Find.TickManager?.TicksGame ?? 0;

        private int BurstRetryDelayTicks()
        {
            return Mathf.Max(1, PropsLifeBurn.burstRetryTicks) + Rand.RangeInclusive(0, Mathf.Max(0, PropsLifeBurn.burstRetryJitterTicks));
        }

        private bool CanReceiveDeathTransfer(Pawn target, int currentTick)
        {
            int cooldownTicks = Mathf.Max(0, PropsLifeBurn.deathTransferTargetCooldownTicks);
            if (target == null || cooldownTicks <= 0)
            {
                return true;
            }

            int id = target.thingIDNumber;
            return !DeathTransferLastReceivedTicks.TryGetValue(id, out int lastTick)
                   || currentTick - lastTick >= cooldownTicks;
        }

        private void MarkDeathTransferReceived(Pawn target, int currentTick)
        {
            int cooldownTicks = Mathf.Max(0, PropsLifeBurn.deathTransferTargetCooldownTicks);
            if (target == null || cooldownTicks <= 0)
            {
                return;
            }

            DeathTransferLastReceivedTicks[target.thingIDNumber] = currentTick;
            PruneDeathTransferCooldowns(currentTick, cooldownTicks);
        }

        private static void PruneDeathTransferCooldowns(int currentTick, int cooldownTicks)
        {
            if (DeathTransferLastReceivedTicks.Count <= 512)
            {
                return;
            }

            DeathTransferCooldownCleanupKeys.Clear();
            foreach (KeyValuePair<int, int> entry in DeathTransferLastReceivedTicks)
            {
                if (currentTick - entry.Value > cooldownTicks)
                {
                    DeathTransferCooldownCleanupKeys.Add(entry.Key);
                }
            }

            for (int i = 0; i < DeathTransferCooldownCleanupKeys.Count; i++)
            {
                DeathTransferLastReceivedTicks.Remove(DeathTransferCooldownCleanupKeys[i]);
            }

            DeathTransferCooldownCleanupKeys.Clear();
        }

        internal static void ClearRuntimeState()
        {
            burstBudgetTick = deathTransferBudgetTick = -1;
            burstExecutionsThisTick = deathTransfersThisTick = 0;
            DeathTransferLastReceivedTicks.Clear();
            DeathTransferCooldownCleanupKeys.Clear();
        }

        private static bool TryUseTickBudget(ref int budgetTick, ref int usedThisTick, int maxPerTick)
        {
            if (maxPerTick <= 0)
            {
                return true;
            }

            int tick = CurrentTick;
            if (budgetTick != tick)
            {
                budgetTick = tick;
                usedThisTick = 0;
            }

            if (usedThisTick >= maxPerTick)
            {
                return false;
            }

            usedThisTick++;
            return true;
        }

        private static string FormatNumber(float value)
        {
            return value >= 10f ? value.ToString("F0") : value.ToString("F1");
        }

        private static string FormatPercent(float value)
        {
            return value.ToString("F1") + "%";
        }
    }

    internal static class MingyuanLifeBurnDeathVisualUtility
    {
        private const int SolidTicks = 600;
        private const int FadeTicks = 120;
        private const int TotalTicks = SolidTicks + FadeTicks;

        public static void ReplacePersistentCorpseMark(Pawn pawn, Hediff lifeBurn)
        {
            if (pawn?.health?.hediffSet == null || lifeBurn == null)
            {
                return;
            }

            Corpse corpse = pawn.Corpse;
            if (corpse != null && corpse.Spawned && !corpse.Destroyed)
            {
                SpawnRemainingDeathMark(corpse);
            }

            if (pawn.health.hediffSet.hediffs.Contains(lifeBurn))
            {
                pawn.health.RemoveHediff(lifeBurn);
            }
        }

        public static void CleanupExistingCorpse(Corpse corpse)
        {
            Pawn pawn = corpse?.InnerPawn;
            HediffDef lifeBurnDef = MingyuanUtility.LifeBurnDef;
            if (pawn?.health?.hediffSet == null || lifeBurnDef == null)
            {
                return;
            }

            Hediff lifeBurn = pawn?.health?.hediffSet?.GetFirstHediffOfDef(lifeBurnDef);
            if (lifeBurn == null)
            {
                return;
            }

            ReplacePersistentCorpseMark(pawn, lifeBurn);
        }

        private static void SpawnRemainingDeathMark(Corpse corpse)
        {
            int ageTicks = Mathf.Max(0, corpse.Age);
            if (ageTicks >= TotalTicks)
            {
                return;
            }

            ThingDef moteDef = MX_MingyuanDefOf.MX_Mingyuan_Mote_LifeBurnDeathFade
                               ?? DefDatabase<ThingDef>.GetNamedSilentFail("MX_Mingyuan_Mote_LifeBurnDeathFade");
            if (moteDef == null || corpse.MapHeld == null)
            {
                return;
            }

            Mote mote = MoteMaker.MakeAttachedOverlay(corpse, moteDef, Vector3.zero, 1f);
            if (mote != null && ageTicks > 0)
            {
                mote.spawnTick = (Find.TickManager?.TicksGame ?? 0) - ageTicks;
            }
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.SpawnSetup))]
    internal static class Patch_Corpse_SpawnSetup_MingyuanLifeBurnCleanup
    {
        [HarmonyPostfix]
        private static void Postfix(Corpse __instance, bool respawningAfterLoad)
        {
            if (__instance == null || __instance.Destroyed)
            {
                return;
            }

            if (!respawningAfterLoad && __instance.Age <= 1)
            {
                return;
            }

            MingyuanLifeBurnDeathVisualUtility.CleanupExistingCorpse(__instance);
        }
    }

    public class HediffCompProperties_MingyuanSelfBurn : HediffCompProperties
    {
        public ThingDef gainMoteDef;
        public float gainMoteScale = 1f;
        public int gainMoteCooldownTicks = 60;
        public float effectiveBonusCap = MingyuanUtility.DefaultSelfBurnEffectiveCap;
        public float overburnThreshold = MingyuanUtility.DefaultSelfBurnEffectiveCap;
        public float overburnDamageFactor = 2f;
        public float overburnLifeBurnFactor = 2f;
        public float rangedWeaponDamagePerLayer = 0.002f;
        public float rangedWeaponDamageBonusCap = 0.6f;
        public int combatRegenIntervalTicks = 60;
        public float combatRegenLayers = 1f;
        public int nonCombatDecayIntervalTicks = 60;
        public float nonCombatDecayLayers = 1f;
        public float overburnDecayLayers = 1f;
        public ThingDef overburnMoteDef;
        public float overburnMoteScale = 1.35f;

        public HediffCompProperties_MingyuanSelfBurn()
        {
            compClass = typeof(HediffComp_MingyuanSelfBurn);
        }
    }

    public class HediffComp_MingyuanSelfBurn : HediffComp
    {
        private int ticksToDecay;
        private int nextGainMoteTick;
        private bool wasOverburning;
        private Mote overburnMote;
        private int ticksToOverburnRelease = 600;

        public HediffCompProperties_MingyuanSelfBurn PropsSelfBurn => (HediffCompProperties_MingyuanSelfBurn)props;
        internal int OverburnReleaseSeconds => Mathf.CeilToInt(ticksToOverburnRelease / 60f);

        public override string CompLabelInBracketsExtra
        {
            get
            {
                string layers = Mathf.FloorToInt(parent?.Severity ?? 0f).ToStringCached();
                return IsOverburningNow()
                    ? "MX_Mingyuan_SelfBurn_LabelExtraOverburn".Translate(layers).ToString()
                    : "MX_Mingyuan_SelfBurn_LabelExtra".Translate(layers).ToString();
            }
        }

        public override string CompTipStringExtra
        {
            get
            {
                if (MingyuanPowerBalance.Sealed) return null;
                float layers = Mathf.Max(0f, parent?.Severity ?? 0f);
                int wholeLayers = Mathf.FloorToInt(layers);
                float effectiveLayers = Pawn != null ? MingyuanUtility.GetSelfBurnEffectiveLayers(Pawn) : MingyuanUtility.QuantizeSelfBurn(layers, PropsSelfBurn.effectiveBonusCap);
                float overburnLayers = Mathf.Max(0f, layers - PropsSelfBurn.overburnThreshold);
                bool overburning = overburnLayers > 0f;
                float per100 = effectiveLayers / 100f * MingyuanUtility.SelfBurnBonusScale;
                float bonusScale = MingyuanUtility.SelfBurnBonusScale;
                float damage = effectiveLayers * bonusScale;
                float move = effectiveLayers * 0.5f * bonusScale;
                float attackSpeed = effectiveLayers * bonusScale;
                float work = effectiveLayers * bonusScale;
                float rangedWeaponDamage = Mathf.Min(
                    Mathf.Max(0f, effectiveLayers) * Mathf.Max(0f, PropsSelfBurn.rangedWeaponDamagePerLayer) * 100f,
                    Mathf.Max(0f, PropsSelfBurn.rangedWeaponDamageBonusCap) * 100f) * MingyuanUtility.SelfBurnBonusScale;
                HediffComp_MingyuanBurningBody body =
                    (Pawn?.health?.hediffSet?.GetFirstHediffOfDef(MingyuanUtility.BurningBodyDef) as HediffWithComps)
                    ?.GetComp<HediffComp_MingyuanBurningBody>();
                float meleeLifeBurn = per100 * (body?.PropsBody.meleeSelfBurnBonusPer100 ?? 10f);
                float rangedLifeBurn = per100 * (body?.PropsBody.rangedSelfBurnBonusPer100 ?? 2f);
                int ticksRemaining = Mathf.Max(0, ticksToDecay);

                StringBuilder builder = new();
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipCurrentLayers".Translate(wholeLayers.ToStringCached().Colorize(EmberText.Amber)));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipEffectiveLayers".Translate(FormatNumber(effectiveLayers), FormatNumber(PropsSelfBurn.effectiveBonusCap)));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipOverburn".Translate(FormatNumber(overburnLayers),
                    FormatNumber(PropsSelfBurn.overburnThreshold), EmberText.OverburnStatus(overburning)));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipBonuses".Translate(FormatPercent(damage), FormatPercent(rangedWeaponDamage), FormatPercent(move), FormatPercent(attackSpeed), FormatPercent(work)));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipLifeBurnBonus".Translate(FormatNumber(meleeLifeBurn), FormatNumber(rangedLifeBurn)));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipOverburnEffect".Translate(FormatPercent((PropsSelfBurn.overburnDamageFactor - 1f) * 100f), FormatPercent((PropsSelfBurn.overburnLifeBurnFactor - 1f) * 100f)));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipRelease".Translate(OverburnReleaseSeconds));
                builder.AppendLine("MX_Mingyuan_SelfBurn_TipRhythm".Translate(
                    PropsSelfBurn.combatRegenIntervalTicks.ToStringCached(),
                    FormatNumber(PropsSelfBurn.combatRegenLayers),
                    FormatNumber(PropsSelfBurn.overburnThreshold),
                    PropsSelfBurn.nonCombatDecayIntervalTicks.ToStringCached(),
                    FormatNumber(PropsSelfBurn.nonCombatDecayLayers),
                    FormatNumber(PropsSelfBurn.overburnDecayLayers),
                    ticksRemaining.ToStringCached()));
                return builder.ToString().TrimEnd((char)13, (char)10);
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksToDecay, "ticksToDecay", 0);
            Scribe_Values.Look(ref nextGainMoteTick, "nextGainMoteTick", 0);
            Scribe_Values.Look(ref wasOverburning, "wasOverburning", false);
            Scribe_Values.Look(ref ticksToOverburnRelease, "ticksToOverburnRelease", 600);
        }

        public void NotifySelfBurnStack(bool refreshDecayTimer = true, bool showMote = true)
        {
            if (refreshDecayTimer)
            {
                ticksToDecay = CurrentChangeIntervalTicks();
            }

            if (showMote)
            {
                TrySpawnGainMote();
            }

            UpdateOverburnVisuals();
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null || Pawn.Dead)
            {
                return;
            }

            if (MingyuanPowerBalance.Sealed) return;
            TickOverburnRelease();
            UpdateOverburnVisuals();
            ticksToDecay--;
            if (ticksToDecay > 0)
            {
                return;
            }

            ticksToDecay = CurrentChangeIntervalTicks();
            ApplyNaturalChange();
        }

        private void TickOverburnRelease()
        {
            MingyuanEmberBook.For(Pawn)?.ObserveOverburn(IsOverburningNow());
            if (!IsOverburningNow())
            {
                ticksToOverburnRelease = 600;
                return;
            }
            if (!Pawn.Spawned || Pawn.Map == null) return;
            if (--ticksToOverburnRelease > 0) return;
            ticksToOverburnRelease = 600;
            float excess = Mathf.Max(0f, parent.Severity - PropsSelfBurn.overburnThreshold);
            // Spend before damage callbacks, so the explosion cannot inherit the
            // outgoing Overburn bonus or be released recursively by a hit callback.
            parent.Severity = PropsSelfBurn.overburnThreshold;
            if (!Pawn.Spawned || Pawn.Dead) return;
            MingyuanSkillVfx.Play(Pawn.Map, Pawn.DrawPos, MingyuanSkillVisualKind.OverburnRelease, 5f);
            bool suppression = MingyuanUtility.SuppressOnHitLifeBurn;
            try
            {
                MingyuanUtility.SuppressOnHitLifeBurn = true;
                DamageDef damage = MingyuanEmberBook.Has(Pawn, EmberEffect.SafeOverburn)
                    ? MX_MingyuanDefOf.MX_Mingyuan_SafeOverburn : DamageDefOf.Bomb;
                GenExplosion.DoExplosion(Pawn.Position, Pawn.Map, 5f, damage, Pawn,
                    Mathf.Max(1, Mathf.RoundToInt(excess)), 0f, damageFalloff: false, ignoredThings: [Pawn]);
            }
            finally { MingyuanUtility.SuppressOnHitLifeBurn = suppression; }
        }

        private void ApplyNaturalChange()
        {
            if (parent == null || Pawn == null)
            {
                return;
            }

            if (IsOverburningNow())
            {
                return;
            }

            if (Pawn.Drafted)
            {
                parent.Severity = Mathf.Min(PropsSelfBurn.overburnThreshold, parent.Severity + Mathf.Max(0f, PropsSelfBurn.combatRegenLayers));
                return;
            }

            float minimumLayers = HasOmenFloor(Pawn) ? 1f : 0f;
            parent.Severity = Mathf.Max(minimumLayers, parent.Severity - Mathf.Max(0f, PropsSelfBurn.nonCombatDecayLayers));
            if (parent.Severity <= 0f && !MingyuanUtility.IsMingyuan(Pawn))
            {
                Pawn.health.RemoveHediff(parent);
            }
        }

        internal static bool HasOmenFloor(Pawn pawn) =>
            MingyuanUtility.IsMingyuan(pawn)
            && Current.Game?.GetComponent<GameComponent_MingyuanWhiteFlameQuest>()?.IsOmenFor(pawn) == true;

        private int CurrentChangeIntervalTicks()
        {
            if (IsOverburningNow())
            {
                return Mathf.Max(1, PropsSelfBurn.nonCombatDecayIntervalTicks);
            }

            return Mathf.Max(1, Pawn?.Drafted == true ? PropsSelfBurn.combatRegenIntervalTicks : PropsSelfBurn.nonCombatDecayIntervalTicks);
        }

        private bool IsOverburningNow()
        {
            return MingyuanUtility.IsOverburning(Pawn);
        }

        private void UpdateOverburnVisuals()
        {
            bool overburning = IsOverburningNow();
            if (overburning && !wasOverburning)
            {
                TrySpawnGainMote(PropsSelfBurn.overburnMoteDef ?? PropsSelfBurn.gainMoteDef, PropsSelfBurn.overburnMoteScale);
            }

            wasOverburning = overburning;
            if (overburning)
            {
                MaintainOverburnMote();
            }
        }

        private void MaintainOverburnMote()
        {
            if (Pawn == null || !Pawn.Spawned || Pawn.MapHeld == null)
            {
                return;
            }

            ThingDef moteDef = PropsSelfBurn.overburnMoteDef ?? PropsSelfBurn.gainMoteDef ?? MX_MingyuanDefOf.MX_Mingyuan_Mote_SelfBurnOverburn ?? MX_MingyuanDefOf.MX_Mingyuan_Mote_SelfBurnGain;
            if (moteDef == null)
            {
                return;
            }

            if (overburnMote == null || overburnMote.Destroyed)
            {
                overburnMote = MoteMaker.MakeAttachedOverlay(Pawn, moteDef, Vector3.zero, Mathf.Max(0.1f, PropsSelfBurn.overburnMoteScale));
            }

            overburnMote?.Maintain();
        }

        private void TrySpawnGainMote()
        {
            TrySpawnGainMote(PropsSelfBurn.gainMoteDef ?? MX_MingyuanDefOf.MX_Mingyuan_Mote_SelfBurnGain, PropsSelfBurn.gainMoteScale);
        }

        private void TrySpawnGainMote(ThingDef moteDef, float scale)
        {
            if (Pawn == null || !Pawn.Spawned || Pawn.MapHeld == null)
            {
                return;
            }

            int tick = Find.TickManager.TicksGame;
            if (tick < nextGainMoteTick)
            {
                return;
            }

            if (MingyuanUtility.TryMakeAttachedMote(Pawn, moteDef, scale))
            {
                nextGainMoteTick = tick + Mathf.Max(1, PropsSelfBurn.gainMoteCooldownTicks);
            }
        }

        private static string FormatNumber(float value)
        {
            return value >= 10f ? value.ToString("F0") : value.ToString("F1");
        }

        private static string FormatPercent(float value)
        {
            return value.ToString("F1") + "%";
        }
    }

    public class HediffCompProperties_MingyuanBurningBody : HediffCompProperties
    {
        public int restoreIntervalTicks = 3600;
        public float restoreHealAmount = 15f;
        public int invulnerableTicks = 12;
        public float reflectLifeBurnLayers = 20f;
        public float selfBurnOnHit = 5f;
        public float meleeLifeBurnLayers = 10f;
        public float rangedLifeBurnLayers = 2f;
        public float meleeSelfBurnBonusPer100 = 10f;
        public float rangedSelfBurnBonusPer100 = 2f;

        public HediffCompProperties_MingyuanBurningBody()
        {
            compClass = typeof(HediffComp_MingyuanBurningBody);
        }
    }

    public class HediffComp_MingyuanBurningBody : HediffComp
    {
        private int invulnerableUntilTick;
        private int ticksToRestore;
        private bool absorptionChecked;

        public HediffCompProperties_MingyuanBurningBody PropsBody => (HediffCompProperties_MingyuanBurningBody)props;

        public bool Invulnerable => !MingyuanPowerBalance.Sealed && Find.TickManager != null && Find.TickManager.TicksGame < invulnerableUntilTick;

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref invulnerableUntilTick, "invulnerableUntilTick", 0);
            Scribe_Values.Look(ref ticksToRestore, "ticksToRestore", 0);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null || Pawn.Dead)
            {
                return;
            }

            if (MingyuanPowerBalance.Sealed) return;
            if (!absorptionChecked && Pawn.abilities != null && MX_MingyuanDefOf.MX_Mingyuan_Absorb != null)
            {
                if (Pawn.abilities.GetAbility(MX_MingyuanDefOf.MX_Mingyuan_Absorb) == null)
                    Pawn.abilities.GainAbility(MX_MingyuanDefOf.MX_Mingyuan_Absorb);
                absorptionChecked = true;
            }
            if ((Pawn.Drafted || HediffComp_MingyuanSelfBurn.HasOmenFloor(Pawn))
                && !MingyuanUtility.HasHediff(Pawn, MingyuanUtility.SelfBurnDef))
            {
                MingyuanUtility.EnsureSelfBurnTracker(Pawn);
            }

            ticksToRestore--;
            if (ticksToRestore > 0)
            {
                return;
            }

            ticksToRestore = Mathf.Max(1, PropsBody.restoreIntervalTicks);
            CharacterPowerProfile.HealOrdinaryInjuries(Pawn, PropsBody.restoreHealAmount);
        }

        public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);
            if (MingyuanPowerBalance.Sealed) return;
            if (Pawn == null || Pawn.Dead || totalDamageDealt <= 0f)
            {
                return;
            }

            invulnerableUntilTick = Find.TickManager.TicksGame + Mathf.Max(1, PropsBody.invulnerableTicks);
            MingyuanUtility.AddSelfBurn(Pawn, PropsBody.selfBurnOnHit);

            Pawn attacker = dinfo.Instigator as Pawn;
            if (attacker != null && attacker != Pawn && attacker.HostileTo(Pawn) && !attacker.Dead)
            {
                MingyuanEmberBook.For(Pawn)?.NotifyCombat();
                float reflected = Mathf.Max(1f, dinfo.Amount);
                MingyuanUtility.ApplyTrueDamage(attacker, dinfo.Def ?? DamageDefOf.Burn, reflected, Pawn);
                MingyuanUtility.AddLifeBurn(attacker, Pawn, PropsBody.reflectLifeBurnLayers);
            }
        }
    }

    public class HediffCompProperties_MingyuanProtectiveFlameShield : HediffCompProperties
    {
        public float maxEnergy = 100f;
        public int repairIntervalTicks = 120;
        public float heatRefillEnergy = 1f;
        public int heatRefillCooldownTicks = 150;
        public float explosionRefillEnergy = 3f;
        public int explosionRefillCooldownTicks = 600;
        public int selfBurnRefillIntervalTicks = 300;
        public int selfBurnRefillCooldownTicks = 600;
        public float selfBurnPerEnergy = 3f;
        public float selfBurnRefillMaxFractionOfCap = 0.3f;
        public int overburnDrainIntervalTicks = 300;
        public float overburnDrainEnergy = 1f;
        public ThingDef shieldSelfBurnMoteDef;
        public float shieldSelfBurnMoteScale = 1f;
        public int shieldSelfBurnMoteCooldownTicks = 60;

        public HediffCompProperties_MingyuanProtectiveFlameShield()
        {
            compClass = typeof(HediffComp_MingyuanProtectiveFlameShield);
        }
    }

    public class HediffComp_MingyuanProtectiveFlameShield : HediffComp
    {
        private float energy = -1f;
        private int nextShieldSelfBurnMoteTick;
        private int ticksToRepair;
        private int ticksToSelfBurnRefill;
        private int ticksToOverburnDrain;
        private int selfBurnRefillCooldownTicksLeft;
        private int nextHeatRefillTick;
        private int nextExplosionRefillTick;

        public HediffCompProperties_MingyuanProtectiveFlameShield PropsShield => (HediffCompProperties_MingyuanProtectiveFlameShield)props;

        private float feedbackHealing;
        private bool afterglowSpent, afterglowActiveThisCombat;
        private int undraftedSince = -1;
        internal float AfterglowBonus
        {
            get
            {
                if (!Pawn.Drafted || (afterglowSpent && !afterglowActiveThisCombat)) return 0f;
                var node = MingyuanEmberBook.Config.Node(EmberEffect.ShieldCapacity);
                float layers = MingyuanUtility.GetSelfBurnLayers(Pawn);
                return layers >= node.threshold && layers <= node.upperThreshold
                    ? PropsShield.maxEnergy * MingyuanEmberBook.Value(Pawn, node.effect) : 0f;
            }
        }

        private float MaxEnergy => PropsShield.maxEnergy + AfterglowBonus;

        private void UpdateAfterglow()
        {
            int now = Find.TickManager.TicksGame;
            if (afterglowSpent && undraftedSince >= 0
                && now - undraftedSince >= MingyuanEmberBook.Config.Node(EmberEffect.ShieldCapacity).cooldownTicks)
                afterglowSpent = false;
            if (!Pawn.Drafted)
            {
                afterglowActiveThisCombat = false;
                if (afterglowSpent && undraftedSince < 0) undraftedSince = now;
            }
            else
            {
                undraftedSince = -1;
            }

            float bonus = AfterglowBonus;
            if (bonus > 0f && !afterglowSpent)
            {
                afterglowSpent = true;
                afterglowActiveThisCombat = true;
                energy += bonus;
            }
            energy = Mathf.Clamp(energy, 0f, PropsShield.maxEnergy + bonus);
        }

        public float Energy => GetEnergy(out _);

        internal float GetEnergy(out float capacity)
        {
            capacity = MaxEnergy;
            return Mathf.Clamp(energy < 0f ? capacity : energy, 0f, capacity);
        }

        internal void RestoreEnergy(float amount)
        {
            if (MingyuanPowerBalance.Sealed || Pawn == null || Pawn.Dead || amount <= 0f) return;
            energy = Mathf.Min(MaxEnergy, Energy + amount);
        }

        public override string CompLabelInBracketsExtra => Mathf.RoundToInt(Energy) + "/" + Mathf.RoundToInt(MaxEnergy);

        public override string CompTipStringExtra
        {
            get
            {
                if (Pawn == null)
                {
                    return null;
                }

                if (MingyuanPowerBalance.Sealed) return null;
                bool overburning = MingyuanUtility.IsOverburning(Pawn);
                bool canRefill = !overburning && MingyuanUtility.GetSelfBurnLayers(Pawn) >= PropsShield.selfBurnPerEnergy && Energy < MaxEnergy;

                StringBuilder builder = new();
                builder.AppendLine("MX_Mingyuan_Shield_TipStatus".Translate(FormatNumber(Energy).Colorize(EmberText.Ivory), FormatNumber(MaxEnergy)));
                builder.AppendLine("MX_Mingyuan_Shield_TipRepair".Translate(
                    (Mathf.Max(0, ticksToRepair) / 60f).ToString("0.##"),
                    (RepairIntervalTicks / 60f).ToString("0.##")));
                builder.AppendLine("MX_Mingyuan_Shield_TipRefill".Translate(
                    TicksToSeconds(ticksToSelfBurnRefill).ToString(),
                    FormatNumber(PropsShield.selfBurnPerEnergy),
                    FormatNumber(MaxSelfBurnToSpend()),
                    TicksToSeconds(selfBurnRefillCooldownTicksLeft).ToString(),
                    canRefill ? "MX_Mingyuan_Enabled".Translate() : "MX_Mingyuan_Disabled".Translate()));
                builder.AppendLine("MX_Mingyuan_Shield_TipOverburnDrain".Translate(
                    EmberText.OverburnStatus(overburning),
                    FormatNumber(PropsShield.overburnDrainEnergy),
                    TicksToSeconds(ticksToOverburnDrain).ToString()));
                return builder.ToString().TrimEnd((char)13, (char)10);
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref energy, "energy", -1f);
            Scribe_Values.Look(ref feedbackHealing, "emberFeedbackHealing");
            Scribe_Values.Look(ref afterglowSpent, "afterglowSpent");
            Scribe_Values.Look(ref afterglowActiveThisCombat, "afterglowActiveThisCombat");
            Scribe_Values.Look(ref undraftedSince, "afterglowUndraftedSince", -1);
            Scribe_Values.Look(ref nextShieldSelfBurnMoteTick, "nextShieldSelfBurnMoteTick", 0);
            Scribe_Values.Look(ref ticksToRepair, "ticksToRepair", 0);
            Scribe_Values.Look(ref ticksToSelfBurnRefill, "ticksToSelfBurnRefill", 0);
            Scribe_Values.Look(ref ticksToOverburnDrain, "ticksToOverburnDrain", 0);
            Scribe_Values.Look(ref selfBurnRefillCooldownTicksLeft, "selfBurnRefillCooldownTicksLeft", 0);
            Scribe_Values.Look(ref nextHeatRefillTick, "nextHeatRefillTick", 0);
            Scribe_Values.Look(ref nextExplosionRefillTick, "nextExplosionRefillTick", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ticksToRepair = Mathf.Min(ticksToRepair, RepairIntervalTicks);
                selfBurnRefillCooldownTicksLeft = Mathf.Min(selfBurnRefillCooldownTicksLeft, PropsShield.selfBurnRefillCooldownTicks);
            }
        }

        public void RefillFromAttack(bool explosion)
        {
            if (MingyuanPowerBalance.Sealed || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            ref int nextTick = ref (explosion ? ref nextExplosionRefillTick : ref nextHeatRefillTick);
            if (now < nextTick || Energy >= MaxEnergy) return;
            float refill = explosion ? PropsShield.explosionRefillEnergy : PropsShield.heatRefillEnergy;
            int cooldown = explosion ? PropsShield.explosionRefillCooldownTicks : PropsShield.heatRefillCooldownTicks;
            RestoreEnergy(Mathf.Max(0f, refill));
            nextTick = now + Mathf.Max(1, cooldown);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            if (Pawn == null || Pawn.Dead)
            {
                return;
            }

            if (MingyuanPowerBalance.Sealed) return;
            if (energy < 0f) energy = PropsShield.maxEnergy;
            UpdateAfterglow();

            TickRepairReserve();
            TickSelfBurnRefillOrOverburnDrain();
        }

        private void TickRepairReserve()
        {
            if (ticksToRepair <= 0)
            {
                ticksToRepair = RepairIntervalTicks;
            }

            ticksToRepair--;
            if (ticksToRepair > 0 || Energy < 1f)
            {
                return;
            }

            List<BodyPartRecord> repaired = CombatTargetSnapshot.Rent(System.Array.Empty<BodyPartRecord>());
            try
            {
                while (!Pawn.Dead && repaired.Count < 3 && Energy >= 1f
                       && TryRepairOneBodyPart(repaired, out float actualHealed) is { } part)
                {
                    repaired.Add(part);
                    energy -= 1f;
                    if (MingyuanEmberBook.For(Pawn) is { } book)
                    {
                        book.NotifyShieldRepair(actualHealed);
                        ApplyHealingFeedback(book, actualHealed);
                    }
                }
                if (repaired.Count > 0) TrySpawnShieldSelfBurnMote();
            }
            finally
            {
                CombatTargetSnapshot.Return(repaired);
            }
        }

        private void ApplyHealingFeedback(MingyuanEmberBook book, float healed)
        {
            float layers = book.Value(EmberEffect.ShieldFeedback);
            if (layers <= 0f || healed <= 0f) return;
            float threshold = MingyuanEmberBook.Config.Node(EmberEffect.ShieldFeedback).threshold;
            feedbackHealing += healed;
            int grants = Mathf.FloorToInt(feedbackHealing / threshold);
            if (grants == 0) return;
            feedbackHealing %= threshold;
            MingyuanUtility.AddSelfBurn(Pawn, grants * layers);
        }

        private void TickSelfBurnRefillOrOverburnDrain()
        {
            if (selfBurnRefillCooldownTicksLeft > 0)
            {
                selfBurnRefillCooldownTicksLeft--;
            }

            if (MingyuanUtility.IsOverburning(Pawn))
            {
                ticksToSelfBurnRefill = SelfBurnRefillIntervalTicks;
                TickOverburnDrain();
                return;
            }

            ticksToOverburnDrain = OverburnDrainIntervalTicks;
            if (ticksToSelfBurnRefill <= 0)
            {
                ticksToSelfBurnRefill = SelfBurnRefillIntervalTicks;
            }

            ticksToSelfBurnRefill--;
            if (ticksToSelfBurnRefill > 0)
            {
                return;
            }

            ticksToSelfBurnRefill = SelfBurnRefillIntervalTicks;
            if (selfBurnRefillCooldownTicksLeft <= 0 && TryConvertSelfBurnToShield())
            {
                selfBurnRefillCooldownTicksLeft = Mathf.Max(1, PropsShield.selfBurnRefillCooldownTicks);
                TrySpawnShieldSelfBurnMote();
            }
        }

        private void TickOverburnDrain()
        {
            if (ticksToOverburnDrain <= 0)
            {
                ticksToOverburnDrain = OverburnDrainIntervalTicks;
            }

            ticksToOverburnDrain--;
            if (ticksToOverburnDrain <= 0 && energy > 0f)
            {
                energy = Mathf.Max(0f, energy - Mathf.Max(0f, PropsShield.overburnDrainEnergy));
                ticksToOverburnDrain = OverburnDrainIntervalTicks;
            }
        }

        private int RepairIntervalTicks => Mathf.Max(1, PropsShield.repairIntervalTicks);

        private int SelfBurnRefillIntervalTicks => Mathf.Max(1, PropsShield.selfBurnRefillIntervalTicks);

        private int OverburnDrainIntervalTicks => Mathf.Max(1, PropsShield.overburnDrainIntervalTicks);

        private bool TryConvertSelfBurnToShield()
        {
            float missingEnergy = MaxEnergy - Energy;
            if (missingEnergy <= 0f)
            {
                return false;
            }

            float maxSpend = MaxSelfBurnToSpend();
            float available = Mathf.Min(MingyuanUtility.GetSelfBurnLayers(Pawn), maxSpend);
            float restore = Mathf.Floor(Mathf.Min(missingEnergy, available / Mathf.Max(0.001f, PropsShield.selfBurnPerEnergy)));
            if (restore <= 0f)
            {
                return false;
            }

            float spent = MingyuanUtility.ReduceSelfBurn(Pawn, restore * PropsShield.selfBurnPerEnergy);
            if (spent <= 0f)
            {
                return false;
            }

            RestoreEnergy(spent / Mathf.Max(0.001f, PropsShield.selfBurnPerEnergy)
                + MingyuanEmberBook.Value(Pawn, EmberEffect.ShieldRecovery));
            return true;
        }

        private float MaxSelfBurnToSpend()
        {
            return Mathf.Max(0f, MingyuanUtility.DefaultSelfBurnEffectiveCap * Mathf.Clamp01(PropsShield.selfBurnRefillMaxFractionOfCap));
        }

        private BodyPartRecord TryRepairOneBodyPart(List<BodyPartRecord> repaired, out float actualHealed)
        {
            actualHealed = 0f;
            HediffSet set = Pawn.health.hediffSet;
            List<Hediff_MissingPart> missing = set.GetMissingPartsCommonAncestors();
            for (int i = 0; i < missing.Count; i++)
            {
                BodyPartRecord part = missing[i].Part;
                if (part == null || repaired.Contains(part)) continue;
                Pawn.health.RestorePart(part);
                if (!set.PartIsMissing(part)) { actualHealed = part.def.GetMaxHealth(Pawn); return part; }
            }

            BodyPartRecord bestPart = null;
            float bestSeverity = 0f;
            List<Hediff> hediffs = set.hediffs;
            foreach (Hediff hediff in hediffs)
            {
                if (hediff is not Hediff_Injury { Part: { } part, Severity: > 0f }
                    || repaired.Contains(part) || set.PartIsMissing(part)) continue;
                float total = TotalInjurySeverityOnPart(part);
                if (total <= bestSeverity) continue;
                bestSeverity = total;
                bestPart = part;
            }
            if (bestPart == null) return null;

            bool healed = false;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                if (hediffs[i] is not Hediff_Injury { Severity: > 0f } injury || injury.Part != bestPart) continue;
                float before = injury.Severity;
                injury.Heal(before);
                actualHealed += Mathf.Max(0f, before - injury.Severity);
                healed |= injury.Severity < before;
            }
            return healed ? bestPart : null;
        }

        private float TotalInjurySeverityOnPart(BodyPartRecord part)
        {
            float total = 0f;
            List<Hediff> hediffs = Pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff_Injury injury = hediffs[i] as Hediff_Injury;
                if (injury != null && injury.Severity > 0f && injury.Part == part)
                {
                    total += injury.Severity;
                }
            }

            return total;
        }

        private void TrySpawnShieldSelfBurnMote()
        {
            if (Pawn == null || !Pawn.Spawned || Pawn.MapHeld == null)
            {
                return;
            }

            int tick = Find.TickManager.TicksGame;
            if (tick < nextShieldSelfBurnMoteTick)
            {
                return;
            }

            ThingDef moteDef = PropsShield.shieldSelfBurnMoteDef ?? MX_MingyuanDefOf.MX_Mingyuan_Mote_ShieldSelfBurnLink;
            if (MingyuanUtility.TryMakeAttachedMote(Pawn, moteDef, PropsShield.shieldSelfBurnMoteScale))
            {
                nextShieldSelfBurnMoteTick = tick + Mathf.Max(1, PropsShield.shieldSelfBurnMoteCooldownTicks);
            }
        }

        private static int TicksToSeconds(int ticks)
        {
            return Mathf.CeilToInt(Mathf.Max(0, ticks) / 60f);
        }

        private static string FormatNumber(float value)
        {
            return value >= 10f ? value.ToString("F0") : value.ToString("F1");
        }
    }

    public class HediffCompProperties_MingyuanRebirthFlame : HediffCompProperties
    {
        public HediffCompProperties_MingyuanRebirthFlame()
        {
            compClass = typeof(HediffComp_MingyuanRebirthFlame);
        }
    }

    public class HediffComp_MingyuanRebirthFlame : HediffComp
    {
        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            MingyuanRebirthUtility.TryScheduleRebirth(Pawn);
        }
    }
}
