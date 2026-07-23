using System;
using UnityEngine;

namespace BabyCheese.Lottie
{
    /// <summary>Identifies the execution semantics represented by a controller graph.</summary>
    public enum LottieAnimatorSemanticMode
    {
        UnityAuthored = 0,
        DotLottieV2 = 1
    }

    /// <summary>Identifies a playback state or dotLottie global override state.</summary>
    public enum LottieAnimatorStateKind
    {
        Playback = 0,
        Global = 1
    }

    /// <summary>Defines the direction cycle declared by a dotLottie playback state.</summary>
    public enum LottieAnimatorPlaybackMode
    {
        Forward = 0,
        Reverse = 1,
        Bounce = 2,
        ReverseBounce = 3
    }

    /// <summary>Identifies an immediate or cubic-Bezier dotLottie transition.</summary>
    public enum LottieAnimatorTransitionKind
    {
        Immediate = 0,
        Tweened = 1
    }

    /// <summary>Identifies the typed condition represented by a transition guard.</summary>
    public enum LottieAnimatorGuardKind
    {
        UnityParameter = 0,
        Numeric = 1,
        String = 2,
        Boolean = 3,
        Event = 4
    }

    /// <summary>Defines the comparison performed by a typed dotLottie guard.</summary>
    public enum LottieAnimatorComparison
    {
        Equal = 0,
        NotEqual = 1,
        LessThan = 2,
        LessThanOrEqual = 3,
        GreaterThan = 4,
        GreaterThanOrEqual = 5
    }

    /// <summary>Identifies a literal value or typed input reference used by an action or guard.</summary>
    public enum LottieAnimatorOperandKind
    {
        None = 0,
        NumericLiteral = 1,
        StringLiteral = 2,
        BooleanLiteral = 3,
        InputReference = 4
    }

    /// <summary>Identifies a published dotLottie v2 state-machine action.</summary>
    public enum LottieAnimatorActionType
    {
        OpenUrl = 0,
        SetTheme = 1,
        Increment = 2,
        Decrement = 3,
        Toggle = 4,
        SetBoolean = 5,
        SetString = 6,
        SetNumeric = 7,
        Fire = 8,
        Reset = 9,
        SetFrame = 10,
        SetProgress = 11,
        FireCustomEvent = 12
    }

    /// <summary>Identifies a published dotLottie v2 state-machine interaction.</summary>
    public enum LottieAnimatorInteractionType
    {
        PointerUp = 0,
        PointerDown = 1,
        PointerEnter = 2,
        PointerMove = 3,
        PointerExit = 4,
        Click = 5,
        OnComplete = 6,
        OnLoopComplete = 7
    }

    public enum LottieAnimatorParameterType
    {
        Float = 0,
        Integer = 1,
        Bool = 2,
        Trigger = 3,
        Numeric = 4,
        String = 5,
        Boolean = 6,
        Event = 7
    }

    public enum LottieAnimatorConditionMode
    {
        If = 0,
        IfNot = 1,
        Greater = 2,
        Less = 3,
        Equals = 4,
        NotEqual = 5
    }

    /// <summary>Reports the observable lifecycle state of a dotLottie v2 state machine.</summary>
    public enum LottieStateMachineStatus
    {
        Stopped = 0,
        Running = 1,
        Tweening = 2
    }

    /// <summary>Describes one synchronous typed state-machine input notification.</summary>
    public readonly struct LottieStateMachineInputChange
    {
        public string Name { get; }
        public LottieAnimatorParameterType Type { get; }
        public double PreviousNumericValue { get; }
        public double NumericValue { get; }
        public string PreviousStringValue { get; }
        public string StringValue { get; }
        public bool PreviousBooleanValue { get; }
        public bool BooleanValue { get; }
        public bool Changed { get; }

        internal LottieStateMachineInputChange(
            string name,
            LottieAnimatorParameterType type,
            double previousNumericValue,
            double numericValue,
            string previousStringValue,
            string stringValue,
            bool previousBooleanValue,
            bool booleanValue,
            bool changed)
        {
            Name = name ?? string.Empty;
            Type = type;
            PreviousNumericValue = previousNumericValue;
            NumericValue = numericValue;
            PreviousStringValue = previousStringValue ?? string.Empty;
            StringValue = stringValue ?? string.Empty;
            PreviousBooleanValue = previousBooleanValue;
            BooleanValue = booleanValue;
            Changed = changed;
        }
    }

    /// <summary>Identifies one ordered state-machine transition notification.</summary>
    public readonly struct LottieStateMachineTransitionEvent
    {
        public string PreviousStateName { get; }
        public string StateName { get; }
        public bool IsTweened { get; }

        internal LottieStateMachineTransitionEvent(
            string previousStateName,
            string stateName,
            bool isTweened)
        {
            PreviousStateName = previousStateName ?? string.Empty;
            StateName = stateName ?? string.Empty;
            IsTweened = isTweened;
        }
    }

    /// <summary>
    /// Carries a validated URL action to the host. The package never performs the platform URL
    /// operation; hosts decide whether and how to honor an allowed request.
    /// </summary>
    public readonly struct LottieOpenUrlRequest
    {
        public string Url { get; }
        public string Target { get; }
        public string StateName { get; }
        public bool IsAllowed { get; }
        public bool HadTrustedUserInteraction { get; }
        public string Diagnostic { get; }

        internal LottieOpenUrlRequest(
            string url,
            string target,
            string stateName,
            bool isAllowed,
            bool hadTrustedUserInteraction,
            string diagnostic)
        {
            Url = url ?? string.Empty;
            Target = target ?? string.Empty;
            StateName = stateName ?? string.Empty;
            IsAllowed = isAllowed;
            HadTrustedUserInteraction = hadTrustedUserInteraction;
            Diagnostic = diagnostic ?? string.Empty;
        }
    }

    /// <summary>Stores a concrete typed literal or exact input reference.</summary>
    [Serializable]
    public sealed class LottieAnimatorOperand
    {
        [SerializeField] private LottieAnimatorOperandKind kind;
        [SerializeField] private double numericValue;
        [SerializeField] private string stringValue;
        [SerializeField] private bool booleanValue;
        [SerializeField] private string inputName;

        public LottieAnimatorOperandKind Kind => kind;
        public double NumericValue => numericValue;
        public string StringValue => stringValue;
        public bool BooleanValue => booleanValue;
        public string InputName => inputName;

        internal LottieAnimatorOperand(
            LottieAnimatorOperandKind operandKind,
            double operandNumericValue,
            string operandStringValue,
            bool operandBooleanValue,
            string operandInputName)
        {
            kind = operandKind;
            numericValue = operandNumericValue;
            stringValue = operandStringValue ?? string.Empty;
            booleanValue = operandBooleanValue;
            inputName = operandInputName ?? string.Empty;
        }
    }

    /// <summary>Stores one ordered dotLottie action without executing it.</summary>
    [Serializable]
    public sealed class LottieAnimatorAction
    {
        [SerializeField] private LottieAnimatorActionType type;
        [SerializeField] private string inputName;
        [SerializeField] private bool hasValue;
        [SerializeField] private LottieAnimatorOperand value;
        [SerializeField] private LottieAnimatorOperand url;
        [SerializeField] private string target;

        public LottieAnimatorActionType Type => type;
        public string InputName => inputName;
        public bool HasValue => hasValue;
        public LottieAnimatorOperand Value => value;
        public LottieAnimatorOperand Url => url;
        public string Target => target;

        internal LottieAnimatorAction(
            LottieAnimatorActionType actionType,
            string actionInputName,
            bool actionHasValue,
            LottieAnimatorOperand actionValue,
            LottieAnimatorOperand actionUrl,
            string actionTarget)
        {
            type = actionType;
            inputName = actionInputName ?? string.Empty;
            hasValue = actionHasValue;
            value = actionValue;
            url = actionUrl;
            target = actionTarget ?? string.Empty;
        }
    }

    /// <summary>Stores one ordered pointer or playback-completion interaction.</summary>
    [Serializable]
    public sealed class LottieAnimatorInteraction
    {
        [SerializeField] private LottieAnimatorInteractionType type;
        [SerializeField] private bool hasLayerName;
        [SerializeField] private string layerName;
        [SerializeField] private string stateName;
        [SerializeField] private LottieAnimatorAction[] actions =
            Array.Empty<LottieAnimatorAction>();

        public LottieAnimatorInteractionType Type => type;
        public bool HasLayerName => hasLayerName;
        public string LayerName => layerName;
        public string StateName => stateName;
        public ReadOnlySpan<LottieAnimatorAction> Actions =>
            actions ?? Array.Empty<LottieAnimatorAction>();

        internal LottieAnimatorInteraction(
            LottieAnimatorInteractionType interactionType,
            bool interactionHasLayerName,
            string interactionLayerName,
            string interactionStateName,
            LottieAnimatorAction[] interactionActions)
        {
            type = interactionType;
            hasLayerName = interactionHasLayerName;
            layerName = interactionLayerName ?? string.Empty;
            stateName = interactionStateName ?? string.Empty;
            actions = interactionActions ?? Array.Empty<LottieAnimatorAction>();
        }
    }

    [Serializable]
    public sealed class LottieAnimatorState
    {
        [SerializeField] private string id;
        [SerializeField] private string name;
        [SerializeField] private LottieAsset motion;
        [SerializeField] private float speed = 1f;
        [SerializeField] private LottieLoopMode loopMode = LottieLoopMode.Loop;
        [SerializeField] private Vector2 position;
        [SerializeField] private LottieAnimatorStateKind kind;
        [SerializeField] private string animationId;
        [SerializeField] private bool hasLoop;
        [SerializeField] private bool loop;
        [SerializeField] private bool hasLoopCount;
        [SerializeField] private int loopCount;
        [SerializeField] private bool hasAutoplay;
        [SerializeField] private bool autoplay;
        [SerializeField] private bool hasFinal;
        [SerializeField] private bool final;
        [SerializeField] private bool hasPlaybackMode;
        [SerializeField] private LottieAnimatorPlaybackMode playbackMode;
        [SerializeField] private bool hasV2Speed;
        [SerializeField] private double v2Speed = 1d;
        [SerializeField] private bool hasSegment;
        [SerializeField] private string segment;
        [SerializeField] private bool hasBackgroundColor;
        [SerializeField] private uint backgroundColor;
        [SerializeField] private LottieAnimatorAction[] entryActions =
            Array.Empty<LottieAnimatorAction>();
        [SerializeField] private LottieAnimatorAction[] exitActions =
            Array.Empty<LottieAnimatorAction>();

        public string Id => id;
        public string Name => name;
        public LottieAsset Motion => motion;
        public float Speed => speed;
        public LottieLoopMode LoopMode => loopMode;
        public Vector2 Position => position;
        public LottieAnimatorStateKind Kind => kind;
        public string AnimationId => animationId;
        public bool HasLoop => hasLoop;
        public bool Loop => loop;
        public bool HasLoopCount => hasLoopCount;
        public int LoopCount => loopCount;
        public bool HasAutoplay => hasAutoplay;
        public bool Autoplay => autoplay;
        public bool HasFinal => hasFinal;
        public bool Final => final;
        public bool HasPlaybackMode => hasPlaybackMode;
        public LottieAnimatorPlaybackMode PlaybackMode => playbackMode;
        public bool HasV2Speed => hasV2Speed;
        public double V2Speed => v2Speed;
        public bool HasSegment => hasSegment;
        public string Segment => segment;
        public bool HasBackgroundColor => hasBackgroundColor;
        public uint BackgroundColor => backgroundColor;
        public ReadOnlySpan<LottieAnimatorAction> EntryActions =>
            entryActions ?? Array.Empty<LottieAnimatorAction>();
        public ReadOnlySpan<LottieAnimatorAction> ExitActions =>
            exitActions ?? Array.Empty<LottieAnimatorAction>();

