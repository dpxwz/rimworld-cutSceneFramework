using RimWorld;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    public enum CutscenePlaybackMode
    {
        Cinematic,
        DialogueOverlay,
        /// <summary>
        /// Ace Combat 风格顶部字幕叠层模式：默认不暂停游戏直接叠加显示，且所有字幕默认使用 AceCombat 样式预设。
        /// </summary>
        AceCombatOverlay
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
        WorldTarget,
        /// <summary>按字幕样式自动选择默认锚点（普通字幕为 BottomCenter，Ace Combat 风格字幕为 TopCenter）。</summary>
        Auto
    }

    /// <summary>
    /// 字幕预设样式。
    /// </summary>
    public enum CutsceneSubtitleStyle
    {
        /// <summary>默认电影式无背景字幕。</summary>
        Default,
        /// <summary>
        /// Ace Combat（皇牌空战）风格顶部无线电字幕预设：
        /// 默认不暂停游戏直接叠层显示在顶部居中；第一行呼号与第二行外框（默认 &lt;&lt; &gt;&gt;）使用红/蓝/绿强调色，第二行正文默认为白色。
        /// </summary>
        AceCombat
    }

    /// <summary>
    /// Ace Combat 风格顶部字幕的第一行呼号与第二行外框（默认 &lt;&lt; &gt;&gt;）配色预设。
    /// 风格上推荐：
    /// - Red（红色）：敌人 / 敌对单位
    /// - Blue（蓝色）：玩家殖民者 / 我方单位
    /// - Green（绿色）：盟友 / 友军单位
    /// </summary>
    public enum AceCombatSubtitleColor
    {
        /// <summary>蓝色（风格上推荐用于玩家殖民者 / 我方单位）。</summary>
        Blue,
        /// <summary>红色（风格上推荐用于敌人 / 敌对单位）。</summary>
        Red,
        /// <summary>绿色（风格上推荐用于盟友 / 友军单位）。</summary>
        Green
    }

    /// <summary>
    /// Ace Combat 风格顶部字幕配色工具。
    /// 风格上推荐：敌人用红色（Red），玩家殖民者用蓝色（Blue），盟友用绿色（Green）。
    /// </summary>
    public static class AceCombatSubtitleColors
    {
        /// <summary>蓝色：风格上推荐用于玩家殖民者 / 我方单位（Ace Combat 标志性战术青蓝）。</summary>
        public static readonly Color Blue = new Color(0.29f, 0.78f, 0.98f, 1f);

        /// <summary>红色：风格上推荐用于敌人 / 敌对单位。</summary>
        public static readonly Color Red = new Color(0.98f, 0.30f, 0.30f, 1f);

        /// <summary>绿色：风格上推荐用于盟友 / 友军单位。</summary>
        public static readonly Color Green = new Color(0.30f, 0.90f, 0.48f, 1f);

        public static Color Resolve(AceCombatSubtitleColor color)
        {
            switch (color)
            {
                case AceCombatSubtitleColor.Red:
                    return Red;
                case AceCombatSubtitleColor.Green:
                    return Green;
                case AceCombatSubtitleColor.Blue:
                default:
                    return Blue;
            }
        }

        /// <summary>
        /// 按推荐风格根据阵营推断颜色：玩家殖民者用蓝色，敌对势力用红色，盟友/友方用绿色。
        /// </summary>
        public static AceCombatSubtitleColor ForFaction(Faction faction)
        {
            if (faction == null || faction.IsPlayer)
            {
                return AceCombatSubtitleColor.Blue;
            }
            Faction playerFaction = Faction.OfPlayerSilentFail;
            if (playerFaction != null && faction.HostileTo(playerFaction))
            {
                return AceCombatSubtitleColor.Red;
            }
            return AceCombatSubtitleColor.Green;
        }

        /// <summary>
        /// 按推荐风格根据 Pawn 所属阵营推断颜色：玩家殖民者用蓝色，敌人用红色，盟友用绿色。
        /// </summary>
        public static AceCombatSubtitleColor ForPawn(Pawn pawn)
        {
            return ForFaction(pawn?.Faction);
        }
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
