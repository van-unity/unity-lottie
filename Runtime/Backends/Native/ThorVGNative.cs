using System;
using System.Runtime.InteropServices;

namespace BabyCheese.Lottie
{
    internal enum ThorVGResult
    {
        Success = 0,
        InvalidArgument = 1,
        InsufficientCondition = 2,
        FailedAllocation = 3,
        MemoryCorruption = 4,
        NotSupported = 5,
        Unknown = 255
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ThorVGPoint
    {
        internal float X;
        internal float Y;
    }

    internal static unsafe partial class ThorVGNative
    {
#if (UNITY_IOS || UNITY_WEBGL) && !UNITY_EDITOR
        private const string LibraryName = "__Internal";
#else
        private const string LibraryName = "babycheese-lottie-thorvg";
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

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_engine_init")]
        internal static partial ThorVGResult EngineInit(uint threads);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_engine_term")]
        internal static partial ThorVGResult EngineTerm();

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_swcanvas_create")]
        internal static partial IntPtr SoftwareCanvasCreate(int option);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_swcanvas_set_target")]
        internal static partial ThorVGResult SoftwareCanvasSetTarget(
            IntPtr canvas,
            uint* buffer,
            uint stride,
            uint width,
            uint height,
            int colorSpace);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_canvas_add")]
        internal static partial ThorVGResult CanvasAdd(IntPtr canvas, IntPtr paint);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_canvas_update")]
        internal static partial ThorVGResult CanvasUpdate(IntPtr canvas);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_canvas_draw")]
        internal static partial ThorVGResult CanvasDraw(IntPtr canvas, byte clear);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_canvas_sync")]
        internal static partial ThorVGResult CanvasSync(IntPtr canvas);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_canvas_destroy")]
        internal static partial ThorVGResult CanvasDestroy(IntPtr canvas);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_lottie_animation_new")]
        internal static partial IntPtr AnimationCreate();

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_lottie_animation_gen_slot")]
        internal static partial uint AnimationGenerateSlot(IntPtr animation, byte* slotJson);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_lottie_animation_apply_slot")]
        internal static partial ThorVGResult AnimationApplySlot(IntPtr animation, uint slotId);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_lottie_animation_del_slot")]
        internal static partial ThorVGResult AnimationDeleteSlot(IntPtr animation, uint slotId);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_animation_set_frame")]
        internal static partial ThorVGResult AnimationSetFrame(IntPtr animation, float frame);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_animation_get_picture")]
        internal static partial IntPtr AnimationGetPicture(IntPtr animation);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_animation_get_total_frame")]
        internal static partial ThorVGResult AnimationGetTotalFrame(IntPtr animation, float* count);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_animation_get_duration")]
        internal static partial ThorVGResult AnimationGetDuration(IntPtr animation, float* duration);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_animation_del")]
        internal static partial ThorVGResult AnimationDestroy(IntPtr animation);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_picture_load_data")]
        internal static partial ThorVGResult PictureLoadData(
            IntPtr picture,
            byte* data,
            uint size,
            byte* mimeType,
            byte* resourcePath,
            byte copy);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_picture_set_size")]
        internal static partial ThorVGResult PictureSetSize(IntPtr picture, float width, float height);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_accessor_generate_id")]
        internal static partial uint AccessorGenerateId(byte* name);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_picture_get_paint")]
        internal static partial IntPtr PictureGetPaint(IntPtr picture, uint id);

        [LibraryImport(LibraryName, EntryPoint = "bc_lottie_tvg_paint_get_obb")]
        internal static partial ThorVGResult PaintGetObb(IntPtr paint, ThorVGPoint* points);
    }
}