        internal LottieAnimatorState(
            string stateId,
            string stateName,
            LottieAsset stateMotion,
            Vector2 graphPosition)
        {
            id = stateId ?? string.Empty;
            name = stateName ?? string.Empty;
            motion = stateMotion;
            speed = 1f;
            loopMode = LottieLoopMode.Loop;
            position = graphPosition;
            kind = LottieAnimatorStateKind.Playback;
            animationId = stateMotion != null ? stateMotion.AnimationId : string.Empty;
        }

        internal void SetName(string value)
        {
            name = value ?? string.Empty;
        }

        internal void SetMotion(LottieAsset value)
        {
            motion = value;
        }

        internal void SetSpeed(float value)
        {
            speed = value;
        }

        internal void SetLoopMode(LottieLoopMode value)
        {
            loopMode = value;
        }

        internal void SetPosition(Vector2 value)
        {
            position = value;
        }

        internal void SetDotLottieV2Data(
            LottieAnimatorStateKind stateKind,
            string stateAnimationId,
            LottieAsset stateMotion,
            bool stateHasLoop,
            bool stateLoop,
            bool stateHasLoopCount,
            int stateLoopCount,
            bool stateHasAutoplay,
            bool stateAutoplay,
            bool stateHasFinal,
            bool stateFinal,
            bool stateHasPlaybackMode,
            LottieAnimatorPlaybackMode statePlaybackMode,
            bool stateHasSpeed,
            double stateSpeed,
            bool stateHasSegment,
            string stateSegment,
            bool stateHasBackgroundColor,
            uint stateBackgroundColor,
            LottieAnimatorAction[] stateEntryActions,
            LottieAnimatorAction[] stateExitActions)
        {
            kind = stateKind;
            animationId = stateAnimationId ?? string.Empty;
            motion = stateMotion;
            hasLoop = stateHasLoop;
            loop = stateLoop;
            hasLoopCount = stateHasLoopCount;
            loopCount = stateLoopCount;
            hasAutoplay = stateHasAutoplay;
            autoplay = stateAutoplay;
            hasFinal = stateHasFinal;
            final = stateFinal;
            hasPlaybackMode = stateHasPlaybackMode;
            playbackMode = statePlaybackMode;
            hasV2Speed = stateHasSpeed;
            v2Speed = stateSpeed;
            hasSegment = stateHasSegment;
            segment = stateSegment ?? string.Empty;
            hasBackgroundColor = stateHasBackgroundColor;
            backgroundColor = stateBackgroundColor;
            entryActions = stateEntryActions ?? Array.Empty<LottieAnimatorAction>();
            exitActions = stateExitActions ?? Array.Empty<LottieAnimatorAction>();
        }
    }

    [Serializable]
    public sealed class LottieAnimatorParameter
    {
        [SerializeField] private string id;
        [SerializeField] private string name;
        [SerializeField] private LottieAnimatorParameterType type;
        [SerializeField] private float defaultFloat;
        [SerializeField] private int defaultInteger;
        [SerializeField] private bool defaultBool;
        [SerializeField] private double defaultNumeric;
        [SerializeField] private string defaultString;

        public string Id => id;
        public string Name => name;
        public int NameHash => LottieAnimatorController.StringToHash(name);
        public LottieAnimatorParameterType Type => type;
        public float DefaultFloat => defaultFloat;
        public int DefaultInteger => defaultInteger;
        public bool DefaultBool => defaultBool;
        public double DefaultNumeric => defaultNumeric;
        public string DefaultString => defaultString;

        internal LottieAnimatorParameter(
            string parameterId,
            string parameterName,
            LottieAnimatorParameterType parameterType)
        {
            id = parameterId ?? string.Empty;
            name = parameterName ?? string.Empty;
            type = parameterType;
        }

        internal void SetName(string value)
        {
            name = value ?? string.Empty;
        }

        internal void SetDefault(float value)
        {
            defaultFloat = value;
        }

        internal void SetDefault(int value)
        {
            defaultInteger = value;
        }

        internal void SetDefault(bool value)
        {
            defaultBool = value;
        }

        internal void SetDotLottieDefault(double value)
        {
            defaultNumeric = value;
        }

        internal void SetDotLottieDefault(string value)
        {
            defaultString = value ?? string.Empty;
        }
    }

    [Serializable]
    public sealed class LottieAnimatorCondition
    {
        [SerializeField] private string parameterId;
        [SerializeField] private LottieAnimatorConditionMode mode;
        [SerializeField] private float threshold;
        [SerializeField] private LottieAnimatorGuardKind guardKind;
        [SerializeField] private string inputName;
        [SerializeField] private LottieAnimatorComparison comparison;
        [SerializeField] private LottieAnimatorOperand compareTo;

        public string ParameterId => parameterId;
        public LottieAnimatorConditionMode Mode => mode;
        public float Threshold => threshold;
        public LottieAnimatorGuardKind GuardKind => guardKind;
        public string InputName => inputName;
        public LottieAnimatorComparison Comparison => comparison;
        public LottieAnimatorOperand CompareTo => compareTo;

        internal LottieAnimatorCondition(
            string conditionParameterId,
            LottieAnimatorConditionMode conditionMode,
            float conditionThreshold)
        {
            parameterId = conditionParameterId ?? string.Empty;
            mode = conditionMode;
            threshold = conditionThreshold;
            guardKind = LottieAnimatorGuardKind.UnityParameter;
        }

        internal void Set(
            string conditionParameterId,
            LottieAnimatorConditionMode conditionMode,
            float conditionThreshold)
        {
            parameterId = conditionParameterId ?? string.Empty;
            mode = conditionMode;
            threshold = conditionThreshold;
        }

        internal LottieAnimatorCondition(
            LottieAnimatorGuardKind conditionGuardKind,
            string conditionInputName,
            LottieAnimatorComparison conditionComparison,
            LottieAnimatorOperand conditionCompareTo)
        {
            guardKind = conditionGuardKind;
            inputName = conditionInputName ?? string.Empty;
            comparison = conditionComparison;
            compareTo = conditionCompareTo;
            parameterId = inputName;
        }
    }

    [Serializable]
    public sealed class LottieAnimatorTransition
    {
        [SerializeField] private string id;
        [SerializeField] private string sourceStateId;
        [SerializeField] private string destinationStateId;
        [SerializeField] private bool hasExitTime;
        [SerializeField, Range(0f, 1f)] private float exitTime = 0.75f;
        [SerializeField] private bool canTransitionToSelf;
        [SerializeField] private LottieAnimatorCondition[] conditions =
            Array.Empty<LottieAnimatorCondition>();
        [SerializeField] private LottieAnimatorTransitionKind kind;
        [SerializeField] private double duration;
        [SerializeField] private double[] easing = Array.Empty<double>();

        public string Id => id;
        public string SourceStateId => sourceStateId;
        public string DestinationStateId => destinationStateId;
        public bool IsAnyState => string.IsNullOrEmpty(sourceStateId);
        public bool HasExitTime => hasExitTime;
        public float ExitTime => exitTime;
        public bool CanTransitionToSelf => canTransitionToSelf;
        public ReadOnlySpan<LottieAnimatorCondition> Conditions =>
            conditions ?? Array.Empty<LottieAnimatorCondition>();
        public LottieAnimatorTransitionKind Kind => kind;
        public double Duration => duration;
        public ReadOnlySpan<double> Easing => easing ?? Array.Empty<double>();

        internal LottieAnimatorTransition(
            string transitionId,
            string sourceId,
            string destinationId)
        {
            id = transitionId ?? string.Empty;
            sourceStateId = sourceId ?? string.Empty;
            destinationStateId = destinationId ?? string.Empty;
            hasExitTime = !string.IsNullOrEmpty(sourceStateId);
            exitTime = 0.75f;
            conditions = Array.Empty<LottieAnimatorCondition>();
            kind = LottieAnimatorTransitionKind.Immediate;
        }

        internal void SetTiming(bool enabled, float normalizedExitTime)
        {
            hasExitTime = enabled;
            exitTime = normalizedExitTime;
        }

        internal void SetCanTransitionToSelf(bool value)
        {
            canTransitionToSelf = value;
        }

        internal void SetConditions(LottieAnimatorCondition[] value)
        {
            conditions = value ?? Array.Empty<LottieAnimatorCondition>();
        }

        internal void SetDotLottieV2Data(
            LottieAnimatorTransitionKind transitionKind,
            double transitionDuration,
            double[] transitionEasing,
            LottieAnimatorCondition[] transitionGuards)
        {
            kind = transitionKind;
            duration = transitionDuration;
            easing = transitionEasing ?? Array.Empty<double>();
            hasExitTime = false;
            canTransitionToSelf = false;
            conditions = transitionGuards ?? Array.Empty<LottieAnimatorCondition>();
        }
    }

    /// <summary>
    /// A reusable serialized graph containing Unity-authored behavior or an imported dotLottie
    /// v2 state machine. Rendering and playback remain owned by LottieRenderer.
    /// </summary>
    [CreateAssetMenu(
        fileName = "LottieAnimatorController",
        menuName = "BabyCheese/Lottie Animator Controller",
        order = 210)]
    public sealed class LottieAnimatorController : ScriptableObject
    {
        [SerializeField] private LottieAnimatorState[] states =
            Array.Empty<LottieAnimatorState>();
        [SerializeField] private LottieAnimatorParameter[] parameters =
            Array.Empty<LottieAnimatorParameter>();
        [SerializeField] private LottieAnimatorTransition[] transitions =
            Array.Empty<LottieAnimatorTransition>();
        [SerializeField] private string defaultStateId;
        [SerializeField] private Vector2 entryPosition = new Vector2(-280f, -40f);
        [SerializeField] private Vector2 anyStatePosition = new Vector2(-280f, 120f);
        [SerializeField] private LottieAnimatorSemanticMode semanticMode;
        [SerializeField] private string machineId;
        [SerializeField] private string machineName;
        [SerializeField] private bool importerOwned;
        [SerializeField] private bool manifestInitial;
        [SerializeField] private string sourcePath;
        [SerializeField] private string sourceHash;
        [SerializeField] private string sourceFormatVersion;
        [SerializeField, TextArea(2, 10)] private string sourceDiagnostic;
        [SerializeField, TextArea(2, 10)] private string executionDiagnostic;
        [SerializeField] private byte[] sourceJsonUtf8 = Array.Empty<byte>();
        [SerializeField] private LottieAnimatorInteraction[] interactions =
            Array.Empty<LottieAnimatorInteraction>();
        [NonSerialized] private int revision;

        public ReadOnlySpan<LottieAnimatorState> States =>
            states ?? Array.Empty<LottieAnimatorState>();
        public ReadOnlySpan<LottieAnimatorParameter> Parameters =>
            parameters ?? Array.Empty<LottieAnimatorParameter>();
        public ReadOnlySpan<LottieAnimatorTransition> Transitions =>
            transitions ?? Array.Empty<LottieAnimatorTransition>();
        public string DefaultStateId => defaultStateId;
        public LottieAnimatorState DefaultState =>
            semanticMode == LottieAnimatorSemanticMode.DotLottieV2
                ? FindStateByName(defaultStateId)
                : FindStateById(defaultStateId);
        public LottieAnimatorSemanticMode SemanticMode => semanticMode;
        public string MachineId => machineId;
        public string MachineName => machineName;
        public bool IsImporterOwned => importerOwned;
        public bool IsManifestInitial => manifestInitial;
        public string SourcePath => sourcePath;
        public string SourceHash => sourceHash;
        public string SourceFormatVersion => sourceFormatVersion;
        public string SourceDiagnostic => sourceDiagnostic;
        public bool IsRunnable => semanticMode == LottieAnimatorSemanticMode.UnityAuthored ||
                                  TryValidateDotLottieV2(out _);
        public string ExecutionDiagnostic
        {
            get
            {
                if (semanticMode == LottieAnimatorSemanticMode.UnityAuthored ||
                    TryValidateDotLottieV2(out _))
                {
                    return string.Empty;
                }
                return TryValidateDotLottieV2(out string failure)
                    ? string.Empty
                    : failure;
            }
        }
        public ReadOnlySpan<byte> SourceJsonUtf8 => sourceJsonUtf8;
        public ReadOnlySpan<LottieAnimatorInteraction> Interactions =>
            interactions ?? Array.Empty<LottieAnimatorInteraction>();

