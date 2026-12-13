using System;
using System.Collections.Generic;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 触发过场动画时传入的运行时上下文：
    /// 用于绑定动态镜头目标（Pawn / Thing / 坐标）、动态发言人头像与名字、文本占位符变量以及生命周期回调。
    /// </summary>
    public class CutsceneContext
    {
        private readonly Dictionary<string, LocalTargetInfo> localTargets = new Dictionary<string, LocalTargetInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Vector3> worldPositions = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Pawn> speakerPawns = new Dictionary<string, Pawn>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Texture2D> speakerPortraits = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> speakerNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> textVariables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        internal CutsceneContext CopyForStage()
        {
            var copy = new CutsceneContext
            {
                RestoreCameraOverride = RestoreCameraOverride, RestoreTimeSpeedOverride = RestoreTimeSpeedOverride,
                AllowEscSkipOverride = AllowEscSkipOverride, OnCompleted = OnCompleted, OnCancelled = OnCancelled,
                OnFinished = OnFinished, OnEvent = OnEvent
            };
            foreach (var pair in localTargets) copy.localTargets.Add(pair.Key, pair.Value);
            foreach (var pair in worldPositions) copy.worldPositions.Add(pair.Key, pair.Value);
            foreach (var pair in speakerPawns) copy.speakerPawns.Add(pair.Key, pair.Value);
            foreach (var pair in speakerPortraits) copy.speakerPortraits.Add(pair.Key, pair.Value);
            foreach (var pair in speakerNames) copy.speakerNames.Add(pair.Key, pair.Value);
            foreach (var pair in textVariables) copy.textVariables.Add(pair.Key, pair.Value);
            return copy;
        }

        internal void BindActor(string id, Pawn pawn, string name)
        {
            localTargets.Remove(id);
            speakerPortraits.Remove(id);
            speakerPawns[id] = pawn;
            speakerNames[id] = name;
        }

        /// <summary>指定演出所在的地图；若为空则使用当前地图 Find.CurrentMap。</summary>
        public Map TargetMap { get; set; }

        /// <summary>覆盖 CutsceneDef.restoreCameraOnEnd（为空则遵循 Def 设置）。</summary>
        public bool? RestoreCameraOverride { get; set; }

        /// <summary>覆盖 CutsceneDef.restoreTimeSpeedOnEnd（为空则遵循 Def 设置）。</summary>
        public bool? RestoreTimeSpeedOverride { get; set; }

        /// <summary>覆盖 CutsceneDef.allowEscSkip（为空则遵循 Def 设置）。</summary>
        public bool? AllowEscSkipOverride { get; set; }

        /// <summary>过场动画正常播放完毕时触发。</summary>
        public Action OnCompleted { get; set; }

        /// <summary>过场动画被玩家按 ESC 取消时触发。</summary>
        public Action OnCancelled { get; set; }

        /// <summary>过场动画无论何种原因结束时都会触发，附带结束原因。</summary>
        public Action<CutsceneEndReason> OnFinished { get; set; }

        /// <summary>时间轴触发自定义事件标记（CutsceneEventMarker.eventId）时回调。</summary>
        public Action<string, CutsceneContext> OnEvent { get; set; }

        /// <summary>绑定一个 Thing 或 Pawn 作为命名镜头目标（若为 Pawn，还会自动注册同名发言人供 RPG 对话框使用）。</summary>
        public CutsceneContext WithTarget(string key, Thing thing)
        {
            if (string.IsNullOrEmpty(key) || thing == null)
            {
                return this;
            }
            localTargets[key] = new LocalTargetInfo(thing);
            if (TargetMap == null && thing.MapHeld != null)
            {
                TargetMap = thing.MapHeld;
            }
            if (thing is Pawn pawn)
            {
                if (!speakerPawns.ContainsKey(key))
                {
                    speakerPawns[key] = pawn;
                }
                if (!speakerNames.ContainsKey(key))
                {
                    speakerNames[key] = pawn.LabelShortCap;
                }
                if (!textVariables.ContainsKey(key))
                {
                    textVariables[key] = pawn.LabelShortCap;
                }
            }
            return this;
        }

        /// <summary>绑定一个地图格坐标作为命名镜头目标。</summary>
        public CutsceneContext WithTarget(string key, IntVec3 cell)
        {
            if (!string.IsNullOrEmpty(key) && cell.IsValid)
            {
                localTargets[key] = new LocalTargetInfo(cell);
            }
            return this;
        }

        /// <summary>绑定一个 LocalTargetInfo 作为命名镜头目标。</summary>
        public CutsceneContext WithTarget(string key, LocalTargetInfo target)
        {
            if (!string.IsNullOrEmpty(key) && target.IsValid)
            {
                localTargets[key] = target;
                if (target.Thing is Pawn pawn && !speakerPawns.ContainsKey(key))
                {
                    speakerPawns[key] = pawn;
                    speakerNames[key] = pawn.LabelShortCap;
                }
            }
            return this;
        }

        /// <summary>绑定一个精确世界坐标 Vector3 作为命名镜头目标。</summary>
        public CutsceneContext WithTarget(string key, Vector3 worldPos)
        {
            if (!string.IsNullOrEmpty(key))
            {
                worldPositions[key] = worldPos;
            }
            return this;
        }

        /// <summary>绑定 RPG 文本框的动态发言人 Pawn（自动提供实时渲染肖像与名字）。</summary>
        public CutsceneContext WithSpeaker(string speakerKey, Pawn pawn, string customDisplayName = null)
        {
            if (string.IsNullOrEmpty(speakerKey) || pawn == null)
            {
                return this;
            }
            speakerPawns[speakerKey] = pawn;
            speakerNames[speakerKey] = !string.IsNullOrEmpty(customDisplayName) ? customDisplayName : pawn.LabelShortCap;
            if (!localTargets.ContainsKey(speakerKey))
            {
                localTargets[speakerKey] = new LocalTargetInfo(pawn);
            }
            return this;
        }

        /// <summary>绑定 RPG 文本框的自定义发言人立绘贴图与显示名。</summary>
        public CutsceneContext WithSpeaker(string speakerKey, string displayName, Texture2D portrait = null)
        {
            if (string.IsNullOrEmpty(speakerKey))
            {
                return this;
            }
            if (!string.IsNullOrEmpty(displayName))
            {
                speakerNames[speakerKey] = displayName;
            }
            if (portrait != null)
            {
                speakerPortraits[speakerKey] = portrait;
            }
            return this;
        }

        /// <summary>绑定文本模板变量，字幕或对话框文本中写 {key} 会自动替换为 value。</summary>
        public CutsceneContext WithVar(string key, string value)
        {
            if (!string.IsNullOrEmpty(key))
            {
                textVariables[key] = value ?? string.Empty;
            }
            return this;
        }

        public CutsceneContext OnComplete(Action callback)
        {
            OnCompleted += callback;
            return this;
        }

        public CutsceneContext OnCancel(Action callback)
        {
            OnCancelled += callback;
            return this;
        }

        public CutsceneContext OnFinish(Action<CutsceneEndReason> callback)
        {
            OnFinished += callback;
            return this;
        }

        public CutsceneContext OnMarkerEvent(Action<string, CutsceneContext> callback)
        {
            OnEvent += callback;
            return this;
        }

        public bool TryResolveTargetPosition(string key, out Vector3 pos)
        {
            if (string.IsNullOrEmpty(key))
            {
                pos = Vector3.zero;
                return false;
            }
            if (localTargets.TryGetValue(key, out LocalTargetInfo target) && target.IsValid)
            {
                if (target.HasThing && target.Thing != null)
                {
                    Thing t = target.Thing;
                    pos = t.Spawned ? t.DrawPos : t.PositionHeld.ToVector3Shifted();
                    return true;
                }
                if (target.Cell.IsValid)
                {
                    pos = target.Cell.ToVector3Shifted();
                    return true;
                }
            }
            if (worldPositions.TryGetValue(key, out pos))
            {
                return true;
            }
            pos = Vector3.zero;
            return false;
        }

        public bool TryGetSpeakerPawn(string key, out Pawn pawn)
        {
            if (!string.IsNullOrEmpty(key))
            {
                return speakerPawns.TryGetValue(key, out pawn);
            }
            pawn = null;
            return false;
        }

        public bool TryGetSpeakerPortrait(string key, out Texture2D portrait)
        {
            if (!string.IsNullOrEmpty(key))
            {
                return speakerPortraits.TryGetValue(key, out portrait);
            }
            portrait = null;
            return false;
        }

        public bool TryGetSpeakerName(string key, out string name)
        {
            if (!string.IsNullOrEmpty(key))
            {
                return speakerNames.TryGetValue(key, out name);
            }
            name = null;
            return false;
        }

        /// <summary>将文本中的 {VAR_NAME} 占位符替换为上下文中注册的变量值。</summary>
        public string FormatText(string rawText)
        {
            if (string.IsNullOrEmpty(rawText) || textVariables.Count == 0 || rawText.IndexOf('{') < 0)
            {
                return rawText ?? string.Empty;
            }
            string result = rawText;
            foreach (KeyValuePair<string, string> kv in textVariables)
            {
                result = result.Replace("{" + kv.Key + "}", kv.Value ?? string.Empty);
            }
            return result;
        }
    }
}
