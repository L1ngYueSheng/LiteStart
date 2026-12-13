# LiteStart（轻启）— 轻量低占用开机自启管理

专为 Windows 打造的纯原生超轻量开机自启动管理工具：与 **LiteClean（轻清）** 同源架构，基于系统内置 `.NET Framework 4.8` 编译为单一绿色可执行文件，**无需安装额外运行库、不写臃肿依赖、托盘驻留极低内存、空闲 0% CPU**。

## 下载使用（绿色免安装）

- **单文件直链下载**：[LiteStart.exe](https://github.com/L1ngYueSheng/LiteStart/releases/latest/download/LiteStart.exe)
- **便携压缩包**：[LiteStart-v1.0.0-portable.zip](https://github.com/L1ngYueSheng/LiteStart/releases/latest/download/LiteStart-v1.0.0-portable.zip)
- **全部发行版（Releases）**：https://github.com/L1ngYueSheng/LiteStart/releases

---

## 核心特性

1. **极致轻量化与低占用**
   - 单文件 `LiteStart.exe` 体积小巧，绿色便携运行，配置保存为 UTF-8 `LiteStart.ini`。
   - **主窗口按需销毁**：开启驻留托盘并关闭主窗口时彻底 `Dispose` UI 资源，仅保留极轻量的托盘宿主，并自动调用 `GC.Collect` + `SetProcessWorkingSetSize` 裁剪工作集内存。
   - **事件驱动 0% CPU 监控**：后台“新自启项监控”采用 Win32 原生 `RegNotifyChangeKeyValue` + `FileSystemWatcher` 异步等待机制，空闲时无需轮询，CPU 占用为 0%。

2. **全覆盖四类 Windows 开机自启源**
   - **注册表自启**：覆盖 `HKCU\...\Run`、`HKCU\...\RunOnce`、`HKLM (64位)\...\Run/RunOnce`、`HKLM (32位 WOW6432Node)\...\Run/RunOnce`。通过 Windows 原生 `StartupApproved` 机制无损启用/禁用，与任务管理器状态完全同步。
   - **启动文件夹**：扫描当前用户与公共启动文件夹，自动解析 `.lnk` 快捷方式目标路径与参数，支持通过 `StartupApproved\StartupFolder` 安全启停。
   - **计划任务自启**：通过原生 `Schedule.Service` COM 识别登录触发（Logon）与开机触发（Boot）任务，默认隐藏系统内置 `\Microsoft\Windows` 任务以保证极速扫描与防误操作（可勾选展开）。
   - **微软商店应用 (UWP)**：读取并支持修改 `AppModel\SystemAppData` 中的 UWP 应用自启状态，自动识别受系统策略锁定的项目。

3. **安全管理与实用辅助**
   - **失效项检测与清理**：自动识别目标可执行文件已丢失的卸载残留条目，支持一键汇总清理。
   - **添加、编辑与详情定位**：支持向当前用户注册表、系统注册表或启动文件夹新增自启项；支持查看详情、立即运行、打开文件位置、直接定位到注册表编辑器路径（`LastKey`）或启动文件夹。
   - **一键提权与备份快照**：遇到系统级（HKLM / 计划任务）权限不足时提示一键 UAC 管理员提权重启；支持导出自启列表备份快照与查看操作历史。

---

## 命令行参数

可用于脚本或批量管理（执行完自动退出）：

| 参数 | 作用 |
| --- | --- |
| `LiteStart.exe` | 打开图形界面 |
| `LiteStart.exe --tray` | 静默启动并驻留系统托盘 |
| `LiteStart.exe --list` | 列出全部开机自启项及状态 |
| `LiteStart.exe --list-enabled` | 仅列出当前已启用的自启项 |
| `LiteStart.exe --list-invalid` | 仅列出目标文件缺失的失效项 |
| `LiteStart.exe --enable <名称>` | 按名称启用匹配的开机自启项 |
| `LiteStart.exe --disable <名称>` | 按名称禁用匹配的开机自启项 |

---

## 编译方式

在 `StartupManager` 目录运行以下命令即可重新编译：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