        internal Vector2 EntryPosition => entryPosition;
        internal Vector2 AnyStatePosition => anyStatePosition;
        internal int Revision => revision;

        internal void SetDotLottieV2ImportedData(
            string importedMachineId,
            string importedMachineName,
            bool importedManifestInitial,
            string importedSourcePath,
            string importedSourceHash,
            byte[] importedSourceJsonUtf8,
            string importedSourceDiagnostic,
            LottieAnimatorState[] importedStates,
            LottieAnimatorParameter[] importedInputs,
            LottieAnimatorTransition[] importedTransitions,
            LottieAnimatorInteraction[] importedInteractions,
            string importedInitialStateName)
        {
            semanticMode = LottieAnimatorSemanticMode.DotLottieV2;
            machineId = importedMachineId ?? string.Empty;
            machineName = importedMachineName ?? importedMachineId ?? string.Empty;
            importerOwned = true;
            manifestInitial = importedManifestInitial;
            sourcePath = importedSourcePath ?? string.Empty;
            sourceHash = importedSourceHash ?? string.Empty;
            sourceFormatVersion = "2";
            sourceDiagnostic = importedSourceDiagnostic ?? string.Empty;
            executionDiagnostic = string.Empty;
            sourceJsonUtf8 = CloneBytes(importedSourceJsonUtf8);
            states = importedStates ?? Array.Empty<LottieAnimatorState>();
            parameters = importedInputs ?? Array.Empty<LottieAnimatorParameter>();
            transitions = importedTransitions ?? Array.Empty<LottieAnimatorTransition>();
            interactions = importedInteractions ?? Array.Empty<LottieAnimatorInteraction>();
            defaultStateId = importedInitialStateName ?? string.Empty;
            Touch();
        }

        internal void ClearImporterOwnership()
        {
            importerOwned = false;
            Touch();
        }

