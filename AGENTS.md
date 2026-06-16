# AGENTS.md

## 项目定位

`AotInjectUnified` 是一个用于学习的 C# Native AOT 模组加载器示例。它演示了比 BepInEx 更底层的一种加载方式：通过 Windows `SetWindowsHookEx` 消息 Hook 机制，将一个 Native AOT 编译得到的原生 DLL 加载到指定的 GUI 进程中。

本项目可用于学习 BepInEx 背后更底层的加载思路、Windows 消息 Hook、Native AOT 导出函数、进程内模块加载和基础模组加载器结构。代码可以随意学习、修改与使用；请仅在你拥有或被授权的本机测试环境、游戏、程序或学习样例中使用。

## 实现方法概览

项目由两个 C# 子项目组成，统一放在 `src/` 下：

```text
src/
  HookNativeDll/
    HookNativeDll.csproj
    HookExports.cs
  HookLoader/
    HookLoader.csproj
    Program.cs
```

### HookNativeDll

`HookNativeDll` 使用 C# Native AOT 编译为原生 DLL。

核心点：

- 使用 `<PublishAot>true</PublishAot>` 启用 Native AOT。
- 使用 `<NativeLib>Shared</NativeLib>` 生成 Windows 原生 `.dll`。
- 使用 `[UnmanagedCallersOnly(EntryPoint = "GetMsgProc")]` 导出 Win32 可识别的 Hook 回调函数。
- 导出的 `GetMsgProc` 作为 `WH_GETMESSAGE` 的 Hook Procedure。
- Hook 被触发后，示例中通过 `MessageBoxW` 显示验证信息，并调用 `CallNextHookEx` 继续传递 Hook 链。

简化流程：

```text
HookNativeDll.dll
  -> 导出 GetMsgProc
  -> 被目标进程加载
  -> 目标线程取消息时触发 GetMsgProc
```

### HookLoader

`HookLoader` 是普通 C# 控制台程序，负责把 Native AOT DLL 挂载到目标进程的 GUI 线程上。

核心流程：

```text
HookLoader.exe
  -> 根据 PID 枚举可见顶层窗口
  -> 获取窗口 HWND 和 GUI Thread ID
  -> LoadLibraryW 加载 HookNativeDll.dll
  -> GetProcAddress 获取 GetMsgProc 地址
  -> SetWindowsHookExW(WH_GETMESSAGE, GetMsgProc, hDll, threadId)
  -> PostThreadMessageW(WM_NULL) / PostMessageW(WM_NULL) 唤醒目标线程
  -> 目标进程加载 HookNativeDll.dll
```

`SetWindowsHookExW` 使用的是线程级 Hook，不是全局 Hook。它会把 Hook 绑定到目标 GUI 线程。目标线程处理消息时，Windows 会把 Hook DLL 加载进目标进程并调用导出的 Hook Procedure。

## 与 BepInEx 的关系

BepInEx 常见的模组加载方式是：

```text
游戏启动
  -> BepInEx 被加载
  -> BepInEx 加载 C# 插件
  -> 插件使用 Harmony / RuntimeDetour patch 游戏方法
```

本项目演示的是更底层的 Windows 加载方式：

```text
外部 Loader
  -> SetWindowsHookEx
  -> 目标 GUI 线程触发消息 Hook
  -> Native DLL 被加载进目标进程
```

因此，本项目不是 BepInEx 的替代实现，也不直接实现 Harmony method patch。它更适合用于理解“模组加载器如何把代码带入目标进程”这一底层阶段。

## 输出目录

所有构建产物放在 `artifact/` 目录中：

```text
artifact/
  bin/HookLoader/<Configuration>/net10.0/HookLoader.exe
  native/<Configuration>/HookNativeDll.dll
  runtime/<Configuration>/HookNativeDll_<timestamp>.dll
  obj/...
```

其中：

- `artifact/native/<Configuration>/HookNativeDll.dll` 是 Native AOT 原始输出。
- `artifact/runtime/<Configuration>/HookNativeDll_<timestamp>.dll` 是运行时复制出的带时间戳 DLL。
- `HookLoader` 实际注入的是 `runtime/` 下的带时间戳 DLL。

使用带时间戳的 DLL 是为了避免目标进程已经加载同一路径 DLL 后无法重新加载新版 DLL 的问题。旧 DLL 通常会留在目标进程中，直到目标进程退出。

## 编译与运行

在项目根目录执行：

```powershell
.\run.ps1 <pid>
```

示例：

```powershell
.\run.ps1 8736
```

默认构建配置是 `Debug`。

如需使用 `Release`：

```powershell
.\run.ps1 8736 Release
```

`run.ps1` 会执行：

```text
1. 编译 / 发布 HookNativeDll Native AOT DLL
2. 将 Native DLL 复制为 artifact/runtime/<Configuration>/HookNativeDll_<timestamp>.dll
3. 编译 HookLoader
4. 启动 HookLoader，并传入目标 PID 与 runtime DLL 路径
```

## 运行条件

需要满足：

- Windows 系统。
- .NET SDK，对应项目中的 `net10.0`。
- Visual Studio Build Tools，并安装 C++ 桌面开发工具链。
- 目标进程为 x64 GUI 进程。
- HookNativeDll 使用 `win-x64` 发布。
- HookLoader、HookNativeDll、目标进程的位数必须一致。

## 验证是否加载成功

运行 `run.ps1` 后，保持 HookLoader 不退出。然后在另一个 PowerShell 中执行：

```powershell
tasklist /m HookNativeDll_*.dll
```

或者查看具体 DLL 名称：

```powershell
tasklist /m HookNativeDll.dll
```

如果成功，应能看到目标进程中加载了对应 runtime DLL，例如：

```text
Image Name                     PID Modules
========================= ======== ============================================
Notepad.exe                   8736 HookNativeDll_20260615_123456_789.dll
HookLoader.exe               27312 HookNativeDll_20260615_123456_789.dll
```

如果 `GetMsgProc` 中的 `MessageBoxW` 弹出，也说明 Hook 回调已经在目标进程上下文内执行。

## 卸载与热重载说明

`HookLoader` 中按 Enter 后会调用 `UnhookWindowsHookEx`，这只会移除 Hook 链上的 Hook Procedure，不保证从目标进程中卸载已经加载的 DLL。

Native AOT DLL 不适合依赖 `FreeLibrary` 做真正卸载。因此本项目采用“带时间戳 DLL”方式支持重复调试：

```text
第一次运行 -> HookNativeDll_001.dll
第二次运行 -> HookNativeDll_002.dll
第三次运行 -> HookNativeDll_003.dll
```

这可以让每次运行加载新的模块路径。旧模块会留在目标进程中，目标进程退出后释放。

## 修改入口

常用修改位置：

```text
src/HookNativeDll/HookExports.cs
```

这里是目标进程中执行的 Hook 回调逻辑。

```text
src/HookLoader/Program.cs
```

这里是查找目标窗口、安装 Hook、唤醒目标线程和卸载 Hook 的逻辑。

```text
run.ps1
```

这里是编译、复制 runtime DLL、启动 Loader 的自动化脚本。

## 学习建议

建议按以下顺序学习：

```text
1. Native AOT 如何导出 GetMsgProc
2. LoadLibraryW / GetProcAddress 的作用
3. SetWindowsHookExW 的参数含义
4. WH_GETMESSAGE 的触发条件
5. HWND、PID、Thread ID 的关系
6. UnhookWindowsHookEx 与 DLL 卸载的区别
7. 带时间戳 DLL 的重复加载策略
8. 再回到 BepInEx / Harmony 理解 method patch
```

