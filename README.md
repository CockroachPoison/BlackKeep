<div align="center">

# 黑守 · BlackKeep

**「想让电脑正常运行，但不想屏幕亮着。」**

一个黑屏挂机保活工具。

*专治：半夜挂机亮屏、OLED 烧屏、以及猫主子控制键盘把你游戏踩退。*

![Windows](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?style=flat-square)
![Size](https://img.shields.io/badge/Size-~430%20KB%20-22C55E?style=flat-square)
![Network](https://img.shields.io/badge/联网-0-FF9CA8?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-blue?style=flat-square)

</div>

---

## 解决什么问题

- **挂游戏 / 模拟器 / 跑脚本过夜**。关了显示器，显卡停止渲染。睡一觉起来，进度条还停在昨晚。
- **OLED 屏幕挂机**。不想把游戏界面和任务栏永久印在屏幕上。
- **养猫或手滑**。刚盖上黑屏，猫从键盘走过去，屏幕亮了，顺便还帮你退出了一场对局。
- **只想关个屏幕**，但不想为此下载一个 150 MB 的浏览器，也不想注册账号。

于是 **黑守** 诞生了。

| 常见做法 | 结果 | 黑守 |
| :--- | :--- | :--- |
| 拿衣服或毛巾盖屏幕 | 屏幕暗了，电脑开始蒸桑拿 | 关闭屏幕，散热照常 |
| 把亮度拉到最低 | 依然在发光，只是发得比较委婉 | 断开物理屏，或纯黑 `#000000` |
| 直接发系统关屏指令 | 游戏暂停渲染，S0 待机顺手冻住后台 | 虚拟屏继续渲染，`PowerCreateRequest` 保活 |
| 安装 150 MB 套壳工具 | 关屏工具比要挂的软件还占内存 | 单文件 ~430 KB，驱动也已经塞在里面 |

---

## 功能

### 1. 关闭屏幕（默认）
- 内置经过签名的 MIT 开源虚拟显示器驱动（`VirtualDrivers/Virtual-Display-Driver 26.12.3`），软件内直接点 **安装驱动 / 卸载驱动**。
- 装完后虚拟屏默认处于停用状态，平时不会多出一块空气屏幕。
- 开启后，画面切到虚拟屏，物理显示器熄灭；同时向系统申请 `PowerCreateRequest (ExecutionRequired)`，游戏、模拟器和下载继续运行。
- 切屏时不写入系统永久显示配置（不传 `SDC_SAVE_TO_DATABASE`）。如果中途断电或重启电脑，物理显示器会自动恢复，不会一直黑着。

### 2. 纯黑遮罩
- 免驱动，用 `#000000` 纯黑窗口盖住屏幕。
- 支持多屏单独选择。只遮副屏时，不抢焦点，不拦截键鼠，主屏照常使用。
- 可选压低屏幕亮度（退出自动还原）和低亮度定时换位置的时钟（防止时钟自己烧屏）。
- **防误触**：全屏遮罩下普通按键和点击无效，需要长按 `Esc` 1.5 秒或按快捷键退出，防止误碰或猫踩键盘。
- **紧急退出**：任何情况下按 `Ctrl + Alt + Esc` 都会立刻退出并恢复状态，不拦截 `Ctrl + Alt + Del` 和 `Win + L`。

### 3. 定时、托盘与语言
- 支持倒计时，到点后自动解除黑屏、睡眠或关机。
- 支持关闭窗口最小化到托盘、右键托盘快捷切换、开机静默启动。
- 支持跟随系统 / 简体中文 / English 实时切换，无需重启。

### 4. 快捷键冲突检测
- 防止不小心把全局开关绑成 `Ctrl + C`，导致整台电脑无法复制。
- 录制和点击检测时都会实际调用系统注册接口探测（错误码 `1409`），遇到冲突会给出原因，并可直接点一下换成空闲按键。

---

## 常见问题

**Q：屏幕黑了之后退不出来怎么办？**
A：按 `Esc`（防误触模式下长按 1.5 秒）、按设定的全局快捷键，或者按 `Ctrl + Alt + Esc`。如果键盘也没了，直接重启电脑，物理屏幕会自动恢复。

**Q：会联网吗？**
A：不会。不检查更新，不上报统计，不需要登录。唯一写入本地的文件是同目录下的 `BlackKeep.config.json`（目录不可写时放到 `%AppData%\BlackKeep`）。

---

## 目录结构

```text
BlackKeep/
├── README.md
├── THIRD_PARTY_NOTICES.md
├── LICENSE
└── windows/                  # Windows PC 版（C# WPF / net48）
    ├── BlackKeep.sln
    ├── src/BlackKeep/
    └── tests/BlackKeep.Tests/
```

---

## 本地构建与测试

环境要求：Windows 10 / 11 + `.NET Framework 4.8` 开发包（.NET SDK 或 Visual Studio 2022/2026）。

```powershell
# 编译 Release
dotnet build windows\BlackKeep.sln -c Release

# 运行测试
.\windows\tests\BlackKeep.Tests\bin\Release\net48\BlackKeep.Tests.exe
```

产物位于：`windows\src\BlackKeep\bin\Release\net48\BlackKeep.exe`。

---

## 致谢

- [VirtualDrivers/Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver)（MIT License，SignPath 签名虚拟显示器驱动，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)）

## 开源协议

[MIT License](LICENSE)
