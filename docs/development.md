# Building See Me

Use Windows x64 with PowerShell and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The SDK feature band is pinned in [global.json](../global.json). Clone the repository into a short path to avoid native tool path limits.

```powershell
git clone https://github.com/Telrik/see-me.git
Set-Location see-me
.\scripts\build.ps1
```

The script restores locked NuGet packages, runs the tests, publishes a self-contained Windows executable and checks that it can load the embedded resources and OpenCV. It writes `artifacts\win-x64\see-me.exe` and `see-me.exe.sha256`. The program extracts its native OpenCV, DirectML and ONNX Runtime libraries into the .NET bundle cache on first launch.

### Testing

```powershell
# Include the model integration test, with a separate 120 MB cache
.\scripts\build.ps1 -WithModels

# Run the test suite without publishing
dotnet test tests\SeeMe.Tests.csproj -c Release

# Recreate the screenshot using an offline WinForms preview
$env:SEE_ME_SCREENSHOT = Join-Path $PWD 'docs\dashboard.png'
dotnet test tests\SeeMe.Tests.csproj -c Release --filter DashboardRenders
Remove-Item Env:\SEE_ME_SCREENSHOT
```

By default one integration test is skipped. With `-WithModels`, it checks all nine model files, loads the OpenCV detectors and runs the neural networks on generated input. It also runs both ONNX graphs on the CPU and checks that the published executable can process a synthetic frame from the verified model cache. Set `SEE_ME_INFERENCE=directml` before the build to require the DirectML tests on a compatible machine. The test suite does not need a camera, a logged-in media player or a laptop lid. The Windows workflow can also run this check manually with **with_models** enabled.

For a hardware check, test pause and resume in a player that exposes Windows media controls. Verify manual pause, camera switching, laptop lid recovery, and stopping from the main window. Check the activity log after disconnecting and reconnecting the webcam.

### Where to work

| Area | Source |
| --- | --- |
| Window, tray and preferences | [MainForm](../src/MainForm.cs), [Material controls](../src/MainForm.M3.cs), [Preferences](../src/Preferences.cs) |
| Camera lifetime and reconnects | [Session](../src/MainForm.Session.cs), [MJPEG reader](../src/MjpgCamera.cs), [JPEG validation](../src/JpegCheck.cs) |
| Presence and gesture detection | [Capture loop](../src/MainForm.Capture.cs), [Vision](../src/MainForm.Vision.cs), [Detection models](../src/DetectionModels.cs) |
| Model checks and downloads | [Model list](../src/Models.cs), [Model store](../src/ModelStore.cs) |
| Media timing and Windows integration | [Media policy](../src/MediaPolicy.cs), [Media sessions](../src/MainForm.Media.cs), [Laptop lid](../src/MainForm.Lid.cs) |

The capture worker owns the native camera handles and releases them after its loop exits. A new session waits for cleanup. Only one preview bitmap can be waiting for the UI. In the tray, the default path skips preview conversion, pose estimation and gesture detection.

During playback and return confirmation, the worker targets a sample every 250 ms or the configured interval if shorter. Every empty face result gets a body check. After seeing a person, See Me requires 1.5 seconds of consecutive empty samples to pause active playback. Resume requires at least 4 seconds of consecutive positive samples. Both timers use the monotonic clock and restart on a change in detection, a failed read, a camera switch or a gap over 1 second. Preview holds and background occupancy never advance the media timer.

### Inference and fallback

The [presence detector](../src/PresenceDetector.cs) keeps the BGR face input at 640 pixels wide and the RGB person input at 416 × 416 after letterboxing. It reads FP32 weights directly from the original Caffe and Darknet files. The [SSD decoder](../src/FaceInference.cs) uses OpenCV for prior boxes and non-maximum suppression. The [YOLO decoder](../src/PersonInference.cs) keeps the original Region score calculation.

The [guard](../src/InferenceGuard.cs) checks the first result and repeats the check every 120 runs or sooner near a decision boundary. It uses the original OpenCV result on those frames. A different detection level, a different box count, a coordinate difference over one pixel or a score difference over 0.001 disables acceleration for that detector for the rest of the capture session.

The capture worker owns the [detection models](../src/DetectionModels.cs). It loads hand, pose, face landmark and side-profile models on first use and releases them when the dashboard is hidden. After two seconds without a reference check, an accelerated detector drops its OpenCV network. The next check reloads it from the local model cache. OpenCV fallback and CPU-only detection keep active networks resident. Stopping the camera disposes all detector sessions before another capture worker starts.

The [frame cache](../src/DetectionFrame.cs) reuses network results for byte-identical images. Outside active playback and return confirmation, the low-motion filter in tray mode refreshes after five seconds. Movement after an extended absence triggers up to four extra looks at 250 ms intervals.

### Rebuilding the network layouts

The two small files in `src/Graphs` are embedded into the app. Their external tensor offsets depend on the exact models in `src/Models.cs`. Regenerate them only when maintaining the graphs. A normal build needs no Python installation. In a separate Python environment with a populated test cache, run

```powershell
python -m pip install onnx==1.19.1 opencv-python-headless==4.10.0.84
python scripts/export_graphs.py artifacts/test-models
git diff --stat -- src/Graphs
```

### Optional settings for developers

Set environment variables before launching the executable. The application uses its own defaults if no overrides are set.

| Variable | Effect |
| --- | --- |
| `SEE_ME_VISIBLE_MS`, `SEE_ME_HIDDEN_MS` | Sampling interval in milliseconds, normally 1000. Values are clamped to 50–5000. |
| `SEE_ME_CAM_W`, `SEE_ME_CAM_H` | Preferred camera size, normally 1280 × 720. |
| `SEE_ME_CAM_FPS` | Request a specific frame rate from the DirectShow fallback. |
| `SEE_ME_CAM_YUY2=1` | Leave the fallback camera format at the driver default instead of requesting MJPEG. |
| `SEE_ME_INFERENCE` | `directml` (default), `onnx-cpu` for the CPU provider, or `opencv` for the original implementation. |
| `SEE_ME_DML_DEVICE` | DirectML adapter index, normally 0. The Activity log shows which backend is in use. |
| `SEE_ME_GPU=1` or `2` | Legacy override when SEE_ME_INFERENCE is unset. Request OpenCL or OpenCL FP16 for face and body detection. Device support varies. |
| `SEE_ME_LOG=1` | Write local diagnostics. See [Privacy](../PRIVACY.md) before sharing anything. |

When updating models, verify the upstream file and update its byte count and SHA-256 digest in `Models.cs`. Run the integration test with an empty test cache before publishing.
