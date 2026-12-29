using System.Net.Http;
using OpenCvSharp;
using OpenCvSharp.Dnn;
using Xunit;

namespace SeeMe.Tests;

// Set SEE_ME_TEST_MODELS to a scratch directory to include the real
// first-run downloads, model loading and inference on generated pixels.
public sealed class ModelTestAttribute : FactAttribute
{
    public ModelTestAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SEE_ME_TEST_MODELS")))
            Skip = "Set SEE_ME_TEST_MODELS to opt into model downloads.";
    }
}

public sealed class ModelIntegrationTests
{
    [Fact]
    public void UnusedModelsNeverOpenFilesOnStartupOrCleanup()
    {
        using var models = new DetectionModels(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()), 0);
        models.ReleaseIdle(false, Environment.TickCount64);
        Assert.Equal("pending", models.Presence.FaceBackend);
        Assert.Equal("pending", models.Presence.PersonBackend);
    }

    [ModelTest]
    public async Task LoadModelsAndProcessSyntheticFrame()
    {
        var path = Environment.GetEnvironmentVariable("SEE_ME_TEST_MODELS")!;
        using var client = new HttpClient();
        var store = new ModelStore(path, client);
        foreach (var model in Models.All) await store.EnsureAsync(model, default);
        using var models = new DetectionModels(path, device: null);
        using var image = new Mat(360, 640, MatType.CV_8UC3, Scalar.All(114));
        using var faceBlob = CvDnn.BlobFromImage(image, 1, new OpenCvSharp.Size(640, 360));
        models.Face.SetInput(faceBlob);
        using var faces = models.Face.Forward();
        Assert.False(faces.Empty());

        foreach (var (net, names, side) in new[] {
            (models.Person, models.PersonOutputs, 416),
            (models.Hand, models.HandOutputs, 256)
        })
        {
            using var blob = CvDnn.BlobFromImage(image, 1.0 / 255, new OpenCvSharp.Size(side, side));
            net.SetInput(blob);
            using var outputs = new NetOutputs(net, names);
            Assert.All(outputs.Values, value => Assert.False(value.Empty()));
        }
        using var landmarks = new Mat(new[] { 1, 224, 224, 3 }, MatType.CV_32FC1, Scalar.All(0.5));
        models.Pose.SetInput(landmarks);
        using var poses = new NetOutputs(models.Pose, models.PoseOutputs);
        Assert.Contains(poses.Values, mat => mat.Total() == 63);

        var hand = models.Hand;
        var pose = models.Pose;
        var profile = models.Profile;
        var facemark = models.Facemark;
        var faceNet = models.Face;
        var bodyNet = models.Person;
        models.ReleaseIdle(true, long.MaxValue);
        Assert.False(hand.IsDisposed || pose.IsDisposed || profile.IsDisposed || facemark.IsDisposed);
        models.ReleaseIdle(false, long.MaxValue);
        Assert.True(hand.IsDisposed && pose.IsDisposed && profile.IsDisposed && facemark.IsDisposed);
        Assert.Same(faceNet, models.Face);
        Assert.Same(bodyNet, models.Person);
        Assert.NotSame(hand, models.Hand);
        Assert.NotSame(pose, models.Pose);
        Assert.NotSame(profile, models.Profile);
        Assert.NotSame(facemark, models.Facemark);
        models.ReleaseIdle(false, long.MaxValue);

        // Exercise the embedded graphs without requiring a GPU on CI.
        CheckProvider(models, path, -1, "ONNX CPU");
        if (Environment.GetEnvironmentVariable("SEE_ME_INFERENCE") == "directml")
        {
            int device = PresenceDetector.SelectDevice("directml",
                Environment.GetEnvironmentVariable("SEE_ME_DML_DEVICE"), null) ?? 0;
            CheckProvider(models, path, device, $"DirectML {device}");
        }
    }

    static void CheckProvider(DetectionModels models, string path, int device, string expected)
    {
        using var active = new DetectionModels(path, device);
        var accelerated = active.Presence;
        var baseline = models.Presence;
        foreach (int height in new[] { 360, 480, 360 })
        {
            using var frame = new Mat(height, 640, MatType.CV_8UC3, new Scalar(24, 180, 125));
            Cv2.Rectangle(frame, new Rect(150, 100, 135, 246), new Scalar(140, 10, 220), -1);
            var face = baseline.Faces(frame);
            var person = baseline.People(frame);
            for (int pass = 0; pass < 2; pass++)
            {
                Compare(face, accelerated.Faces(frame));
                Compare(person, accelerated.People(frame));
                Assert.Equal(expected, accelerated.FaceBackend);
                Assert.Equal(expected, accelerated.PersonBackend);
                if (pass == 0)
                {
                    var faceRef = active.Face;
                    var bodyRef = active.Person;
                    active.ReleaseIdle(false, Environment.TickCount64);
                    Assert.False(faceRef.IsDisposed || bodyRef.IsDisposed);
                    active.ReleaseIdle(false, long.MaxValue);
                    Assert.True(faceRef.IsDisposed && bodyRef.IsDisposed);
                }
            }
        }

        static void Compare(Detections expected, Detections actual)
        {
            Assert.Equal(expected.Boxes, actual.Boxes);
            Assert.InRange(Math.Abs(expected.Score - actual.Score), 0, .001f);
        }
    }
}
