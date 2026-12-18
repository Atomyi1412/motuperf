using CSharpIosPerfMonitor;
using Xunit;

namespace MoTuPerf.Platform.Tests
{
    public sealed class IosProcessDiagnosticsTests
    {
        [Theory]
        [InlineData("phone", "15.8.8", true)]
        [InlineData("phone", "16.7", true)]
        [InlineData("phone", "17.0", false)]
        [InlineData("phone", "27.0", false)]
        [InlineData("phone", null, false)]
        [InlineData("", "15.8.8", false)]
        public void LegacyStatesRequireAKnownOlderDevice(string udid, string version, bool expected)
        {
            Assert.Equal(expected, IosLookupService.UsesLegacyProcessSnapshot(udid, version));
        }

        [Fact]
        public void LegacySnapshotSupportsForegroundAndPlainPsFallbackDoesNotGuess()
        {
            var rows = IosLookupService.ParseTideviceProcesses("""
                [
                  {"pid":42,"name":"Game","bundle_id":"test.game","display_name":"游戏","applicationState":"Running","foregroundApplication":true},
                  {"pid":43,"name":"Other","bundle_id":"test.other","display_name":"其他"}
                ]
                """);
            Assert.Equal(2, rows.Count);
            Assert.Equal("test.game", rows[0].BundleId);
            Assert.Equal("游戏", rows[0].DisplayName);
            Assert.Equal("Running", rows[0].ApplicationState);
            Assert.True(rows[0].ForegroundApplication);
            Assert.Equal("主进程", rows[0].PickerRole);
            Assert.True(rows[0].Recommended);
            Assert.False(rows[1].ForegroundApplication);
            Assert.False(rows[1].Recommended);
        }

        [Fact]
        public void PythonTracebackUsesTheFinalExceptionInsteadOfTheTracebackHeader()
        {
            string message = IosLookupService.DescribeProcessListFailure(new ProcessResult(
                1,
                "",
                "Traceback (most recent call last):\n  File \"ios_process_list.py\", line 88, in emit_processes\n    await device_info.proclist()\nRuntimeError: process parser exploded"));

            Assert.Contains("process parser exploded", message);
            Assert.DoesNotContain("Traceback (most recent call last)", message);
        }

        [Theory]
        [InlineData("Developer mode is disabled", "开发者模式")]
        [InlineData("InvalidHostID: device is locked", "信任")]
        [InlineData("UserspaceRsdTunnel connection refused", "开发者隧道")]
        [InlineData("No module named pymobiledevice3", "运行组件不完整")]
        public void KnownModernIosFailuresProvideActionableGuidance(string error, string expected)
        {
            string message = IosLookupService.DescribeProcessListFailure(new ProcessResult(1, "", error));

            Assert.Contains(expected, message);
        }

        [Fact]
        public void ModernAndFallbackFailuresAreBothKeptForDiagnosis()
        {
            string message = IosLookupService.CombineProcessListFailures(
                "iOS 开发者隧道建立失败。",
                "备用进程通道返回了空结果。");

            Assert.Contains("开发者隧道", message);
            Assert.Contains("备用通道", message);
            Assert.Contains("空结果", message);
        }
    }
}
