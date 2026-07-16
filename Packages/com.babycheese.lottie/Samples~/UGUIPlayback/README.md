# UGUI Playback

Open `UGUIPlayback.unity` and enter Play Mode. The sample creates a real Canvas,
CanvasScaler, and EventSystem, then presents one managed `LottieGraphic`, one
native-preferred graphic (with its documented managed fallback), and one stretch
example. The hierarchy demonstrates a stencil `Mask`, a soft `RectMask2D`, and
`CanvasGroup` alpha. Use **Play**, **Pause**, and **Resize** to exercise playback
and a real RectTransform resize while toggling preserve-aspect fitting; each
panel is a separate Graphic instance. It uses the Input System UI module only
when the Input System is enabled; otherwise it uses Unity UGUI's standalone
module.

The sample uses a deliberately small package-local animation. Replace its
`lottieAsset` reference on the sample root to try another imported `LottieAsset`.
