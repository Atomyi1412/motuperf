using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CSharpIosPerfMonitor
{
    public static class DevicePlatformNames
    {
        public static bool IsHarmony(string platform)
        {
            return string.Equals(platform, "harmony", StringComparison.OrdinalIgnoreCase)
                || string.Equals(platform, "openharmony", StringComparison.OrdinalIgnoreCase)
                || string.Equals(platform, "harmonyos", StringComparison.OrdinalIgnoreCase);
        }

        public static string DisplayName(string platform)
        {
            if (IsHarmony(platform)) return "鸿蒙";
            if (string.Equals(platform, "android", StringComparison.OrdinalIgnoreCase)) return "Android";
            if (string.Equals(platform, "ios", StringComparison.OrdinalIgnoreCase)) return "iOS";
            return string.IsNullOrWhiteSpace(platform) ? "设备" : platform;
        }
    }

    public sealed class PlatformDeviceDiscovery
    {
        public PlatformDeviceDiscovery()
        {
            Devices = new List<DeviceInfo>();
            Diagnostic = "";
            AppleDriverMissing = false;
            AppleDriverActionAvailable = false;
        }

        public List<DeviceInfo> Devices { get; set; }
        public string Diagnostic { get; set; }
        public bool AppleDriverMissing { get; set; }
        public bool AppleDriverActionAvailable { get; set; }
    }

    public sealed class DeviceDiscoveryReport
    {
        public DeviceDiscoveryReport()
        {
            Devices = new List<DeviceInfo>();
            IosDiagnostic = "";
            AndroidDiagnostic = "";
            HarmonyDiagnostic = "";
            AppleDriverMissing = false;
            AppleDriverActionAvailable = false;
        }

        public List<DeviceInfo> Devices { get; set; }
        public string IosDiagnostic { get; set; }
        public string AndroidDiagnostic { get; set; }
        public string HarmonyDiagnostic { get; set; }
        public bool AppleDriverMissing { get; set; }
        public bool AppleDriverActionAvailable { get; set; }

        public string StatusMessage
        {
            get
            {
                if (Devices.Count > 0) return "已检测到设备：" + Devices.Count;
                return "未检测到设备，请连接设备、检查授权后刷新。";
            }
        }
    }

    public sealed class DeviceInfo
    {
        public DeviceInfo()
        {
            Udid = "";
            Name = "";
            MarketName = "";
            Brand = "";
            ProductVersion = "";
            ConnType = "";
            CpuInfo = "";
            GpuInfo = "";
            Resolution = "";
            Platform = "ios";
        }

        public string Udid { get; set; }
        public string Name { get; set; }
        public string MarketName { get; set; }
        public string Brand { get; set; }
        public string ProductVersion { get; set; }
        public string ConnType { get; set; }
        public string CpuInfo { get; set; }
        public string GpuInfo { get; set; }
        public string Resolution { get; set; }
        public string Platform { get; set; }
        public bool Recommended { get; set; }

        public string PickerLabel
        {
            get
            {
                string name = FirstNonEmpty(MarketName, Name, PlatformTitle(Platform) + " 设备");
                return string.Equals(ConnType, "ADB 模拟器", StringComparison.Ordinal) ? name + "（模拟器 · " + Udid + "）" : name;
            }
        }

        public override string ToString()
        {
            string platform = string.IsNullOrWhiteSpace(Platform) ? "ios" : Platform.ToLowerInvariant();
            string title = PlatformTitle(platform);
            string name = FirstNonEmpty(MarketName, Name, title + " 设备");
            string suffix = Udid.Length > 6 ? Udid.Substring(Udid.Length - 6) : Udid;
            string mark = Recommended ? "推荐 - " : "";
            return string.Format("{0}{1} - {2} {3} - {4} - {5}", mark, name, title, ProductVersion, FirstNonEmpty(ConnType, "USB"), suffix);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
            return "";
        }

        private static string PlatformTitle(string platform)
        {
            return DevicePlatformNames.DisplayName(platform);
        }
    }

    public sealed class HarmonyLaunchEntryInfo
    {
        public HarmonyLaunchEntryInfo()
        {
            Module = "";
            Ability = "";
            IsUiEntry = true;
            HarmonyUserId = -1;
            HarmonyAppIndex = -1;
        }

        public string Module { get; set; }
        public string Ability { get; set; }
        /// <summary>
        /// True when the entry is a user-facing UI/entry Ability. Service,
        /// Form, DataShare, Worker and Extension entries remain available as
        /// real device launch candidates, but are still labeled as non-UI
        /// provenance and are not presented as a UI entry point.
        /// </summary>
        public bool IsUiEntry { get; set; }
        /// <summary>
        /// Harmony profile that supplied this entry. -1 means the entry came
        /// from an unscoped record and may be tried for any selected profile.
        /// </summary>
        public int HarmonyUserId { get; set; }
        /// <summary>
        /// Harmony application clone/index that supplied this entry. -1 means
        /// the device did not expose an appIndex value.
        /// </summary>
        public int HarmonyAppIndex { get; set; }
    }

    public sealed class AppInfo
    {
        public AppInfo()
        {
            BundleId = "";
            Name = "";
            Version = "";
            Reason = "";
            Platform = "";
            IconKey = "";
            IconPath = "";
            ApkPath = "";
            ProcessName = "";
            InstallSource = "";
            HarmonyUserId = -1;
            HarmonyAppIndex = -1;
            HarmonyUserIds = new List<int>();
            HarmonyLaunchEntries = new List<HarmonyLaunchEntryInfo>();
        }

        public string BundleId { get; set; }
        public string Name { get; set; }
        public string Version { get; set; }
        public string Platform { get; set; }
        public bool Recommended { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string PickerBadge => Recommended ? "当前前台" : BundleId == "com.tencent.mm" || BundleId == "com.tencent.xin" ? "常用宿主" : "";
        public string Reason { get; set; }
        public string IconKey { get; set; }
        public string IconPath { get; set; }
        public string ApkPath { get; set; }
        /// <summary>
        /// PID-backed Harmony targets may be visible only through the process
        /// list and therefore have no trustworthy Bundle ID. Keep the real
        /// process identity so the picker can still select it without
        /// inventing a package name.
        /// </summary>
        public int ProcessPid { get; set; }
        public string ProcessName { get; set; }
        /// <summary>
        /// The concrete Harmony profile represented by this picker row. A
        /// bundle can be installed in more than one profile, so the selected
        /// profile must survive launch and session persistence separately
        /// from the evidence list below.
        /// </summary>
        public int HarmonyUserId { get; set; }
        /// <summary>
        /// Concrete Harmony application index represented by this row. -1 is
        /// an explicit unknown value and is never treated as the main app.
        /// </summary>
        public int HarmonyAppIndex { get; set; }
        /// <summary>
        /// User profiles in which HDC reported this Harmony bundle. The list
        /// is optional so old session files remain compatible.
        /// </summary>
        public List<int> HarmonyUserIds { get; set; }
        /// <summary>
        /// Real Harmony Ability entry points discovered with the application.
        /// Keeping them with the app avoids requiring a second Bundle Manager
        /// lookup on systems that only expose the aggregate inventory command.
        /// </summary>
        public List<HarmonyLaunchEntryInfo> HarmonyLaunchEntries { get; set; }
        /// <summary>
        /// The picker only shows the numeric Harmony profile when the same
        /// Bundle is present in more than one profile. The identity remains
        /// stored in HarmonyUserId and is never relaxed by this presentation
        /// flag.
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool ShowHarmonyUserScope { get; set; }
        public bool IsRunning { get; set; }
        public bool IsProcessOnly { get; set; }
        public bool HasLaunchEntry { get; set; }
        /// <summary>
        /// Installation evidence reported by Harmony Bundle Manager. These
        /// fields are optional because compatibility package inventories and
        /// older session files may not expose them.
        /// </summary>
        public bool IsSystemApp { get; set; }
        public bool IsPreInstallApp { get; set; }
        public string InstallSource { get; set; }
        /// <summary>
        /// True when the inventory explicitly contained only non-UI
        /// Service/Form/DataShare/WorkScheduler/Extension entries. Those
        /// entries are still tried verbatim by the device; this flag only
        /// preserves the distinction from a user-facing UI entry.
        /// </summary>
        public bool HasNonUiLaunchEntry { get; set; }

        public bool CanAttemptLaunch
        {
            get
            {
                if (!DevicePlatformNames.IsHarmony(Platform)
                    || string.IsNullOrWhiteSpace(BundleId)) return false;
                // A Bundle/Ability record without a concrete profile cannot
                // safely use an unscoped start command. Keep it visible for
                // inspection, but require one unambiguous user evidence.
                if (HarmonyUserId < 0)
                {
                    HashSet<int> knownUsers = new HashSet<int>();
                    foreach (int userId in HarmonyUserIds ?? new List<int>())
                    {
                        if (userId >= 0) knownUsers.Add(userId);
                    }
                    foreach (HarmonyLaunchEntryInfo entry in HarmonyLaunchEntries ?? new List<HarmonyLaunchEntryInfo>())
                    {
                        if (entry != null && entry.HarmonyUserId >= 0) knownUsers.Add(entry.HarmonyUserId);
                    }
                    if (knownUsers.Count != 1) return false;
                }
                int effectiveUserId = HarmonyUserId;
                if (effectiveUserId < 0)
                {
                    IEnumerable<int> candidateUsers = (HarmonyUserIds ?? new List<int>())
                        .Concat((HarmonyLaunchEntries ?? new List<HarmonyLaunchEntryInfo>())
                            .Where(entry => entry != null)
                            .Select(entry => entry.HarmonyUserId));
                    foreach (int userId in candidateUsers)
                    {
                        if (userId >= 0)
                        {
                            effectiveUserId = userId;
                            break;
                        }
                    }
                }
                // Older session files do not contain HasNonUiLaunchEntry.
                // Reconstruct the real entry evidence from persisted entries
                // so a discovered Service/Form/Extension can be attempted
                // without inventing a UI Ability.
                bool hasUiEntry = false;
                bool hasNonUiEntry = false;
                bool hasStoredEntry = false;
                foreach (HarmonyLaunchEntryInfo entry in HarmonyLaunchEntries ?? new List<HarmonyLaunchEntryInfo>())
                {
                    if (entry == null) continue;
                    if (string.IsNullOrWhiteSpace(entry.Ability)) continue;
                    hasStoredEntry = true;
                    if (effectiveUserId >= 0 && entry.HarmonyUserId >= 0 && entry.HarmonyUserId != effectiveUserId)
                        continue;
                    // A clone row must never inherit the main instance's
                    // unindexed Ability. For appIndex 0 an unindexed entry
                    // remains compatible with older session files; a positive
                    // clone index requires explicit matching evidence.
                    if (HarmonyAppIndex > 0 && entry.HarmonyAppIndex != HarmonyAppIndex)
                        continue;
                    if (HarmonyAppIndex == 0 && entry.HarmonyAppIndex >= 0 && entry.HarmonyAppIndex != 0)
                        continue;
                    hasUiEntry = hasUiEntry || entry.IsUiEntry;
                    hasNonUiEntry = hasNonUiEntry || !entry.IsUiEntry;
                }
                // A persisted aggregate may contain entries for several
                // Harmony profiles. Once the selected profile is concrete,
                // entries from another profile are not launch evidence for it.
                if (hasStoredEntry && !hasUiEntry && !hasNonUiEntry) return false;
                if (HarmonyAppIndex > 0 && !hasStoredEntry) return false;
                if (hasUiEntry || hasNonUiEntry) return true;
                // A running process row without a readable executable name
                // has no safe launch proof. Keep it available for direct PID
                // collection, but do not turn its Bundle evidence into an
                // inferred launch target.
                if (IsProcessOnly && ProcessPid > 0 && string.IsNullOrWhiteSpace(ProcessName)) return false;
                if (IsProcessOnly && HarmonyUserId < 0)
                {
                    // A process-derived Bundle without a concrete profile is
                    // not safe to start: an unscoped command could launch a
                    // different installation of the same Bundle. It remains
                    // selectable through its own real PID. Explicitly
                    // discovered Ability/Extension entries returned above are
                    // safe evidence and remain launch candidates.
                    HashSet<int> knownUsers = new HashSet<int>();
                    foreach (int userId in HarmonyUserIds ?? new List<int>())
                    {
                        if (userId < 0) continue;
                        knownUsers.Add(userId);
                        if (knownUsers.Count > 1) return false;
                    }
                    foreach (HarmonyLaunchEntryInfo entry in HarmonyLaunchEntries ?? new List<HarmonyLaunchEntryInfo>())
                    {
                        if (entry == null || entry.HarmonyUserId < 0) continue;
                        knownUsers.Add(entry.HarmonyUserId);
                        if (knownUsers.Count > 1) return false;
                    }
                    if (knownUsers.Count == 0) return false;
                }
                return !HasNonUiLaunchEntry;
            }
        }

        /// <summary>
        /// Harmony inventory can contain packages that are visible through a
        /// running process but have no launch metadata. Keep that distinction
        /// visible instead of implying every discovered package is launchable.
        /// </summary>
        public string LaunchAvailability
        {
            get
            {
                if (!DevicePlatformNames.IsHarmony(Platform)) return "";
                if (HarmonyUserId < 0 && !IsProcessOnly)
                    return "用户范围未知";
                if (IsProcessOnly && !CanAttemptLaunch) return "仅运行中可采集";
                if (IsProcessOnly && CanAttemptLaunch) return "可尝试启动";
                if (HasLaunchEntry) return "有启动入口";
                if (IsRunning) return "运行中，可直接选择进程";
                return "可尝试启动";
            }
        }

        public string TargetIdentifier
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(BundleId))
                {
                    if (DevicePlatformNames.IsHarmony(Platform))
                    {
                        string index = HarmonyAppIndex >= 0
                            ? " · 分身 " + HarmonyAppIndex.ToString(CultureInfo.InvariantCulture)
                            : "";
                        return BundleId + index + " · " + (HarmonyUserId >= 0
                            ? "用户 " + HarmonyUserId.ToString(CultureInfo.InvariantCulture)
                            : "用户未知");
                    }
                    return BundleId;
                }
                return ProcessPid > 0 ? "PID " + ProcessPid.ToString(CultureInfo.InvariantCulture) : "";
            }
        }

        [System.Text.Json.Serialization.JsonIgnore]
        public string PickerTargetIdentifier
        {
            get
            {
                if (!DevicePlatformNames.IsHarmony(Platform)) return TargetIdentifier;
                if (string.IsNullOrWhiteSpace(BundleId))
                    return ProcessPid > 0 ? "PID " + ProcessPid.ToString(CultureInfo.InvariantCulture) : "";
                string index = HarmonyAppIndex >= 0
                    ? " · 分身 " + HarmonyAppIndex.ToString(CultureInfo.InvariantCulture)
                    : "";
                string user = ShowHarmonyUserScope
                    ? " · " + (HarmonyUserId >= 0
                        ? "用户 " + HarmonyUserId.ToString(CultureInfo.InvariantCulture)
                        : "用户未知")
                    : "";
                return BundleId + index + user;
            }
        }

        public string ListLabel
        {
            get
            {
                string mark = Recommended ? "推荐 - " : "";
                string reason = string.IsNullOrWhiteSpace(Reason) ? "" : "  (" + Reason + ")";
                return mark + Name + reason;
            }
        }

        public override string ToString()
        {
            string mark = Recommended ? "推荐 - " : "";
            string version = string.IsNullOrWhiteSpace(Version) ? "" : " - " + Version;
            return string.Format("{0}{1} - {2}{3}", mark, FirstNonEmpty(Name, BundleId, ProcessName), TargetIdentifier, version);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
            return "";
        }
    }

    public sealed class ProcessInfo
    {
        public ProcessInfo()
        {
            Name = "";
            BundleId = "";
            DisplayName = "";
            DeviceUdid = "";
            StartedAt = "";
            OwnerName = "";
            OwnerBundleId = "";
            OwnerDisplayName = "";
            OwnershipSource = "";
            ApplicationState = "";
            ApplicationExecutablePath = "";
            Reason = "";
            Platform = "";
            IconKey = "";
            IconPath = "";
            HarmonyUserId = -1;
            HarmonyAppIndex = -1;
            HarmonyNameIsComm = false;
        }

        public int Pid { get; set; }
        public string Name { get; set; }
        public string BundleId { get; set; }
        public string DisplayName { get; set; }
        public string DeviceUdid { get; set; }
        public string StartedAt { get; set; }
        public int ResponsiblePid { get; set; }
        public long CoalitionId { get; set; }
        public long StartAbsTime { get; set; }
        public long AndroidStartTimeTicks { get; set; }
        public long HarmonyStartTimeTicks { get; set; }
        public int HarmonyUserId { get; set; }
        /// <summary>
        /// Concrete Harmony application index associated with this PID. -1
        /// means the process evidence did not expose one.
        /// </summary>
        public int HarmonyAppIndex { get; set; }
        // Linux/Harmony ps COMM is a kernel-truncated name (normally 15
        // visible bytes), not a complete executable identity.
        public bool HarmonyNameIsComm { get; set; }
        public long ProcessUniqueId { get; set; }
        public int OwnerPid { get; set; }
        public string OwnerName { get; set; }
        public string OwnerBundleId { get; set; }
        public string OwnerDisplayName { get; set; }
        public string OwnershipSource { get; set; }
        public bool OwnershipVerified { get; set; }
        public bool OwnershipAmbiguous { get; set; }
        public string ApplicationState { get; set; }
        public string ApplicationExecutablePath { get; set; }
        public bool ForegroundApplication { get; set; }
        public string Platform { get; set; }
        public bool Recommended { get; set; }
        public string Reason { get; set; }
        public string IconKey { get; set; }
        public string IconPath { get; set; }

        /// <summary>
        /// The numeric Harmony profile is only useful when identical Bundle
        /// rows from multiple profiles need to be distinguished in the picker.
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool ShowHarmonyUserScope { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string PickerGroupHeader { get; set; }

        public string PickerRole
        {
            get
            {
                if (ProcessTargetMatcher.IsIosWebKitProcessRole(Name))
                    return Name == "com.apple.WebKit.WebContent" ? "WebContent 内容进程"
                        : Name == "com.apple.WebKit.GPU" ? "WebKit GPU 进程" : "WebKit 网络进程";
                if ((Name ?? "").StartsWith("com.tencent.mm:appbrand", StringComparison.Ordinal)) return "小游戏进程";
                if (ForegroundApplication && string.Equals(Platform, "ios", StringComparison.OrdinalIgnoreCase)) return "主进程";
                if (!string.IsNullOrWhiteSpace(BundleId) && Name == BundleId) return "主进程";
                return string.IsNullOrWhiteSpace(BundleId) ? "其他进程" : "子进程";
            }
        }

        public string PickerBadge => ForegroundApplication ? "当前前台" : "";

        public string PickerDetails
        {
            get
            {
                string state = ForegroundApplication ? "前台" : "前台状态未确认";
                string owner = ProcessTargetMatcher.IsIosWebKitProcessRole(Name)
                    ? OwnershipVerified && !OwnershipAmbiguous ? "宿主已确认 · " + OwnerBundleId : "宿主未确认"
                    : "";
                return string.Join(" · ", new[] { PickerRole, state, owner, PickerSubtitle }.Where(value => !string.IsNullOrWhiteSpace(value)));
            }
        }

        public string PickerSubtitle
        {
            get
            {
                if (!DevicePlatformNames.IsHarmony(Platform)) return "";
                List<string> details = new List<string>();
                details.Add(string.IsNullOrWhiteSpace(BundleId) ? "无 Bundle" : BundleId);
                if (ShowHarmonyUserScope)
                    details.Add(HarmonyUserId >= 0
                        ? "用户 " + HarmonyUserId.ToString(CultureInfo.InvariantCulture)
                        : "用户未知");
                if (HarmonyAppIndex >= 0)
                    details.Add("分身 " + HarmonyAppIndex.ToString(CultureInfo.InvariantCulture));
                if (string.IsNullOrWhiteSpace(Name)) details.Add("进程名不可读");
                return string.Join(" · ", details);
            }
        }

        public string ListLabel
        {
            get
            {
                string mark = Recommended ? "推荐 - " : "";
                string name = string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName;
                string reason = string.IsNullOrWhiteSpace(Reason) ? "" : "  (" + Reason + ")";
                return mark + name + reason;
            }
        }

        public string PickerName
        {
            get
            {
                string name = string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName;
                if (string.IsNullOrWhiteSpace(name) && DevicePlatformNames.IsHarmony(Platform))
                    name = string.IsNullOrWhiteSpace(BundleId) ? "PID " + Pid.ToString(CultureInfo.InvariantCulture) : BundleId;
                if (!Name.StartsWith("com.apple.WebKit", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(StartedAt))
                {
                    return name;
                }
                DateTimeOffset started;
                return DateTimeOffset.TryParse(StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out started)
                    ? name + " · " + started.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                    : name;
            }
        }

        public override string ToString()
        {
            string mark = Recommended ? "推荐" : "进程";
            string name = string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName;
            string bundle = string.IsNullOrWhiteSpace(BundleId) ? Name : BundleId;
            return string.Format("{0} - pid {1} - {2} - {3}", mark, Pid, name, bundle);
        }
    }

    public sealed class PerfSample
    {
        public PerfSample()
        {
            Source = "";
            Note = "";
            FpsScope = "";
            FrameSource = "";
            FrameSourceResetReason = "";
            MemoryMetric = "";
            MemorySource = "";
            CpuSource = "";
            CpuNormalizedSource = "";
            CpuCorePercents = new List<double>();
            CpuCoreSource = "";
            CpuCoreScope = "";
            TemperatureCelsius = new Dictionary<string, double>();
            TemperatureSource = "";
            TemperatureScope = "";
            ThermalStateName = "";
            ThermalStateSource = "";
            ThermalStateScope = "";
        }

        public DateTime Timestamp { get; set; }
        public double ElapsedSec { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int CaptureSegmentId { get; set; }
        public int TargetPid { get; set; }
        public bool HasFps { get; set; }
        public double Fps { get; set; }
        public bool FpsUpdated { get; set; }
        public bool HasAverageFps { get; set; }
        public double AverageFps { get; set; }
        public bool HasFrameTime { get; set; }
        public double FrameTimeMs { get; set; }
        public bool HasFrameTimeMean { get; set; }
        public double FrameTimeMeanMs { get; set; }
        public bool HasFrameTimeP95 { get; set; }
        public double FrameTimeP95Ms { get; set; }
        public bool HasFrameTimeMax { get; set; }
        public double FrameTimeMaxMs { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public double[] FrameIntervalsMs { get; set; }
        public bool HasJank { get; set; }
        public double Jank { get; set; }
        public double BigJank { get; set; }
        public bool HasStutter { get; set; }
        public double StutterPercent { get; set; }
        public double JankTimeMs { get; set; }
        public bool HasFrameObservation { get; set; }
        public int FrameCount { get; set; }
        public double FrameObservationMs { get; set; }
        public bool NoPresentFrames { get; set; }
        public double ResumeGapMs { get; set; }
        public bool HasRefreshRate { get; set; }
        public double RefreshRateHz { get; set; }
        public bool OrderedFrames { get; set; }
        public bool ApproximateFrameMetrics { get; set; }
        public bool SourceDegraded { get; set; }
        public int DuplicateFrameTimestamps { get; set; }
        public int OutOfOrderFrameTimestamps { get; set; }
        public int InvalidFrameIntervals { get; set; }
        public bool FrameRingBufferOverrun { get; set; }
        public bool HasFrameTargetVerification { get; set; }
        public bool FrameTargetVerified { get; set; }
        public int SurfaceOwnerPid { get; set; }
        public int SurfaceOwnerUid { get; set; }
        public string FpsScope { get; set; }
        public string FrameSource { get; set; }
        public double FrameSourceGapSec { get; set; }
        public string FrameSourceResetReason { get; set; }
        public bool HasFrameSourceElapsed { get; set; }
        public double FrameSourceElapsedSec { get; set; }
        public bool HasFrameSourceSequence { get; set; }
        public long FrameSourceSequence { get; set; }
        public bool FrameSourceSequenceDiscontinuity { get; set; }
        public long MissingFrameSourceWindows { get; set; }
        public bool HasMemory { get; set; }
        public double MemoryMb { get; set; }
        public bool MemoryUpdated { get; set; }
        public string MemoryMetric { get; set; }
        public string MemorySource { get; set; }
        public bool HasMemoryRss { get; set; }
        public double MemoryRssMb { get; set; }
        public bool HasCpu { get; set; }
        public double CpuPercent { get; set; }
        public bool CpuUpdated { get; set; }
        public string CpuSource { get; set; }
        public bool HasCpuNormalized { get; set; }
        public double CpuNormalizedPercent { get; set; }
        public bool CpuNormalizedUpdated { get; set; }
        public string CpuNormalizedSource { get; set; }
        public bool HasCpuCoreUsage { get; set; }
        public List<double> CpuCorePercents { get; set; }
        public int CpuCoreCount { get; set; }
        public bool CpuCoreUpdated { get; set; }
        public string CpuCoreSource { get; set; }
        public string CpuCoreScope { get; set; }
        public bool HasTemperature { get; set; }
        public Dictionary<string, double> TemperatureCelsius { get; set; }
        public bool TemperatureUpdated { get; set; }
        public string TemperatureSource { get; set; }
        public string TemperatureScope { get; set; }
        public bool HasThermalState { get; set; }
        public int ThermalStateLevel { get; set; }
        public string ThermalStateName { get; set; }
        public bool ThermalStateUpdated { get; set; }
        public string ThermalStateSource { get; set; }
        public string ThermalStateScope { get; set; }
        public bool HasFreshnessMetadata { get; set; }
        public string Source { get; set; }
        public string Note { get; set; }
    }

    public enum ScreenshotOrientation
    {
        Unknown = 0,
        Portrait = 1,
        PortraitUpsideDown = 2,
        LandscapeHomeToRight = 3,
        LandscapeHomeToLeft = 4
    }

    public sealed class ScreenshotInfo
    {
        public ScreenshotInfo()
        {
            Path = "";
        }

        public DateTime Timestamp { get; set; }
        public double ElapsedSec { get; set; }
        public string Path { get; set; }
        public ScreenshotOrientation Orientation { get; set; }

        public override string ToString()
        {
            return string.Format("{0:0.0}s - {1}", ElapsedSec, System.IO.Path.GetFileName(Path));
        }
    }

    public sealed class CaptureConfig
    {
        public CaptureConfig()
        {
            Udid = "";
            BundleId = "com.tencent.xin";
            TargetName = "";
            Platform = "ios";
            ProductVersion = "";
            ScreenshotIntervalSec = 3;
            TargetOwnerName = "";
            TargetHarmonyUserId = -1;
            TargetHarmonyAppIndex = -1;
            CollectFps = true;
            CollectMemory = true;
            CollectCpu = true;
            CollectTemperature = true;
            CollectThermalState = true;
        }

        public string Platform { get; set; }
        public string Udid { get; set; }
        public string BundleId { get; set; }
        public int? TargetPid { get; set; }
        public string TargetName { get; set; }
        public long TargetStartAbsTime { get; set; }
        public long TargetAndroidStartTimeTicks { get; set; }
        public long TargetHarmonyStartTimeTicks { get; set; }
        public int TargetHarmonyUserId { get; set; }
        public int TargetHarmonyAppIndex { get; set; }
        public bool TargetHarmonyNameIsComm { get; set; }
        public long TargetCoalitionId { get; set; }
        public int TargetOwnerPid { get; set; }
        public string TargetOwnerName { get; set; }
        public string ProductVersion { get; set; }
        public bool CollectFps { get; set; }
        public bool CollectMemory { get; set; }
        public bool CollectCpu { get; set; }
        public bool CollectTemperature { get; set; }
        public bool CollectThermalState { get; set; }
        public bool CaptureScreenshots { get; set; }
        public int ScreenshotIntervalSec { get; set; }
    }
}
