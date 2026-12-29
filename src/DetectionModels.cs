using OpenCvSharp;
using OpenCvSharp.Dnn;
using OpenCvSharp.Face;

namespace SeeMe;

// Owned by one capture worker. A tray-only session never loads the preview
// models. OpenCV reference networks can be discarded between GPU checks.
internal sealed class DetectionModels : IDisposable
{
    readonly string _directory;
    readonly Target? _legacyTarget;
    Net? _face, _person, _hand, _pose;
    string[]? _personOutputs, _handOutputs, _poseOutputs;
    CascadeClassifier? _profile;
    Facemark? _facemark;
    long _faceUsed, _personUsed;

    public PresenceDetector Presence { get; }
    public Net Face
    {
        get
        {
            _faceUsed = Environment.TickCount64;
            return _face ??= Configure(CvDnn.ReadNetFromCaffe(PathFor(Models.FaceProto), PathFor(Models.FaceModel))
                ?? throw new InvalidDataException("Face model unavailable."));
        }
    }
    public Net Person
    {
        get
        {
            _personUsed = Environment.TickCount64;
            return _person ??= Configure(CvDnn.ReadNetFromDarknet(PathFor(Models.PersonCfg), PathFor(Models.PersonWeights))
                ?? throw new InvalidDataException("Person model unavailable."));
        }
    }
    public Net Hand => _hand ??= CvDnn.ReadNetFromDarknet(PathFor(Models.HandCfg), PathFor(Models.HandWeights))
        ?? throw new InvalidDataException("Hand model unavailable.");
    public Net Pose => _pose ??= CvDnn.ReadNetFromOnnx(PathFor(Models.HandPose))
        ?? throw new InvalidDataException("Landmark model unavailable.");
    public string[] PersonOutputs => _personOutputs ??= Outputs(Person);
    public string[] HandOutputs => _handOutputs ??= Outputs(Hand);
    public string[] PoseOutputs => _poseOutputs ??= Outputs(Pose);
    public CascadeClassifier Profile => _profile ??= new CascadeClassifier(PathFor(Models.Profile));
    public Facemark Facemark => _facemark ??= LoadFacemark();

    internal DetectionModels(string directory, int? device, Target? legacyTarget = null)
    {
        _directory = directory;
        _legacyTarget = legacyTarget;
        Presence = new(this, directory, device);
    }

    public static DetectionModels Load(string directory)
    {
        var mode = Environment.GetEnvironmentVariable("SEE_ME_INFERENCE");
        var legacy = Environment.GetEnvironmentVariable("SEE_ME_GPU");
        var device = PresenceDetector.SelectDevice(mode, Environment.GetEnvironmentVariable("SEE_ME_DML_DEVICE"), legacy);
        Target? target = null;
        if (string.IsNullOrEmpty(mode) && int.TryParse(legacy, out int gpu) && gpu > 0)
            target = gpu >= 2 ? Target.OPENCL_FP16 : Target.OPENCL;
        return new(directory, device, target);
    }

    string PathFor(Model model) => Path.Combine(_directory, model.File);

    Net Configure(Net net)
    {
        if (_legacyTarget is not { } target) return net;
        try
        {
            net.SetPreferableBackend(Backend.OPENCV);
            net.SetPreferableTarget(target);
            return net;
        }
        catch { net.Dispose(); throw; }
    }

    Facemark LoadFacemark()
    {
        var facemark = FacemarkLBF.Create(new FacemarkLBF.Params());
        try
        {
            facemark.LoadModel(PathFor(Models.Lbf));
            return facemark;
        }
        catch { facemark.Dispose(); throw; }
    }

    static string[] Outputs(Net net)
    {
        var names = net.GetUnconnectedOutLayersNames().OfType<string>().ToArray();
        return names.Length == 0 ? throw new InvalidDataException("No detection layers found.") : names;
    }

    // Keep the CPU network warm across repeated borderline frames. Once the
    // burst ends, release its weights and intermediate feature maps. A detector
    // running on OpenCV (including after a provider failure) keeps its network.
    internal const int ReferenceIdleMs = 2000;
    public void ReleaseIdle(bool previewVisible, long now)
    {
        if (!previewVisible) ReleasePreview();
        if (_face != null && Presence.FaceAccelerated && now - _faceUsed >= ReferenceIdleMs)
            Release(ref _face);
        if (_person != null && Presence.PersonAccelerated && now - _personUsed >= ReferenceIdleMs)
        {
            Release(ref _person);
            _personOutputs = null;
        }
    }

    static void Release<T>(ref T? resource) where T : class, IDisposable
    {
        resource?.Dispose();
        resource = null;
    }

    void ReleasePreview()
    {
        Release(ref _facemark);
        Release(ref _profile);
        Release(ref _pose);
        Release(ref _hand);
        _poseOutputs = _handOutputs = null;
    }

    public void Dispose()
    {
        Presence.Dispose();
        ReleasePreview();
        Release(ref _person);
        Release(ref _face);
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
