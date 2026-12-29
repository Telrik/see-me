using OpenCvSharp;
using Xunit;

namespace SeeMe.Tests;

public sealed class InferenceTests
{
    [Fact]
    public void FaceInputKeepsBgrChannelsAndOriginalAspect()
    {
        using var image = new Mat(360, 640, MatType.CV_8UC3, new Scalar(23, 201, 131));
        using var blob = PresenceDetector.FaceInput(image, image.Size());
        Assert.Equal(360, blob.Size(2));
        Assert.Equal(640, blob.Size(3));
        Assert.Equal(23 - 104, blob.At<float>(0, 0, 0, 0));
        Assert.Equal(201 - 177, blob.At<float>(0, 1, 0, 0));
        Assert.Equal(131 - 123, blob.At<float>(0, 2, 0, 0));
    }

    [Theory]
    [InlineData(null, null, null, 0)]
    [InlineData("directml", "1", "0", 1)]
    [InlineData("directml", "-1", null, 0)]
    [InlineData("onnx-cpu", null, null, -1)]
    [InlineData("opencv", null, null, null)]
    [InlineData(null, null, "0", null)]
    [InlineData(null, null, "1", null)]
    [InlineData("unknown", null, null, null)]
    public void SelectsProvider(string? mode, string? device, string? legacy, int? expected) =>
        Assert.Equal(expected, PresenceDetector.SelectDevice(mode, device, legacy));

    [Theory]
    [InlineData(0.14999f, 0)]
    [InlineData(0.15f, 1)]
    [InlineData(0.29999f, 1)]
    [InlineData(0.30f, 2)]
    public void PreservesOriginalThresholds(float score, int level) =>
        Assert.Equal(level, PresenceDetector.Level(score));

    [Fact]
    public void ProviderFailureRetriesTheSameInputAndStaysOnOpenCv()
    {
        var guard = new InferenceGuard(true);
        int attempts = 0, releases = 0;
        Detections Crash() { attempts++; throw new InvalidOperationException(); }
        for (int i = 0; i < 2; i++)
            Assert.Equal(0.5f, guard.Run(Crash, () => new([], 0.5f), () => releases++).Score);
        Assert.Equal(1, attempts);
        Assert.Equal(1, releases);
        Assert.False(guard.Enabled);
    }

    [Fact]
    public void VerifiesFirstPeriodicAndBorderlinePasses()
    {
        var guard = new InferenceGuard(true);
        int checks = 0;
        Detections Original() { checks++; return new([], 0.3f); }
        void Check(bool borderline) => guard.Run(() => new([], 0.30001f, borderline), Original, () => Assert.Fail());
        for (int i = 0; i < InferenceGuard.CheckInterval; i++) Check(false);
        Assert.Equal(1, checks);
        Check(false);
        Assert.Equal(2, checks);
        Check(true);
        Assert.Equal(3, checks);
        guard.RequireCheck();
        Check(false);
        Assert.Equal(4, checks);
    }

    [Fact]
    public void TinyScoreDifferenceAcrossThresholdDisablesAcceleration()
    {
        var guard = new InferenceGuard(true);
        var actual = guard.Run(() => new([], .29999f), () => new([], .30f), () => { });
        Assert.Equal(.30f, actual.Score);
        Assert.False(guard.Enabled);
    }

    [Fact]
    public void InvalidOrMissingResultsUseReference()
    {
        var expected = new Detections([new Rect(3, 4, 50, 50)], .7f);
        foreach (float score in new[] { float.NaN, .7f })
        {
            var guard = new InferenceGuard(true);
            var actual = guard.Run(() => new([], score), () => expected, () => { });
            Assert.Equal(expected, actual);
            Assert.False(guard.Enabled);
        }
    }

    [Fact]
    public void ReusesOnlyExactInputsAndRefreshesOnDemand()
    {
        int faces = 0, people = 0;
        using var pipe = new DetectionFrame(_ => { faces++; return new([], 0); },
            _ => { people++; return new([new Rect(1, 1, 30, 35)], 0.35f); });
        using var frame = new Mat(48, 64, MatType.CV_8UC3, Scalar.All(120));
        pipe.Analyze(frame, false);
        pipe.Analyze(frame, false);
        Assert.False(pipe.RanInference);
        _ = pipe.People(); // requested later, even though the face result is cached
        Assert.True(pipe.RanInference);
        pipe.Analyze(frame, false);
        _ = pipe.People();
        Assert.False(pipe.RanInference);
        Assert.Equal((1, 1), (faces, people));
        frame.Set(17, 7, new Vec3b(120, 120, 121));
        pipe.Analyze(frame, false);
        _ = pipe.People();
        pipe.Analyze(frame, true);
        _ = pipe.People();
        using var resized = new Mat(64, 64, MatType.CV_8UC3, Scalar.All(120));
        pipe.Analyze(resized, false);
        _ = pipe.People();
        Assert.Equal((4, 4), (faces, people));
    }

    [Fact]
    public void KeepsTheSecondLookForWeakDetections()
    {
        int calls = 0;
        using var pipe = new DetectionFrame(_ => new([], 0), _ =>
            ++calls == 1 ? new([new Rect(1, 2, 33, 45)], .19f) : new([], .4f));
        using var frame = new Mat(360, 640, MatType.CV_8UC3, new Scalar(17, 80, 200));
        pipe.Analyze(frame, false);
        var result = pipe.People();
        Assert.Equal(2, calls);
        Assert.Equal(.4f, result.Score);
        Assert.Single(result.Boxes);
    }

    [Fact]
    public void PlaybackAndReturnUseFastPresenceChecksInTheTrayAndWindow()
    {
        var schedule = new CaptureSchedule(1000, 750);
        Assert.Equal((250, 250, true), schedule.Next(false, 0, watchMedia: true));
        Assert.Equal((250, 250, true), schedule.Next(true, 20, watchMedia: true));
        Assert.Equal((1000, 1000, false), schedule.Next(false, 0));
        Assert.Equal((750, 750, false), schedule.Next(true, 0));
        Assert.Equal(100, new CaptureSchedule(100, 750).Next(false, 0, watchMedia: true).Period);
    }

    [Fact]
    public void MotionBurstIsBoundedAndPreservesTheFreshnessWindow()
    {
        var schedule = new CaptureSchedule(1000, 750);
        Assert.Equal((1000, 1000, false), schedule.Next(false, 0));
        Assert.Equal((250, 250, true), schedule.Next(false, 2));
        Assert.Equal((750, 750, false), schedule.Next(true, 2));
        schedule.Observe(false, false, 23, true);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal((250, 1000, true), schedule.Next(false, 24 + i));
            schedule.Observe(false, false, 24 + i, false);
        }
        Assert.Equal((1000, 1000, false), schedule.Next(false, 30));
        schedule.Observe(false, false, 30, true);
        schedule.Observe(false, true, 31, false);
        Assert.Equal((1000, 1000, false), schedule.Next(false, 31));
        Assert.Equal(100, new CaptureSchedule(100, 1000).Next(false, 1).Period);
    }
}
