using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 开发模式（Dev Mode）调试动作集：
    /// 仅在开启开发者模式时出现在 Debug Actions -> Cutscene Framework 分类下，对正常游玩零侵入。
    /// </summary>
    public static class CutsceneDebugActions
    {
        private const string DebugCategory = "Cutscene Framework";

        [DebugAction(DebugCategory, "Play XML Demo: Station Stage", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 101)]
        public static void PlayStageDemo() => CutsceneManager.Play("CF_Demo_Station");

        [DebugAction(DebugCategory, "Play Sound: Deep Impact", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap)]
        public static void PlayDeepImpact()
        {
            if (!CutsceneSounds.PlayOneShot(CutsceneSounds.DeepImpact))
            {
                Log.Warning($"[CutsceneFramework] Could not find SoundDef '{CutsceneSounds.DeepImpact}'.");
            }
        }

        [DebugAction(DebugCategory, "Play Sound: Low Boom", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap)]
        public static void PlayLowBoom()
        {
            if (!CutsceneSounds.PlayOneShot(CutsceneSounds.LowBoom))
            {
                Log.Warning($"[CutsceneFramework] Could not find SoundDef '{CutsceneSounds.LowBoom}'.");
            }
        }

        [DebugAction(DebugCategory, "Play XML Demo: Bundled Font", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 99)]
        public static void PlayFontComparisonDemo()
        {
            CutsceneManager.Play("CF_Demo_FontComparison");
        }

        [DebugAction(DebugCategory, "Play XML Demo: Dialogue Overlay", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 98)]
        public static void PlayDialogueOverlayDemo()
        {
            Map map = Find.CurrentMap;
            if (map != null)
            {
                CutsceneManager.Play("CF_Demo_DialogueOverlay", BuildSampleContextFromCurrentMap(map));
            }
        }

        [DebugAction(DebugCategory, "Play XML Demo: Ace Combat Top Subtitles", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 97)]
        public static void PlayAceCombatRadioDemo()
        {
            Map map = Find.CurrentMap;
            if (map != null)
            {
                CutsceneManager.Play("CF_Demo_AceCombatRadio", BuildSampleContextFromCurrentMap(map));
            }
        }

        [DebugAction(DebugCategory, "Play XML Demo: Independent Dialogue Timeline", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 97)]
        public static void PlayIndependentDialogueDemo()
        {
            Map map = Find.CurrentMap;
            if (map != null)
            {
                CutsceneManager.Play("CF_Demo_IndependentDialogue", BuildSampleContextFromCurrentMap(map));
            }
        }

        [DebugAction(DebugCategory, "Play XML Demo: Cinematic Spline + Subtitles + RPG", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 100)]
        public static void PlayXmlShowcaseDemo()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                return;
            }

            CutsceneContext ctx = BuildSampleContextFromCurrentMap(map);
            CutsceneManager.Play("CF_Demo_SplineAndDialogue", ctx);
        }

        [DebugAction(DebugCategory, "Play Demo: Blackout & Gradient Camera Transition", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 95)]
        public static void PlayBlackoutCameraTransitionDemo()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                return;
            }

            Pawn lead = map.mapPawns.FreeColonistsSpawned.FirstOrDefault()
                ?? map.mapPawns.AllPawnsSpawned.FirstOrDefault();

            // 选取地图上相距较远的两个坐标点，清晰展示黑屏期间跨区域切镜与黑屏期间连续运镜
            IntVec3 farCornerA = new IntVec3(
                Mathf.Clamp((int)(map.Size.x * 0.22f), 10, map.Size.x - 10),
                0,
                Mathf.Clamp((int)(map.Size.z * 0.78f), 10, map.Size.z - 10));
            IntVec3 farSweepStart = new IntVec3(
                Mathf.Clamp((int)(map.Size.x * 0.72f), 10, map.Size.x - 10),
                0,
                Mathf.Clamp((int)(map.Size.z * 0.25f), 10, map.Size.z - 10));
            IntVec3 farSweepEnd = new IntVec3(
                Mathf.Clamp((int)(map.Size.x * 0.80f), 10, map.Size.x - 10),
                0,
                Mathf.Clamp((int)(map.Size.z * 0.42f), 10, map.Size.z - 10));

            CutsceneContext ctx = new CutsceneContext { TargetMap = map }
                .WithTarget("outpost", farCornerA);

            if (lead != null)
            {
                ctx.WithTarget("hero", lead).WithSpeaker("hero", lead);
            }
            else
            {
                ctx.WithTarget("hero", map.Center).WithSpeaker("hero", "指挥官");
            }

            CutsceneBuilder builder = CutsceneBuilder.Create("CF_Runtime_BlackoutTransitionDemo")
                .Letterbox(enabled: true, heightRatio: 0.08f, fadeDuration: 0.3f)
                .RestoreCameraOnEnd(restore: true)
                .RestoreTimeSpeedOnEnd(restore: true);

            // 第 1 幕 (0.0s -> 2.0s)：推近主角
            builder.MoveToTarget("hero", duration: 2.0f, zoom: 2.0f, easing: CutsceneEasing.SmootherStep)
                .AddSubtitle(
                    startTime: 0.2f,
                    duration: 1.7f,
                    text: "第一幕：当前角色位置",
                    subText: "即将进入【渐变黑屏】，并在黑屏掩护下将镜头切往地图西北远端",
                    anchor: CutsceneScreenAnchor.BottomCenter,
                    fontSize: 24);

            // 第 1 次转场 (2.0s -> 4.3s)：0.6s 渐变黑屏 -> 全黑保持 1.1s（全黑瞬间镜头切到远端 outpost，黑屏上浮现幕间白字）-> 0.6s 渐亮
            float tBlackout1 = builder.CurrentTimelineTime; // 2.0s
            builder.BlackoutToTarget(
                    targetKey: "outpost",
                    fadeIn: 0.6f,
                    holdDuration: 1.1f,
                    fadeOut: 0.6f,
                    zoom: 1.5f,
                    coverOverlays: false)
                .AddSubtitle(
                    startTime: tBlackout1 + 0.45f,
                    duration: 1.35f,
                    fadeIn: 0.25f,
                    fadeOut: 0.25f,
                    text: "<b>—— 与此同时 · 西北边境 ——</b>",
                    subText: "（此时黑屏之下镜头已完成远距离瞬移）",
                    anchor: CutsceneScreenAnchor.Center,
                    fontSize: 30);

            // 在新位置平滑推进特写 (4.3s -> 5.8s)
            builder.HoldOrZoom(duration: 1.5f, zoom: 2.1f, easing: CutsceneEasing.SmootherStep)
                .AddSubtitle(
                    startTime: 4.35f,
                    duration: 1.4f,
                    text: "第二幕：画面渐亮，镜头已位于全新区域",
                    subText: "接下来演示：在黑屏期间让镜头【边移动边渐亮】",
                    anchor: CutsceneScreenAnchor.BottomCenter,
                    fontSize: 24);

            // 第 2 次转场 (5.8s -> 8.6s)：渐变黑屏 + 黑屏期间镜头从 farSweepStart 持续平滑横移推近至 farSweepEnd
            float tBlackout2 = builder.CurrentTimelineTime; // 5.8s
            builder.AddBlackoutTransition(
                    cameraFrom: CutsceneTargetSpec.FromCell(farSweepStart),
                    cameraTo: CutsceneTargetSpec.FromCell(farSweepEnd),
                    fromZoom: 0.9f,
                    zoom: 1.85f,
                    fadeIn: 0.55f,
                    holdDuration: 0.55f,
                    fadeOut: 0.9f,
                    cameraMoveDuration: 2.2f, // 黑屏全黑瞬间开始运镜，画面渐亮时镜头正处于丝滑推进中！
                    coverOverlays: false)
                .AddSubtitle(
                    startTime: tBlackout2 + 1.15f,
                    duration: 1.6f,
                    text: "第三幕：带运动淡入（黑屏期间镜头已在平滑移动与放大）",
                    anchor: CutsceneScreenAnchor.BottomCenter,
                    fontSize: 24);

            // 第 3 次转场：瞬间硬切黑屏 (fadeIn = 0) + 黑屏之上弹出交互式 RPG 对话框 + 镜头切回主角收尾
            float tBlackout3 = builder.CurrentTimelineTime;
            builder.BlackoutToTarget(
                    targetKey: "hero",
                    fadeIn: 0f,        // 0 秒瞬间黑屏（硬切黑场）
                    holdDuration: 0.6f,
                    fadeOut: 0.65f,
                    zoom: 2.2f,
                    coverOverlays: false)
                .AddDialogue(
                    startTime: tBlackout3 + 0.1f,
                    speakerKey: "hero",
                    text: "现在是<b>瞬间黑屏（fadeIn = 0）</b>！不仅无背景字幕，连 RPG 对话框也可以直接显示在黑屏之上，同时脚下的镜头已经切回我身边了。点击继续揭开黑幕！",
                    waitForInput: true,
                    anchor: CutsceneScreenAnchor.BottomCenter)
                .HoldOrZoom(duration: 1.4f, zoom: 1.6f);

            builder.Play(ctx);
        }

        [DebugAction(DebugCategory, "Play XML Demo: Blackout Camera Shift", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 92)]
        public static void PlayXmlBlackoutDemo()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                return;
            }
            CutsceneContext ctx = BuildSampleContextFromCurrentMap(map);
            CutsceneManager.Play("CF_Demo_BlackoutTransition", ctx);
        }

        [DebugAction(DebugCategory, "Play C# Builder Demo: Dynamic Colonist Spotlight", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 90)]
        public static void PlayCSharpBuilderDemo()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                return;
            }

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned.ToList();
            Pawn lead = colonists.Count > 0 ? colonists[0] : map.mapPawns.AllPawnsSpawned.FirstOrDefault();
            Pawn partner = colonists.Count > 1 ? colonists[1] : lead;

            IntVec3 center = map.Center;
            IntVec3 vantageA = lead != null ? lead.Position : new IntVec3(center.x - 14, 0, center.z - 8);
            IntVec3 vantageB = partner != null && partner != lead
                ? partner.Position
                : new IntVec3(Mathf.Clamp(vantageA.x + 18, 5, map.Size.x - 5), 0, Mathf.Clamp(vantageA.z + 10, 5, map.Size.z - 5));

            CutsceneContext ctx = new CutsceneContext { TargetMap = map }
                .WithVar("COLONY", Faction.OfPlayerSilentFail?.Name ?? "边缘殖民地")
                .WithTarget("spotB", vantageB);

            if (lead != null)
            {
                ctx.WithTarget("lead", lead).WithSpeaker("lead", lead);
            }
            else
            {
                ctx.WithTarget("lead", vantageA).WithSpeaker("lead", "侦察队长");
            }

            if (partner != null)
            {
                ctx.WithTarget("partner", partner).WithSpeaker("partner", partner);
            }
            else
            {
                ctx.WithTarget("partner", vantageB).WithSpeaker("partner", "通讯官");
            }

            CutsceneBuilder.Create("CF_Runtime_ColonistSpotlight")
                .Letterbox(enabled: true, heightRatio: 0.08f, fadeDuration: 0.35f)
                .RestoreCameraOnEnd(restore: true)
                .RestoreTimeSpeedOnEnd(restore: true)
                .AddScreenFade(0f, 0.55f, new Color(0f, 0f, 0f, 0.85f), Color.clear)
                // 0.0s -> 2.2s：从当前玩家镜头平滑推近到主角 2.4x 特写
                .MoveToTarget("lead", duration: 2.2f, zoom: 2.4f, easing: CutsceneEasing.SmootherStep)
                // 开场左上角电影式无背景纪年字幕（任意归一化位置 0.22, 0.18）
                .AddSubtitle(
                    startTime: 0.25f,
                    duration: 2.1f,
                    text: "<b>{COLONY} · 现场记录</b>",
                    subText: "C# CutsceneBuilder 动态目标特写演示",
                    normalizedScreenPos: new Vector2(0.24f, 0.18f),
                    fontSize: 26,
                    color: new Color(0.95f, 0.90f, 0.72f, 1f))
                // 2.2s 到达主角后弹出交互式 RPG 文本框（含殖民者实时肖像 + 打字机，等待点击/空格）
                .AddDialogue(
                    startTime: 2.2f,
                    speakerKey: "lead",
                    text: "注意看，现在游戏 UI 已完全隐藏，世界时间处于暂停锁定状态，镜头正以 <color=#FFD966>2.4 倍放大</color> 聚焦在我身上。",
                    waitForInput: true,
                    portraitSide: DialoguePortraitSide.Left)
                .AddDialogue(
                    startTime: 2.2f,
                    speakerKey: "lead",
                    text: "你可以按<b>左键</b>或<b>空格</b>推进对话；任何时刻只要按下 <b>ESC</b>，就能立即中断演出并恢复原镜头与倍速。",
                    waitForInput: true,
                    portraitSide: DialoguePortraitSide.Left)
                // 对话结束后，2.2s -> 4.6s 摇移到第二目标并拉远再推近，同时触发一次震屏
                .MoveToTarget("partner", duration: 2.4f, zoom: 1.8f, easing: CutsceneEasing.EaseInOutCubic)
                .AddEvent(time: 3.4f, eventId: "DemoCameraShake", shakeMagnitude: 0.20f, shakeDuration: 0.45f)
                .AddSubtitle(
                    startTime: 2.4f,
                    duration: 2.1f,
                    text: "<i>—— 镜头平滑横移与暂停态震屏 ——</i>",
                    anchor: CutsceneScreenAnchor.TopCenter,
                    fontSize: 22)
                // 4.6s 展示放在屏幕右上侧自定义位置 (0.70, 0.28) 的右侧头像 RPG 文本框
                .AddDialogue(
                    startTime: 4.6f,
                    speakerKey: "partner",
                    text: "RPG 文本框同样可以放在屏幕的<b>任意位置</b>（比如现在的右上方），头像也可以切到右侧！",
                    waitForInput: true,
                    normalizedScreenPos: new Vector2(0.68f, 0.28f),
                    portraitSide: DialoguePortraitSide.Right)
                // 4.6s -> 6.6s 拉远俯瞰全景并显示居中无背景终幕字幕
                .HoldOrZoom(duration: 2.0f, zoom: 0.75f, easing: CutsceneEasing.SmootherStep)
                .AddSubtitle(
                    startTime: 4.7f,
                    duration: 1.9f,
                    text: "CUTSCENE FRAMEWORK · 演出结束",
                    subText: "即将自动还原触发前的镜头位置与时间倍速",
                    anchor: CutsceneScreenAnchor.Center,
                    fontSize: 32,
                    fontStyle: FontStyle.Bold)
                .Play(ctx);
        }

        [DebugAction(DebugCategory, "Play XML Demo: Stay At Destination On End", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 81)]
        public static void PlayXmlStayAtEndDemo()
        {
            CutsceneManager.Play("CF_Demo_StayAtDestination");
        }

        [DebugAction(DebugCategory, "Play Demo: Stay At Destination On End", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 80)]
        public static void PlayStayAtEndDemo()
        {
            Map map = Find.CurrentMap;
            if (map == null)
            {
                return;
            }

            Pawn target = map.mapPawns.FreeColonistsSpawned.RandomElementWithFallback()
                ?? map.mapPawns.AllPawnsSpawned.RandomElementWithFallback();
            CutsceneContext ctx = new CutsceneContext { TargetMap = map };
            if (target != null)
            {
                ctx.WithTarget("focus", target);
            }
            else
            {
                ctx.WithTarget("focus", map.Center);
            }

            CutsceneBuilder.Create("CF_Runtime_StayAtTarget")
                .RestoreCameraOnEnd(restore: false) // 演示结束后镜头直接停留在目标位置
                .MoveToTarget("focus", duration: 1.8f, zoom: 2.2f, easing: CutsceneEasing.SmootherStep)
                .AddSubtitle(
                    startTime: 0.2f,
                    duration: 2.4f,
                    text: "目标锁定（restoreCameraOnEnd = false）",
                    subText: "本段演出结束后，镜头将保留在此特写处而不跳回原位",
                    anchor: CutsceneScreenAnchor.BottomCenter,
                    fontSize: 24)
                .HoldOrZoom(duration: 1.0f, zoom: 2.0f)
                .Play(ctx);
        }

        [DebugAction(DebugCategory, "Log Current Camera Coordinates & Zoom", allowedGameStates = AllowedGameStates.IsCurrentlyOnMap, displayPriority = 50)]
        public static void LogCurrentCameraInfo()
        {
            CameraDriver driver = Find.CameraDriver;
            Map map = Find.CurrentMap;
            if (driver == null || map == null)
            {
                return;
            }

            Vector3 rootPos = CameraDriverBridge.GetCurrentRootPos(driver);
            float rootSize = CameraDriverBridge.GetCurrentRootSize(driver);
            float zoomFactor = CameraDriver.StartingSize / Mathf.Max(0.1f, rootSize);
            IntVec3 cell = rootPos.ToIntVec3();
            Vector2 norm = new Vector2(
                Mathf.Clamp01(rootPos.x / Mathf.Max(1f, map.Size.x)),
                Mathf.Clamp01(rootPos.z / Mathf.Max(1f, map.Size.z)));

            string msg = $"[CutsceneFramework] Camera Info -> Cell: ({cell.x}, 0, {cell.z}) | WorldPos: ({rootPos.x:F2}, 0, {rootPos.z:F2}) | NormalizedPos: ({norm.x:F3}, {norm.y:F3}) | RootSize: {rootSize:F2} | Zoom: {zoomFactor:F2}x";
            Log.Message(msg);
            Messages.Message(msg, MessageTypeDefOf.NeutralEvent, historical: false);
        }

        private static CutsceneContext BuildSampleContextFromCurrentMap(Map map)
        {
            CutsceneContext ctx = new CutsceneContext
            {
                TargetMap = map
            };

            ctx.WithVar("MAP_SIZE", $"{map.Size.x}x{map.Size.z}");
            ctx.WithVar("COLONY", Faction.OfPlayerSilentFail?.Name ?? "殖民地");

            Pawn colonist = map.mapPawns.FreeColonistsSpawned.FirstOrDefault()
                ?? map.mapPawns.AllPawnsSpawned.FirstOrDefault();
            if (colonist != null)
            {
                ctx.WithTarget("hero", colonist);
                ctx.WithSpeaker("hero", colonist);
            }
            else
            {
                ctx.WithTarget("hero", map.Center);
                ctx.WithSpeaker("hero", "边缘观察者");
            }

            return ctx;
        }
    }
}
