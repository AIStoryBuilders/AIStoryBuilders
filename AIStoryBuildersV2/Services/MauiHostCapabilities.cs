using System.Diagnostics;
using System.Runtime.InteropServices;
using AIStoryBuildersV2.Shared.Hosting;

namespace AIStoryBuildersV2.Services;

/// <summary>Stories live in V1's folder, Documents\AIStoryBuilders (D4).</summary>
public sealed class MauiHostCapabilities(string rootPath) : IHostCapabilities
{
    public bool CanToggleTheme => false;
    public bool CanOpenFolder => OperatingSystem.IsWindows();
    public bool IsBrowser => false;
    public bool HasBackup => false;
    public bool DeletesAreRecoverable => OperatingSystem.IsWindows();
    public string RootDisplay => @"Documents\AIStoryBuilders";
    public string RootPath => rootPath;

    // R9: the Web Speech API is not verified in WebView2 yet (T12b).
    public bool SupportsSpeechToText => false;
    public bool SupportsMedia => true;

    /// <summary>The local MCP server (Docs/Architecture.md, MC §5.5).</summary>
    public bool SupportsMcpServer => true;

    /// <summary>Flashes the taskbar button until the window is in front, when another window is.</summary>
    public void RequestAttention()
    {
#if WINDOWS
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window window) return;
            var flash = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = WinRT.Interop.WindowNative.GetWindowHandle(window), Flags = FlashTrayUntilForeground, Count = uint.MaxValue };
            FlashWindowEx(ref flash);
        });
#endif
    }

#if WINDOWS
    const uint FlashTrayUntilForeground = 0x2 | 0xC;

    [StructLayout(LayoutKind.Sequential)]
    struct FlashInfo { public uint Size; public IntPtr Window; public uint Flags, Count, Timeout; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool FlashWindowEx(ref FlashInfo info);
#endif

    public void OpenRootFolder()
    {
        if (!OperatingSystem.IsWindows()) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{rootPath}\"") { UseShellExecute = true });
    }
}
