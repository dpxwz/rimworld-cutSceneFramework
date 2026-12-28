using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 过场动画 XML 定义（CutsceneDef）：
    /// 下游 Mod 既可以在 XML 中直接声明完整的镜头轨迹、黑屏转场、字幕、RPG 对话框与事件，
    /// 也可以通过 C# CutsceneBuilder 动态构建运行时 CutsceneDef 实例。
    /// </summary>
    public class CutsceneDef : Def
    {
        /// <summary>电影式过场、仅对话叠层，或 Ace Combat 风格顶部字幕叠层。</summary>
        public CutscenePlaybackMode playbackMode = CutscenePlaybackMode.Cinematic;

        /// <summary>仅对话叠层开始时的倍速策略，默认读取 Mod 设置。</summary>
        public DialogueOverlaySpeed dialogueOverlaySpeed = DialogueOverlaySpeed.UseModSetting;

        /// <summary>RPG 对话等待推进时，仅暂停对话时间轴，镜头、字幕、转场和事件继续播放。</summary>
        public bool independentDialogueTimeline = false;

        /// <summary>本场演出的包内字体 Def 名或系统字体名称，留空时使用随框架提供的思源黑体。</summary>
        [NoTranslate]
        public string font;

        /// <summary>
        /// 过场总时长（秒）。若设为 <= 0（默认），取各轨道结束时刻和音频触发时刻中的最大值。
        /// </summary>
        public float totalDuration = -1f;

        /// <summary>电影式过场期间是否强制暂停游戏世界模拟（默认 true）。</summary>
        public bool pauseGame = true;

        /// <summary>过场结束后是否将镜头位置和缩放恢复到触发前的状态（默认 true；设为 false 则镜头停留在演出终点）。</summary>
        public bool restoreCameraOnEnd = true;

        /// <summary>是否恢复触发前的游戏倍速（默认 true）。仅对话叠层只恢复其自动设置且演出期间未被改动的倍速。</summary>
        public bool restoreTimeSpeedOnEnd = true;

        /// <summary>电影式过场是否允许按 ESC 退出（默认 true）。仅对话叠层始终可退出。</summary>
        public bool allowEscSkip = true;

        /// <summary>是否在角落显示淡雅的 ESC 退出提示（默认 true，同时受 Mod 设置控制）。</summary>
        public bool showEscHint = true;

        /// <summary>是否显示上下电影宽银幕黑边（Letterbox，默认 true，营造沉浸过场感，可在 XML 中设为 false 关闭）。</summary>
        public bool showLetterbox = true;

        /// <summary>单侧电影黑边占屏幕高度的比例（默认 0.075，即上下各 7.5%）。</summary>
        public float letterboxHeightRatio = 0.075f;

        /// <summary>电影黑边滑入/滑出过渡时长（秒）。</summary>
        public float letterboxFadeDuration = 0.35f;

        /// <summary>过场期间是否隐藏地图上的气泡/睡眠 Zzz 等 Mote（默认 false）。</summary>
        public bool hideMotes = false;

        /// <summary>镜头轨迹模式：Keyframes（分段关键帧）或 CatmullRomSpline（连续平滑曲线）。</summary>
        public CameraTrajectoryMode trajectoryMode = CameraTrajectoryMode.Keyframes;

        /// <summary>镜头运动与缩放关键帧列表（黑屏期间同样实时运行）。</summary>
        public List<CameraKeyframe> cameraTrack = new List<CameraKeyframe>();

        /// <summary>黑屏与渐变黑屏轨道（支持瞬间黑屏、渐变黑屏及黑屏期间内联切镜/移镜）。</summary>
        public List<CutsceneBlackout> blackouts = new List<CutsceneBlackout>();

        /// <summary>电影式无背景字幕轨道。</summary>
        public List<CutsceneSubtitle> subtitles = new List<CutsceneSubtitle>();

        /// <summary>RPG 式对话框轨道。</summary>
        public List<CutsceneDialogue> dialogues = new List<CutsceneDialogue>();

        /// <summary>通用单段屏幕颜色渐变列表。</summary>
        public List<CutsceneScreenFade> screenFades = new List<CutsceneScreenFade>();

        /// <summary>在演出时间轴上定点播放的音频列表。</summary>
        public List<CutsceneAudioCue> audioTrack = new List<CutsceneAudioCue>();

        /// <summary>时间轴事件标记列表（震屏、音效、自定义 C# 回调）。</summary>
        public List<CutsceneEventMarker> events = new List<CutsceneEventMarker>();

        public CutsceneMapDef scene;
        public List<CutsceneActor> actors = new();
        public List<ActorCue> actorTrack = new();
        public List<MusicCue> musicTrack = new();

        internal bool IsAceCombatOnlyDef =>
            playbackMode == CutscenePlaybackMode.Cinematic
            && scene == null
            && (actors == null || actors.Count == 0)
            && (actorTrack == null || actorTrack.Count == 0)
            && (cameraTrack == null || cameraTrack.Count == 0)
            && (blackouts == null || blackouts.Count == 0)
            && (screenFades == null || screenFades.Count == 0)
            && (musicTrack == null || musicTrack.Count == 0)
            && (dialogues == null || dialogues.Count == 0)
            && subtitles != null && subtitles.Count > 0
            && subtitles.TrueForAll(s => s == null || s.style == CutsceneSubtitleStyle.AceCombat)
            && subtitles.Exists(s => s != null && s.style == CutsceneSubtitleStyle.AceCombat);

        internal bool IsAceCombatOverlay =>
            playbackMode == CutscenePlaybackMode.AceCombatOverlay || IsAceCombatOnlyDef;

        internal bool IsOverlayPlayback =>
            playbackMode == CutscenePlaybackMode.DialogueOverlay || IsAceCombatOverlay;

        internal CutsceneSubtitleStyle ResolveSubtitleStyle(CutsceneSubtitle sub)
        {
            if (sub != null && sub.style == CutsceneSubtitleStyle.AceCombat)
            {
                return CutsceneSubtitleStyle.AceCombat;
            }
            return playbackMode == CutscenePlaybackMode.AceCombatOverlay
                ? CutsceneSubtitleStyle.AceCombat
                : CutsceneSubtitleStyle.Default;
        }

        internal string StageError()
        {
            if (scene == null && (actors.Count > 0 || actorTrack.Count > 0))
                return "actors and actorTrack require a scene.";
            if (IsOverlayPlayback && (scene != null || musicTrack.Count > 0))
                return "scene and musicTrack require cinematic playback.";
            if (musicTrack.Exists(c => c?.Valid != true))
                return "Invalid musicTrack time, duration, volume or song.";
            return null;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            if (StageError() is string error) yield return error;
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (letterboxHeightRatio < 0f || letterboxHeightRatio > 0.4f)
            {
                yield return "letterboxHeightRatio should be between 0.0 and 0.4.";
            }

            if (blackouts != null)
            {
                for (int i = 0; i < blackouts.Count; i++)
                {
                    CutsceneBlackout bo = blackouts[i];
                    if (bo == null)
                    {
                        continue;
                    }
                    if (bo.startTime < 0f)
                    {
                        yield return $"blackouts[{i}] has negative startTime.";
                    }
                    if (bo.fadeIn < 0f || bo.holdDuration < 0f || bo.fadeOut < 0f)
                    {
                        yield return $"blackouts[{i}] cannot have negative fadeIn/holdDuration/fadeOut.";
                    }
                }
            }

            if (subtitles != null)
            {
                for (int i = 0; i < subtitles.Count; i++)
                {
                    if (subtitles[i] != null && subtitles[i].duration < 0f)
                    {
                        yield return $"subtitles[{i}] has negative duration.";
                    }
                }
            }

            if (dialogues != null)
            {
                for (int i = 0; i < dialogues.Count; i++)
                {
                    CutsceneDialogue dialogue = dialogues[i];
                    if (dialogue == null)
                    {
                        continue;
                    }
                    if (dialogue.startTime < 0f)
                    {
                        yield return $"dialogues[{i}] has negative startTime.";
                    }
                    if (dialogue.HasInvalidAdvanceTimeout)
                    {
                        yield return GetDialogueTimeoutError(i);
                    }
                }
            }

            if (audioTrack != null)
            {
                for (int i = 0; i < audioTrack.Count; i++)
                {
                    if (audioTrack[i]?.IsValid != true)
                    {
                        yield return $"audioTrack[{i}] must specify a non-negative finite time and a SoundDef name.";
                    }
                }
            }
        }

        internal static string GetDialogueTimeoutError(int index)
        {
            return $"dialogues[{index}] must specify a positive finite autoAdvanceTimeout when waitForInput is true and allowInteraction is false.";
        }

        public float ComputeAutoDuration(float cameraTrackEndTime)
        {
            if (totalDuration > 0f)
            {
                return totalDuration;
            }

            return Mathf.Max(0.1f, Mathf.Max(ComputePresentationDuration(cameraTrackEndTime), ComputeDialogueDuration()));
        }

        internal float ComputePresentationDuration(float cameraTrackEndTime)
        {
            bool cinematic = !IsOverlayPlayback;
            float maxTime = cinematic ? cameraTrackEndTime : 0f;

            foreach (var cue in actorTrack)
                if (cue != null) maxTime = Mathf.Max(maxTime, cue.time + cue.duration);
            foreach (var cue in musicTrack)
                if (cue != null) maxTime = Mathf.Max(maxTime, cue.time + cue.duration);

            if (cinematic && blackouts != null)
            {
                for (int i = 0; i < blackouts.Count; i++)
                {
                    CutsceneBlackout bo = blackouts[i];
                    if (bo != null)
                    {
                        maxTime = Mathf.Max(maxTime, bo.EndTime);
                    }
                }
            }

            if (subtitles != null)
            {
                for (int i = 0; i < subtitles.Count; i++)
                {
                    CutsceneSubtitle sub = subtitles[i];
                    if (sub != null)
                    {
                        maxTime = Mathf.Max(maxTime, sub.startTime + Mathf.Max(0f, sub.duration));
                    }
                }
            }

            if (cinematic && screenFades != null)
            {
                for (int i = 0; i < screenFades.Count; i++)
                {
                    CutsceneScreenFade fade = screenFades[i];
                    if (fade != null)
                    {
                        maxTime = Mathf.Max(maxTime, fade.startTime + Mathf.Max(0f, fade.duration) + Mathf.Max(0f, fade.holdDuration));
                    }
                }
            }

            if (events != null)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    CutsceneEventMarker ev = events[i];
                    if (ev != null)
                    {
                        float shakeDuration = cinematic && ev.shakeMagnitude > 0f ? Mathf.Max(0f, ev.shakeDuration) : 0f;
                        maxTime = Mathf.Max(maxTime, ev.time + shakeDuration);
                    }
                }
            }

            if (audioTrack != null)
            {
                foreach (CutsceneAudioCue cue in audioTrack)
                {
                    if (cue?.IsValid == true)
                    {
                        maxTime = Mathf.Max(maxTime, cue.time);
                    }
                }
            }

            return maxTime;
        }

        internal float ComputeDialogueDuration()
        {
            float maxTime = 0f;
            if (dialogues != null)
            {
                foreach (CutsceneDialogue dialogue in dialogues)
                {
                    if (dialogue != null)
                    {
                        maxTime = Mathf.Max(maxTime, dialogue.EndTime);
                    }
                }
            }
            return maxTime;
        }
    }
}
