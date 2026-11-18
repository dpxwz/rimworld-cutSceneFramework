using System;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 过场动画框架全局静态入口（下游 Mod 最核心的触发与控制 API）。
    /// </summary>
    public static class CutsceneManager
    {
        private static CutsceneSession activeSession;

        /// <summary>当前是否正处于过场动画状态。</summary>
        public static bool IsPlaying => activeSession != null && !activeSession.IsFinished;

        /// <summary>获取当前正在播放的过场动画会话（未播放时为 null）。</summary>
        public static CutsceneSession ActiveSession => activeSession;

        /// <summary>任意过场动画开始时触发。</summary>
        public static event Action<CutsceneSession> OnCutsceneStarted;

        /// <summary>任意过场动画结束时触发（附带结束原因：正常播完 / ESC 跳过 / 被中断等）。</summary>
        public static event Action<CutsceneSession, CutsceneEndReason> OnCutsceneEnded;

        /// <summary>过场动画时间轴触发自定义事件标记（eventId）时触发。</summary>
        public static event Action<CutsceneSession, string> OnCutsceneEvent;

        /// <summary>
        /// 通过 XML 的 defName 触发一段过场动画。
        /// </summary>
        public static bool Play(string cutsceneDefName, CutsceneContext context = null)
        {
            if (string.IsNullOrEmpty(cutsceneDefName))
            {
                Log.Warning("[CutsceneFramework] Play called with null or empty cutsceneDefName.");
                return false;
            }

            CutsceneDef def = DefDatabase<CutsceneDef>.GetNamedSilentFail(cutsceneDefName);
            if (def == null)
            {
                Log.Error($"[CutsceneFramework] Could not find CutsceneDef named '{cutsceneDefName}'.");
                return false;
            }

            return Play(def, context);
        }

        /// <summary>
        /// 播放指定的 CutsceneDef（可来自 XML DefDatabase，也可来自 C# CutsceneBuilder 动态构建）。
        /// </summary>
        public static bool Play(CutsceneDef def, CutsceneContext context = null)
        {
            if (def == null)
            {
                Log.Warning("[CutsceneFramework] Play called with null CutsceneDef.");
                return false;
            }

            if (Current.ProgramState != ProgramState.Playing || Current.Game == null)
            {
                Log.Warning("[CutsceneFramework] Cannot play cutscene when not in Playing state.");
                return false;
            }

            if (WorldComponent_GravshipController.CutsceneInProgress)
            {
                Log.Warning("[CutsceneFramework] Skipping cutscene start because a vanilla Gravship cutscene is currently in progress.");
                return false;
            }

            Map initialMap = Find.CurrentMap;
            Map targetMap = context?.TargetMap ?? initialMap;
            if (targetMap == null)
            {
                Log.Warning("[CutsceneFramework] Cannot play cutscene because there is no active Map.");
                return false;
            }

            // 如果已有过场正在播放，继承其“进过场之前”的原始玩家镜头与倍速快照，避免连续播放两段过场丢失原始状态
            Vector3 preCamPos;
            float preCamSize;
            TimeSpeed preTimeSpeed;
            bool preWorldRendered;

            if (activeSession != null)
            {
                preCamPos = activeSession.InitialCameraRootPos;
                preCamSize = activeSession.InitialCameraRootSize;
                preTimeSpeed = activeSession.InitialTimeSpeed;
                preWorldRendered = activeSession.WasWorldRendered;
                initialMap = activeSession.InitialMap ?? initialMap;

                CutsceneSession interrupted = activeSession;
                activeSession = null;
                InvokeEndCallbacks(interrupted, CutsceneEndReason.Interrupted);
            }
            else
            {
                preWorldRendered = WorldRendererUtility.WorldSelected;
                preCamPos = CameraDriverBridge.GetCurrentRootPos(Find.CameraDriver);
                preCamSize = CameraDriverBridge.GetCurrentRootSize(Find.CameraDriver);
                preTimeSpeed = Find.TickManager != null ? Find.TickManager.CurTimeSpeed : TimeSpeed.Normal;
            }

            // 若玩家在世界地图界面，自动切回殖民地局部地图渲染
            if (WorldRendererUtility.WorldSelected)
            {
                CameraJumper.TryHideWorld();
            }

            if (Find.CurrentMap != targetMap && Current.Game.Maps.Contains(targetMap))
            {
                Current.Game.CurrentMap = targetMap;
            }

            // 关闭当前已打开的底部主菜单标签页（如建筑菜单、研究树或 ESC 菜单），确保画面彻底纯净
            if (Find.MainTabsRoot != null && Find.MainTabsRoot.OpenTab != null)
            {
                Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
            }

            CutsceneSession session = new CutsceneSession(
                def,
                context,
                targetMap,
                initialMap,
                preCamPos,
                preCamSize,
                preTimeSpeed,
                preWorldRendered);

            activeSession = session;

            if (session.PauseGame && Find.TickManager != null)
            {
                Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            }

            // 立即应用首帧镜头状态，避免出现 1 帧跳变
            session.ApplyCurrentCamera();

            try
            {
                OnCutsceneStarted?.Invoke(session);
            }
            catch (Exception ex)
            {
                Log.Error($"[CutsceneFramework] Exception in OnCutsceneStarted: {ex}");
            }

            return true;
        }

        /// <summary>
        /// 立即结束当前过场动画并按策略恢复游戏倍速、UI 与镜头。
        /// </summary>
        public static void Stop(CutsceneEndReason reason = CutsceneEndReason.Interrupted)
        {
            if (activeSession == null)
            {
                return;
            }

            CutsceneSession ended = activeSession;
            activeSession = null;

            if (Current.ProgramState == ProgramState.Playing && Current.Game != null && reason != CutsceneEndReason.StateInvalidated)
            {
                RestorePostCutsceneState(ended);
            }

            InvokeEndCallbacks(ended, reason);
        }

        /// <summary>
        /// 在当前正在播放的过场动画中立即触发一次额外震屏（供外部 C# 脚本随时调用）。
        /// </summary>
        public static void ShakeCamera(float magnitude = 0.22f, float durationSeconds = 0.45f)
        {
            activeSession?.TriggerShake(magnitude, durationSeconds);
        }

        internal static void UpdateFromCameraDriver()
        {
            if (activeSession == null)
            {
                return;
            }

            if (Current.ProgramState != ProgramState.Playing || Current.Game == null || Find.CurrentMap == null)
            {
                Stop(CutsceneEndReason.StateInvalidated);
                return;
            }

            bool finished = activeSession.TickFrame(RealTime.realDeltaTime);
            if (finished)
            {
                Stop(CutsceneEndReason.Completed);
            }
        }

        internal static void CutsceneOnGUI()
        {
            CutsceneSession session = activeSession;
            if (session == null)
            {
                return;
            }

            Event ev = Event.current;
            if (ev != null)
            {
                // 1. 最高优先级：按下 ESC 直接立即退出过场动画，并吞掉事件防止弹出原版主菜单！
                if (session.AllowEscSkip && ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape)
                {
                    ev.Use();
                    Stop(CutsceneEndReason.CancelledByUser);
                    return;
                }

                // 2. RPG 交互式对话框推进（左键点击 / Space / Enter）
                if (session.IsWaitingForInput)
                {
                    bool advancePressed =
                        (ev.type == EventType.MouseDown && ev.button == 0) ||
                        (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Space || ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter));

                    if (advancePressed)
                    {
                        ev.Use();
                        session.HandleAdvanceInput();
                        if (activeSession == null)
                        {
                            return;
                        }
                    }
                }
            }

            // 3. 绘制过场画面图层（遮罩、宽银幕黑边、无背景字幕、RPG 对话框、ESC 提示）
            if (ev == null || ev.type == EventType.Repaint || ev.type == EventType.Layout)
            {
                session.DrawOnGUI();
            }

            // 4. 屏蔽所有残余的键盘快捷键、滚轮与地图点击事件，确保过场期间不会误点选殖民者或切倍速
            if (ev != null && (ev.type == EventType.KeyDown || ev.type == EventType.KeyUp || ev.type == EventType.MouseDown || ev.type == EventType.MouseUp || ev.type == EventType.MouseDrag || ev.type == EventType.ScrollWheel))
            {
                ev.Use();
            }
        }

        internal static void RaiseCutsceneEvent(CutsceneSession session, string eventId)
        {
            OnCutsceneEvent?.Invoke(session, eventId);
        }

        private static void RestorePostCutsceneState(CutsceneSession session)
        {
            try
            {
                if (session.RestoreCameraOnEnd)
                {
                    if (session.InitialMap != null && Find.CurrentMap != session.InitialMap && Current.Game.Maps.Contains(session.InitialMap))
                    {
                        Current.Game.CurrentMap = session.InitialMap;
                    }

                    if (Find.CameraDriver != null)
                    {
                        CameraDriverBridge.ApplyCutsceneCamera(
                            Find.CameraDriver,
                            session.InitialCameraRootPos,
                            session.InitialCameraRootSize,
                            Vector3.zero);
                    }

                    if (session.WasWorldRendered && Find.World != null)
                    {
                        CameraJumper.TryShowWorld();
                    }
                }

                if (session.RestoreTimeSpeedOnEnd && Find.TickManager != null)
                {
                    Find.TickManager.CurTimeSpeed = session.InitialTimeSpeed;
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[CutsceneFramework] Error restoring post-cutscene state: {ex}");
            }
        }

        private static void InvokeEndCallbacks(CutsceneSession session, CutsceneEndReason reason)
        {
            try
            {
                if (reason == CutsceneEndReason.Completed)
                {
                    session.Context?.OnCompleted?.Invoke();
                }
                else if (reason == CutsceneEndReason.CancelledByUser)
                {
                    session.Context?.OnCancelled?.Invoke();
                }
                session.Context?.OnFinished?.Invoke(reason);
                OnCutsceneEnded?.Invoke(session, reason);
            }
            catch (Exception ex)
            {
                Log.Error($"[CutsceneFramework] Exception in cutscene end callback: {ex}");
            }
        }
    }
}
