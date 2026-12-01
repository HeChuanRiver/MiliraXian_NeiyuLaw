using System;
using System.Collections.Generic;
using System.Linq;
using MiliraXian.Characters.Common.PerkSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

public sealed class HediffCompProperties_MingyuanEmberBook : HediffCompProperties
{
    public HediffCompProperties_MingyuanEmberBook() => compClass = typeof(MingyuanEmberBook);
}

/// <summary>Personal wallet, paid-cost receipts and combat history. Node levels belong only to the shared tree.</summary>
public sealed partial class MingyuanEmberBook : HediffComp, IPerkEventListener
{
    private bool initialized;
    private int insight, ash, experience, rewardedCasts;
    private float burnDamage, repairedDamage;
    private Dictionary<string, int> paidInsight = new(), paidAsh = new();
    private Dictionary<AbilityDef, int> comboCasts = new();
    private int lastCombatTick = -99999, nextCastRewardTick, nextComboShieldTick;
    private MingyuanEmberCombat combat;
    internal MingyuanEmberCombat Combat => combat ??= parent.TryGetComp<MingyuanEmberCombat>();
    private readonly (int Level, EmberRank Rank)[] learned = new (int, EmberRank)[Enum.GetValues<EmberEffect>().Length];
    private HediffComp_CharacterPerkTree tree;
    private int cachedRevision = -1, cachedSealRevision = -1;
    public static MingyuanEmberBookDef Config => MingyuanEmberDefOf.MX_Mingyuan_EmberBook;
    public HediffComp_CharacterPerkTree Tree => tree ??= parent.TryGetComp<HediffComp_CharacterPerkTree>();
    public HediffComp_PerkEventHandler Handler => parent.TryGetComp<HediffComp_PerkEventHandler>();
    public int Insight => insight;
    public int Ash => ash;
    public int Experience => experience;
    private int Now => Find.TickManager?.TicksGame ?? 0;
    internal bool InCombat => Now - lastCombatTick <= Config.combatMemoryTicks;
    public static MingyuanEmberBook For(Pawn pawn) =>
        pawn?.health?.hediffSet?.GetFirstHediffOfDef(MingyuanUtility.BurningBodyDef)?.TryGetComp<MingyuanEmberBook>();

    private void Initialize()
    {
        if (Tree == null || Handler == null || !MingyuanUtility.IsMingyuan(Pawn)) return;
        // These seven abilities were explicitly withdrawn, not temporarily sealed.
        // Keep their Def aliases readable, then remove only their instances from old saves.
        if (Pawn.abilities != null)
            foreach (var ability in Config.retiredAbilities)
                if (ability != null)
                {
                    comboCasts.Remove(ability);
                    if (Pawn.abilities.GetAbility(ability) != null) Pawn.abilities.RemoveAbility(ability);
                }
        if (!initialized)
        {
            insight = Config.startingInsight;
            ash = Config.startingAsh;
            initialized = true;
        }
        Handler.TryGrant(Config.Node(EmberEffect.Origin), broadcast: false);
        if (!Pawn.health.hediffSet.HasHediff(MingyuanEmberDefOf.MX_Mingyuan_EmberBoons))
            Pawn.health.AddHediff(MingyuanEmberDefOf.MX_Mingyuan_EmberBoons);
        // Receipts use stable names so a removed Def can still return the exact paid resources.
        var known = new HashSet<string>(Config.Nodes.Select(n => n.defName));
        foreach (string key in paidInsight.Keys.Where(k => !known.Contains(k)).ToArray())
        { insight += paidInsight[key]; paidInsight.Remove(key); }
        foreach (string key in paidAsh.Keys.Where(k => !known.Contains(k)).ToArray())
        { ash += paidAsh[key]; paidAsh.Remove(key); }
        cachedRevision = -1;
        Handler.RestoreGrantedContent();
    }

