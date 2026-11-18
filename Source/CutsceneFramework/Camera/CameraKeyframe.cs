namespace CutsceneFramework
{
    /// <summary>
    /// 镜头轨道中的单个关键帧（Keyframes 模式）或路径航点（CatmullRomSpline 模式）。
    /// 缩放既支持直接指定 RimWorld 正交视口尺寸 size（默认标准值 24，越小越近），
    /// 也支持直观的放大倍率 zoom（1.0 = 标准视野，2.0 = 放大 2 倍即 size=12，0.5 = 拉远广角即 size=48）。
    /// </summary>
    public class CameraKeyframe
    {
        /// <summary>
        /// 起始秒数。设为负数（默认 -1）表示自动衔接在上一关键帧结束时刻之后。
        /// </summary>
        public float startTime = -1f;

        /// <summary>
        /// 移动/缩放持续秒数。设为 0 表示瞬间切镜（Hard Cut）。
        /// </summary>
        public float duration = 2f;

        /// <summary>
        /// 是否强制标记为镜头硬切/曲线断点（设为 true 时，在 CatmullRomSpline 模式下也会在此处断开样条切线，非常适合黑屏期间切镜）。
        /// </summary>
        public bool cut = false;

        /// <summary>
        /// 可选起始目标；为空时自动从上一关键帧终点（或初始玩家镜头位置）平滑过渡。
        /// </summary>
        public CutsceneTargetSpec from;

        /// <summary>
        /// 目标镜头位置；为空时保持当前位置（可用于原地纯缩放镜头）。
        /// </summary>
        public CutsceneTargetSpec to;

        /// <summary>
        /// 可选起始正交尺寸 RootSize（> 0 时生效）。
        /// </summary>
        public float fromSize = -1f;

        /// <summary>
        /// 可选起始放大倍率（> 0 时生效，1.0 对应标准 size=24）。
        /// </summary>
        public float fromZoom = -1f;

        /// <summary>
        /// 目标正交尺寸 RootSize（> 0 时生效；越小镜头越近，例如 10 为近景特写，24 为标准，45 为远景）。
        /// </summary>
        public float size = -1f;

        /// <summary>
        /// 目标放大倍率（> 0 时生效；例如 2.0 表示 2 倍放大特写，0.6 表示拉远广角）。若同时指定 size 与 zoom，优先使用 size。
        /// </summary>
        public float zoom = -1f;

        /// <summary>
        /// 该段镜头运动与缩放的缓动曲线。
        /// </summary>
        public CutsceneEasing easing = CutsceneEasing.SmootherStep;
    }
}
