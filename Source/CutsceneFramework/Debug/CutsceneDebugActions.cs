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
