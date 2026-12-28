using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 电影式无背景字幕定义：
    /// 无面板背景，自带清晰描边与柔和投影，支持放置在屏幕任意位置（预设锚点、0..1 归一化坐标或世界目标投影）。
    /// </summary>
    public class CutsceneSubtitle
    {
        /// <summary>字幕预设样式（Default 为普通无背景电影字幕；AceCombat 为皇牌空战风格顶部无线电字幕）。</summary>
        public CutsceneSubtitleStyle style = CutsceneSubtitleStyle.Default;

        /// <summary>起始显示秒数。</summary>
        public float startTime = 0f;

        /// <summary>总持续秒数（含淡入与淡出时长）。</summary>
        public float duration = 3f;

        /// <summary>淡入秒数。</summary>
        public float fadeIn = 0.35f;

        /// <summary>淡出秒数。</summary>
        public float fadeOut = 0.35f;

        /// <summary>
        /// Ace Combat 风格第一行呼号/发言人名称（支持 {VAR} 变量替换）。
        /// 若留空且设置了 speakerKey，将自动从 CutsceneContext 解析对应角色名。
        /// </summary>
        public string speaker;

        /// <summary>关联 CutsceneContext 中的发言人键名（用于 Ace Combat 风格自动拉取角色名作为第一行呼号）。</summary>
        [NoTranslate]
        public string speakerKey;

        /// <summary>主字幕文本（支持富文本标签与 {VAR} 上下文变量替换；在 Ace Combat 风格下作为第二行正文）。</summary>
        public string text;

        /// <summary>可选副字幕文本（例如双语字幕、时间地点小字）。</summary>
        public string subText;

        /// <summary>
        /// Ace Combat 风格第一行呼号与第二行外框（默认 &lt;&lt; &gt;&gt;）配色。
        /// 风格上推荐：敌人用 Red（红色），玩家殖民者用 Blue（蓝色），盟友用 Green（绿色）。
        /// </summary>
        public AceCombatSubtitleColor aceCombatColor = AceCombatSubtitleColor.Blue;

        /// <summary>可选自定义 Ace Combat 强调色（当 Alpha &gt; 0 时覆盖 aceCombatColor 预设）。</summary>
        public Color aceCombatAccentColor = Color.clear;

        /// <summary>Ace Combat 风格第二行左侧外框符号（默认 "&lt;&lt;"，可显式更换或设为空字符串隐藏）。</summary>
        [NoTranslate]
        public string bracketLeft = "<<";

        /// <summary>Ace Combat 风格第二行右侧外框符号（默认 "&gt;&gt;"，可显式更换或设为空字符串隐藏）。</summary>
        [NoTranslate]
        public string bracketRight = ">>";

        /// <summary>屏幕锚点预设（Auto 会按样式自动选择：普通字幕 BottomCenter，Ace Combat 风格 TopCenter）。</summary>
        public CutsceneScreenAnchor anchor = CutsceneScreenAnchor.Auto;

        /// <summary>
        /// 可选归一化屏幕坐标 (0..1, 0..1)，左上角为 (0,0)，右下角为 (1,1)。
        /// 只要 x、y 均 >= 0，即可将字幕放置在屏幕任意指定坐标处！
        /// </summary>
        public Vector2 screenPos = new Vector2(-1f, -1f);

        /// <summary>在锚点或 screenPos 基础上附加的像素偏移量。</summary>
        public Vector2 pixelOffset = Vector2.zero;

        /// <summary>可选世界空间目标：若设置，则字幕会实时跟随该世界坐标投影到屏幕位置。</summary>
        public CutsceneTargetSpec worldTarget;

        /// <summary>字幕最大排版宽度（若 <= 1.0 则视为屏幕宽度比例，> 1.0 视为像素宽度）。</summary>
        public float maxWidth = 0.78f;

        /// <summary>主副字幕的包内字体 Def 名或系统字体名称，留空时继承演出字体。</summary>
        [NoTranslate]
        public string font;

        /// <summary>主字幕像素字号（Waylith FreeType 矢量渲染，支持任意字号如 20、26、36）。</summary>
        public int fontSize = 25;

        /// <summary>Ace Combat 风格第一行呼号字号（<= 0 时自动按主字号约 84% 计算）。</summary>
        public int speakerFontSize = 0;

        /// <summary>副字幕像素字号。</summary>
        public int subFontSize = 18;

        /// <summary>字体样式（Normal / Bold / Italic / BoldAndItalic）。</summary>
        public FontStyle fontStyle = FontStyle.Normal;

        /// <summary>主副字幕在排版区域内的对齐方式。逐字显现时，MiddleLeft 固定左端，MiddleRight 固定右端。</summary>
        public TextAnchor alignment = TextAnchor.MiddleCenter;

        /// <summary>主字幕颜色。</summary>
        public Color color = Color.white;

        /// <summary>阴影与描边颜色。</summary>
        public Color shadowColor = new Color(0f, 0f, 0f, 0.92f);

        /// <summary>主副字幕各自每秒显现字数（<= 0 表示整句直接淡入）。</summary>
        public float typewriterCharsPerSec = 0f;

        /// <summary>打字机音效 DefName，留空则静音。</summary>
        [NoTranslate]
        public string tickSoundDefName = CutsceneSounds.TypewriterTick;

        /// <summary>
        /// 创建一个 Ace Combat 风格顶部无线电字幕条目。
        /// 风格上推荐：敌人用 Red（红色），玩家殖民者用 Blue（蓝色），盟友用 Green（绿色）。
        /// </summary>
        public static CutsceneSubtitle CreateAceCombat(
            string speaker,
            string text,
            AceCombatSubtitleColor color = AceCombatSubtitleColor.Blue,
            float startTime = 0f,
            float duration = 4f,
            string bracketLeft = "<<",
            string bracketRight = ">>",
            string speakerKey = null,
            Color? textColor = null,
            Color? customAccentColor = null,
            CutsceneScreenAnchor anchor = CutsceneScreenAnchor.TopCenter,
            Vector2? screenPos = null,
            int fontSize = 25,
            int speakerFontSize = 0,
            float fadeIn = 0.25f,
            float fadeOut = 0.35f,
            float typewriterCharsPerSec = 0f)
        {
            return new CutsceneSubtitle
            {
                style = CutsceneSubtitleStyle.AceCombat,
                startTime = startTime,
                duration = duration,
                fadeIn = fadeIn,
                fadeOut = fadeOut,
                speaker = speaker,
                speakerKey = speakerKey,
                text = text,
                aceCombatColor = color,
                aceCombatAccentColor = customAccentColor ?? Color.clear,
                bracketLeft = bracketLeft,
                bracketRight = bracketRight,
                anchor = anchor,
                screenPos = screenPos ?? new Vector2(-1f, -1f),
                fontSize = fontSize,
                speakerFontSize = speakerFontSize,
                color = textColor ?? Color.white,
                typewriterCharsPerSec = typewriterCharsPerSec
            };
        }

        internal Color ResolveAceCombatAccentColor()
        {
            return aceCombatAccentColor.a > 0.001f
                ? aceCombatAccentColor
                : AceCombatSubtitleColors.Resolve(aceCombatColor);
        }
    }
}
