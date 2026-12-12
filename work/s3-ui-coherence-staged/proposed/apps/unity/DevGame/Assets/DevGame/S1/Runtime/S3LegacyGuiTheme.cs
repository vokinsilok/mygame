using System;
using UnityEngine;

namespace DevGame.S1
{
    // Числовая палитра существующего approved Canvas; без зависимости на presentation assembly.
    // Шрифт наследуется из текущего IMGUI skin. Клавиши, фокус и игровые действия здесь не меняются.
    internal static class S3LegacyGuiTheme
    {
        internal static readonly Color Back = new Color32(8, 13, 10, 255);
        internal static readonly Color Muted = new Color32(151, 168, 156, 255);
        internal static readonly Color Overlay = new Color32(8, 13, 10, 245);
        static readonly Color Surface = new Color32(15, 21, 18, 255);
        static readonly Color Raised = new Color32(21, 33, 26, 255);
        static readonly Color Ink = new Color32(218, 229, 221, 255);
        static readonly Color Line = new Color32(42, 58, 49, 255);
        static readonly Color Green = new Color32(37, 184, 121, 255);
        static readonly Color Selected = new Color32(23, 48, 32, 255);
        static readonly Color Amber = new Color32(217, 158, 69, 255);
        static GUISkin skin;
        static Texture2D panel, raised, hover, selected, field, focusedField, track, thumb, left, right, up, down;
        static GUIStyle heading, mutedLabel, warning, warningHeading;
        static GUIStyle[] textStyles;
        static int fontSize;
        internal static GUIStyle Heading => heading;
        internal static GUIStyle MutedLabel => mutedLabel;
        internal static GUIStyle Warning => warning;
        internal static GUIStyle WarningHeading => warningHeading;

        internal static Scope Apply() => new Scope(S2Controls.Current.FontSize);

        internal readonly struct Scope : IDisposable
        {
            readonly GUISkin previousSkin;
            readonly Color color, backgroundColor, contentColor;
            readonly bool enabled;
            readonly int depth;
            readonly Matrix4x4 matrix;
            internal Scope(int size)
            {
                previousSkin = GUI.skin;
                color = GUI.color; backgroundColor = GUI.backgroundColor; contentColor = GUI.contentColor;
                enabled = GUI.enabled; depth = GUI.depth; matrix = GUI.matrix;
                Ensure(previousSkin, size);
                GUI.skin = skin;
                GUI.color = GUI.backgroundColor = GUI.contentColor = Color.white;
            }
            public void Dispose()
            {
                GUI.skin = previousSkin;
                GUI.color = color; GUI.backgroundColor = backgroundColor; GUI.contentColor = contentColor;
                GUI.enabled = enabled; GUI.depth = depth; GUI.matrix = matrix;
            }
        }

