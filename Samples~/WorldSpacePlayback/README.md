# World-Space Playback

Open `WorldSpacePlayback.unity` and enter Play Mode. The scene uses the package's real `LottieRenderer` runtime path and an imported `.tgs` animation.

To try import optimization, select `OrbitingCard.tgs`. Start with **Analyze**;
the animation continues to import as Original. **Optimize Safely** verifies and
imports an equivalent candidate when useful work can be removed. Use
**Advanced Optimization** only when a visually bounded result is appropriate,
then inspect it with **Compare**. Quick verification samples boundaries and
distributed frames; choose Full when every integer source frame must be tested.
Keep **Native Render Scale** unchanged while comparing source optimization:
render scale changes texture resolution and is a separate application-owned
quality decision. Verification covers canonical `1.0` plus the active scale;
changing it later marks the optimization proof outdated. **Use Original**
restores the default import behavior at any
time without modifying the `.tgs` source. Exported copies remain governed by
the input animation's license; see the package README before redistributing one.
