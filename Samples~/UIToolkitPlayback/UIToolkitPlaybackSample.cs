using BabyCheese.Lottie.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.Samples
{
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(100)]
    public sealed class UIToolkitPlaybackSample : MonoBehaviour
    {
        [SerializeField] private LottieAsset lottieAsset;

        private LottieElement[] elements;
        private VisualElement cards;
        private VisualElement opacityGroup;
        private Button play;
        private Button pause;
        private Button stop;
        private Button resize;
        private Toggle preserveAspect;
        private Slider position;
        private Slider opacity;

        private void OnEnable()
        {
            var document = GetComponent<UIDocument>();
            if (lottieAsset == null || document.visualTreeAsset == null)
            {
                Debug.LogError(
                    "Assign the sample LottieAsset and UIDocument source UXML, or use " +
                    "BabyCheese > Lottie > Samples > Create UI Toolkit Playback Scene.",
                    this);
                return;
            }

            VisualElement root = document.rootVisualElement;
            elements = new[]
            {
                root.Q<LottieElement>("managed"),
                root.Q<LottieElement>("native"),
                root.Q<LottieElement>("independent")
            };
            cards = root.Q("cards");
            opacityGroup = root.Q("opacity-group");
            play = root.Q<Button>("play");
            pause = root.Q<Button>("pause");
            stop = root.Q<Button>("stop");
            resize = root.Q<Button>("resize");
            preserveAspect = root.Q<Toggle>("preserve-aspect");
            position = root.Q<Slider>("position");
            opacity = root.Q<Slider>("opacity");

            foreach (LottieElement element in elements)
            {
                element.Asset = lottieAsset;
                element.Play();
            }
            elements[2].SeekNormalized(0.5f);

            play.clicked += PlayAll;
            pause.clicked += PauseAll;
            stop.clicked += StopAll;
            resize.clicked += Resize;
            preserveAspect.RegisterValueChangedCallback(ChangeAspect);
            position.RegisterValueChangedCallback(Seek);
            opacity.RegisterValueChangedCallback(ChangeOpacity);

            root.Q<Label>("route").text =
                $"Active render paths: managed card = {elements[0].ActiveRenderPath}; " +
                $"native-preferred card = {elements[1].ActiveRenderPath}; " +
                $"independent card = {elements[2].ActiveRenderPath}.";
        }

        private void OnDisable()
        {
            if (play == null)
                return;

            play.clicked -= PlayAll;
            pause.clicked -= PauseAll;
            stop.clicked -= StopAll;
            resize.clicked -= Resize;
            preserveAspect.UnregisterValueChangedCallback(ChangeAspect);
            position.UnregisterValueChangedCallback(Seek);
            opacity.UnregisterValueChangedCallback(ChangeOpacity);
        }

        private void PlayAll()
        {
            foreach (LottieElement element in elements)
                element.Play();
        }

        private void PauseAll()
        {
            foreach (LottieElement element in elements)
                element.Pause();
        }

        private void StopAll()
        {
            foreach (LottieElement element in elements)
                element.Stop();
            position.SetValueWithoutNotify(0f);
        }

        private void Resize() => cards.ToggleInClassList("resized");

        private void ChangeAspect(ChangeEvent<bool> evt)
        {
            foreach (LottieElement element in elements)
                element.PreserveAspect = evt.newValue;
        }

        private void Seek(ChangeEvent<float> evt)
        {
            foreach (LottieElement element in elements)
            {
                element.Pause();
                element.SeekNormalized(evt.newValue);
            }
        }

        private void ChangeOpacity(ChangeEvent<float> evt) =>
            opacityGroup.style.opacity = evt.newValue;
    }
}
