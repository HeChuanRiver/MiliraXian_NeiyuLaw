using System.Collections.Generic;
using HarmonyLib;
using MiliraXian.Characters.Common;
using RimWorld;
using RimWorld.QuestGen;
using RimWorld.Planet;
using Verse;

namespace MiliraXian.Characters.Neiyu
{
    public class QuestNode_Root_NeiyuProjectionRecruit : QuestNode_Root_WandererJoin
    {
        private const int TimeoutTicks = 60000;

        private string signalAccept;
        private string signalReject;

        protected override bool TestRunInt(Slate slate)
        {
            return NeiyuRecruitUtility.CanOfferRecruitment() && base.TestRunInt(slate);
        }

        public override Pawn GeneratePawn()
        {
            Pawn pawn = NeiyuRecruitUtility.GenerateRecruitPawn();
            if (pawn != null && !pawn.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(pawn);
            }

            return pawn;
        }

        protected override void RunInt()
        {
            base.RunInt();
            Quest quest = QuestGen.quest;
            quest.Delay(TimeoutTicks, delegate
            {
                QuestGen_End.End(quest, QuestEndOutcome.Fail);
            });
        }

        protected override void AddSpawnPawnQuestParts(Quest quest, Map map, Pawn pawn)
        {
            signalAccept = QuestGenUtility.HardcodedSignalWithQuestID("Accept");
            signalReject = QuestGenUtility.HardcodedSignalWithQuestID("Reject");
            quest.Signal(signalAccept, delegate
            {
                quest.SetFaction(Gen.YieldSingle(pawn), Faction.OfPlayer);
                quest.PawnsArrive(Gen.YieldSingle(pawn), null, map.Parent);
                QuestGen_End.End(quest, QuestEndOutcome.Success);
            });
            quest.Signal(signalReject, delegate
            {
                quest.GiveDiedOrDownedThoughts(pawn, PawnDiedOrDownedThoughtsKind.DeniedJoining);
                QuestGen_End.End(quest, QuestEndOutcome.Fail);
            });
        }

        [System.Obsolete]
        public override void SendLetter(Quest quest, Pawn pawn)
        {
            SendLetter_NewTemp(quest, pawn, Find.AnyPlayerHomeMap);
        }

        public override void SendLetter_NewTemp(Quest quest, Pawn pawn, Map map)
        {
            TaggedString title = "MX_NL_RecruitLetterTitle".Translate();
            TaggedString letterText = "MX_NL_RecruitLetterText".Translate();
            QuestNode_Root_WandererJoin_WalkIn.AppendCharityInfoToLetter("JoinerCharityInfo".Translate(pawn), ref letterText);
            PawnRelationUtility.TryAppendRelationsWithColonistsInfo(ref letterText, ref title, pawn);
            QuestNode_Root_WandererJoin_WalkIn.ApplyBestSkillInfoToLetter(ref letterText, pawn);

            ChoiceLetter_AcceptJoiner letter = (ChoiceLetter_AcceptJoiner)LetterMaker.MakeLetter(title, letterText, LetterDefOf.AcceptJoiner);
            letter.signalAccept = signalAccept;
            letter.signalReject = signalReject;
            letter.quest = quest;
            letter.overrideMap = map;
            letter.StartTimeout(TimeoutTicks);
            Find.LetterStack.ReceiveLetter(letter);
        }
    }

    public class QuestNode_Root_NeiyuProjectionRecruit_AvailableQuest : QuestNode
    {
        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            if (!slate.TryGet("map", out Map map))
            {
                map = QuestGen_Get.GetMap(mustBeInfestable: false, null, canBeSpace: false);
            }

            if (map == null)
            {
                return;
            }

