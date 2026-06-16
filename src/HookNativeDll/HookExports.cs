using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HookNativeDll;

public static class HookExports
{
    private static int _shown;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public POINT pt;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint CallNextHookEx(
        nint hhk,
        int nCode,
        nint wParam,
        nint lParam
    );

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(
        nint hWnd,
        string lpText,
        string lpCaption,
        uint uType
    );

    [UnmanagedCallersOnly(
        EntryPoint = "GetMsgProc",
        CallConvs = new[] { typeof(CallConvStdcall) })]
    public static nint GetMsgProc(
        int code,
        nint wParam,
        nint lParam)
    {
        if (code >= 0 && Interlocked.Exchange(ref _shown, 1) == 0)
        {
            MSG msg = Marshal.PtrToStructure<MSG>(lParam);

            MessageBoxW(
                nint.Zero,
                $"GetMsgProc called.\nMessage = 0x{msg.message:X}\nHWND = 0x{msg.hwnd.ToInt64():X}",
                "HookNativeDll",
                0
            );
        }

        return CallNextHookEx(
            nint.Zero,
            code,
            wParam,
            lParam
        );
    }
}