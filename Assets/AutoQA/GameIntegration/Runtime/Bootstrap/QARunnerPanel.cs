using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace AutoQA.Maze2D
{
    public sealed class QARunnerPanel : MonoBehaviour
    {
        static QARunnerPanel instance;
        Text status;
        Button auto, step, pause, stop;
        QARunner Runner => Maze2DQABootstrap.Instance.Runner;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() => instance = null;
        void Awake()
        {
            if (instance && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            if (!Maze2DQABootstrap.Instance) new GameObject("AutoQA Runtime").AddComponent<Maze2DQABootstrap>();
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            gameObject.AddComponent<GraphicRaycaster>();
            var panel = new GameObject("Controls", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(transform, false);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-12, -12); rect.sizeDelta = new Vector2(440, 92);
            panel.GetComponent<Image>().color = new Color(.06f, .07f, .1f, .96f);
            status = Label(panel.transform, "Idle", new Vector2(10, -8), new Vector2(420, 26));
            auto = AddButton(panel.transform, "Auto run", 10, () => Run(false));
            step = AddButton(panel.transform, "Next step", 116, () => Run(true));
            pause = AddButton(panel.transform, "Pause", 222, () => Runner.RequestPause(Runner.ActiveRunId));
            stop = AddButton(panel.transform, "Stop", 328, () => Runner.CancelRun(Runner.ActiveRunId));
        }
        void Run(bool single)
        {
            try
            {
                var id = Runner.ActiveRunId;
                var state = id == null ? null : Runner.GetRunStatus(id);
                if (state == null || state.IsTerminal)
                    id = Runner.StartRun(Maze2DQABootstrap.Instance.Catalog.Find("maze2d.start-game"));
                Runner.ResumeRun(id, single);
            }
            catch (Exception ex) { Debug.LogException(ex); status.text = ex.Message; }
        }
        void Update()
        {
            // Scene EventSystems belong to their scenes. Supply one only when absent.
            if (!EventSystem.current && !FindFirstObjectByType<EventSystem>())
                new GameObject("QA EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            var id = Runner.ActiveRunId;
            var s = id == null ? null : Runner.GetRunStatus(id);
            bool active = s != null && !s.IsTerminal;
            bool paused = active && s.state == "Paused";
            auto.interactable = !active || paused || s.pauseRequested;
            step.interactable = !active || paused;
            pause.interactable = active && !paused && !s.pauseRequested;
            stop.interactable = active;
            status.text = s == null ? "QA Runner | Idle" : $"QA Runner | {s.state} | Steps: {s.steps}" + (s.pauseRequested ? " | Pause pending" : "");
        }
        static Text Label(Transform parent, string value, Vector2 position, Vector2 size)
        {
            var go = new GameObject(value, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = position; r.sizeDelta = size;
            var text = go.GetComponent<Text>(); text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 16; text.color = Color.white; text.raycastTarget = false;
            return text;
        }
        static Button AddButton(Transform parent, string title, float x, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(title, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -44); r.sizeDelta = new Vector2(100, 36);
            go.GetComponent<Image>().color = new Color(.2f, .3f, .45f);
            var b = go.GetComponent<Button>(); b.targetGraphic = go.GetComponent<Image>(); b.onClick.AddListener(action);
            Label(go.transform, title, Vector2.zero, r.sizeDelta).alignment = TextAnchor.MiddleCenter;
            return b;
        }
        void OnDestroy() { if (instance == this) instance = null; }
    }
}
