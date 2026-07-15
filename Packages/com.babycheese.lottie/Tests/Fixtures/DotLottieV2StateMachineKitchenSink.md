# Project-owned dotLottie v2 state-machine fixture

`DotLottieV2StateMachineKitchenSink.lottie` is a minimal fixture authored for
this package. It is not copied from a third-party animation and contains only an
empty 32×32 animation, an empty theme, and one state machine.

The machine exercises every published Task 1 state, input, guard, action,
interaction, and transition shape, plus documented compatibility cases for
GlobalState playback fields, PointerMove `layerName`, a schema-defaulted setter,
and official lowercase condition casing.

For human inspection, select the `.lottie` asset, confirm the importer lists
`Kitchen Sink` as the initial valid/runnable machine, open it in **Lottie
Animator**, verify the imported read-only banner and graph data, then use
**Extract Editable Copy…**. For Task 2 runtime inspection, opt into the initial
embedded machine on `LottieRenderer`; host-routed interactions are available,
while automatic Unity layer hit testing remains a Task 3 boundary.
