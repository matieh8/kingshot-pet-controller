# Kingshot Pet Controller v2

Automates pet refinement in Kingshot through ADB on a 540x960 emulator. This is the restructured
version of the original controller: same screen logic, split into testable pieces, faster capture
and input, structured output, and a UI that shows live progress.

## Layout

| Path | What it is |
|---|---|
| `src/Controller` | The automation (console exe `KingshotPetController.exe`). |
| `src/Ui` | The WinForms front end (`KingshotPetControllerUi.exe`). |
| `tests/Detection.Tests` | xunit tests that run the detector against real frames in `fixtures/`. |
| `fixtures/` | Saved emulator frames with known readings. Add one whenever detection misreads a screen. |
| `publish.ps1` | Runs the tests, then builds both apps as single-file exes into `dist/`. |

## Download / 下载

**[KingshotPetController-Setup.exe (latest release)](https://github.com/matieh8/kingshot-pet-controller/releases/latest)**
installs everything (app, controller, .NET runtime, Help page, Setup Guide). No .NET needed.
Quick start below. / 下载上面的安装程序并运行即可，无需安装 .NET。快速上手见下文。

## Sharing with teammates / 分享给队友

Build the installer and send the single file it produces (or send the release link above):

```powershell
.\publish.ps1 -Installer      # -> dist\KingshotPetController-Setup.exe (about 130 MB, needs no .NET)
```

**Teammate quick start (English)**

1. Install an Android emulator (MuMu Player or LDPlayer), install Kingshot in it, and set the emulator
   display to a **portrait 9:16** size: 540 x 960 is recommended (fastest); 720 x 1280 and 1080 x 1920
   also work. Widescreen or tablet sizes do not. Open the pet screen.
2. Run `KingshotPetController-Setup.exe`. It installs to your user folder (no admin rights) and puts
   a shortcut on the Desktop and in the Start Menu.
3. Start the app with the emulator running. It finds the emulator's adb and device by itself on the
   first launch (MuMu, LDPlayer, BlueStacks, Nox and MEmu are recognised); the **Detect emulator**
   button on the **Settings** page does the same at any time. The language can be changed there too;
   the app starts in Chinese on a Chinese Windows.
4. On the **Diagnostics** page press **Probe screen** to check that the six stats are read correctly.
5. Set the plan on the **Plan** page and press **Start** on the **Run** page.

**队友快速上手（中文）**

1. 安装安卓模拟器（MuMu 模拟器或雷电模拟器），在模拟器中安装 Kingshot，将模拟器分辨率设为**竖屏 9:16**：
   推荐 540 x 960（最快），720 x 1280 和 1080 x 1920 也可以；宽屏或平板尺寸不行。打开宠物界面。
2. 运行 `KingshotPetController-Setup.exe`。程序安装到当前用户目录（无需管理员权限），并在桌面和开始菜单创建快捷方式。
3. 先启动模拟器，再启动本程序。首次启动时程序会自动查找模拟器的 adb 和设备（支持 MuMu、雷电、BlueStacks、夜神、逍遥）；
   之后也可随时点击**设置**页的**检测模拟器**。语言也可在此切换；中文 Windows 上默认显示中文。
4. 在**诊断**页点击**探测屏幕**，确认六项属性能被正确读取。
5. 在**计划**页设置方案，然后在**运行**页点击**开始**。

Uninstall: run `Uninstall.cmd` in the install folder (`%LocalAppData%\Programs\KingshotPetController`).

## Build and run

```powershell
.\publish.ps1            # tests + single-file build into .\dist (needs .NET 7 Desktop Runtime)
.\publish.ps1 -SelfContained   # bundles the runtime (bigger, runs anywhere)
```

Then start `dist\KingshotPetControllerUi.exe`. Settings are read from the same
`%AppData%\KingshotPetController\settings.ini` the previous version used.

Logs and diagnostic frames go to `%LocalAppData%\KingshotPetController\logs` and `...\diagnostics`
(the Logs and Diagnostics buttons open them).

## What changed from v1

- **Device check cached.** `adb devices` runs once, not before every screenshot.
- **Raw screencap.** Frames come over uncompressed; no PNG encode on the device or decode on the PC.
  Falls back to PNG automatically if the device does not support it.
- **Persistent tap shell.** One `adb shell` session handles all taps instead of a process per tap.
- **Polling instead of sleeps.** After each tap the controller captures until the expected screen
  appears (bounded by a timeout), and reuses frames between steps.
- **LockBits pixel access.** Detection reads from a byte buffer, not `GetPixel`.
- **Diagnostics.** Frames the detector could not read are saved as PNGs (capped at 200).
- **Fixture tests.** `dotnet test` checks the detector against saved frames; `publish.ps1` refuses
  to publish if they fail.
- **OCR confirmation.** Windows' built-in OCR reads "17.04%/17.4%" to confirm MAX exactly and reads
  the stone counter. Turn it off in the UI if the language pack is missing.
- **Stone floor.** Stop safely when the stone count reaches a number you choose.
- **Graceful stop.** Stop finishes the current step before exiting; the UI kills the process only if
  it does not exit within 12 seconds.
- **Structured events.** The controller emits one JSON object per line (`--json`); the UI parses
  them for phase, pet, target, progress, ETA, stones left and per-stat attempt counts.
- **Log files** for every run, Telegram screenshots on errors, Telegram token passed through an
  environment variable instead of the command line.
- **Single-file publish**, and a solution with three projects instead of one long file.

## Capture speed and stone accounting (December 2026)

Measured on MuMu Player at 540 x 960, and checked against the on-screen stone counter on live runs.

- **Screenshots over the adb server socket.** Frames are requested straight from the adb server on
  `127.0.0.1:5037` (`ANDROID_ADB_SERVER_PORT` is honoured) instead of starting `adb.exe` for every
  capture. A warm capture went from about 112 ms to about 89 ms; the rest is the emulator's own
  `screencap` (about 49 ms) and moving 2 MB out of it. If the socket fails three times while the
  old path works, the run falls back to `adb.exe` and logs a warning.
- **No second frame copy.** The raw screenshot is converted to BGRA in place.
- **Cropped OCR.** Only the text region (plus a small margin for the scaling filter) is turned into
  a bitmap, not the whole frame.
- **Retries are really verified.** The result screen never holds still (the pet moves, MAX bars
  shimmer), so comparing a large area "before and after" always reported a change and a Retry the
  game ignored was still counted. The check now compares only the per-row change figures and the
  overall power change, waits for a roll to finish drawing before reading it, and taps Retry again
  when the same roll is still showing (`Retry tap was not registered` in the log).
- **Stones are counted where they are spent.** One stone per Refine from the pet screen and one per
  confirmed Retry. Replace keeps the roll already paid for and is not counted. On a 45-stone test
  run the count matched the counter exactly (drift 0); before, it ran about 25–30% high.
- **The stone floor stops on the floor.** The counter is read every 20 attempts when far from the
  floor, more often as it gets close, and on every attempt next to it; the run stops when the
  counter reaches the floor rather than after it has dropped below. Above 10,000 the game shows
  the counter in hundreds, so the floor is only that precise there.
- **Pace.** `Max stones / hour` is unchanged (default 4,200). The faster capture is used for
  the extra verification inside each roll, not for more rolls per hour.

Known and not changed: a pet found with a result screen left open from an earlier run is cleared by
rolling again, which costs a stone; and a run that stops mid-roll leaves that screen open.

## Probe

The **Probe screen** button (or `KingshotPetController.exe --probe`) captures one frame, prints what
the pixel detector and OCR see for every row plus the stone count, saves the frame to the
diagnostics folder, and exits without tapping anything. Use it to check detection before a run.
It also times 20 warm captures and says which path they used (`adb server socket` or
`adb.exe process`), which is the quickest way to compare capture speed between builds or emulators.

## Modes

- **Priority mode**: refine the six stats in priority order on the current pet.
- **Auto chain**: overall refinement, then priority refinement, on every pet in the chain.
- **Auto chain + promote priority**: phase 1 refines priority items 1–3 on every pet; phase 2 returns
  to pet 1 and refines items 4–6.
- **Auto chain + promote 3 stats**: chain over every pet for Infantry Health, Archer Lethality and
  Cavalry Lethality only.

## Version control

Source lives at https://github.com/matieh8/kingshot-pet-controller. After a change:

```powershell
git add .
git commit -m "describe the change"
git push
```

To publish a new installer: `.\publish.ps1 -Installer`, then
`gh release create vX.Y.Z "dist\KingshotPetController-Setup.exe" "dist\Setup Guide.html"`.