    public override void CompPostPostAdd(DamageInfo? dinfo) { base.CompPostPostAdd(dinfo); Initialize(); }
    public override void CompExposeData()
    {
        Scribe_Values.Look(ref initialized, "emberInitialized");
        Scribe_Values.Look(ref insight, "emberInsight"); Scribe_Values.Look(ref ash, "emberAsh");
        Scribe_Values.Look(ref experience, "emberExperience");
        Scribe_Values.Look(ref rewardedCasts, "emberRewardedCasts");
        Scribe_Values.Look(ref burnDamage, "emberBurnDamage");
        Scribe_Values.Look(ref repairedDamage, "emberRepairedDamage");
        ExposeTrials();
        Scribe_Collections.Look(ref paidInsight, "emberPaidInsight", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref paidAsh, "emberPaidAsh", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref comboCasts, "emberComboCasts", LookMode.Def, LookMode.Value);
        Scribe_Values.Look(ref lastCombatTick, "emberLastCombatTick", -99999);
        Scribe_Values.Look(ref nextCastRewardTick, "emberNextCastRewardTick");
        Scribe_Values.Look(ref nextComboShieldTick, "emberNextComboShieldTick");
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            paidInsight ??= new();
            paidAsh ??= new();
            comboCasts ??= new();
        }
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            insight = Math.Max(0, insight); ash = Math.Max(0, ash);
            Initialize();
        }
    }

    private (int Level, EmberRank Rank) Learned(EmberEffect effect)
    {
        if (cachedRevision != Tree.Revision || cachedSealRevision != MingyuanPowerBalance.Profile.Revision)
        {
            foreach (var node in Config.Nodes)
            {
                int level = Tree.EffectiveNodeLevel(node);
                learned[(int)node.effect] = (level, node.Rank(level));
            }
            cachedRevision = Tree.Revision;
            cachedSealRevision = MingyuanPowerBalance.Profile.Revision;
        }
        return learned[(int)effect];
    }

    public int Level(EmberEffect effect) => Learned(effect).Level;
    internal EmberRank Rank(EmberEffect effect) => Learned(effect).Rank;
    internal float Value(EmberEffect effect) => Rank(effect).amount;
    internal static float Value(Pawn pawn, EmberEffect effect) => For(pawn)?.Value(effect) ?? 0f;
    internal static bool Has(Pawn pawn, EmberEffect effect) => For(pawn)?.Level(effect) > 0;
    public void Notify_PerkTreeChanged(Pawn pawn, HediffComp_CharacterPerkTree state)
    {
        if (state != Tree) return;
        cachedRevision = -1;
        RefreshTrialListeners();
    }
    public int Spent(CharacterPerkCategoryDef category, Func<CharacterPerkNodeDef, int> level = null)
    {
        int total = 0;
        foreach (var node in Config.Nodes)
            if (node.category == category && (level?.Invoke(node) ?? Tree.GetNodeLevel(node)) > 0)
                total += paidInsight.GetValueOrDefault(node.defName);
        return total;
    }
    internal IPerkCostTransaction StagePayment(MingyuanEmberNodeDef node, int level) => new Payment(this, node, level);
    private sealed class Payment(MingyuanEmberBook owner, MingyuanEmberNodeDef node, int level) : IPerkCostTransaction
    {
        private bool complete;
        public void Commit()
        {
            if (complete) return;
            complete = true;
            int i = node.InsightCost(level), a = node.AshCost(level);
            owner.insight -= i; owner.ash -= a;
            owner.paidInsight[node.defName] = owner.paidInsight.GetValueOrDefault(node.defName) + i;
            owner.paidAsh[node.defName] = owner.paidAsh.GetValueOrDefault(node.defName) + a;
        }
        public void Dispose() { complete = true; }
    }
    internal void Refund(MingyuanEmberNodeDef node)
    {
        if (paidInsight.Remove(node.defName, out int i)) insight += i;
        if (paidAsh.Remove(node.defName, out int a)) ash += a;
    }
    public (int insight, int ash) RefundAmount(IEnumerable<CharacterPerkNodeDef> nodes)
    {
        int i = 0, a = 0;
        foreach (var node in nodes) { i += paidInsight.GetValueOrDefault(node.defName); a += paidAsh.GetValueOrDefault(node.defName); }
        return (i, a);
    }

    private bool CanEarn => !MingyuanPowerBalance.Sealed && Pawn is { Dead: false } && Pawn.IsColonistPlayerControlled;
    private void EarnExperience(int amount)
    {
        int before = experience / Math.Max(1, Config.experiencePerInsight);
        experience = Math.Min(100000000, experience + amount);
        insight += experience / Math.Max(1, Config.experiencePerInsight) - before;
    }
    internal void NotifyCombat()
    {
        lastCombatTick = Now;
    }
    internal void NotifyCast(Ability ability, LocalTargetInfo? target)
    {
        if (MingyuanPowerBalance.Sealed || Pawn.Dead) return;
        Combat.OnCast();
        if (!CanEarn) return;
        if (target?.Pawn is { } victim && victim.HostileTo(Pawn)) NotifyCombat();
        if (!InCombat && !Pawn.Drafted) return;
        AdvanceTrials(EmberTrial.Cast);
        AdvanceTrials(EmberTrial.Combo, ability: ability.def);
        if (Config.mainSkills.Contains(ability.def) && Now >= nextCastRewardTick)
        {
            int before = rewardedCasts / Math.Max(1, Config.castsPerAsh);
            rewardedCasts++;
            ash += rewardedCasts / Math.Max(1, Config.castsPerAsh) - before;
            EarnExperience(1);
            nextCastRewardTick = Now + Config.resourceEventCooldownTicks;
        }
        if (Level(EmberEffect.ComboShield) > 0 && CompletedCombo(comboCasts, ability.def) && Now >= nextComboShieldTick)
        {
            nextComboShieldTick = Now + Config.Node(EmberEffect.ComboShield).cooldownTicks;
            Pawn.health.hediffSet.GetFirstHediffOfDef(MingyuanUtility.ShieldDef)
                ?.TryGetComp<HediffComp_MingyuanProtectiveFlameShield>()?.RestoreEnergy(Value(EmberEffect.ComboShield));
        }
    }

    private bool CompletedCombo(Dictionary<AbilityDef, int> history, AbilityDef cast)
    {
        history[cast] = Now;
        int earliest = Now - Config.Node(EmberEffect.ComboShield).durationTicks;
        int distinct = 0;
        foreach (int tick in history.Values)
            if (tick >= earliest) distinct++;
        if (distinct < 3) return false;
        history.Clear();
        return true;
    }
    internal void NotifyBurnDamage(float actual)
    {
        if (!CanEarn || actual <= 0f) return;
        NotifyCombat();
        int before = Mathf.FloorToInt(burnDamage / Math.Max(1f, Config.burnDamagePerAsh));
        burnDamage += actual;
        int gained = Mathf.FloorToInt(burnDamage / Math.Max(1f, Config.burnDamagePerAsh)) - before;
        ash += gained; EarnExperience(gained);
    }
    internal void NotifyBurnDeath()
    {
        if (!CanEarn) return;
        NotifyCombat();
        EarnExperience(1);
        AdvanceTrials(EmberTrial.Burn);
    }

    internal void NotifySpread()
    {
        if (CanEarn) AdvanceTrials(EmberTrial.Spread);
    }

    internal void NotifyShieldRepair(float actualHealed)
    {
        if (!CanEarn || actualHealed <= 0f || !(InCombat || Pawn.Drafted)) return;
        int before = Mathf.FloorToInt(repairedDamage / Math.Max(1f, Config.shieldRepairPerAsh));
        repairedDamage += actualHealed;
        int gained = Mathf.FloorToInt(repairedDamage / Math.Max(1f, Config.shieldRepairPerAsh)) - before;
        ash += gained; EarnExperience(gained);
        AdvanceTrials(EmberTrial.Shield, actualHealed);
    }

    public float TrialTarget(EmberTrial trial) => trial switch
    {
        EmberTrial.Cast => Config.castTrialCount, EmberTrial.Burn => Config.killTrialCount,
        EmberTrial.Shield => Config.shieldTrialAmount, EmberTrial.Spread => Config.spreadTrialCount,
        EmberTrial.Overburn => Config.overburnTrialTicks, EmberTrial.Combo => Config.comboTrialCount, _ => 1f
    };
    public string TrialDescription(EmberTrial trial) => trial switch
    {
        EmberTrial.Cast => EmberText.Get("TrialCast", "在战斗中施放主动技能"),
        EmberTrial.Burn => EmberText.Get("TrialBurn", "带有生命燃烧的敌人死亡"),
        EmberTrial.Shield => EmberText.Get("TrialShield", "战斗中用护焰治疗伤势（治疗量）"),
        EmberTrial.Spread => EmberText.Get("TrialSpread", "将生命燃烧传给其他敌人"),
        EmberTrial.Overburn => EmberText.Get("TrialOverburn", "在战斗中持续过燃并存活（秒）"),
        EmberTrial.Combo => EmberText.Get("TrialCombo", "在战斗中20秒内施放三种不同的主动技能"),
        _ => EmberText.Get("NoTrial", "无需试炼")
    };
    public override IEnumerable<Gizmo> CompGetGizmos()
    {
        if (!MingyuanUtility.IsMingyuan(Pawn) || !Pawn.IsColonistPlayerControlled || Pawn.Dead) yield break;
        yield return new Command_Action
        {
            defaultLabel = Config.LabelCap, defaultDesc = Config.description,
            icon = ContentFinder<Texture2D>.Get(Config.iconPath),
            action = () => Find.WindowStack.Add(new Dialog_MingyuanEmberBook(this))
        };
    }
}