        static void Ensure(GUISkin source, int requestedSize)
        {
            if (skin == null)
            {
                skin = UnityEngine.Object.Instantiate(source);
                skin.name = "DevGame legacy RP"; skin.hideFlags = HideFlags.HideAndDontSave;
                panel = Texture("Panel", Surface, Line);
                raised = Texture("Raised", Raised, Line);
                hover = Texture("Hover", Selected, Line);
                selected = Texture("Selected", Selected, Green);
                field = Texture("Field", Back, Line);
                focusedField = Texture("Focused field", Back, Green);
                track = Texture("Track", Back, Line);
                thumb = Texture("Thumb", Muted, Line);
                left = Arrow(0); right = Arrow(1); up = Arrow(2); down = Arrow(3);
                Paint(skin.box, panel, panel, panel, panel);
                Paint(skin.window, panel, panel, panel, panel);
                skin.box.padding = new RectOffset(14, 14, 12, 12);
                Paint(skin.button, raised, hover, selected, selected);
                skin.button.padding = new RectOffset(10, 10, 6, 6);
                skin.button.margin = new RectOffset(3, 3, 3, 3);
                skin.button.alignment = TextAnchor.MiddleLeft;
                skin.button.wordWrap = true;
                Paint(skin.toggle, raised, hover, selected, selected);
                skin.toggle.padding = new RectOffset(10, 10, 6, 6);
                Paint(skin.textField, field, field, focusedField, focusedField);
                Paint(skin.textArea, field, field, focusedField, focusedField);
                skin.textField.padding = new RectOffset(10, 10, 6, 6);
                skin.textArea.padding = new RectOffset(10, 10, 6, 6);
                skin.textArea.wordWrap = true;
                Paint(skin.horizontalScrollbar, track, track, track, track);
                Paint(skin.verticalScrollbar, track, track, track, track);
                Paint(skin.horizontalScrollbarThumb, thumb, hover, selected, selected);
                Paint(skin.verticalScrollbarThumb, thumb, hover, selected, selected);
                Paint(skin.horizontalScrollbarLeftButton, left, left, left, left);
                Paint(skin.horizontalScrollbarRightButton, right, right, right, right);
                Paint(skin.verticalScrollbarUpButton, up, up, up, up);
                Paint(skin.verticalScrollbarDownButton, down, down, down, down);
                Paint(skin.horizontalSlider, track, track, track, track);
                Paint(skin.verticalSlider, track, track, track, track);
                Paint(skin.horizontalSliderThumb, thumb, hover, selected, selected);
                Paint(skin.verticalSliderThumb, thumb, hover, selected, selected);
                TextState(skin.label.normal, null); TextState(skin.label.hover, null);
                TextState(skin.label.active, null); TextState(skin.label.focused, null);
                TextState(skin.label.onNormal, null); TextState(skin.label.onHover, null);
                TextState(skin.label.onActive, null); TextState(skin.label.onFocused, null);
                skin.label.wordWrap = true;
                skin.label.margin = new RectOffset(0, 0, 2, 4);
                textStyles = new[] {skin.label, skin.button, skin.toggle, skin.textField, skin.textArea, skin.box, skin.window};
                foreach (var style in textStyles) style.richText = false;
                heading = new GUIStyle(skin.label) {fontStyle = FontStyle.Bold};
                mutedLabel = new GUIStyle(skin.label); mutedLabel.normal.textColor = Muted;
                warning = new GUIStyle(skin.label); warning.normal.textColor = Amber;
                warningHeading = new GUIStyle(heading); warningHeading.normal.textColor = Amber;
                skin.settings.cursorColor = Ink;
                skin.settings.selectionColor = new Color(Green.r, Green.g, Green.b, .5f);
                Application.quitting -= Release;
                Application.quitting += Release;
            }
            int size = Mathf.Clamp(requestedSize, 12, 26);
            if (size == fontSize) return;
            fontSize = size;
            foreach (var style in textStyles) style.fontSize = size;
            heading.fontSize = warningHeading.fontSize = size + 3;
            mutedLabel.fontSize = warning.fontSize = size;
        }

        static void Paint(GUIStyle style, Texture2D normal, Texture2D over, Texture2D pressed, Texture2D focus)
        {
            TextState(style.normal, normal); TextState(style.hover, over);
            TextState(style.active, pressed); TextState(style.focused, focus);
            // S2HudNavigation использует onNormal для существующего клавиатурного фокуса.
            TextState(style.onNormal, focus); TextState(style.onHover, focus);
            TextState(style.onActive, pressed); TextState(style.onFocused, focus);
            style.border = new RectOffset(1, 1, 1, 1);
            style.overflow = new RectOffset();
        }
        static void TextState(GUIStyleState state, Texture2D texture)
        { state.background = texture; state.scaledBackgrounds = null; state.textColor = Ink; }
        static Texture2D Texture(string name, Color fill, Color edge)
        {
            var texture = new Texture2D(3, 3, TextureFormat.RGBA32, false)
            { name = "DevGame legacy " + name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[9]; for (int i = 0; i < pixels.Length; i++) pixels[i] = i == 4 ? fill : edge;
            texture.SetPixels(pixels); texture.Apply(false, true); return texture;
        }
        static Texture2D Arrow(int direction)
        {
            var texture = new Texture2D(7, 7, TextureFormat.RGBA32, false)
            { name = "DevGame legacy scroll " + direction, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[49];
            for (int y = 0; y < 7; y++) for (int x = 0; x < 7; x++)
                pixels[y * 7 + x] = x == 0 || x == 6 || y == 0 || y == 6 ? Line : Raised;
            for (int row = 0; row < 3; row++) for (int dx = -row; dx <= row; dx++)
            {
                int x = 3 + dx, y = 4 - row;
                if (direction == 0) { int previous = x; x = 6 - y; y = previous; }
                else if (direction == 1) { int previous = x; x = y; y = previous; }
                else if (direction == 3) y = 6 - y;
                pixels[y * 7 + x] = Ink;
            }
            texture.SetPixels(pixels); texture.Apply(false, true); return texture;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Release()
        {
            Application.quitting -= Release;
            foreach (var texture in new[] {panel, raised, hover, selected, field, focusedField, track, thumb, left, right, up, down})
                if (texture != null) UnityEngine.Object.Destroy(texture);
            if (skin != null) UnityEngine.Object.Destroy(skin);
            skin = null; textStyles = null; fontSize = 0;
            heading = mutedLabel = warning = warningHeading = null;
        }
    }
}
