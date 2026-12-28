using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    /// <summary>
    /// 过场动画全屏图层渲染器：
    /// 负责绘制黑场渐变遮罩、宽银幕黑边（Letterbox）、任意位置的电影式无背景字幕、任意位置的 RPG 式对话框以及 ESC 提示。
    /// </summary>
    public static class CutsceneOverlayRenderer
    {
        private readonly struct StyleKey : IEquatable<StyleKey>
        {
            public readonly Font Font;
            public readonly int FontSize;
            public readonly FontStyle FontStyle;
            public readonly TextAnchor Alignment;
            public readonly bool WordWrap;

            public StyleKey(Font font, int fontSize, FontStyle fontStyle, TextAnchor alignment, bool wordWrap)
            {
                Font = font;
                FontSize = fontSize;
                FontStyle = fontStyle;
                Alignment = alignment;
                WordWrap = wordWrap;
            }

            public bool Equals(StyleKey other)
            {
                return ReferenceEquals(Font, other.Font)
                    && FontSize == other.FontSize
                    && FontStyle == other.FontStyle
                    && Alignment == other.Alignment
                    && WordWrap == other.WordWrap;
            }

            public override bool Equals(object obj) => obj is StyleKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Font?.GetHashCode() ?? 0;
                    hash = (hash * 397) ^ FontSize;
                    hash = (hash * 397) ^ (int)FontStyle;
                    hash = (hash * 397) ^ (int)Alignment;
                    hash = (hash * 397) ^ (WordWrap ? 1 : 0);
                    return hash;
                }
            }
        }

        private static readonly Dictionary<StyleKey, GUIStyle> StyleCache = new Dictionary<StyleKey, GUIStyle>();
        private static readonly Dictionary<string, Texture2D> PortraitTexCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        public static GUIStyle GetStyle(int fontSize, FontStyle fontStyle, TextAnchor alignment, bool wordWrap = true)
        {
            return GetStyle(null, fontSize, fontStyle, alignment, wordWrap);
        }

        private static GUIStyle GetStyle(Font font, int fontSize, FontStyle fontStyle, TextAnchor alignment, bool wordWrap)
        {
            int clampedSize = Mathf.Clamp(fontSize, 10, 96);
            StyleKey key = new StyleKey(font, clampedSize, fontStyle, alignment, wordWrap);
            if (StyleCache.TryGetValue(key, out GUIStyle cached))
            {
                return cached;
            }

            GameFont baseGameFont = clampedSize >= 22 ? GameFont.Medium : (clampedSize <= 13 ? GameFont.Tiny : GameFont.Small);
            GUIStyle template = Text.fontStyles != null && (int)baseGameFont < Text.fontStyles.Length
                ? Text.fontStyles[(int)baseGameFont]
                : GUI.skin.label;

            GUIStyle style = new GUIStyle(template)
            {
                font = font ?? template?.font,
                fontSize = clampedSize,
                fontStyle = fontStyle,
                alignment = alignment,
                wordWrap = wordWrap,
                richText = true,
                clipping = TextClipping.Overflow
            };
            style.normal.textColor = Color.white;
            style.hover.textColor = Color.white;
            style.active.textColor = Color.white;
            style.focused.textColor = Color.white;

            StyleCache[key] = style;
            return style;
        }

        public static void DrawScreenFade(Color fadeColor)
        {
            if (fadeColor.a <= 0.001f)
            {
                return;
            }
            Widgets.DrawBoxSolid(new Rect(-4f, -4f, UI.screenWidth + 8f, UI.screenHeight + 8f), fadeColor);
        }

        public static float DrawLetterbox(CutsceneDef def, float sessionRealElapsed, float timeRemaining, bool isWaitingForInput)
        {
            if (def == null || !def.showLetterbox || !CutsceneFrameworkMod.Settings.enableLetterbox || def.letterboxHeightRatio <= 0.001f)
            {
                return 0f;
            }

            float maxBarHeight = Mathf.Round(UI.screenHeight * Mathf.Clamp(def.letterboxHeightRatio, 0f, 0.35f));
            float fadeDur = Mathf.Max(0.01f, def.letterboxFadeDuration);
            float inFactor = Mathf.Clamp01(sessionRealElapsed / fadeDur);
            float outFactor = isWaitingForInput ? 1f : Mathf.Clamp01(timeRemaining / fadeDur);
            float factor = CutsceneEasingUtility.Evaluate(CutsceneEasing.SmoothStep, Mathf.Min(inFactor, outFactor));

            float barHeight = Mathf.Round(maxBarHeight * factor);
            if (barHeight > 0.5f)
            {
                Color black = new Color(0f, 0f, 0f, 1f);
                Widgets.DrawBoxSolid(new Rect(0f, 0f, UI.screenWidth, barHeight), black);
                Widgets.DrawBoxSolid(new Rect(0f, UI.screenHeight - barHeight, UI.screenWidth, barHeight), black);
            }
            return barHeight;
        }

        /// <summary>
        /// 绘制电影式无背景字幕（纯文字 + 四向柔化描边 + 投影，无任何底框背景）。
        /// </summary>
        public static void DrawSubtitle(
            CutsceneSubtitle sub,
            string displayMainText,
            string fullMainText,
            string formattedSubText,
            float alpha,
            float letterboxBarHeight,
            Map map,
            CutsceneContext context,
            Vector3 initialCamPos)
        {
            string resolvedSpeaker = null;
            if (sub != null)
            {
                resolvedSpeaker = !string.IsNullOrEmpty(sub.speaker)
                    ? context?.FormatText(sub.speaker) ?? sub.speaker
                    : (context != null && context.TryGetSpeakerName(sub.speakerKey, out string ctxSpeaker) ? ctxSpeaker : null);
            }

            DrawSubtitle(
                sub,
                sub?.style ?? CutsceneSubtitleStyle.Default,
                resolvedSpeaker,
                displayMainText,
                fullMainText,
                formattedSubText,
                formattedSubText,
                alpha,
                letterboxBarHeight,
                map,
                context,
                initialCamPos,
                isOverlay: false,
                defaultFont: null);
        }

        internal static void DrawSubtitle(
            CutsceneSubtitle sub,
            CutsceneSubtitleStyle effectiveStyle,
            string resolvedSpeaker,
            string displayMainText,
            string fullMainText,
            string displaySubText,
            string fullSubText,
            float alpha,
            float letterboxBarHeight,
            Map map,
            CutsceneContext context,
            Vector3 initialCamPos,
            bool isOverlay,
            string defaultFont)
        {
            if (sub == null || alpha <= 0.005f)
            {
                return;
            }

            if (effectiveStyle == CutsceneSubtitleStyle.AceCombat)
            {
                DrawAceCombatSubtitle(
                    sub,
                    resolvedSpeaker,
                    displayMainText,
                    fullMainText,
                    displaySubText,
                    fullSubText,
                    alpha,
                    letterboxBarHeight,
                    map,
                    context,
                    initialCamPos,
                    isOverlay,
                    defaultFont);
                return;
            }

            if (string.IsNullOrEmpty(fullMainText))
            {
                return;
            }

            float widthPx = sub.maxWidth <= 1.001f
                ? Mathf.Clamp(UI.screenWidth * Mathf.Clamp(sub.maxWidth, 0.1f, 0.96f), 200f, UI.screenWidth - 40f)
                : Mathf.Min(sub.maxWidth, UI.screenWidth - 40f);

            Font font = CutsceneFontResolver.Resolve(sub.font, defaultFont);
            GUIStyle mainStyle = GetStyle(font, sub.fontSize, sub.fontStyle, sub.alignment, wordWrap: true);
            float mainHeight = Mathf.Max(sub.fontSize + 8f, mainStyle.CalcHeight(new GUIContent(fullMainText), widthPx) + 4f);

            GUIStyle secondaryStyle = null;
            float secondaryHeight = 0f;
            if (!string.IsNullOrEmpty(fullSubText))
            {
                secondaryStyle = GetStyle(font, sub.subFontSize, FontStyle.Normal, sub.alignment, wordWrap: true);
                secondaryHeight = Mathf.Max(sub.subFontSize + 6f, secondaryStyle.CalcHeight(new GUIContent(fullSubText), widthPx) + 2f) + 4f;
            }

            CutsceneScreenAnchor resolvedAnchor = sub.anchor == CutsceneScreenAnchor.Auto
                ? CutsceneScreenAnchor.BottomCenter
                : sub.anchor;

            float totalHeight = mainHeight + secondaryHeight;
            Rect totalRect = ComputeOverlayRect(
                resolvedAnchor,
                sub.screenPos,
                sub.pixelOffset,
                sub.worldTarget,
                widthPx,
                totalHeight,
                letterboxBarHeight,
                defaultBottomMargin: 34f,
                map,
                context,
                initialCamPos);

            Rect mainRect = new Rect(totalRect.x, totalRect.y, totalRect.width, mainHeight);
            Color fg = new Color(sub.color.r, sub.color.g, sub.color.b, sub.color.a * alpha);
            Color sh = new Color(sub.shadowColor.r, sub.shadowColor.g, sub.shadowColor.b, sub.shadowColor.a * alpha);

            DrawShadowedBorderlessText(mainRect, displayMainText, mainStyle, fg, sh);

            if (secondaryStyle != null)
            {
                Rect subRect = new Rect(totalRect.x, mainRect.yMax + 4f, totalRect.width, secondaryHeight - 4f);
                Color subFg = new Color(sub.color.r * 0.92f, sub.color.g * 0.92f, sub.color.b * 0.92f, sub.color.a * 0.88f * alpha);
                DrawShadowedBorderlessText(subRect, displaySubText, secondaryStyle, subFg, sh);
            }
        }

        /// <summary>
        /// 绘制 Ace Combat 风格顶部无线电字幕：
        /// 第一行为红/蓝/绿强调色呼号，第二行为白色正文配同色外框（默认 &lt;&lt; &gt;&gt;，支持显式更换或隐藏）。
        /// </summary>
        private static void DrawAceCombatSubtitle(
            CutsceneSubtitle sub,
            string resolvedSpeaker,
            string displayMainText,
            string fullMainText,
            string displaySubText,
            string fullSubText,
            float alpha,
            float letterboxBarHeight,
            Map map,
            CutsceneContext context,
            Vector3 initialCamPos,
            bool isOverlay,
            string defaultFont)
        {
            bool hasSpeaker = !string.IsNullOrEmpty(resolvedSpeaker);
            bool hasBody = !string.IsNullOrEmpty(fullMainText);
            if (!hasSpeaker && !hasBody)
            {
                return;
            }

            float widthPx = sub.maxWidth <= 1.001f
                ? Mathf.Clamp(UI.screenWidth * Mathf.Clamp(sub.maxWidth, 0.1f, 0.96f), 200f, UI.screenWidth - 40f)
                : Mathf.Min(sub.maxWidth, UI.screenWidth - 40f);

            Font font = CutsceneFontResolver.Resolve(sub.font, defaultFont);
            Color accentBase = sub.ResolveAceCombatAccentColor();
            Color accentFg = new Color(accentBase.r, accentBase.g, accentBase.b, accentBase.a * alpha);
            Color bodyFg = new Color(sub.color.r, sub.color.g, sub.color.b, sub.color.a * alpha);
            Color sh = new Color(sub.shadowColor.r, sub.shadowColor.g, sub.shadowColor.b, sub.shadowColor.a * alpha);

            GUIStyle speakerStyle = null;
            float speakerHeight = 0f;
            if (hasSpeaker)
            {
                int speakerFontSize = sub.speakerFontSize > 0
                    ? sub.speakerFontSize
                    : Mathf.Clamp(Mathf.RoundToInt(sub.fontSize * 0.84f), 14, 48);
                speakerStyle = GetStyle(font, speakerFontSize, FontStyle.Bold, sub.alignment, wordWrap: true);
                speakerHeight = Mathf.Max(speakerFontSize + 6f, speakerStyle.CalcHeight(new GUIContent(resolvedSpeaker), widthPx) + 2f);
            }

            GUIStyle bodyStyle = null;
            float bodyHeight = 0f;
            string displayFramedBody = null;
            if (hasBody)
            {
                string accentHex = ToHtmlRgba(accentFg);
                string leftSegment = BuildAceCombatBracketSegment(sub.bracketLeft, accentHex, isLeft: true);
                string rightSegment = BuildAceCombatBracketSegment(sub.bracketRight, accentHex, isLeft: false);
                string fullFramedBody = leftSegment + fullMainText + rightSegment;
                displayFramedBody = leftSegment + (displayMainText ?? string.Empty) + rightSegment;

                bodyStyle = GetStyle(font, sub.fontSize, sub.fontStyle, sub.alignment, wordWrap: true);
                bodyHeight = Mathf.Max(sub.fontSize + 8f, bodyStyle.CalcHeight(new GUIContent(fullFramedBody), widthPx) + 4f);
            }

            GUIStyle secondaryStyle = null;
            float secondaryHeight = 0f;
            if (!string.IsNullOrEmpty(fullSubText))
            {
                secondaryStyle = GetStyle(font, sub.subFontSize, FontStyle.Normal, sub.alignment, wordWrap: true);
                secondaryHeight = Mathf.Max(sub.subFontSize + 6f, secondaryStyle.CalcHeight(new GUIContent(fullSubText), widthPx) + 2f) + 4f;
            }

            const float speakerToBodyGap = 2f;
            float totalHeight = speakerHeight
                + (hasSpeaker && hasBody ? speakerToBodyGap : 0f)
                + bodyHeight
                + secondaryHeight;

            CutsceneScreenAnchor resolvedAnchor = sub.anchor == CutsceneScreenAnchor.Auto
                ? CutsceneScreenAnchor.TopCenter
                : sub.anchor;

            float? topSafeYOverride = isOverlay && resolvedAnchor == CutsceneScreenAnchor.TopCenter
                ? ComputeAceCombatOverlayTopY()
                : (float?)null;

            Rect totalRect = ComputeOverlayRect(
                resolvedAnchor,
                sub.screenPos,
                sub.pixelOffset,
                sub.worldTarget,
                widthPx,
                totalHeight,
                letterboxBarHeight,
                defaultBottomMargin: 34f,
                map,
                context,
                initialCamPos,
                topSafeYOverride);

            float cursorY = totalRect.y;

            if (hasSpeaker)
            {
                Rect speakerRect = new Rect(totalRect.x, cursorY, totalRect.width, speakerHeight);
                DrawShadowedBorderlessText(speakerRect, resolvedSpeaker, speakerStyle, accentFg, sh);
                cursorY += speakerHeight + (hasBody ? speakerToBodyGap : 0f);
            }

            if (hasBody)
            {
                Rect bodyRect = new Rect(totalRect.x, cursorY, totalRect.width, bodyHeight);
                DrawShadowedBorderlessText(bodyRect, displayFramedBody, bodyStyle, bodyFg, sh);
                cursorY += bodyHeight;
            }

            if (secondaryStyle != null)
            {
                Rect subRect = new Rect(totalRect.x, cursorY + 4f, totalRect.width, secondaryHeight - 4f);
                Color subFg = new Color(sub.color.r * 0.92f, sub.color.g * 0.92f, sub.color.b * 0.92f, sub.color.a * 0.88f * alpha);
                DrawShadowedBorderlessText(subRect, displaySubText, secondaryStyle, subFg, sh);
            }
        }

        /// <summary>
        /// 绘制 RPG 式文本框（含精致底板边框、可选角色名牌、Pawn 实时肖像或贴图立绘、打字机正文与交互提示三角）。
        /// </summary>
        public static void DrawRpgDialogue(
            CutsceneDialogue dlg,
            string displayBodyText,
            string fullBodyText,
            string resolvedSpeakerName,
            Pawn speakerPawn,
            Texture2D customPortrait,
            float alpha,
            bool showContinuePrompt,
            float letterboxBarHeight,
            Map map,
            CutsceneContext context,
            Vector3 initialCamPos)
        {
            DrawRpgDialogue(dlg, displayBodyText, fullBodyText, resolvedSpeakerName, speakerPawn, customPortrait,
                alpha, showContinuePrompt, letterboxBarHeight, map, context, initialCamPos, isOverlay: false, defaultFont: null);
        }

        internal static Rect DrawRpgDialogue(
            CutsceneDialogue dlg,
            string displayBodyText,
            string fullBodyText,
            string resolvedSpeakerName,
            Pawn speakerPawn,
            Texture2D customPortrait,
            float alpha,
            bool showContinuePrompt,
            float letterboxBarHeight,
            Map map,
            CutsceneContext context,
            Vector3 initialCamPos,
            bool isOverlay,
            string defaultFont)
        {
            if (dlg == null || alpha <= 0.005f)
            {
                return default;
            }

            float boxW = dlg.boxWidth <= 1.001f
                ? Mathf.Clamp(UI.screenWidth * Mathf.Clamp(dlg.boxWidth, 0.2f, 0.95f), 320f, UI.screenWidth - 40f)
                : Mathf.Clamp(dlg.boxWidth, 240f, UI.screenWidth - 32f);

            Texture portraitTex = ResolvePortraitTexture(dlg, speakerPawn, customPortrait);
            bool hasPortrait = portraitTex != null && dlg.portraitSide != DialoguePortraitSide.None;

            const float padOuter = 18f;
            const float portraitSlotSize = 104f;
            float textAreaWidth = hasPortrait ? (boxW - padOuter * 3f - portraitSlotSize) : (boxW - padOuter * 2f);
            textAreaWidth = Mathf.Max(140f, textAreaWidth);

            Font font = CutsceneFontResolver.Resolve(dlg.font, defaultFont);
            GUIStyle bodyStyle = GetStyle(font, dlg.fontSize, FontStyle.Normal, TextAnchor.UpperLeft, wordWrap: true);
            float measuredBodyH = bodyStyle.CalcHeight(new GUIContent(fullBodyText ?? string.Empty), textAreaWidth);
            float contentMinH = hasPortrait ? (portraitSlotSize + padOuter * 2f) : dlg.boxMinHeight;
            float boxH = Mathf.Max(dlg.boxMinHeight, contentMinH, measuredBodyH + padOuter * 2f + 16f);

            Rect boxRect = ComputeOverlayRect(
                dlg.anchor,
                dlg.screenPos,
                dlg.pixelOffset,
                dlg.worldTarget,
                boxW,
                boxH,
                letterboxBarHeight,
                defaultBottomMargin: isOverlay ? 56f : 28f,
                map,
                context,
                initialCamPos);

            Color prevColor = GUI.color;

            // 1. 柔和外投影
            Color dropShadow = new Color(0f, 0f, 0f, 0.48f * alpha);
            Widgets.DrawBoxSolid(new Rect(boxRect.x + 4f, boxRect.y + 5f, boxRect.width, boxRect.height), dropShadow);

            // 2. 主底板 + 双层 RPG 边框
            Color bg = MultiplyAlpha(dlg.backgroundColor, alpha);
            Color border = MultiplyAlpha(dlg.borderColor, alpha);
            Color accent = MultiplyAlpha(dlg.accentColor, alpha);

            Widgets.DrawBoxSolid(boxRect, bg);
            DrawRectOutline(boxRect, border, 2f);

            Rect innerTrim = boxRect.ContractedBy(4f);
            DrawRectOutline(innerTrim, new Color(border.r, border.g, border.b, border.a * 0.32f), 1f);

            // 顶部精致装饰亮线
            Widgets.DrawBoxSolid(new Rect(boxRect.x + 2f, boxRect.y + 2f, boxRect.width - 4f, 2f), new Color(accent.r, accent.g, accent.b, accent.a * 0.65f));

            // 3. 角色名牌（Nameplate）
            if (!string.IsNullOrEmpty(resolvedSpeakerName))
            {
                GUIStyle speakerStyle = GetStyle(font, dlg.speakerFontSize, FontStyle.Bold, TextAnchor.MiddleCenter, wordWrap: false);
                Vector2 speakerTextSize = speakerStyle.CalcSize(new GUIContent(resolvedSpeakerName));
                float plateW = Mathf.Clamp(speakerTextSize.x + 36f, 110f, boxRect.width - 40f);
                float plateH = Mathf.Max(30f, speakerTextSize.y + 10f);
                float plateX = dlg.portraitSide == DialoguePortraitSide.Right
                    ? (boxRect.xMax - plateW - 22f)
                    : (boxRect.x + 22f);
                Rect plateRect = new Rect(plateX, boxRect.y - plateH + 5f, plateW, plateH);

                Widgets.DrawBoxSolid(new Rect(plateRect.x + 2f, plateRect.y + 3f, plateRect.width, plateRect.height), new Color(0f, 0f, 0f, 0.45f * alpha));
                Widgets.DrawBoxSolid(plateRect, new Color(bg.r * 1.2f + 0.02f, bg.g * 1.2f + 0.02f, bg.b * 1.25f + 0.03f, Mathf.Clamp01(alpha * 0.97f)));
                DrawRectOutline(plateRect, accent, 1.5f);

                DrawShadowedBorderlessText(
                    plateRect,
                    resolvedSpeakerName,
                    speakerStyle,
                    accent,
                    new Color(0f, 0f, 0f, 0.85f * alpha),
                    outlinePx: 1f);
            }

            // 4. 头像框与立绘 / Pawn 实时肖像
            Rect textRect;
            if (hasPortrait)
            {
                float portraitY = boxRect.y + (boxRect.height - portraitSlotSize) * 0.5f;
                Rect portraitRect = dlg.portraitSide == DialoguePortraitSide.Left
                    ? new Rect(boxRect.x + padOuter, portraitY, portraitSlotSize, portraitSlotSize)
                    : new Rect(boxRect.xMax - padOuter - portraitSlotSize, portraitY, portraitSlotSize, portraitSlotSize);

                Widgets.DrawBoxSolid(portraitRect, new Color(0.03f, 0.04f, 0.06f, 0.85f * alpha));
                DrawRectOutline(portraitRect, new Color(accent.r, accent.g, accent.b, accent.a * 0.55f), 1f);

                Rect texInner = portraitRect.ContractedBy(3f);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(texInner, portraitTex, ScaleMode.ScaleToFit);

                float textX = dlg.portraitSide == DialoguePortraitSide.Left
                    ? (portraitRect.xMax + padOuter)
                    : (boxRect.x + padOuter);
                textRect = new Rect(textX, boxRect.y + padOuter, textAreaWidth, boxRect.height - padOuter * 2f);
            }
            else
            {
                textRect = new Rect(boxRect.x + padOuter, boxRect.y + padOuter, textAreaWidth, boxRect.height - padOuter * 2f);
            }

            // 5. 正文（含细微文字阴影提升可读性）
            Color bodyColor = MultiplyAlpha(dlg.textColor, alpha);
            Color bodyShadow = new Color(0f, 0f, 0f, 0.75f * alpha);
            GUI.color = bodyShadow;
            GUI.Label(new Rect(textRect.x + 1f, textRect.y + 1.5f, textRect.width, textRect.height), displayBodyText ?? string.Empty, bodyStyle);
            GUI.color = bodyColor;
            GUI.Label(textRect, displayBodyText ?? string.Empty, bodyStyle);

            // 6. 等待玩家点击/空格推进的动态呼吸指示器
            if (showContinuePrompt)
            {
                float bob = Mathf.Sin(Time.realtimeSinceStartup * 6.5f) * 2.5f;
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.realtimeSinceStartup * 5f);
                GUIStyle promptStyle = GetStyle(font, 14, FontStyle.Bold, TextAnchor.MiddleRight, wordWrap: false);
                string hintLabel = isOverlay
                    ? "CF_OverlayDialogueContinueHint".Translate().ToString()
                    : ("CF_DialogueContinueHint".CanTranslate()
                        ? "CF_DialogueContinueHint".Translate().ToString()
                        : "点击 / 空格 继续 ▼");
                Rect promptRect = new Rect(boxRect.xMax - 210f, boxRect.yMax - 26f + bob, 194f, 22f);
                GUI.color = new Color(accent.r, accent.g, accent.b, alpha * pulse);
                GUI.Label(promptRect, hintLabel, promptStyle);
            }

            GUI.color = prevColor;
            return boxRect;
        }

        public static void DrawEscSkipHint(CutsceneDef def, float sessionRealElapsed, float letterboxBarHeight)
        {
            DrawEscSkipHint(def, sessionRealElapsed, letterboxBarHeight, def?.allowEscSkip == true);
        }

        internal static void DrawEscSkipHint(CutsceneDef def, float sessionRealElapsed, float letterboxBarHeight, bool allowEscSkip)
        {
            if (def == null || !allowEscSkip || !def.showEscHint || !CutsceneFrameworkMod.Settings.showEscSkipHint)
            {
                return;
            }

            // 前 4 秒清晰提示，之后柔和降为半透明不抢戏
            float baseAlpha = sessionRealElapsed < 3.5f
                ? Mathf.Clamp01(sessionRealElapsed / 0.4f) * 0.78f
                : Mathf.Lerp(0.78f, 0.32f, Mathf.Clamp01((sessionRealElapsed - 3.5f) / 1.5f));

            if (baseAlpha <= 0.01f)
            {
                return;
            }

            string hint = "CF_EscToSkipHint".CanTranslate()
                ? "CF_EscToSkipHint".Translate().ToString()
                : "[ESC] 退出过场";

            GUIStyle style = GetStyle(14, FontStyle.Normal, TextAnchor.MiddleRight, wordWrap: false);
            float y = letterboxBarHeight > 26f ? (letterboxBarHeight - 24f) * 0.5f : 14f;
            Rect rect = new Rect(UI.screenWidth - 220f, y, 202f, 24f);

            DrawShadowedBorderlessText(
                rect,
                hint,
                style,
                new Color(0.92f, 0.94f, 0.96f, baseAlpha),
                new Color(0f, 0f, 0f, baseAlpha * 0.85f),
                outlinePx: 1f);
        }

        private static Texture ResolvePortraitTexture(CutsceneDialogue dlg, Pawn speakerPawn, Texture2D customPortrait)
        {
            if (customPortrait != null)
            {
                return customPortrait;
            }

            if (!string.IsNullOrEmpty(dlg.portraitPath))
            {
                if (!PortraitTexCache.TryGetValue(dlg.portraitPath, out Texture2D loaded))
                {
                    loaded = ContentFinder<Texture2D>.Get(dlg.portraitPath, reportFailure: false);
                    PortraitTexCache[dlg.portraitPath] = loaded;
                }
                if (loaded != null)
                {
                    return loaded;
                }
            }

            if (speakerPawn != null)
            {
                return PortraitsCache.Get(
                    speakerPawn,
                    new Vector2(128f, 128f),
                    dlg.portraitRotation,
                    cameraOffset: new Vector3(0f, 0f, 0.12f),
                    cameraZoom: dlg.portraitZoom > 0f ? dlg.portraitZoom : 1.15f);
            }

            return null;
        }

        private static Rect ComputeOverlayRect(
            CutsceneScreenAnchor anchor,
            Vector2 normalizedScreenPos,
            Vector2 pixelOffset,
            CutsceneTargetSpec worldTarget,
            float width,
            float height,
            float letterboxBarHeight,
            float defaultBottomMargin,
            Map map,
            CutsceneContext context,
            Vector3 initialCamPos,
            float? topSafeYOverride = null)
        {
            float sw = UI.screenWidth;
            float sh = UI.screenHeight;
            float x;
            float y;

            // 1. 世界目标屏幕投影定位
            if ((worldTarget != null || anchor == CutsceneScreenAnchor.WorldTarget)
                && map != null && map == Find.CurrentMap && WorldRendererUtility.DrawingMap && Find.CameraDriver != null)
            {
                Vector3 worldPos = worldTarget != null
                    ? worldTarget.Resolve(map, context, initialCamPos)
                    : initialCamPos;
                Vector2 uiPt = worldPos.MapToUIPosition();
                x = uiPt.x - width * 0.5f + pixelOffset.x;
                y = uiPt.y - height - 24f + pixelOffset.y;
                x = Mathf.Clamp(x, 12f, Mathf.Max(12f, sw - width - 12f));
                y = Mathf.Clamp(y, 12f + letterboxBarHeight, Mathf.Max(12f, sh - height - 12f - letterboxBarHeight));
                return new Rect(Mathf.Round(x), Mathf.Round(y), Mathf.Round(width), Mathf.Round(height));
            }

            // 2. 任意归一化屏幕坐标定位 (0..1, 0..1)
            if (anchor == CutsceneScreenAnchor.CustomNormalized || (normalizedScreenPos.x >= 0f && normalizedScreenPos.y >= 0f))
            {
                float nx = Mathf.Clamp01(normalizedScreenPos.x < 0f ? 0.5f : normalizedScreenPos.x);
                float ny = Mathf.Clamp01(normalizedScreenPos.y < 0f ? 0.5f : normalizedScreenPos.y);
                x = sw * nx - width * 0.5f + pixelOffset.x;
                y = sh * ny - height * 0.5f + pixelOffset.y;
                x = Mathf.Clamp(x, 8f, Mathf.Max(8f, sw - width - 8f));
                y = Mathf.Clamp(y, 8f, Mathf.Max(8f, sh - height - 8f));
                return new Rect(Mathf.Round(x), Mathf.Round(y), Mathf.Round(width), Mathf.Round(height));
            }

            // 3. 常用标准屏幕锚点预设
            const float edgeMarginX = 36f;
            float topSafeY = topSafeYOverride ?? (letterboxBarHeight + 24f);
            float bottomSafeY = sh - letterboxBarHeight - defaultBottomMargin - height;

            switch (anchor)
            {
                case CutsceneScreenAnchor.TopCenter:
                    x = (sw - width) * 0.5f;
                    y = topSafeY;
                    break;
                case CutsceneScreenAnchor.Center:
                    x = (sw - width) * 0.5f;
                    y = (sh - height) * 0.5f;
                    break;
                case CutsceneScreenAnchor.TopLeft:
                    x = edgeMarginX;
                    y = topSafeY;
                    break;
                case CutsceneScreenAnchor.TopRight:
                    x = sw - width - edgeMarginX;
                    y = topSafeY;
                    break;
                case CutsceneScreenAnchor.BottomLeft:
                    x = edgeMarginX;
                    y = bottomSafeY;
                    break;
                case CutsceneScreenAnchor.BottomRight:
                    x = sw - width - edgeMarginX;
                    y = bottomSafeY;
                    break;
                case CutsceneScreenAnchor.BottomCenter:
                default:
                    x = (sw - width) * 0.5f;
                    y = bottomSafeY;
                    break;
            }

            x += pixelOffset.x;
            y += pixelOffset.y;
            return new Rect(Mathf.Round(x), Mathf.Round(y), Mathf.Round(width), Mathf.Round(height));
        }

        private static void DrawShadowedBorderlessText(
            Rect rect,
            string text,
            GUIStyle style,
            Color textColor,
            Color shadowColor,
            float outlinePx = 1.5f)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            Color prev = GUI.color;
            string shadowText = StripColorTags(text);

            // 柔和远距离落影
            Color softDrop = new Color(shadowColor.r, shadowColor.g, shadowColor.b, shadowColor.a * 0.55f);
            GUI.color = softDrop;
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2.5f, rect.width, rect.height), shadowText, style);

            // 四向清晰电影字幕描边（确保在雪地/沙漠/火焰等极亮地表上依然无底框清晰可读）
            Color crispOutline = new Color(shadowColor.r, shadowColor.g, shadowColor.b, shadowColor.a * 0.85f);
            GUI.color = crispOutline;
            GUI.Label(new Rect(rect.x - outlinePx, rect.y, rect.width, rect.height), shadowText, style);
            GUI.Label(new Rect(rect.x + outlinePx, rect.y, rect.width, rect.height), shadowText, style);
            GUI.Label(new Rect(rect.x, rect.y - outlinePx, rect.width, rect.height), shadowText, style);
            GUI.Label(new Rect(rect.x, rect.y + outlinePx, rect.width, rect.height), shadowText, style);

            // 主文字层
            GUI.color = textColor;
            GUI.Label(rect, text, style);

            GUI.color = prev;
        }

        private static float ComputeAceCombatOverlayTopY()
        {
            const float defaultTop = 28f;
            if (Find.PlaySettings?.showColonistBar != true || Find.ColonistBar == null)
            {
                return defaultTop;
            }

            List<Vector2> drawLocs = Find.ColonistBar.DrawLocs;
            if (drawLocs == null || drawLocs.Count == 0)
            {
                return defaultTop;
            }

            float maxY = 0f;
            for (int i = 0; i < drawLocs.Count; i++)
            {
                if (drawLocs[i].y > maxY)
                {
                    maxY = drawLocs[i].y;
                }
            }

            float scale = Mathf.Max(0.75f, Find.ColonistBar.Scale);
            float barBottom = maxY + Find.ColonistBar.Size.y + 22f * scale;
            return Mathf.Clamp(barBottom + 14f, defaultTop, Mathf.Max(defaultTop, UI.screenHeight * 0.32f));
        }

        private static string BuildAceCombatBracketSegment(string bracket, string accentHex, bool isLeft)
        {
            if (string.IsNullOrEmpty(bracket))
            {
                return string.Empty;
            }

            bool addGap = NeedsBracketGap(bracket, isLeft);
            return isLeft
                ? $"<color=#{accentHex}><b>{bracket}{(addGap ? " " : string.Empty)}</b></color>"
                : $"<color=#{accentHex}><b>{(addGap ? " " : string.Empty)}{bracket}</b></color>";
        }

        private static bool NeedsBracketGap(string bracket, bool isLeft)
        {
            char edge = isLeft ? bracket[bracket.Length - 1] : bracket[0];
            if (char.IsWhiteSpace(edge))
            {
                return false;
            }
            return "「『【《（〈」』】》）〉".IndexOf(edge) < 0;
        }

        private static string ToHtmlRgba(Color c)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);
            int a = Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255);
            return $"{r:X2}{g:X2}{b:X2}{a:X2}";
        }

        private static string StripColorTags(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0)
            {
                return text;
            }

            StringBuilder sb = null;
            int i = 0;
            int len = text.Length;
            while (i < len)
            {
                if (text[i] == '<')
                {
                    if (i + 8 <= len && string.Compare(text, i, "</color>", 0, 8, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        sb ??= new StringBuilder(text, 0, i, len);
                        i += 8;
                        continue;
                    }
                    if (i + 7 < len && string.Compare(text, i, "<color=", 0, 7, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        int close = text.IndexOf('>', i + 7);
                        if (close > i)
                        {
                            sb ??= new StringBuilder(text, 0, i, len);
                            i = close + 1;
                            continue;
                        }
                    }
                }

                sb?.Append(text[i]);
                i++;
            }

            return sb != null ? sb.ToString() : text;
        }

        private static void DrawRectOutline(Rect rect, Color color, float thickness)
        {
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, thickness), color);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y + thickness, thickness, Mathf.Max(0f, rect.height - thickness * 2f)), color);
            Widgets.DrawBoxSolid(new Rect(rect.xMax - thickness, rect.y + thickness, thickness, Mathf.Max(0f, rect.height - thickness * 2f)), color);
        }

        private static Color MultiplyAlpha(Color c, float alpha)
        {
            return new Color(c.r, c.g, c.b, c.a * alpha);
        }
    }
}
