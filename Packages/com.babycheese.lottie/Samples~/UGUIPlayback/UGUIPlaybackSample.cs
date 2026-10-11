using BabyCheese.Lottie;
using BabyCheese.Lottie.UGUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace BabyCheese.Lottie.Samples
{
    /// <summary>Builds the UGUI sample hierarchy from one imported animation asset.</summary>
    public sealed class UGUIPlaybackSample : MonoBehaviour
    {
        [SerializeField] private LottieAsset lottieAsset;

        private LottieGraphic[] graphics;

        private void Awake()
        {
            var canvasObject = new GameObject(
                "Lottie Canvas",
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            CreateEventSystem();

            // This overlay-only scene has no camera to clear the previous frame.
            var background = CreatePanel("Background", canvas.transform, Vector2.zero);
            RectTransform backgroundRect = background.GetComponent<RectTransform>();
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.sizeDelta = Vector2.zero;
            var backgroundImage = background.AddComponent<Image>();
            backgroundImage.color = new Color(0.125f, 0.125f, 0.125f, 1f);
            backgroundImage.raycastTarget = false;

            var stencil = CreatePanel("Stencil Mask", canvas.transform, new Vector2(-260f, 80f));
            stencil.AddComponent<Image>().color = Color.white;
            stencil.AddComponent<Mask>().showMaskGraphic = false;
            LottieGraphic managed = CreateGraphic("Managed", stencil.transform, LottieBackendPreference.Managed);

            var rectMask = CreatePanel("Soft RectMask2D", canvas.transform, new Vector2(260f, 80f));
            rectMask.AddComponent<RectMask2D>().softness = new Vector2Int(10, 10);
            LottieGraphic native = CreateGraphic("Native / fallback", rectMask.transform, LottieBackendPreference.Native);

            var group = CreatePanel("CanvasGroup", canvas.transform, new Vector2(0f, -210f));
            group.AddComponent<CanvasGroup>().alpha = 0.55f;
            LottieGraphic resized = CreateGraphic("Aspect resize", group.transform, LottieBackendPreference.Auto);
            resized.PreserveAspect = false;
            graphics = new[] { managed, native, resized };

            CreateButton("Play", new Vector2(-150f, -330f), PlayAll);
            CreateButton("Pause", new Vector2(0f, -330f), PauseAll);
            CreateButton("Resize", new Vector2(150f, -330f), ToggleAspect);
        }

        public void PlayAll()
        {
            foreach (LottieGraphic graphic in graphics)
                graphic.Play();
        }

        public void PauseAll()
        {
            foreach (LottieGraphic graphic in graphics)
                graphic.Pause();
        }

        public void ToggleAspect()
        {
            foreach (LottieGraphic graphic in graphics)
            {
                graphic.PreserveAspect = !graphic.PreserveAspect;
                RectTransform rect = graphic.rectTransform;
                rect.SetSizeWithCurrentAnchors(
                    RectTransform.Axis.Horizontal,
                    Mathf.Approximately(rect.rect.width, 360f) ? 300f : 360f);
                rect.SetSizeWithCurrentAnchors(
                    RectTransform.Axis.Vertical,
                    Mathf.Approximately(rect.rect.height, 180f) ? 260f : 180f);
            }
        }

        private LottieGraphic CreateGraphic(
            string name,
            Transform parent,
            LottieBackendPreference preference)
        {
            var gameObject = new GameObject(
                name,
                typeof(RectTransform),
                typeof(CanvasRenderer));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(360f, 180f);
            var graphic = gameObject.AddComponent<LottieGraphic>();
            graphic.PlayOnEnable = true;
            graphic.Asset = lottieAsset;
            graphic.BackendPreference = preference;
            return graphic;
        }

        private static GameObject CreatePanel(string name, Transform parent, Vector2 position)
        {
            var panel = new GameObject(name, typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(400f, 220f);
            return panel;
        }

        private static void CreateEventSystem()
        {
#if ENABLE_INPUT_SYSTEM
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
#else
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
#endif
        }

        private void CreateButton(string name, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            var gameObject = CreatePanel(name, graphics[0].canvas.transform, position);
            var image = gameObject.AddComponent<Image>();
            image.color = new Color(0.2f, 0.2f, 0.2f, 1f);
            gameObject.GetComponent<RectTransform>().sizeDelta = new Vector2(120f, 42f);
            gameObject.AddComponent<Button>().onClick.AddListener(action);
            var labelObject = new GameObject("Label", typeof(RectTransform));
            labelObject.transform.SetParent(gameObject.transform, false);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.sizeDelta = Vector2.zero;
            var label = labelObject.AddComponent<Text>();
            label.text = name;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
    }
}
