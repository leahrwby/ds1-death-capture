# DS1 Death Capture

DS1 Death Capture is a standalone Windows utility for Dark Souls Remastered and Dark Souls Prepare to Die Edition. It watches the foreground game window for the standard red death banner, then saves a screenshot or a short replay. Captures stay on your computer.

## Run on Windows 10 or 11

1. Extract the Windows release to a writable directory.
2. Double-click `DeathCapture.exe`, then return to the game. Use windowed or borderless mode, with the entire game window on one display.
3. Find your files in the `Captures` folder beside the executable. The app interface is in Simplified Chinese. The button marked **打开保存文件夹** opens that folder.

Edit `config.txt` with a text editor, then restart the utility.

| Setting | Effect |
| --- | --- |
| `SaveVideo=0` | Save a PNG showing the death banner. |
| `SaveVideo=1` | Save a silent MJPEG AVI replay. This is the default. |
| `VideoSeconds=10` | Set the lead-in to 0.5–30 seconds. Use a period for decimals. |
| `VideoUntilBannerEnds=1` | Include the death banner and its fade. Set to `0` to save just the lead-in. |
| `VideoEndBeforeBannerSeconds=0` | With `VideoUntilBannerEnds=0`, move the replay's end 0–5 seconds earlier than the detected banner. |

With `VideoUntilBannerEnds=1`, the replay starts 10 seconds before the tool first detects the death banner by default. To cover the fade, the tool waits until the banner has gone undetected for one full second. Recording ends at most 20 seconds after the first detection. If the game loses focus or you close the tool during recording, it saves what it has captured so far.

The banner can appear after the fatal moment. Output is capped at 1280×720, with a video target of 20 FPS. The lead-in can be shorter if the buffered history is shorter than expected. Custom death banners and some ring revival messages may be missed.

If your previous config sets a nonzero `VideoEndBeforeBannerSeconds`, add `VideoUntilBannerEnds=1` to include the full death screen.

## Build from source

In the source archive, run `source\build.cmd` from Command Prompt. It uses the Windows .NET Framework C# compiler and puts `DeathCapture.exe` beside `config.txt`. The utility uses Windows Forms and GDI. The build requires no package downloads.

The source and compiled release are provided under the MIT License. See [LICENSE](LICENSE).

The implementation and documentation were generated with OpenAI Codex. Detection was checked against recorded death screens from both editions. PNG output and AVI clips spanning the lead-in, banner, and fade-out were verified on Windows. Live end-to-end testing inside the games is pending.

For questions, contact leahwing666@gmail.com.
