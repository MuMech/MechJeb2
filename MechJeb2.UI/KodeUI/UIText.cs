using System.Reflection;
using TMPro;
using UnityEngine;

namespace KodeUI
{
    public class UIText : Layout
    {
        public TextMeshProUGUI tmpText { get; private set; }

        public override void CreateUI()
        {
            Pivot(PivotPresets.TopLeft);
            tmpText = gameObject.AddComponent<TextMeshProUGUI>();
            // TMP's glyph quads are tight: under MSAA their edges dim the stems of i and l
            tmpText.extraPadding = true;
            KeepAlignment(tmpText);
        }

        /// <summary>
        /// Lets the text keep the alignment it is given while hidden. A text made under an inactive object (a window or a panel built
        /// hidden) wakes when it is first shown, and TMP then reads its alignment as a value of TMP's old enum
        /// (<c>TMP_Text.LoadDefaultSettings</c>), which turns every alignment into TopLeft. A text marked as converted keeps its own.
        /// </summary>
        static void KeepAlignment(TMP_Text text) => alignmentConverted?.SetValue(text, True);

        // TMP_Text's "alignment already in the new enum" flag, protected in TMP; boxed once
        static readonly FieldInfo alignmentConverted =
            typeof(TMP_Text).GetField("m_isAlignmentEnumConverted", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly object True = true;

        public UIText Text(string text)
        {
            tmpText.text = text;
            tmpText.SetLayoutDirty();
            return this;
        }

        public UIText Text(char[] text)
        {
            tmpText.SetCharArray(text);
            tmpText.SetLayoutDirty();
            return this;
        }
        
        public UIText AutoSize()
        {
            tmpText.autoSizeTextContainer = true;
            return this;
        }

        public UIText IsOverlay()
        {
            tmpText.isOverlay = true;
            return this;
        }

        public UIText Size(float s)
        {
            tmpText.fontSize = s;
            return this;
        }

        public UIText Alignment(TextAlignmentOptions align)
        {
            tmpText.alignment = align;
            return this;
        }

        public UIText Overflow(TextOverflowModes mode)
        {
            tmpText.overflowMode = mode;
            return this;
        }

        public UIText Margin (Vector4 margin)
        {
            tmpText.margin = margin;
            return this;
        }

        public UIText Margin (float left, float right, float top, float bottom)
        {
            return Margin (new Vector4 (left, right, top, bottom));
        }
    }
}
