using UnityEngine;

namespace CutsceneFramework
{
    public enum CutscenePlaybackMode
    {
        Cinematic,
        DialogueOverlay
    }

    /// <summary>仅对话叠层开始播放时的倍速策略。</summary>
    public enum DialogueOverlaySpeed
    {
        UseModSetting,
        KeepCurrent,
        Normal,
        Pause
    }

    /// <summary>
    /// 过场动画结束的原因。
    /// </summary>
    public enum CutsceneEndReason
    {
        /// <summary>正常播放完毕。</summary>
        Completed,
        /// <summary>玩家按下 ESC 主动跳过/退出。</summary>
        CancelledByUser,
        /// <summary>被新的过场动画或外部 Stop 调用中断。</summary>
        Interrupted,
        /// <summary>地图切换、读档或退出到主菜单导致安全中止。</summary>
        StateInvalidated
    }

    /// <summary>
    /// 镜头轨迹插值模式。
    /// </summary>
    public enum CameraTrajectoryMode
    {
        /// <summary>分段关键帧模式（每段独立起止与缓动曲线）。</summary>
        Keyframes,
        /// <summary>连续平滑曲线轨迹模式（Centripetal Catmull-Rom 样条曲线穿过所有航点）。</summary>
        CatmullRomSpline
    }

    /// <summary>
    /// 镜头目标解析模式。
    /// </summary>
    public enum CutsceneTargetMode
    {
        /// <summary>自动根据已填写字段推断（targetKey > cell > worldPos > normalizedPos > CurrentCamera）。</summary>
        Auto,
        /// <summary>触发过场动画那一刻的镜头位置。</summary>
        CurrentCamera,
        /// <summary>地图格坐标（IntVec3）。</summary>
        MapCell,
        /// <summary>地图归一化比例坐标（0..1，如 (0.5, 0.5) 为当前地图正中心）。</summary>
        NormalizedMapPos,
        /// <summary>通过 CutsceneContext 绑定的动态目标键名（支持实时跟随 Pawn/Thing 或坐标）。</summary>
        TargetKey,
        /// <summary>精确世界坐标（Vector3）。</summary>
        WorldPos
    }

    /// <summary>
    /// 屏幕定位锚点预设（字幕与 RPG 文本框通用，也可用 screenPos 归一化坐标覆盖到任意位置）。
    /// </summary>
    public enum CutsceneScreenAnchor
    {
        BottomCenter,
        TopCenter,
        Center,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        /// <summary>使用自定义归一化屏幕坐标 screenPos (0..1, 0..1)。</summary>
        CustomNormalized,
        /// <summary>跟随世界目标投影到屏幕坐标（如头顶气泡/角色旁字幕）。</summary>
        WorldTarget
    }

    /// <summary>
    /// RPG 文本框头像位置。
    /// </summary>
    public enum DialoguePortraitSide
    {
        None,
        Left,
        Right
    }

    /// <summary>
    /// 缓动曲线枚举。
    /// </summary>
    public enum CutsceneEasing
    {
        Linear,
        SmoothStep,
        SmootherStep,
        EaseInQuad,
        EaseOutQuad,
        EaseInOutQuad,
        EaseInCubic,
        EaseOutCubic,
        EaseInOutCubic,
        EaseInOutSine
    }

    /// <summary>
    /// 缓动函数计算工具。
    /// </summary>
    public static class CutsceneEasingUtility
    {
        public static float Evaluate(CutsceneEasing easing, float t)
        {
            t = Mathf.Clamp01(t);
            switch (easing)
            {
                case CutsceneEasing.Linear:
                    return t;
                case CutsceneEasing.SmoothStep:
                    return t * t * (3f - 2f * t);
                case CutsceneEasing.SmootherStep:
                    return t * t * t * (t * (t * 6f - 15f) + 10f);
                case CutsceneEasing.EaseInQuad:
                    return t * t;
                case CutsceneEasing.EaseOutQuad:
                    return 1f - (1f - t) * (1f - t);
                case CutsceneEasing.EaseInOutQuad:
                    return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
                case CutsceneEasing.EaseInCubic:
                    return t * t * t;
                case CutsceneEasing.EaseOutCubic:
                    return 1f - Mathf.Pow(1f - t, 3f);
                case CutsceneEasing.EaseInOutCubic:
                    return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
                case CutsceneEasing.EaseInOutSine:
                    return -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f;
                default:
                    return t;
            }
        }
    }
}
