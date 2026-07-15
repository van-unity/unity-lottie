using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BabyCheese.Lottie.Editor;
using NUnit.Framework;

namespace BabyCheese.Lottie.Tests
{
    public sealed class DotLottieStateMachineContainerTests
    {
        private const string Animation =
            "{\"v\":\"5.12.1\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":32,\"h\":32,\"layers\":[]}";
        private const string Machine =
            "{\"initial\":\"idle\",\"states\":[{\"name\":\"idle\",\"type\":\"PlaybackState\",\"animation\":\"one\",\"transitions\":[]}]}";

        [Test]
        public void V2PreservesZeroOneAndMultipleDescriptorsInDeclarationOrder()
        {
            LottieContainerContent zero = LottieContainer.Read(
                ".lottie",
                CreateZip(
                    "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}]}",
                    Entry("a/one.json", Animation)));
            Assert.That(zero.StateMachines.Count, Is.Zero);
            Assert.That(zero.InitialStateMachineId, Is.Null);

            string manifest =
                "{\"version\":\"2\",\"initial\":{\"animation\":\"one\",\"stateMachine\":\"second\"}," +
                "\"animations\":[{\"id\":\"one\"}],\"stateMachines\":[" +
                "{\"id\":\"first\",\"name\":\"First Machine\"}," +
                "{\"id\":\"second\",\"name\":\"Second Machine\"}]}";
            LottieContainerContent multiple = LottieContainer.Read(
                ".lottie",
                CreateZip(
                    manifest,
                    Entry("a/one.json", Animation),
                    Entry("s/first.json", Machine),
                    Entry("s/second.json", Machine)));

            Assert.That(multiple.StateMachines.Count, Is.EqualTo(2));
            Assert.That(multiple.StateMachines[0].Id, Is.EqualTo("first"));
            Assert.That(multiple.StateMachines[0].Name, Is.EqualTo("First Machine"));
            Assert.That(multiple.StateMachines[0].Path, Is.EqualTo("s/first.json"));
            Assert.That(multiple.StateMachines[0].JsonUtf8, Is.EqualTo(Encoding.UTF8.GetBytes(Machine)));
            byte[] callerOwnedCopy = multiple.StateMachines[0].JsonUtf8;
            callerOwnedCopy[0] = 0;
            Assert.That(multiple.StateMachines[0].JsonUtf8[0], Is.EqualTo((byte)'{'));
            Assert.That(multiple.StateMachines[1].Id, Is.EqualTo("second"));
            Assert.That(multiple.InitialStateMachineId, Is.EqualTo("second"));
        }

        [Test]
        public void InitialMachineMustResolveExactly()
        {
            byte[] archive = CreateZip(
                "{\"version\":\"2\",\"initial\":{\"stateMachine\":\"Missing\"}," +
                "\"animations\":[{\"id\":\"one\"}],\"stateMachines\":[{\"id\":\"missing\"}]}",
                Entry("a/one.json", Animation),
                Entry("s/missing.json", Machine));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archive));

