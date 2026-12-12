using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;
using U = DevGame.Presentation.ApprovedUi;

namespace DevGame.Presentation
{
    internal sealed class VitalHud
    {
        readonly TextMeshProUGUI[] values = new TextMeshProUGUI[3];
        readonly RectTransform[] fills = new RectTransform[3];
        readonly TextMeshProUGUI blood, identity, compass, marker, radio, radioStatus, chat, hands, ammo, condition, interaction, key, message, mapLabel, mapMessage;
        readonly RawImage map;
        readonly RectTransform prompt, conversation;
        readonly Image radioLamp;
        internal VitalHud(RectTransform root, TMP_FontAsset font)
        {
            var backdrop = new Color32(8, 14, 11, 104);
            var vitals = Anchor(root, "Physiology", Vector2.zero, Vector2.zero, 28, 28, 240, 130);
            T.Panel(vitals, backdrop).raycastTarget = false;
            string[] names = { "Сытость", "Вода", "Силы", "Кровь" };
            for (int i = 0; i < 4; i++)
            {
                var row = U.Box(vitals, names[i], 8, 8 + i * 30, 224, 22);
                var glyph = U.Box(row, "Glyph", 0, 2, 16, 16).gameObject.AddComponent<HudLineGlyph>(); glyph.Kind = i; glyph.color = U.HudInk; glyph.raycastTarget = false;
                var label = T.Text(U.Box(row, "Name", 26, 0, 54, 22), font, names[i], 12); label.color = U.HudInk;
                var value = T.Text(U.Box(row, "Value", i == 3 ? 80 : 182, 0, i == 3 ? 144 : 42, 22), font, "—", 13); value.color = U.HudInk; value.alignment = TextAlignmentOptions.MidlineRight;
                value.textWrappingMode = TextWrappingModes.NoWrap; value.overflowMode = TextOverflowModes.Overflow;
                if (i == 3) { blood = value; continue; }
                var track = U.Box(row, "Track", 84, 10, 84, 3); T.Panel(track, new Color32(20, 33, 27, 190)).raycastTarget = false;
                fills[i] = T.Rect("Fill", track, Vector2.zero, Vector2.one); T.Panel(fills[i], new Color32(182, 198, 164, 255)).raycastTarget = false; values[i] = value;
            }
            var identityPanel = Anchor(root, "Identity", Vector2.up, Vector2.up, 28, -24, 550, 32);
            T.Panel(identityPanel, new Color32(9, 19, 13, 165)).raycastTarget = false;
            identity = T.Text(U.Inset(identityPanel, "Label", 10, 3, 10, 3), font, "", 13); identity.color = U.HudInk;
            var heading = Anchor(root, "Compass", new Vector2(.5f, 1), new Vector2(.5f, 1), 0, -26, 420, 48);
            compass = T.Text(U.Box(heading, "Bearing", 0, 0, 420, 26), font, "", 17); compass.alignment = TextAlignmentOptions.Center; compass.characterSpacing = 7; compass.color = U.HudInk;
            marker = T.Text(U.Box(heading, "Marker", 0, 28, 420, 20), font, "", 12); marker.alignment = TextAlignmentOptions.Center; marker.color = U.HudInk;
            var mini = Anchor(root, "Minimap", Vector2.one, Vector2.one, -28, -28, 220, 155);
            U.Surface(mini, new Color32(11, 22, 12, 185)).raycastTarget = false;
            map = U.Inset(mini, "Map", 1, 1, 1, 1).gameObject.AddComponent<RawImage>(); map.raycastTarget = false;
            mapMessage = T.Text(U.Inset(mini, "Unavailable", 12, 15, 12, 35), font, "Карта пока недоступна", 13); mapMessage.alignment = TextAlignmentOptions.Center; mapMessage.color = U.HudInk;
            mapLabel = T.Text(U.Box(mini, "Place", 10, 127, 200, 20), font, "", 11); mapLabel.color = U.HudInk;
            var comm = Anchor(root, "Radio", Vector2.one, Vector2.one, -28, -197, 220, 65); T.Panel(comm, backdrop).raycastTarget = false;
            radioLamp = T.Panel(U.Box(comm, "Transmission", 10, 17, 6, 6), T.Muted); radioLamp.raycastTarget = false;
            radio = T.Text(U.Box(comm, "Frequency", 25, 10, 184, 24), font, "", 17); radio.alignment = TextAlignmentOptions.MidlineRight;
            radioStatus = T.Text(U.Box(comm, "Status", 10, 37, 199, 18), font, "", 12); radioStatus.alignment = TextAlignmentOptions.MidlineRight;
            conversation = Anchor(root, "Chat", Vector2.zero, Vector2.zero, 28, 190, 450, 110); T.Panel(conversation, backdrop).raycastTarget = false;
            chat = T.Text(U.Inset(conversation, "Lines", 14, 10, 14, 10), font, "", 15); chat.color = U.HudInk;
            conversation.gameObject.SetActive(false);
            var right = Anchor(root, "Hands", Vector2.right, Vector2.right, -28, 28, 190, 85);
            T.Panel(right, backdrop).raycastTarget = false;
            hands = T.Text(U.Box(right, "Weapon", 0, 0, 190, 18), font, "", 11); hands.alignment = TextAlignmentOptions.TopRight;
            ammo = T.Text(U.Box(right, "Ammo", 0, 19, 190, 46), font, "", 42); ammo.alignment = TextAlignmentOptions.MidlineRight;
            ammo.enableAutoSizing = true; ammo.fontSizeMin = 30; ammo.fontSizeMax = 42;
            ammo.textWrappingMode = TextWrappingModes.NoWrap; ammo.overflowMode = TextOverflowModes.Overflow;
            condition = T.Text(U.Box(right, "Condition", 0, 66, 190, 19), font, "", 11); condition.alignment = TextAlignmentOptions.TopRight;
            prompt = Anchor(root, "Interaction", new Vector2(.5f, 0), new Vector2(.5f, 0), 0, 42, 350, 65); T.Panel(prompt, backdrop).raycastTarget = false;
            key = T.Text(U.Box(prompt, "Binding", 18, 18, 36, 29), font, "", 17); key.alignment = TextAlignmentOptions.Center;
            interaction = T.Text(U.Box(prompt, "Prompt", 68, 10, 265, 45), font, "", 17);
            message = T.Text(Anchor(root, "Activity", new Vector2(.5f, 0), new Vector2(.5f, 0), 0, 118, 560, 52), font, "", 14); message.alignment = TextAlignmentOptions.Bottom;
            foreach (var text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            { var shadow = text.gameObject.AddComponent<Shadow>(); shadow.effectColor = new Color(0, 0, 0, .9f); shadow.effectDistance = new Vector2(0, -1); }
        }
        internal void Apply(HudSnapshot value)
        {
            SetMeter(0, value.Hunger); SetMeter(1, value.Thirst); SetMeter(2, value.Stamina); blood.text = value.Blood;
            identity.text = value.Callsign + (string.IsNullOrEmpty(value.Location) ? "" : " · " + value.Location) + (string.IsNullOrEmpty(value.InventoryBinding) ? "" : "   [" + value.InventoryBinding + "] Снаряжение");
            bool bearing = !float.IsNaN(value.HeadingDegrees) && !float.IsInfinity(value.HeadingDegrees);
            float degrees = bearing ? Mathf.Repeat(value.HeadingDegrees, 360) : 0;
            compass.text = bearing ? Mathf.RoundToInt(Mathf.Repeat(degrees - 30, 360)).ToString("000") + "      " + Mathf.RoundToInt(degrees).ToString("000") + "      " + Mathf.RoundToInt(Mathf.Repeat(degrees + 30, 360)).ToString("000") : "Компас пока недоступен";
            marker.text = value.CompassMarker;
            map.texture = value.MiniMapTexture; map.enabled = value.MiniMapTexture != null; mapMessage.gameObject.SetActive(!map.enabled); mapMessage.text = value.MiniMapMessage; mapLabel.text = value.MiniMapLabel;
            radio.text = string.IsNullOrEmpty(value.RadioFrequency) ? "Рация недоступна" : value.RadioFrequency;
            radioStatus.text = value.RadioStatus + (string.IsNullOrEmpty(value.VoiceBinding) ? "" : " · [" + value.VoiceBinding + "] Голос"); radioLamp.color = value.RadioTransmitting ? U.Green : T.Muted;
            var lines = value.ChatLines ?? Array.Empty<string>(); int start = Math.Max(0, lines.Length - 3);
            bool hasChat = false;
            for (int i = start; i < lines.Length; i++) if (!string.IsNullOrWhiteSpace(lines[i])) { hasChat = true; break; }
            chat.text = hasChat ? string.Join("\n", lines, start, lines.Length - start) : "";
            conversation.gameObject.SetActive(hasChat);
            hands.text = value.Hands + (string.IsNullOrEmpty(value.FireMode) ? "" : " · " + value.FireMode);
            ammo.text = value.AmmoInMagazine < 0 ? "" : value.AmmoInMagazine + (value.AmmoReserve < 0 ? "" : " / " + value.AmmoReserve);
            condition.text = value.WeaponCondition;
            prompt.gameObject.SetActive(!string.IsNullOrEmpty(value.Interaction)); key.text = value.InteractionBinding; interaction.text = value.Interaction;
            message.text = value.Action + (string.IsNullOrEmpty(value.Message) ? "" : "\n" + value.Message);
        }
        void SetMeter(int index, float value)
        {
            bool known = !float.IsNaN(value) && !float.IsInfinity(value); float fraction = known ? Mathf.Clamp01(value) : 0;
            fills[index].anchorMax = new Vector2(fraction, 1); values[index].text = known ? Mathf.RoundToInt(fraction * 100) + "%" : "Н/Д";
        }
        static RectTransform Anchor(Transform parent, string name, Vector2 anchor, Vector2 pivot, float x, float y, float width, float height)
        { var r = T.Rect(name, parent, anchor, anchor); r.pivot = pivot; r.sizeDelta = new Vector2(width, height); r.anchoredPosition = new Vector2(x, y); return r; }
    }

}
