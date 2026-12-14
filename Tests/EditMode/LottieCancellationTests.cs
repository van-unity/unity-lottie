using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class LottieCancellationTests
    {
        [Test]
        public void ContainerCancellationInterruptsAnArchiveResourceRead()
        {
            byte[] source = BuildArchiveWithLargeResource();
            var snapshot = new byte[source.Length];
            Buffer.BlockCopy(source, 0, snapshot, 0, source.Length);
            var resourceReadProbes = 0;

            Assert.Throws<OperationCanceledException>(() => LottieContainer.Read(
                ".lottie",
                source,
                (_, stage) =>
                {
                    if (!stage.StartsWith(
                            "Reading dotLottie image resource",
                            StringComparison.Ordinal))
                    {
                        return false;
                    }
                    resourceReadProbes++;
                    return resourceReadProbes == 3;
                }));

            Assert.That(resourceReadProbes, Is.EqualTo(3));
            CollectionAssert.AreEqual(snapshot, source);
        }

        [Test]
        public void ContainerCancellationInterruptsLargeImageReferenceScan()
        {
            byte[] source = BuildArchiveWithManyImageReferences();
            var scanProbes = 0;

            Assert.Throws<OperationCanceledException>(() => LottieContainer.Read(
                ".lottie",
                source,
                (_, stage) =>
                {
                    if (!stage.StartsWith(
                            "Scanning dotLottie image references",
                            StringComparison.Ordinal))
                    {
                        return false;
                    }
                    scanProbes++;
                    return scanProbes == 2;
                }));

            Assert.That(scanProbes, Is.EqualTo(2));
        }

        private static byte[] BuildArchiveWithLargeResource()
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(
                           output,
                           ZipArchiveMode.Create,
                           true))
                {
                    WriteEntry(
                        archive,
                        "manifest.json",
                        Encoding.UTF8.GetBytes(
                            "{\"version\":\"2\",\"animations\":[{\"id\":\"main\"}]," +
                            "\"initial\":{\"animation\":\"main\"}}"));
                    WriteEntry(
                        archive,
                        "a/main.json",
                        Encoding.UTF8.GetBytes(
                            "{\"v\":\"5.7.0\",\"fr\":30,\"ip\":0,\"op\":2,\"layers\":[]}"));
                    var resource = new byte[1024 * 1024];
                    uint state = 0x9e3779b9u;
                    for (var index = 0; index < resource.Length; index++)
                    {
                        state ^= state << 13;
                        state ^= state >> 17;
                        state ^= state << 5;
                        resource[index] = (byte)state;
                    }
                    WriteEntry(archive, "i/large-resource.bin", resource);
                }
                return output.ToArray();
            }
        }

        private static byte[] BuildArchiveWithManyImageReferences()
        {
            var animation = new StringBuilder(
                "{\"v\":\"5.7.0\",\"fr\":30,\"ip\":0,\"op\":2,\"layers\":[],\"assets\":[");
            for (var index = 0; index < 512; index++)
            {
                if (index > 0)
                    animation.Append(',');
                animation.Append("{\"id\":\"image-")
                    .Append(index)
                    .Append("\",\"u\":\"\",\"p\":\"pixel.png\"}");
            }
            animation.Append("]}");

            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(
                           output,
                           ZipArchiveMode.Create,
                           true))
                {
                    WriteEntry(
                        archive,
                        "manifest.json",
                        Encoding.UTF8.GetBytes(
                            "{\"version\":\"2\",\"animations\":[{\"id\":\"main\"}]," +
                            "\"initial\":{\"animation\":\"main\"}}"));
                    WriteEntry(
                        archive,
                        "a/main.json",
                        Encoding.UTF8.GetBytes(animation.ToString()));
                    WriteEntry(archive, "i/pixel.png", new byte[] { 1, 2, 3, 4 });
                }
                return output.ToArray();
            }
        }

        private static void WriteEntry(
            ZipArchive archive,
            string path,
            byte[] bytes)
        {
            ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.Fastest);
            using (Stream stream = entry.Open())
                stream.Write(bytes, 0, bytes.Length);
        }
    }
}
