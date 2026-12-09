using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using CSharpIosPerfMonitor;
using MoTuPerf.Desktop;
using Xunit;

namespace MoTuPerf.Desktop.UiTests
{
    public sealed partial class DevicePickerInteractionTests
    {
        private sealed class ReconnectCollector : IPerfCollector
        {
            public event Action<PerfSample> SampleReady;
            public event Action<string> Message;
            public event Action<string> Failed;
            public string LastDiagnosticsLogPath => "";
            public string LastFailureReason { get; private set; } = "";
            public CaptureConfig Config;
            public bool Running;
            public Action Starting;
            public void Start(CaptureConfig config) { Starting?.Invoke(); Config = config; Running = true; }
            public void Stop(string reason) { Running = false; }
            public void Dispose() => Stop("disposed");
            public void RecordEvent(string kind, string message, string reason) { }
            public void Emit(double fps = 60) => SampleReady?.Invoke(new PerfSample
            {
                Timestamp = DateTime.Now, ElapsedSec = 0.1, HasFps = true, Fps = fps, FpsUpdated = true,
                HasFrameObservation = true, FrameCount = (int)fps, FrameObservationMs = 1000,
                HasCpu = true, CpuPercent = 20, CpuUpdated = true, HasFreshnessMetadata = true
            });
            public void Fail(string reason = "runner_exit")
            {
                Running = false;
                LastFailureReason = reason;
                Failed?.Invoke("test failure");
            }
            public void Log(string text) => Message?.Invoke(text);
        }

        private static MainWindowViewModel CaptureModel(FakeLookup lookup, List<ReconnectCollector> collectors, string platform = "android",
            Action<ReconnectCollector> configure = null)
        {
            var model = new MainWindowViewModel(lookup, () =>
            {
                var collector = new ReconnectCollector(); collectors.Add(collector); configure?.Invoke(collector); return collector;
            }, TimeSpan.FromMilliseconds(20));
            var target = Process(10, "io.first");
            target.Platform = platform;
            target.StartAbsTime = 100;
            target.HarmonyStartTimeTicks = 100;
            var device = Device("A"); device.Platform = platform;
            model.ApplySelection(new DeviceSelection(device, AppRow("io.first"), target));
            model.Metrics.Single(metric => metric.Name == "Screenshot").IsEnabled = false;
            lookup.ReadProcesses = (_, _) => Task.FromResult(new List<ProcessInfo> { target });
            return model;
        }

