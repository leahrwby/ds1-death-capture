# 黑暗之魂 1 · 死亡捕获

这是一款 Windows 10/11 独立工具，面向《黑暗之魂：重制版》和《黑暗之魂：受死版》。它会识别前台游戏画面中的红色死亡提示，并自动保存截图或短片。

## 使用

1. 把 Windows 运行包解压到可写目录。
2. 双击 `DeathCapture.exe`，然后切回游戏。请选择窗口或无边框窗口模式，并让游戏窗口完整位于一台显示器上。
3. 点击「打开保存文件夹」，或直接查看程序旁边的 `Captures` 目录。

用记事本编辑 `config.txt`，保存后重启工具。

| 设置 | 效果 |
| --- | --- |
| `SaveVideo=0` | 保存带死亡提示的 PNG 截图。 |
| `SaveVideo=1` | 默认保存无声 MJPEG AVI 视频。 |
| `VideoSeconds=10` | 设定成片总时长，两种录像模式都可填 0.5–30 秒。小数用英文句点。 |
| `VideoUntilBannerEnds=1` | 录到死亡提示淡出。设为 `0` 时在提示出现前结束。 |
| `VideoEndBeforeBannerSeconds=0` | 当 `VideoUntilBannerEnds=0` 时，可将视频的结束点提前 0–5 秒。 |

开启 `VideoUntilBannerEnds=1` 后，默认保存以死亡提示淡出为终点的最后 10 秒。为保留淡出过程，工具会等待提示连续 1 秒未被检测到再结束录制。如果提示一直存在，录制会在首次检测到提示后 20 秒停止。录像期间若切出游戏或关闭工具，视频会结束于最后一帧已捕获的画面。

缓冲画面不足时，`VideoUntilBannerEnds=1` 会在视频开头重复最早捕获的一帧，补足设定时长。若设为 `0`，成片可能短于设定时长。输出最高为 1280×720，视频时长按 20 FPS 四舍五入到整帧。红色提示通常晚于致命一击。替换死亡提示的模组和部分戒指复活提示可能漏记。

如果旧配置把 `VideoEndBeforeBannerSeconds` 设为了非零值，请添加 `VideoUntilBannerEnds=1`，使视频在死亡提示淡出后结束。

## 从源码构建

解压源码包后，从命令提示符运行 `source\build.cmd`。脚本使用 Windows 的 .NET Framework C# 编译器，在 `config.txt` 旁边生成 `DeathCapture.exe`。

源码和运行包采用 MIT 许可证，详见 [LICENSE](LICENSE)。实现和文档由 OpenAI Codex 生成。已用两版游戏的死亡画面验证识别，并在 Windows 上验证了 PNG 截图和包含预录、死亡提示及淡出的 AVI 输出。游戏内端到端测试尚未完成。

有问题联系 leahwing666@gmail.com
