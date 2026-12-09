using System.Collections.Generic;
using System.Linq;
using CSharpIosPerfMonitor;
using MoTuPerf.Desktop;
using Xunit;

namespace MoTuPerf.Desktop.Tests
{
    public sealed class CaptureReconnectTargetTests
    {
        [Fact]
        public void ComparisonDownsamplingKeepsBothSidesOfReconnectBoundary()
        {
            var points = Enumerable.Range(0, 1000).Select(i => new ComparisonChartPoint
            { TimeSec = i, Value = 60, CaptureSegmentId = i < 501 ? 1 : 2 }).ToArray();
            var compact = ComparisonChartControl.CompactForTest(points, 20);
            Assert.Contains(points[500], compact);
            Assert.Contains(points[501], compact);
        }

        private static ProcessInfo Target(string platform = "android") => new ProcessInfo
        {
            Platform = platform, DeviceUdid = "A", Pid = 42, Name = "io.game", BundleId = "io.game",
            AndroidStartTimeTicks = 100, HarmonyStartTimeTicks = 100, StartAbsTime = 100,
            HarmonyUserId = 100, HarmonyAppIndex = 0
        };

        [Theory]
        [InlineData("android")]
        [InlineData("ios")]
        [InlineData("harmony")]
        public void SamePidWithReusedInstanceMarkerNeverAutomaticallyResumes(string platform)
        {
            var original = Target(platform); var current = Target(platform);
            Assert.True(CaptureReconnectTargetResolver.SameInstance(original, current, platform));
            current.AndroidStartTimeTicks = current.HarmonyStartTimeTicks = current.StartAbsTime = 101;
            Assert.False(CaptureReconnectTargetResolver.SameInstance(original, current, platform));
            current.AndroidStartTimeTicks = current.HarmonyStartTimeTicks = current.StartAbsTime = 0;
            Assert.False(CaptureReconnectTargetResolver.SameInstance(original, current, platform));
        }

        [Fact]
        public void HarmonyScopeAndAndroidChildRoleCannotBeSubstituted()
        {
            var original = Target("harmony"); var current = Target("harmony");
            var selection = new DeviceSelection(new DeviceInfo { Udid = "A", Platform = "harmony" }, null, original);
            current.HarmonyUserId = 101;
            Assert.Empty(CaptureReconnectTargetResolver.Candidates(selection, new[] { current }));
            current.HarmonyUserId = 100; current.HarmonyAppIndex = 1;
            Assert.Empty(CaptureReconnectTargetResolver.Candidates(selection, new[] { current }));

            original = Target(); original.Name = "io.game:child";
            selection = new DeviceSelection(new DeviceInfo { Udid = "A", Platform = "android" }, null, original);
            Assert.Empty(CaptureReconnectTargetResolver.Candidates(selection, new[] { Target() }));
        }

        [Fact]
        public void WebKitOwnershipMustStillBeVerifiedForTheSameHost()
        {
            var original = Target("ios"); var current = Target("ios");
            foreach (var process in new[] { original, current })
            {
                process.Name = "com.apple.WebKit.WebContent"; process.OwnerBundleId = "io.host";
                process.OwnerPid = 10; process.OwnershipVerified = true;
            }
            var selection = new DeviceSelection(new DeviceInfo { Udid = "A", Platform = "ios" }, null, original);
            Assert.Single(CaptureReconnectTargetResolver.Candidates(selection, new[] { current }));
            current.OwnerBundleId = "io.other";
            Assert.Empty(CaptureReconnectTargetResolver.Candidates(selection, new[] { current }));
            current.OwnerBundleId = "io.host"; current.OwnershipVerified = false;
            Assert.Empty(CaptureReconnectTargetResolver.Candidates(selection, new[] { current }));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EveryMetricCurveBreaksAtAnExplicitCaptureSegmentBoundary(bool frames)
        {
            var first = new PerfSample { ElapsedSec = 1, Fps = 60, CaptureSegmentId = 1 };
            var resumed = new PerfSample { ElapsedSec = 2, Fps = 30, CaptureSegmentId = 2 };
            var cache = new ChartSeriesCache(sample => sample.Fps, double.MaxValue, frames, frames);
            cache.Add(first); cache.Add(resumed);
            Assert.Equal(2, cache.Project(0, 3, 100).Count);
            Assert.Single(cache.Discontinuities(0, 3));
        }
    }
}
