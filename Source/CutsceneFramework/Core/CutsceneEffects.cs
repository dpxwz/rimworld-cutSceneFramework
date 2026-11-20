using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 黑屏 / 渐变黑屏与黑屏转场定义（CutsceneBlackout）：
    /// 支持瞬间黑屏（fadeIn=0）、渐变黑屏（fadeIn&gt;0 -> holdDuration -> fadeOut&gt;0）、黑屏直至演出结束（stayUntilEnd=true），
    /// 且黑屏期间镜头完全可以自由移动或瞬间切镜（既可通过 cameraTrack 驱动，也可直接在此节点内联填写 cameraTo）。
    /// </summary>
    public class CutsceneBlackout
    {
        /// <summary>黑屏开始的时刻（秒）。</summary>
        public float startTime = 0f;

        /// <summary>渐入黑屏时长（秒）。设为 0 表示瞬间黑屏；> 0 表示从透明平滑渐变到黑屏。</summary>
        public float fadeIn = 0.5f;

        /// <summary>全黑保持时长（秒）。</summary>
        public float holdDuration = 0.8f;

        /// <summary>从黑屏渐亮恢复画面的时长（秒）。设为 0 表示瞬间亮屏。</summary>
        public float fadeOut = 0.5f;

        /// <summary>是否保持黑屏直到整段过场动画结束（常用于闭幕渐黑收尾，设为 true 时忽略 fadeOut）。</summary>
        public bool stayUntilEnd = false;

        /// <summary>最大遮罩不透明度（0..1，默认 1.0 为完全纯黑不透光；也可设如 0.75 做半黑压暗）。</summary>
        public float maxAlpha = 1f;

        /// <summary>黑屏颜色（默认纯黑 (0,0,0,1)，也可改为白色做闪白转场）。</summary>
        public Color color = Color.black;

        /// <summary>渐变缓动曲线（若未单独覆盖淡入/淡出缓动，统一使用此曲线）。</summary>
        public CutsceneEasing easing = CutsceneEasing.SmoothStep;

        /// <summary>
        /// 是否连同字幕、RPG 对话框和宽银幕黑边一起遮盖：
        /// - false（默认）：遮住整个游戏世界画面，但允许在黑屏之上显示无背景电影字幕或 RPG 对话框（如黑底白字转场幕间词）；
        /// - true：完全覆盖所有字幕与对话框。
        /// </summary>
        public bool coverOverlays = false;

        // ==================== 可选：黑屏期间内联镜头位置改变 ====================

        /// <summary>
        /// 可选：在黑屏期间将镜头切换或移动到该目标位置（除了用 cameraTrack 控制镜头外，也可直接在此一键配置黑屏换镜）。
        /// </summary>
        public CutsceneTargetSpec cameraTo;

        /// <summary>
        /// 可选：若希望黑屏瞬间先跳到某起点，再在黑屏/渐亮期间平滑运镜至 cameraTo，可指定 cameraFrom。
        /// </summary>
        public CutsceneTargetSpec cameraFrom;

        /// <summary>可选：黑屏换镜后的目标正交尺寸 size（> 0 生效）。</summary>
        public float cameraSize = -1f;

        /// <summary>可选：黑屏换镜后的目标放大倍率 zoom（> 0 生效，如 2.0 表示 2 倍放大）。</summary>
        public float cameraZoom = -1f;

        /// <summary>可选：cameraFrom 对应的起始正交尺寸 size。</summary>
        public float cameraFromSize = -1f;

        /// <summary>可选：cameraFrom 对应的起始放大倍率 zoom。</summary>
        public float cameraFromZoom = -1f;

        /// <summary>
        /// 镜头在黑屏开始后多久执行切换/移动（秒）：
        /// 默认 -1 表示自动在 fadeIn 完成、画面刚进入 100% 全黑的那一刻执行，玩家完全看不见跳变痕迹！
        /// </summary>
        public float cameraMoveDelay = -1f;

        /// <summary>
        /// 黑屏期间镜头移动耗时（秒）：
        /// - 0（默认）：在全黑掩护下瞬间切镜到位；
        /// - > 0：在黑屏保持/渐亮期间用指定秒数平滑运镜（实现“画面渐亮时镜头已在平滑推进”的电影感）。
        /// </summary>
        public float cameraMoveDuration = 0f;

        /// <summary>当 cameraMoveDuration > 0 时使用的运镜缓动曲线。</summary>
        public CutsceneEasing cameraEasing = CutsceneEasing.SmootherStep;

        public float TotalSpan => Mathf.Max(0f, fadeIn) + Mathf.Max(0f, holdDuration) + (stayUntilEnd ? 0f : Mathf.Max(0f, fadeOut));

        public float EndTime => startTime + TotalSpan;

        public bool HasInlineCameraChange => cameraTo != null || cameraFrom != null || cameraSize > 0f || cameraZoom > 0f;

        public CameraKeyframe CreateInlineCameraKeyframe()
        {
            if (!HasInlineCameraChange)
            {
                return null;
            }

            float delay = cameraMoveDelay >= 0f ? cameraMoveDelay : Mathf.Max(0f, fadeIn);
            float moveStart = Mathf.Max(0f, startTime + delay);
            float moveDur = Mathf.Max(0f, cameraMoveDuration);

            return new CameraKeyframe
            {
                startTime = moveStart,
                duration = moveDur,
                cut = moveDur <= 0.0001f || cameraFrom != null,
                from = cameraFrom,
                to = cameraTo,
                fromSize = cameraFromSize,
                fromZoom = cameraFromZoom,
                size = cameraSize,
                zoom = cameraZoom,
                easing = cameraEasing
            };
        }

        public Color EvaluateColor(float time)
        {
            if (time < startTime)
            {
                return Color.clear;
            }

            float fi = Mathf.Max(0f, fadeIn);
            float hold = Mathf.Max(0f, holdDuration);
            float fo = Mathf.Max(0f, fadeOut);
            float peak = Mathf.Clamp01(maxAlpha) * color.a;

            float fadeInEnd = startTime + fi;
            float holdEnd = fadeInEnd + hold;

            // 1. 渐入黑屏阶段
            if (time < fadeInEnd)
            {
                float t = fi <= 0.0001f ? 1f : (time - startTime) / fi;
                float a = peak * CutsceneEasingUtility.Evaluate(easing, t);
                return new Color(color.r, color.g, color.b, a);
            }

            // 2. 全黑保持阶段（或保持至演出结束）
            if (stayUntilEnd || time <= holdEnd)
            {
                return new Color(color.r, color.g, color.b, peak);
            }

            // 3. 渐出恢复阶段
            float fadeOutEnd = holdEnd + fo;
            if (time < fadeOutEnd)
            {
                float t = fo <= 0.0001f ? 1f : (time - holdEnd) / fo;
                float a = peak * (1f - CutsceneEasingUtility.Evaluate(easing, t));
                return new Color(color.r, color.g, color.b, a);
            }

            return Color.clear;
        }
    }

    /// <summary>
    /// 通用单段屏幕颜色渐变遮罩（如自定义起止色渐变、闪白等）。
    /// </summary>
    public class CutsceneScreenFade
    {
        public float startTime = 0f;
        public float duration = 0.6f;

        /// <summary>渐变到达 toColor 后额外保持的秒数（默认 0）。</summary>
        public float holdDuration = 0f;

        public Color fromColor = new Color(0f, 0f, 0f, 1f);
        public Color toColor = new Color(0f, 0f, 0f, 0f);
        public CutsceneEasing easing = CutsceneEasing.SmoothStep;

        /// <summary>是否覆盖在字幕与 RPG 文本框之上（默认 false）。</summary>
        public bool coverOverlays = false;
    }

    /// <summary>在演出时间轴的指定时刻开始播放一次音频。</summary>
    public class CutsceneAudioCue
    {
        /// <summary>从演出开始计算的秒数。</summary>
        public float time;

        /// <summary>单次播放的 SoundDef 名称。</summary>
        [NoTranslate]
        public string soundDefName;

        internal bool IsValid => float.IsFinite(time) && time >= 0f && !string.IsNullOrWhiteSpace(soundDefName);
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
