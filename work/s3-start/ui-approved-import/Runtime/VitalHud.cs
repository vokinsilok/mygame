using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    internal sealed class VitalHud
    {
        sealed class Meter
        {
            public TextMeshProUGUI Caption;
            public RectTransform Fill;
            public string Name;
        }
        readonly Meter[] meters = new Meter[3];
        readonly TextMeshProUGUI blood, identity, hands, interaction, message;
        internal VitalHud(RectTransform root, TMP_FontAsset font)
        {
            var vitals = T.Rect("Physiology", root, Vector2.zero, new Vector2(.31f, 1));
            T.Panel(vitals, new Color(.07f, .085f, .095f, .87f)).raycastTarget = false;
            string[] names = { "СЫТОСТЬ", "ВОДА", "ВЫНОСЛИВОСТЬ" };
            for (int i = 0; i < 3; i++)
            {
                float y = .77f - i * .24f;
                var row = T.Rect(names[i], vitals, new Vector2(.03f, y), new Vector2(.97f, y + .20f));
                var caption = T.Text(T.Rect("Caption", row, Vector2.zero, new Vector2(.49f, 1)), font, "", 17);
                caption.alignment = TextAlignmentOptions.MidlineLeft;
                var track = T.Rect("Track", row, new Vector2(.52f, .35f), new Vector2(1, .65f)); T.Panel(track, T.Raised).raycastTarget = false;
                var fill = T.Rect("Fill", track, Vector2.zero, Vector2.one); T.Panel(fill, T.Amber).raycastTarget = false;
                meters[i] = new Meter { Name = names[i], Caption = caption, Fill = fill };
            }
            blood = T.Text(T.Rect("Blood", vitals, new Vector2(.03f, .01f), new Vector2(.97f, .23f)), font, "", 17);
            var prompt = T.Rect("Prompt", root, new Vector2(.335f, 0), new Vector2(.685f, 1));
            interaction = T.Text(T.Rect("Interaction", prompt, new Vector2(0, .40f), Vector2.one), font, "", 23); interaction.alignment = TextAlignmentOptions.Bottom;
            message = T.Text(T.Rect("Message", prompt, Vector2.zero, new Vector2(1, .37f)), font, "", 18); message.alignment = TextAlignmentOptions.Top;
            var right = T.Rect("Equipment", root, new Vector2(.715f, 0), Vector2.one);
            identity = T.Text(T.Rect("Identity", right, new Vector2(0, .65f), Vector2.one), font, "", 18); identity.alignment = TextAlignmentOptions.TopRight; identity.color = T.Muted;
            hands = T.Text(T.Rect("Hands", right, Vector2.zero, new Vector2(1, .63f)), font, "", 22); hands.alignment = TextAlignmentOptions.BottomRight;
        }
        internal void Apply(HudSnapshot value)
        {
            UpdateMeter(meters[0], value.Hunger); UpdateMeter(meters[1], value.Thirst); UpdateMeter(meters[2], value.Stamina);
            blood.text = "КРОВЬ  " + value.Blood;
            identity.text = value.Callsign + "  /  " + value.Location;
            hands.text = value.Hands + (string.IsNullOrEmpty(value.Action) ? "" : "\n" + value.Action);
            interaction.text = value.Interaction;
            message.text = value.Message + (string.IsNullOrEmpty(value.InventoryBinding) ? "" : "  [" + value.InventoryBinding + "] Снаряжение") +
                (string.IsNullOrEmpty(value.VoiceBinding) ? "" : "  [" + value.VoiceBinding + "] Голос");
        }
        static void UpdateMeter(Meter meter, float value)
        {
            bool finite = !float.IsNaN(value) && !float.IsInfinity(value);
            float fraction = finite ? Mathf.Clamp01(value) : 0;
            meter.Fill.anchorMax = new Vector2(fraction, 1);
            meter.Caption.text = meter.Name + "  " + (finite ? Mathf.RoundToInt(fraction * 100) + "%" : "Н/Д");
        }
    }
}
