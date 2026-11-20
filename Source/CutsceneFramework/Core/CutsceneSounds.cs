using Verse;
using Verse.Sound;

namespace CutsceneFramework
{
    /// <summary>内置过场音效的 SoundDef 名称和即时播放接口。</summary>
    public static class CutsceneSounds
    {
        public const string DeepImpact = "CF_DeepImpact";
        public const string LowBoom = "CF_LowBoom";
        public const string TypewriterTick = "CF_TypewriterTick";

        /// <summary>在当前镜头上播放一次音效。找不到指定的 SoundDef 时返回 false。</summary>
        public static bool PlayOneShot(string soundDefName)
        {
            SoundDef sound = Resolve(soundDefName);
            if (sound == null)
            {
                return false;
            }

            sound.PlayOneShotOnCamera();
            return true;
        }

        internal static SoundDef Resolve(string soundDefName)
        {
            return string.IsNullOrWhiteSpace(soundDefName)
                ? null
                : DefDatabase<SoundDef>.GetNamedSilentFail(soundDefName.Trim());
        }
    }
}
