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

        /// <summary>当前是否有电影式过场或仅对话叠层正在播放。</summary>
        public static bool IsPlaying => activeSession != null && !activeSession.IsFinished;

        /// <summary>当前是否由电影式过场接管游戏界面和控制权。</summary>
        public static bool IsCinematicPlaying => IsPlaying && !activeSession.IsDialogueOverlay;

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

            int invalidDialogueIndex = def.dialogues?.FindIndex(dialogue => dialogue?.HasInvalidAdvanceTimeout == true) ?? -1;
            if (invalidDialogueIndex >= 0)
            {
                Log.Warning($"[CutsceneFramework] Cannot play '{def.defName}': {CutsceneDef.GetDialogueTimeoutError(invalidDialogueIndex)}");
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

            if (def.StageError() is string error)
            {
                Log.Error($"[CutsceneFramework] {def.defName}: {error}");
                return false;
            }
            bool isOverlay = def.IsOverlayPlayback;
            Map initialMap = Find.CurrentMap;
            Map targetMap = context?.TargetMap ?? initialMap;
            if (!isOverlay && targetMap == null)
            {
                Log.Warning("[CutsceneFramework] Cannot play cutscene because there is no active Map.");
                return false;
            }

            // 连续的电影式过场沿用原始快照。切换播放模式时，先结束原有会话并恢复其状态。
            Vector3 preCamPos;
            float preCamSize;
            TimeSpeed preTimeSpeed;
            bool preWorldRendered;

            if (activeSession != null && !activeSession.IsDialogueOverlay && !isOverlay
                && activeSession.Stage == null && def.scene == null && def.musicTrack.Count == 0)
            {
                preCamPos = activeSession.InitialCameraRootPos;
                preCamSize = activeSession.InitialCameraRootSize;
                preTimeSpeed = activeSession.InitialTimeSpeed;
                preWorldRendered = activeSession.WasWorldRendered;
                initialMap = activeSession.InitialMap ?? initialMap;

                CutsceneSession interrupted = activeSession;
                activeSession = null;
                interrupted.MarkFinished();
                InvokeEndCallbacks(interrupted, CutsceneEndReason.Interrupted);
                if (activeSession != null)
                {
                    return false;
                }
            }
            else
            {
                Stop();
                if (activeSession != null)
                {
                    return false;
                }

                initialMap = Find.CurrentMap;
                targetMap = context?.TargetMap ?? initialMap;
                preWorldRendered = WorldRendererUtility.WorldSelected;
                preCamPos = CameraDriverBridge.GetCurrentRootPos(Find.CameraDriver);
                preCamSize = CameraDriverBridge.GetCurrentRootSize(Find.CameraDriver);
                preTimeSpeed = Find.TickManager != null ? Find.TickManager.CurTimeSpeed : TimeSpeed.Normal;
            }

            CutsceneStage stage = null;
            CutsceneMusic music = null;
            CutsceneSession session;
            try
            {
                if (def.musicTrack.Count > 0) music = new CutsceneMusic(def.musicTrack);
                if (def.scene != null)
                {
                    if (initialMap == null || MapGenerator.mapBeingGenerated != null)
                        throw new InvalidOperationException("Stage requires a loaded source map.");
                    context = context?.CopyForStage() ?? new CutsceneContext();
                    stage = new CutsceneStage(initialMap);
                    stage.Load(def, context);
                    targetMap = stage.Map;
                }
                session = new CutsceneSession(def, context, targetMap, initialMap, preCamPos,
                    preCamSize, preTimeSpeed, preWorldRendered) { Stage = stage, Music = music };
                music?.Update(0);
            }
            catch (Exception e)
            {
                Log.Error($"[CutsceneFramework] Failed to load {def.defName}: {e}");
                CutsceneSession.ReleaseResources(music, stage);
                return false;
            }
            activeSession = session;
            try
            {
                if (!isOverlay)
                {
                    if (WorldRendererUtility.WorldSelected)
                    {
                        CameraJumper.TryHideWorld();
                    }

                    if (Find.CurrentMap != targetMap && Current.Game.Maps.Contains(targetMap))
                    {
                        Current.Game.CurrentMap = targetMap;
                    }

                    if (Find.MainTabsRoot != null && Find.MainTabsRoot.OpenTab != null)
                    {
                        Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
                    }
                }

                if (session.IsDialogueOverlay)
                {
                    ApplyOverlaySpeed(session);
                }
                else
                {
                    if (session.PauseGame && Find.TickManager != null)
                    {
                        Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                    }

                    session.ApplyCurrentCamera();
                }
            }
            catch (Exception e)
            {
                Log.Error($"[CutsceneFramework] Failed to start {def.defName}: {e}");
                if (activeSession == session) Stop();
                return false;
            }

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
            ended.MarkFinished();

            if (Current.ProgramState == ProgramState.Playing && Current.Game != null && reason != CutsceneEndReason.StateInvalidated)
            {
                RestorePostCutsceneState(ended);
            }

            InvokeEndCallbacks(ended, reason);
        }

        /// <summary>
        /// 立即以默认非暂停叠层方式在屏幕顶部播放一条 Ace Combat 风格无线电字幕。
        /// 风格上推荐：敌人用 Red（红色），玩家殖民者用 Blue（蓝色），盟友用 Green（绿色）。
        /// </summary>
        public static bool PlayAceCombatSubtitle(
            string speaker,
            string text,
            AceCombatSubtitleColor color = AceCombatSubtitleColor.Blue,
            float duration = 4f,
            string bracketLeft = "<<",
            string bracketRight = ">>",
            float fadeIn = 0.25f,
            float fadeOut = 0.35f,
            float typewriterCharsPerSec = 0f,
            string soundDefName = null,
            CutsceneContext context = null)
        {
            CutsceneBuilder builder = CutsceneBuilder.CreateAceCombat("RuntimeAceCombatSubtitle")
                .AddAceCombatSubtitle(
                    startTime: 0f,
                    duration: duration,
                    speaker: speaker,
                    text: text,
                    color: color,
                    bracketLeft: bracketLeft,
                    bracketRight: bracketRight,
                    fadeIn: fadeIn,
                    fadeOut: fadeOut,
                    typewriterCharsPerSec: typewriterCharsPerSec);

            if (!string.IsNullOrEmpty(soundDefName))
            {
                builder.AddAudio(0f, soundDefName);
            }

            return builder.Play(context);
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
            if (IsCinematicPlaying)
            {
                UpdateSession(activeSession);
            }
        }

        internal static void UpdateDialogueOverlay()
        {
            CutsceneSession session = activeSession;
            if (session?.IsDialogueOverlay != true)
            {
                return;
            }

            UpdateSession(session);
        }

        private static void UpdateSession(CutsceneSession session)
        {
            if (Current.ProgramState != ProgramState.Playing || Current.Game == null
                || (!session.IsDialogueOverlay && Find.CurrentMap == null))
            {
                Stop(CutsceneEndReason.StateInvalidated);
                return;
            }

            if (session.AppliedOverlaySpeed.HasValue && Find.TickManager?.CurTimeSpeed != session.AppliedOverlaySpeed)
            {
                session.AppliedOverlaySpeed = null;
            }

            try
            {
                if (session.TickFrame(RealTime.realDeltaTime) && activeSession == session)
                    Stop(CutsceneEndReason.Completed);
            }
            catch (Exception e)
            {
                Log.Error($"[CutsceneFramework] Playback failed: {e}");
                if (activeSession == session) Stop();
            }
        }

        internal static bool TryHandleDialogueOverlayEsc()
        {
            return activeSession?.IsDialogueOverlay == true && Event.current is Event ev && TryHandleEsc(activeSession, ev);
        }

        internal static void HandleDialogueOverlayInput()
        {
            CutsceneSession session = activeSession;
            if (session?.IsDialogueOverlay != true)
            {
                return;
            }

            Event ev = Event.current;
            if (ev == null || TryHandleEsc(session, ev))
            {
                return;
            }

            if (ev.type == EventType.MouseDown && ev.button == 0 && session.CanAdvanceFromOverlayClick(ev.mousePosition))
            {
                ev.Use();
                session.HandleAdvanceInput();
            }
        }

        internal static void DrawDialogueOverlay()
        {
            if (activeSession?.IsDialogueOverlay == true && Event.current?.type == EventType.Repaint)
            {
                Color previousColor = GUI.color;
                GUI.color = Color.white;
                try
                {
                    activeSession.DrawOnGUI();
                }
                finally
                {
                    GUI.color = previousColor;
                }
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
                if (TryHandleEsc(session, ev))
                {
                    return;
                }

                // 2. RPG 交互式对话框推进（左键点击 / Space / Enter）
                if (session.CanAdvanceDialogue)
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

        private static bool TryHandleEsc(CutsceneSession session, Event ev)
        {
            if (!session.AllowEscSkip || ev.type != EventType.KeyDown || ev.keyCode != KeyCode.Escape)
            {
                return false;
            }

            ev.Use();
            Stop(CutsceneEndReason.CancelledByUser);
            return true;
        }

        internal static void RaiseCutsceneEvent(CutsceneSession session, string eventId)
        {
            OnCutsceneEvent?.Invoke(session, eventId);
        }

        private static void ApplyOverlaySpeed(CutsceneSession session)
        {
            TickManager tickManager = Find.TickManager;
            if (tickManager == null)
            {
                return;
            }

            DialogueOverlaySpeed speed = session.Def.dialogueOverlaySpeed;
            if (speed == DialogueOverlaySpeed.UseModSetting)
            {
                // Ace Combat 风格顶部字幕默认不暂停游戏，保持当前游戏速度直接叠层显示
                speed = session.IsAceCombatOverlay
                    ? DialogueOverlaySpeed.KeepCurrent
                    : CutsceneFrameworkMod.Settings.dialogueOverlaySpeed;
            }

            switch (speed)
            {
                case DialogueOverlaySpeed.Normal:
                    tickManager.CurTimeSpeed = TimeSpeed.Normal;
                    break;
                case DialogueOverlaySpeed.Pause:
                    tickManager.Pause();
                    break;
                default:
                    return;
            }

            if (tickManager.CurTimeSpeed != session.InitialTimeSpeed)
            {
                session.AppliedOverlaySpeed = tickManager.CurTimeSpeed;
            }
        }

        private static void RestorePostCutsceneState(CutsceneSession session)
        {
            try
            {
                if (session.Stage != null || session.RestoreCameraOnEnd)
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

                TickManager tickManager = Find.TickManager;
                if ((session.Stage != null || session.RestoreTimeSpeedOnEnd) && tickManager != null
                    && (!session.IsDialogueOverlay || session.AppliedOverlaySpeed == tickManager.CurTimeSpeed))
                {
                    tickManager.CurTimeSpeed = session.InitialTimeSpeed;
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
