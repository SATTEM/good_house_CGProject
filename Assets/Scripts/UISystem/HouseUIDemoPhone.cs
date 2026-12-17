using UnityEngine;
using UnityEngine.UI;

namespace GoodHouse.UI
{
    public sealed partial class HouseUIDemoBootstrap
    {
        private RectTransform phonePanel;
        private RectTransform phoneDevice;
        private Image phoneAccentBar;
        private Image phoneIconBackground;
        private Image phoneActionBackground;
        private Text phoneAppLabel;
        private Text phoneTitleLabel;
        private Text phoneMessageLabel;
        private Text phoneActionLabel;
        private Text phoneIconLabel;
        private Text phoneFooterLabel;
        private bool phoneActive;
        private bool phoneAlertPulse;
        private float phoneShownAt;
        private Color phoneAccentColor = new Color(0.37f, 0.88f, 0.69f, 1f);

        private void BuildPhone(RectTransform root)
        {
            Color bezel = Hex("#060C12");
            Color screen = Hex("#0E202E");
            phonePanel = Panel("PhonePanel", root, .785f, .145f, .975f, .88f, Color.clear);
            manager.Register("PhonePanel", phonePanel.gameObject);
            phoneDevice = Panel("PhoneDevice", phonePanel, 0f, 0f, 1f, 1f, bezel);
            Panel("PhoneScreen", phoneDevice, .065f, .02f, .935f, .98f, screen);
            Panel("PhoneNotch", phoneDevice, .35f, .962f, .65f, .976f, bezel);
            TextAt("9:41", phoneDevice, .12f, .928f, .35f, .958f, 12, Muted);
            TextAt("5G  ●●●", phoneDevice, .60f, .928f, .88f, .958f, 11, Muted, FontStyle.Normal, TextAnchor.MiddleRight);
            phoneAccentBar = Panel("PhoneAccent", phoneDevice, .065f, .902f, .935f, .913f, Accent).GetComponent<Image>();
            RectTransform icon = Panel("PhoneAppIcon", phoneDevice, .12f, .79f, .30f, .872f, Accent);
            phoneIconBackground = icon.GetComponent<Image>();
            phoneIconLabel = TextAt("!", icon, .05f, .05f, .95f, .95f, 21, bezel, FontStyle.Bold, TextAnchor.MiddleCenter);
            phoneAppLabel = TextAt("智慧家居", phoneDevice, .35f, .80f, .89f, .866f, 14, Accent, FontStyle.Bold);
            phoneTitleLabel = TextAt("", phoneDevice, .10f, .625f, .90f, .77f, 23, White, FontStyle.Bold, TextAnchor.UpperLeft);
            Panel("PhoneDivider", phoneDevice, .10f, .612f, .90f, .616f, new Color(0.62f, 0.75f, 0.83f, 0.22f));
            phoneMessageLabel = TextAt("", phoneDevice, .10f, .37f, .90f, .595f, 15, White, FontStyle.Normal, TextAnchor.UpperLeft);
            RectTransform action = Panel("PhoneAction", phoneDevice, .10f, .155f, .90f, .25f, Accent);
            phoneActionBackground = action.GetComponent<Image>();
            phoneActionLabel = TextAt("", action, .05f, .05f, .95f, .95f, 16, bezel, FontStyle.Bold, TextAnchor.MiddleCenter);
            phoneFooterLabel = TextAt("", phoneDevice, .10f, .065f, .90f, .12f, 11, Muted, FontStyle.Normal, TextAnchor.MiddleCenter);
            foreach (Image image in phonePanel.GetComponentsInChildren<Image>(true)) image.raycastTarget = false;
            phoneDevice.localScale = Vector3.one;
            phoneDevice.anchoredPosition = Vector2.zero;
            manager.SetVisible("PhonePanel", false);
        }

        private void ApplyPhoneStep(DemostratePhoneStep step)
        {
            if (manager == null || phonePanel == null) return;
            if (step == null || !step.visible)
            {
                phoneActive = false;
                phoneAlertPulse = false;
                if (manager.IsVisible("PhonePanel")) manager.SetVisible("PhonePanel", false);
                return;
            }

            phoneAccentColor = step.tone == DemostratePhoneTone.Alert ? Hex("#FF5A5F") :
                step.tone == DemostratePhoneTone.Success ? Hex("#5FE0B1") : Hex("#55D6FF");
            phoneAccentBar.color = phoneAccentColor;
            phoneIconBackground.color = phoneAccentColor;
            phoneActionBackground.color = phoneAccentColor;
            phoneAppLabel.color = phoneAccentColor;
            phoneIconLabel.text = string.IsNullOrWhiteSpace(step.iconText) ? "●" : step.iconText;
            phoneAppLabel.text = step.appName;
            phoneTitleLabel.text = step.title;
            phoneMessageLabel.text = step.message.Replace("\\n", "\n");
            phoneActionLabel.text = step.actionText ?? "";
            phoneActionBackground.gameObject.SetActive(!string.IsNullOrWhiteSpace(step.actionText));
            phoneFooterLabel.text = step.appName + (step.tone == DemostratePhoneTone.Alert ? " · 紧急通知" : " · 设备在线");
            phoneAlertPulse = step.tone == DemostratePhoneTone.Alert;
            phoneShownAt = Time.unscaledTime;
            phoneActive = true;
            manager.SetVisible("PhonePanel", true);
            AnimatePhone();
        }

        private void AnimatePhone()
        {
            if (!phoneActive || phoneDevice == null) return;
            float t = Mathf.Clamp01((Time.unscaledTime - phoneShownAt) / 0.26f);
            float ease = 1f - (1f - t) * (1f - t) * (1f - t);
            phoneDevice.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, ease);
            phoneDevice.anchoredPosition = new Vector2(Mathf.Lerp(170f, 0f, ease), 0f);
            if (phoneIconBackground != null)
            {
                float pulse = phoneAlertPulse ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f) : 0f;
                phoneIconBackground.color = Color.Lerp(phoneAccentColor, Color.white, phoneAlertPulse ? 0.32f * pulse : 0f);
            }
        }
    }
}
