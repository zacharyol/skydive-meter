# Skydive Meter

**How much of your week goes to Skydive, even between tasks?** Keep a small, movable Windows overlay beside your work. See task time, background listening and the latest shared weekly balance at a glance.

[**Download for Windows x64**](https://github.com/zacharyol/skydive-meter/releases/latest/download/SkydiveMeter-Public-Windows.zip) · [Release notes](https://github.com/zacharyol/skydive-meter/releases/latest) · [Read the source](Meter.cs)

<img align="right" width="320" src="demo.png" alt="Skydive Meter with simulated usage, including three minutes of listening outside tasks and 62 percent of the shared week left">

## What the numbers mean

The screenshot uses **simulated data**. In this example, nine minutes of tasks plus three minutes of listening outside tasks add up to twelve minutes. Listening during a task counts once.

- **GPT** shows token counts from locally logged desktop conversations, including cached input.
- **Skydive** combines task timestamps and microphone activity. Token, credit, dollar and weekly estimates depend on the rates you choose.
- **Shared weekly** shows the last reported account balance and reading time. It can lag. The green bar shows what remains.

The overlay runs locally. No meter login, API key, audio recording or telemetry.

<br clear="right">

## Get started

1. Extract the [Windows ZIP](https://github.com/zacharyol/skydive-meter/releases/latest/download/SkydiveMeter-Public-Windows.zip) and open **SkydiveMeter.exe**. The build is unsigned. You can also compile it below.
2. Drag the left side of the title bar to move the overlay. It remembers its position.
3. Open **Rates** to review the example assumptions. Changes apply to the displayed history.
4. Check the microphone indicator while Skydive is listening. If Windows attributes the mic to another process, use the manual timer.

Designed for Windows x64 with .NET Framework 4.8 and compatible local desktop logs. Missing data can mean the app version or log format differs.

## How calibration works

The meter looks for changes in the shared weekly percentage during Skydive activity. It discards intervals with detected local GPT activity and waits 90 seconds afterward. It needs at least 60 seconds of activity and a two-percentage-point change within four hours. When automatic readings are sparse, use **Calibrate** to enter the weekly percentage **left** before and after a session.

Calibration adjusts the weekly time estimate. Exact Skydive tokens and charges remain unknown. Rounded readings, missed microphone activity, stale tasks and usage on other devices can affect the estimate.

## Privacy and removal

The meter reads local session logs, task records, quota headers and process-level microphone status. Logs can contain private content. Accounts sharing a Windows profile may have mixed histories. Settings, position, listening timestamps and calibration totals stay under `%LOCALAPPDATA%\SkydiveMeterPublic`. Exit and remove that folder and the extracted files to uninstall. [Detailed data sources and limitations](README.txt)

## Build from source

From the repository folder in Windows PowerShell with .NET Framework 4.8 installed, run

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /debug- /optimize+ /target:winexe /out:SkydiveMeter.exe Meter.cs
```

## Help improve detection

Does the indicator switch when Skydive starts and stops listening? [Report what you observed](https://github.com/zacharyol/skydive-meter/issues/new) with your Windows version and desktop app version. Please omit logs, account identifiers and personal screenshots.

Independent community project. Unaffiliated with OpenAI.
