using System;
using System.IO;
using System.IO.Compression;
using CSharpIosPerfMonitor;
using Xunit;

namespace MoTuPerf.Core.Tests
{
    public sealed class SessionArchiveServiceTests
    {
        [Fact]
        public void ReconnectRecordsAndSampleSegmentsSurviveArchiveAndRejectInvalidTimes()
        {
            string root = Directory.CreateTempSubdirectory("motuperf-reconnect-").FullName;
            try
            {
                var document = new SessionDocument { Format = "motuperf-session", Version = 5 };
                document.Samples.Add(new PerfSample { ElapsedSec = 1, CaptureSegmentId = 1 });
                document.Samples.Add(new PerfSample { ElapsedSec = 20, CaptureSegmentId = 2 });
                document.CaptureInterruptions.Add(new CaptureInterruption
                {
                    InterruptedAt = new DateTime(2026, 12, 9, 10, 0, 0), InterruptedElapsedSec = 2,
                    ResumedAt = new DateTime(2026, 12, 9, 10, 0, 17), ResumedElapsedSec = 19,
                    PreviousPid = 42, ResumedPid = 43, Reason = "device_disconnected"
                });
                string path = Path.Combine(root, "reconnect.motuperf");
                SessionArchiveService.Save(path, document);
                var loaded = SessionArchiveService.Load(path, Path.Combine(root, "loaded"));
                Assert.Equal(2, loaded.Samples[1].CaptureSegmentId);
                var interruption = Assert.Single(loaded.CaptureInterruptions);
                Assert.Equal(19, interruption.ResumedElapsedSec);
                Assert.Equal(43, interruption.ResumedPid);
                interruption.ResumedElapsedSec = 1;
                Assert.Throws<InvalidDataException>(() => SessionArchiveService.Save(path, loaded));
                Assert.Equal(19, SessionArchiveService.Load(path, Path.Combine(root, "again")).CaptureInterruptions[0].ResumedElapsedSec);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void OptionalRawFramesRoundTripAndInvalidFramesCannotReplaceSavedArchive()
        {
            string root = Directory.CreateTempSubdirectory("motuperf-raw-frames-").FullName;
            try
            {
                var document = new SessionDocument { Format = "motuperf-session", Version = 5 };
                document.Samples.Add(FrameTimeStatisticsTests.Window(20, 10, 30));
                document.Samples.Add(new PerfSample { HasCpu = true, CpuUpdated = true, CpuPercent = 20 });
                string path = Path.Combine(root, "frames.motuperf");
                SessionArchiveService.Save(path, document);
                byte[] original = File.ReadAllBytes(path);
                var loaded = SessionArchiveService.Load(path, Path.Combine(root, "loaded"));
                Assert.Equal(new[] { 20.0, 10, 30 }, loaded.Samples[0].FrameIntervalsMs);
                Assert.Null(loaded.Samples[1].FrameIntervalsMs);
                document.Samples[0].FrameIntervalsMs[0] = -20;
                Assert.Throws<InvalidDataException>(() => SessionArchiveService.Save(path, document));
                Assert.Equal(original, File.ReadAllBytes(path));

                string malformed = Path.Combine(root, "bad.motuperf");
                using (ZipArchive archive = ZipFile.Open(malformed, ZipArchiveMode.Create))
                using (var writer = new StreamWriter(archive.CreateEntry("session.json").Open()))
                    writer.Write(System.Text.Json.JsonSerializer.Serialize(document));
                Assert.Throws<InvalidDataException>(() => SessionArchiveService.Load(malformed, Path.Combine(root, "bad")));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void HarmonySessionRoundTripPreservesIdentitySourcesAndMissingFrames()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-harmony-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var document = new SessionDocument
                {
                    Format = "motuperf-session", Version = 5,
                    Device = new DeviceInfo { Platform = "harmony", Udid = "harmony-serial", Name = "Harmony test", ProductVersion = "6" },
                    App = new AppInfo { Platform = "harmony", BundleId = "com.example.game", Name = "Game" },
                    SelectedBundleId = "com.example.game",
                    Process = new ProcessInfo { Platform = "harmony", Pid = 42, Name = "com.example.game", BundleId = "com.example.game", HarmonyUserId = 100, HarmonyAppIndex = 2, HarmonyStartTimeTicks = 100 }
                };
                document.Samples.Add(new PerfSample
                {
                    ElapsedSec = 1, TargetPid = 42, HasFreshnessMetadata = true,
                    HasCpu = true, CpuUpdated = true, CpuPercent = 150, CpuSource = "hdc-proc-stat",
                    HasCpuNormalized = true, CpuNormalizedUpdated = true, CpuNormalizedPercent = 75,
                    HasMemory = true, MemoryUpdated = true, MemoryMb = 8, MemoryMetric = "pss", MemorySource = "hdc-hidumper-mem"
                });
                string image = Path.Combine(root, "screen.png");
                File.WriteAllBytes(image, new byte[] { 1, 2, 3, 4 });
                document.Screenshots.Add(new SessionScreenshot { ElapsedSec = 1, OriginalPath = image, ArchivePath = "screenshots/screen.png" });
                string archive = Path.Combine(root, "test.motuperf");
                SessionArchiveService.Save(archive, document);
                var loaded = SessionArchiveService.Load(archive, Path.Combine(root, "opened"));
                Assert.Equal("harmony", loaded.Device.Platform);
                Assert.Equal("harmony-serial", loaded.Device.Udid);
                Assert.Equal(100, loaded.Process.HarmonyUserId);
                Assert.Equal(2, loaded.Process.HarmonyAppIndex);
                Assert.Equal(100, loaded.Process.HarmonyStartTimeTicks);
                Assert.Equal(150, loaded.Samples[0].CpuPercent);
                Assert.Equal("hdc-hidumper-mem", loaded.Samples[0].MemorySource);
                Assert.False(loaded.Samples[0].HasFps);
                Assert.False(loaded.Samples[0].HasFrameTime);
                Assert.False(loaded.Samples[0].HasJank);
                Assert.False(loaded.Samples[0].HasThermalState);
                Assert.True(File.Exists(loaded.Screenshots[0].OriginalPath));
                string csv = CsvExportService.Build(loaded);
                Assert.Contains("HarmonyOS 6", csv);
                Assert.Contains("hdc-proc-stat", csv);
                Assert.Contains("hdc-hidumper-mem", csv);
                Assert.Contains("HarmonyOS,harmony-serial,com.example.game,100,2,100,42", csv);
                Assert.DoesNotContain("Footprint", csv);
            }
            finally { Directory.Delete(root, true); }
        }

        [Theory]
        [InlineData("")]
        [InlineData("screenshots/missing.png")]
        public void ExternalManifestCannotReadLocalFilesOnResave(string reference)
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string local = Path.Combine(root, "private.png");
                File.WriteAllText(local, "private bytes");
                string archive = Path.Combine(root, "external.motuperf");
                using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                using (StreamWriter writer = new StreamWriter(zip.CreateEntry("session.json").Open()))
                    writer.Write(System.Text.Json.JsonSerializer.Serialize(new { Version = 5, Screenshots = new[] { new { OriginalPath = local, ArchivePath = reference } } }));
                if (reference.Length > 0)
                    Assert.Throws<InvalidDataException>(() => SessionArchiveService.Load(archive, Path.Combine(root, "opened")));
                else
                {
                    SessionDocument loaded = SessionArchiveService.Load(archive, Path.Combine(root, "opened"));
                    Assert.Equal("", loaded.Screenshots[0].OriginalPath);
                    Assert.Throws<InvalidDataException>(() => SessionArchiveService.Save(Path.Combine(root, "resaved.motuperf"), loaded));
                }
                Assert.Equal("private bytes", File.ReadAllText(local));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void MissingScreenshotDoesNotReplaceExistingArchiveOrLeaveTemporaryFile()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string archive = Path.Combine(root, "saved.motuperf");
                File.WriteAllText(archive, "existing archive");
                SessionDocument document = new SessionDocument();
                document.Screenshots.Add(new SessionScreenshot { OriginalPath = Path.Combine(root, "missing.png"), ArchivePath = "screenshots/missing.png" });
                Assert.Throws<InvalidDataException>(() => SessionArchiveService.Save(archive, document));
                Assert.Equal("existing archive", File.ReadAllText(archive));
                Assert.Single(Directory.GetFiles(root));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void SessionRoundTripPreservesSamplesAndScreenshot()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string screenshot = Path.Combine(root, "screen.png");
                File.WriteAllBytes(screenshot, new byte[] { 1, 2, 3, 4 });
                string archive = Path.Combine(root, "roundtrip.motuperf");
                SessionDocument document = new SessionDocument { Format = "motuperf-session", Version = 5, FollowLatest = false, ViewStartTime = 1.5, ViewEndTime = 4.5 };
                document.Samples.Add(new PerfSample { ElapsedSec = 3, HasFps = true, Fps = 59 });
                document.Screenshots.Add(new SessionScreenshot
                {
                    ElapsedSec = 3,
                    OriginalPath = screenshot,
                    ArchivePath = "screenshots/00000-screen.png",
                    Orientation = ScreenshotOrientation.LandscapeHomeToLeft
                });

                SessionArchiveService.Save(archive, document);
                using (ZipArchive zip = ZipFile.OpenRead(archive))
                using (StreamReader reader = new StreamReader(zip.GetEntry("session.json").Open()))
                    Assert.DoesNotContain("OriginalPath", reader.ReadToEnd());
                SessionDocument loaded = SessionArchiveService.Load(archive, Path.Combine(root, "opened"));

                Assert.Single(loaded.Samples);
                Assert.Equal(59, loaded.Samples[0].Fps);
                Assert.False(loaded.FollowLatest);
                Assert.Equal(1.5, loaded.ViewStartTime);
                Assert.Equal(4.5, loaded.ViewEndTime);
                Assert.Single(loaded.Screenshots);
                Assert.Equal(ScreenshotOrientation.LandscapeHomeToLeft, loaded.Screenshots[0].Orientation);
                Assert.True(File.Exists(loaded.Screenshots[0].OriginalPath));
                Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(loaded.Screenshots[0].OriginalPath));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void OlderSessionWithoutScreenshotOrientationDefaultsToUnknown()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string archive = Path.Combine(root, "legacy.motuperf");
                using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                using (StreamWriter writer = new StreamWriter(zip.CreateEntry("session.json").Open()))
                {
                    writer.Write("{\"Format\":\"motuperf-session\",\"Version\":5,\"Screenshots\":[{\"ElapsedSec\":3}]}" );
                }

                SessionDocument loaded = SessionArchiveService.Load(archive, Path.Combine(root, "opened"));

                Assert.Single(loaded.Screenshots);
                Assert.Equal(ScreenshotOrientation.Unknown, loaded.Screenshots[0].Orientation);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void RejectsUnsupportedFutureSessionVersion()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string archive = Path.Combine(root, "future.motuperf");
                using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                using (StreamWriter writer = new StreamWriter(zip.CreateEntry("session.json").Open())) writer.Write("{\"Format\":\"motuperf-session\",\"Version\":99}");
                Assert.Throws<InvalidDataException>(delegate { SessionArchiveService.Load(archive, Path.Combine(root, "opened")); });
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void RejectsDuplicateScreenshotArchiveNames()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string screenshot = Path.Combine(root, "screen.png");
                File.WriteAllBytes(screenshot, new byte[] { 1, 2, 3 });
                SessionDocument document = new SessionDocument { Format = "motuperf-session", Version = 5 };
                document.Screenshots.Add(new SessionScreenshot { OriginalPath = screenshot, ArchivePath = "screenshots/same.png" });
                document.Screenshots.Add(new SessionScreenshot { OriginalPath = screenshot, ArchivePath = "same.png" });

                Assert.Throws<InvalidDataException>(delegate { SessionArchiveService.Save(Path.Combine(root, "duplicate.motuperf"), document); });
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void RemovesExtractedScreenshotsWhenLoadingFailsAfterExtraction()
        {
            string root = Path.Combine(Path.GetTempPath(), "motuperf-session-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string extraction = Path.Combine(root, "opened");
            try
            {
                string archive = Path.Combine(root, "broken.motuperf");
                using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                {
                    using (StreamWriter writer = new StreamWriter(zip.CreateEntry("session.json").Open()))
                    {
                        writer.Write("{\"Format\":\"motuperf-session\",\"Version\":5,\"Screenshots\":[{\"ArchivePath\":\"screenshots/first.png\"},{\"ArchivePath\":\"screenshots/\"}]}");
                    }
                    using (Stream stream = zip.CreateEntry("screenshots/first.png").Open()) stream.WriteByte(7);
                }

                Assert.Throws<InvalidDataException>(delegate { SessionArchiveService.Load(archive, extraction); });
                Assert.True(!Directory.Exists(extraction) || Directory.GetFiles(extraction).Length == 0);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
