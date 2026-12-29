using OpenCvSharp;
using OpenCvSharp.Dnn;
using OpenCvSharp.Face;

namespace SeeMe;

internal sealed class DetectionModels : IDisposable
{
    public PresenceDetector Presence { get; private set; } = null!;
    public Net Face { get; private set; } = null!;
    public Net Person { get; private set; } = null!;
    public Net Hand { get; private set; } = null!;
    public Net Pose { get; private set; } = null!;
    public string[] PersonOutputs { get; private set; } = [];
    public string[] HandOutputs { get; private set; } = [];
    public string[] PoseOutputs { get; private set; } = [];
    public CascadeClassifier Profile { get; private set; } = null!;
    public Facemark Facemark { get; private set; } = null!;

    static string[] Outputs(Net net)
    {
        var names = net.GetUnconnectedOutLayersNames().OfType<string>().ToArray();
        return names.Length == 0 ? throw new InvalidDataException("No detection layers found.") : names;
    }

    public static DetectionModels Load(string directory)
    {
        string PathFor(Model model) => Path.Combine(directory, model.File);
        var result = new DetectionModels();
        try
        {
            result.Face = CvDnn.ReadNetFromCaffe(PathFor(Models.FaceProto), PathFor(Models.FaceModel))
                ?? throw new InvalidDataException("Face model unavailable.");
            result.Person = CvDnn.ReadNetFromDarknet(PathFor(Models.PersonCfg), PathFor(Models.PersonWeights))
                ?? throw new InvalidDataException("Person model unavailable.");
            result.PersonOutputs = Outputs(result.Person);
            var mode = Environment.GetEnvironmentVariable("SEE_ME_INFERENCE");
            var legacy = Environment.GetEnvironmentVariable("SEE_ME_GPU");
            var device = PresenceDetector.SelectDevice(mode, Environment.GetEnvironmentVariable("SEE_ME_DML_DEVICE"), legacy);
            result.Presence = new(result, directory, device);
            if (string.IsNullOrEmpty(mode) && int.TryParse(legacy, out int gpu) && gpu > 0)
            {
                foreach (var net in new[] { result.Face, result.Person })
                {
                    net.SetPreferableBackend(Backend.OPENCV);
                    net.SetPreferableTarget(gpu >= 2 ? Target.OPENCL_FP16 : Target.OPENCL);
                }
            }
            result.Profile = new CascadeClassifier(PathFor(Models.Profile));
            result.Hand = CvDnn.ReadNetFromDarknet(PathFor(Models.HandCfg), PathFor(Models.HandWeights))
                ?? throw new InvalidDataException("Hand model unavailable.");
            result.HandOutputs = Outputs(result.Hand);
            result.Pose = CvDnn.ReadNetFromOnnx(PathFor(Models.HandPose))
                ?? throw new InvalidDataException("Landmark model unavailable.");
            result.PoseOutputs = Outputs(result.Pose);
            result.Facemark = FacemarkLBF.Create(new FacemarkLBF.Params());
            result.Facemark.LoadModel(PathFor(Models.Lbf));
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public void Dispose()
    {
        Presence?.Dispose();
        Facemark?.Dispose();
        Profile?.Dispose();
        Pose?.Dispose();
        Hand?.Dispose();
        Person?.Dispose();
        Face?.Dispose();
    }
}

internal sealed class NetOutputs : IDisposable
{
    public Mat[] Values { get; }

    public NetOutputs(Net net, string[] names)
    {
        Values = names.Select(_ => new Mat()).ToArray();
        try { net.Forward(Values, names); }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        foreach (var output in Values) output.Dispose();
    }
}
