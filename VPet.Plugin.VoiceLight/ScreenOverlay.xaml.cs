using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Animation;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>
    /// 全屏黑幕。覆盖所有显示器，渐暗/渐亮用 Opacity 动画。
    /// 刻意拦截鼠标并抢焦点，避免用户看不清桌面时盲操作误触下面的程序。
    /// </summary>
    public partial class ScreenOverlay : Window
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private bool _shown;
        private IntPtr _previousForeground;

        public ScreenOverlay()
        {
            InitializeComponent();
            ApplyScreenBounds();
        }

        private void ApplyScreenBounds()
        {
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
        }

        /// <summary>由插件注入带宠物名字的恢复提示。</summary>
        public void SetHint(string text)
        {
            try { HintText.Text = text; } catch { }
        }

        public void ShowDim()
        {
            if (_shown) return;
            _shown = true;
            try
            {
                ApplyScreenBounds();
                _previousForeground = GetForegroundWindow();
                Show();
                // 抢走焦点：键盘输入不会再落到下面原来的窗口；鼠标点击被本窗口吞掉
                Activate();
                Focus();
                var animation = new DoubleAnimation(1.0, TimeSpan.FromSeconds(0.45))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                BeginAnimation(OpacityProperty, animation);
            }
            catch { _shown = false; }
        }

        public void HideDim()
        {
            if (!_shown) return;
            try
            {
                var animation = new DoubleAnimation(0, TimeSpan.FromSeconds(0.3));
                animation.Completed += (s, e) =>
                {
                    try { Hide(); } catch { }
                    // 把焦点还给关灯前的前台窗口，开灯后不用重新点一下
                    if (_previousForeground != IntPtr.Zero)
                    {
                        try { SetForegroundWindow(_previousForeground); } catch { }
                        _previousForeground = IntPtr.Zero;
                    }
                    _shown = false;
                };
                BeginAnimation(OpacityProperty, animation);
            }
            catch
            {
                try { Hide(); } catch { }
                if (_previousForeground != IntPtr.Zero)
                {
                    try { SetForegroundWindow(_previousForeground); } catch { }
                    _previousForeground = IntPtr.Zero;
                }
                _shown = false;
            }
        }
    }
}