        [Theory]
        [InlineData("android")]
        [InlineData("ios")]
        [InlineData("harmony")]
        public Task DisconnectedSessionResumesSameInstanceWithoutClearingSamples(string platform) => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors, platform);
            int saves = 0; model.CaptureStoppedUnexpectedly += _ => saves++;
            model.ToggleCapture();
            var first = collectors.Last(); first.Emit();
            await Until(() => model.Samples.Count == 1);
            var original = model.Samples[0];
            lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            Assert.True(model.IsCapturing);
            Assert.False(model.CanUseFileActions);
            Assert.False(model.CanChangeDevice);
            Assert.False(model.CanShowAnalysisData);
            Assert.Equal("结束采集", model.CaptureLabel);
            Assert.Equal(0, saves);
            Assert.False(first.Running);
            first.Emit(1); first.Log("late output"); first.Fail();
            await Task.Delay(50);
            Assert.Single(model.Samples);
            Assert.DoesNotContain("late output", model.Status);
            lookup.Online = true;
            await Until(() => !model.IsWaitingForReconnect);
            Assert.True(model.IsCapturing);
            var resumed = collectors.Last();
            Assert.NotSame(first, resumed);
            resumed.Emit(30);
            await Until(() => model.Samples.Count == 2);
            Assert.Same(original, model.Samples[0]);
            Assert.True(model.Samples[1].ElapsedSec > original.ElapsedSec);
            Assert.NotEqual(original.CaptureSegmentId, model.Samples[1].CaptureSegmentId);
            var interruption = Assert.Single(model.BuildSessionDocument().CaptureInterruptions);
            Assert.Equal(10, interruption.ResumedPid);
            Assert.True(interruption.ResumedElapsedSec >= interruption.InterruptedElapsedSec);
            lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            model.ToggleCapture();
            lookup.Online = true;
            int count = collectors.Count;
            await Task.Delay(100);
            Assert.False(model.IsCapturing);
            Assert.Equal(count, collectors.Count);
            Assert.Equal(2, model.BuildSessionDocument().CaptureInterruptions.Count);
            Assert.True(model.CanShowAnalysisData);
        });

        [Fact]
        public Task ExplicitDisconnectCanRecoverWhenTheCableIsAlreadyReconnected() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            model.ToggleCapture();
            collectors.Last().Fail("device_disconnected");
            await Until(() => collectors.Count == 3 && !model.IsWaitingForReconnect);
            Assert.True(model.IsCapturing);
            Assert.NotNull(Assert.Single(model.BuildSessionDocument().CaptureInterruptions).ResumedAt);
        });

        [Fact]
        public Task RunnerFailureChecksDeviceAndOnlyDisconnectEntersRecovery() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            int stopped = 0; model.CaptureStoppedUnexpectedly += _ => stopped++;
            model.ToggleCapture();
            lookup.Online = false; collectors.Last().Fail();
            await Until(() => model.IsWaitingForReconnect);
            Assert.Equal(0, stopped);
            lookup.Online = true;
            await Until(() => !model.IsWaitingForReconnect);
            collectors.Last().Fail();
            await Until(() => !model.IsCapturing);
            Assert.Equal(1, stopped);
        });

        [Fact]
        public Task UnknownProbeDoesNotDeclareDisconnectOrReconnect() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            model.ToggleCapture(); lookup.Online = null;
            await Task.Delay(100);
            Assert.True(model.IsCapturing); Assert.False(model.IsWaitingForReconnect);
            lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            lookup.Online = null;
            int count = collectors.Count;
            await Task.Delay(100);
            Assert.True(model.IsWaitingForReconnect); Assert.Equal(count, collectors.Count);
        });

        [Fact]
        public Task RestartedProcessNeedsConfirmationAndDeclineDoesNotRepeat() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            int prompts = 0; bool accept = false;
            model.CaptureResumeConfirmationRequested += (_, _) => { prompts++; return Task.FromResult(accept); };
            model.ToggleCapture(); lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            var restarted = Process(42, "io.first"); restarted.AndroidStartTimeTicks = 200;
            lookup.ReadProcesses = (_, _) => Task.FromResult(new List<ProcessInfo> { restarted });
            lookup.Online = true;
            await Until(() => prompts == 1);
            await Task.Delay(100);
            Assert.True(model.IsWaitingForReconnect); Assert.Equal(1, prompts);
            accept = true; model.RetryCaptureReconnect();
            await Until(() => !model.IsWaitingForReconnect);
            Assert.Equal(2, prompts);
            Assert.Equal(42, collectors.Last().Config.TargetPid);
            Assert.Equal(200, collectors.Last().Config.TargetAndroidStartTimeTicks);
            Assert.Equal(42, model.CurrentSelection.Process.Pid);
            Assert.Equal(42, model.BuildSessionDocument().CaptureInterruptions[0].ResumedPid);
        });

        [Fact]
        public Task LateConfirmationAndProcessQueryCannotResumeStoppedOrNewCapture() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            var response = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken confirmToken = default;
            model.CaptureResumeConfirmationRequested += (_, token) => { confirmToken = token; return response.Task; };
            model.ToggleCapture(); lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            lookup.ReadProcesses = (_, _) => Task.FromResult(new List<ProcessInfo> { Process(42, "io.first") });
            lookup.Online = true;
            await Until(() => confirmToken.CanBeCanceled);
            model.ToggleCapture();
            Assert.True(confirmToken.IsCancellationRequested);
            model.ToggleCapture(); int count = collectors.Count;
            response.SetResult(true);
            await Task.Delay(100);
            Assert.True(model.IsCapturing); Assert.Equal(count, collectors.Count);
            Assert.Equal(10, collectors.Last().Config.TargetPid);
        });

        [Fact]
        public Task MissingAmbiguousAndDifferentDeviceTargetsRemainWaiting() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            int prompts = 0;
            model.CaptureResumeConfirmationRequested += (_, _) => { prompts++; return Task.FromResult(true); };
            model.ToggleCapture(); lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            foreach (var processes in new[]
            {
                new List<ProcessInfo>(),
                new List<ProcessInfo> { Process(11, "net.second") },
                new List<ProcessInfo> { Process(10, "io.first", "B") },
                new List<ProcessInfo> { Process(41, "io.first"), Process(42, "io.first") }
            })
            {
                lookup.ReadProcesses = (_, _) => Task.FromResult(processes);
                lookup.Online = true;
                await Task.Delay(70);
                Assert.True(model.IsWaitingForReconnect);
            }
            Assert.Equal(0, prompts);
        });

        [Fact]
        public Task RealResumeDialogAcceptsOnlyTheRevalidatedProcess() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            var window = new MainWindow(model);
            try
            {
                window.Show(); model.ToggleCapture(); lookup.Online = false;
                await Until(() => model.IsWaitingForReconnect);
                lookup.ReadProcesses = (_, _) => Task.FromResult(new List<ProcessInfo> { Process(42, "io.first") });
                lookup.Online = true;
                await Until(() => window.OwnedWindows.OfType<ConfirmDialogWindow>().Any());
                var dialog = window.OwnedWindows.OfType<ConfirmDialogWindow>().Single();
                Assert.Contains("当前 PID：42", dialog.FindControl<TextBlock>("MessageText").Text);
                dialog.FindControl<Button>("AcceptButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(() => !model.IsWaitingForReconnect);
                Assert.Equal(42, collectors.Last().Config.TargetPid);
            }
            finally { model.StopCapture("test complete"); window.Close(); }
        });

        [Fact]
        public Task FailedResumeLaunchRetriesWithoutDiscardingTheSession() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            int attempts = 0;
            using var model = CaptureModel(lookup, collectors, configure: collector => collector.Starting = () =>
            { if (++attempts == 2) throw new IOException("temporary transport failure"); });
            model.ToggleCapture(); collectors.Last().Emit();
            await Until(() => model.Samples.Count == 1);
            lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            lookup.Online = true;
            await Until(() => attempts == 3);
            Assert.False(model.IsWaitingForReconnect);
            Assert.Single(model.Samples);
            Assert.Single(model.BuildSessionDocument().CaptureInterruptions);
            Assert.False(collectors[2].Running);
        });

        [Fact]
        public Task StoppingCancelsAnInflightProcessQueryEvenIfItIgnoresCancellation() => OnUi(async () =>
        {
            var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
            using var model = CaptureModel(lookup, collectors);
            model.ToggleCapture(); lookup.Online = false;
            await Until(() => model.IsWaitingForReconnect);
            var pending = new TaskCompletionSource<List<ProcessInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool queried = false;
            lookup.ReadProcesses = (_, _) => { queried = true; return pending.Task; };
            lookup.Online = true;
            await Until(() => queried);
            model.ToggleCapture(); int count = collectors.Count;
            pending.SetResult(new List<ProcessInfo> { Process(10, "io.first") });
            await Task.Delay(70);
            Assert.False(model.IsCapturing); Assert.Equal(count, collectors.Count);
        });

        [Fact]
        public Task WaitingBannerFitsMinimumWindowInEveryTheme() => OnUi(async () =>
        {
            string output = Environment.GetEnvironmentVariable("MOTUPERF_TEST_ARTIFACTS")
                ?? Path.Combine(ScreenshotDirectory(), "capture-reconnect");
            Directory.CreateDirectory(output);
            foreach (string theme in new[] { "dark", "light", "retro-sage" })
            {
                AppThemeManager.Apply(Avalonia.Application.Current, theme, false);
                var lookup = new FakeLookup(); var collectors = new List<ReconnectCollector>();
                using var model = CaptureModel(lookup, collectors);
                var window = new MainWindow(model) { Width = 1180, Height = 760 };
                try
                {
                    window.Show(); model.ToggleCapture(); lookup.Online = false;
                    await Until(() => model.IsWaitingForReconnect);
                    window.UpdateLayout();
                    var banner = window.FindControl<Border>("ReconnectBanner");
                    Assert.True(banner.IsVisible);
                    Assert.True(banner.Bounds.Height >= 50);
                    Assert.True(banner.Bounds.Width <= window.ClientSize.Width);
                    Assert.False(window.FindControl<Button>("CurveAnalysisButton").IsEnabled);
                    Assert.True(window.FindControl<Button>("CaptureButton").IsEnabled);
                    using var bitmap = window.CaptureRenderedFrame();
                    Assert.NotNull(bitmap);
                    bitmap.Save(Path.Combine(output, "reconnect-" + theme + ".png"), PngBitmapEncoderOptions.Default);
                    window.FindControl<Button>("RetryCaptureReconnectButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                finally { model.StopCapture("test complete"); window.Close(); }
            }
        });
    }
}
