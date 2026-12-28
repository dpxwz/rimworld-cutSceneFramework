using System;
using System.Collections.Generic;
using System.Linq;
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
        private const float TypewriterTickInterval = 0.045f;

        private sealed class SubtitleRuntimeState
        {
            public CutsceneSubtitle Def;
            public CutsceneSubtitleStyle EffectiveStyle;
            public SoundDef TickSound;
            public string ResolvedSpeaker;
            public string MainText;
            public string SecondaryText;
            public int TotalVisibleChars;
            public int VisibleChars;
            public float Alpha;
        }

        private sealed class DialogueRuntimeState
        {
            public CutsceneDialogue Def;
            public string FormattedText;
            public string ResolvedSpeaker;
            public Pawn SpeakerPawn;
            public Texture2D CustomPortrait;
            public int TotalVisibleChars;
            public float ActiveElapsed;
            public float WaitElapsed;
            public int VisibleChars;
            public int LastVisibleChars;
            public SoundDef TickSound;
            public bool Started;
            public bool TypewriterCompleted => VisibleChars >= TotalVisibleChars;
            public bool Dismissed;
        }

        public CutsceneDef Def { get; }
        public CutsceneContext Context { get; }
        internal CutsceneStage Stage { get; set; }
        internal CutsceneMusic Music { get; set; }
        public Map TargetMap { get; }
        public bool IsDialogueOverlay { get; }
        public bool IsAceCombatOverlay { get; }

        public Vector3 InitialCameraRootPos { get; }
        public float InitialCameraRootSize { get; }
        public Map InitialMap { get; }
        public TimeSpeed InitialTimeSpeed { get; }
        public bool WasWorldRendered { get; }

        public float CurrentTime { get; private set; }
        public float RealElapsedTime { get; private set; }
        public float TotalDuration { get; }
        public bool IsFinished { get; private set; }

        private readonly bool independentDialogueTimeline;
        private readonly float presentationEndTime;
        private readonly float dialogueEndTime;
        private readonly CameraTrackEvaluator cameraEvaluator;
        private readonly CutsceneAudioCue[] audioCues;
        private readonly List<SubtitleRuntimeState> subtitleStates = new List<SubtitleRuntimeState>();
        private readonly List<DialogueRuntimeState> dialogueStates = new List<DialogueRuntimeState>();
        private readonly HashSet<int> firedEventIndices = new HashSet<int>();

        private DialogueRuntimeState currentInteractiveDialogue;
        private DialogueRuntimeState clickableDialogue;
        private Rect clickableDialogueRect;
        private float dialogueTime;
        private float activeShakeMagnitude;
        private float activeShakeRemaining;
        private float nextTypewriterTickTime;
        private int nextAudioCueIndex;

        public bool PauseGame => !IsDialogueOverlay && (Stage != null || Def.pauseGame);
        public bool HideMotes => !IsDialogueOverlay && Def.hideMotes;
        public bool AllowEscSkip => (IsDialogueOverlay && !IsAceCombatOverlay) || (Context.AllowEscSkipOverride ?? Def.allowEscSkip);
        public bool RestoreCameraOnEnd => !IsDialogueOverlay && (Context.RestoreCameraOverride ?? Def.restoreCameraOnEnd);
        public bool RestoreTimeSpeedOnEnd => Context?.RestoreTimeSpeedOverride ?? Def.restoreTimeSpeedOnEnd;
        /// <summary>对话时间轴是否暂停等待手动或超时推进。</summary>
        public bool IsWaitingForInput => currentInteractiveDialogue != null && !currentInteractiveDialogue.Dismissed;
        internal bool CanAdvanceDialogue => IsWaitingForInput && currentInteractiveDialogue.Def.allowInteraction;
        internal TimeSpeed? AppliedOverlaySpeed { get; set; }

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
            IsDialogueOverlay = def.IsOverlayPlayback;
            IsAceCombatOverlay = def.IsAceCombatOverlay;
            independentDialogueTimeline = def.independentDialogueTimeline;
            InitialMap = initialMap;
            InitialCameraRootPos = initialCamPos;
            InitialCameraRootSize = initialCamSize;
            InitialTimeSpeed = initialTimeSpeed;
            WasWorldRendered = wasWorldRendered;

            if (!IsDialogueOverlay)
            {
                cameraEvaluator = new CameraTrackEvaluator(
                    def.trajectoryMode,
                    def.cameraTrack,
                    def.scene == null ? initialCamPos : targetMap.Center.ToVector3Shifted(),
                    initialCamSize,
                    def.blackouts);
            }

            float cameraTrackEndTime = cameraEvaluator?.TrackEndTime ?? 0f;
            TotalDuration = def.ComputeAutoDuration(cameraTrackEndTime);
            presentationEndTime = independentDialogueTimeline && def.totalDuration <= 0f
                ? Mathf.Max(0.1f, def.ComputePresentationDuration(cameraTrackEndTime))
                : TotalDuration;
            dialogueEndTime = independentDialogueTimeline
                ? Mathf.Min(TotalDuration, def.ComputeDialogueDuration())
                : TotalDuration;
            audioCues = def.audioTrack?
                .Where(cue => cue?.IsValid == true && cue.time <= TotalDuration)
                .OrderBy(cue => cue.time)
                .ToArray() ?? Array.Empty<CutsceneAudioCue>();
            PrepareSubtitles();
            PrepareDialogues();
        }

        private void PrepareSubtitles()
        {
            if (Def.subtitles == null)
            {
                return;
            }

            foreach (CutsceneSubtitle sub in Def.subtitles)
            {
                if (sub != null)
                {
                    subtitleStates.Add(new SubtitleRuntimeState
                    {
                        Def = sub,
                        EffectiveStyle = Def.ResolveSubtitleStyle(sub),
                        TickSound = CutsceneSounds.Resolve(sub.tickSoundDefName)
                    });
                }
            }
            UpdateActiveSubtitles(playSound: false);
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
                if (dlg == null || (independentDialogueTimeline && dlg.startTime > TotalDuration))
                {
                    continue;
                }

                string formatted = Context.FormatText(dlg.text ?? string.Empty);
                Context.TryGetSpeakerPawn(dlg.speakerKey, out Pawn speakerPawn);
                Context.TryGetSpeakerPortrait(dlg.speakerKey, out Texture2D customPortrait);

                string speakerName = !string.IsNullOrEmpty(dlg.speaker)
                    ? Context.FormatText(dlg.speaker)
                    : (Context.TryGetSpeakerName(dlg.speakerKey, out string ctxName) ? ctxName : null);

                int totalVisibleChars = RichTextTypewriter.CountVisibleCharacters(formatted);
                dialogueStates.Add(new DialogueRuntimeState
                {
                    Def = dlg,
                    FormattedText = formatted,
                    ResolvedSpeaker = speakerName,
                    SpeakerPawn = speakerPawn,
                    CustomPortrait = customPortrait,
                    TotalVisibleChars = totalVisibleChars,
                    VisibleChars = dlg.typewriterCharsPerSec > 0f ? 0 : totalVisibleChars,
                    TickSound = CutsceneSounds.Resolve(dlg.tickSoundDefName)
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
            RefreshInteractiveDialogueGate(dt, unscaledDeltaTime);

            bool advanceDialogue = !IsWaitingForInput;
            DialogueRuntimeState hitGate = null;
            if (advanceDialogue)
            {
                dialogueTime = ClampToNextDialogueGate(dialogueTime, dialogueTime + dt, out hitGate);
            }

            CurrentTime = independentDialogueTimeline
                ? Mathf.Min(presentationEndTime, CurrentTime + dt)
                : dialogueTime;
            Stage?.Update(CurrentTime, Context);
            Music?.Update(CurrentTime);
            ProcessEventsUpTo(CurrentTime);
            if (IsFinished)
            {
                return true;
            }

            PlayAudioUpTo(CurrentTime);

            if (advanceDialogue)
            {
                if (hitGate != null)
                {
                    ActivateDialogue(hitGate);
                }

                UpdateTimedDialogues(dt);
            }

            if (!IsWaitingForInput && CurrentTime >= presentationEndTime && dialogueTime >= dialogueEndTime
                && !HasPendingUndismissedInteractiveDialogues())
            {
                IsFinished = true;
            }
            else
            {
                UpdateDialogueSounds();
                UpdateActiveSubtitles(playSound: true);
            }
            ApplyCurrentCamera();
            return IsFinished;
        }

        internal void MarkFinished()
        {
            IsFinished = true;
            ReleaseResources(Music, Stage);
        }

        internal static void ReleaseResources(CutsceneMusic music, CutsceneStage stage)
        {
            try { music?.Dispose(); }
            catch (Exception e) { Log.Error($"[CutsceneFramework] Music cleanup failed: {e}"); }
            try { stage?.Dispose(); }
            catch (Exception e) { Log.Error($"[CutsceneFramework] Stage cleanup failed: {e}"); }
        }

        public void ApplyCurrentCamera()
        {
            if (cameraEvaluator == null)
            {
                return;
            }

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
            if (!CanAdvanceDialogue)
            {
                return false;
            }

            if (!currentInteractiveDialogue.TypewriterCompleted)
            {
                currentInteractiveDialogue.VisibleChars = currentInteractiveDialogue.TotalVisibleChars;
                currentInteractiveDialogue.LastVisibleChars = currentInteractiveDialogue.VisibleChars;
                currentInteractiveDialogue.ActiveElapsed = Mathf.Max(currentInteractiveDialogue.ActiveElapsed, 0.16f);
                return true;
            }

            DismissInteractiveDialogue();
            return true;
        }

        private void DismissInteractiveDialogue()
        {
            currentInteractiveDialogue.Dismissed = true;
            currentInteractiveDialogue = null;
            // 若同一时间点紧接着下一条交互式对话，立即无缝激活下一条，避免一帧闪烁
            DialogueRuntimeState immediateNext = FindImmediateInteractiveDialogueAt(dialogueTime);
            if (immediateNext != null)
            {
                ActivateDialogue(immediateNext);
            }
        }

        internal bool CanAdvanceFromOverlayClick(Vector2 mousePosition)
        {
            return CanAdvanceDialogue && clickableDialogue == currentInteractiveDialogue
                && clickableDialogueRect.Contains(mousePosition);
        }

        public void DrawOnGUI()
        {
            Map map = TargetMap ?? Find.CurrentMap;
            float letterboxH = 0f;

            if (!IsDialogueOverlay)
            {
                CutsceneOverlayRenderer.DrawScreenFade(EvaluateCurtainColor(CurrentTime, coverOverlays: false));
                float timeRemaining = Mathf.Max(presentationEndTime - CurrentTime, dialogueEndTime - dialogueTime);
                letterboxH = CutsceneOverlayRenderer.DrawLetterbox(Def, RealElapsedTime, timeRemaining, IsWaitingForInput);
            }

            DrawActiveSubtitles(letterboxH, map);
            DrawActiveDialogues(letterboxH, map);

            if (!IsDialogueOverlay)
            {
                CutsceneOverlayRenderer.DrawScreenFade(EvaluateCurtainColor(CurrentTime, coverOverlays: true));
            }

            if (!IsAceCombatOverlay)
            {
                CutsceneOverlayRenderer.DrawEscSkipHint(Def, RealElapsedTime, letterboxH, AllowEscSkip);
            }
        }

        private void RefreshInteractiveDialogueGate(float dt, float unscaledDeltaTime)
        {
            DialogueRuntimeState active = currentInteractiveDialogue;
            if (active != null && !active.Dismissed)
            {
                float timeout = active.Def.autoAdvanceTimeout;
                if (timeout > 0f && active.TypewriterCompleted)
                {
                    active.WaitElapsed += Mathf.Max(0f, unscaledDeltaTime);
                    if (active.WaitElapsed >= timeout)
                    {
                        DismissInteractiveDialogue();
                        return;
                    }
                }

                AdvanceDialogueTypewriter(active, dt);
                return;
            }

            // 更新已经开始显示但尚未到达暂停点的交互对话。
            for (int i = 0; i < dialogueStates.Count; i++)
            {
                DialogueRuntimeState st = dialogueStates[i];
                if (!st.Def.waitForInput || st.Dismissed)
                {
                    continue;
                }
                if (dialogueTime >= st.Def.startTime)
                {
                    st.Started = true;
                    AdvanceDialogueTypewriter(st, dt);

                    float gateTime = st.Def.EndTime;
                    if (dialogueTime >= gateTime - 0.0001f)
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

                float gateTime = st.Def.EndTime;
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
                float gateTime = st.Def.EndTime;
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

                float end = GetTimedDialogueEndTime(st.Def);
                if (dialogueTime >= st.Def.startTime && dialogueTime <= end)
                {
                    st.Started = true;
                    AdvanceDialogueTypewriter(st, dt);
                }
                else if (dialogueTime > end)
                {
                    st.Dismissed = true;
                }
            }
        }

        private static void AdvanceDialogueTypewriter(DialogueRuntimeState st, float dt)
        {
            st.ActiveElapsed += dt;
            if (!st.TypewriterCompleted)
            {
                int visible = GetTypewriterVisibleCount(st.ActiveElapsed, GetTypewriterSpeed(st.Def.typewriterCharsPerSec), st.TotalVisibleChars);
                st.VisibleChars = Mathf.Max(st.VisibleChars, visible);
            }
        }

        private void UpdateDialogueSounds()
        {
            DialogueRuntimeState activeInteractive = GetActiveInteractiveDialogue();
            foreach (DialogueRuntimeState st in dialogueStates)
            {
                bool advanced = st.VisibleChars > st.LastVisibleChars;
                st.LastVisibleChars = st.VisibleChars;
                if (!advanced || st.TickSound == null || !st.Started || st.Dismissed)
                {
                    continue;
                }

                bool isVisible = st.Def.waitForInput ? st == activeInteractive : GetTimedDialogueAlpha(st.Def) > 0.005f;
                if (isVisible && GetTypewriterSpeed(st.Def.typewriterCharsPerSec) > 0f)
                {
                    PlayTypewriterTick(st.TickSound);
                }
            }
        }

        private void PlayTypewriterTick(SoundDef sound)
        {
            if (sound != null && RealElapsedTime >= nextTypewriterTickTime)
            {
                nextTypewriterTickTime = RealElapsedTime + TypewriterTickInterval;
                sound.PlayOneShotOnCamera();
            }
        }

        private static float GetTypewriterSpeed(float charsPerSec)
        {
            float speed = charsPerSec * CutsceneFrameworkMod.Settings.typewriterSpeedMultiplier;
            return float.IsFinite(speed) ? speed : 0f;
        }

        private static int GetTypewriterVisibleCount(float elapsed, float speed, int totalChars)
        {
            if (speed <= 0f)
            {
                return totalChars;
            }
            return Mathf.FloorToInt(Mathf.Min(elapsed * speed, totalChars));
        }

        private void PlayAudioUpTo(float time)
        {
            while (nextAudioCueIndex < audioCues.Length && audioCues[nextAudioCueIndex].time <= time)
            {
                CutsceneAudioCue cue = audioCues[nextAudioCueIndex++];
                if (!CutsceneSounds.PlayOneShot(cue.soundDefName))
                {
                    Log.Warning($"[CutsceneFramework] Could not find SoundDef '{cue.soundDefName}' for audio in '{Def.defName}'.");
                }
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

                CutsceneSounds.PlayOneShot(ev.soundDefName);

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

                    if (IsFinished)
                    {
                        return;
                    }
                }
            }
        }

        public void TriggerShake(float magnitude, float durationSeconds)
        {
            if (IsDialogueOverlay || magnitude <= 0f || durationSeconds <= 0f)
            {
                return;
            }
            activeShakeMagnitude = Mathf.Max(activeShakeMagnitude, magnitude);
            activeShakeRemaining = Mathf.Max(activeShakeRemaining, durationSeconds);
        }

        private Color EvaluateCurtainColor(float time, bool coverOverlays)
        {
            Color composited = Color.clear;
            bool presentationEnded = independentDialogueTimeline && time >= presentationEndTime;

            if (Def.blackouts != null)
            {
                for (int i = 0; i < Def.blackouts.Count; i++)
                {
                    CutsceneBlackout bo = Def.blackouts[i];
                    if (bo == null || bo.coverOverlays != coverOverlays || (presentationEnded && !bo.stayUntilEnd))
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

            if (!presentationEnded && Def.screenFades != null)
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

        private void UpdateActiveSubtitles(bool playSound)
        {
            bool presentationEnded = independentDialogueTimeline && CurrentTime >= presentationEndTime;
            foreach (SubtitleRuntimeState st in subtitleStates)
            {
                CutsceneSubtitle sub = st.Def;
                float end = sub.startTime + Mathf.Max(0f, sub.duration);
                bool isAceCombat = st.EffectiveStyle == CutsceneSubtitleStyle.AceCombat;
                bool hasContent = !string.IsNullOrEmpty(sub.text)
                    || (isAceCombat && (!string.IsNullOrEmpty(sub.speaker) || !string.IsNullOrEmpty(sub.speakerKey)));
                if (presentationEnded || CurrentTime < sub.startTime || CurrentTime > end || !hasContent)
                {
                    st.Alpha = 0f;
                    continue;
                }

                float elapsed = CurrentTime - sub.startTime;
                float remain = end - CurrentTime;
                float fadeInAlpha = sub.fadeIn > 0.001f ? Mathf.Clamp01(elapsed / sub.fadeIn) : 1f;
                float fadeOutAlpha = sub.fadeOut > 0.001f ? Mathf.Clamp01(remain / sub.fadeOut) : 1f;
                st.Alpha = Mathf.Min(fadeInAlpha, fadeOutAlpha);

                string fullSpeaker = !string.IsNullOrEmpty(sub.speaker)
                    ? Context.FormatText(sub.speaker)
                    : (Context.TryGetSpeakerName(sub.speakerKey, out string ctxSpeaker) ? ctxSpeaker : null);
                string fullMain = Context.FormatText(sub.text);
                string fullSecondary = Context.FormatText(sub.subText);

                if (isAceCombat && string.IsNullOrEmpty(fullSpeaker) && !string.IsNullOrEmpty(fullSecondary))
                {
                    fullSpeaker = fullMain;
                    fullMain = fullSecondary;
                    fullSecondary = string.Empty;
                }

                if (fullSpeaker != st.ResolvedSpeaker || fullMain != st.MainText || fullSecondary != st.SecondaryText)
                {
                    st.ResolvedSpeaker = fullSpeaker;
                    st.MainText = fullMain;
                    st.SecondaryText = fullSecondary;
                    st.TotalVisibleChars = Mathf.Max(
                        RichTextTypewriter.CountVisibleCharacters(fullMain),
                        RichTextTypewriter.CountVisibleCharacters(fullSecondary));
                }

                float speed = GetTypewriterSpeed(sub.typewriterCharsPerSec);
                int visible = GetTypewriterVisibleCount(elapsed, speed, st.TotalVisibleChars);
                bool advanced = visible > st.VisibleChars;
                st.VisibleChars = visible;
                if (playSound && advanced && speed > 0f && st.Alpha > 0.005f && !string.IsNullOrEmpty(fullMain))
                {
                    PlayTypewriterTick(st.TickSound);
                }
            }
        }

        private void DrawActiveSubtitles(float letterboxH, Map map)
        {
            foreach (SubtitleRuntimeState st in subtitleStates)
            {
                bool isAceCombat = st.EffectiveStyle == CutsceneSubtitleStyle.AceCombat;
                if (st.Alpha <= 0.005f || (string.IsNullOrEmpty(st.MainText) && (!isAceCombat || string.IsNullOrEmpty(st.ResolvedSpeaker))))
                {
                    continue;
                }

                CutsceneOverlayRenderer.DrawSubtitle(
                    st.Def,
                    st.EffectiveStyle,
                    st.ResolvedSpeaker,
                    RichTextTypewriter.SubstringVisible(st.MainText, st.VisibleChars, out _),
                    st.MainText,
                    RichTextTypewriter.SubstringVisible(st.SecondaryText, st.VisibleChars, out _),
                    st.SecondaryText,
                    st.Alpha,
                    letterboxH,
                    map,
                    Context,
                    InitialCameraRootPos,
                    IsDialogueOverlay,
                    Def.font);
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

                CutsceneOverlayRenderer.DrawRpgDialogue(
                    st.Def,
                    RichTextTypewriter.SubstringVisible(st.FormattedText, st.VisibleChars, out _),
                    st.FormattedText,
                    st.ResolvedSpeaker,
                    st.SpeakerPawn,
                    st.CustomPortrait,
                    GetTimedDialogueAlpha(st.Def),
                    showContinuePrompt: false,
                    letterboxH,
                    map,
                    Context,
                    InitialCameraRootPos,
                    IsDialogueOverlay,
                    Def.font);
            }

            // 2. 绘制当前正在展示或等待推进的 RPG 文本框
            DialogueRuntimeState activeInteractive = GetActiveInteractiveDialogue();
            if (activeInteractive != null && !activeInteractive.Dismissed)
            {
                float alpha = Mathf.Clamp01(activeInteractive.ActiveElapsed / 0.16f);
                if (alpha < 0.15f)
                {
                    alpha = 0.15f;
                }
                bool showPrompt = CanAdvanceDialogue && activeInteractive == currentInteractiveDialogue
                    && activeInteractive.TypewriterCompleted;

                Rect dialogueRect = CutsceneOverlayRenderer.DrawRpgDialogue(
                    activeInteractive.Def,
                    RichTextTypewriter.SubstringVisible(activeInteractive.FormattedText, activeInteractive.VisibleChars, out _),
                    activeInteractive.FormattedText,
                    activeInteractive.ResolvedSpeaker,
                    activeInteractive.SpeakerPawn,
                    activeInteractive.CustomPortrait,
                    alpha,
                    showPrompt,
                    letterboxH,
                    map,
                    Context,
                    InitialCameraRootPos,
                    IsDialogueOverlay,
                    Def.font);
                if (IsDialogueOverlay)
                {
                    clickableDialogue = activeInteractive;
                    clickableDialogueRect = dialogueRect;
                }
            }
        }

        private float GetTimedDialogueAlpha(CutsceneDialogue dialogue)
        {
            float end = GetTimedDialogueEndTime(dialogue);
            float inAlpha = Mathf.Clamp01((dialogueTime - dialogue.startTime) / 0.18f);
            float outAlpha = Mathf.Clamp01((end - dialogueTime) / 0.22f);
            return Mathf.Min(inAlpha, outAlpha);
        }

        private float GetTimedDialogueEndTime(CutsceneDialogue dialogue)
        {
            return independentDialogueTimeline ? Mathf.Min(dialogue.EndTime, dialogueEndTime) : dialogue.EndTime;
        }

        private DialogueRuntimeState GetActiveInteractiveDialogue()
        {
            if (currentInteractiveDialogue != null)
            {
                return currentInteractiveDialogue;
            }
            // 检查已到达 startTime 但尚未暂停时间轴的交互式对话。
            foreach (DialogueRuntimeState st in dialogueStates)
            {
                if (st.Def.waitForInput && !st.Dismissed && st.Started && dialogueTime >= st.Def.startTime)
                {
                    return st;
                }
            }
            return null;
        }
    }
}
