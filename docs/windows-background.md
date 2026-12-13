# Windows 壁纸与锁屏恢复

当前选用 **雨林黑猫 · 更绿版**的 3840 × 2160 图片，保留用户选定的绿色雨林、苔石和右上角黑猫。所有 Windows 屏幕（包括 VDD）的底层 Windows 桌面壁纸与真正的系统锁屏共用 `assets/verdant-rain-4k.png`。已有 Wallpaper Engine 继续显示自己的内容。本设置入口不修改 Wallpaper Engine，也不安装或启停泡泡程序。泡泡默认固定使用 Wallpaper Engine 创意工坊的 The Green River（2408302288），不随 VDD 当前选图改变。有 VDD 的台式机优先用原版场景，场景不可用或持续灰屏时改用 `%LOCALAPPDATA%\EmeraldVeil\TheGreenRiver.png` 中按屏幕比例渲染的画面。台式机用 3840 × 2160，笔记本用 2880 × 1800。两份都用台式机上该作品的同一套调色，从 Wallpaper Engine 独立窗口取不带泡泡的背景，保留桥和船，铺满各自屏幕。无 VDD 的单屏笔记本有这张图就直接等比居中显示，打开 Wallpaper Engine 也不会改用另一套配色或裁掉画面。最终兜底用这里配置的 Windows 壁纸。换机时复制与目标屏幕比例一致的那份图到同一位置，比例变了就按新比例从原场景重新渲染，使用 Wallpaper Engine 时还需恢复该作品。仓库不附带作品或渲染图。

该静态图只定义 Windows 壁纸与锁屏基线；更换静态图片不需要重建 Emerald Veil。来源尺寸与处理方式记录在选图清单中，不把放大后的尺寸当作原生生成分辨率。已终止的动态雨幕实验只保留 `experiments/verdant-rain/ART_DIRECTION.md` 中的方向与结论，运行时不使用实验代码或旧原画。PNG 是 sRGB SDR，未宣称 HDR 或 10 位输出。

## 现在恢复或换机

下载或克隆本仓库，在项目目录中运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Set-WindowsBackground.ps1 -Action Apply
```

同一条命令既用于第一次设置，也用于以后恢复。只需 Windows 自带的 64 位 Windows PowerShell；从 PowerShell 7 启动也会自动调用它。无需管理员权限、SDK、Wallpaper Engine 或原电脑的盘符与用户名。

恢复需要保留同一项目目录下的三个文件：

- `scripts/Set-WindowsBackground.ps1`
- `assets/windows-background.json`：选图、校验值、来源尺寸和处理方式。
- `assets/verdant-rain-4k.png`：已验收静帧，直接使用，不重新生成。

需要应用时，脚本把静帧复制到当前用户“图片”已知文件夹下的 `EmeraldVeil` 子目录，因此设置后搬动项目目录不影响当前壁纸。它通过 Windows 桌面接口和锁屏接口设置图片，明确选择固定图片模式，并通过 `IDesktopWallpaper` 设置共同底图、清除每屏旧选图，逐块回读已连接显示器及 Windows 仍记得的离线显示器。VDD 无需固定设备编号，也不改变显示器连接或排列。所有屏幕的图像内容、固定模式以及锁屏均正确时跳过；已有副本（包括旧版 `%LOCALAPPDATA%\EmeraldVeil\windows-background` 中的副本）只要可读取且 SHA256 符合选图清单，就不因保存位置不同而重设。确有漂移才重设，并使用新输入文件名避免 Windows 缓存旧图。

只检查而不改动：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Set-WindowsBackground.ps1 -Action Verify
```

所有屏幕与锁屏都符合选图时返回 `status: verified` 和退出码 0；`desktop.monitors` 列出每块屏幕的连接状态、路径和匹配结果，否则返回漂移或实际系统错误。连接状态通过当前会话的显示设备接口核对，不依赖离线屏可能报错的矩形查询；Windows 记住的离线屏仍逐块读取并校验壁纸。桌面共同底图和每屏图片均校验 SHA256。锁屏以系统当前图像流的解码画面为准，沿用平均色差不超过 3 的重编码容差；原始路径仅作诊断，不要求仍存在或位于项目图片目录。任一桌面图片不符、锁屏画面不符或固定图片模式改变都仍返回漂移。系统接口回读不等于实际进入锁屏后的视觉验收；脚本不会锁定电脑。

## 原设置与现有应用

第一次应用前，在 `%LOCALAPPDATA%\EmeraldVeil\windows-background` 中保留 `before-first-apply.json`、原桌面图（可读取时）、每屏原图和原锁屏图片。已有记录仅补录此前没有采集的每屏设置，不覆盖原恢复信息。需要撤回时可在 Windows“设置 → 个性化”选回记录中的原图；这些机器私有记录不进入仓库，也不需要带到新电脑。

Wallpaper Engine 的动画可以覆盖 Windows 底图，属于预期行为。它的“覆盖系统壁纸”或“覆盖锁屏图”也可能更换原始路径；图片内容仍符合选图时核验通过，内容确实改变时才报漂移。本脚本不改它的开关，也不在后台争抢。需要恢复选图内容时重新运行 `Apply`。本入口不增加开机项、服务或定时任务。

泡泡的“仅实体桌面屏”策略不改变本入口：VDD 静态底图仍参加逐屏校验。静态壁纸、系统锁屏和自动泡泡是不同功能，不显示自动泡泡不表示撤销该屏幕壁纸。
