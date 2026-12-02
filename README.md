# DS1 Death Capture

DS1 Death Capture is a standalone Windows utility for Dark Souls Remastered and Dark Souls Prepare to Die Edition. It watches the foreground game window for the standard red death banner, then saves a screenshot or a short replay. Captures stay on your computer.

## Run on Windows 10 or 11

1. Extract the Windows release to a writable directory.
2. Double-click `DeathCapture.exe`, then return to the game. Use windowed or borderless mode, with the entire game window on one display.
3. Find your files in the `Captures` folder beside the executable. The app interface is in Simplified Chinese. The button marked **打开保存文件夹** opens that folder.

Edit `config.txt` with a text editor, then restart the utility.

| Setting | Effect |
| --- | --- |
| `SaveVideo=0` | Save a PNG showing the death banner. This is the default. |
| `SaveVideo=1` | Save a silent MJPEG AVI replay. |
| `VideoSeconds=3` | Set the replay length to 0.5–30 seconds. Use a period for decimals. |
| `VideoEndBeforeBannerSeconds=0` | Move the replay's end 0–5 seconds earlier than the detected banner. |

The banner appears after the fatal moment. Replay timing is based on the banner. Output is capped at 1280×720, with a video target of 20 FPS. Leaving the game window clears the replay buffer. Replays may be shorter if the available buffered history is shorter than the configured length. Custom death banners and some ring revival messages may be missed.

## Build from source

In the source archive, run `source\build.cmd` from Command Prompt. It uses the Windows .NET Framework C# compiler and puts `DeathCapture.exe` beside `config.txt`. The utility uses Windows Forms and GDI. The build requires no package downloads.

The source and compiled release are provided under the MIT License. See [LICENSE](LICENSE).

The implementation and documentation were generated with OpenAI Codex. Detection was checked against recorded death screens from both editions. PNG output and 3-second and 4.5-second AVI exports were verified on Windows. Live end-to-end testing inside the two games is pending.