        public bool TryValidate(out string failure)
        {
            if (semanticMode == LottieAnimatorSemanticMode.DotLottieV2)
                return TryValidateDotLottieV2(out failure);

            LottieAnimatorState[] availableStates = states ?? Array.Empty<LottieAnimatorState>();
            if (availableStates.Length == 0)
            {
                failure = "The controller has no states.";
                return false;
            }

            for (var index = 0; index < availableStates.Length; index++)
            {
                LottieAnimatorState state = availableStates[index];
                if (state == null || string.IsNullOrWhiteSpace(state.Id))
                {
                    failure = $"State at index {index} has no stable id.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(state.Name))
                {
                    failure = $"State at index {index} has no name.";
                    return false;
                }
                if (state.Motion == null || !state.Motion.IsValid)
                {
                    failure = $"State '{state.Name}' has no valid Lottie motion.";
                    return false;
                }
                if (!IsFinite(state.Speed))
                {
                    failure = $"State '{state.Name}' has a non-finite speed.";
                    return false;
                }
                if (!IsLoopMode(state.LoopMode))
                {
                    failure = $"State '{state.Name}' has an unsupported loop mode.";
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    LottieAnimatorState previous = availableStates[earlier];
                    if (previous == null)
                        continue;
                    if (string.Equals(previous.Id, state.Id, StringComparison.Ordinal))
                    {
                        failure = $"States '{previous.Name}' and '{state.Name}' share an id.";
                        return false;
                    }
                    if (string.Equals(previous.Name, state.Name, StringComparison.Ordinal))
                    {
                        failure = $"State name '{state.Name}' is duplicated.";
                        return false;
                    }
                    if (StringToHash(previous.Name) == StringToHash(state.Name))
                    {
                        failure = $"State names '{previous.Name}' and '{state.Name}' share a runtime hash.";
                        return false;
                    }
                }
            }

            if (FindStateById(defaultStateId) == null)
            {
                failure = "The controller's default state is missing.";
                return false;
            }

            LottieAnimatorParameter[] availableParameters =
                parameters ?? Array.Empty<LottieAnimatorParameter>();
            for (var index = 0; index < availableParameters.Length; index++)
            {
                LottieAnimatorParameter parameter = availableParameters[index];
                if (parameter == null || string.IsNullOrWhiteSpace(parameter.Id))
                {
                    failure = $"Parameter at index {index} has no stable id.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(parameter.Name))
                {
                    failure = $"Parameter at index {index} has no name.";
                    return false;
                }
                if (!IsParameterType(parameter.Type))
                {
                    failure = $"Parameter '{parameter.Name}' has an unsupported type.";
                    return false;
                }
                if (parameter.Type == LottieAnimatorParameterType.Float &&
                    !IsFinite(parameter.DefaultFloat))
                {
                    failure = $"Parameter '{parameter.Name}' has a non-finite default.";
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    LottieAnimatorParameter previous = availableParameters[earlier];
                    if (previous == null)
                        continue;
                    if (string.Equals(previous.Id, parameter.Id, StringComparison.Ordinal))
                    {
                        failure = $"Parameters '{previous.Name}' and '{parameter.Name}' share an id.";
                        return false;
                    }
                    if (string.Equals(previous.Name, parameter.Name, StringComparison.Ordinal))
                    {
                        failure = $"Parameter name '{parameter.Name}' is duplicated.";
                        return false;
                    }
                    if (previous.NameHash == parameter.NameHash)
                    {
                        failure = $"Parameter names '{previous.Name}' and '{parameter.Name}' share a runtime hash.";
                        return false;
                    }
                }
            }

            LottieAnimatorTransition[] availableTransitions =
                transitions ?? Array.Empty<LottieAnimatorTransition>();
            for (var index = 0; index < availableTransitions.Length; index++)
            {
                LottieAnimatorTransition transition = availableTransitions[index];
                if (transition == null || string.IsNullOrWhiteSpace(transition.Id))
                {
                    failure = $"Transition at index {index} has no stable id.";
                    return false;
                }
                if (!transition.IsAnyState && FindStateById(transition.SourceStateId) == null)
                {
                    failure = $"Transition '{transition.Id}' has a missing source state.";
                    return false;
                }
                if (FindStateById(transition.DestinationStateId) == null)
                {
                    failure = $"Transition '{transition.Id}' has a missing destination state.";
                    return false;
                }
                if (transition.HasExitTime &&
                    (!IsFinite(transition.ExitTime) || transition.ExitTime < 0f ||
                     transition.ExitTime > 1f))
                {
                    failure = $"Transition '{transition.Id}' has an exit time outside 0 through 1.";
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (availableTransitions[earlier] != null &&
                        string.Equals(
                            availableTransitions[earlier].Id,
                            transition.Id,
                            StringComparison.Ordinal))
                    {
                        failure = $"Transition id '{transition.Id}' is duplicated.";
                        return false;
                    }
                }

                ReadOnlySpan<LottieAnimatorCondition> conditions = transition.Conditions;
                for (var conditionIndex = 0; conditionIndex < conditions.Length; conditionIndex++)
                {
                    LottieAnimatorCondition condition = conditions[conditionIndex];
                    LottieAnimatorParameter parameter = condition != null
                        ? FindParameterById(condition.ParameterId)
                        : null;
                    if (parameter == null)
                    {
                        failure = $"Transition '{transition.Id}' condition {conditionIndex} references a missing parameter.";
                        return false;
                    }
                    if (!ConditionModeMatches(parameter.Type, condition.Mode))
                    {
                        failure = $"Transition '{transition.Id}' uses {condition.Mode} with {parameter.Type} parameter '{parameter.Name}'.";
                        return false;
                    }
                    if (!IsFinite(condition.Threshold))
                    {
                        failure = $"Transition '{transition.Id}' has a non-finite condition threshold.";
                        return false;
                    }
                }
            }

            failure = string.Empty;
            return true;
        }

        private bool TryValidateDotLottieV2(out string failure)
        {
            if (string.IsNullOrWhiteSpace(machineId) ||
                string.IsNullOrWhiteSpace(machineName) ||
                string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(sourceHash) ||
                sourceJsonUtf8 == null || sourceJsonUtf8.Length == 0)
            {
                failure = "The imported dotLottie v2 controller has incomplete provenance.";
                return false;
            }

            LottieAnimatorState[] availableStates = states ?? Array.Empty<LottieAnimatorState>();
            if (availableStates.Length == 0)
            {
                failure = "The dotLottie v2 controller has no states.";
                return false;
            }
            var globalStateCount = 0;
            for (var index = 0; index < availableStates.Length; index++)
            {
                LottieAnimatorState state = availableStates[index];
                if (state == null || string.IsNullOrEmpty(state.Id) ||
                    string.IsNullOrEmpty(state.Name))
                {
                    failure = $"dotLottie v2 state at index {index} has no exact name/id.";
                    return false;
                }
                if (state.Kind != LottieAnimatorStateKind.Playback &&
                    state.Kind != LottieAnimatorStateKind.Global)
                {
                    failure = $"dotLottie v2 state '{state.Name}' has an unknown state kind.";
                    return false;
                }
                if (state.Kind == LottieAnimatorStateKind.Global && ++globalStateCount > 1)
                {
                    failure = "dotLottie-rs permits at most one GlobalState.";
                    return false;
                }
                if (state.Kind == LottieAnimatorStateKind.Playback &&
                    !string.IsNullOrEmpty(state.AnimationId) &&
                    (state.Motion == null || !state.Motion.IsValid ||
                     !string.Equals(
                         state.Motion.AnimationId,
                         state.AnimationId,
                         StringComparison.Ordinal)))
                {
                    failure = $"dotLottie v2 state '{state.Name}' has an unresolved animation '{state.AnimationId}'.";
                    return false;
                }
                if (state.HasLoopCount && state.LoopCount < 1)
                {
                    failure = $"dotLottie v2 state '{state.Name}' has loopCount below 1.";
                    return false;
                }
                if (state.HasV2Speed && !IsFinite(state.V2Speed))
                {
                    failure = $"dotLottie v2 state '{state.Name}' has non-finite speed.";
                    return false;
                }
                if (!TryValidateActions(state.EntryActions, state.Name, out failure) ||
                    !TryValidateActions(state.ExitActions, state.Name, out failure))
                {
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (string.Equals(
                            availableStates[earlier]?.Name,
                            state.Name,
                            StringComparison.Ordinal))
                    {
                        failure = $"dotLottie v2 state name '{state.Name}' is duplicated.";
                        return false;
                    }
                }
            }

            if (FindStateByName(defaultStateId) == null)
            {
                failure = $"dotLottie v2 initial state '{defaultStateId}' does not resolve.";
                return false;
            }

            LottieAnimatorParameter[] availableInputs =
                parameters ?? Array.Empty<LottieAnimatorParameter>();
            for (var index = 0; index < availableInputs.Length; index++)
            {
                LottieAnimatorParameter input = availableInputs[index];
                if (input == null || string.IsNullOrEmpty(input.Id) ||
                    string.IsNullOrEmpty(input.Name) || !IsDotLottieInputType(input.Type))
                {
                    failure = $"dotLottie v2 input at index {index} is malformed.";
                    return false;
                }
                if (input.Type == LottieAnimatorParameterType.Numeric &&
                    !IsFinite(input.DefaultNumeric))
                {
                    failure = $"dotLottie v2 Numeric input '{input.Name}' has a non-finite default.";
                    return false;
                }
                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (string.Equals(
                            availableInputs[earlier]?.Name,
                            input.Name,
                            StringComparison.Ordinal))
                    {
                        failure = $"dotLottie v2 input name '{input.Name}' is duplicated.";
                        return false;
                    }
                }
            }

            LottieAnimatorTransition[] availableTransitions =
                transitions ?? Array.Empty<LottieAnimatorTransition>();
            for (var index = 0; index < availableTransitions.Length; index++)
            {
                LottieAnimatorTransition transition = availableTransitions[index];
                if (transition == null || string.IsNullOrEmpty(transition.Id) ||
                    FindStateById(transition.SourceStateId) == null ||
                    FindStateByName(transition.DestinationStateId) == null)
                {
                    failure = $"dotLottie v2 transition at index {index} has a broken state reference.";
                    return false;
                }
                if (transition.Kind == LottieAnimatorTransitionKind.Tweened &&
                    (!IsFinite(transition.Duration) || transition.Duration < 0d ||
                     transition.Easing.Length != 4 ||
                     !IsFinite(transition.Easing[0]) || !IsFinite(transition.Easing[1]) ||
                     !IsFinite(transition.Easing[2]) || !IsFinite(transition.Easing[3])))
                {
                    failure = $"dotLottie v2 transition '{transition.Id}' has invalid tween data.";
                    return false;
                }
                ReadOnlySpan<LottieAnimatorCondition> guards = transition.Conditions;
                for (var guardIndex = 0; guardIndex < guards.Length; guardIndex++)
                {
                    LottieAnimatorCondition guard = guards[guardIndex];
                    if (guard == null || FindParameterByName(guard.InputName) == null)
                    {
                        failure = $"dotLottie v2 transition '{transition.Id}' guard {guardIndex} has a missing input.";
                        return false;
                    }
                    if (guard.GuardKind != LottieAnimatorGuardKind.Event &&
                        guard.CompareTo == null)
                    {
                        failure = $"dotLottie v2 transition '{transition.Id}' guard {guardIndex} has no operand.";
                        return false;
                    }
                }
            }

            LottieAnimatorInteraction[] availableInteractions =
                interactions ?? Array.Empty<LottieAnimatorInteraction>();
            for (var index = 0; index < availableInteractions.Length; index++)
            {
                LottieAnimatorInteraction interaction = availableInteractions[index];
                if (interaction == null ||
                    (interaction.Type == LottieAnimatorInteractionType.OnComplete ||
                     interaction.Type == LottieAnimatorInteractionType.OnLoopComplete) &&
                    FindStateByName(interaction.StateName) == null)
                {
                    failure = $"dotLottie v2 interaction at index {index} has a broken state reference.";
                    return false;
                }
                if (!TryValidateActions(
                        interaction.Actions,
                        $"interaction {index}",
                        out failure))
                {
                    return false;
                }
            }

            failure = string.Empty;
            return true;
        }

        private static bool TryValidateActions(
            ReadOnlySpan<LottieAnimatorAction> actions,
            string owner,
            out string failure)
        {
            for (var index = 0; index < actions.Length; index++)
            {
                LottieAnimatorAction action = actions[index];
                if (action == null)
                {
                    failure = $"dotLottie v2 {owner} action {index} is null.";
                    return false;
                }
                if (action.HasValue && action.Value == null ||
                    action.Type == LottieAnimatorActionType.OpenUrl && action.Url == null)
                {
                    failure = $"dotLottie v2 {owner} action {index} has a missing operand.";
                    return false;
                }
            }
            failure = string.Empty;
            return true;
        }

        public bool HasState(string stateName)
        {
            return FindStateByName(stateName) != null;
        }

        public bool HasState(int stateNameHash)
        {
            return FindStateByHash(stateNameHash) != null;
        }

        public static int StringToHash(string value)
        {
            if (string.IsNullOrEmpty(value))
                return 0;

            unchecked
            {
                const uint offset = 2166136261u;
                const uint prime = 16777619u;
                uint hash = offset;
                for (var index = 0; index < value.Length; index++)
                {
                    char character = value[index];
                    hash ^= character;
                    hash *= prime;
                }
                return (int)hash;
            }
        }

        internal LottieAnimatorState AddState(LottieAsset motion, Vector2 position)
        {
            string baseName = motion != null && !string.IsNullOrWhiteSpace(motion.AnimationName)
                ? motion.AnimationName
                : "New State";
            string uniqueName = MakeUniqueStateName(baseName, null);
            var state = new LottieAnimatorState(NewId(), uniqueName, motion, position);
            int length = states != null ? states.Length : 0;
            var result = new LottieAnimatorState[length + 1];
            if (length > 0)
                Array.Copy(states, result, length);
            result[length] = state;
            states = result;
            if (string.IsNullOrEmpty(defaultStateId))
                defaultStateId = state.Id;
            Touch();
            return state;
        }

        internal bool RemoveState(string stateId)
        {
            int index = IndexOfState(stateId);
            if (index < 0)
                return false;
            var result = new LottieAnimatorState[states.Length - 1];
            if (index > 0)
                Array.Copy(states, 0, result, 0, index);
            if (index < states.Length - 1)
                Array.Copy(states, index + 1, result, index, states.Length - index - 1);
            states = result;

            LottieAnimatorTransition[] available =
                transitions ?? Array.Empty<LottieAnimatorTransition>();
            var retainedCount = 0;
            for (var transitionIndex = 0; transitionIndex < available.Length; transitionIndex++)
            {
                LottieAnimatorTransition transition = available[transitionIndex];
                if (transition != null &&
                    !string.Equals(transition.SourceStateId, stateId, StringComparison.Ordinal) &&
                    !string.Equals(transition.DestinationStateId, stateId, StringComparison.Ordinal))
                {
                    retainedCount++;
                }
            }
            var retained = new LottieAnimatorTransition[retainedCount];
            var writeIndex = 0;
            for (var transitionIndex = 0; transitionIndex < available.Length; transitionIndex++)
            {
                LottieAnimatorTransition transition = available[transitionIndex];
                if (transition != null &&
                    !string.Equals(transition.SourceStateId, stateId, StringComparison.Ordinal) &&
                    !string.Equals(transition.DestinationStateId, stateId, StringComparison.Ordinal))
                {
                    retained[writeIndex++] = transition;
                }
            }
            transitions = retained;
            if (string.Equals(defaultStateId, stateId, StringComparison.Ordinal))
                defaultStateId = states.Length > 0 ? states[0].Id : string.Empty;
            Touch();
            return true;
        }

        internal bool TryRenameState(string stateId, string requestedName)
        {
            LottieAnimatorState state = FindStateById(stateId);
            string trimmed = requestedName != null ? requestedName.Trim() : string.Empty;
            if (state == null || string.IsNullOrEmpty(trimmed))
                return false;
            string unique = MakeUniqueStateName(trimmed, stateId);
            if (!string.Equals(unique, trimmed, StringComparison.Ordinal))
                return false;
            state.SetName(trimmed);
            Touch();
            return true;
        }

        internal bool SetStateMotion(string stateId, LottieAsset motion)
        {
            LottieAnimatorState state = FindStateById(stateId);
            if (state == null)
                return false;
            state.SetMotion(motion);
            Touch();
            return true;
        }

        internal bool SetStatePlayback(
            string stateId,
            float stateSpeed,
            LottieLoopMode stateLoopMode)
        {
            LottieAnimatorState state = FindStateById(stateId);
            if (state == null || !IsFinite(stateSpeed) || !IsLoopMode(stateLoopMode))
                return false;
            state.SetSpeed(stateSpeed);
            state.SetLoopMode(stateLoopMode);
            Touch();
            return true;
        }

        internal bool SetStatePosition(string stateId, Vector2 position)
        {
            LottieAnimatorState state = FindStateById(stateId);
            if (state == null || !IsFinite(position.x) || !IsFinite(position.y))
                return false;
            state.SetPosition(position);
            return true;
        }

        internal bool SetDefaultState(string stateId)
        {
            if (FindStateById(stateId) == null)
                return false;
            defaultStateId = stateId;
            Touch();
            return true;
        }

        internal void SetEntryPosition(Vector2 position)
        {
            if (!IsFinite(position.x) || !IsFinite(position.y))
                return;
            entryPosition = position;
        }

        internal void SetAnyStatePosition(Vector2 position)
        {
            if (!IsFinite(position.x) || !IsFinite(position.y))
                return;
            anyStatePosition = position;
        }

        internal LottieAnimatorParameter AddParameter(LottieAnimatorParameterType type)
        {
            string typeName;
            switch (type)
            {
                case LottieAnimatorParameterType.Float:
                    typeName = "Float";
                    break;
                case LottieAnimatorParameterType.Integer:
                    typeName = "Integer";
                    break;
                case LottieAnimatorParameterType.Bool:
                    typeName = "Bool";
                    break;
                case LottieAnimatorParameterType.Trigger:
                    typeName = "Trigger";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
            string name = MakeUniqueParameterName($"New {typeName}", null);
            var parameter = new LottieAnimatorParameter(NewId(), name, type);
            int length = parameters != null ? parameters.Length : 0;
            var result = new LottieAnimatorParameter[length + 1];
            if (length > 0)
                Array.Copy(parameters, result, length);
            result[length] = parameter;
            parameters = result;
            Touch();
            return parameter;
        }

        internal bool RemoveParameter(string parameterId)
        {
            int index = IndexOfParameter(parameterId);
            if (index < 0)
                return false;
            var result = new LottieAnimatorParameter[parameters.Length - 1];
            if (index > 0)
                Array.Copy(parameters, 0, result, 0, index);
            if (index < parameters.Length - 1)
                Array.Copy(parameters, index + 1, result, index, parameters.Length - index - 1);
            parameters = result;

            LottieAnimatorTransition[] availableTransitions =
                transitions ?? Array.Empty<LottieAnimatorTransition>();
            for (var transitionIndex = 0;
                 transitionIndex < availableTransitions.Length;
                 transitionIndex++)
            {
                LottieAnimatorTransition transition = availableTransitions[transitionIndex];
                if (transition == null)
                    continue;
                ReadOnlySpan<LottieAnimatorCondition> availableConditions = transition.Conditions;
                var retainedCount = 0;
                for (var conditionIndex = 0;
                     conditionIndex < availableConditions.Length;
                     conditionIndex++)
                {
                    if (!string.Equals(
                            availableConditions[conditionIndex].ParameterId,
                            parameterId,
                            StringComparison.Ordinal))
                    {
                        retainedCount++;
                    }
                }
                if (retainedCount == availableConditions.Length)
                    continue;
                var retained = new LottieAnimatorCondition[retainedCount];
                var writeIndex = 0;
                for (var conditionIndex = 0;
                     conditionIndex < availableConditions.Length;
                     conditionIndex++)
                {
                    if (!string.Equals(
                            availableConditions[conditionIndex].ParameterId,
                            parameterId,
                            StringComparison.Ordinal))
                    {
                        retained[writeIndex++] = availableConditions[conditionIndex];
                    }
                }
                transition.SetConditions(retained);
            }
            Touch();
            return true;
        }

        internal bool TryRenameParameter(string parameterId, string requestedName)
        {
            LottieAnimatorParameter parameter = FindParameterById(parameterId);
            string trimmed = requestedName != null ? requestedName.Trim() : string.Empty;
            if (parameter == null || string.IsNullOrEmpty(trimmed))
                return false;
            string unique = MakeUniqueParameterName(trimmed, parameterId);
            if (!string.Equals(unique, trimmed, StringComparison.Ordinal))
                return false;
            parameter.SetName(trimmed);
            Touch();
            return true;
        }

        internal bool SetParameterDefault(string parameterId, float value)
        {
            LottieAnimatorParameter parameter = FindParameterById(parameterId);
            if (parameter == null || parameter.Type != LottieAnimatorParameterType.Float ||
                !IsFinite(value))
            {
                return false;
            }
            parameter.SetDefault(value);
            Touch();
            return true;
        }

        internal bool SetParameterDefault(string parameterId, int value)
        {
            LottieAnimatorParameter parameter = FindParameterById(parameterId);
            if (parameter == null || parameter.Type != LottieAnimatorParameterType.Integer)
                return false;
            parameter.SetDefault(value);
            Touch();
            return true;
        }

        internal bool SetParameterDefault(string parameterId, bool value)
        {
            LottieAnimatorParameter parameter = FindParameterById(parameterId);
            if (parameter == null || parameter.Type != LottieAnimatorParameterType.Bool)
                return false;
            parameter.SetDefault(value);
            Touch();
            return true;
        }

        internal LottieAnimatorTransition AddTransition(
            string sourceStateId,
            string destinationStateId)
        {
            if ((!string.IsNullOrEmpty(sourceStateId) && FindStateById(sourceStateId) == null) ||
                FindStateById(destinationStateId) == null)
            {
                return null;
            }
            var transition = new LottieAnimatorTransition(
                NewId(),
                sourceStateId,
                destinationStateId);
            int length = transitions != null ? transitions.Length : 0;
            var result = new LottieAnimatorTransition[length + 1];
            if (length > 0)
                Array.Copy(transitions, result, length);
            result[length] = transition;
            transitions = result;
            Touch();
            return transition;
        }

        internal bool RemoveTransition(string transitionId)
        {
            int index = IndexOfTransition(transitionId);
            if (index < 0)
                return false;
            var result = new LottieAnimatorTransition[transitions.Length - 1];
            if (index > 0)
                Array.Copy(transitions, 0, result, 0, index);
            if (index < transitions.Length - 1)
                Array.Copy(
                    transitions,
                    index + 1,
                    result,
                    index,
                    transitions.Length - index - 1);
            transitions = result;
            Touch();
            return true;
        }

        internal bool MoveTransition(string transitionId, int direction)
        {
            if (direction == 0)
                return false;
            int index = IndexOfTransition(transitionId);
            if (index < 0)
                return false;
            string sourceStateId = transitions[index].SourceStateId;
            int step = direction < 0 ? -1 : 1;
            for (var target = index + step;
                 target >= 0 && target < transitions.Length;
                 target += step)
            {
                if (!string.Equals(
                        transitions[target].SourceStateId,
                        sourceStateId,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                LottieAnimatorTransition swap = transitions[target];
                transitions[target] = transitions[index];
                transitions[index] = swap;
                Touch();
                return true;
            }
            return false;
        }

        internal bool SetTransitionTiming(
            string transitionId,
            bool hasExitTime,
            float exitTime)
        {
            LottieAnimatorTransition transition = FindTransitionById(transitionId);
            if (transition == null || !IsFinite(exitTime) || exitTime < 0f || exitTime > 1f)
                return false;
            transition.SetTiming(hasExitTime, exitTime);
            Touch();
            return true;
        }

        internal bool SetTransitionCanTransitionToSelf(string transitionId, bool value)
        {
            LottieAnimatorTransition transition = FindTransitionById(transitionId);
            if (transition == null)
                return false;
            transition.SetCanTransitionToSelf(value);
            Touch();
            return true;
        }

        internal bool AddCondition(string transitionId, string parameterId)
        {
            LottieAnimatorTransition transition = FindTransitionById(transitionId);
            LottieAnimatorParameter parameter = FindParameterById(parameterId);
            if (transition == null || parameter == null)
                return false;
            LottieAnimatorConditionMode mode = DefaultConditionMode(parameter.Type);
            ReadOnlySpan<LottieAnimatorCondition> available = transition.Conditions;
            var result = new LottieAnimatorCondition[available.Length + 1];
            for (var index = 0; index < available.Length; index++)
                result[index] = available[index];
            result[available.Length] = new LottieAnimatorCondition(parameterId, mode, 0f);
            transition.SetConditions(result);
            Touch();
            return true;
        }

        internal bool SetCondition(
            string transitionId,
            int conditionIndex,
            string parameterId,
            LottieAnimatorConditionMode mode,
            float threshold)
        {
            LottieAnimatorTransition transition = FindTransitionById(transitionId);
            LottieAnimatorParameter parameter = FindParameterById(parameterId);
            if (transition == null || parameter == null ||
                conditionIndex < 0 || conditionIndex >= transition.Conditions.Length ||
                !ConditionModeMatches(parameter.Type, mode) || !IsFinite(threshold))
            {
                return false;
            }
            transition.Conditions[conditionIndex].Set(parameterId, mode, threshold);
            Touch();
            return true;
        }

        internal bool RemoveCondition(string transitionId, int conditionIndex)
        {
            LottieAnimatorTransition transition = FindTransitionById(transitionId);
            if (transition == null ||
                conditionIndex < 0 || conditionIndex >= transition.Conditions.Length)
            {
                return false;
            }
            ReadOnlySpan<LottieAnimatorCondition> available = transition.Conditions;
            var result = new LottieAnimatorCondition[available.Length - 1];
            if (conditionIndex > 0)
            {
                for (var index = 0; index < conditionIndex; index++)
                    result[index] = available[index];
            }
            for (var index = conditionIndex + 1; index < available.Length; index++)
                result[index - 1] = available[index];
            transition.SetConditions(result);
            Touch();
            return true;
        }

        internal LottieAnimatorState FindStateById(string stateId)
        {
            int index = IndexOfState(stateId);
            return index >= 0 ? states[index] : null;
        }

        internal LottieAnimatorState FindStateByName(string stateName)
        {
            if (string.IsNullOrEmpty(stateName))
                return null;
            LottieAnimatorState[] available = states ?? Array.Empty<LottieAnimatorState>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null &&
                    string.Equals(available[index].Name, stateName, StringComparison.Ordinal))
                {
                    return available[index];
                }
            }
            return null;
        }

        internal LottieAnimatorState FindStateByHash(int stateNameHash)
        {
            LottieAnimatorState[] available = states ?? Array.Empty<LottieAnimatorState>();
            LottieAnimatorState match = null;
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null &&
                    StringToHash(available[index].Name) == stateNameHash)
                {
                    if (match != null)
                        return null;
                    match = available[index];
                }
            }
            return match;
        }

