using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 任务部分（QuestPart）：供原版与 DLC 任务信号系统触发过场动画，并在播完或按 ESC 跳过后发出后续任务信号。
    /// </summary>
    public class QuestPart_PlayCutscene : QuestPart
    {
        public string inSignal;
        public string outSignalCompleted;
        public string outSignalCancelled;
        public string outSignalFinished;
        public CutsceneDef cutsceneDef;
        public Map mapParent;
        public Thing primaryTarget;
        public Thing secondaryTarget;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal || cutsceneDef == null)
            {
                return;
            }

            CutsceneContext ctx = new CutsceneContext
            {
                TargetMap = mapParent ?? primaryTarget?.MapHeld ?? Find.CurrentMap
            };

            if (primaryTarget != null)
            {
                ctx.WithTarget("primary", primaryTarget);
                ctx.WithTarget("hero", primaryTarget);
            }
            if (secondaryTarget != null)
            {
                ctx.WithTarget("secondary", secondaryTarget);
                ctx.WithTarget("target", secondaryTarget);
            }

            ctx.OnFinish(reason =>
            {
                if (reason == CutsceneEndReason.Completed && !string.IsNullOrEmpty(outSignalCompleted))
                {
                    Find.SignalManager.SendSignal(new Signal(outSignalCompleted));
                }
                else if (reason == CutsceneEndReason.CancelledByUser && !string.IsNullOrEmpty(outSignalCancelled))
                {
                    Find.SignalManager.SendSignal(new Signal(outSignalCancelled));
                }
                if (!string.IsNullOrEmpty(outSignalFinished))
                {
                    Find.SignalManager.SendSignal(new Signal(outSignalFinished));
                }
            });

            CutsceneManager.Play(cutsceneDef, ctx);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref outSignalCompleted, "outSignalCompleted");
            Scribe_Values.Look(ref outSignalCancelled, "outSignalCancelled");
            Scribe_Values.Look(ref outSignalFinished, "outSignalFinished");
            Scribe_Defs.Look(ref cutsceneDef, "cutsceneDef");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_References.Look(ref primaryTarget, "primaryTarget");
            Scribe_References.Look(ref secondaryTarget, "secondaryTarget");
        }
    }

    /// <summary>
    /// 任务生成节点（QuestNode）：下游 Mod 可直接在 QuestScriptDef XML 中通过 &lt;li Class="CutsceneFramework.QuestNode_PlayCutscene"&gt; 触发过场动画。
    /// </summary>
    public class QuestNode_PlayCutscene : QuestNode
    {
        [NoTranslate]
        public SlateRef<string> inSignal;

        [NoTranslate]
        public SlateRef<string> outSignalCompleted;

        [NoTranslate]
        public SlateRef<string> outSignalCancelled;

        [NoTranslate]
        public SlateRef<string> outSignalFinished;

        public SlateRef<CutsceneDef> cutsceneDef;
        public SlateRef<Thing> primaryTarget;
        public SlateRef<Thing> secondaryTarget;

        protected override bool TestRunInt(Slate slate)
        {
            return cutsceneDef.GetValue(slate) != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            CutsceneDef def = cutsceneDef.GetValue(slate);
            if (def == null)
            {
                return;
            }

            QuestPart_PlayCutscene part = new QuestPart_PlayCutscene
            {
                inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)) ?? slate.Get<string>("inSignal"),
                outSignalCompleted = QuestGenUtility.HardcodedSignalWithQuestID(outSignalCompleted.GetValue(slate)),
                outSignalCancelled = QuestGenUtility.HardcodedSignalWithQuestID(outSignalCancelled.GetValue(slate)),
                outSignalFinished = QuestGenUtility.HardcodedSignalWithQuestID(outSignalFinished.GetValue(slate)),
                cutsceneDef = def,
                mapParent = slate.Get<Map>("map"),
                primaryTarget = primaryTarget.GetValue(slate),
                secondaryTarget = secondaryTarget.GetValue(slate)
            };

            QuestGen.quest.AddPart(part);
        }
    }

    /// <summary>
    /// 叙事者事件触发器（IncidentWorker）：
    /// 下游 Mod 可在 IncidentDef 中指定 workerClass 为 CutsceneFramework.IncidentWorker_Cutscene，并通过 modExtensions 挂载 CutsceneDefExtension。
    /// </summary>
    public class CutsceneDefExtension : DefModExtension
    {
        public CutsceneDef cutsceneDef;
    }

    public class IncidentWorker_Cutscene : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            CutsceneDefExtension ext = def.GetModExtension<CutsceneDefExtension>();
            return ext?.cutsceneDef != null && (parms.target is Map || Find.CurrentMap != null);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            CutsceneDefExtension ext = def.GetModExtension<CutsceneDefExtension>();
            if (ext?.cutsceneDef == null)
            {
                return false;
            }

            Map map = parms.target as Map ?? Find.CurrentMap;
            if (map == null)
            {
                return false;
            }

            CutsceneContext ctx = new CutsceneContext { TargetMap = map };
            if (parms.spawnCenter.IsValid)
            {
                ctx.WithTarget("spawnCenter", parms.spawnCenter);
            }

            return CutsceneManager.Play(ext.cutsceneDef, ctx);
        }
    }

    /// <summary>
    /// 建筑/物品组件（ThingComp）：
    /// 下游 XML Mod 可挂在祭坛、遗迹终端、飞船核心等建筑上，支持生成时自动播放或选中时点击 Gizmo 按钮触发过场动画。
    /// </summary>
    public class CompProperties_CutsceneTrigger : CompProperties
    {
        public CutsceneDef cutsceneDef;
        public bool playOnFirstSpawn = false;
        public bool showGizmo = true;
        public bool gizmoOnlyOnce = false;
        public string gizmoLabel = "播放过场演出";
        public string gizmoDesc = "触发关联的过场动画演出。";
        public string gizmoIconPath = "UI/Commands/LaunchReport";
        public string selfTargetKey = "source";

        public CompProperties_CutsceneTrigger()
        {
            compClass = typeof(CompCutsceneTrigger);
        }
    }

    public class CompCutsceneTrigger : ThingComp
    {
        private bool triggeredOnce;

        public CompProperties_CutsceneTrigger Props => (CompProperties_CutsceneTrigger)props;

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad && Props.playOnFirstSpawn && !triggeredOnce && Props.cutsceneDef != null)
            {
                triggeredOnce = true;
                TriggerCutscene();
            }
        }

        public void TriggerCutscene()
        {
            if (Props.cutsceneDef == null)
            {
                return;
            }

            CutsceneContext ctx = new CutsceneContext
            {
                TargetMap = parent.MapHeld
            };
            ctx.WithTarget(string.IsNullOrEmpty(Props.selfTargetKey) ? "source" : Props.selfTargetKey, parent);

            Pawn colonist = parent.MapHeld?.mapPawns?.FreeColonistsSpawned?.FirstOrDefault();
            if (colonist != null)
            {
                ctx.WithTarget("colonist", colonist);
                ctx.WithSpeaker("colonist", colonist);
            }

            triggeredOnce = true;
            CutsceneManager.Play(Props.cutsceneDef, ctx);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }

            if (!Props.showGizmo || Props.cutsceneDef == null)
            {
                yield break;
            }
            if (Props.gizmoOnlyOnce && triggeredOnce)
            {
                yield break;
            }

            Command_Action cmd = new Command_Action
            {
                defaultLabel = Props.gizmoLabel,
                defaultDesc = Props.gizmoDesc,
                icon = ContentFinder<Texture2D>.Get(Props.gizmoIconPath, reportFailure: false) ?? BaseContent.BadTex,
                action = TriggerCutscene
            };
            yield return cmd;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref triggeredOnce, "cf_triggeredOnce", defaultValue: false);
        }
    }
}
