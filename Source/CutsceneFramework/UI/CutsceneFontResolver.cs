using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityStubs.Gui;
using Verse;

namespace CutsceneFramework
{
    internal static class CutsceneFontResolver
    {
        private const string DefaultFont = "CF_SourceHanSans";
        private const int ImportSize = 16;
        private static readonly Dictionary<CutsceneFontDef, Font> BundledFonts = new Dictionary<CutsceneFontDef, Font>();
        private static readonly Dictionary<string, Font> SystemFonts = new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);

        public static Font Resolve(string itemFont, string sceneFont)
        {
            IGuiBackend backend = GuiBackend.Current;
            return backend == null ? null : Resolve(itemFont, backend) ?? Resolve(sceneFont, backend) ?? Resolve(DefaultFont, backend);
        }

        private static Font Resolve(string fontName, IGuiBackend backend)
        {
            if (string.IsNullOrWhiteSpace(fontName))
            {
                return null;
            }

            fontName = fontName.Trim();
            CutsceneFontDef bundledFont = DefDatabase<CutsceneFontDef>.GetNamedSilentFail(fontName);
            if (bundledFont != null)
            {
                if (!BundledFonts.TryGetValue(bundledFont, out Font font))
                {
                    font = LoadBundledFont(bundledFont, backend);
                    BundledFonts[bundledFont] = font;
                }
                return font;
            }

            if (!SystemFonts.TryGetValue(fontName, out Font systemFont))
            {
                systemFont = Font.CreateDynamicFontFromOSFont(fontName, ImportSize);
                // Waylith 以原版 Small 字体索引表示系统字体缺失或注册失败。
                if (systemFont != null && systemFont.GameFontIndex == (int)GameFont.Small)
                {
                    systemFont = null;
                }
                SystemFonts[fontName] = systemFont;
            }
            return systemFont;
        }

        private static Font LoadBundledFont(CutsceneFontDef definition, IGuiBackend backend)
        {
            string fileName = definition.fontFile?.Trim();
            string extension = Path.GetExtension(fileName);
            bool supportedExtension = string.Equals(extension, ".otf", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".ttf", StringComparison.OrdinalIgnoreCase);
            if (!supportedExtension || fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains(':'))
            {
                Log.Warning($"[CutsceneFramework] Font {definition.defName} requires an OTF or TTF file name in the Fonts folder.");
                return null;
            }

            List<string> loadFolders = definition.modContentPack?.foldersToLoadDescendingOrder;
            if (loadFolders != null)
            {
                foreach (string folder in loadFolders)
                {
                    string path = Path.Combine(folder, "Fonts", fileName);
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    try
                    {
                        int index = backend.RegisterFont(definition.defName, File.ReadAllBytes(path), ImportSize, renderingMode: 0);
                        if (index >= 0)
                        {
                            return new Font(definition.defName) { GameFontIndex = index };
                        }
                        Log.Warning($"[CutsceneFramework] Waylith could not register font {definition.defName} from '{path}'.");
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        Log.Warning($"[CutsceneFramework] Could not read font {definition.defName} from '{path}': {ex.Message}");
                    }
                    return null;
                }
            }

            Log.Warning($"[CutsceneFramework] Could not find Fonts/{fileName} for {definition.defName} in its Mod's active load folders.");
            return null;
        }
    }
}
