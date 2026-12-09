using System;
using System.Collections.Generic;
using System.Linq;
using CSharpIosPerfMonitor;

namespace MoTuPerf.Desktop
{
    internal static class CaptureReconnectTargetResolver
    {
        internal static bool SameSnapshot(ProcessInfo left, ProcessInfo right)
        {
            return left != null && right != null && left.Pid == right.Pid && left.Name == right.Name
                && left.BundleId == right.BundleId && left.DeviceUdid == right.DeviceUdid
                && left.StartAbsTime == right.StartAbsTime && left.ProcessUniqueId == right.ProcessUniqueId
                && left.AndroidStartTimeTicks == right.AndroidStartTimeTicks
                && left.HarmonyStartTimeTicks == right.HarmonyStartTimeTicks
                && left.HarmonyUserId == right.HarmonyUserId && left.HarmonyAppIndex == right.HarmonyAppIndex
                && left.OwnerPid == right.OwnerPid && left.OwnerBundleId == right.OwnerBundleId
                && left.CoalitionId == right.CoalitionId;
        }
        internal static List<ProcessInfo> Candidates(DeviceSelection selection, IEnumerable<ProcessInfo> processes)
        {
            if (selection?.Device == null || selection.Process == null) return new List<ProcessInfo>();
            return (processes ?? Array.Empty<ProcessInfo>()).Where(current =>
                ProcessTargetMatcher.BelongsToDevice(current, selection.Device.Udid)
                && SameRole(selection.Process, current, selection.Device.Platform)).ToList();
        }

        private static bool SameRole(ProcessInfo selected, ProcessInfo current, string platform)
        {
            if (selected.OwnershipAmbiguous || current.OwnershipAmbiguous) return false;
            if (DeviceLookupService.IsHarmony(platform))
            {
                if (selected.HarmonyUserId != current.HarmonyUserId || selected.HarmonyAppIndex != current.HarmonyAppIndex)
                    return false;
                if (!SameBundle(selected, current)) return false;
                return selected.Name == current.Name
                    || (selected.HarmonyNameIsComm && ProcessTargetMatcher.IsHarmonyCommAlias(selected.Name, current.Name))
                    || (current.HarmonyNameIsComm && ProcessTargetMatcher.IsHarmonyCommAlias(current.Name, selected.Name));
            }
            if (!string.Equals(selected.Name, current.Name, StringComparison.Ordinal)) return false;
            if (ProcessTargetMatcher.IsIosWebKitProcessRole(selected.Name))
                return ProcessTargetMatcher.IsIosOwnedWebProcess(selected, selected.OwnerBundleId)
                    && ProcessTargetMatcher.IsIosOwnedWebProcess(current, selected.OwnerBundleId);
            return SameBundle(selected, current);
        }

        private static bool SameBundle(ProcessInfo selected, ProcessInfo current)
        {
            string bundle = string.IsNullOrWhiteSpace(selected.BundleId) ? selected.OwnerBundleId : selected.BundleId;
            string other = string.IsNullOrWhiteSpace(current.BundleId) ? current.OwnerBundleId : current.BundleId;
            return string.IsNullOrWhiteSpace(bundle) || string.Equals(bundle, other, StringComparison.Ordinal);
        }

        internal static bool SameInstance(ProcessInfo selected, ProcessInfo current, string platform)
        {
            if (selected == null || current == null || selected.Pid != current.Pid || !SameRole(selected, current, platform))
                return false;
            if (DeviceLookupService.IsAndroid(platform))
                return selected.AndroidStartTimeTicks > 0 && ProcessTargetMatcher.SameAndroidProcessInstance(current, selected);
            if (DeviceLookupService.IsHarmony(platform))
                return selected.HarmonyStartTimeTicks > 0 && ProcessTargetMatcher.SameHarmonyProcessInstance(current, selected);
            if (selected.StartAbsTime > 0 && current.StartAbsTime != selected.StartAbsTime) return false;
            if (selected.ProcessUniqueId > 0 && current.ProcessUniqueId != selected.ProcessUniqueId) return false;
            if (ProcessTargetMatcher.IsIosWebKitProcessRole(selected.Name)
                && (selected.OwnerPid != current.OwnerPid || selected.CoalitionId != current.CoalitionId)) return false;
            return selected.StartAbsTime > 0 || selected.ProcessUniqueId > 0;
        }
    }
}
