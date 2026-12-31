<p align="center">
  <img src="docs/see-me.svg" alt="See Me • Step away to pause. Come back to play." width="100%">
</p>

<p align="center">
  <a href="https://github.com/Telrik/see-me/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/Telrik/see-me?color=6269d9&amp;label=Windows%20x64"></a>
  <a href="https://github.com/Telrik/see-me/actions/workflows/windows.yml"><img alt="Windows tests" src="https://github.com/Telrik/see-me/actions/workflows/windows.yml/badge.svg"></a>
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-396750"></a>
</p>

<p align="center">
  <strong><a href="https://github.com/Telrik/see-me/releases/latest/download/see-me.exe">Download See Me for Windows</a></strong>
  &nbsp; · &nbsp; <a href="docs/README.ru.md">По-русски</a>
  &nbsp; · &nbsp; <a href="PRIVACY.md">Privacy</a>
  &nbsp; · &nbsp; <a href="docs/development.md">Build from source</a>
</p>

**See Me** pauses a video or song when you leave your desk and resumes it when you return. It looks for a face or body using your webcam and controls playback through Windows media sessions. Camera frames stay on your PC.

## Get started

1. Download [`see-me.exe`](https://github.com/Telrik/see-me/releases/latest/download/see-me.exe) and open it on Windows 10 or 11 x64. The .NET runtime is included.
2. Choose a camera and press **Start**. The first start downloads about 120 MB of models. Later starts reuse verified local copies.
3. Start playback in a compatible browser or player. Wait until the dashboard detects you, then step away.
4. Minimize the window to keep detection running. Double-click the tray icon to return. Choose **Stop** to release the camera, or right-click the tray icon and choose **Exit See Me** to quit.

<p align="center"><img src="docs/dashboard.png" width="900" alt="See Me dashboard before capture, with the camera selector, detection signals, head pose and activity panels"></p>

## How playback works

| What happens | What See Me does |
| --- | --- |
| You start with an empty chair | Waits until it has detected someone at least once. |
| You glance away or hide your face | Checks for a body before treating the frame as empty. |
| You leave while media is playing | Requests pause after 1.5 continuous seconds without a face or body. Detecting either resets the timer. |
| You return | Requires at least 4 continuous seconds of presence before resuming a session it paused. An empty frame or camera interruption restarts the count. |
| The camera disconnects | Suspends playback decisions while the stream is unavailable. |

**Learn empty room** gives you eight seconds to leave the frame. It stores a blurred grayscale reference for the dashboard. Playback uses fresh face and body checks independently of the dashboard's visual smoothing.

The dashboard also shows head direction and hand gestures. In the tray, See Me skips these visual effects and avoids rendering unused previews. It periodically checks the scene again even when nothing has moved.

## Hardware acceleration

See Me tries DirectML for face and person detection. The **Activity** log shows which backend each detector uses. On unsupported hardware or a failed accuracy check, that detector switches to OpenCV. Both paths use the same model files and resolution. You can [select a different adapter or force CPU processing](docs/development.md#optional-settings-for-developers).

## Controls and privacy

**Start with Windows** is enabled by default. The first launch registers See Me to open in the tray when you sign in. Right-click the tray icon to turn it off. If you move the EXE, turn it off first and enable it again from the new location.

**Mute sound when the lid closes** is on by default. See Me mutes active Windows playback devices when you close the laptop lid. When you reopen it, See Me restores sound only on devices it muted. This works even with the camera off. Right-click the tray icon to disable it. Updates preserve your saved choice.

The camera starts **off** on first launch. You can enable these optional features from the tray.

- Start the camera in the tray when you open See Me.
- Save local JPEGs on automatic pause and resume.
- Minimize windows on the primary monitor with **Ctrl+Alt+D** or a click in its bottom-right corner.

Closing the window hides it in the tray. Check [local storage and privacy](PRIVACY.md) for details.

## Compatibility

- A player must expose a Windows media session and accept pause and play commands. Check the **Media** panel if nothing happens.
- Detection is based on presence. Another person can keep playback active. Low light, backlighting and an obstructed camera can affect results.
- If another app has exclusive use of the webcam, close it before starting See Me. When upgrading from ARGUS, exit its tray process first.
- The Windows build is unsigned. Compare its SHA-256 digest with the checksum on the [release page](https://github.com/Telrik/see-me/releases/latest) before running it.

[Build and test](docs/development.md) · [Release notes](CHANGELOG.md) · [Report a bug](https://github.com/Telrik/see-me/issues/new) · [MIT license](LICENSE) · [Third-party notices](THIRD_PARTY.md)
