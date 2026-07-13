using System;
using Unity.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BabyCheese.Lottie
{
    internal sealed class LottieGeometryArena : IDisposable
    {
        private NativeArray<byte> bytes;
        private Mesh sharedFrameMesh;

        internal NativeArray<byte> Bytes => bytes;
        internal LottieBakedIrHeader Header { get; }
        internal bool IsCreated => bytes.IsCreated;

        internal Mesh GetOrCreateSharedFrameMesh(string name)
        {
            if (!bytes.IsCreated)
                throw new ObjectDisposedException(nameof(LottieGeometryArena));
            if (sharedFrameMesh == null)
                sharedFrameMesh = LottieSharedFrameMeshBuilder.Build(bytes, Header, name);
            return sharedFrameMesh;
        }

        internal LottieGeometryArena(byte[] source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (!LottieBakedIr.TryReadHeader(source, out var header, out string error))
                throw new FormatException(error);

            bytes = new NativeArray<byte>(
                source.Length,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory);
            bytes.CopyFrom(source);
            Header = header;
        }

        public void Dispose()
        {
            DestroyUnityObject(sharedFrameMesh);
            sharedFrameMesh = null;
            if (bytes.IsCreated)
                bytes.Dispose();
            bytes = default;
        }

        private static void DestroyUnityObject(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(value);
            else
                Object.DestroyImmediate(value);
        }
    }
}