            quest.AcceptanceRequirementNotSpace(map.Parent);
            quest.Signal(quest.InitiateSignal, delegate
            {
                Pawn pawn = NeiyuRecruitUtility.GenerateRecruitPawn();
                if (pawn == null)
                {
                    QuestGen_End.End(quest, QuestEndOutcome.Fail);
                    return;
                }

                quest.SetFaction(Gen.YieldSingle(pawn), Faction.OfPlayer);
                quest.PawnsArrive(Gen.YieldSingle(pawn), null, map.Parent, PawnsArrivalModeDefOf.EdgeWalkIn, joinPlayer: false, walkInSpot: null, null, null, null, null, isSingleReward: false, rewardDetailsHidden: false, sendStandardLetter: false);
                QuestGen_End.End(quest, QuestEndOutcome.Success);
            });
        }

        protected override bool TestRunInt(Slate slate)
        {
            if (!NeiyuRecruitUtility.CanOfferRecruitment())
            {
                return false;
            }

            if (!slate.TryGet("map", out Map _))
            {
                return QuestGen_Get.GetMap(mustBeInfestable: false, null, canBeSpace: false) != null;
            }

            return Find.AnyPlayerHomeMap != null;
        }
    }

    [HarmonyPatch(typeof(Quest), nameof(Quest.Notify_SignalReceived))]
    internal static class Patch_Quest_NotifySignalReceived_NeiyuRecruitFallback
    {
        private const string RecruitQuestDefName = "MXNL_NeiyuProjectionRecruitQuest";

        public static void Prefix(Quest __instance, Signal signal)
        {
            if (__instance?.root?.defName != RecruitQuestDefName || signal.tag != __instance.InitiateSignal)
            {
                return;
            }

            RepairMissingRecruitPawn(__instance);
        }

        private static void RepairMissingRecruitPawn(Quest quest)
        {
            QuestPart_PawnsArrive arrivePart = null;
            QuestPart_SetFaction setFactionPart = null;
            List<QuestPart> parts = quest.PartsListForReading;
            for (int index = 0; index < parts.Count; index++)
            {
                if (parts[index] is QuestPart_PawnsArrive pawnsArrive)
                {
                    arrivePart = pawnsArrive;
                }
                else if (parts[index] is QuestPart_SetFaction setFaction && setFaction.faction == Faction.OfPlayer)
                {
                    setFactionPart = setFaction;
                }
            }

            if (arrivePart == null)
            {
                return;
            }

            arrivePart.pawns.RemoveAll(candidate => candidate == null || candidate.Destroyed);
            if (arrivePart.pawns.Count > 0)
            {
                NeiyuRecruitUtility.EnsureRecruitPawnPersisted(arrivePart.pawns[0]);
                EnsureSetFactionIncludesPawn(setFactionPart, arrivePart.pawns[0]);
                return;
            }

            if (NeiyuRecruitUtility.NeiyuExistsAnywhere())
            {
                return;
            }

            Pawn pawn = NeiyuRecruitUtility.GenerateRecruitPawn();
            if (pawn == null)
            {
                Log.Warning("[MiliraXian.Characters.Neiyu] Failed to repair Neiyu projection recruit quest because pawn generation returned null.");
                return;
            }

            arrivePart.pawns.Add(pawn);
            EnsureSetFactionIncludesPawn(setFactionPart, pawn);
            Log.Message("[MiliraXian.Characters.Neiyu] Repaired a Neiyu projection recruit quest with a missing saved pawn before acceptance.");
        }

        private static void EnsureSetFactionIncludesPawn(QuestPart_SetFaction setFactionPart, Pawn pawn)
        {
            if (setFactionPart != null && pawn != null && !setFactionPart.things.Contains(pawn))
            {
                setFactionPart.things.Add(pawn);
            }
        }
    }

    public class IncidentWorker_NeiyuProjectionRecruit : IncidentWorker
    {
        private const int MinDaysPassed = 8;

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (!base.CanFireNowSub(parms))
            {
                return false;
            }

            if (!NeiyuRecruitUtility.CanOfferRecruitment())
            {
                return false;
            }

            if (parms.target is not Map map || !map.IsPlayerHome)
            {
                return false;
            }

            if (Find.TickManager == null || Find.TickManager.TicksGame < MinDaysPassed * GenDate.TicksPerDay)
            {
                return false;
            }

            if (map.mapPawns.FreeColonistsCount <= 0)
            {
                return false;
            }

            QuestScriptDef questDef = def.questScriptDef ?? parms.questScriptDef;
            if (questDef != null && !questDef.CanRun(parms.points, parms.target))
            {
                return false;
            }

            return true;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            // Queued/forced incidents can reach execution without another CanFireNow check.
            if (!NeiyuRecruitUtility.CanOfferRecruitment())
            {
                return false;
            }

            if (parms.target is not Map map)
            {
                return false;
            }

            QuestScriptDef questDef = def.questScriptDef ?? parms.questScriptDef;
            if (questDef == null)
            {
                return false;
            }

            Slate slate = new();
            slate.Set("points", parms.points);
            slate.Set("map", map);

            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
            if (quest == null)
            {
                return false;
            }

            if (!quest.hidden && questDef.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }

            Current.Game?.GetComponent<GameComponent_NeiyuProjectionRecruit>()?.MarkTriggered();
            return true;
        }
    }

    [HarmonyPatch(typeof(StartingPawnUtility), nameof(StartingPawnUtility.NewGeneratedStartingPawn))]
    internal static class Patch_StartingPawnUtility_NewGeneratedStartingPawn_NeiyuWeapon
    {
        public static void Postfix(Pawn __result)
        {
            if (!NeiyuEquipmentUtility.IsNeiyu(__result))
            {
                return;
            }

            NeiyuEquipmentUtility.MarkForLoadoutStabilization(__result);
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) })]
    internal static class Patch_PawnGenerator_GeneratePawn_NeiyuLoadout
    {
        public static void Postfix(ref Pawn __result)
        {
            if (!NeiyuEquipmentUtility.IsNeiyu(__result))
            {
                return;
            }

            NeiyuEquipmentUtility.EnsureDefaultLoadout(__result);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    internal static class Patch_Pawn_SpawnSetup_NeiyuLoadout
    {
        public static void Postfix(Pawn __instance)
        {
            if (NeiyuEquipmentUtility.TakeLoadoutStabilization(__instance))
                NeiyuEquipmentUtility.EnsureDefaultLoadout(__instance);
        }
    }


    public class ChoiceLetter_NeiyuProjectionRecruit : ChoiceLetter
    {
        public Pawn pawn;
        public Map targetMap;

        public override bool CanDismissWithRightClick => false;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly || pawn == null || pawn.Dead)
                {
                    yield return Option_Close;
                    yield break;
                }

                DiaOption accept = new("MX_NL_RecruitAccept".Translate().ToString());
                accept.resolveTree = true;
                Map map = targetMap ?? Find.AnyPlayerHomeMap;
                if (map == null)
                {
                    accept.Disable("MX_NL_NoPlayerHomeMap".Translate().ToString());
                }
                accept.action = delegate
                {
                    Map spawnMap = targetMap ?? Find.AnyPlayerHomeMap;
                    if (spawnMap == null || pawn == null || pawn.Dead)
                    {
                        Find.LetterStack.RemoveLetter(this);
                        return;
                    }

                    if (pawn.Faction != Faction.OfPlayer)
                    {
                        pawn.SetFaction(Faction.OfPlayer);
                    }

                    if (pawn.IsWorldPawn())
                    {
                        Find.WorldPawns.RemovePawn(pawn);
                    }

                    IntVec3 cell;
                    if (!CellFinder.TryFindRandomEdgeCellWith(c => spawnMap.reachability.CanReachColony(c) && !c.Fogged(spawnMap), spawnMap, CellFinder.EdgeRoadChance_Neutral, out cell))
                    {
                        cell = CellFinder.RandomClosewalkCellNear(spawnMap.Center, spawnMap, 10);
                    }

                    GenSpawn.Spawn(pawn, cell, spawnMap);
                    Messages.Message("MX_NL_RecruitJoined".Translate(), pawn, MessageTypeDefOf.PositiveEvent, true);
                    Find.LetterStack.RemoveLetter(this);
                };
                yield return accept;

                DiaOption reject = new("MX_NL_RecruitReject".Translate().ToString());
                reject.resolveTree = true;
                reject.action = delegate
                {
                    if (pawn != null)
                    {
                        if (pawn.IsWorldPawn())
                        {
                            Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
                        }
                        else if (pawn.Spawned)
                        {
                            pawn.Destroy();
                        }
                    }

                    Messages.Message("MX_NL_RecruitDeferred".Translate(), MessageTypeDefOf.NeutralEvent, false);
                    Find.LetterStack.RemoveLetter(this);
                };
                yield return reject;

                if (lookTargets != null && lookTargets.IsValid)
                {
                    yield return Option_JumpToLocationAndPostpone;
                }

                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref targetMap, "targetMap");
        }
    }

    public class GameComponent_NeiyuProjectionRecruit : GameComponent
    {
        private const string RecruitIncidentDefName = "MXNL_NeiyuProjectionRecruit";
        private const string RecruitQuestDefName = "MXNL_NeiyuProjectionRecruitQuest";
        private const int GuaranteedTick = 8 * GenDate.TicksPerDay;
        private const int TickCheckInterval = 250;

        private bool eventTriggered;
        private bool initialTriggerCheckDone;
        private bool scenarioStateChecked;

        public bool EventAlreadyTriggered => eventTriggered;


        public GameComponent_NeiyuProjectionRecruit(Game game)
        {
        }

        public override void GameComponentTick()
        {
            if (Current.ProgramState != ProgramState.Playing || Find.TickManager == null)
            {
                return;
            }


            // This runtime-only check also runs on old saves whose event was already offered.
            if (!scenarioStateChecked)
            {
                scenarioStateChecked = true;
                if (IsBlockedByScenario())
                {
                    eventTriggered = true;
                    WithdrawScenarioRecruitOffers();
                }
            }

            if (eventTriggered)
            {
                return;
            }

            bool shouldCheckNow = !initialTriggerCheckDone || Find.TickManager.TicksGame % TickCheckInterval == 0;
            initialTriggerCheckDone = true;
            if (!shouldCheckNow)
            {
                return;
            }

            if (NeiyuRecruitUtility.NeiyuRecruitQuestExists(RecruitQuestDefName))
            {
                eventTriggered = true;
                return;
            }

            if (Find.TickManager.TicksGame < GuaranteedTick)
            {
                return;
            }

            Map map = Find.AnyPlayerHomeMap;
            if (map == null || map.mapPawns.FreeColonistsCount <= 0 || NeiyuRecruitUtility.NeiyuExistsAnywhere())
            {
                return;
            }

            IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(RecruitIncidentDefName);
            if (incident == null)
            {
                Log.Error("[MiliraXian.Characters.Neiyu] Missing IncidentDef: " + RecruitIncidentDefName);
                eventTriggered = true;
                return;
            }

            IncidentParms parms = StorytellerUtility.DefaultParmsNow(incident.category, map);
            parms.target = map;
            parms.forced = true;
            parms.bypassStorytellerSettings = true;

            if (incident.Worker.TryExecute(parms))
            {
                eventTriggered = true;
            }
        }

        public void MarkTriggered()
        {
            eventTriggered = true;
        }


        public bool IsBlockedByScenario()
        {
            return NeiyuRecruitUtility.IsNeiyuStartingScenario(Find.Scenario);
        }

        private static void WithdrawScenarioRecruitOffers()
        {
            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests == null)
            {
                return;
            }

            // Leave accepted quests and historical outcomes intact. Only obsolete offers expire.
            foreach (Quest quest in new List<Quest>(quests))
            {
                if (quest?.root?.defName != RecruitQuestDefName || quest.State != QuestState.NotYetAccepted)
                {
                    continue;
                }

                quest.End(QuestEndOutcome.Unknown, sendLetter: false, playSound: false);
                if (Find.LetterStack == null)
                {
                    continue;
                }

                for (int index = Find.LetterStack.LettersListForReading.Count - 1; index >= 0; index--)
                {
                    Letter letter = Find.LetterStack.LettersListForReading[index];
                    if (letter is ChoiceLetter choice && choice.quest == quest)
                    {
                        Find.LetterStack.RemoveLetter(letter);
                    }
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref eventTriggered, "eventTriggered", defaultValue: false);
            Scribe_Values.Look(ref initialTriggerCheckDone, "initialTriggerCheckDone", defaultValue: false);
        }

    }

    internal static class NeiyuEquipmentUtility
    {
        private const string NeiyuPawnKindDefName = "MiliraXian_Neiyu";
        private const string DefaultWeaponDefName = "MX_Neiyu_Form_Flower";
        private const string DefaultInnerClothingDefName = "MiliraXian_NeiyuInner";
        private const string DefaultClothingDefName = "MiliraXian_NeiyuNormal";
        private const string DefaultEarringDefName = "MX_Apparel_EarringsZhenzhu";
        private static readonly HashSet<int> PendingLoadoutStabilizationPawnIds = new();

        internal static void ClearRuntimeState()
        {
            PendingLoadoutStabilizationPawnIds.Clear();
        }

        public static bool IsNeiyu(Pawn pawn)
        {
            return pawn?.kindDef?.defName == NeiyuPawnKindDefName;
        }

        public static void EnsureDefaultLoadout(Pawn pawn)
        {
            EnsureDefaultWeapon(pawn);
            EnsureDefaultInnerClothing(pawn);
            EnsureDefaultClothing(pawn);
            EnsureDefaultEarrings(pawn);
        }

        public static void MarkForLoadoutStabilization(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            PendingLoadoutStabilizationPawnIds.Add(pawn.thingIDNumber);
        }

        internal static bool TakeLoadoutStabilization(Pawn pawn) =>
            pawn != null && PendingLoadoutStabilizationPawnIds.Remove(pawn.thingIDNumber);

        public static void EnsureDefaultWeapon(Pawn pawn)
        {
            if (!IsNeiyu(pawn) || pawn.equipment == null || pawn.equipment.Primary != null)
            {
                return;
            }

            ThingDef weaponDef = DefDatabase<ThingDef>.GetNamedSilentFail(DefaultWeaponDefName);
            if (weaponDef == null)
            {
                Log.Error("[MiliraXian.Characters.Neiyu] Missing ThingDef: " + DefaultWeaponDefName);
                return;
            }

            ThingWithComps weapon = ThingMaker.MakeThing(weaponDef) as ThingWithComps;
            if (weapon == null)
            {
                Log.Error("[MiliraXian.Characters.Neiyu] Default weapon is not ThingWithComps: " + DefaultWeaponDefName);
                return;
            }

            PawnGenerator.PostProcessGeneratedGear(weapon, pawn);
            CompEquippable compEquippable = weapon.TryGetComp<CompEquippable>();
            if (compEquippable != null)
            {
                if (pawn.kindDef.weaponStyleDef != null)
                {
                    compEquippable.parent.StyleDef = pawn.kindDef.weaponStyleDef;
                }
                else if (pawn.Ideo != null)
                {
                    compEquippable.parent.StyleDef = pawn.Ideo.GetStyleFor(weapon.def);
                }
            }

            pawn.equipment.AddEquipment(weapon);
        }

        public static void EnsureDefaultEarrings(Pawn pawn)
        {
            if (IsNeiyu(pawn)) CharacterApparelUtility.EnsureDefaultApparel(pawn, DefaultEarringDefName);
        }

        public static void EnsureDefaultClothing(Pawn pawn)
        {
            if (IsNeiyu(pawn)) CharacterApparelUtility.EnsureDefaultApparel(pawn, DefaultClothingDefName);
        }

        public static void EnsureDefaultInnerClothing(Pawn pawn)
        {
            if (IsNeiyu(pawn)) CharacterApparelUtility.EnsureDefaultApparel(pawn, DefaultInnerClothingDefName);
        }
    }

    internal static class NeiyuRecruitUtility
    {
        private const string NeiyuPawnKindDefName = "MiliraXian_Neiyu";

        public static bool IsNeiyuStartingScenario(Scenario scenario)
        {
            if (scenario == null)
            {
                return false;
            }

            // Scenario instances are copied for play/editing and deep-loaded from saves.
            // Required starting kinds survive both, unlike reference identity or translated names.
            foreach (ScenPart part in scenario.AllParts)
            {
                if (part is not ScenPart_ConfigPage_ConfigureStartingPawns_KindDefs startingPawns
                    || startingPawns.kindCounts == null)
                {
                    continue;
                }

                foreach (PawnKindCount kind in startingPawns.kindCounts)
                {
                    if (kind?.kindDef?.defName == NeiyuPawnKindDefName && kind.count > 0 && kind.requiredAtStart)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool CanOfferRecruitment()
        {
            return !IsNeiyuStartingScenario(Find.Scenario)
                   && Current.Game?.GetComponent<GameComponent_NeiyuProjectionRecruit>()?.EventAlreadyTriggered != true
                   && !NeiyuRecruitQuestExists()
                   && !NeiyuExistsAnywhere();
        }

        public static bool NeiyuExistsAnywhere()
        {
            PawnKindDef neiyuKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(NeiyuPawnKindDefName);
            if (neiyuKind == null)
            {
                return false;
            }

            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
            {
                if (pawn?.kindDef == neiyuKind)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool NeiyuRecruitQuestExists(string questDefName = "MXNL_NeiyuProjectionRecruitQuest")
        {
            if (Find.QuestManager == null)
            {
                return false;
            }

            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int index = 0; index < quests.Count; index++)
            {
                Quest quest = quests[index];
                if (quest?.root?.defName == questDefName)
                {
                    return true;
                }
            }

            return false;
        }

        public static Pawn GenerateRecruitPawn()
        {
            PawnKindDef neiyuKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(NeiyuPawnKindDefName);
            if (neiyuKind == null)
            {
                Log.Error("[MiliraXian.Characters.Neiyu] Missing PawnKindDef: " + NeiyuPawnKindDefName);
                return null;
            }

            PawnGenerationRequest request = new(
                neiyuKind,
                CharacterFactionUtility.MiliraXianFaction,
                PawnGenerationContext.NonPlayer,
                -1,
                forceGenerateNewPawn: true,
                allowDead: false,
                allowDowned: false,
                canGeneratePawnRelations: true,
                mustBeCapableOfViolence: true,
                colonistRelationChanceFactor: 20f,
                forceAddFreeWarmLayerIfNeeded: false,
                allowGay: true,
                allowPregnant: false,
                allowFood: true,
                allowAddictions: true,
                inhabitant: false,
                certainlyBeenInCryptosleep: false,
                forceRedressWorldPawnIfFormerColonist: false,
                worldPawnFactionDoesntMatter: false);

            Pawn pawn = PawnGenerator.GeneratePawn(request);
            NeiyuEquipmentUtility.MarkForLoadoutStabilization(pawn);
            EnsureRecruitPawnPersisted(pawn);
            return pawn;
        }

        public static void EnsureRecruitPawnPersisted(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            if (QuestGen.Working)
            {
                QuestGen.AddToGeneratedPawns(pawn);
            }

            if (!pawn.Spawned && !pawn.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(pawn);
            }
        }
    }
}