            StringAssert.Contains("initial state machine 'Missing'", error.Message);
            StringAssert.Contains("not declared", error.Message);
        }

        [Test]
        public void DescriptorIdsNamesAndFilesAreUniqueAndDeclared()
        {
            AssertFailure(
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}],\"stateMachines\":[" +
                "{\"id\":\"same\"},{\"id\":\"same\"}]}",
                "duplicate state-machine id",
                Entry("a/one.json", Animation),
                Entry("s/same.json", Machine));
            AssertFailure(
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}],\"stateMachines\":[" +
                "{\"id\":\"first\",\"name\":\"Same\"},{\"id\":\"second\",\"name\":\"Same\"}]}",
                "duplicate state-machine name",
                Entry("a/one.json", Animation),
                Entry("s/first.json", Machine),
                Entry("s/second.json", Machine));
            AssertFailure(
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}],\"stateMachines\":[]}",
                "undeclared state-machine entry",
                Entry("a/one.json", Animation),
                Entry("s/orphan.json", Machine));
            AssertFailure(
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}],\"stateMachines\":[{\"id\":\"missing\"}]}",
                "s/missing.json",
                Entry("a/one.json", Animation));
        }

        [Test]
        public void StateMachinePathsRejectTraversalBackslashCaseAmbiguityAndDuplicates()
        {
            string manifest =
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}]," +
                "\"stateMachines\":[{\"id\":\"machine\"}]}";
            AssertFailure(
                manifest,
                "unsafe path",
                Entry("a/one.json", Animation),
                Entry("s/machine.json", Machine),
                Entry("../escape.json", Machine));
            AssertFailure(
                manifest,
                "unsafe path",
                Entry("a/one.json", Animation),
                Entry("s/machine.json", Machine),
                Entry("s\\other.json", Machine));
            AssertFailure(
                manifest,
                "unsafe path",
                Entry("a/one.json", Animation),
                Entry("s/machine.json", Machine),
                Entry("/s/absolute.json", Machine));
            AssertFailure(
                manifest,
                "case-ambiguous",
                Entry("a/one.json", Animation),
                Entry("s/machine.json", Machine),
                Entry("S/MACHINE.JSON", Machine));
            AssertFailure(
                manifest,
                "duplicate canonical path",
                Entry("a/one.json", Animation),
                Entry("s/machine.json", Machine),
                Entry("s/machine.json", Machine));
        }

        [Test]
        public void StateMachineBytesMustBeStrictUtf8()
        {
            string manifest =
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}]," +
                "\"stateMachines\":[{\"id\":\"machine\"}]}";
            byte[] archive = CreateZip(
                manifest,
                Entry("a/one.json", Animation),
                new ZipEntry("s/machine.json", new byte[] { 0xc3, 0x28 }));

            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", archive));

            StringAssert.Contains("state machine 'machine'", error.Message);
            StringAssert.Contains("not valid UTF-8", error.Message);
        }

        [Test]
        public void StateMachineEntriesUseArchiveCompressionSafetyLimits()
        {
            string manifest =
                "{\"version\":\"2\",\"animations\":[{\"id\":\"one\"}]," +
                "\"stateMachines\":[{\"id\":\"machine\"}]}";
            byte[] repetitivePayload = Encoding.UTF8.GetBytes(
                Machine + new string(' ', 1024 * 1024));

            AssertFailure(
                manifest,
                "512:1 compression-ratio limit",
                Entry("a/one.json", Animation),
                new ZipEntry("s/machine.json", repetitivePayload));
        }

        private static void AssertFailure(
            string manifest,
            string expected,
            params ZipEntry[] entries)
        {
            FormatException error = Assert.Throws<FormatException>(() =>
                LottieContainer.Read(".lottie", CreateZip(manifest, entries)));
            StringAssert.Contains(expected, error.Message);
        }

        private static ZipEntry Entry(string path, string contents)
        {
            return new ZipEntry(path, Encoding.UTF8.GetBytes(contents));
        }

        private static byte[] CreateZip(string manifest, params ZipEntry[] entries)
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    Write(archive, "manifest.json", Encoding.UTF8.GetBytes(manifest));
                    for (var index = 0; index < entries.Length; index++)
                        Write(archive, entries[index].Path, entries[index].Bytes);
                }
                return output.ToArray();
            }
        }

        private static void Write(ZipArchive archive, string path, byte[] bytes)
        {
            ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.Optimal);
            using (Stream stream = entry.Open())
                stream.Write(bytes, 0, bytes.Length);
        }

        private readonly struct ZipEntry
        {
            internal string Path { get; }
            internal byte[] Bytes { get; }

            internal ZipEntry(string path, byte[] bytes)
            {
                Path = path;
                Bytes = bytes;
            }
        }
    }
}
