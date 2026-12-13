# 屏保与壁纸

1. 这是什么：电脑空闲六分钟后在实体显示器上显示彩色泡泡，也能设置选定的雨林黑猫壁纸和锁屏图片。
2. 我怎么用：让 AI 安装并启用；平时等它自动出现，需要立即启动时按 `Ctrl+Win+E`，换壁纸或停用也可以找 AI。
3. 怎么知道它正常：实体屏上能看到泡泡在壁纸上运动。背景默认是河道、桥和小船的 The Green River，桌面换图不会跟着换。启动时原场景不可用或一直灰屏，会先换成同一作品的静态预览图，最后才用 Windows 壁纸。动鼠标、按键盘或操作 XInput 手柄都能退出，有效的手柄输入会重置闲置计时，手柄连着不动不会。壁纸和锁屏图片也要亲眼确认。
4. 坏了怎么提醒我：托盘图标里能看最近失败，没有自动提醒，出问题直接跟 AI 说。
5. 让 AI 做什么：检查屏保和壁纸、排查异常、停用或换机恢复；保留现有的动态壁纸软件。

不发安装包：按 [产品说明](docs/product-design.md) 从源码安装当前版本。

默认运行 `pwsh -NoProfile -File .\scripts\Install-EmeraldVeil.ps1 -Action Install` 会先用 .NET 10 SDK 构建当前源码再安装；显式指定 `-SourcePath` 时直接使用该文件。

安装与产品约定见 [产品说明](docs/product-design.md)，壁纸恢复见 [壁纸说明](docs/windows-background.md)，AI 维护规则见 [AGENTS.md](AGENTS.md)。
