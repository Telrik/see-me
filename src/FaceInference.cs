using System.Text;
using System.Text.RegularExpressions;
using OpenCvSharp;
using OpenCvSharp.Dnn;

namespace SeeMe;

internal sealed class FaceInference : IDisposable
{
    readonly InferenceGraph _graph;
    readonly Net _decoder;
    public int Height { get; }

    public FaceInference(string directory, int height, int device)
    {
        Height = height;
        _graph = new(directory, "face", 640, height, device);
        try
        {
            var definition = File.ReadAllText(Path.Combine(directory, Models.FaceProto.File));
            var head = DecoderDefinition(definition, _graph.Outputs);
            _decoder = CvDnn.ReadNetFromCaffe(Encoding.UTF8.GetBytes(head), Array.Empty<byte>())
                ?? throw new InvalidDataException("Cannot load SSD decoder.");
        }
        catch { _graph.Dispose(); throw; }
    }

    // Keep OpenCV's exact anchor generation, confidence filtering, clipping and NMS.
    // PriorBox only needs the spatial shape, which the location maps share with
    // the original feature maps. All filter parameters come from deploy.prototxt.
    static string DecoderDefinition(string definition, string[] outputs)
    {
        var text = new StringBuilder("input: \"data\"\n");
        foreach (var name in outputs) text.AppendLine($"input: \"{name}\"");
        foreach (var layer in definition.Split("layer {").Skip(1))
        {
            string type = Regex.Match(layer, "type: \"(\\w+)\"").Groups[1].Value;
            if (type is not ("Permute" or "Flatten" or "PriorBox" or "Concat" or "Reshape" or "Softmax" or "DetectionOutput")) continue;
            var body = layer;
            if (type == "PriorBox")
            {
                var prefix = Regex.Match(layer, "name: \"(\\w+)_mbox_priorbox\"").Groups[1].Value;
                body = new Regex("bottom: \"\\w+\"").Replace(layer, $"bottom: \"{prefix}_mbox_loc\"", 1);
            }
            text.Append("layer {").Append(body);
        }
        return text.ToString();
    }

    public unsafe Mat Forward(Mat blob)
    {
        using var results = _graph.Run(blob);
        _decoder.SetInput(blob, "data");
        int index = 0;
        foreach (var value in results)
        {
            var dims = Array.ConvertAll(value.GetTensorTypeAndShape().Shape, x => checked((int)x));
            fixed (float* data = value.GetTensorDataAsSpan<float>())
            {
                using var map = Mat.FromPixelData(dims, MatType.CV_32FC1, (IntPtr)data);
                _decoder.SetInput(map, _graph.Outputs[index++]);
            }
        }
        return _decoder.Forward();
    }

    public void Dispose()
    {
        _decoder.Dispose();
        _graph.Dispose();
    }
}
