using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>
    /// 全局 Esc 热键：屏幕全黑、看不到桌宠菜单时也能恢复。
    /// 必须在 UI 线程创建。
    /// </summary>
    internal sealed class HotkeyHook : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        private const int HotkeyId = 1;
        private const uint VkEscape = 0x1B;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly Window _window;
        private HwndSource _source;
        private bool _registered;
        private bool _disposed;

        public bool IsRegistered => _registered;

        public event Action HotkeyPressed;

        public HotkeyHook()
        {
            _window = new Window
            {
                Width = 0,
                Height = 0,
                Opacity = 0,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                Left = -32000,
                Top = -32000
            };
        }

        public void Register()
        {
            if (_registered) return;
            _window.Show();
            try
            {
                IntPtr hwnd = new WindowInteropHelper(_window).Handle;
                _source = HwndSource.FromHwnd(hwnd);
                if (_source == null) throw new InvalidOperationException("无法创建热键窗口。");
                _source.AddHook(WndProc);
                if (!RegisterHotKey(hwnd, HotkeyId, 0, VkEscape))
                    throw new InvalidOperationException("Esc 全局热键注册失败，可能已被其他程序占用。");
                _registered = true;
            }
            catch
            {
                if (_source != null)
                {
                    try { _source.RemoveHook(WndProc); } catch { }
                    _source = null;
                }
                try { _window.Close(); } catch { }
                _registered = false;
                throw;
            }
        }

        public void Unregister()
        {
            if (!_registered || _source == null) return;
            try { UnregisterHotKey(_source.Handle, HotkeyId); } catch { }
            try { _source.RemoveHook(WndProc); } catch { }
            _registered = false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                HotkeyPressed?.Invoke();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Unregister();
            try { _window.Close(); } catch { }
        }
    }
}
