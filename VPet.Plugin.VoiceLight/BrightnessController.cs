using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>
    /// 通过 WMI root\wmi 读写物理显示器亮度。按 InstanceName 保存每个屏幕的原始亮度，
    /// 恢复时逐屏还原；不支持的机器优雅降级为只用黑幕。
    /// </summary>
    internal sealed class BrightnessController
    {
        private sealed class MonitorState
        {
            public string InstanceName = string.Empty;
            public int Original;
        }

        private readonly List<MonitorState> _monitors = new List<MonitorState>();

        public bool IsSupported { get; private set; }

        /// <summary>兼容旧调用：返回第一个屏幕的原始亮度。</summary>
        public int SavedBrightness => _monitors.Count > 0 ? _monitors[0].Original : -1;

        public bool TryInitialize(out string message)
        {
            message = string.Empty;
            try
            {
                RefreshCurrent();
                if (!IsSupported) message = "显示器不支持亮度调节，已改用黑幕遮挡。";
                return IsSupported;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                IsSupported = false;
                return false;
            }
        }

        public void SaveCurrent()
        {
            try { RefreshCurrent(); } catch { }
        }

        private void RefreshCurrent()
        {
            var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject obj in searcher.Get())
            {
                try
                {
                    var value = obj["CurrentBrightness"];
                    if (value == null) continue;

                    string id = obj["InstanceName"]?.ToString() ?? string.Empty;
                    int brightness = Convert.ToInt32(value);
                    var state = _monitors.FirstOrDefault(m => m.InstanceName == id);
                    if (state == null)
                    {
                        _monitors.Add(new MonitorState { InstanceName = id, Original = brightness });
                    }
                    else
                    {
                        state.Original = brightness;
                    }
                    IsSupported = true;
                }
                finally { obj.Dispose(); }
            }
        }

        public bool SetBrightness(int percent)
        {
            if (!IsSupported) return false;
            percent = Math.Max(0, Math.Min(100, percent));
            return InvokeOnAllMethods(m => m.InvokeMethod("WmiSetBrightness", new object[] { 0u, (byte)percent }));
        }

        /// <summary>逐屏还原到关灯前亮度。</summary>
        public bool Restore()
        {
            if (!IsSupported) return false;
            return InvokeOnAllMethods(m =>
            {
                string id = m["InstanceName"]?.ToString() ?? string.Empty;
                var state = _monitors.FirstOrDefault(x => x.InstanceName == id) ?? _monitors.FirstOrDefault();
                if (state == null) return;
                m.InvokeMethod("WmiSetBrightness", new object[] { 0u, (byte)Math.Max(0, Math.Min(100, state.Original)) });
            });
        }

        private static bool InvokeOnAllMethods(Action<ManagementObject> action)
        {
            try
            {
                var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName FROM WmiMonitorBrightnessMethods");
                bool ok = false;
                foreach (ManagementObject obj in searcher.Get())
                {
                    try
                    {
                        action(obj);
                        ok = true;
                    }
                    finally { obj.Dispose(); }
                }
                return ok;
            }
            catch { return false; }
        }
    }
}
