using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 面向下游 C# Mod 的流式过场动画构建器（Fluent Builder API）：
    /// 支持链式组装镜头移动、缩放、样条轨迹、瞬间黑屏/渐变黑屏及黑屏期间换镜/运镜、无背景字幕与 RPG 对话框。
    /// </summary>
    public sealed class CutsceneBuilder
    {
        private readonly CutsceneDef def;
        private float cameraCursor = 0f;

        /// <summary>当前镜头/转场时间轴游标（秒），便于对齐字幕、对话框与事件时间点。</summary>
        public float CurrentTimelineTime => cameraCursor;

        private CutsceneBuilder(string defName)
        {
            def = new CutsceneDef
            {
                defName = string.IsNullOrEmpty(defName) ? "RuntimeCutscene" : defName
            };
        }

        public static CutsceneBuilder Create(string defName = "RuntimeCutscene")
        {
            return new CutsceneBuilder(defName);
        }

        /// <summary>
        /// 创建一个默认不暂停游戏、直接叠层显示的 Ace Combat 风格顶部字幕演出构建器。
        /// </summary>
        public static CutsceneBuilder CreateAceCombat(string defName = "RuntimeAceCombatOverlay")
        {
            return new CutsceneBuilder(defName).AsAceCombatOverlay();
        }

        public CutsceneBuilder WithTotalDuration(float seconds)
        {
            def.totalDuration = seconds;
            return this;
        }

        /// <summary>指定本场演出字幕和对话的包内字体 Def 名或系统字体名称。</summary>
        public CutsceneBuilder WithFont(string font)
        {
            def.font = font;
            return this;
        }

        public CutsceneBuilder AsDialogueOverlay(DialogueOverlaySpeed speed = DialogueOverlaySpeed.UseModSetting)
        {
            def.playbackMode = CutscenePlaybackMode.DialogueOverlay;
            def.dialogueOverlaySpeed = speed;
            return this;
        }

        /// <summary>
        /// 设为 Ace Combat 风格顶部字幕叠层模式：默认保持当前游戏速度（不暂停游戏）直接叠层显示。
        /// </summary>
        public CutsceneBuilder AsAceCombatOverlay(DialogueOverlaySpeed speed = DialogueOverlaySpeed.KeepCurrent)
        {
            def.playbackMode = CutscenePlaybackMode.AceCombatOverlay;
            def.dialogueOverlaySpeed = speed;
            return this;
        }

        /// <summary>RPG 对话等待推进时，让镜头、字幕、转场和事件继续播放。</summary>
        public CutsceneBuilder WithIndependentDialogueTimeline(bool enabled = true)
        {
            def.independentDialogueTimeline = enabled;
            return this;
        }

        public CutsceneBuilder PauseGame(bool pause = true)
        {
            def.pauseGame = pause;
            return this;
        }

        public CutsceneBuilder RestoreCameraOnEnd(bool restore = true)
        {
            def.restoreCameraOnEnd = restore;
            return this;
        }

        public CutsceneBuilder RestoreTimeSpeedOnEnd(bool restore = true)
        {
            def.restoreTimeSpeedOnEnd = restore;
            return this;
        }

        public CutsceneBuilder AllowEscSkip(bool allow = true, bool showHint = true)
        {
            def.allowEscSkip = allow;
            def.showEscHint = showHint;
            return this;
        }

        public CutsceneBuilder Letterbox(bool enabled = true, float heightRatio = 0.075f, float fadeDuration = 0.35f)
        {
            def.showLetterbox = enabled;
            def.letterboxHeightRatio = heightRatio;
            def.letterboxFadeDuration = fadeDuration;
            return this;
        }

        public CutsceneBuilder HideMotes(bool hide = true)
        {
            def.hideMotes = hide;
            return this;
        }

        /// <summary>切换镜头轨迹模式（Keyframes 分段关键帧 或 CatmullRomSpline 平滑曲线）。</summary>
        public CutsceneBuilder UseTrajectoryMode(CameraTrajectoryMode mode)
        {
            def.trajectoryMode = mode;
            return this;
        }

        /// <summary>追加一段从上一位置移动到指定地图格子的镜头关键帧。</summary>
        public CutsceneBuilder MoveToCell(
            IntVec3 cell,
            float duration = 2f,
            float zoom = -1f,
            float size = -1f,
            CutsceneEasing easing = CutsceneEasing.SmootherStep,
            float startTime = -1f)
        {
            float resolvedStart = startTime >= 0f ? startTime : cameraCursor;
            float dur = Mathf.Max(0f, duration);
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = resolvedStart,
                duration = dur,
                cut = dur <= 0.0001f,
                to = CutsceneTargetSpec.FromCell(cell),
                zoom = zoom,
                size = size,
                easing = easing
            });
            cameraCursor = Mathf.Max(cameraCursor, resolvedStart + dur);
            return this;
        }

        /// <summary>瞬间将镜头切到指定地图格子（常用于黑屏期间无痕切镜，也会在样条曲线模式下自动断开切线）。</summary>
        public CutsceneBuilder CutToCell(IntVec3 cell, float zoom = -1f, float size = -1f, float time = -1f)
        {
            return MoveToCell(cell, duration: 0f, zoom: zoom, size: size, startTime: time);
        }

        /// <summary>追加一段移动到动态绑定目标（如 "hero"、"boss"）的镜头关键帧。</summary>
        public CutsceneBuilder MoveToTarget(
            string targetKey,
            float duration = 2f,
            float zoom = -1f,
            float size = -1f,
            Vector3 offset = default,
            CutsceneEasing easing = CutsceneEasing.SmootherStep,
            float startTime = -1f)
        {
            float resolvedStart = startTime >= 0f ? startTime : cameraCursor;
            float dur = Mathf.Max(0f, duration);
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = resolvedStart,
                duration = dur,
                cut = dur <= 0.0001f,
                to = CutsceneTargetSpec.FromKey(targetKey, offset),
                zoom = zoom,
                size = size,
                easing = easing
            });
            cameraCursor = Mathf.Max(cameraCursor, resolvedStart + dur);
            return this;
        }

        /// <summary>瞬间将镜头切到动态绑定目标（常用于黑屏期间无痕切镜）。</summary>
        public CutsceneBuilder CutToTarget(string targetKey, float zoom = -1f, float size = -1f, Vector3 offset = default, float time = -1f)
        {
            return MoveToTarget(targetKey, duration: 0f, zoom: zoom, size: size, offset: offset, startTime: time);
        }

        /// <summary>追加一段移动到精确世界坐标的镜头关键帧。</summary>
        public CutsceneBuilder MoveToWorldPos(
            Vector3 worldPos,
            float duration = 2f,
            float zoom = -1f,
            float size = -1f,
            CutsceneEasing easing = CutsceneEasing.SmootherStep,
            float startTime = -1f)
        {
            float resolvedStart = startTime >= 0f ? startTime : cameraCursor;
            float dur = Mathf.Max(0f, duration);
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = resolvedStart,
                duration = dur,
                cut = dur <= 0.0001f,
                to = CutsceneTargetSpec.FromWorldPos(worldPos),
                zoom = zoom,
                size = size,
                easing = easing
            });
            cameraCursor = Mathf.Max(cameraCursor, resolvedStart + dur);
            return this;
        }

        /// <summary>原地保持位置并缩放镜头（或悬停等待）。zoom=2.0 表示 2 倍放大特写。</summary>
        public CutsceneBuilder HoldOrZoom(
            float duration,
            float zoom = -1f,
            float size = -1f,
            CutsceneEasing easing = CutsceneEasing.SmootherStep,
            float startTime = -1f)
        {
            float resolvedStart = startTime >= 0f ? startTime : cameraCursor;
            float dur = Mathf.Max(0f, duration);
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = resolvedStart,
                duration = dur,
                to = null,
                zoom = zoom,
                size = size,
                easing = easing
            });
            cameraCursor = Mathf.Max(cameraCursor, resolvedStart + dur);
            return this;
        }

        /// <summary>添加完全自定义的镜头关键帧。</summary>
        public CutsceneBuilder AddKeyframe(CameraKeyframe keyframe)
        {
            if (keyframe != null)
            {
                float resolvedStart = keyframe.startTime >= 0f ? keyframe.startTime : cameraCursor;
                keyframe.startTime = resolvedStart;
                def.cameraTrack.Add(keyframe);
                cameraCursor = Mathf.Max(cameraCursor, resolvedStart + Mathf.Max(0f, keyframe.duration));
            }
            return this;
        }

        /// <summary>
        /// 添加一段黑屏或渐变黑屏（fadeIn=0, fadeOut=0 为瞬间硬切黑屏；fadeIn&gt;0, fadeOut&gt;0 为平滑渐变黑屏）。
        /// 黑屏期间任何镜头移动或切镜都会照常实时执行。
        /// </summary>
        public CutsceneBuilder AddBlackout(
            float startTime,
            float holdDuration,
            float fadeIn = 0f,
            float fadeOut = 0f,
            bool coverOverlays = false,
            float maxAlpha = 1f,
            Color? color = null,
            CutsceneEasing easing = CutsceneEasing.SmoothStep,
            bool stayUntilEnd = false)
        {
            float resolvedStart = startTime >= 0f ? startTime : cameraCursor;
            def.blackouts.Add(new CutsceneBlackout
            {
                startTime = resolvedStart,
                fadeIn = Mathf.Max(0f, fadeIn),
                holdDuration = Mathf.Max(0f, holdDuration),
                fadeOut = Mathf.Max(0f, fadeOut),
                stayUntilEnd = stayUntilEnd,
                maxAlpha = Mathf.Clamp01(maxAlpha),
                color = color ?? Color.black,
                easing = easing,
                coverOverlays = coverOverlays
            });
            return this;
        }

        /// <summary>
        /// 一键添加“黑屏/渐变黑屏 + 黑屏期间改变镜头位置/缩放”转场：
        /// 默认在刚进入全黑瞬间（startTime + fadeIn）切镜或开始平滑运镜，随后渐亮恢复画面并自动推进时间轴游标。
        /// </summary>
        public CutsceneBuilder AddBlackoutTransition(
            CutsceneTargetSpec cameraTo,
            float fadeIn = 0.6f,
            float holdDuration = 0.7f,
            float fadeOut = 0.6f,
            float zoom = -1f,
            float size = -1f,
            float cameraMoveDuration = 0f,
            CutsceneTargetSpec cameraFrom = null,
            float fromZoom = -1f,
            float fromSize = -1f,
            float cameraMoveDelay = -1f,
            bool coverOverlays = false,
            float startTime = -1f,
            CutsceneEasing easing = CutsceneEasing.SmoothStep,
            CutsceneEasing cameraEasing = CutsceneEasing.SmootherStep)
        {
            float resolvedStart = startTime >= 0f ? startTime : cameraCursor;
            CutsceneBlackout bo = new CutsceneBlackout
            {
                startTime = resolvedStart,
                fadeIn = Mathf.Max(0f, fadeIn),
                holdDuration = Mathf.Max(0f, holdDuration),
                fadeOut = Mathf.Max(0f, fadeOut),
                easing = easing,
                coverOverlays = coverOverlays,
                cameraTo = cameraTo,
                cameraFrom = cameraFrom,
                cameraZoom = zoom,
                cameraSize = size,
                cameraFromZoom = fromZoom,
                cameraFromSize = fromSize,
                cameraMoveDelay = cameraMoveDelay,
                cameraMoveDuration = Mathf.Max(0f, cameraMoveDuration),
                cameraEasing = cameraEasing
            };
            def.blackouts.Add(bo);

            CameraKeyframe inlineKf = bo.CreateInlineCameraKeyframe();
            float camEnd = inlineKf != null ? (inlineKf.startTime + Mathf.Max(0f, inlineKf.duration)) : resolvedStart;
            cameraCursor = Mathf.Max(cameraCursor, Mathf.Max(bo.EndTime, camEnd));
            return this;
        }

        /// <summary>渐变黑屏（或瞬间黑屏）并在黑屏期间将镜头切换/平滑移动到指定动态目标。</summary>
        public CutsceneBuilder BlackoutToTarget(
            string targetKey,
            float fadeIn = 0.6f,
            float holdDuration = 0.7f,
            float fadeOut = 0.6f,
            float zoom = -1f,
            float size = -1f,
            float cameraMoveDuration = 0f,
            Vector3 offset = default,
            bool coverOverlays = false,
            float startTime = -1f)
        {
            return AddBlackoutTransition(
                cameraTo: CutsceneTargetSpec.FromKey(targetKey, offset),
                fadeIn: fadeIn,
                holdDuration: holdDuration,
                fadeOut: fadeOut,
                zoom: zoom,
                size: size,
                cameraMoveDuration: cameraMoveDuration,
                coverOverlays: coverOverlays,
                startTime: startTime);
        }

        /// <summary>渐变黑屏（或瞬间黑屏）并在黑屏期间将镜头切换/平滑移动到指定地图格子。</summary>
        public CutsceneBuilder BlackoutToCell(
            IntVec3 cell,
            float fadeIn = 0.6f,
            float holdDuration = 0.7f,
            float fadeOut = 0.6f,
            float zoom = -1f,
            float size = -1f,
            float cameraMoveDuration = 0f,
            bool coverOverlays = false,
            float startTime = -1f)
        {
            return AddBlackoutTransition(
                cameraTo: CutsceneTargetSpec.FromCell(cell),
                fadeIn: fadeIn,
                holdDuration: holdDuration,
                fadeOut: fadeOut,
                zoom: zoom,
                size: size,
                cameraMoveDuration: cameraMoveDuration,
                coverOverlays: coverOverlays,
                startTime: startTime);
        }

        /// <summary>在任意屏幕位置添加一条电影式无背景字幕。</summary>
        public CutsceneBuilder AddSubtitle(
            float startTime,
            float duration,
            string text,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.BottomCenter,
            Vector2? normalizedScreenPos = null,
            int fontSize = 25,
            Color? color = null,
            string subText = null,
            float fadeIn = 0.35f,
            float fadeOut = 0.35f,
            FontStyle fontStyle = FontStyle.Normal,
            float typewriterCharsPerSec = 0f)
        {
            return AddSubtitle(TextAnchor.MiddleCenter, startTime, duration, text, anchor, normalizedScreenPos,
                fontSize, color, subText, fadeIn, fadeOut, fontStyle, typewriterCharsPerSec);
        }

        /// <summary>添加一条带文字对齐设置的电影式无背景字幕。</summary>
        public CutsceneBuilder AddSubtitle(
            TextAnchor alignment,
            float startTime,
            float duration,
            string text,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.BottomCenter,
            Vector2? normalizedScreenPos = null,
            int fontSize = 25,
            Color? color = null,
            string subText = null,
            float fadeIn = 0.35f,
            float fadeOut = 0.35f,
            FontStyle fontStyle = FontStyle.Normal,
            float typewriterCharsPerSec = 0f)
        {
            return AddSubtitle(new CutsceneSubtitle
            {
                startTime = startTime,
                duration = duration,
                text = text,
                subText = subText,
                anchor = anchor,
                screenPos = normalizedScreenPos ?? new Vector2(-1f, -1f),
                fontSize = fontSize,
                color = color ?? Color.white,
                fadeIn = fadeIn,
                fadeOut = fadeOut,
                fontStyle = fontStyle,
                alignment = alignment,
                typewriterCharsPerSec = typewriterCharsPerSec
            });
        }

        /// <summary>
        /// 添加一条 Ace Combat 风格顶部无线电字幕（默认顶部居中、第二行正文为白色、第一行呼号与第二行外框使用红/蓝/绿强调色）。
        /// 风格上推荐：敌人用 Red（红色），玩家殖民者用 Blue（蓝色），盟友用 Green（绿色）。
        /// 默认使用 "&lt;&lt;" 与 "&gt;&gt;" 作为第二行外框，可通过 bracketLeft / bracketRight 显式更换或设为空字符串隐藏。
        /// </summary>
        public CutsceneBuilder AddAceCombatSubtitle(
            float startTime,
            float duration,
            string speaker,
            string text,
            AceCombatSubtitleColor color = AceCombatSubtitleColor.Blue,
            string speakerKey = null,
            string bracketLeft = "<<",
            string bracketRight = ">>",
            Color? textColor = null,
            Color? customAccentColor = null,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.TopCenter,
            Vector2? normalizedScreenPos = null,
            int fontSize = 25,
            int speakerFontSize = 0,
            float fadeIn = 0.25f,
            float fadeOut = 0.35f,
            float typewriterCharsPerSec = 0f)
        {
            return AddSubtitle(CutsceneSubtitle.CreateAceCombat(
                speaker: speaker,
                text: text,
                color: color,
                startTime: startTime,
                duration: duration,
                bracketLeft: bracketLeft,
                bracketRight: bracketRight,
                speakerKey: speakerKey,
                textColor: textColor,
                customAccentColor: customAccentColor,
                anchor: anchor,
                screenPos: normalizedScreenPos,
                fontSize: fontSize,
                speakerFontSize: speakerFontSize,
                fadeIn: fadeIn,
                fadeOut: fadeOut,
                typewriterCharsPerSec: typewriterCharsPerSec));
        }

        /// <summary>添加一条完整配置的字幕。</summary>
        public CutsceneBuilder AddSubtitle(CutsceneSubtitle subtitle)
        {
            if (subtitle != null)
            {
                def.subtitles.Add(subtitle);
            }
            return this;
        }

        /// <summary>在任意屏幕位置添加一条 RPG 式对话框。</summary>
        public CutsceneBuilder AddDialogue(
            float startTime,
            string text,
            string speaker = null,
            string speakerKey = null,
            bool waitForInput = true,
            float duration = 0f,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.BottomCenter,
            Vector2? normalizedScreenPos = null,
            DialoguePortraitSide portraitSide = DialoguePortraitSide.Left,
            string portraitPath = null,
            float typewriterCharsPerSec = 42f)
        {
            return AddDialogue(startTime, text, 0f, speaker, speakerKey, waitForInput, duration, anchor,
                normalizedScreenPos, portraitSide, portraitPath, typewriterCharsPerSec);
        }

        /// <summary>在任意屏幕位置添加一条支持超时自动推进的 RPG 式对话框。</summary>
        public CutsceneBuilder AddDialogue(
            float startTime,
            string text,
            float autoAdvanceTimeout,
            string speaker = null,
            string speakerKey = null,
            bool waitForInput = true,
            float duration = 0f,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.BottomCenter,
            Vector2? normalizedScreenPos = null,
            DialoguePortraitSide portraitSide = DialoguePortraitSide.Left,
            string portraitPath = null,
            float typewriterCharsPerSec = 42f)
        {
            return AddDialogue(startTime, text, true, autoAdvanceTimeout, speaker, speakerKey, waitForInput, duration,
                anchor, normalizedScreenPos, portraitSide, portraitPath, typewriterCharsPerSec);
        }

        /// <summary>在任意屏幕位置添加一条可关闭手动推进的 RPG 式对话框。</summary>
        public CutsceneBuilder AddDialogue(
            float startTime,
            string text,
            bool allowInteraction,
            float autoAdvanceTimeout,
            string speaker = null,
            string speakerKey = null,
            bool waitForInput = true,
            float duration = 0f,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.BottomCenter,
            Vector2? normalizedScreenPos = null,
            DialoguePortraitSide portraitSide = DialoguePortraitSide.Left,
            string portraitPath = null,
            float typewriterCharsPerSec = 42f)
        {
            return AddDialogue(new CutsceneDialogue
            {
                startTime = startTime,
                duration = duration,
                waitForInput = waitForInput,
                allowInteraction = allowInteraction,
                autoAdvanceTimeout = autoAdvanceTimeout,
                text = text,
                speaker = speaker,
                speakerKey = speakerKey,
                anchor = anchor,
                screenPos = normalizedScreenPos ?? new Vector2(-1f, -1f),
                portraitSide = portraitSide,
                portraitPath = portraitPath,
                typewriterCharsPerSec = typewriterCharsPerSec
            });
        }

        /// <summary>添加一条完整配置的 RPG 对话。</summary>
        public CutsceneBuilder AddDialogue(CutsceneDialogue dialogue)
        {
            if (dialogue != null)
            {
                def.dialogues.Add(dialogue);
            }
            return this;
        }

        /// <summary>添加一段通用单段屏幕颜色渐变（例如开场淡入或白光闪白）。</summary>
        public CutsceneBuilder AddScreenFade(
            float startTime,
            float duration,
            Color fromColor,
            Color toColor,
            CutsceneEasing easing = CutsceneEasing.SmoothStep,
            float holdDuration = 0f,
            bool coverOverlays = false)
        {
            def.screenFades.Add(new CutsceneScreenFade
            {
                startTime = startTime,
                duration = duration,
                holdDuration = holdDuration,
                fromColor = fromColor,
                toColor = toColor,
                easing = easing,
                coverOverlays = coverOverlays
            });
            return this;
        }

        /// <summary>在演出时间轴的指定秒数开始播放一次音频。</summary>
        public CutsceneBuilder AddAudio(float time, string soundDefName)
        {
            def.audioTrack.Add(new CutsceneAudioCue
            {
                time = time,
                soundDefName = soundDefName
            });
            return this;
        }

        /// <summary>在指定时间点触发镜头震动、音效或自定义回调事件。</summary>
        public CutsceneBuilder AddEvent(
            float time,
            string eventId = null,
            float shakeMagnitude = 0f,
            float shakeDuration = 0.45f,
            string soundDefName = null)
        {
            def.events.Add(new CutsceneEventMarker
            {
                time = time,
                eventId = eventId,
                shakeMagnitude = shakeMagnitude,
                shakeDuration = shakeDuration,
                soundDefName = soundDefName
            });
            return this;
        }

        public CutsceneDef Build()
        {
            return def;
        }

        public bool Play(CutsceneContext context = null)
        {
            return CutsceneManager.Play(def, context);
        }
    }
}
