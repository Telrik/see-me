# Third-party components

The [MIT license](LICENSE) applies to See Me's own code. Third-party components keep their original terms. License texts for bundled components are in [notices](notices) and embedded as resources in the Windows executable.

| Component | Source and notices |
| --- | --- |
| .NET and Windows Forms | [Runtime license](notices/dotnet.txt), [Windows Forms license](notices/winforms.txt), [third-party notices](notices/dotnet-third-party.txt) |
| Windows SDK projections | [Microsoft.Windows.SDK.NET.Ref](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.57), © Microsoft Corporation |
| OpenCvSharp4, OpenCvSharp4.Extensions, OpenCvSharp4.runtime.win | [shimat/OpenCvSharp](https://github.com/shimat/opencvsharp), [Apache 2.0](notices/opencv.txt) |
| OpenCV | [OpenCV 4.10](https://github.com/opencv/opencv/tree/4.10.0), [Apache 2.0](notices/opencv.txt) |
| ONNX Runtime 1.24.4 | [Microsoft.ML.OnnxRuntime.DirectML](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime.DirectML/1.24.4), [MIT](notices/onnx-runtime.txt), [third-party notices](notices/onnx-third-party.txt) |
| DirectML 1.15.4 | [Microsoft.AI.DirectML](https://www.nuget.org/packages/Microsoft.AI.DirectML/1.15.4), [license](notices/directml.txt), [third-party notices](notices/directml-third-party.txt) |
| Material Icons font | [Google Material Design Icons](https://github.com/google/material-design-icons), [Apache 2.0](notices/material-icons.txt) |

## Model downloads

The executable fetches models on demand. They are stored separately from the application. [Models.cs](src/Models.cs) lists the exact URLs, expected sizes and checksums.

| Purpose | Upstream |
| --- | --- |
| Frontal face detection | OpenCV [network definition](https://github.com/opencv/opencv/tree/master/samples/dnn/face_detector) and [ResNet-10 weights](https://github.com/opencv/opencv_3rdparty/tree/dnn_samples_face_detector_20170830) |
| Side profile | [OpenCV Haar cascade](https://github.com/opencv/opencv/blob/4.x/data/haarcascades/haarcascade_profileface.xml) |
| Person detection | [AlexeyAB/darknet](https://github.com/AlexeyAB/darknet) YOLOv4-tiny configuration and weights |
| Hand detection | [cansik/yolo-hand-detection](https://github.com/cansik/yolo-hand-detection) Cross Hands YOLOv4-tiny |
| Hand landmarks | [OpenCV MediaPipe hand pose](https://huggingface.co/opencv/handpose_estimation_mediapipe) |
| Face landmarks | [kurnianggoro/GSOC2017](https://github.com/kurnianggoro/GSOC2017) LBF model |

See the upstream projects for model-specific terms. The two [ONNX graphs](src/Graphs) describe the face and person networks and refer to the original model files by name and offset. The repository and the release exclude trained weights.
