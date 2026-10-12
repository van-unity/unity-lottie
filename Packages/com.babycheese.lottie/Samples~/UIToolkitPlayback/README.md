# UI Toolkit Playback

1. Import **UI Toolkit Playback** from this package's **Samples** tab in Package
   Manager in a Unity 6000.3-or-newer URP project.
2. Wait for script compilation and animation import, then choose **BabyCheese >
   Lottie > Samples > Create UI Toolkit Playback Scene**.
3. Save the new scene and enter Play Mode. The command asks you to save any
   existing scene changes before opening the new scene. It creates a Panel
   Settings asset beside the imported sample, a `UIDocument`, and the sample
   component with all references assigned.

The source is ordinary UXML and USS: open `UIToolkitPlayback.uxml` in UI Builder
to edit its layout. Each animation is a `BabyCheese.Lottie.UIToolkit.LottieElement`.
The sample uses a package-authored 128 × 128 rotating card, based on the UGUI
sample, with explicit linear rotation easing. Replace `lottieAsset` on
`UIToolkitPlaybackSample` with your imported animation to try other content.
The sample component assigns that asset and
starts playback when enabled; no extra rendering GameObjects are created.

The three cards demonstrate:

- Managed meshes fitted to the element's content rectangle.
- Native-preferred playback, clipped by a rounded `overflow: hidden` parent.
  The actual render path is displayed beneath the controls; native startup
  failure uses the package's managed fallback and emits its diagnostic.
- The same asset with independent playback, a tint, and reverse half-speed.

**Play all**, **Pause all**, and **Stop all** control every element. Drag **Seek
all** to pause and scrub every clock. **Resize elements** changes USS dimensions;
**Preserve aspect** changes the fit inside those dimensions. **Clipped parent
opacity** changes the parent element's opacity, including its background and
Lottie child. Resize the Game view to exercise wrapping and the ScrollView.
The controls use UI Toolkit's standard keyboard and pointer interaction.

For a player build, save the created scene and add it to the active Build
Profile's scene list. The UXML, theme, animation, and Panel Settings are referenced
by the scene. Platform-native availability and fallback limits remain those
documented in the package README.

The scene setup command is confined to `Editor/`; playback uses a normal
`UIDocument`. There is no Canvas, camera capture, RenderTexture bridge, or custom
input loop. The rendering backends remain owned by the package.
