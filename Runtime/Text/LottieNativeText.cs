using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BabyCheese.Lottie
{
    public enum LottieTextDirection
    {
        Auto = 0,
        LeftToRight = 1,
        RightToLeft = 2
    }

    public enum LottieOutlineVerb : byte
    {
        MoveTo = 0,
        LineTo = 1,
        QuadraticTo = 2,
        CubicTo = 3,
        Close = 4
    }

    public readonly struct LottieShapedGlyph
    {
        public uint GlyphId { get; }
        public int Cluster { get; }
        public float XAdvance { get; }
        public float YAdvance { get; }
        public float XOffset { get; }
        public float YOffset { get; }
        public uint Flags { get; }

        internal LottieShapedGlyph(in LottieTextNativeGlyph glyph)
        {
            GlyphId = glyph.GlyphId;
            Cluster = checked((int)glyph.Cluster);
            XAdvance = glyph.XAdvance / 64f;
            YAdvance = glyph.YAdvance / 64f;
            XOffset = glyph.XOffset / 64f;
            YOffset = glyph.YOffset / 64f;
            Flags = glyph.Flags;
        }
    }

    public readonly struct LottieGlyphOutlineCommand
    {
        public LottieOutlineVerb Verb { get; }
        public float X1 { get; }
        public float Y1 { get; }
        public float X2 { get; }
        public float Y2 { get; }
        public float X3 { get; }
        public float Y3 { get; }

        internal LottieGlyphOutlineCommand(in LottieTextNativeOutlineCommand command)
        {
            Verb = (LottieOutlineVerb)command.Verb;
            X1 = command.X1 / 64f;
            Y1 = command.Y1 / 64f;
            X2 = command.X2 / 64f;
            Y2 = command.Y2 / 64f;
            X3 = command.X3 / 64f;
            Y3 = command.Y3 / 64f;
        }
    }

    public readonly struct LottieBidiRun
    {
        public int Offset { get; }
        public int Length { get; }
        public byte EmbeddingLevel { get; }
        public bool IsRightToLeft => (EmbeddingLevel & 1) != 0;

        internal LottieBidiRun(in LottieTextNativeBidiRun run)
        {
            Offset = checked((int)run.Offset);
            Length = checked((int)run.Length);
            EmbeddingLevel = run.Level;
        }
    }

    public readonly struct LottieScriptRun
    {
        public int Offset { get; }
        public int Length { get; }
        public uint Iso15924Tag { get; }

        internal LottieScriptRun(in LottieTextNativeScriptRun run)
        {
            Offset = checked((int)run.Offset);
            Length = checked((int)run.Length);
            Iso15924Tag = run.ScriptTag;
        }
    }

    public readonly struct LottieBidiMirror
    {
        public int Utf16Index { get; }
        public uint Codepoint { get; }
        public uint Mirror { get; }

        internal LottieBidiMirror(in LottieTextNativeMirror mirror)
        {
            Utf16Index = checked((int)mirror.Index);
            Codepoint = mirror.Codepoint;
            Mirror = mirror.Mirror;
        }
    }

    /// <summary>
    /// Owns one copied font buffer and its FreeType/HarfBuzz handles. Calls on a font are
    /// serialized because a FreeType face is not thread-safe.
    /// </summary>
    public sealed class LottieNativeFont : IDisposable
    {
        // The importer accepts text documents substantially smaller than these per-call ceilings.
        // These limits also protect runtime shaping and native-reported allocation sizes.
        internal const int MaximumShapedRunCount = 65536;
        internal const int MaximumShapedGlyphCount = 262144;
        internal const int MaximumOutlineCommandCount = 65536;
        internal const int MaximumBidiMirrorCount = 65536;

        private readonly object nativeLock = new object();
        private IntPtr handle;

        public bool IsCreated => handle != IntPtr.Zero;

        private LottieNativeFont(IntPtr createdHandle)
        {
            handle = createdHandle;
        }

        public static unsafe bool TryCreate(
            byte[] fontBytes,
            int faceIndex,
            out LottieNativeFont font,
            out string diagnostic)
        {
            font = null;
            diagnostic = string.Empty;
            if (fontBytes == null || fontBytes.Length == 0)
            {
                diagnostic = "Font bytes are empty.";
                return false;
            }
            if (faceIndex < 0)
            {
                diagnostic = "Font face index must be non-negative.";
                return false;
            }
            if (!LottieTextNative.IsSupportedPlatform)
            {
                diagnostic = "The BabyCheese native text ABI is not packaged for this platform.";
                return false;
            }

            try
            {
                fixed (byte* bytes = fontBytes)
                {
                    LottieTextNativeResult result = LottieTextNative.FontCreate(
                        bytes,
                        (uint)fontBytes.Length,
                        faceIndex,
                        out IntPtr created);
                    if (result != LottieTextNativeResult.Success || created == IntPtr.Zero)
                    {
                        diagnostic = LottieTextNative.Describe(result, "create the FreeType/HarfBuzz font");
                        return false;
                    }
                    font = new LottieNativeFont(created);
                    return true;
                }
            }
            catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
            {
                diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                return false;
            }
        }

        public bool TryHasGlyph(uint codepoint, out bool hasGlyph, out string diagnostic)
        {
            hasGlyph = false;
            diagnostic = string.Empty;
            if (!LottieUnicode.IsScalar(codepoint))
            {
                diagnostic = $"U+{codepoint:X} is not a Unicode scalar value.";
                return false;
            }
            lock (nativeLock)
            {
                if (!TryGetHandle(out IntPtr current, out diagnostic))
                    return false;
                try
                {
                    LottieTextNativeResult result = LottieTextNative.FontHasGlyph(
                        current,
                        codepoint,
                        out byte nativeHasGlyph);
                    if (result != LottieTextNativeResult.Success)
                    {
                        diagnostic = LottieTextNative.Describe(result, "query font coverage");
                        return false;
                    }
                    hasGlyph = nativeHasGlyph != 0;
                    return true;
                }
                catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
                {
                    diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                    return false;
                }
            }
        }

        public unsafe bool TryShape(
            string text,
            int itemOffset,
            int itemLength,
            int pixelSize,
            LottieTextDirection direction,
            uint iso15924Tag,
            string language,
            out LottieShapedGlyph[] glyphs,
            out string diagnostic)
        {
            glyphs = Array.Empty<LottieShapedGlyph>();
            diagnostic = string.Empty;
            if (text == null)
            {
                diagnostic = "Text is null.";
                return false;
            }
            if (itemOffset < 0 || itemLength < 0 ||
                itemOffset > text.Length || itemLength > text.Length - itemOffset)
            {
                diagnostic = "The shaping range lies outside the UTF-16 string.";
                return false;
            }
            if (pixelSize <= 0 || pixelSize > 16384)
            {
                diagnostic = "Text pixel size must be in the range 1..16384.";
                return false;
            }
            if (direction != LottieTextDirection.LeftToRight &&
                direction != LottieTextDirection.RightToLeft)
            {
                diagnostic = "A resolved left-to-right or right-to-left direction is required for shaping.";
                return false;
            }
            if (!LottieUnicode.TryValidate(text, out diagnostic))
                return false;
            if (SplitsSurrogatePair(text, itemOffset, itemLength))
            {
                diagnostic = "The shaping range splits a UTF-16 surrogate pair.";
                return false;
            }

            byte[] languageUtf8 = string.IsNullOrWhiteSpace(language)
                ? new byte[] { 0 }
                : Encoding.UTF8.GetBytes(language.Trim() + "\0");
            lock (nativeLock)
            {
                if (!TryGetHandle(out IntPtr current, out diagnostic))
                    return false;
                try
                {
                    fixed (char* characters = text)
                    fixed (byte* languageBytes = languageUtf8)
                    {
                        LottieTextNativeResult first = LottieTextNative.FontShape(
                            current,
                            characters,
                            (uint)text.Length,
                            (uint)itemOffset,
                            (uint)itemLength,
                            (uint)pixelSize,
                            direction == LottieTextDirection.RightToLeft ? 5u : 4u,
                            iso15924Tag,
                            languageBytes,
                            null,
                            0u,
                            out uint glyphCount);
                        if (first != LottieTextNativeResult.Success &&
                            first != LottieTextNativeResult.InsufficientBuffer)
                        {
                            diagnostic = LottieTextNative.Describe(first, "shape text");
                            return false;
                        }
                        if (glyphCount == 0u)
                            return true;
                        if (!HasSupportedShapedGlyphCount(glyphCount))
                        {
                            diagnostic = "The shaped glyph count exceeds the supported limit.";
                            return false;
                        }

                        var nativeGlyphs = new LottieTextNativeGlyph[(int)glyphCount];
                        fixed (LottieTextNativeGlyph* output = nativeGlyphs)
                        {
                            LottieTextNativeResult second = LottieTextNative.FontShape(
                                current,
                                characters,
                                (uint)text.Length,
                                (uint)itemOffset,
                                (uint)itemLength,
                                (uint)pixelSize,
                                direction == LottieTextDirection.RightToLeft ? 5u : 4u,
                                iso15924Tag,
                                languageBytes,
                                output,
                                glyphCount,
                                out uint written);
                            if (second != LottieTextNativeResult.Success || written != glyphCount)
                            {
                                diagnostic = LottieTextNative.Describe(second, "shape text into the allocated buffer");
                                return false;
                            }
                        }
                        glyphs = new LottieShapedGlyph[nativeGlyphs.Length];
                        for (var index = 0; index < glyphs.Length; index++)
                            glyphs[index] = new LottieShapedGlyph(nativeGlyphs[index]);
                        return true;
                    }
                }
                catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
                {
                    diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                    return false;
                }
            }
        }

        public unsafe bool TryGetOutline(
            uint glyphId,
            int pixelSize,
            out LottieGlyphOutlineCommand[] commands,
            out string diagnostic)
        {
            commands = Array.Empty<LottieGlyphOutlineCommand>();
            diagnostic = string.Empty;
            if (pixelSize <= 0 || pixelSize > 16384)
            {
                diagnostic = "Glyph outline pixel size must be in the range 1..16384.";
                return false;
            }
            lock (nativeLock)
            {
                if (!TryGetHandle(out IntPtr current, out diagnostic))
                    return false;
                try
                {
                    LottieTextNativeResult first = LottieTextNative.FontGetOutline(
                        current,
                        glyphId,
                        (uint)pixelSize,
                        null,
                        0u,
                        out uint commandCount);
                    if (first != LottieTextNativeResult.Success &&
                        first != LottieTextNativeResult.InsufficientBuffer)
                    {
                        diagnostic = LottieTextNative.Describe(first, "read the glyph outline");
                        return false;
                    }
                    if (commandCount == 0u)
                        return true;
                    if (!HasSupportedOutlineCommandCount(commandCount))
                    {
                        diagnostic = "The glyph outline command count exceeds the supported limit.";
                        return false;
                    }
                    var nativeCommands = new LottieTextNativeOutlineCommand[(int)commandCount];
                    fixed (LottieTextNativeOutlineCommand* output = nativeCommands)
                    {
                        LottieTextNativeResult second = LottieTextNative.FontGetOutline(
                            current,
                            glyphId,
                            (uint)pixelSize,
                            output,
                            commandCount,
                            out uint written);
                        if (second != LottieTextNativeResult.Success || written != commandCount)
                        {
                            diagnostic = LottieTextNative.Describe(second, "read the glyph outline into the allocated buffer");
                            return false;
                        }
                    }
                    commands = new LottieGlyphOutlineCommand[nativeCommands.Length];
                    for (var index = 0; index < commands.Length; index++)
                        commands[index] = new LottieGlyphOutlineCommand(nativeCommands[index]);
                    return true;
                }
                catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
                {
                    diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                    return false;
                }
            }
        }

        private static bool SplitsSurrogatePair(string text, int itemOffset, int itemLength)
        {
            if (itemOffset > 0 && itemOffset < text.Length &&
                char.IsLowSurrogate(text[itemOffset]) &&
                char.IsHighSurrogate(text[itemOffset - 1]))
            {
                return true;
            }

            int end = itemOffset + itemLength;
            return end > 0 && end < text.Length &&
                   char.IsHighSurrogate(text[end - 1]) &&
                   char.IsLowSurrogate(text[end]);
        }

        internal static bool HasSupportedShapedGlyphCount(uint count)
        {
            return count <= MaximumShapedGlyphCount;
        }

        internal static bool HasSupportedShapedRunCount(uint count)
        {
            return count <= MaximumShapedRunCount;
        }

        internal static bool HasSupportedOutlineCommandCount(uint count)
        {
            return count <= MaximumOutlineCommandCount;
        }

        internal static bool HasSupportedBidiMirrorCount(uint count)
        {
            return count <= MaximumBidiMirrorCount;
        }

#if UNITY_EDITOR
        internal unsafe bool TrySubset(
            uint[] codepoints,
            out byte[] subsetBytes,
            out string diagnostic)
        {
            subsetBytes = Array.Empty<byte>();
            diagnostic = string.Empty;
            if (codepoints == null)
            {
                diagnostic = "Subset codepoints are null.";
                return false;
            }
            for (var index = 0; index < codepoints.Length; index++)
            {
                if (!LottieUnicode.IsScalar(codepoints[index]))
                {
                    diagnostic = $"Subset codepoint U+{codepoints[index]:X} is not a Unicode scalar value.";
                    return false;
                }
            }
            lock (nativeLock)
            {
                if (!TryGetHandle(out IntPtr current, out diagnostic))
                    return false;
                try
                {
                    fixed (uint* points = codepoints)
                    {
                        LottieTextNativeResult first = LottieTextNative.FontSubset(
                            current,
                            points,
                            (uint)codepoints.Length,
                            null,
                            0u,
                            out uint subsetLength);
                        if (first != LottieTextNativeResult.Success &&
                            first != LottieTextNativeResult.InsufficientBuffer)
                        {
                            diagnostic = LottieTextNative.Describe(first, "subset the font");
                            return false;
                        }
                        if (subsetLength == 0u || subsetLength > int.MaxValue)
                        {
                            diagnostic = "HarfBuzz Subset returned an invalid output length.";
                            return false;
                        }
                        subsetBytes = new byte[(int)subsetLength];
                        fixed (byte* output = subsetBytes)
                        {
                            LottieTextNativeResult second = LottieTextNative.FontSubset(
                                current,
                                points,
                                (uint)codepoints.Length,
                                output,
                                subsetLength,
                                out uint written);
                            if (second != LottieTextNativeResult.Success || written != subsetLength)
                            {
                                subsetBytes = Array.Empty<byte>();
                                diagnostic = LottieTextNative.Describe(second, "write the subset font");
                                return false;
                            }
                        }
                        return true;
                    }
                }
                catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
                {
                    diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                    return false;
                }
            }
        }
#endif

        public void Dispose()
        {
            ReleaseNativeHandle();
            GC.SuppressFinalize(this);
        }

        private void ReleaseNativeHandle()
        {
            lock (nativeLock)
            {
                if (handle == IntPtr.Zero)
                    return;
                IntPtr current = handle;
                handle = IntPtr.Zero;
                LottieTextNative.FontDestroy(current);
            }
        }

        ~LottieNativeFont()
        {
            try
            {
                ReleaseNativeHandle();
            }
            catch
            {
                // Finalizers must not surface a loader failure during player or editor teardown.
            }
        }

        private bool TryGetHandle(out IntPtr current, out string diagnostic)
        {
            current = handle;
            if (current != IntPtr.Zero)
            {
                diagnostic = string.Empty;
                return true;
            }
            diagnostic = "The native font has been disposed.";
            return false;
        }
    }

    public static class LottieTextUnicodeLayout
    {
        public static unsafe bool TryResolveBidi(
            string text,
            LottieTextDirection baseDirection,
            out LottieBidiRun[] runs,
            out LottieBidiMirror[] mirrors,
            out string diagnostic)
        {
            runs = Array.Empty<LottieBidiRun>();
            mirrors = Array.Empty<LottieBidiMirror>();
            diagnostic = string.Empty;
            if (!ValidateAnalysisInput(text, baseDirection, out diagnostic))
                return false;
            try
            {
                fixed (char* characters = text)
                {
                    LottieTextNativeResult runFirst = LottieTextNative.BidiRuns(
                        characters,
                        (uint)text.Length,
                        (uint)baseDirection,
                        null,
                        0u,
                        out uint runCount);
                    if (!IsCountResult(runFirst) ||
                        !LottieNativeFont.HasSupportedShapedRunCount(runCount))
                    {
                        diagnostic = !IsCountResult(runFirst)
                            ? LottieTextNative.Describe(runFirst, "resolve Unicode bidi runs")
                            : "The bidirectional run count exceeds the supported limit.";
                        return false;
                    }
                    var nativeRuns = new LottieTextNativeBidiRun[checked((int)runCount)];
                    fixed (LottieTextNativeBidiRun* output = nativeRuns)
                    {
                        LottieTextNativeResult runSecond = LottieTextNative.BidiRuns(
                            characters,
                            (uint)text.Length,
                            (uint)baseDirection,
                            output,
                            runCount,
                            out uint written);
                        if (runSecond != LottieTextNativeResult.Success || written != runCount)
                        {
                            diagnostic = LottieTextNative.Describe(runSecond, "write Unicode bidi runs");
                            return false;
                        }
                    }

                    LottieTextNativeResult mirrorFirst = LottieTextNative.BidiMirrors(
                        characters,
                        (uint)text.Length,
                        (uint)baseDirection,
                        null,
                        0u,
                        out uint mirrorCount);
                    if (!IsCountResult(mirrorFirst) ||
                        !LottieNativeFont.HasSupportedBidiMirrorCount(mirrorCount))
                    {
                        diagnostic = !IsCountResult(mirrorFirst)
                            ? LottieTextNative.Describe(mirrorFirst, "resolve Unicode bidi mirrors")
                            : "The bidirectional mirror count exceeds the supported limit.";
                        return false;
                    }
                    var nativeMirrors = new LottieTextNativeMirror[checked((int)mirrorCount)];
                    fixed (LottieTextNativeMirror* output = nativeMirrors)
                    {
                        LottieTextNativeResult mirrorSecond = LottieTextNative.BidiMirrors(
                            characters,
                            (uint)text.Length,
                            (uint)baseDirection,
                            output,
                            mirrorCount,
                            out uint written);
                        if (mirrorSecond != LottieTextNativeResult.Success || written != mirrorCount)
                        {
                            diagnostic = LottieTextNative.Describe(mirrorSecond, "write Unicode bidi mirrors");
                            return false;
                        }
                    }

                    runs = new LottieBidiRun[nativeRuns.Length];
                    for (var index = 0; index < runs.Length; index++)
                        runs[index] = new LottieBidiRun(nativeRuns[index]);
                    mirrors = new LottieBidiMirror[nativeMirrors.Length];
                    for (var index = 0; index < mirrors.Length; index++)
                        mirrors[index] = new LottieBidiMirror(nativeMirrors[index]);
                    return true;
                }
            }
            catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
            {
                diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                return false;
            }
        }

        public static unsafe bool TryResolveScripts(
            string text,
            out LottieScriptRun[] runs,
            out string diagnostic)
        {
            runs = Array.Empty<LottieScriptRun>();
            diagnostic = string.Empty;
            if (text == null)
            {
                diagnostic = "Text is null.";
                return false;
            }
            if (!LottieUnicode.TryValidate(text, out diagnostic))
                return false;
            if (!LottieTextNative.IsSupportedPlatform)
            {
                diagnostic = "The BabyCheese native text ABI is not packaged for this platform.";
                return false;
            }
            try
            {
                fixed (char* characters = text)
                {
                    LottieTextNativeResult first = LottieTextNative.ScriptRuns(
                        characters,
                        (uint)text.Length,
                        null,
                        0u,
                        out uint runCount);
                    if (!IsCountResult(first) ||
                        !LottieNativeFont.HasSupportedShapedRunCount(runCount))
                    {
                        diagnostic = !IsCountResult(first)
                            ? LottieTextNative.Describe(first, "resolve Unicode script runs")
                            : "The script run count exceeds the supported limit.";
                        return false;
                    }
                    var nativeRuns = new LottieTextNativeScriptRun[checked((int)runCount)];
                    fixed (LottieTextNativeScriptRun* output = nativeRuns)
                    {
                        LottieTextNativeResult second = LottieTextNative.ScriptRuns(
                            characters,
                            (uint)text.Length,
                            output,
                            runCount,
                            out uint written);
                        if (second != LottieTextNativeResult.Success || written != runCount)
                        {
                            diagnostic = LottieTextNative.Describe(second, "write Unicode script runs");
                            return false;
                        }
                    }
                    runs = new LottieScriptRun[nativeRuns.Length];
                    for (var index = 0; index < runs.Length; index++)
                        runs[index] = new LottieScriptRun(nativeRuns[index]);
                    return true;
                }
            }
            catch (Exception exception) when (LottieTextNative.IsNativeLoadFailure(exception))
            {
                diagnostic = $"Native text libraries could not be loaded: {exception.Message}";
                return false;
            }
        }

        private static bool ValidateAnalysisInput(
            string text,
            LottieTextDirection baseDirection,
            out string diagnostic)
        {
            if (text == null)
            {
                diagnostic = "Text is null.";
                return false;
            }
            if (baseDirection < LottieTextDirection.Auto ||
                baseDirection > LottieTextDirection.RightToLeft)
            {
                diagnostic = "The base text direction is invalid.";
                return false;
            }
            if (!LottieUnicode.TryValidate(text, out diagnostic))
                return false;
            if (!LottieTextNative.IsSupportedPlatform)
            {
                diagnostic = "The BabyCheese native text ABI is not packaged for this platform.";
                return false;
            }
            return true;
        }

        private static bool IsCountResult(LottieTextNativeResult result)
        {
            return result == LottieTextNativeResult.Success ||
                   result == LottieTextNativeResult.InsufficientBuffer;
        }
    }

    internal static class LottieUnicode
    {
        internal static bool IsScalar(uint codepoint)
        {
            return codepoint <= 0x10FFFFu &&
                   (codepoint < 0xD800u || codepoint > 0xDFFFu);
        }

        internal static bool TryValidate(string text, out string diagnostic)
        {
            for (var index = 0; index < text.Length; index++)
            {
                char value = text[index];
                if (!char.IsSurrogate(value))
                    continue;
                if (char.IsHighSurrogate(value) && index + 1 < text.Length &&
                    char.IsLowSurrogate(text[index + 1]))
                {
                    index++;
                    continue;
                }
                diagnostic = $"Text contains an unpaired UTF-16 surrogate at index {index}.";
                return false;
            }
            diagnostic = string.Empty;
            return true;
        }

        internal static void ReadScalar(
            string text,
            int utf16Index,
            out uint codepoint,
            out int width)
        {
            char first = text[utf16Index];
            if (!char.IsHighSurrogate(first))
            {
                codepoint = first;
                width = 1;
                return;
            }
            char second = text[utf16Index + 1];
            codepoint = (uint)char.ConvertToUtf32(first, second);
            width = 2;
        }
    }

    internal enum LottieTextNativeResult
    {
        Success = 0,
        InvalidArgument = 1,
        AllocationFailed = 2,
        NativeFailure = 3,
        InsufficientBuffer = 4,
        MissingGlyph = 5,
        Unsupported = 6
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LottieTextNativeGlyph
    {
        internal uint GlyphId;
        internal uint Cluster;
        internal int XAdvance;
        internal int YAdvance;
        internal int XOffset;
        internal int YOffset;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct LottieTextNativeOutlineCommand
    {
        internal byte Verb;
        internal fixed byte Reserved[3];
        internal float X1;
        internal float Y1;
        internal float X2;
        internal float Y2;
        internal float X3;
        internal float Y3;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct LottieTextNativeBidiRun
    {
        internal uint Offset;
        internal uint Length;
        internal byte Level;
        internal fixed byte Reserved[3];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LottieTextNativeScriptRun
    {
        internal uint Offset;
        internal uint Length;
        internal uint ScriptTag;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LottieTextNativeMirror
    {
        internal uint Index;
        internal uint Codepoint;
        internal uint Mirror;
    }

    internal static unsafe partial class LottieTextNative
    {
#if (UNITY_IOS || UNITY_WEBGL) && !UNITY_EDITOR
        private const string LibraryName = "__Internal";
#else
        private const string LibraryName = "babycheese-lottie-text";
#endif

// In the editor the build-target defines are set too; the editor OS decides which binary is loaded.
#if UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX || (!UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX))
        // Windows and Linux ship x86_64 binaries only; read the process architecture once.
        private static readonly bool ProcessIsX64 =
            RuntimeInformation.ProcessArchitecture == Architecture.X64;
#endif

        internal static bool IsSupportedPlatform
        {
            get
            {
#if UNITY_EDITOR_WIN || UNITY_EDITOR_LINUX || (!UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX))
                return ProcessIsX64;
#elif UNITY_EDITOR_OSX || (!UNITY_EDITOR && (UNITY_STANDALONE_OSX || UNITY_ANDROID || UNITY_IOS || UNITY_WEBGL))
                return true;
#else
                return false;
#endif
            }
        }

        [LibraryImport(LibraryName, EntryPoint = "bc_text_font_create")]
        internal static partial LottieTextNativeResult FontCreate(
            byte* fontData,
            uint fontLength,
            int faceIndex,
            out IntPtr font);

        [LibraryImport(LibraryName, EntryPoint = "bc_text_font_destroy")]
        internal static partial void FontDestroy(IntPtr font);

        [LibraryImport(LibraryName, EntryPoint = "bc_text_font_has_glyph")]
        internal static partial LottieTextNativeResult FontHasGlyph(
            IntPtr font,
            uint codepoint,
            out byte hasGlyph);

        [LibraryImport(LibraryName, EntryPoint = "bc_text_font_shape")]
        internal static partial LottieTextNativeResult FontShape(
            IntPtr font,
            char* text,
            uint textLength,
            uint itemOffset,
            uint itemLength,
            uint pixelSize,
            uint direction,
            uint scriptTag,
            byte* language,
            LottieTextNativeGlyph* glyphs,
            uint glyphCapacity,
            out uint glyphCount);

        [LibraryImport(LibraryName, EntryPoint = "bc_text_font_get_outline")]
        internal static partial LottieTextNativeResult FontGetOutline(
            IntPtr font,
            uint glyphId,
            uint pixelSize,
            LottieTextNativeOutlineCommand* commands,
            uint commandCapacity,
            out uint commandCount);

#if UNITY_EDITOR
        [LibraryImport(LibraryName, EntryPoint = "bc_text_font_subset")]
        internal static partial LottieTextNativeResult FontSubset(
            IntPtr font,
            uint* codepoints,
            uint codepointCount,
            byte* subsetData,
            uint subsetCapacity,
            out uint subsetLength);
#endif

        [LibraryImport(LibraryName, EntryPoint = "bc_text_bidi_runs")]
        internal static partial LottieTextNativeResult BidiRuns(
            char* text,
            uint textLength,
            uint baseDirection,
            LottieTextNativeBidiRun* runs,
            uint runCapacity,
            out uint runCount);

        [LibraryImport(LibraryName, EntryPoint = "bc_text_script_runs")]
        internal static partial LottieTextNativeResult ScriptRuns(
            char* text,
            uint textLength,
            LottieTextNativeScriptRun* runs,
            uint runCapacity,
            out uint runCount);

        [LibraryImport(LibraryName, EntryPoint = "bc_text_bidi_mirrors")]
        internal static partial LottieTextNativeResult BidiMirrors(
            char* text,
            uint textLength,
            uint baseDirection,
            LottieTextNativeMirror* mirrors,
            uint mirrorCapacity,
            out uint mirrorCount);

        internal static bool IsNativeLoadFailure(Exception exception)
        {
            return exception is DllNotFoundException ||
                   exception is EntryPointNotFoundException ||
                   exception is BadImageFormatException;
        }

        internal static string Describe(LottieTextNativeResult result, string operation)
        {
            return result switch
            {
                LottieTextNativeResult.Success => string.Empty,
                LottieTextNativeResult.InvalidArgument => $"Native text could not {operation}: invalid argument.",
                LottieTextNativeResult.AllocationFailed => $"Native text could not {operation}: allocation failed.",
                LottieTextNativeResult.NativeFailure => $"Native text could not {operation}: HarfBuzz/FreeType/SheenBidi failed.",
                LottieTextNativeResult.InsufficientBuffer => $"Native text could not {operation}: output buffer was too small.",
                LottieTextNativeResult.MissingGlyph => $"Native text could not {operation}: glyph outline is unavailable.",
                LottieTextNativeResult.Unsupported => $"Native text could not {operation}: input exceeds the supported ABI range.",
                _ => $"Native text could not {operation}: unknown result {(int)result}."
            };
        }
    }
}
