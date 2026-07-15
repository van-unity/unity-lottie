using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BabyCheese.Lottie;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BabyCheese.Lottie.Editor
{
    internal static class DotLottieStateMachineImporter
    {
        internal static LottieAnimatorController Import(
            in LottieContainerStateMachine source,
            bool isManifestInitial,
            IReadOnlyDictionary<string, LottieAsset> animations,
            IReadOnlyList<LottieContainerResource> themes)
        {
            if (animations == null)
                throw new ArgumentNullException(nameof(animations));
            if (themes == null)
                throw new ArgumentNullException(nameof(themes));
            return new Parser(source, isManifestInitial, animations, themes).Parse();
        }

        private sealed class Parser
        {
            private const int MaximumStates = 256;
            private const int MaximumInputs = 256;
            private const int MaximumInteractions = 512;
            private const int MaximumTransitions = 4096;
            private const int MaximumGuardsPerTransition = 64;
            private const int MaximumActionsPerList = 256;
            private const int MaximumTotalActions = 4096;
            private const int MaximumStringLength = 4096;

            private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

            private readonly LottieContainerStateMachine source;
            private readonly byte[] sourceJsonUtf8;
            private readonly bool isManifestInitial;
            private readonly IReadOnlyDictionary<string, LottieAsset> animations;
            private readonly HashSet<string> themeIds = new(StringComparer.Ordinal);
            private readonly Dictionary<string, LottieAnimatorParameter> inputs =
                new(StringComparer.Ordinal);
            private readonly HashSet<string> stateNames = new(StringComparer.Ordinal);
            private readonly List<LottieAnimatorTransition> transitions = new();
            private readonly List<string> transitionPointers = new();
            private readonly List<string> warnings = new();
            private int totalActions;
            private int transitionOrdinal;
            private string globalStatePointer;

            internal Parser(
                in LottieContainerStateMachine importedSource,
                bool importedManifestInitial,
                IReadOnlyDictionary<string, LottieAsset> importedAnimations,
                IReadOnlyList<LottieContainerResource> importedThemes)
            {
                source = importedSource;
                sourceJsonUtf8 = importedSource.JsonUtf8;
                isManifestInitial = importedManifestInitial;
                animations = importedAnimations;
                for (var index = 0; index < importedThemes.Count; index++)
                {
                    if (importedThemes[index].AnimationIds.Count > 0)
                        themeIds.Add(importedThemes[index].Id);
                }
            }

            internal LottieAnimatorController Parse()
            {
                JObject root = ParseRoot();
                RejectUnknown(root, "/", "initial", "states", "interactions", "inputs");
                string initial = RequireString(root, "initial", "/initial", false);

                JArray inputTokens = OptionalArray(root, "inputs", "/inputs", MaximumInputs);
                var importedInputs = new LottieAnimatorParameter[inputTokens.Count];
                for (var index = 0; index < inputTokens.Count; index++)
                {
                    importedInputs[index] = ParseInput(
                        RequireObject(inputTokens[index], $"/inputs/{index}"),
                        $"/inputs/{index}");
                }

                JArray stateTokens = RequireArray(root, "states", "/states", MaximumStates);
                if (stateTokens.Count == 0)
                    Fail("/states", "must contain at least one state");
                var importedStates = new LottieAnimatorState[stateTokens.Count];
                for (var index = 0; index < stateTokens.Count; index++)
                {
                    importedStates[index] = ParseState(
                        RequireObject(stateTokens[index], $"/states/{index}"),
                        index,
                        $"/states/{index}");
                }
                if (!stateNames.Contains(initial))
                    Fail("/initial", $"state '{initial}' does not resolve with exact casing");

                for (var index = 0; index < transitions.Count; index++)
                {
                    if (!stateNames.Contains(transitions[index].DestinationStateId))
                    {
                        Fail(
                            transitionPointers[index] + "/toState",
                            $"state '{transitions[index].DestinationStateId}' does not resolve with exact casing");
                    }
                }

                JArray interactionTokens = OptionalArray(
                    root,
                    "interactions",
                    "/interactions",
                    MaximumInteractions);
                var importedInteractions = new LottieAnimatorInteraction[interactionTokens.Count];
                for (var index = 0; index < interactionTokens.Count; index++)
                {
                    importedInteractions[index] = ParseInteraction(
                        RequireObject(interactionTokens[index], $"/interactions/{index}"),
                        $"/interactions/{index}");
                }

                var controller = ScriptableObject.CreateInstance<LottieAnimatorController>();
                controller.name = string.IsNullOrEmpty(source.Name) ? source.Id : source.Name;
                controller.SetDotLottieV2ImportedData(
                    source.Id,
                    controller.name,
                    isManifestInitial,
                    source.Path,
                    ComputeSha256(sourceJsonUtf8),
                    sourceJsonUtf8,
                    string.Join("\n", warnings),
                    importedStates,
                    importedInputs,
                    transitions.ToArray(),
                    importedInteractions,
                    initial);
                if (!controller.TryValidate(out string failure))
                {
                    UnityEngine.Object.DestroyImmediate(controller);
                    Fail("/", "serialized controller validation failed: " + failure);
                }
                return controller;
            }

            private JObject ParseRoot()
            {
                try
                {
                    string json = StrictUtf8.GetString(sourceJsonUtf8);
                    if (json.Length > 0 && json[0] == '\uFEFF')
                        json = json.Substring(1);
                    using (var text = new StringReader(json))
                    using (var reader = new JsonTextReader(text)
                    {
                        MaxDepth = 64,
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Double
                    })
                    {
                        JToken token = JToken.ReadFrom(
                            reader,
                            new JsonLoadSettings
                            {
                                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
                                LineInfoHandling = LineInfoHandling.Load
                            });
                        if (reader.Read())
                            Fail("/", "contains multiple JSON root values");
                        if (!(token is JObject root))
                        {
                            Fail("/", "must contain a JSON object at its root");
                            return null;
                        }
                        return root;
                    }
                }
                catch (DecoderFallbackException exception)
                {
                    throw Error("/", "is not valid UTF-8", exception);
                }
                catch (JsonReaderException exception)
                {
                    throw Error("/", "is malformed JSON: " + exception.Message, exception);
                }
            }

            private LottieAnimatorParameter ParseInput(JObject item, string pointer)
            {
                string type = RequireString(item, "type", pointer + "/type", false);
                string name = RequireString(item, "name", pointer + "/name", false);
                if (inputs.ContainsKey(name))
                    Fail(pointer + "/name", $"input name '{name}' is duplicated");

                LottieAnimatorParameter parameter;
                switch (type)
                {
                    case "Numeric":
                        RejectUnknown(item, pointer, "type", "name", "value");
                        parameter = new LottieAnimatorParameter(
                            name,
                            name,
                            LottieAnimatorParameterType.Numeric);
                        parameter.SetDotLottieDefault(
                            RequireFiniteNumber(item, "value", pointer + "/value"));
                        break;
                    case "String":
                        RejectUnknown(item, pointer, "type", "name", "value");
                        parameter = new LottieAnimatorParameter(
                            name,
                            name,
                            LottieAnimatorParameterType.String);
                        parameter.SetDotLottieDefault(
                            RequireString(item, "value", pointer + "/value", true));
                        break;
                    case "Boolean":
                        RejectUnknown(item, pointer, "type", "name", "value");
                        parameter = new LottieAnimatorParameter(
                            name,
                            name,
                            LottieAnimatorParameterType.Boolean);
                        parameter.SetDefault(
                            RequireBoolean(item, "value", pointer + "/value"));
                        break;
                    case "Event":
                        RejectUnknown(item, pointer, "type", "name");
                        parameter = new LottieAnimatorParameter(
                            name,
                            name,
                            LottieAnimatorParameterType.Event);
                        break;
                    default:
                        Fail(pointer + "/type", $"unknown input discriminator '{type}'");
                        return null;
                }
                inputs.Add(name, parameter);
                return parameter;
            }

            private LottieAnimatorState ParseState(JObject item, int index, string pointer)
            {
                string type = RequireString(item, "type", pointer + "/type", false);
                LottieAnimatorStateKind kind;
                switch (type)
                {
                    case "PlaybackState":
                        kind = LottieAnimatorStateKind.Playback;
                        break;
                    case "GlobalState":
                        kind = LottieAnimatorStateKind.Global;
                        break;
                    default:
                        Fail(pointer + "/type", $"unknown state discriminator '{type}'");
                        return null;
                }
                if (kind == LottieAnimatorStateKind.Global)
                {
                    if (globalStatePointer != null)
                    {
                        Fail(
                            pointer + "/type",
                            $"multiple GlobalState declarations are rejected by pinned " +
                            $"dotlottie-rs behavior; first declaration is at {globalStatePointer}");
                    }
                    globalStatePointer = pointer;
                }

                RejectUnknown(
                    item,
                    pointer,
                    "name",
                    "type",
                    "animation",
                    "loop",
                    "loopCount",
                    "autoplay",
                    "final",
                    "mode",
                    "speed",
                    "segment",
                    "backgroundColor",
                    "entryActions",
                    "exitActions",
                    "transitions");
                string name = RequireString(item, "name", pointer + "/name", false);
                if (!stateNames.Add(name))
                    Fail(pointer + "/name", $"state name '{name}' is duplicated");

                string animationId = string.Empty;
                LottieAsset motion = null;
                if (kind == LottieAnimatorStateKind.Playback)
                {
                    animationId = RequireString(item, "animation", pointer + "/animation", true);
                    if (animationId.Length == 0)
                    {
                        Warn(pointer + "/animation", "accepted official compatibility form: empty animation means the currently active animation");
                    }
                    else if (!animations.TryGetValue(animationId, out motion))
                    {
                        Fail(pointer + "/animation", $"animation '{animationId}' is not declared/imported");
                    }
                }
                else
                {
                    string[] playbackOnly =
                    {
                        "animation", "loop", "loopCount", "autoplay", "final", "mode",
                        "speed", "segment", "backgroundColor"
                    };
                    for (var propertyIndex = 0; propertyIndex < playbackOnly.Length; propertyIndex++)
                    {
                        if (item[playbackOnly[propertyIndex]] != null)
                        {
                            Warn(
                                pointer + "/" + playbackOnly[propertyIndex],
                                "accepted official compatibility field on GlobalState; preserved but runtime behavior remains unavailable");
                        }
                    }
                    if (item["animation"] != null)
                    {
                        animationId = RequireString(item, "animation", pointer + "/animation", true);
                        if (animationId.Length > 0 && !animations.TryGetValue(animationId, out motion))
                            Fail(pointer + "/animation", $"animation '{animationId}' is not declared/imported");
                    }
                }

                bool hasLoop = item["loop"] != null;
                bool loop = hasLoop && RequireBoolean(item, "loop", pointer + "/loop");
                bool hasLoopCount = item["loopCount"] != null;
                int loopCount = hasLoopCount
                    ? RequirePositiveInteger(item, "loopCount", pointer + "/loopCount")
                    : 0;
                bool hasAutoplay = item["autoplay"] != null;
                bool autoplay = hasAutoplay && RequireBoolean(item, "autoplay", pointer + "/autoplay");
                bool hasFinal = item["final"] != null;
                bool final = hasFinal && RequireBoolean(item, "final", pointer + "/final");
                bool hasMode = item["mode"] != null;
                LottieAnimatorPlaybackMode mode = hasMode
                    ? ParsePlaybackMode(RequireString(item, "mode", pointer + "/mode", false), pointer + "/mode")
                    : LottieAnimatorPlaybackMode.Forward;
                bool hasSpeed = item["speed"] != null;
                double speed = hasSpeed
                    ? RequireFiniteNumber(item, "speed", pointer + "/speed")
                    : 1d;
                bool hasSegment = item["segment"] != null;
                string segment = hasSegment
                    ? RequireString(item, "segment", pointer + "/segment", false)
                    : string.Empty;
                bool hasBackground = item["backgroundColor"] != null;
                uint background = hasBackground
                    ? RequireUInt32(item, "backgroundColor", pointer + "/backgroundColor")
                    : 0u;
                LottieAnimatorAction[] entryActions = ParseActions(
                    OptionalArray(item, "entryActions", pointer + "/entryActions", MaximumActionsPerList),
                    pointer + "/entryActions");
                LottieAnimatorAction[] exitActions = ParseActions(
                    OptionalArray(item, "exitActions", pointer + "/exitActions", MaximumActionsPerList),
                    pointer + "/exitActions");

                var state = new LottieAnimatorState(
                    name,
                    name,
                    motion,
                    new Vector2(80f + index % 4 * 240f, 40f + index / 4 * 150f));
                state.SetDotLottieV2Data(
                    kind,
                    animationId,
                    motion,
                    hasLoop,
                    loop,
                    hasLoopCount,
                    loopCount,
                    hasAutoplay,
                    autoplay,
                    hasFinal,
                    final,
                    hasMode,
                    mode,
                    hasSpeed,
                    speed,
                    hasSegment,
                    segment,
                    hasBackground,
                    background,
                    entryActions,
                    exitActions);

                JArray transitionTokens;
                if (item["transitions"] == null)
                {
                    Warn(pointer + "/transitions", "accepted schema compatibility form: omitted transitions treated as an empty ordered array");
                    transitionTokens = new JArray();
                }
                else
                {
                    transitionTokens = RequireArray(
                        item,
                        "transitions",
                        pointer + "/transitions",
                        MaximumTransitions);
                }
                if (transitions.Count > MaximumTransitions - transitionTokens.Count)
                    Fail(pointer + "/transitions", $"machine exceeds {MaximumTransitions} transitions");
                for (var transitionIndex = 0; transitionIndex < transitionTokens.Count; transitionIndex++)
                {
                    string transitionPointer = $"{pointer}/transitions/{transitionIndex}";
                    transitions.Add(ParseTransition(
                        RequireObject(
                            transitionTokens[transitionIndex],
                            transitionPointer),
                        name,
                        transitionPointer));
                    transitionPointers.Add(transitionPointer);
                }
                return state;
            }

            private LottieAnimatorTransition ParseTransition(
                JObject item,
                string sourceStateName,
                string pointer)
            {
                string type = RequireString(item, "type", pointer + "/type", false);
                LottieAnimatorTransitionKind kind;
                switch (type)
                {
                    case "Transition":
                        kind = LottieAnimatorTransitionKind.Immediate;
                        RejectUnknown(item, pointer, "type", "toState", "guards");
                        break;
                    case "Tweened":
                        kind = LottieAnimatorTransitionKind.Tweened;
                        RejectUnknown(
                            item,
                            pointer,
                            "type",
                            "toState",
                            "guards",
                            "duration",
                            "easing");
                        break;
                    default:
                        Fail(pointer + "/type", $"unknown transition discriminator '{type}'");
                        return null;
                }

                string destination = RequireString(item, "toState", pointer + "/toState", false);
                JArray guardTokens = OptionalArray(
                    item,
                    "guards",
                    pointer + "/guards",
                    MaximumGuardsPerTransition);
                var guards = new LottieAnimatorCondition[guardTokens.Count];
                for (var index = 0; index < guardTokens.Count; index++)
                {
                    guards[index] = ParseGuard(
                        RequireObject(guardTokens[index], $"{pointer}/guards/{index}"),
                        $"{pointer}/guards/{index}");
                }

                double duration = 0d;
                double[] easing = Array.Empty<double>();
                if (kind == LottieAnimatorTransitionKind.Tweened)
                {
                    duration = RequireFiniteNumber(item, "duration", pointer + "/duration");
                    if (duration < 0d)
                        Fail(pointer + "/duration", "must be non-negative");
                    JArray easingTokens = RequireArray(item, "easing", pointer + "/easing", 4);
                    if (easingTokens.Count != 4)
                        Fail(pointer + "/easing", "must contain exactly four cubic Bezier numbers");
                    easing = new[]
                    {
                        ReadFiniteNumber(easingTokens[0], pointer + "/easing/0"),
                        ReadFiniteNumber(easingTokens[1], pointer + "/easing/1"),
                        ReadFiniteNumber(easingTokens[2], pointer + "/easing/2"),
                        ReadFiniteNumber(easingTokens[3], pointer + "/easing/3")
                    };
                }

                string id = source.Id + "/transition/" + transitionOrdinal++;
                var transition = new LottieAnimatorTransition(id, sourceStateName, destination);
                transition.SetDotLottieV2Data(kind, duration, easing, guards);
                return transition;
            }

            private LottieAnimatorCondition ParseGuard(JObject item, string pointer)
            {
                string type = RequireString(item, "type", pointer + "/type", false);
                string inputName = RequireString(item, "inputName", pointer + "/inputName", false);
                switch (type)
                {
                    case "Numeric":
                        RejectUnknown(item, pointer, "type", "inputName", "conditionType", "compareTo");
                        RequireInput(inputName, LottieAnimatorParameterType.Numeric, pointer + "/inputName");
                        return new LottieAnimatorCondition(
                            LottieAnimatorGuardKind.Numeric,
                            inputName,
                            ParseComparison(
                                RequireString(item, "conditionType", pointer + "/conditionType", false),
                                true,
                                pointer + "/conditionType"),
                            ParseOperand(
                                RequireProperty(item, "compareTo", pointer + "/compareTo"),
                                LottieAnimatorParameterType.Numeric,
                                pointer + "/compareTo"));
                    case "String":
                        RejectUnknown(item, pointer, "type", "inputName", "conditionType", "compareTo");
                        RequireInput(inputName, LottieAnimatorParameterType.String, pointer + "/inputName");
                        return new LottieAnimatorCondition(
                            LottieAnimatorGuardKind.String,
                            inputName,
                            ParseComparison(
                                RequireString(item, "conditionType", pointer + "/conditionType", false),
                                false,
                                pointer + "/conditionType"),
                            ParseOperand(
                                RequireProperty(item, "compareTo", pointer + "/compareTo"),
                                LottieAnimatorParameterType.String,
                                pointer + "/compareTo"));
                    case "Boolean":
                        RejectUnknown(item, pointer, "type", "inputName", "conditionType", "compareTo");
                        RequireInput(inputName, LottieAnimatorParameterType.Boolean, pointer + "/inputName");
                        return new LottieAnimatorCondition(
                            LottieAnimatorGuardKind.Boolean,
                            inputName,
                            ParseComparison(
                                RequireString(item, "conditionType", pointer + "/conditionType", false),
                                false,
                                pointer + "/conditionType"),
                            ParseOperand(
                                RequireProperty(item, "compareTo", pointer + "/compareTo"),
                                LottieAnimatorParameterType.Boolean,
                                pointer + "/compareTo"));
                    case "Event":
                        RejectUnknown(item, pointer, "type", "inputName");
                        RequireInput(inputName, LottieAnimatorParameterType.Event, pointer + "/inputName");
                        return new LottieAnimatorCondition(
                            LottieAnimatorGuardKind.Event,
                            inputName,
                            LottieAnimatorComparison.Equal,
                            null);
                    default:
                        Fail(pointer + "/type", $"unknown guard discriminator '{type}'");
                        return null;
                }
            }

            private LottieAnimatorAction[] ParseActions(JArray tokens, string pointer)
            {
                if (totalActions > MaximumTotalActions - tokens.Count)
                    Fail(pointer, $"machine exceeds {MaximumTotalActions} actions");
                totalActions += tokens.Count;
                var result = new LottieAnimatorAction[tokens.Count];
                for (var index = 0; index < tokens.Count; index++)
                {
                    result[index] = ParseAction(
                        RequireObject(tokens[index], $"{pointer}/{index}"),
                        $"{pointer}/{index}");
                }
                return result;
            }

            private LottieAnimatorAction ParseAction(JObject item, string pointer)
            {
                string type = RequireString(item, "type", pointer + "/type", false);
                string inputName = string.Empty;
                bool hasValue = item["value"] != null;
                LottieAnimatorOperand value = null;
                LottieAnimatorOperand url = null;
                string target = string.Empty;
                LottieAnimatorActionType actionType;
                switch (type)
                {
                    case "OpenUrl":
                        actionType = LottieAnimatorActionType.OpenUrl;
                        RejectUnknown(item, pointer, "type", "url", "target");
                        url = ParseOperand(
                            RequireProperty(item, "url", pointer + "/url"),
                            LottieAnimatorParameterType.String,
                            pointer + "/url");
                        target = RequireString(item, "target", pointer + "/target", false);
                        if (target != "_blank" && target != "_self" && target != "_parent" &&
                            target != "_top" && target != "_unfencedTop")
                        {
                            Fail(pointer + "/target", $"unknown OpenUrl target '{target}'");
                        }
                        break;
                    case "SetTheme":
                        actionType = LottieAnimatorActionType.SetTheme;
                        RejectUnknown(item, pointer, "type", "value");
                        value = ParseOperand(
                            RequireProperty(item, "value", pointer + "/value"),
                            LottieAnimatorParameterType.String,
                            pointer + "/value");
                        if (value.Kind == LottieAnimatorOperandKind.StringLiteral &&
                            !themeIds.Contains(value.StringValue))
                        {
                            Fail(
                                pointer + "/value",
                                $"theme '{value.StringValue}' is not declared and compatible with an animation");
                        }
                        break;
                    case "Increment":
                    case "Decrement":
                        actionType = type == "Increment"
                            ? LottieAnimatorActionType.Increment
                            : LottieAnimatorActionType.Decrement;
                        RejectUnknown(item, pointer, "type", "inputName", "value");
                        inputName = RequireInputName(
                            item,
                            LottieAnimatorParameterType.Numeric,
                            pointer);
                        if (hasValue)
                        {
                            value = ParseOperand(
                                item["value"],
                                LottieAnimatorParameterType.Numeric,
                                pointer + "/value");
                        }
                        else
                        {
                            value = NumericOperand(1d);
                        }
                        break;
                    case "Toggle":
                        actionType = LottieAnimatorActionType.Toggle;
                        RejectUnknown(item, pointer, "type", "inputName");
                        inputName = RequireInputName(
                            item,
                            LottieAnimatorParameterType.Boolean,
                            pointer);
                        break;
                    case "SetBoolean":
                        actionType = LottieAnimatorActionType.SetBoolean;
                        RejectUnknown(item, pointer, "type", "inputName", "value");
                        inputName = RequireInputName(
                            item,
                            LottieAnimatorParameterType.Boolean,
                            pointer);
                        if (hasValue)
                            value = ParseOperand(item["value"], LottieAnimatorParameterType.Boolean, pointer + "/value");
                        else
                        {
                            value = BooleanOperand(true);
                            Warn(pointer + "/value", "accepted schema compatibility default: SetBoolean defaults to true");
                        }
                        break;
                    case "SetString":
                        actionType = LottieAnimatorActionType.SetString;
                        RejectUnknown(item, pointer, "type", "inputName", "value");
                        inputName = RequireInputName(
                            item,
                            LottieAnimatorParameterType.String,
                            pointer);
                        if (hasValue)
                            value = ParseOperand(item["value"], LottieAnimatorParameterType.String, pointer + "/value");
                        else
                        {
                            value = StringOperand(string.Empty);
                            Warn(pointer + "/value", "accepted schema compatibility default: SetString defaults to an empty string");
                        }
                        break;
                    case "SetNumeric":
                        actionType = LottieAnimatorActionType.SetNumeric;
                        RejectUnknown(item, pointer, "type", "inputName", "value");
                        inputName = RequireInputName(
                            item,
                            LottieAnimatorParameterType.Numeric,
                            pointer);
                        if (hasValue)
                            value = ParseOperand(item["value"], LottieAnimatorParameterType.Numeric, pointer + "/value");
                        else
                        {
                            value = NumericOperand(0d);
                            Warn(pointer + "/value", "accepted schema compatibility default: SetNumeric defaults to 0");
                        }
                        break;
                    case "Fire":
                        actionType = LottieAnimatorActionType.Fire;
                        RejectUnknown(item, pointer, "type", "inputName");
                        inputName = RequireInputName(item, LottieAnimatorParameterType.Event, pointer);
                        break;
                    case "Reset":
                        actionType = LottieAnimatorActionType.Reset;
                        RejectUnknown(item, pointer, "type", "inputName");
                        inputName = RequireString(item, "inputName", pointer + "/inputName", false);
                        if (!inputs.ContainsKey(inputName))
                            Fail(pointer + "/inputName", $"input '{inputName}' does not resolve with exact casing");
                        break;
                    case "SetFrame":
                    case "SetProgress":
                        actionType = type == "SetFrame"
                            ? LottieAnimatorActionType.SetFrame
                            : LottieAnimatorActionType.SetProgress;
                        RejectUnknown(item, pointer, "type", "value");
                        value = ParseOperand(
                            RequireProperty(item, "value", pointer + "/value"),
                            LottieAnimatorParameterType.Numeric,
                            pointer + "/value");
                        break;
                    case "FireCustomEvent":
                        actionType = LottieAnimatorActionType.FireCustomEvent;
                        RejectUnknown(item, pointer, "type", "value");
                        value = StringOperand(
                            RequireString(item, "value", pointer + "/value", true));
                        break;
                    default:
                        Fail(pointer + "/type", $"unknown action discriminator '{type}'");
                        return null;
                }

                return new LottieAnimatorAction(
                    actionType,
                    inputName,
                    hasValue,
                    value,
                    url,
                    target);
            }

            private LottieAnimatorInteraction ParseInteraction(JObject item, string pointer)
            {
                string type = RequireString(item, "type", pointer + "/type", false);
                LottieAnimatorInteractionType interactionType;
                bool completion;
                switch (type)
                {
                    case "PointerUp":
                        interactionType = LottieAnimatorInteractionType.PointerUp;
                        completion = false;
                        break;
                    case "PointerDown":
                        interactionType = LottieAnimatorInteractionType.PointerDown;
                        completion = false;
                        break;
                    case "PointerEnter":
                        interactionType = LottieAnimatorInteractionType.PointerEnter;
                        completion = false;
                        break;
                    case "PointerMove":
                        interactionType = LottieAnimatorInteractionType.PointerMove;
                        completion = false;
                        break;
                    case "PointerExit":
                        interactionType = LottieAnimatorInteractionType.PointerExit;
                        completion = false;
                        break;
                    case "Click":
                        interactionType = LottieAnimatorInteractionType.Click;
                        completion = false;
                        break;
                    case "OnComplete":
                        interactionType = LottieAnimatorInteractionType.OnComplete;
                        completion = true;
                        break;
                    case "OnLoopComplete":
                        interactionType = LottieAnimatorInteractionType.OnLoopComplete;
                        completion = true;
                        break;
                    default:
                        Fail(pointer + "/type", $"unknown interaction discriminator '{type}'");
                        return null;
                }

                bool hasLayerName = !completion && item["layerName"] != null;
                string layerName = hasLayerName
                    ? RequireString(item, "layerName", pointer + "/layerName", false)
                    : string.Empty;
                string stateName = completion
                    ? RequireString(item, "stateName", pointer + "/stateName", false)
                    : string.Empty;
                if (completion && !stateNames.Contains(stateName))
                    Fail(pointer + "/stateName", $"state '{stateName}' does not resolve with exact casing");
                if (completion)
                    RejectUnknown(item, pointer, "type", "stateName", "actions");
                else
                    RejectUnknown(item, pointer, "type", "layerName", "actions");
                if (type == "PointerMove" && hasLayerName)
                {
                    Warn(
                        pointer + "/layerName",
                        "accepted published PointerMove layerName compatibility field omitted by one embedded schema definition");
                }
                LottieAnimatorAction[] actions = ParseActions(
                    RequireArray(item, "actions", pointer + "/actions", MaximumActionsPerList),
                    pointer + "/actions");
                return new LottieAnimatorInteraction(
                    interactionType,
                    hasLayerName,
                    layerName,
                    stateName,
                    actions);
            }

            private LottieAnimatorOperand ParseOperand(
                JToken token,
                LottieAnimatorParameterType expectedType,
                string pointer)
            {
                if (token == null)
                    Fail(pointer, "is required");
                if (token.Type == JTokenType.String)
                {
                    string text = ReadString(token, pointer, true);
                    if (text.StartsWith("$", StringComparison.Ordinal))
                    {
                        string inputName = text.Substring(1);
                        if (inputName.Length == 0)
                            Fail(pointer, "input reference '$' has no input name");
                        RequireInput(inputName, expectedType, pointer);
                        return new LottieAnimatorOperand(
                            LottieAnimatorOperandKind.InputReference,
                            0d,
                            string.Empty,
                            false,
                            inputName);
                    }
                    if (expectedType != LottieAnimatorParameterType.String)
                    {
                        Fail(pointer, $"must be a {expectedType} literal or same-typed '$input' reference");
                    }
                    return StringOperand(text);
                }
                if (expectedType == LottieAnimatorParameterType.Numeric &&
                    (token.Type == JTokenType.Integer || token.Type == JTokenType.Float))
                {
                    return NumericOperand(ReadFiniteNumber(token, pointer));
                }
                if (expectedType == LottieAnimatorParameterType.Boolean &&
                    token.Type == JTokenType.Boolean)
                {
                    return BooleanOperand(token.Value<bool>());
                }
                Fail(pointer, $"must be a {expectedType} literal or same-typed '$input' reference");
                return null;
            }

            private static LottieAnimatorOperand NumericOperand(double value)
            {
                return new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.NumericLiteral,
                    value,
                    string.Empty,
                    false,
                    string.Empty);
            }

            private static LottieAnimatorOperand StringOperand(string value)
            {
                return new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.StringLiteral,
                    0d,
                    value,
                    false,
                    string.Empty);
            }

            private static LottieAnimatorOperand BooleanOperand(bool value)
            {
                return new LottieAnimatorOperand(
                    LottieAnimatorOperandKind.BooleanLiteral,
                    0d,
                    string.Empty,
                    value,
                    string.Empty);
            }

            private LottieAnimatorComparison ParseComparison(
                string value,
                bool numeric,
                string pointer)
            {
                LottieAnimatorComparison comparison;
                switch (value)
                {
                    case "Equal":
                        comparison = LottieAnimatorComparison.Equal;
                        break;
                    case "NotEqual":
                        comparison = LottieAnimatorComparison.NotEqual;
                        break;
                    case "LessThan" when numeric:
                        comparison = LottieAnimatorComparison.LessThan;
                        break;
                    case "LessThanOrEqual" when numeric:
                        comparison = LottieAnimatorComparison.LessThanOrEqual;
                        break;
                    case "GreaterThan" when numeric:
                        comparison = LottieAnimatorComparison.GreaterThan;
                        break;
                    case "GreaterThanOrEqual" when numeric:
                        comparison = LottieAnimatorComparison.GreaterThanOrEqual;
                        break;
                    default:
                        string normalized = value.ToLowerInvariant();
                        if (normalized == "equal" || normalized == "equals")
                            comparison = LottieAnimatorComparison.Equal;
                        else if (normalized == "notequal" || normalized == "notequals")
                            comparison = LottieAnimatorComparison.NotEqual;
                        else if (numeric && normalized == "lessthan")
                            comparison = LottieAnimatorComparison.LessThan;
                        else if (numeric && normalized == "lessthanorequal")
                            comparison = LottieAnimatorComparison.LessThanOrEqual;
                        else if (numeric && normalized == "greaterthan")
                            comparison = LottieAnimatorComparison.GreaterThan;
                        else if (numeric && normalized == "greaterthanorequal")
                            comparison = LottieAnimatorComparison.GreaterThanOrEqual;
                        else
                        {
                            Fail(pointer, $"unknown or incompatible conditionType '{value}'");
                            return default;
                        }
                        Warn(pointer, $"accepted official compatibility casing '{value}' as '{comparison}'");
                        break;
                }
                return comparison;
            }

            private LottieAnimatorPlaybackMode ParsePlaybackMode(string value, string pointer)
            {
                switch (value)
                {
                    case "Forward":
                        return LottieAnimatorPlaybackMode.Forward;
                    case "Reverse":
                        return LottieAnimatorPlaybackMode.Reverse;
                    case "Bounce":
                        return LottieAnimatorPlaybackMode.Bounce;
                    case "ReverseBounce":
                        return LottieAnimatorPlaybackMode.ReverseBounce;
                    default:
                        Fail(pointer, $"unknown playback mode '{value}'");
                        return default;
                }
            }

            private string RequireInputName(
                JObject item,
                LottieAnimatorParameterType expectedType,
                string pointer)
            {
                string inputName = RequireString(
                    item,
                    "inputName",
                    pointer + "/inputName",
                    false);
                RequireInput(inputName, expectedType, pointer + "/inputName");
                return inputName;
            }

            private void RequireInput(
                string inputName,
                LottieAnimatorParameterType expectedType,
                string pointer)
            {
                if (!inputs.TryGetValue(inputName, out LottieAnimatorParameter input))
                    Fail(pointer, $"input '{inputName}' does not resolve with exact casing");
                if (input.Type != expectedType)
                {
                    Fail(
                        pointer,
                        $"input '{inputName}' is {input.Type}, expected {expectedType}");
                }
            }

            private JArray OptionalArray(
                JObject item,
                string property,
                string pointer,
                int maximum)
            {
                JToken token = item[property];
                if (token == null)
                    return new JArray();
                return ReadArray(token, pointer, maximum);
            }

            private JArray RequireArray(
                JObject item,
                string property,
                string pointer,
                int maximum)
            {
                return ReadArray(RequireProperty(item, property, pointer), pointer, maximum);
            }

            private JArray ReadArray(JToken token, string pointer, int maximum)
            {
                if (!(token is JArray array))
                {
                    Fail(pointer, "must be an array");
                    return null;
                }
                if (array.Count > maximum)
                    Fail(pointer, $"contains {array.Count} items; maximum is {maximum}");
                return array;
            }

            private JObject RequireObject(JToken token, string pointer)
            {
                if (!(token is JObject item))
                {
                    Fail(pointer, "must be an object");
                    return null;
                }
                return item;
            }

            private JToken RequireProperty(JObject item, string property, string pointer)
            {
                JToken token = item[property];
                if (token == null || token.Type == JTokenType.Null)
                    Fail(pointer, "is required");
                return token;
            }

            private string RequireString(
                JObject item,
                string property,
                string pointer,
                bool allowEmpty)
            {
                return ReadString(RequireProperty(item, property, pointer), pointer, allowEmpty);
            }

            private string ReadString(JToken token, string pointer, bool allowEmpty)
            {
                if (token.Type != JTokenType.String)
                    Fail(pointer, "must be a string");
                string value = token.Value<string>() ?? string.Empty;
                if (!allowEmpty && value.Length == 0)
                    Fail(pointer, "must not be empty");
                if (value.Length > MaximumStringLength)
                    Fail(pointer, $"exceeds the {MaximumStringLength}-character limit");
                return value;
            }

            private bool RequireBoolean(JObject item, string property, string pointer)
            {
                JToken token = RequireProperty(item, property, pointer);
                if (token.Type != JTokenType.Boolean)
                    Fail(pointer, "must be a Boolean");
                return token.Value<bool>();
            }

            private double RequireFiniteNumber(JObject item, string property, string pointer)
            {
                return ReadFiniteNumber(RequireProperty(item, property, pointer), pointer);
            }

            private double ReadFiniteNumber(JToken token, string pointer)
            {
                if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
                    Fail(pointer, "must be a number");
                double value = token.Value<double>();
                if (double.IsNaN(value) || double.IsInfinity(value))
                    Fail(pointer, "must be finite");
                return value;
            }

            private int RequirePositiveInteger(JObject item, string property, string pointer)
            {
                JToken token = RequireProperty(item, property, pointer);
                if (token.Type != JTokenType.Integer)
                    Fail(pointer, "must be an integer");
                long value;
                try
                {
                    value = token.Value<long>();
                }
                catch (Exception exception) when (exception is OverflowException or FormatException)
                {
                    throw Error(pointer, "is outside the supported integer range", exception);
                }
                if (value < 1L || value > int.MaxValue)
                    Fail(pointer, $"must be between 1 and {int.MaxValue}");
                return (int)value;
            }

            private uint RequireUInt32(JObject item, string property, string pointer)
            {
                JToken token = RequireProperty(item, property, pointer);
                if (token.Type != JTokenType.Integer)
                    Fail(pointer, "must be an unsigned 32-bit integer");
                try
                {
                    decimal value = token.Value<decimal>();
                    if (value < uint.MinValue || value > uint.MaxValue || decimal.Truncate(value) != value)
                        Fail(pointer, "must be an unsigned 32-bit integer");
                    return (uint)value;
                }
                catch (Exception exception) when (exception is OverflowException or FormatException)
                {
                    throw Error(pointer, "must be an unsigned 32-bit integer", exception);
                }
            }

            private void RejectUnknown(JObject item, string pointer, params string[] allowed)
            {
                foreach (JProperty property in item.Properties())
                {
                    var accepted = false;
                    for (var index = 0; index < allowed.Length; index++)
                    {
                        if (string.Equals(property.Name, allowed[index], StringComparison.Ordinal))
                        {
                            accepted = true;
                            break;
                        }
                    }
                    if (!accepted)
                        Fail(pointer + "/" + EscapePointer(property.Name), $"unknown property '{property.Name}'");
                }
            }

            private void Warn(string pointer, string message)
            {
                warnings.Add($"{source.Id} {source.Path} {pointer}: {message}.");
            }

            private void Fail(string pointer, string message)
            {
                throw Error(pointer, message);
            }

            private FormatException Error(
                string pointer,
                string message,
                Exception inner = null)
            {
                string full =
                    $"dotLottie state machine '{source.Id}' entry '{source.Path}' at '{pointer}': {message}.";
                return inner == null
                    ? new FormatException(full)
                    : new FormatException(full, inner);
            }

            private static string EscapePointer(string value)
            {
                return value.Replace("~", "~0").Replace("/", "~1");
            }

            private static string ComputeSha256(byte[] bytes)
            {
                using (var algorithm = SHA256.Create())
                {
                    byte[] hash = algorithm.ComputeHash(bytes);
                    var result = new StringBuilder(hash.Length * 2);
                    for (var index = 0; index < hash.Length; index++)
                        result.Append(hash[index].ToString("x2"));
                    return result.ToString();
                }
            }
        }
    }
}
