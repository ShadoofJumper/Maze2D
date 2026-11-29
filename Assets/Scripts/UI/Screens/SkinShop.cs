using System;
using System.Linq;
using TMPro;
using Plugins.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace UI.Screens
{
    public sealed class SkinShop : MonoBehaviour
    {
        const string SaveKey = "maze2d.skinShop.v1";
        const int Count = 9;

        [Serializable] sealed class Profile
        {
            public Color[] colors = new Color[Count];
            public bool[] owned = new bool[Count];
            public int active = -1;
        }

        static Profile normalProfile;
        static Profile testProfile;
        static Profile Current => testProfile ?? (normalProfile ??= Load());
        public static int ActiveSkin => Current.active;
        public static int OwnedCount => Current.owned.Count(owned => owned);
        public static Color? ActiveColor => ActiveSkin < 0 ? null : Current.colors[ActiveSkin];

        RectTransform overlay, confirmation;
        CanvasGroup shopControls;
        Sprite sprite;
        IUIManager manager;
        Button play, exit, open;
        public Button TestButton { private get; set; }
        public Button OpenButton { set => open = value; }
        int pending = -1;
        readonly Button[] buyButtons = new Button[Count];

        public bool IsOpen => overlay;
        public bool IsConfirming => confirmation;
        public bool CardVisible(int id) => id >= 0 && id < Count && buyButtons[id] && buyButtons[id].gameObject.activeInHierarchy;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetProfiles()
        {
            normalProfile = null;
            testProfile = null;
        }

        public static void BeginTest()
        {
            var shop = FindFirstObjectByType<SkinShop>();
            if (shop) shop.Close();
            testProfile = NewProfile();
        }
        public static void EndTest()
        {
            testProfile = null;
            var shop = FindFirstObjectByType<SkinShop>();
            if (shop) shop.Close();
        }

        static Profile NewProfile()
        {
            var profile = new Profile();
            var random = new System.Random();
            var hues = Enumerable.Range(0, Count).OrderBy(_ => random.Next()).ToArray();
            for (int id = 0; id < Count; id++)
                profile.colors[id] = Color.HSVToRGB((hues[id] + 0.5f) / Count, 0.7f, 1f);
            return profile;
        }

        static Profile Load()
        {
            var json = PlayerPrefs.GetString(SaveKey);
            Profile profile = null;
            if (!string.IsNullOrEmpty(json))
            {
                try { profile = JsonUtility.FromJson<Profile>(json); }
                catch (ArgumentException) { Debug.LogWarning("The skin shop profile could not be read. Recreating it."); }
            }
            if (profile?.colors?.Length == Count && profile.owned?.Length == Count &&
                (profile.active == -1 || profile.active >= 0 && profile.active < Count && profile.owned[profile.active]))
                return profile;
            profile = NewProfile();
            Save(profile);
            return profile;
        }

        static void Save(Profile profile)
        {
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(profile));
            PlayerPrefs.Save();
        }

        public void Initialize(Sprite preview, IUIManager uiManager, Button playButton, Button exitButton)
        {
            sprite = preview;
            manager = uiManager;
            play = playButton;
            exit = exitButton;
        }

        public void Open()
        {
            if (overlay) return;
            overlay = Shield("Shop", transform);
            manager.IncreaseOpenedUIElementsCounter();
            play.interactable = exit.interactable = open.interactable = false;
            if (TestButton) TestButton.interactable = false;
            var panel = Rect("Shop panel", overlay, new Vector2(420, 470), Vector2.zero);
            panel.gameObject.AddComponent<Image>().color = new Color32(26, 38, 55, 255);
            shopControls = panel.gameObject.AddComponent<CanvasGroup>();
            Label("Shop", panel, new Vector2(220, 48), new Vector2(0, 201), 34);
            CreateButton("Close", "shop.close", panel, new Vector2(82, 38), new Vector2(157, 201), Close);

            var grid = Rect("Skin grid", panel, new Vector2(384, 384), new Vector2(0, -20));
            var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 3;
            layout.cellSize = new Vector2(120, 120);
            layout.spacing = new Vector2(12, 12);
            for (int id = 0; id < Count; id++)
            {
                int skinId = id;
                var slot = Rect("Skin slot " + (id + 1), grid, Vector2.zero, Vector2.zero);
                var card = Rect("Skin " + (id + 1), slot, layout.cellSize, Vector2.zero);
                card.gameObject.AddComponent<Image>().color = new Color32(40, 58, 77, 255);
                var preview = Rect("Preview", card, new Vector2(62, 62), new Vector2(0, 20)).gameObject.AddComponent<Image>();
                preview.sprite = sprite;
                preview.color = Current.colors[id];
                preview.preserveAspect = true;
                preview.raycastTarget = false;
                buyButtons[id] = CreateButton("Buy", "shop.buy." + (id + 1), card,
                    new Vector2(84, 32), new Vector2(0, -35), () => Confirm(skinId));
                card.gameObject.SetActive(!Current.owned[id]);
            }
        }

        void Confirm(int id)
        {
            if (confirmation || Current.owned[id]) return;
            pending = id;
            shopControls.interactable = false;
            shopControls.blocksRaycasts = false;
            confirmation = Shield("Confirmation", overlay);
            var panel = Rect("Confirmation panel", confirmation, new Vector2(320, 152), Vector2.zero);
            panel.gameObject.AddComponent<Image>().color = new Color32(38, 54, 73, 255);
            Label("Are you sure?", panel, new Vector2(280, 50), new Vector2(0, 34), 29);
            CreateButton("Cancel", "shop.cancel", panel, new Vector2(110, 42), new Vector2(-65, -37), Dismiss);
            CreateButton("Yes", "shop.yes", panel, new Vector2(110, 42), new Vector2(65, -37), Buy);
        }

        void Buy()
        {
            if (!confirmation || pending < 0 || Current.owned[pending]) return;
            var profile = Current;
            var updated = new Profile { colors = profile.colors, owned = (bool[])profile.owned.Clone(), active = pending };
            updated.owned[pending] = true;
            if (testProfile != null) testProfile = updated;
            else { Save(updated); normalProfile = updated; }
            buyButtons[pending].transform.parent.gameObject.SetActive(false);
            Dismiss();
        }

        void Dismiss()
        {
            if (!confirmation) return;
            confirmation.gameObject.SetActive(false);
            Destroy(confirmation.gameObject);
            confirmation = null;
            pending = -1;
            shopControls.interactable = true;
            shopControls.blocksRaycasts = true;
        }

        public void Close()
        {
            if (!overlay) return;
            Dismiss();
            overlay.gameObject.SetActive(false);
            Destroy(overlay.gameObject);
            overlay = null;
            manager.DecreaseOpenedUIElementsCounter();
            play.interactable = exit.interactable = open.interactable = true;
        }

        public string ActionKey(Component control)
        {
            if (confirmation) return control.transform.IsChildOf(confirmation) ? control.name : null;
            return overlay && control.transform.IsChildOf(overlay) ? control.name : null;
        }

        static RectTransform Shield(string name, Transform parent)
        {
            var rect = Rect(name, parent, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .68f);
            return rect;
        }

        internal static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }

        internal static Button CreateButton(string title, string name, Transform parent, Vector2 size, Vector2 position, UnityEngine.Events.UnityAction click)
        {
            var rect = Rect(name, parent, size, position);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color32(47, 103, 140, 255);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(click);
            Label(title, rect, size, Vector2.zero, 21);
            return button;
        }

        internal static TextMeshProUGUI Label(string title, Transform parent, Vector2 size, Vector2 position, float fontSize)
        {
            var label = Rect(title, parent, size, position).gameObject.AddComponent<TextMeshProUGUI>();
            label.text = title;
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }
    }
}

