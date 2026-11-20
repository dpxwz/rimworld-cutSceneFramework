using Verse;

namespace CutsceneFramework
{
    /// <summary>为随 Mod 分发的字体提供可在演出中引用的名称。</summary>
    public sealed class CutsceneFontDef : Def
    {
        /// <summary>本 Def 所属 Mod 的 Fonts 目录中的 OTF 或 TTF 文件名。</summary>
        [NoTranslate]
        public string fontFile;
    }
}
