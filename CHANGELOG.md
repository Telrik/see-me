# Release notes

## 1.1.5

- Enable **Mute sound when the lid closes** by default. See Me restores only the playback devices it muted. Saved choices, including an explicit opt-out, are preserved.

## 1.1.4

- Wait for 1.5 seconds of continuous absence before pausing so brief obstructions do not interrupt playback. Resume still requires four continuous seconds in view.

## 1.1.3

- Pause on the first valid frame without a face or body after someone has been seen. Check about four times per second while playing.
- Resume only after at least four seconds of uninterrupted presence. An empty frame or camera interruption restarts the wait.

## 1.1.2

- Load gesture, side-profile and landmark models only when the dashboard needs them. Returning to the tray releases them.
- Release idle OpenCV reference networks between accelerated checks. CPU detection and fallback retain the networks they need.
- Free detector sessions when capture stops, including on camera changes. Detection thresholds, model weights and the verification schedule are unchanged.

## 1.1.1

- Open See Me in the tray at Windows sign-in by default. The tray menu has a separate **Start with Windows** checkbox.
- Preserve the user's choice after startup is turned off or its entry is removed. Starting the camera still requires a separate opt-in.

## 1.1.0

- Run face and person detection on a DirectML adapter through ONNX Runtime. Both detectors keep the original weights, input sizes and decision thresholds.
- Check the first prediction, periodic samples and borderline scores against OpenCV. If an adapter fails or disagrees, the affected detector uses OpenCV for the rest of the session.
- Reuse results for identical frames and briefly sample more often when movement returns to an empty room. The pause and resume delays stay the same.
- Show the active backend for each detector in Activity. An offline self-test can now exercise both detectors inside the published executable.

## 1.0.0

First public Windows release of See Me, previously called ARGUS.

- Pause and resume compatible media sessions using local face, body and room detection.
- Keep the camera, event photos, laptop muting and desktop shortcuts off on first launch.
- Switch cameras without blocking the interface while the previous camera releases its handles.
- Reuse MJPEG decoding tables, reject incomplete frames and avoid generating unused tray previews.
- Verify all nine model files before loading them and replace incomplete downloads atomically.
- Package the .NET 10 desktop runtime and native camera support in one x64 executable.

Existing ARGUS data is left in place. Exit ARGUS before starting the See Me camera.
