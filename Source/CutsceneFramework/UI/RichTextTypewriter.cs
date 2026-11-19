using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CutsceneFramework
{
    /// <summary>
    /// 富文本安全的打字机字符串裁剪器：
    /// 逐字符统计可见字数时自动跳过 &lt;color=...&gt;、&lt;b&gt;、&lt;i&gt;、&lt;size=...&gt; 等富文本标签，
    /// 并自动补齐尚未闭合的结束标签，彻底杜绝打字过程中露出半截标签源码。
    /// </summary>
    public static class RichTextTypewriter
    {
        public static int CountVisibleCharacters(string richText)
        {
            if (string.IsNullOrEmpty(richText))
            {
                return 0;
            }

            int visible = 0;
            int i = 0;
            int len = richText.Length;
            while (i < len)
            {
                if (richText[i] == '<' && TryReadTag(richText, i, out _, out _, out int tagEnd))
                {
                    i = tagEnd + 1;
                    continue;
                }
                visible++;
                i += StringInfo.GetNextTextElementLength(richText.AsSpan(i));
            }
            return visible;
        }

        public static string SubstringVisible(string richText, int visibleCount, out bool isComplete)
        {
            if (string.IsNullOrEmpty(richText))
            {
                isComplete = true;
                return string.Empty;
            }
            if (visibleCount <= 0)
            {
                isComplete = false;
                return string.Empty;
            }

            int totalVisible = CountVisibleCharacters(richText);
            if (visibleCount >= totalVisible)
            {
                isComplete = true;
                return richText;
            }

            isComplete = false;
            StringBuilder sb = new StringBuilder(richText.Length + 32);
            Stack<string> openTags = new Stack<string>();

            int shown = 0;
            int i = 0;
            int len = richText.Length;

            while (i < len && shown < visibleCount)
            {
                if (richText[i] == '<' && TryReadTag(richText, i, out string tagName, out bool isClosing, out int tagEnd))
                {
                    sb.Append(richText, i, tagEnd - i + 1);
                    if (isClosing)
                    {
                        if (openTags.Count > 0 && string.Equals(openTags.Peek(), tagName, System.StringComparison.OrdinalIgnoreCase))
                        {
                            openTags.Pop();
                        }
                    }
                    else
                    {
                        openTags.Push(tagName);
                    }
                    i = tagEnd + 1;
                    continue;
                }

                int charLength = StringInfo.GetNextTextElementLength(richText.AsSpan(i));
                sb.Append(richText, i, charLength);
                shown++;
                i += charLength;
            }

            while (openTags.Count > 0)
            {
                sb.Append("</").Append(openTags.Pop()).Append('>');
            }

            return sb.ToString();
        }

        private static bool TryReadTag(string text, int startIndex, out string tagName, out bool isClosing, out int endIndex)
        {
            tagName = null;
            isClosing = false;
            endIndex = -1;

            int closeBracket = text.IndexOf('>', startIndex + 1);
            if (closeBracket < 0 || closeBracket - startIndex > 64)
            {
                return false;
            }

            int p = startIndex + 1;
            if (p < closeBracket && text[p] == '/')
            {
                isClosing = true;
                p++;
            }

            int nameStart = p;
            while (p < closeBracket && char.IsLetter(text[p]))
            {
                p++;
            }

            if (p == nameStart)
            {
                return false;
            }

            string candidate = text.Substring(nameStart, p - nameStart).ToLowerInvariant();
            if (candidate != "b" && candidate != "i" && candidate != "color" && candidate != "size")
            {
                return false;
            }

            if (!isClosing && p < closeBracket && text[p] != '=' && text[p] != ' ')
            {
                return false;
            }

            tagName = candidate;
            endIndex = closeBracket;
            return true;
        }
    }
}
