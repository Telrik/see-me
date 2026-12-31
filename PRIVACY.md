# Camera and local storage

See Me runs detection on your PC. It does not identify people by name, upload frames, record microphone audio or send usage analytics. Other people in the frame can count as present.

## Windows sign-in

**Start with Windows** defaults to on for the current account. The first launch registers the quoted path to the EXE with the `--tray` argument as `SeeMe` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Turning it off in the tray removes this entry. The `StartupInitialized` marker under `HKCU\Software\SeeMe` keeps the default from being applied again. These registry settings are independent of camera permission and the data folder.

## Laptop lid and sound

**Mute sound when the lid closes** is on by default and works independently of the camera. See Me stores the identifiers of playback devices it muted in `lid_muted.txt` so it can restore them when the lid opens. You can turn the feature off in the tray menu. Updates preserve your saved choice.

## When the camera runs

On first launch the window lists available cameras. **Start** opens the selected camera after the model files are ready. If you enable **Start camera in tray on launch**, opening See Me starts that process automatically. Minimizing or closing the window leaves it running in the tray. Use **Stop** or **Exit See Me** to release the camera.

## Files on disk

See Me uses `%LOCALAPPDATA%\SeeMe` for the current Windows account.

| File | When it is created |
| --- | --- |
| `settings.json` | You change a preference. |
| [Detection models](src/Models.cs) | You start detection. Missing or invalid files are fetched again. |
| Temporary .onnx files | During initialization, ONNX Runtime reads network layouts beside the verified model files. These layouts contain no camera frames. See Me removes the temporary files after loading. |
| `empty_ref.png` | You choose **Learn empty room**. This is a blurred grayscale image and may still reveal room details. |
| `snaps\*.jpg` | You explicitly enable event photos and See Me pauses or resumes media. These may show faces, other people, or your surroundings. |
| `diagnostics.csv` | You enable diagnostic logging with `SEE_ME_LOG=1`. This file includes timestamps, detection statistics and state labels. |
| `pause.wav`, `resume.wav` | Local notification sounds are generated at setup. |
| `lid_muted.txt`, `lid_paused.txt` | Pending laptop-lid actions are recorded for recovery. Device identifiers can appear here. |

Event photos and diagnostic logs have no automatic expiry. Turning the options off prevents new files and leaves earlier ones in place. Exit See Me before deleting files. Delete the entire folder to reset the camera preferences and cached models. Turn off **Start with Windows** before deleting the EXE. Open the laptop lid before resetting so See Me can restore sound.

## Network and Windows controls

The app contacts GitHub, its content hosts and Hugging Face to fetch models. The providers receive ordinary download requests, including your IP address. Each model is checked against its expected size and SHA-256 digest before use. Verified local models work offline.

See Me disables ONNX Runtime telemetry before starting inference. Windows and device drivers have their own diagnostic settings. See the [Microsoft privacy statement](https://privacy.microsoft.com/privacystatement).

Media control uses Windows media sessions. The optional shortcut and corner-click action minimize windows on the primary display. The corner action listens for the left button in the taskbar corner. Mouse positions and keystrokes are not logged.

When reporting a problem, avoid sharing your data directory or an uncropped desktop screenshot.
