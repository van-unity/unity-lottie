using System;
using System.Collections.Generic;
using System.Globalization;
using BabyCheese.Lottie.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace BabyCheese.Lottie.Demo
{
    [RequireComponent(typeof(UIDocument))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class LottieGalleryScreen : MonoBehaviour
    {
        private static readonly List<string> SpeedLabels = new List<string>
        {
            "0.5×", "1×", "1.5×", "2×"
        };
        private static readonly float[] Speeds = { 0.5f, 1f, 1.5f, 2f };

        [SerializeField] private LottieAsset[] animations = Array.Empty<LottieAsset>();

        private VisualElement root;
        private LottieElement hero;
        private ScrollView library;
        private Label title;
        private Label metadata;
        private Label time;
        private Label state;
        private Label emptyMessage;
        private Label selectionNumber;
        private Label configurationError;
        private Button play;
        private Button restart;
        private Slider position;
        private DropdownField speed;
        private Button[] animationButtons = Array.Empty<Button>();
        private Action[] selectionCallbacks = Array.Empty<Action>();
        private IVisualElementScheduledItem refreshItem;
        private int selectedIndex = -1;
        private bool initialized;

        private void OnEnable()
        {
            VisualElement documentRoot = GetComponent<UIDocument>().rootVisualElement;
            root = documentRoot.Q("gallery-root");
            hero = documentRoot.Q<LottieElement>("hero-animation");
            library = documentRoot.Q<ScrollView>("animation-library");
            title = documentRoot.Q<Label>("animation-title");
            metadata = documentRoot.Q<Label>("animation-metadata");
            time = documentRoot.Q<Label>("playback-time");
            state = documentRoot.Q<Label>("playback-state");
            emptyMessage = documentRoot.Q<Label>("empty-message");
            selectionNumber = documentRoot.Q<Label>("selection-number");
            play = documentRoot.Q<Button>("play-pause");
            restart = documentRoot.Q<Button>("restart");
            position = documentRoot.Q<Slider>("playback-position");
            speed = documentRoot.Q<DropdownField>("playback-speed");
            Label count = documentRoot.Q<Label>("library-count");

            if (root == null || hero == null || library == null || title == null ||
                metadata == null || time == null || state == null || emptyMessage == null ||
                selectionNumber == null || play == null || restart == null ||
                position == null || speed == null || count == null)
            {
                const string message = "The gallery UI is incomplete. Assign LottieGallery.uxml to this UIDocument.";
                configurationError = new Label(message);
                configurationError.AddToClassList("configuration-error");
                documentRoot.Add(configurationError);
                Debug.LogError(message, this);
                return;
            }

            hero.PlayOnEnable = false;
            hero.LoopMode = LottieLoopMode.Loop;
            speed.choices = SpeedLabels;
            speed.SetValueWithoutNotify(SpeedLabels[1]);
            library.Clear();
            int countValue = animations?.Length ?? 0;
            count.text = countValue.ToString("00", CultureInfo.InvariantCulture);
            animationButtons = new Button[countValue];
            selectionCallbacks = new Action[countValue];
            int initialIndex = -1;
            for (int i = 0; i < countValue; i++)
            {
                LottieAsset asset = animations[i];
                int index = i;
                var button = new Button { name = $"animation-{i}" };
                button.AddToClassList("library-item");
                button.tooltip = asset != null ? asset.name : "Missing animation reference";
                button.Add(new Label((i + 1).ToString("00", CultureInfo.InvariantCulture))
                {
                    pickingMode = PickingMode.Ignore,
                    name = "item-number"
                });
                var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                copy.AddToClassList("library-item-copy");
                var nameLabel = new Label(asset != null ? asset.name : "Missing animation")
                {
                    pickingMode = PickingMode.Ignore
                };
                nameLabel.AddToClassList("library-item-name");
                copy.Add(nameLabel);
                var detail = new Label(asset != null && asset.IsValid
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} s  /  {1:0.##} fps",
                        asset.DurationSeconds, asset.FrameRate)
                    : "Unavailable") { pickingMode = PickingMode.Ignore };
                detail.AddToClassList("library-item-detail");
                copy.Add(detail);
                button.Add(copy);
                var selectedMark = new VisualElement { pickingMode = PickingMode.Ignore };
                selectedMark.AddToClassList("selection-mark");
                button.Add(selectedMark);
                selectionCallbacks[i] = () => SelectAnimation(index);
                button.clicked += selectionCallbacks[i];
                animationButtons[i] = button;
                library.Add(button);
                if (asset != null && asset.IsValid &&
                    (initialIndex < 0 || asset.name == "Fire Optimized"))
                    initialIndex = i;
            }

            play.clicked += TogglePlayback;
            restart.clicked += Restart;
            position.RegisterValueChangedCallback(Seek);
            speed.RegisterValueChangedCallback(ChangeSpeed);
            root.RegisterCallback<GeometryChangedEvent>(UpdateLayout);
            initialized = true;
            if (initialIndex >= 0)
                SelectAnimation(initialIndex);
            else
                ShowEmpty("No animation is ready to play. Assign imported Lottie assets to the gallery component.");
            refreshItem = root.schedule.Execute(RefreshPlayback).Every(50);
        }

        private void OnDisable()
        {
            refreshItem?.Pause();
            refreshItem = null;
            configurationError?.RemoveFromHierarchy();
            configurationError = null;
            if (!initialized)
                return;

            play.clicked -= TogglePlayback;
            restart.clicked -= Restart;
            position.UnregisterValueChangedCallback(Seek);
            speed.UnregisterValueChangedCallback(ChangeSpeed);
            root.UnregisterCallback<GeometryChangedEvent>(UpdateLayout);
            for (int i = 0; i < animationButtons.Length; i++)
                animationButtons[i].clicked -= selectionCallbacks[i];
            hero.Stop();
            hero.Asset = null;
            selectedIndex = -1;
            initialized = false;
        }

        private void SelectAnimation(int index)
        {
            if (selectedIndex == index)
                return;
            selectedIndex = index;
            for (int i = 0; i < animationButtons.Length; i++)
                animationButtons[i].EnableInClassList("is-selected", i == index);
            LottieAsset asset = animations[index];
            hero.Stop();
            hero.Asset = null;
            title.text = asset != null ? asset.name : "Missing animation";
            selectionNumber.text = $"{index + 1:00} / {animations.Length:00}";
            if (asset == null || !asset.IsValid)
            {
                ShowEmpty(asset == null
                    ? "This animation reference is missing. Assign it on the gallery component."
                    : "This animation could not be imported. Check its importer diagnostic in the Inspector.");
                emptyMessage.tooltip = asset != null ? asset.ImportDiagnostic : string.Empty;
                return;
            }

            hero.Asset = asset;
            hero.Speed = Speeds[speed.index];
            hero.Play();
            emptyMessage.style.display = DisplayStyle.None;
            play.SetEnabled(true);
            restart.SetEnabled(true);
            position.SetEnabled(true);
            speed.SetEnabled(true);
            metadata.text = string.Format(CultureInfo.InvariantCulture,
                "{0} × {1}   ·   {2:0.##} fps   ·   {3:0.00} s",
                asset.Width, asset.Height, asset.FrameRate, asset.DurationSeconds);
            RefreshPlayback();
        }

        private void ShowEmpty(string message)
        {
            if (selectedIndex < 0)
            {
                hero.Stop();
                hero.Asset = null;
                title.text = "No animation selected";
                selectionNumber.text = $"-- / {animations?.Length ?? 0:00}";
            }
            emptyMessage.text = message;
            emptyMessage.style.display = DisplayStyle.Flex;
            metadata.text = "Select an animation from the library";
            play.SetEnabled(false);
            restart.SetEnabled(false);
            position.SetEnabled(false);
            speed.SetEnabled(false);
            RefreshPlayback();
        }

        private void TogglePlayback()
        {
            if (hero.IsPlaying)
                hero.Pause();
            else
                hero.Play();
            RefreshPlayback();
        }

        private void Restart()
        {
            hero.SeekNormalized(0f);
            hero.Play();
            RefreshPlayback();
        }

        private void Seek(ChangeEvent<float> evt)
        {
            hero.Pause();
            hero.SeekNormalized(evt.newValue);
            RefreshPlayback();
        }

        private void ChangeSpeed(ChangeEvent<string> evt)
        {
            hero.Speed = Speeds[SpeedLabels.IndexOf(evt.newValue)];
        }

        private void RefreshPlayback()
        {
            bool isPlaying = hero.IsPlaying;
            play.text = isPlaying ? "Pause" : "Play";
            state.text = hero.Asset == null ? "No animation" : isPlaying ? "Playing" : "Paused";
            state.EnableInClassList("is-playing", isPlaying);
            position.SetValueWithoutNotify(hero.NormalizedTime);
            time.text = string.Format(CultureInfo.InvariantCulture, "{0:0.00} / {1:0.00} s",
                hero.TimeSeconds, hero.Asset != null ? hero.Asset.DurationSeconds : 0f);
        }

        private void UpdateLayout(GeometryChangedEvent evt)
        {
            bool compact = evt.newRect.width < 900f;
            root.EnableInClassList("is-compact", compact);
            root.EnableInClassList("is-short", evt.newRect.height < 700f);
            library.mode = compact ? ScrollViewMode.Horizontal : ScrollViewMode.Vertical;
            library.horizontalScrollerVisibility = compact
                ? ScrollerVisibility.Auto : ScrollerVisibility.Hidden;
            library.verticalScrollerVisibility = compact
                ? ScrollerVisibility.Hidden : ScrollerVisibility.Auto;
        }
    }
}
