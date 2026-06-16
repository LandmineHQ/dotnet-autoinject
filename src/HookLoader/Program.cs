using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    private const int WH_GETMESSAGE = 3;
    private const uint WM_NULL = 0x0000;

    private delegate bool EnumWindowsProc(nint hWnd, nint lParam);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint LoadLibraryW(string lpLibFileName);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi, ExactSpelling = true)]
    private static extern nint GetProcAddress(nint hModule, string lpProcName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(
        int idHook,
        nint lpfn,
        nint hMod,
        uint dwThreadId
    );

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(
        nint hWnd,
        out uint lpdwProcessId
    );

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(
        nint hWnd,
        StringBuilder lpString,
        int nMaxCount
    );

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowTextLengthW(nint hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessageW(
        uint idThread,
        uint Msg,
        nint wParam,
        nint lParam
    );

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessageW(
        nint hWnd,
        uint Msg,
        nint wParam,
        nint lParam
    );

    private static void Main(string[] args)
    {
        Console.WriteLine($"HookLoader Is64BitProcess = {Environment.Is64BitProcess}");
        Console.WriteLine($"OS Is64BitOperatingSystem = {Environment.Is64BitOperatingSystem}");
        Console.WriteLine();

        if (args.Length < 2)
        {
            Console.WriteLine("Usage:");
            Console.WriteLine("  HookLoader.exe <pid> <full-path-to-HookNativeDll.dll>");
            Console.WriteLine();
            Console.WriteLine("Recommended:");
            Console.WriteLine("  Run from the repository root with:");
            Console.WriteLine(@"  .\run.ps1 <pid>");
            return;
        }

        uint pid = uint.Parse(args[0]);
        string dllPath = Path.GetFullPath(args[1]);

        nint hook = nint.Zero;

        try
        {
            hook = InstallGetMessageHookToProcess(
                targetProcessId: pid,
                dllPath: dllPath,
                exportName: "GetMsgProc"
            );

            Console.WriteLine();
            Console.WriteLine("Hook installed.");
            Console.WriteLine("Now switch to the target notepad window.");
            Console.WriteLine("Click inside notepad, move mouse, or type something.");
            Console.WriteLine("If successful, the target process should load the runtime HookNativeDll_*.dll copy.");
            Console.WriteLine();
            Console.WriteLine("In another PowerShell, you can check:");
            Console.WriteLine("  tasklist /m HookNativeDll*.dll");
            Console.WriteLine();
            Console.WriteLine("Press Enter here to unhook and exit.");
            Console.ReadLine();
        }
        finally
        {
            if (hook != nint.Zero)
            {
                if (!UnhookWindowsHookEx(hook))
                {
                    PrintLastWin32Error("UnhookWindowsHookEx failed");
                }
                else
                {
                    Console.WriteLine("Hook removed.");
                }
            }
        }
    }

    private static nint InstallGetMessageHookToProcess(
        uint targetProcessId,
        string dllPath,
        string exportName)
    {
        if (!File.Exists(dllPath))
            throw new FileNotFoundException("Hook DLL not found.", dllPath);

        WindowInfo targetWindow = FindFirstGuiWindowByProcessId(targetProcessId);

        if (targetWindow.HWnd == nint.Zero || targetWindow.ThreadId == 0)
        {
            throw new InvalidOperationException(
                "找不到目标进程的可见顶层窗口。请确认 PID 正确，并且 notepad 窗口已经打开。");
        }

        Console.WriteLine("Target window found:");
        Console.WriteLine($"  PID      = {targetProcessId}");
        Console.WriteLine($"  HWND     = 0x{targetWindow.HWnd.ToInt64():X}");
        Console.WriteLine($"  ThreadID = {targetWindow.ThreadId}");
        Console.WriteLine($"  Title    = {targetWindow.Title}");
        Console.WriteLine();

        Console.WriteLine("Loading Native AOT DLL in HookLoader process...");
        Console.WriteLine($"  DLL Path = {dllPath}");

        nint hDll = LoadLibraryW(dllPath);
        if (hDll == nint.Zero)
            ThrowLastWin32Error("LoadLibraryW failed");

        Console.WriteLine($"  hDll     = 0x{hDll.ToInt64():X}");

        nint hookProc = GetProcAddress(hDll, exportName);
        if (hookProc == nint.Zero)
            ThrowLastWin32Error($"GetProcAddress failed. Export not found: {exportName}");

        Console.WriteLine($"  {exportName} = 0x{hookProc.ToInt64():X}");
        Console.WriteLine();

        Console.WriteLine("Calling SetWindowsHookExW...");
        Console.WriteLine("  Hook type = WH_GETMESSAGE");

        nint hHook = SetWindowsHookExW(
            WH_GETMESSAGE,
            hookProc,
            hDll,
            targetWindow.ThreadId
        );

        if (hHook == nint.Zero)
            ThrowLastWin32Error("SetWindowsHookExW failed");

        Console.WriteLine($"  HHOOK = 0x{hHook.ToInt64():X}");
        Console.WriteLine();

        Console.WriteLine("Waking target thread...");

        bool postThreadOk = PostThreadMessageW(
            targetWindow.ThreadId,
            WM_NULL,
            nint.Zero,
            nint.Zero
        );

        if (!postThreadOk)
        {
            PrintLastWin32Error("PostThreadMessageW(WM_NULL) failed");
        }
        else
        {
            Console.WriteLine("  PostThreadMessageW(WM_NULL) succeeded.");
        }

        bool postWindowOk = PostMessageW(
            targetWindow.HWnd,
            WM_NULL,
            nint.Zero,
            nint.Zero
        );

        if (!postWindowOk)
        {
            PrintLastWin32Error("PostMessageW(HWND, WM_NULL) failed");
        }
        else
        {
            Console.WriteLine("  PostMessageW(HWND, WM_NULL) succeeded.");
        }

        return hHook;
    }

    private static WindowInfo FindFirstGuiWindowByProcessId(uint processId)
    {
        WindowInfo result = new WindowInfo();

        EnumWindowsProc callback = (hWnd, lParam) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            uint windowProcessId;
            uint threadId = GetWindowThreadProcessId(hWnd, out windowProcessId);

            if (windowProcessId != processId)
                return true;

            string title = GetWindowTitle(hWnd);

            result = new WindowInfo
            {
                HWnd = hWnd,
                ThreadId = threadId,
                Title = title
            };

            return false;
        };

        EnumWindows(callback, nint.Zero);

        GC.KeepAlive(callback);

        return result;
    }

    private static string GetWindowTitle(nint hWnd)
    {
        int length = GetWindowTextLengthW(hWnd);

        if (length <= 0)
            return string.Empty;

        StringBuilder builder = new StringBuilder(length + 1);

        int copied = GetWindowTextW(
            hWnd,
            builder,
            builder.Capacity
        );

        if (copied <= 0)
            return string.Empty;

        return builder.ToString();
    }

    private static void ThrowLastWin32Error(string message)
    {
        int error = Marshal.GetLastWin32Error();
        throw new Win32Exception(error, $"{message}. Win32 Error = {error}");
    }

    private static void PrintLastWin32Error(string message)
    {
        int error = Marshal.GetLastWin32Error();
        Console.WriteLine($"{message}. Win32 Error = {error}");
    }

    private sealed class WindowInfo
    {
        public nint HWnd { get; init; }
        public uint ThreadId { get; init; }
        public string Title { get; init; } = string.Empty;
    }
}