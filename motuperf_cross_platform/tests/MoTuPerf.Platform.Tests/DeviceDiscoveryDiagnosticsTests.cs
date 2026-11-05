using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSharpIosPerfMonitor;
using Xunit;

namespace MoTuPerf.Platform.Tests
{
    public sealed class ConnectedEmulatorAliasFactAttribute : FactAttribute
    {
        public ConnectedEmulatorAliasFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("MOTUPERF_TEST_EMULATOR_ALIAS") != "1")
                Skip = "Requires explicitly selected connected emulator aliases.";
        }
    }

    public sealed class DeviceDiscoveryDiagnosticsTests
    {
        [ConnectedEmulatorAliasFact]
        public async Task ConnectedEmulatorAliasesAppearOnlyOnce()
        {
            var report = await new AndroidLookupService().DiscoverDevicesAsync(CancellationToken.None, includeDetails: false);
            Assert.Contains(report.Devices, device => device.Udid == "emulator-5554");
            Assert.DoesNotContain(report.Devices, device => device.Udid == "127.0.0.1:5555");
        }

        [Theory]
        [InlineData("emulator-5554", "127.0.0.1:5555", true)]
        [InlineData("emulator-5554", "localhost:5555", true)]
        [InlineData("emulator-5554", "192.168.1.2:5555", false)]
        [InlineData("emulator-5554", "127.0.0.1:5557", false)]
        [InlineData("emulator-5555", "127.0.0.1:5556", false)]
        public void EmulatorDuplicateCandidatesRequireMatchingLocalPort(string emulator, string endpoint, bool expected)
        {
            Assert.Equal(expected, AndroidLookupService.IsMatchingLocalEmulatorTransport(emulator, endpoint));
        }

        [Theory]
        [InlineData("serial\nid123\n", "serial\nid123\n", true)]
        [InlineData("serial\nid123\n", "serial\nid456\n", false)]
        [InlineData("unknown\nid123\n", "unknown\nid123\n", false)]
        [InlineData("\nid123\n", "\nid123\n", false)]
        public void EmulatorDuplicateCandidatesRequireTwoValidMatchingIdentifiers(string a, string b, bool expected)
        {
            Assert.Equal(expected, AndroidLookupService.SameEmulatorIdentity(a, b));
        }

        [Fact]
        public void AndroidEmulatorsAreSelectableAndNetworkDevicesAreNotMisclassified()
        {
            var report = AndroidLookupService.ParseDiscovery(new ProcessResult(0,
                "List of devices attached\nemulator-5554 device product:sdk model:Pixel_8\n127.0.0.1:5555 device model:Phone\nserial123 device model:Phone\nemulator-5556 offline\n", ""));
            Assert.Equal(3, report.Devices.Count);
            Assert.Equal("ADB 模拟器", report.Devices[0].ConnType);
            Assert.Contains("模拟器", report.Devices[0].PickerLabel);
            Assert.Contains("emulator-5554", report.Devices[0].PickerLabel);
            Assert.Equal("ADB", report.Devices[1].ConnType);
            Assert.Equal("ADB", report.Devices[2].ConnType);
            Assert.Contains("离线", report.Diagnostic);
        }

        [Fact]
        public void AndroidMixedStatesRetainOnlineDevicesAndExplainBlockedDevices()
        {
            PlatformDeviceDiscovery report = AndroidLookupService.ParseDiscovery(new ProcessResult(0,
                "List of devices attached\nonline123 device product:test model:Pixel_8\nlocked123 unauthorized\nlost123 offline\n", ""));
            Assert.Equal("online123", Assert.Single(report.Devices).Udid);
            Assert.Contains("未授权", report.Diagnostic);
            Assert.Contains("离线", report.Diagnostic);
            Assert.DoesNotContain("locked123", report.Diagnostic);
        }

        [Theory]
        [InlineData("", "未发现")]
        [InlineData("abc unauthorized", "未授权")]
        [InlineData("abc offline", "离线")]
        [InlineData("abc recovery", "不可采集")]
        [InlineData("abc no permissions", "权限")]
        public void AndroidBlockedStatesAreNotReportedAsUsableDevices(string text, string expected)
        {
            PlatformDeviceDiscovery result = AndroidLookupService.ParseDiscovery(new ProcessResult(0, "List of devices attached\n" + text, ""));
            Assert.Empty(result.Devices);
            Assert.Contains(expected, result.Diagnostic);
        }

        [Fact]
        public void DiscoveryFailuresDistinguishTimeoutRuntimeAndAdbExit()
        {
            Assert.Contains("超时", AndroidLookupService.DescribeDiscoveryException(new TimeoutException()));
            Assert.Contains("运行组件", AndroidLookupService.DescribeDiscoveryException(new FileNotFoundException()));
            Assert.Contains("超时", RuntimeTools.DescribeIosException(new TimeoutException()));
            PlatformDeviceDiscovery result = AndroidLookupService.ParseDiscovery(new ProcessResult(1, "", "server failed token=secret"));
            Assert.Contains("退出码 1", result.Diagnostic);
            Assert.DoesNotContain("secret", result.Diagnostic);
        }

        [Theory]
        [InlineData("InvalidHostID", "信任")]
        [InlineData("password protected", "锁定")]
        [InlineData("Developer mode is disabled", "开发者模式")]
        [InlineData("socket timed out", "超时")]
        [InlineData("No module named pymobiledevice3", "组件不完整")]
        public void IosFailuresProvideActionableGuidance(string error, string expected)
        {
            Assert.Contains(expected, RuntimeTools.DescribeIosFailure(new ProcessResult(1, "", error)));
        }
    }
}
