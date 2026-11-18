using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace CutsceneFramework
{
    /// <summary>
    /// 单次过场动画运行时会话：
    /// 管理时间轴推进、暂停态镜头插值、暂停态震屏、无背景字幕淡入淡出、RPG 对话框交互推进与打字机状态。
    /// </summary>
    public sealed class CutsceneSession
    {
        private sealed class DialogueRuntimeState
        {
            public CutsceneDialogue Def;
            public string FormattedText;
            public string ResolvedSpeaker;
            public Pawn SpeakerPawn;
            public Texture2D CustomPortrait;
            public int TotalVisibleChars;
            public float ActiveElapsed;
            public int LastTickedCharCount;
            public SoundDef CachedTickSound;
            public bool Started;
            public bool TypewriterCompleted;
            public bool Dismissed;
        }

        public CutsceneDef Def { get; }
        public CutsceneContext Context { get; }
        public Map TargetMap { get; }

        public Vector3 InitialCameraRootPos { get; }
        public float InitialCameraRootSize { get; }
        public Map InitialMap { get; }
        public TimeSpeed InitialTimeSpeed { get; }
        public bool WasWorldRendered { get; }

        public float CurrentTime { get; private set; }
        public float RealElapsedTime { get; private set; }
        public float TotalDuration { get; }
        public bool IsFinished { get; private set; }

        private readonly CameraTrackEvaluator cameraEvaluator;
        private readonly List<DialogueRuntimeState> dialogueStates = new List<DialogueRuntimeState>();
        private readonly HashSet<int> firedEventIndices = new HashSet<int>();

        private DialogueRuntimeState currentInteractiveDialogue;
        private float activeShakeMagnitude;
        private float activeShakeRemaining;

        public bool PauseGame => Def.pauseGame;
        public bool HideMotes => Def.hideMotes;
        public bool AllowEscSkip => Context?.AllowEscSkipOverride ?? Def.allowEscSkip;
        public bool RestoreCameraOnEnd => Context?.RestoreCameraOverride ?? Def.restoreCameraOnEnd;
        public bool RestoreTimeSpeedOnEnd => Context?.RestoreTimeSpeedOverride ?? Def.restoreTimeSpeedOnEnd;
        public bool IsWaitingForInput => currentInteractiveDialogue != null && !currentInteractiveDialogue.Dismissed;

        public CutsceneSession(
            CutsceneDef def,
            CutsceneContext context,
            Map targetMap,
            Map initialMap,
            Vector3 initialCamPos,
            float initialCamSize,
            TimeSpeed initialTimeSpeed,
            bool wasWorldRendered)
        {
            Def = def ?? throw new ArgumentNullException(nameof(def));
            Context = context ?? new CutsceneContext();
            TargetMap = targetMap;
            InitialMap = initialMap;
            InitialCameraRootPos = initialCamPos;
            InitialCameraRootSize = initialCamSize;
            InitialTimeSpeed = initialTimeSpeed;
            WasWorldRendered = wasWorldRendered;

            cameraEvaluator = new CameraTrackEvaluator(
                def.trajectoryMode,
                def.cameraTrack,
                initialCamPos,
                initialCamSize,
                def.blackouts);

            TotalDuration = def.ComputeAutoDuration(cameraEvaluator.TrackEndTime);
            PrepareDialogues();
        }

        private void PrepareDialogues()
        {
            if (Def.dialogues == null)
            {
                return;
            }

            for (int i = 0; i < Def.dialogues.Count; i++)
            {
                CutsceneDialogue dlg = Def.dialogues[i];
                if (dlg == null)
                {
                    continue;
                }

                string formatted = Context.FormatText(dlg.text ?? string.Empty);
                Context.TryGetSpeakerPawn(dlg.speakerKey, out Pawn speakerPawn);
                Context.TryGetSpeakerPortrait(dlg.speakerKey, out Texture2D customPortrait);

                string speakerName = !string.IsNullOrEmpty(dlg.speaker)
                    ? Context.FormatText(dlg.speaker)
                    : (Context.TryGetSpeakerName(dlg.speakerKey, out string ctxName) ? ctxName : null);

                SoundDef tickSound = null;
                if (!string.IsNullOrEmpty(dlg.tickSoundDefName))
                {
                    tickSound = DefDatabase<SoundDef>.GetNamedSilentFail(dlg.tickSoundDefName);
                }

                dialogueStates.Add(new DialogueRuntimeState
                {
                    Def = dlg,
                    FormattedText = formatted,
                    ResolvedSpeaker = speakerName,
                    SpeakerPawn = speakerPawn,
                    CustomPortrait = customPortrait,
                    TotalVisibleChars = RichTextTypewriter.CountVisibleCharacters(formatted),
                    CachedTickSound = tickSound
                });
            }
        }

        /// <summary>
        /// 每帧推进时间轴并更新镜头与事件。返回 true 表示演出已自然播完。
        /// </summary>
        public bool TickFrame(float unscaledDeltaTime)
        {
            if (IsFinished)
            {
                return true;
            }

            float dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.1f);
            RealElapsedTime += dt;

            // 更新震屏衰减（使用真实帧时间，不受游戏暂停影响）
            if (activeShakeRemaining > 0f)
            {
                activeShakeRemaining -= dt;
                if (activeShakeRemaining <= 0f)
                {
                    activeShakeRemaining = 0f;
                    activeShakeMagnitude = 0f;
                }
            }

            // 检查并驱动当前交互式 RPG 对话框
            RefreshInteractiveDialogueGate(dt);

            if (!IsWaitingForInput)
            {
                float nextTime = CurrentTime + dt;

                // 检查在 [CurrentTime, nextTime] 区间内是否有需要暂停时间轴的交互式对话框闸门
                float clampedNextTime = ClampToNextDialogueGate(CurrentTime, nextTime, out DialogueRuntimeState hitGate);
                CurrentTime = clampedNextTime;

                ProcessEventsUpTo(CurrentTime);

                if (hitGate != null)
                {
                    ActivateDialogue(hitGate);
                }

                UpdateTimedDialogues(dt);

                if (!IsWaitingForInput && CurrentTime >= TotalDuration && !HasPendingUndismissedInteractiveDialogues())
                {
                    IsFinished = true;
                }
            }
            else
            {
                // 即使时间轴停在交互闸门处，当前时刻之前的事件也确保已触发
                ProcessEventsUpTo(CurrentTime);
            }

            // 驱动镜头
            ApplyCurrentCamera();

            return IsFinished;
        }

        public void ApplyCurrentCamera()
        {
            CameraDriver driver = Find.CameraDriver;
            if (driver == null || Find.CurrentMap == null)
            {
                return;
            }

            cameraEvaluator.Evaluate(CurrentTime, TargetMap ?? Find.CurrentMap, Context, out Vector3 targetPos, out float targetSize);

            Vector3 shakeOffset = Vector3.zero;
            if (activeShakeMagnitude > 0.0001f)
            {
                float screenShakePref = Prefs.ScreenShakeIntensity;
                float damp = Mathf.Clamp01(activeShakeRemaining / 0.25f);
                float mag = activeShakeMagnitude * damp * Mathf.Max(0.25f, screenShakePref);
                shakeOffset = new Vector3(
                    Mathf.Sin(RealElapsedTime * 34f) * mag,
                    0f,
                    Mathf.Cos(RealElapsedTime * 39f) * mag);
            }

            CameraDriverBridge.ApplyCutsceneCamera(driver, targetPos, targetSize, shakeOffset);
        }

        /// <summary>
        /// 处理玩家左键点击 / 空格 / 回车：若正在打字则瞬间补全整句；若已显示完整则推进到下一句/恢复时间轴。
        /// </summary>
        public bool HandleAdvanceInput()
        {
            if (currentInteractiveDialogue == null || currentInteractiveDialogue.Dismissed)
            {
                return false;
            }

            if (!currentInteractiveDialogue.TypewriterCompleted)
            {
                currentInteractiveDialogue.TypewriterCompleted = true;
                currentInteractiveDialogue.ActiveElapsed = 9999f;
                return true;
            }

            currentInteractiveDialogue.Dismissed = true;
            currentInteractiveDialogue = null;

            // 若同一时间点紧接着下一条交互式对话，立即无缝激活下一条，避免一帧闪烁
            DialogueRuntimeState immediateNext = FindImmediateInteractiveDialogueAt(CurrentTime);
            if (immediateNext != null)
            {
                ActivateDialogue(immediateNext);
            }
            return true;
        }

        public void DrawOnGUI()
        {
            Map map = TargetMap ?? Find.CurrentMap;

            // 1. 世界层黑屏与渐变遮罩（coverOverlays == false：遮盖地图画面，但允许在其上方绘制无背景字幕或 RPG 对话框）
            Color underOverlayFade = EvaluateCurtainColor(CurrentTime, coverOverlays: false);
            if (underOverlayFade.a > 0.001f)
            {
                CutsceneOverlayRenderer.DrawScreenFade(underOverlayFade);
            }

            // 2. 上下电影宽银幕黑边
            float timeRemaining = Mathf.Max(0f, TotalDuration - CurrentTime);
            float letterboxH = CutsceneOverlayRenderer.DrawLetterbox(Def, RealElapsedTime, timeRemaining, IsWaitingForInput);

            // 3. 电影式无背景字幕轨道（可在黑屏之上清晰浮现幕间字幕）
            DrawActiveSubtitles(letterboxH, map);

            // 4. RPG 式对话框轨道（可在黑屏之上弹出旁白或黑暗对话）
            DrawActiveDialogues(letterboxH, map);

            // 5. 顶层全局黑屏/渐变遮罩（coverOverlays == true：连同字幕与 RPG 对话框一并遮盖）
            Color overOverlayFade = EvaluateCurtainColor(CurrentTime, coverOverlays: true);
            if (overOverlayFade.a > 0.001f)
            {
                CutsceneOverlayRenderer.DrawScreenFade(overOverlayFade);
            }

            // 6. 右上角淡雅 ESC 跳过提示
            CutsceneOverlayRenderer.DrawEscSkipHint(Def, RealElapsedTime, letterboxH);
        }

        private void RefreshInteractiveDialogueGate(float dt)
        {
            if (currentInteractiveDialogue != null && !currentInteractiveDialogue.Dismissed)
            {
                AdvanceDialogueTypewriter(currentInteractiveDialogue, dt);
                return;
            }

            // 检查在 CurrentTime 处是否已有开始显示但尚未到达闸门暂停点的交互对话（如 walk-and-talk duration > 0）
            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (!st.Def.waitForInput || st.Dismissed)
                {
                    continue;
                }
                if (CurrentTime >= st.Def.startTime)
                {
                    if (!st.Started)
                    {
                        st.Started = true;
                        if (st.Def.typewriterCharsPerSec <= 0f || st.TotalVisibleChars == 0)
                        {
                            st.TypewriterCompleted = true;
                        }
                    }
                    AdvanceDialogueTypewriter(st, dt);

                    float gateTime = st.Def.startTime + Mathf.Max(0f, st.Def.duration);
                    if (CurrentTime >= gateTime - 0.0001f)
                    {
                        currentInteractiveDialogue = st;
                        return;
                    }
                }
            }
        }

        private float ClampToNextDialogueGate(float fromTime, float toTime, out DialogueRuntimeState triggeredGate)
        {
            triggeredGate = null;
            float earliestGate = toTime;

            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (!st.Def.waitForInput || st.Dismissed)
                {
                    continue;
                }

                float gateTime = st.Def.startTime + Mathf.Max(0f, st.Def.duration);
                if (gateTime < fromTime - 0.0001f)
                {
                    continue;
                }

                // 寻找时间最早的闸门；若同一时刻存在多句对话，保持定义列表先后顺序
                if (triggeredGate == null ? gateTime <= earliestGate : gateTime < earliestGate - 0.0001f)
                {
                    earliestGate = gateTime;
                    triggeredGate = st;
                }
            }

            return earliestGate;
        }

        private DialogueRuntimeState FindImmediateInteractiveDialogueAt(float time)
        {
            DialogueRuntimeState candidate = null;
            float candidateGate = float.MaxValue;

            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (!st.Def.waitForInput || st.Dismissed)
                {
                    continue;
                }
                float gateTime = st.Def.startTime + Mathf.Max(0f, st.Def.duration);
                if (gateTime <= time + 0.0005f && gateTime < candidateGate - 0.0001f)
                {
                    candidateGate = gateTime;
                    candidate = st;
                }
            }
            return candidate;
        }

        private bool HasPendingUndismissedInteractiveDialogues()
        {
            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (st.Def.waitForInput && !st.Dismissed && st.Def.startTime <= TotalDuration + 0.001f)
                {
                    return true;
                }
            }
            return false;
        }

        private void ActivateDialogue(DialogueRuntimeState st)
        {
            st.Started = true;
            if (st.Def.typewriterCharsPerSec <= 0f || st.TotalVisibleChars == 0)
            {
                st.TypewriterCompleted = true;
            }
            currentInteractiveDialogue = st;
        }

        private void UpdateTimedDialogues(float dt)
        {
            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (st.Def.waitForInput || st.Dismissed)
                {
                    continue;
                }

                float end = st.Def.startTime + st.Def.EffectiveAutoDuration;
                if (CurrentTime >= st.Def.startTime && CurrentTime <= end)
                {
                    st.Started = true;
                    AdvanceDialogueTypewriter(st, dt);
                }
                else if (CurrentTime > end)
                {
                    st.Dismissed = true;
                }
            }
        }

        private static void AdvanceDialogueTypewriter(DialogueRuntimeState st, float dt)
        {
            st.ActiveElapsed += dt;
            float speed = st.Def.typewriterCharsPerSec * CutsceneFrameworkMod.Settings.typewriterSpeedMultiplier;
            if (speed <= 0f || st.TotalVisibleChars <= 0)
            {
                st.TypewriterCompleted = true;
                return;
            }

            int visibleNow = Mathf.FloorToInt(st.ActiveElapsed * speed);
            if (visibleNow >= st.TotalVisibleChars)
            {
                st.TypewriterCompleted = true;
                visibleNow = st.TotalVisibleChars;
            }

            if (st.CachedTickSound != null && visibleNow > st.LastTickedCharCount && visibleNow % 2 == 1)
            {
                st.LastTickedCharCount = visibleNow;
                st.CachedTickSound.PlayOneShotOnCamera();
            }
        }

        private void ProcessEventsUpTo(float time)
        {
            if (Def.events == null)
            {
                return;
            }

            for (int i = 0; i < Def.events.Count; i++)
            {
                if (firedEventIndices.Contains(i))
                {
                    continue;
                }
                CutsceneEventMarker ev = Def.events[i];
                if (ev == null || time < ev.time)
                {
                    continue;
                }

                firedEventIndices.Add(i);

                if (ev.shakeMagnitude > 0f)
                {
                    TriggerShake(ev.shakeMagnitude, Mathf.Max(0.1f, ev.shakeDuration));
                }

                if (!string.IsNullOrEmpty(ev.soundDefName))
                {
                    SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail(ev.soundDefName);
                    sound?.PlayOneShotOnCamera();
                }

                if (!string.IsNullOrEmpty(ev.eventId))
                {
                    try
                    {
                        Context?.OnEvent?.Invoke(ev.eventId, Context);
                        CutsceneManager.RaiseCutsceneEvent(this, ev.eventId);
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"[CutsceneFramework] Exception in event handler '{ev.eventId}': {ex}");
                    }
                }
            }
        }

        public void TriggerShake(float magnitude, float durationSeconds)
        {
            if (magnitude <= 0f || durationSeconds <= 0f)
            {
                return;
            }
            activeShakeMagnitude = Mathf.Max(activeShakeMagnitude, magnitude);
            activeShakeRemaining = Mathf.Max(activeShakeRemaining, durationSeconds);
        }

        private Color EvaluateCurtainColor(float time, bool coverOverlays)
        {
            Color composited = Color.clear;

            if (Def.blackouts != null)
            {
                for (int i = 0; i < Def.blackouts.Count; i++)
                {
                    CutsceneBlackout bo = Def.blackouts[i];
                    if (bo == null || bo.coverOverlays != coverOverlays)
                    {
                        continue;
                    }
                    Color c = bo.EvaluateColor(time);
                    if (c.a > 0.0001f)
                    {
                        composited = CompositeSourceOver(composited, c);
                    }
                }
            }

            if (Def.screenFades != null)
            {
                for (int i = 0; i < Def.screenFades.Count; i++)
                {
                    CutsceneScreenFade fade = Def.screenFades[i];
                    if (fade == null || fade.coverOverlays != coverOverlays || time < fade.startTime)
                    {
                        continue;
                    }

                    float dur = Mathf.Max(0f, fade.duration);
                    float fadeEnd = fade.startTime + dur;
                    float holdEnd = fadeEnd + Mathf.Max(0f, fade.holdDuration);
                    if (time > holdEnd)
                    {
                        continue;
                    }

                    Color c;
                    if (time >= fadeEnd || dur <= 0.0001f)
                    {
                        c = fade.toColor;
                    }
                    else
                    {
                        float t = (time - fade.startTime) / dur;
                        float eased = CutsceneEasingUtility.Evaluate(fade.easing, t);
                        c = Color.Lerp(fade.fromColor, fade.toColor, eased);
                    }

                    if (c.a > 0.0001f)
                    {
                        composited = CompositeSourceOver(composited, c);
                    }
                }
            }

            return composited;
        }

        private static Color CompositeSourceOver(Color dst, Color src)
        {
            float srcA = Mathf.Clamp01(src.a);
            float dstA = Mathf.Clamp01(dst.a);
            float outA = srcA + dstA * (1f - srcA);
            if (outA <= 0.0001f)
            {
                return Color.clear;
            }
            float r = (src.r * srcA + dst.r * dstA * (1f - srcA)) / outA;
            float g = (src.g * srcA + dst.g * dstA * (1f - srcA)) / outA;
            float b = (src.b * srcA + dst.b * dstA * (1f - srcA)) / outA;
            return new Color(r, g, b, outA);
        }

        private void DrawActiveSubtitles(float letterboxH, Map map)
        {
            if (Def.subtitles == null)
            {
                return;
            }

            for (int i = 0; i < Def.subtitles.Count; i++)
            {
                CutsceneSubtitle sub = Def.subtitles[i];
                if (sub == null || string.IsNullOrEmpty(sub.text))
                {
                    continue;
                }

                float end = sub.startTime + Mathf.Max(0f, sub.duration);
                if (CurrentTime < sub.startTime || CurrentTime > end)
                {
                    continue;
                }

                float elapsed = CurrentTime - sub.startTime;
                float remain = end - CurrentTime;
                float fadeInAlpha = sub.fadeIn > 0.001f ? Mathf.Clamp01(elapsed / sub.fadeIn) : 1f;
                float fadeOutAlpha = sub.fadeOut > 0.001f ? Mathf.Clamp01(remain / sub.fadeOut) : 1f;
                float alpha = Mathf.Min(fadeInAlpha, fadeOutAlpha);

                string fullMain = Context.FormatText(sub.text);
                string shownMain = fullMain;
                float speed = sub.typewriterCharsPerSec * CutsceneFrameworkMod.Settings.typewriterSpeedMultiplier;
                if (speed > 0f)
                {
                    int chars = Mathf.FloorToInt(elapsed * speed);
                    shownMain = RichTextTypewriter.SubstringVisible(fullMain, chars, out _);
                }

                string subLine = !string.IsNullOrEmpty(sub.subText) ? Context.FormatText(sub.subText) : null;

                CutsceneOverlayRenderer.DrawSubtitle(
                    sub,
                    shownMain,
                    fullMain,
                    subLine,
                    alpha,
                    letterboxH,
                    map,
                    Context,
                    InitialCameraRootPos);
            }
        }

        private void DrawActiveDialogues(float letterboxH, Map map)
        {
            // 1. 先绘制非阻塞自动计时的 RPG 文本框
            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (st.Def.waitForInput || st.Dismissed || !st.Started)
                {
                    continue;
                }

                float end = st.Def.startTime + st.Def.EffectiveAutoDuration;
                if (CurrentTime < st.Def.startTime || CurrentTime > end)
                {
                    continue;
                }

                float inAlpha = Mathf.Clamp01((CurrentTime - st.Def.startTime) / 0.18f);
                float outAlpha = Mathf.Clamp01((end - CurrentTime) / 0.22f);
                float alpha = Mathf.Min(inAlpha, outAlpha);

                string shown = GetVisibleDialogueText(st);
                CutsceneOverlayRenderer.DrawRpgDialogue(
                    st.Def,
                    shown,
                    st.FormattedText,
                    st.ResolvedSpeaker,
                    st.SpeakerPawn,
                    st.CustomPortrait,
                    alpha,
                    showContinuePrompt: false,
                    letterboxH,
                    map,
                    Context,
                    InitialCameraRootPos);
            }

            // 2. 绘制当前正在展示或等待点击推进的交互式 RPG 文本框
            DialogueRuntimeState activeInteractive = currentInteractiveDialogue;
            if (activeInteractive == null)
            {
                // 检查 walk-and-talk（已到达 startTime 但尚未到达 gateTime 暂停点的交互式对话）
                for (int i = 0; i < dialogueStates.Count; i++)
                {
                    DialogueRuntimeState st = dialogueStates[i];
                    if (st.Def.waitForInput && !st.Dismissed && st.Started && CurrentTime >= st.Def.startTime)
                    {
                        activeInteractive = st;
                        break;
                    }
                }
            }

            if (activeInteractive != null && !activeInteractive.Dismissed)
            {
                float alpha = Mathf.Clamp01(activeInteractive.ActiveElapsed / 0.16f);
                if (alpha < 0.15f)
                {
                    alpha = 0.15f;
                }
                string shown = GetVisibleDialogueText(activeInteractive);
                bool showPrompt = activeInteractive == currentInteractiveDialogue && activeInteractive.TypewriterCompleted;

                CutsceneOverlayRenderer.DrawRpgDialogue(
                    activeInteractive.Def,
                    shown,
                    activeInteractive.FormattedText,
                    activeInteractive.ResolvedSpeaker,
                    activeInteractive.SpeakerPawn,
                    activeInteractive.CustomPortrait,
                    alpha,
                    showPrompt,
                    letterboxH,
                    map,
                    Context,
                    InitialCameraRootPos);
            }
        }

        private static string GetVisibleDialogueText(DialogueRuntimeState st)
        {
            if (st.TypewriterCompleted)
            {
                return st.FormattedText;
            }
            float speed = st.Def.typewriterCharsPerSec * CutsceneFrameworkMod.Settings.typewriterSpeedMultiplier;
            if (speed <= 0f)
            {
                return st.FormattedText;
            }
            int visibleChars = Mathf.FloorToInt(st.ActiveElapsed * speed);
            return RichTextTypewriter.SubstringVisible(st.FormattedText, visibleChars, out _);
        }
    }
}
