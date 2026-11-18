using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 面向下游 C# Mod 的流式过场动画构建器（Fluent Builder API）：
    /// 无需编写 XML 即可用几行链式 C# 代码组装镜头移动、缩放、样条轨迹、无背景字幕、RPG 对话框并立即播放。
    /// </summary>
    public sealed class CutsceneBuilder
    {
        private readonly CutsceneDef def;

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

        public CutsceneBuilder WithTotalDuration(float seconds)
        {
            def.totalDuration = seconds;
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
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = startTime,
                duration = duration,
                to = CutsceneTargetSpec.FromCell(cell),
                zoom = zoom,
                size = size,
                easing = easing
            });
            return this;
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
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = startTime,
                duration = duration,
                to = CutsceneTargetSpec.FromKey(targetKey, offset),
                zoom = zoom,
                size = size,
                easing = easing
            });
            return this;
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
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = startTime,
                duration = duration,
                to = CutsceneTargetSpec.FromWorldPos(worldPos),
                zoom = zoom,
                size = size,
                easing = easing
            });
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
            def.cameraTrack.Add(new CameraKeyframe
            {
                startTime = startTime,
                duration = duration,
                to = null,
                zoom = zoom,
                size = size,
                easing = easing
            });
            return this;
        }

        /// <summary>添加完全自定义的镜头关键帧。</summary>
        public CutsceneBuilder AddKeyframe(CameraKeyframe keyframe)
        {
            if (keyframe != null)
            {
                def.cameraTrack.Add(keyframe);
            }
            return this;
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
            def.subtitles.Add(new CutsceneSubtitle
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
                typewriterCharsPerSec = typewriterCharsPerSec
            });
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
            def.dialogues.Add(new CutsceneDialogue
            {
                startTime = startTime,
                duration = duration,
                waitForInput = waitForInput,
                text = text,
                speaker = speaker,
                speakerKey = speakerKey,
                anchor = anchor,
                screenPos = normalizedScreenPos ?? new Vector2(-1f, -1f),
                portraitSide = portraitSide,
                portraitPath = portraitPath,
                typewriterCharsPerSec = typewriterCharsPerSec
            });
            return this;
        }

        /// <summary>添加一段屏幕颜色渐变（例如黑屏淡入或白屏闪光）。</summary>
        public CutsceneBuilder AddScreenFade(
            float startTime,
            float duration,
            Color fromColor,
            Color toColor,
            CutsceneEasing easing = CutsceneEasing.SmoothStep)
        {
            def.screenFades.Add(new CutsceneScreenFade
            {
                startTime = startTime,
                duration = duration,
                fromColor = fromColor,
                toColor = toColor,
                easing = easing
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
