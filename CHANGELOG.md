# Release notes

## 1.0.0

First public Windows release of See Me, previously called ARGUS.

- Pause and resume compatible media sessions using local face, body and room detection.
- Keep the camera, event photos, laptop muting and desktop shortcuts off on first launch.
- Switch cameras without blocking the interface while the previous camera releases its handles.
- Reuse MJPEG decoding tables, reject incomplete frames and avoid generating unused tray previews.
- Verify all nine model files before loading them and replace incomplete downloads atomically.
- Package the .NET 10 desktop runtime and native camera support in one x64 executable.

Existing ARGUS data is left in place. Exit ARGUS before starting the See Me camera.
