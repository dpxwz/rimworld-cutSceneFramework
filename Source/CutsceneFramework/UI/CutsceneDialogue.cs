using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// RPG 式文本框定义：
    /// 带有精致边框底板、可选角色名牌、可选 Pawn 实时肖像或自定义贴图立绘、富文本安全打字机效果，
    /// 支持放置在屏幕任意位置或世界目标旁，可配置为手动推进、超时自动推进或非阻塞定时显示。
    /// </summary>
    public class CutsceneDialogue
    {
        /// <summary>在对话时间轴上触发的秒数。</summary>
        public float startTime = 0f;

        /// <summary>
        /// 持续秒数：
        /// - 当 waitForInput=false 时，表示文本框自动显示的秒数（默认若 <=0 则按 3.5 秒计）。
        /// - 当 waitForInput=true 时，对话在 startTime 开始显示，在 startTime + duration 暂停时间轴等待推进。
        ///   默认暂停整场时间轴，启用 independentDialogueTimeline 时仅暂停对话时间轴。
        /// </summary>
        public float duration = 0f;

        /// <summary>是否暂停时间轴等待手动或超时推进。</summary>
        public bool waitForInput = true;

        /// <summary>
        /// 是否允许玩家补全文字或推进对话。仅对话叠层点击框内，电影式过场还支持空格和回车。
        /// 当 waitForInput 为 true 且关闭交互时，必须设置正数的 autoAdvanceTimeout。
        /// </summary>
        public bool allowInteraction = true;

        /// <summary>
        /// 对话自动推进前等待的真实秒数，在时间轴因该句暂停且全文显示后开始计时。
        /// 仅在 waitForInput 为 true 且此值大于 0 时生效。
        /// </summary>
        public float autoAdvanceTimeout = 0f;

        /// <summary>发言人显示名（若为空且设置了 speakerKey，会自动从 CutsceneContext 获取对应角色名）。</summary>
        public string speaker;

        /// <summary>关联 CutsceneContext 中的发言人键名（用于动态拉取 Pawn 实时肖像与角色名）。</summary>
        public string speakerKey;

        /// <summary>对话正文（支持富文本与 {VAR} 变量替换）。</summary>
        public string text;

        /// <summary>静态立绘/头像贴图路径（ContentFinder<Texture2D> 路径，可选；若绑定了 Pawn 则优先或回退使用）。</summary>
        public string portraitPath;

        /// <summary>头像显示位置（None / Left / Right）。</summary>
        public DialoguePortraitSide portraitSide = DialoguePortraitSide.Left;

        /// <summary>若使用 Pawn 实时头像，角色的朝向（默认朝南正面 Rot4.South）。</summary>
        public Rot4 portraitRotation = Rot4.South;

        /// <summary>Pawn 实时头像缩放倍率。</summary>
        public float portraitZoom = 1.15f;

        /// <summary>屏幕定位锚点预设（默认底部居中经典 RPG 对话框）。</summary>
        public CutsceneScreenAnchor anchor = CutsceneScreenAnchor.BottomCenter;

        /// <summary>
        /// 可选归一化屏幕坐标 (0..1, 0..1)。只要 x、y >= 0，即可把 RPG 文本框摆在屏幕任意位置。
        /// </summary>
        public Vector2 screenPos = new Vector2(-1f, -1f);

        /// <summary>像素级微调偏移。</summary>
        public Vector2 pixelOffset = Vector2.zero;

        /// <summary>可选世界目标投影（如将 RPG 小对话框挂在地图某角色或建筑旁）。</summary>
        public CutsceneTargetSpec worldTarget;

        /// <summary>文本框宽度（<= 1.0 表示屏幕宽度比例，> 1.0 表示固定像素宽度）。</summary>
        public float boxWidth = 0.68f;

        /// <summary>文本框最小高度（像素，内容多时会自动增高）。</summary>
        public float boxMinHeight = 138f;

        /// <summary>正文和发言人名牌的包内字体 Def 名或系统字体名称，留空时继承演出字体。</summary>
        [NoTranslate]
        public string font;

        /// <summary>正文字号。</summary>
        public int fontSize = 20;

        /// <summary>发言人名牌字号。</summary>
        public int speakerFontSize = 18;

        /// <summary>打字机速度（每秒字符数；<= 0 表示瞬间显示全文）。</summary>
        public float typewriterCharsPerSec = 40f;

        /// <summary>打字机跳字音效 DefName（可选，留空则静音）。</summary>
        [NoTranslate]
        public string tickSoundDefName = CutsceneSounds.TypewriterTick;

        /// <summary>文本框背景色。</summary>
        public Color backgroundColor = new Color(0.06f, 0.08f, 0.11f, 0.92f);

        /// <summary>文本框外框色。</summary>
        public Color borderColor = new Color(0.55f, 0.62f, 0.72f, 0.92f);

        /// <summary>名牌与装饰强调色。</summary>
        public Color accentColor = new Color(0.88f, 0.73f, 0.38f, 1f);

        /// <summary>正文颜色。</summary>
        public Color textColor = new Color(0.95f, 0.96f, 0.98f, 1f);

        public float EffectiveAutoDuration => duration > 0f ? duration : 3.5f;

        internal bool HasInvalidAdvanceTimeout =>
            waitForInput && !allowInteraction && (!float.IsFinite(autoAdvanceTimeout) || autoAdvanceTimeout <= 0f);

        internal float EndTime => startTime + (waitForInput ? Mathf.Max(0f, duration) : EffectiveAutoDuration);
    }
}