        internal LottieAnimatorParameter FindParameterById(string parameterId)
        {
            int index = IndexOfParameter(parameterId);
            return index >= 0 ? parameters[index] : null;
        }

        internal LottieAnimatorParameter FindParameterByName(string parameterName)
        {
            int index = IndexOfParameterName(parameterName);
            return index >= 0 ? parameters[index] : null;
        }

        internal LottieAnimatorTransition FindTransitionById(string transitionId)
        {
            int index = IndexOfTransition(transitionId);
            return index >= 0 ? transitions[index] : null;
        }

        internal int IndexOfParameterName(string parameterName)
        {
            if (string.IsNullOrEmpty(parameterName))
                return -1;
            LottieAnimatorParameter[] available =
                parameters ?? Array.Empty<LottieAnimatorParameter>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null &&
                    string.Equals(available[index].Name, parameterName, StringComparison.Ordinal))
                {
                    return index;
                }
            }
            return -1;
        }

        internal int IndexOfParameterHash(int parameterNameHash)
        {
            LottieAnimatorParameter[] available =
                parameters ?? Array.Empty<LottieAnimatorParameter>();
            var match = -1;
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null && available[index].NameHash == parameterNameHash)
                {
                    if (match >= 0)
                        return -1;
                    match = index;
                }
            }
            return match;
        }

        internal static LottieAnimatorConditionMode DefaultConditionMode(
            LottieAnimatorParameterType type)
        {
            switch (type)
            {
                case LottieAnimatorParameterType.Float:
                case LottieAnimatorParameterType.Integer:
                    return LottieAnimatorConditionMode.Greater;
                case LottieAnimatorParameterType.Bool:
                case LottieAnimatorParameterType.Trigger:
                    return LottieAnimatorConditionMode.If;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        internal static bool ConditionModeMatches(
            LottieAnimatorParameterType type,
            LottieAnimatorConditionMode mode)
        {
            switch (type)
            {
                case LottieAnimatorParameterType.Float:
                    return mode == LottieAnimatorConditionMode.Greater ||
                           mode == LottieAnimatorConditionMode.Less;
                case LottieAnimatorParameterType.Integer:
                    return mode == LottieAnimatorConditionMode.Greater ||
                           mode == LottieAnimatorConditionMode.Less ||
                           mode == LottieAnimatorConditionMode.Equals ||
                           mode == LottieAnimatorConditionMode.NotEqual;
                case LottieAnimatorParameterType.Bool:
                    return mode == LottieAnimatorConditionMode.If ||
                           mode == LottieAnimatorConditionMode.IfNot;
                case LottieAnimatorParameterType.Trigger:
                    return mode == LottieAnimatorConditionMode.If;
                default:
                    return false;
            }
        }

        private void OnValidate()
        {
            states ??= Array.Empty<LottieAnimatorState>();
            parameters ??= Array.Empty<LottieAnimatorParameter>();
            transitions ??= Array.Empty<LottieAnimatorTransition>();
            interactions ??= Array.Empty<LottieAnimatorInteraction>();
            sourceJsonUtf8 ??= Array.Empty<byte>();
            Touch();
        }

        private int IndexOfState(string stateId)
        {
            if (string.IsNullOrEmpty(stateId))
                return -1;
            LottieAnimatorState[] available = states ?? Array.Empty<LottieAnimatorState>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null &&
                    string.Equals(available[index].Id, stateId, StringComparison.Ordinal))
                {
                    return index;
                }
            }
            return -1;
        }

        private int IndexOfParameter(string parameterId)
        {
            if (string.IsNullOrEmpty(parameterId))
                return -1;
            LottieAnimatorParameter[] available =
                parameters ?? Array.Empty<LottieAnimatorParameter>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null &&
                    string.Equals(available[index].Id, parameterId, StringComparison.Ordinal))
                {
                    return index;
                }
            }
            return -1;
        }

        private int IndexOfTransition(string transitionId)
        {
            if (string.IsNullOrEmpty(transitionId))
                return -1;
            LottieAnimatorTransition[] available =
                transitions ?? Array.Empty<LottieAnimatorTransition>();
            for (var index = 0; index < available.Length; index++)
            {
                if (available[index] != null &&
                    string.Equals(available[index].Id, transitionId, StringComparison.Ordinal))
                {
                    return index;
                }
            }
            return -1;
        }

        private string MakeUniqueStateName(string requested, string exceptStateId)
        {
            string baseName = string.IsNullOrWhiteSpace(requested)
                ? "New State"
                : requested.Trim();
            string candidate = baseName;
            var suffix = 1;
            while (StateNameOrHashExists(candidate, exceptStateId))
                candidate = $"{baseName} {suffix++}";
            return candidate;
        }

        private bool StateNameOrHashExists(string candidate, string exceptStateId)
        {
            int hash = StringToHash(candidate);
            LottieAnimatorState[] available = states ?? Array.Empty<LottieAnimatorState>();
            for (var index = 0; index < available.Length; index++)
            {
                LottieAnimatorState state = available[index];
                if (state == null || string.Equals(state.Id, exceptStateId, StringComparison.Ordinal))
                    continue;
                if (string.Equals(state.Name, candidate, StringComparison.Ordinal) ||
                    StringToHash(state.Name) == hash)
                {
                    return true;
                }
            }
            return false;
        }

        private string MakeUniqueParameterName(string requested, string exceptParameterId)
        {
            string baseName = string.IsNullOrWhiteSpace(requested)
                ? "New Parameter"
                : requested.Trim();
            string candidate = baseName;
            var suffix = 1;
            while (ParameterNameOrHashExists(candidate, exceptParameterId))
                candidate = $"{baseName} {suffix++}";
            return candidate;
        }

        private bool ParameterNameOrHashExists(string candidate, string exceptParameterId)
        {
            int hash = StringToHash(candidate);
            LottieAnimatorParameter[] available =
                parameters ?? Array.Empty<LottieAnimatorParameter>();
            for (var index = 0; index < available.Length; index++)
            {
                LottieAnimatorParameter parameter = available[index];
                if (parameter == null ||
                    string.Equals(parameter.Id, exceptParameterId, StringComparison.Ordinal))
                {
                    continue;
                }
                if (string.Equals(parameter.Name, candidate, StringComparison.Ordinal) ||
                    parameter.NameHash == hash)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsLoopMode(LottieLoopMode value)
        {
            return value == LottieLoopMode.Once || value == LottieLoopMode.Loop ||
                   value == LottieLoopMode.PingPong;
        }

        private static bool IsParameterType(LottieAnimatorParameterType value)
        {
            return value == LottieAnimatorParameterType.Float ||
                   value == LottieAnimatorParameterType.Integer ||
                   value == LottieAnimatorParameterType.Bool ||
                   value == LottieAnimatorParameterType.Trigger;
        }

        private static bool IsDotLottieInputType(LottieAnimatorParameterType value)
        {
            return value == LottieAnimatorParameterType.Numeric ||
                   value == LottieAnimatorParameterType.String ||
                   value == LottieAnimatorParameterType.Boolean ||
                   value == LottieAnimatorParameterType.Event;
        }

        private static byte[] CloneBytes(byte[] value)
        {
            if (value == null || value.Length == 0)
                return Array.Empty<byte>();
            var copy = new byte[value.Length];
            Buffer.BlockCopy(value, 0, copy, 0, value.Length);
            return copy;
        }

        private static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        private void Touch()
        {
            unchecked
            {
                revision++;
            }
        }
    }

    internal sealed class LottieAnimatorRuntime
    {
        internal const int MaximumPipelineTransitions = 20;

        private readonly LottieAnimatorController controller;
        private readonly float[] floatValues;
        private readonly int[] integerValues;
        private readonly bool[] boolValues;
        private readonly bool[] triggerValues;
        private readonly double[] numericValues;
        private readonly string[] stringValues;
        private readonly bool[] booleanValues;
        private readonly LottieAnimatorState globalState;
        private LottieAnimatorState currentState;
        private int pendingEventIndex = -1;
        private LottieStateMachineStatus status;
        private int completedLoops;
        private bool playbackForward = true;
        private double effectivePlaybackSpeed = 1d;
        private LottieAnimatorState tweenTargetState;
        private LottieAnimatorTransition tweenTransition;
        private float tweenElapsedSeconds;
        private float tweenFromSeconds;
        private float tweenToSeconds;
        private bool tweenResumePlaying;

        internal LottieAnimatorController Controller => controller;
        internal int ControllerRevision { get; }
        internal LottieAnimatorState CurrentState => currentState;
        internal LottieAnimatorState GlobalState => globalState;
        internal bool IsDotLottieV2 =>
            controller.SemanticMode == LottieAnimatorSemanticMode.DotLottieV2;
        internal LottieStateMachineStatus Status => status;
        internal bool HasPendingEvent => pendingEventIndex >= 0;
        internal string PendingEventName => pendingEventIndex >= 0
            ? controller.Parameters[pendingEventIndex].Name
            : string.Empty;
        internal int CompletedLoops => completedLoops;
        internal bool PlaybackForward
        {
            get => playbackForward;
            set => playbackForward = value;
        }
        internal double EffectivePlaybackSpeed => effectivePlaybackSpeed;
        internal LottieAnimatorState TweenTargetState => tweenTargetState;
        internal LottieAnimatorTransition TweenTransition => tweenTransition;
        internal float TweenFromSeconds => tweenFromSeconds;
        internal float TweenToSeconds => tweenToSeconds;
        internal bool TweenResumePlaying
        {
            get => tweenResumePlaying;
            set => tweenResumePlaying = value;
        }

        internal LottieAnimatorRuntime(LottieAnimatorController source)
        {
            controller = source ?? throw new ArgumentNullException(nameof(source));
            if (!source.TryValidate(out string failure))
                throw new ArgumentException(failure, nameof(source));
            if (!source.IsRunnable)
                throw new ArgumentException(source.ExecutionDiagnostic, nameof(source));

            ControllerRevision = source.Revision;
            ReadOnlySpan<LottieAnimatorParameter> parameters = source.Parameters;
            floatValues = new float[parameters.Length];
            integerValues = new int[parameters.Length];
            boolValues = new bool[parameters.Length];
            triggerValues = new bool[parameters.Length];
            numericValues = new double[parameters.Length];
            stringValues = new string[parameters.Length];
            booleanValues = new bool[parameters.Length];
            LottieAnimatorState foundGlobalState = null;
            for (var index = 0; index < parameters.Length; index++)
            {
                floatValues[index] = parameters[index].DefaultFloat;
                integerValues[index] = parameters[index].DefaultInteger;
                boolValues[index] = parameters[index].DefaultBool;
                numericValues[index] = parameters[index].DefaultNumeric;
                stringValues[index] = parameters[index].DefaultString ?? string.Empty;
                booleanValues[index] = parameters[index].DefaultBool;
            }
            ReadOnlySpan<LottieAnimatorState> states = source.States;
            for (var index = 0; index < states.Length; index++)
            {
                if (states[index] != null &&
                    states[index].Kind == LottieAnimatorStateKind.Global)
                {
                    foundGlobalState = states[index];
                    break;
                }
            }
            globalState = foundGlobalState;
            currentState = source.DefaultState;
            status = LottieStateMachineStatus.Stopped;
        }

        internal bool SetCurrentState(LottieAnimatorState state)
        {
            if (state == null || controller.FindStateById(state.Id) == null)
                return false;
            currentState = state;
            return true;
        }

        internal void ResetForStart()
        {
            currentState = controller.DefaultState;
            status = LottieStateMachineStatus.Running;
            completedLoops = 0;
            tweenTargetState = null;
            tweenTransition = null;
            tweenElapsedSeconds = 0f;
            effectivePlaybackSpeed = 1d;
            ResetPlaybackForState(currentState);
        }

        internal void SetRunning()
        {
            status = LottieStateMachineStatus.Running;
        }

        internal void SetStopped()
        {
            status = LottieStateMachineStatus.Stopped;
            tweenTargetState = null;
            tweenTransition = null;
            tweenElapsedSeconds = 0f;
        }

        internal void ResetPlaybackForState(LottieAnimatorState state)
        {
            completedLoops = 0;
            effectivePlaybackSpeed = 1d;
            LottieAnimatorPlaybackMode mode = state != null && state.HasPlaybackMode
                ? state.PlaybackMode
                : LottieAnimatorPlaybackMode.Forward;
            playbackForward = mode == LottieAnimatorPlaybackMode.Forward ||
                              mode == LottieAnimatorPlaybackMode.Bounce;
            if (state != null && state.HasV2Speed && state.V2Speed > 0d)
                effectivePlaybackSpeed = state.V2Speed;
        }

        internal void IncrementCompletedLoops()
        {
            completedLoops++;
        }

        internal bool SetFloat(string name, float value)
        {
            int index = controller.IndexOfParameterName(name);
            return SetFloatAt(index, value);
        }

        internal bool SetFloat(int nameHash, float value)
        {
            int index = controller.IndexOfParameterHash(nameHash);
            return SetFloatAt(index, value);
        }

        internal bool TryGetFloat(string name, out float value)
        {
            return TryGetFloatAt(controller.IndexOfParameterName(name), out value);
        }

        internal bool TryGetFloat(int nameHash, out float value)
        {
            return TryGetFloatAt(controller.IndexOfParameterHash(nameHash), out value);
        }

        internal bool SetInteger(string name, int value)
        {
            int index = controller.IndexOfParameterName(name);
            return SetIntegerAt(index, value);
        }

        internal bool SetInteger(int nameHash, int value)
        {
            int index = controller.IndexOfParameterHash(nameHash);
            return SetIntegerAt(index, value);
        }

        internal bool TryGetInteger(string name, out int value)
        {
            return TryGetIntegerAt(controller.IndexOfParameterName(name), out value);
        }

        internal bool TryGetInteger(int nameHash, out int value)
        {
            return TryGetIntegerAt(controller.IndexOfParameterHash(nameHash), out value);
        }

        internal bool SetBool(string name, bool value)
        {
            int index = controller.IndexOfParameterName(name);
            return SetBoolAt(index, value);
        }

        internal bool SetBool(int nameHash, bool value)
        {
            int index = controller.IndexOfParameterHash(nameHash);
            return SetBoolAt(index, value);
        }

        internal bool TryGetBool(string name, out bool value)
        {
            return TryGetBoolAt(controller.IndexOfParameterName(name), out value);
        }

        internal bool TryGetBool(int nameHash, out bool value)
        {
            return TryGetBoolAt(controller.IndexOfParameterHash(nameHash), out value);
        }

        internal bool SetTrigger(string name)
        {
            return SetTrigger(controller.IndexOfParameterName(name), true);
        }

        internal bool SetTrigger(int nameHash)
        {
            return SetTrigger(controller.IndexOfParameterHash(nameHash), true);
        }

        internal bool ResetTrigger(string name)
        {
            return SetTrigger(controller.IndexOfParameterName(name), false);
        }

        internal bool ResetTrigger(int nameHash)
        {
            return SetTrigger(controller.IndexOfParameterHash(nameHash), false);
        }

        internal bool SetNumeric(string name, double value)
        {
            return SetNumeric(name, value, out _);
        }

        internal bool SetNumeric(string name, double value, out LottieStateMachineInputChange change)
        {
            int index = controller.IndexOfParameterName(name);
            if (!CanSetV2Input(index, LottieAnimatorParameterType.Numeric) ||
                double.IsNaN(value) || double.IsInfinity(value))
            {
                change = default;
                return false;
            }
            double previous = numericValues[index];
            numericValues[index] = value;
            change = NumericChange(index, previous, value);
            return true;
        }

        internal bool TryGetNumeric(string name, out double value)
        {
            int index = controller.IndexOfParameterName(name);
            if (!IsParameter(index, LottieAnimatorParameterType.Numeric))
            {
                value = 0d;
                return false;
            }
            value = numericValues[index];
            return true;
        }

        internal bool SetString(string name, string value)
        {
            return SetString(name, value, out _);
        }

        internal bool SetString(string name, string value, out LottieStateMachineInputChange change)
        {
            int index = controller.IndexOfParameterName(name);
            if (!CanSetV2Input(index, LottieAnimatorParameterType.String) || value == null)
            {
                change = default;
                return false;
            }
            string previous = stringValues[index] ?? string.Empty;
            stringValues[index] = value;
            change = StringChange(index, previous, value);
            return true;
        }

        internal bool TryGetString(string name, out string value)
        {
            int index = controller.IndexOfParameterName(name);
            if (!IsParameter(index, LottieAnimatorParameterType.String))
            {
                value = string.Empty;
                return false;
            }
            value = stringValues[index] ?? string.Empty;
            return true;
        }

        internal bool SetBoolean(string name, bool value)
        {
            return SetBoolean(name, value, out _);
        }

        internal bool SetBoolean(
            string name,
            bool value,
            out LottieStateMachineInputChange change)
        {
            int index = controller.IndexOfParameterName(name);
            if (!CanSetV2Input(index, LottieAnimatorParameterType.Boolean))
            {
                change = default;
                return false;
            }
            bool previous = booleanValues[index];
            booleanValues[index] = value;
            change = BooleanChange(index, previous, value);
            return true;
        }

        internal bool TryGetBoolean(string name, out bool value)
        {
            int index = controller.IndexOfParameterName(name);
            if (!IsParameter(index, LottieAnimatorParameterType.Boolean))
            {
                value = false;
                return false;
            }
            value = booleanValues[index];
            return true;
        }

        internal bool FireEvent(string name)
        {
            int index = controller.IndexOfParameterName(name);
            if (!IsParameter(index, LottieAnimatorParameterType.Event))
                return false;
            pendingEventIndex = index;
            return true;
        }

        internal void ConsumePendingEvent()
        {
            pendingEventIndex = -1;
        }

        internal bool TryApplyInputAction(
            LottieAnimatorAction action,
            out LottieStateMachineInputChange change,
            out string firedEvent,
            out bool mutatedInput)
        {
            change = default;
            firedEvent = string.Empty;
            mutatedInput = false;
            if (action == null)
                return false;

            int index = controller.IndexOfParameterName(action.InputName);
            switch (action.Type)
            {
                case LottieAnimatorActionType.Increment:
                case LottieAnimatorActionType.Decrement:
                    if (!CanSetV2Input(index, LottieAnimatorParameterType.Numeric))
                        return false;
                    double amount = TryResolveNumeric(action.Value, out double resolvedAmount)
                        ? resolvedAmount
                        : 1d;
                    double previousNumeric = numericValues[index];
                    double nextNumeric = action.Type == LottieAnimatorActionType.Increment
                        ? previousNumeric + amount
                        : previousNumeric - amount;
                    if (double.IsNaN(nextNumeric) || double.IsInfinity(nextNumeric))
                        return false;
                    numericValues[index] = nextNumeric;
                    change = NumericChange(index, previousNumeric, nextNumeric);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorActionType.Toggle:
                    if (!CanSetV2Input(index, LottieAnimatorParameterType.Boolean))
                        return false;
                    bool previousToggle = booleanValues[index];
                    booleanValues[index] = !previousToggle;
                    change = BooleanChange(index, previousToggle, !previousToggle);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorActionType.SetBoolean:
                    if (!TryResolveBoolean(action.Value, out bool booleanValue) ||
                        !CanSetV2Input(index, LottieAnimatorParameterType.Boolean))
                    {
                        return false;
                    }
                    bool previousBoolean = booleanValues[index];
                    booleanValues[index] = booleanValue;
                    change = BooleanChange(index, previousBoolean, booleanValue);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorActionType.SetString:
                    if (!TryResolveString(action.Value, out string stringValue) ||
                        !CanSetV2Input(index, LottieAnimatorParameterType.String))
                    {
                        return false;
                    }
                    string previousString = stringValues[index] ?? string.Empty;
                    stringValues[index] = stringValue;
                    change = StringChange(index, previousString, stringValue);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorActionType.SetNumeric:
                    if (!TryResolveNumeric(action.Value, out double numericValue) ||
                        !CanSetV2Input(index, LottieAnimatorParameterType.Numeric))
                    {
                        return false;
                    }
                    double previousSetNumeric = numericValues[index];
                    numericValues[index] = numericValue;
                    change = NumericChange(index, previousSetNumeric, numericValue);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorActionType.Fire:
                    if (!FireEvent(action.InputName))
                        return false;
                    firedEvent = action.InputName;
                    mutatedInput = true;
                    return true;
                case LottieAnimatorActionType.Reset:
                    return TryResetInput(index, out change, out mutatedInput);
                default:
                    return false;
            }
        }

        internal bool TryResolveNumeric(LottieAnimatorOperand operand, out double value)
        {
            if (operand == null)
            {
                value = 0d;
                return false;
            }
            if (operand.Kind == LottieAnimatorOperandKind.NumericLiteral)
            {
                value = operand.NumericValue;
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            if (operand.Kind == LottieAnimatorOperandKind.InputReference)
                return TryGetNumeric(operand.InputName, out value);
            value = 0d;
            return false;
        }

        internal bool TryResolveString(LottieAnimatorOperand operand, out string value)
        {
            if (operand != null && operand.Kind == LottieAnimatorOperandKind.StringLiteral)
            {
                value = operand.StringValue ?? string.Empty;
                return true;
            }
            if (operand != null && operand.Kind == LottieAnimatorOperandKind.InputReference)
                return TryGetString(operand.InputName, out value);
            value = string.Empty;
            return false;
        }

        internal bool TryResolveBoolean(LottieAnimatorOperand operand, out bool value)
        {
            if (operand != null && operand.Kind == LottieAnimatorOperandKind.BooleanLiteral)
            {
                value = operand.BooleanValue;
                return true;
            }
            if (operand != null && operand.Kind == LottieAnimatorOperandKind.InputReference)
                return TryGetBoolean(operand.InputName, out value);
            value = false;
            return false;
        }

        internal bool TrySelectDotLottieTransition(
            out LottieAnimatorState destination,
            out LottieAnimatorTransition selectedTransition,
            out bool fromGlobal)
        {
            if (globalState != null &&
                TrySelectDotLottieTransitionPass(
                    globalState,
                    out destination,
                    out selectedTransition))
            {
                fromGlobal = true;
                return true;
            }
            if (currentState != null &&
                TrySelectDotLottieTransitionPass(
                    currentState,
                    out destination,
                    out selectedTransition))
            {
                fromGlobal = false;
                return true;
            }
            destination = null;
            selectedTransition = null;
            fromGlobal = false;
            return false;
        }

        internal bool BeginTween(
            LottieAnimatorState target,
            LottieAnimatorTransition transition,
            float fromSeconds,
            float toSeconds,
            bool resumePlaying)
        {
            if (target == null || transition == null ||
                transition.Kind != LottieAnimatorTransitionKind.Tweened ||
                transition.Duration <= 0d || transition.Duration > float.MaxValue ||
                transition.Easing.Length != 4 ||
                transition.Easing[0] < 0d || transition.Easing[0] > 1d ||
                transition.Easing[2] < 0d || transition.Easing[2] > 1d)
            {
                return false;
            }
            tweenTargetState = target;
            tweenTransition = transition;
            tweenElapsedSeconds = 0f;
            tweenFromSeconds = fromSeconds;
            tweenToSeconds = toSeconds;
            tweenResumePlaying = resumePlaying;
            status = LottieStateMachineStatus.Tweening;
            return true;
        }

        internal bool AdvanceTween(float deltaSeconds, out float timeSeconds, out bool completed)
        {
            if (status != LottieStateMachineStatus.Tweening || tweenTransition == null)
            {
                timeSeconds = tweenFromSeconds;
                completed = false;
                return false;
            }
            tweenElapsedSeconds += Mathf.Max(0f, deltaSeconds);
            float duration = (float)tweenTransition.Duration;
            float linear = duration > 0f ? tweenElapsedSeconds / duration : 1f;
            completed = linear >= 1f;
            float eased = completed
                ? 1f
                : CubicBezier(
                    Mathf.Clamp01(linear),
                    (float)tweenTransition.Easing[0],
                    (float)tweenTransition.Easing[1],
                    (float)tweenTransition.Easing[2],
                    (float)tweenTransition.Easing[3]);
            timeSeconds = Mathf.LerpUnclamped(tweenFromSeconds, tweenToSeconds, eased);
            return true;
        }

        internal LottieAnimatorState CompleteTween()
        {
            if (status != LottieStateMachineStatus.Tweening || tweenTargetState == null)
                return null;
            LottieAnimatorState target = tweenTargetState;
            currentState = target;
            status = LottieStateMachineStatus.Running;
            tweenTargetState = null;
            tweenTransition = null;
            tweenElapsedSeconds = 0f;
            ResetPlaybackForState(target);
            return target;
        }

        internal void CancelTween()
        {
            if (status == LottieStateMachineStatus.Tweening)
                status = LottieStateMachineStatus.Running;
            tweenTargetState = null;
            tweenTransition = null;
            tweenElapsedSeconds = 0f;
        }

        internal bool TrySelectTransition(
            float previousNormalizedTime,
            float currentNormalizedTime,
            float deltaSeconds,
            float durationSeconds,
            LottieLoopMode loopMode,
            bool initialPingPongForward,
            bool forwardWhenStationary,
            out LottieAnimatorState destination,
            out LottieAnimatorTransition selectedTransition)
        {
            if (TrySelectTransitionPass(
                    true,
                    previousNormalizedTime,
                    currentNormalizedTime,
                    deltaSeconds,
                    durationSeconds,
                    loopMode,
                    initialPingPongForward,
                    forwardWhenStationary,
                    out destination,
                    out selectedTransition))
            {
                return true;
            }
            return TrySelectTransitionPass(
                false,
                previousNormalizedTime,
                currentNormalizedTime,
                deltaSeconds,
                durationSeconds,
                loopMode,
                initialPingPongForward,
                forwardWhenStationary,
                out destination,
                out selectedTransition);
        }

        internal void CommitTransition(LottieAnimatorTransition transition)
        {
            if (transition != null)
                ConsumeTriggers(transition.Conditions);
        }

        private bool TrySelectTransitionPass(
            bool anyState,
            float previousNormalizedTime,
            float currentNormalizedTime,
            float deltaSeconds,
            float durationSeconds,
            LottieLoopMode loopMode,
            bool initialPingPongForward,
            bool forwardWhenStationary,
            out LottieAnimatorState destination,
            out LottieAnimatorTransition selectedTransition)
        {
            ReadOnlySpan<LottieAnimatorTransition> transitions = controller.Transitions;
            for (var index = 0; index < transitions.Length; index++)
            {
                LottieAnimatorTransition transition = transitions[index];
                if (transition == null || transition.IsAnyState != anyState)
                    continue;
                if (!anyState && !string.Equals(
                        transition.SourceStateId,
                        currentState.Id,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                if (anyState && !transition.CanTransitionToSelf &&
                    string.Equals(
                        transition.DestinationStateId,
                        currentState.Id,
                        StringComparison.Ordinal))
                {
                    continue;
                }
                if (transition.HasExitTime && !ExitTimeReached(
                        transition.ExitTime,
                        previousNormalizedTime,
                        currentNormalizedTime,
                        deltaSeconds,
                        durationSeconds,
                        loopMode,
                        initialPingPongForward,
                        forwardWhenStationary))
                {
                    continue;
                }
                if (!ConditionsPass(transition.Conditions))
                    continue;

                destination = controller.FindStateById(transition.DestinationStateId);
                if (destination == null)
                    continue;
                selectedTransition = transition;
                return true;
            }

            destination = null;
            selectedTransition = null;
            return false;
        }

        private static bool ExitTimeReached(
            float exitTime,
            float previousNormalizedTime,
            float currentNormalizedTime,
            float deltaSeconds,
            float durationSeconds,
            LottieLoopMode loopMode,
            bool initialPingPongForward,
            bool forwardWhenStationary)
        {
            bool forward = deltaSeconds > 0f ||
                           deltaSeconds == 0f && forwardWhenStationary;
            if (loopMode == LottieLoopMode.PingPong)
            {
                if (currentNormalizedTime >= exitTime)
                    return true;
                if (deltaSeconds == 0f || durationSeconds <= 0f)
                    return false;
                double startPhase = initialPingPongForward
                    ? previousNormalizedTime
                    : 2d - previousNormalizedTime;
                double endPhase = startPhase + deltaSeconds / durationSeconds;
                return CrossedPeriodic(startPhase, endPhase, exitTime, 2d) ||
                       CrossedPeriodic(startPhase, endPhase, 2d - exitTime, 2d);
            }

            bool currentOrTraversedWindow = forward
                ? currentNormalizedTime >= exitTime ||
                  loopMode == LottieLoopMode.Loop && previousNormalizedTime >= exitTime
                : currentNormalizedTime <= exitTime ||
                  loopMode == LottieLoopMode.Loop && previousNormalizedTime <= exitTime;
            if (currentOrTraversedWindow)
            {
                return true;
            }
            if (loopMode != LottieLoopMode.Loop || deltaSeconds == 0f ||
                durationSeconds <= 0f)
            {
                return false;
            }

            double start = previousNormalizedTime;
            double end = start + deltaSeconds / durationSeconds;
            return CrossedPeriodic(start, end, exitTime, 1d);
        }

        private static bool CrossedPeriodic(
            double start,
            double end,
            double threshold,
            double period)
        {
            const double epsilon = 0.000000001d;
            if (end > start)
            {
                double cycle = Math.Floor((start - threshold) / period) + 1d;
                double crossing = threshold + cycle * period;
                return crossing <= end + epsilon;
            }
            if (end < start)
            {
                double cycle = Math.Ceiling((start - threshold) / period) - 1d;
                double crossing = threshold + cycle * period;
                return crossing >= end - epsilon;
            }
            return false;
        }

        private bool ConditionsPass(ReadOnlySpan<LottieAnimatorCondition> conditions)
        {
            ReadOnlySpan<LottieAnimatorParameter> parameters = controller.Parameters;
            for (var conditionIndex = 0; conditionIndex < conditions.Length; conditionIndex++)
            {
                LottieAnimatorCondition condition = conditions[conditionIndex];
                int parameterIndex = FindParameterIndex(parameters, condition.ParameterId);
                if (parameterIndex < 0)
                    return false;
                switch (parameters[parameterIndex].Type)
                {
                    case LottieAnimatorParameterType.Float:
                        if (condition.Mode == LottieAnimatorConditionMode.Greater
                                ? floatValues[parameterIndex] <= condition.Threshold
                                : floatValues[parameterIndex] >= condition.Threshold)
                        {
                            return false;
                        }
                        break;
                    case LottieAnimatorParameterType.Integer:
                        int threshold = Mathf.RoundToInt(condition.Threshold);
                        if (!CompareInteger(
                                integerValues[parameterIndex],
                                threshold,
                                condition.Mode))
                        {
                            return false;
                        }
                        break;
                    case LottieAnimatorParameterType.Bool:
                        if (condition.Mode == LottieAnimatorConditionMode.If
                                ? !boolValues[parameterIndex]
                                : boolValues[parameterIndex])
                        {
                            return false;
                        }
                        break;
                    case LottieAnimatorParameterType.Trigger:
                        if (!triggerValues[parameterIndex])
                            return false;
                        break;
                    default:
                        return false;
                }
            }
            return true;
        }

        private void ConsumeTriggers(ReadOnlySpan<LottieAnimatorCondition> conditions)
        {
            ReadOnlySpan<LottieAnimatorParameter> parameters = controller.Parameters;
            for (var conditionIndex = 0; conditionIndex < conditions.Length; conditionIndex++)
            {
                int parameterIndex = FindParameterIndex(
                    parameters,
                    conditions[conditionIndex].ParameterId);
                if (parameterIndex >= 0 &&
                    parameters[parameterIndex].Type == LottieAnimatorParameterType.Trigger)
                {
                    triggerValues[parameterIndex] = false;
                }
            }
        }

        private bool TrySelectDotLottieTransitionPass(
            LottieAnimatorState source,
            out LottieAnimatorState destination,
            out LottieAnimatorTransition selectedTransition)
        {
            ReadOnlySpan<LottieAnimatorTransition> transitions = controller.Transitions;
            for (var guardedPass = 0; guardedPass < 2; guardedPass++)
            {
                bool requireGuards = guardedPass == 0;
                for (var index = 0; index < transitions.Length; index++)
                {
                    LottieAnimatorTransition transition = transitions[index];
                    if (transition == null || !string.Equals(
                            transition.SourceStateId,
                            source.Id,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }
                    bool hasGuards = transition.Conditions.Length > 0;
                    if (hasGuards != requireGuards || hasGuards && !DotLottieGuardsPass(transition))
                        continue;

                    LottieAnimatorState target =
                        controller.FindStateByName(transition.DestinationStateId);
                    if (target == null)
                        continue;
                    destination = target;
                    selectedTransition = transition;
                    return true;
                }
            }

            destination = null;
            selectedTransition = null;
            return false;
        }

        private bool DotLottieGuardsPass(LottieAnimatorTransition transition)
        {
            ReadOnlySpan<LottieAnimatorCondition> guards = transition.Conditions;
            bool containsEvent = false;
            for (var index = 0; index < guards.Length; index++)
                containsEvent |= guards[index].GuardKind == LottieAnimatorGuardKind.Event;
            if (containsEvent != HasPendingEvent)
                return false;

            for (var index = 0; index < guards.Length; index++)
            {
                LottieAnimatorCondition guard = guards[index];
                int inputIndex = controller.IndexOfParameterName(guard.InputName);
                if (inputIndex < 0)
                    return false;
                switch (guard.GuardKind)
                {
                    case LottieAnimatorGuardKind.Numeric:
                        if (!IsParameter(inputIndex, LottieAnimatorParameterType.Numeric) ||
                            !TryResolveNumeric(guard.CompareTo, out double numericCompareTo) ||
                            !CompareNumeric(
                                numericValues[inputIndex],
                                numericCompareTo,
                                guard.Comparison))
                        {
                            return false;
                        }
                        break;
                    case LottieAnimatorGuardKind.String:
                        if (!IsParameter(inputIndex, LottieAnimatorParameterType.String) ||
                            !TryResolveString(guard.CompareTo, out string stringCompareTo) ||
                            !CompareEquality(
                                string.Equals(
                                    stringValues[inputIndex] ?? string.Empty,
                                    stringCompareTo,
                                    StringComparison.Ordinal),
                                guard.Comparison))
                        {
                            return false;
                        }
                        break;
                    case LottieAnimatorGuardKind.Boolean:
                        if (!IsParameter(inputIndex, LottieAnimatorParameterType.Boolean) ||
                            !TryResolveBoolean(guard.CompareTo, out bool booleanCompareTo) ||
                            !CompareEquality(
                                booleanValues[inputIndex] == booleanCompareTo,
                                guard.Comparison))
                        {
                            return false;
                        }
                        break;
                    case LottieAnimatorGuardKind.Event:
                        if (!IsParameter(inputIndex, LottieAnimatorParameterType.Event) ||
                            inputIndex != pendingEventIndex)
                        {
                            return false;
                        }
                        break;
                    default:
                        return false;
                }
            }
            return true;
        }

        private bool TryResetInput(
            int index,
            out LottieStateMachineInputChange change,
            out bool mutatedInput)
        {
            change = default;
            mutatedInput = false;
            if (status != LottieStateMachineStatus.Running || index < 0)
                return false;
            LottieAnimatorParameter parameter = controller.Parameters[index];
            switch (parameter.Type)
            {
                case LottieAnimatorParameterType.Numeric:
                    double previousNumeric = numericValues[index];
                    numericValues[index] = parameter.DefaultNumeric;
                    change = NumericChange(index, previousNumeric, parameter.DefaultNumeric);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorParameterType.String:
                    string previousString = stringValues[index] ?? string.Empty;
                    string defaultString = parameter.DefaultString ?? string.Empty;
                    stringValues[index] = defaultString;
                    change = StringChange(index, previousString, defaultString);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorParameterType.Boolean:
                    bool previousBoolean = booleanValues[index];
                    booleanValues[index] = parameter.DefaultBool;
                    change = BooleanChange(index, previousBoolean, parameter.DefaultBool);
                    mutatedInput = true;
                    return true;
                case LottieAnimatorParameterType.Event:
                    return true;
                default:
                    return false;
            }
        }

        private bool CanSetV2Input(int index, LottieAnimatorParameterType expected)
        {
            return status != LottieStateMachineStatus.Tweening && IsParameter(index, expected);
        }

        private LottieStateMachineInputChange NumericChange(int index, double previous, double value)
        {
            return new LottieStateMachineInputChange(
                controller.Parameters[index].Name,
                LottieAnimatorParameterType.Numeric,
                previous,
                value,
                string.Empty,
                string.Empty,
                false,
                false,
                previous != value);
        }

        private LottieStateMachineInputChange StringChange(int index, string previous, string value)
        {
            return new LottieStateMachineInputChange(
                controller.Parameters[index].Name,
                LottieAnimatorParameterType.String,
                0d,
                0d,
                previous,
                value,
                false,
                false,
                !string.Equals(previous, value, StringComparison.Ordinal));
        }

        private LottieStateMachineInputChange BooleanChange(int index, bool previous, bool value)
        {
            return new LottieStateMachineInputChange(
                controller.Parameters[index].Name,
                LottieAnimatorParameterType.Boolean,
                0d,
                0d,
                string.Empty,
                string.Empty,
                previous,
                value,
                previous != value);
        }

        private static bool CompareNumeric(
            double value,
            double compareTo,
            LottieAnimatorComparison comparison)
        {
            switch (comparison)
            {
                case LottieAnimatorComparison.Equal:
                    return value == compareTo;
                case LottieAnimatorComparison.NotEqual:
                    return value != compareTo;
                case LottieAnimatorComparison.LessThan:
                    return value < compareTo;
                case LottieAnimatorComparison.LessThanOrEqual:
                    return value <= compareTo;
                case LottieAnimatorComparison.GreaterThan:
                    return value > compareTo;
                case LottieAnimatorComparison.GreaterThanOrEqual:
                    return value >= compareTo;
                default:
                    return false;
            }
        }

        private static bool CompareEquality(bool equal, LottieAnimatorComparison comparison)
        {
            return comparison == LottieAnimatorComparison.Equal && equal ||
                   comparison == LottieAnimatorComparison.NotEqual && !equal;
        }

        private static float CubicBezier(
            float t,
            float x1,
            float y1,
            float x2,
            float y2)
        {
            if (t <= 0f)
                return 0f;
            if (t >= 1f)
                return 1f;

            float parameter = t;
            for (var iteration = 0; iteration < 8; iteration++)
            {
                float x = SampleCurve(parameter, x1, x2);
                float derivative = SampleCurveDerivative(parameter, x1, x2);
                if (Mathf.Abs(derivative) < 0.000001f)
                    break;
                float delta = (x - t) / derivative;
                parameter -= delta;
                if (Mathf.Abs(delta) < 0.000001f)
                    break;
            }

            if (parameter < 0f || parameter > 1f)
            {
                float lower = 0f;
                float upper = 1f;
                parameter = t;
                for (var iteration = 0; iteration < 10; iteration++)
                {
                    float x = SampleCurve(parameter, x1, x2);
                    if (Mathf.Abs(x - t) < 0.000001f)
                        break;
                    if (x > t)
                        upper = parameter;
                    else
                        lower = parameter;
                    parameter = (lower + upper) * 0.5f;
                }
            }
            return SampleCurve(Mathf.Clamp01(parameter), y1, y2);
        }

        private static float SampleCurve(float value, float first, float second)
        {
            float inverse = 1f - value;
            return 3f * inverse * inverse * value * first +
                   3f * inverse * value * value * second + value * value * value;
        }

        private static float SampleCurveDerivative(float value, float first, float second)
        {
            float inverse = 1f - value;
            return 3f * inverse * inverse * first +
                   6f * inverse * value * (second - first) +
                   3f * value * value * (1f - second);
        }

        private bool SetFloatAt(int index, float value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Float) ||
                float.IsNaN(value) || float.IsInfinity(value))
            {
                return false;
            }
            floatValues[index] = value;
            return true;
        }

        private bool TryGetFloatAt(int index, out float value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Float))
            {
                value = 0f;
                return false;
            }
            value = floatValues[index];
            return true;
        }

        private bool SetIntegerAt(int index, int value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Integer))
                return false;
            integerValues[index] = value;
            return true;
        }

        private bool TryGetIntegerAt(int index, out int value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Integer))
            {
                value = 0;
                return false;
            }
            value = integerValues[index];
            return true;
        }

        private bool SetBoolAt(int index, bool value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Bool))
                return false;
            boolValues[index] = value;
            return true;
        }

        private bool TryGetBoolAt(int index, out bool value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Bool))
            {
                value = false;
                return false;
            }
            value = boolValues[index];
            return true;
        }

        private bool SetTrigger(int index, bool value)
        {
            if (!IsParameter(index, LottieAnimatorParameterType.Trigger))
                return false;
            triggerValues[index] = value;
            return true;
        }

        private bool IsParameter(int index, LottieAnimatorParameterType expected)
        {
            ReadOnlySpan<LottieAnimatorParameter> parameters = controller.Parameters;
            return index >= 0 && index < parameters.Length &&
                   parameters[index].Type == expected;
        }

        private static int FindParameterIndex(
            ReadOnlySpan<LottieAnimatorParameter> parameters,
            string parameterId)
        {
            for (var index = 0; index < parameters.Length; index++)
            {
                if (string.Equals(parameters[index].Id, parameterId, StringComparison.Ordinal))
                    return index;
            }
            return -1;
        }

        private static bool CompareInteger(
            int value,
            int threshold,
            LottieAnimatorConditionMode mode)
        {
            switch (mode)
            {
                case LottieAnimatorConditionMode.Greater:
                    return value > threshold;
                case LottieAnimatorConditionMode.Less:
                    return value < threshold;
                case LottieAnimatorConditionMode.Equals:
                    return value == threshold;
                case LottieAnimatorConditionMode.NotEqual:
                    return value != threshold;
                default:
                    return false;
            }
        }
    }
}
