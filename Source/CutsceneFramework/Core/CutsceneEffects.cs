using UnityEngine;

namespace CutsceneFramework
{
    /// <summary>
    /// 过场画面渐变遮罩（如黑场淡入、白光闪白、转场黑屏）。
    /// </summary>
    public class CutsceneScreenFade
    {
        public float startTime = 0f;
        public float duration = 0.6f;
        public Color fromColor = new Color(0f, 0f, 0f, 1f);
        public Color toColor = new Color(0f, 0f, 0f, 0f);
        public CutsceneEasing easing = CutsceneEasing.SmoothStep;
    }

    /// <summary>
    /// 过场时间轴事件点：支持在指定秒数触发镜头震动、播放音效或向 C# 下游 Mod 抛出事件回调。
    /// </summary>
    public class CutsceneEventMarker
    {
        /// <summary>触发时刻（秒）。</summary>
        public float time = 0f;

        /// <summary>向 CutsceneContext.OnEvent 与 CutsceneManager.OnCutsceneEvent 广播的事件 ID。</summary>
        public string eventId;

        /// <summary>播放的音效 SoundDef 名称（可选）。</summary>
        public string soundDefName;

        /// <summary>镜头震动强度（> 0 时触发暂停态兼容震屏，推荐范围 0.05 ~ 0.45）。</summary>
        public float shakeMagnitude = 0f;

        /// <summary>镜头震动持续秒数。</summary>
        public float shakeDuration = 0.45f;
    }
}
