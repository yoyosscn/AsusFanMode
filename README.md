# AsusFanMode

用**外接键盘**切换 ASUS 笔记本风扇（性能）模式的小工具 —— 让你在合盖、外接显示器时，也能像按内置键盘 `Fn+F5` 一样在「静音 / 平衡 / 增压」之间切换。

> 纯 C#，单文件 exe，免安装、无需管理员、不刷 BIOS、不改驱动。

## 背景

`Fn` 是笔记本内置键盘的硬件键，外接键盘在物理上无法发出该信号，软件改键也做不到。但“切换风扇模式”本身是华硕 ACPI 接口里的软件功能，所以本项目用普通全局热键直接调用它，达到与 `Fn+F5` 相同的效果。

## 功能

- 全局热键 **Ctrl + Shift + F5**：静音 → 平衡 → 增压 → 静音 循环（与 `Fn+F5` 同顺序）
- **Ctrl + Alt + Shift + F5**：反向切换
- 屏幕**正中央**提示当前模式（约 1.5 秒）
- 右下角托盘图标（“FN”），右键菜单：切换 / 反向 / 查看当前模式 / 诊断 / 开机自启 / 退出
- 开机自启（写入当前用户注册表 Run 项）

## 截图

![screenshot](docs/screenshot.png)

## 兼容性

- 已在 **ASUS TUF Gaming FX504GE（FX80GE，BIOS 323）** 实测：风扇模式设备 `0x00110018` 返回 `DSTS=0x00010003`，切换指令返回成功。
- 原理上适用于使用 ASUS ATKACPI / AsusAtkWmi 的多数 TUF / ROG 机型；不同机型风扇设备号可能不同，可用托盘“诊断(Probe)”查看是否为 `supported=True`。
- 系统要求：Windows 10/11，自带 .NET Framework 4.7.2+（系统内置，无需另装）。

## 工作原理

- 打开设备 `\\.\ATKACPI`，用 `DeviceIoControl` 发送 `DSTS`（读）/ `DEVS`（写）命令。
- 风扇模式设备 `0x00110018`；模式值：静音=2 / 平衡=0 / 增压=1。
- 与 G-Helper、Armoury Crate 使用的是同一条华硕 ACPI/WMI 底层通道。本工具不修改固件、不常驻干预硬件，仅在按键时下发一次设置。

## 使用

1. 下载 `AsusFanMode.exe`（或用下方“从源码构建”自行编译）。
2. 双击运行，右下角通知区出现“FN”托盘图标（可能折叠在 `^` 中）。
3. 按 `Ctrl + Shift + F5` 切换风扇模式。
4. 托盘图标右键可勾选“开机自启”。

> **安全提示**：exe 未签名，首次运行 SmartScreen 可能提示，点“更多信息 → 仍要运行”。若杀毒软件因访问 `ATKACPI` 设备拦截，请加入信任/白名单。本工具只读写华硕风扇模式相关的 ACPI 命令，可随时退出。

### 命令行（高级 / 脚本调用）

```text
AsusFanMode.exe -probe                        # 打印设备探测结果
AsusFanMode.exe -status                       # 打印当前记录的模式
AsusFanMode.exe -cycle                        # 正向切换
AsusFanMode.exe -cycle -back                  # 反向切换
AsusFanMode.exe -set Silent|Balanced|Turbo    # 直接设定
#   追加 -out <文件> 可把结果写入文件
```

## 从源码构建

使用 Windows 自带的 .NET Framework C# 编译器，无需安装 SDK：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

图标可用 `make_icon.ps1` 重新生成（`icon.ico` 已随仓库提供）。

## 状态文件

运行状态保存在 `%LOCALAPPDATA%\AsusFanMode\`（`state.txt` / `device.txt`），删除不影响使用。

## 已知限制

- “当前模式”依据本地记录推算；若你同时使用内置键盘 `Fn+F5`，两处记忆可能不同步，多按几次即可对齐。
- 不同机型风扇模式设备号可能不同；不支持的机型在“诊断”中会显示 `supported=False`。

## 免责声明

本项目按“原样（AS IS）”提供，仅供学习与个人使用。切换风扇/性能模式会改变温度、噪音与功耗表现，请自行评估风险；因使用本工具造成的任何后果由使用者自行承担。

## 许可

[MIT License](LICENSE)

## 致谢

ASUS ACPI/ATKACPI 接口的设备号与命令格式参考了 [G-Helper](https://github.com/seerge/g-helper) 与 Linux `asus-wmi` 驱动的公开实现。

---

### English

AsusFanMode is a tiny Windows tray utility that lets you cycle an ASUS laptop's fan / performance mode (Silent / Balanced / Turbo) from an **external keyboard** with `Ctrl+Shift+F5`, by calling the ASUS ATKACPI interface — the same channel used by G-Helper. Handy when the lid is closed and you can't reach the built-in `Fn+F5`. No install, no admin, no BIOS flashing.

---

> 脚本由 Deepseek-V4.1-Flash-1017 驱动，爱来自大肥鱼。

