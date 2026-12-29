using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace SeeMe;

// Only the graph structure is embedded. ORT reads the original verified
// Darknet / Caffe files as external tensors relative to the graph file.
internal sealed class InferenceGraph : IDisposable
{
    readonly InferenceSession _session;
    readonly RunOptions _run;
    readonly string[] _inputs = ["input"];
    readonly long[] _shape;
    public string[] Outputs { get; }

    public InferenceGraph(string directory, string name, int width, int height, int device)
    {
        OrtEnv.Instance().DisableTelemetryEvents();
        _shape = [1, 3, height, width];
        using var options = new SessionOptions
        {
            EnableMemoryPattern = false,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1
        };
        if (device >= 0) options.AppendExecutionProvider_DML(device);
        if (name == "face") options.AddFreeDimensionOverrideByName("height", height);

        using var graph = typeof(InferenceGraph).Assembly.GetManifestResourceStream($"SeeMe.Graphs.{name}.onnx")
            ?? throw new InvalidDataException($"Missing graph for {name}.");
        string path = Path.Combine(directory, $".{name}-{Guid.NewGuid():N}.onnx");
        InferenceSession? session = null;
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                graph.CopyTo(file);
            try { session = new InferenceSession(path, options); }
            finally { File.Delete(path); }
            Outputs = session.OutputNames.ToArray();
            _run = new RunOptions();
            _session = session;
        }
        catch { session?.Dispose(); throw; }
    }

    public IDisposableReadOnlyCollection<OrtValue> Run(Mat blob)
    {
        if (blob.Type() != MatType.CV_32FC1 || !blob.IsContinuous() ||
            blob.Dims != 4 || blob.Size(0) != 1 || blob.Size(1) != 3 ||
            blob.Size(2) != _shape[2] || blob.Size(3) != _shape[3])
            throw new ArgumentException("Unexpected detector input shape.");
        using var input = OrtValue.CreateTensorValueWithData(OrtMemoryInfo.DefaultInstance,
            TensorElementType.Float, _shape, blob.Data, blob.Total() * sizeof(float));
        var result = _session.Run(_run, _inputs, [input], Outputs);
        GC.KeepAlive(blob);
        return result;
    }

    public void Dispose()
    {
        _session.Dispose();
        _run.Dispose();
    }
}
