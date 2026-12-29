using System.Runtime.InteropServices;
using OpenCvSharp;

namespace SeeMe;

/// Webcam capture through Media Foundation in the camera's own MJPG format: every frame
/// arrives as the JPEG the camera sent, so a damaged one can be thrown away before it is
/// decoded instead of being shown as shifted, re-tinted or red-filled bands.
///
/// Validate incomplete frames before passing them to the decoder.
internal sealed unsafe class MjpgCamera : IDisposable
{
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr attrs, uint size);
    [DllImport("mf.dll")] static extern int MFEnumDeviceSources(IntPtr attrs, out IntPtr activates, out uint count);
    [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromMediaSource(IntPtr source, IntPtr attrs, out IntPtr reader);

    static readonly Guid SourceTypeKey = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
    static readonly Guid SourceTypeVidcap = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
    static readonly Guid FriendlyNameKey = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
    static readonly Guid MtSubtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid MtFrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    static readonly Guid MtFrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    static readonly Guid SubtypeMjpg = new("47504a4d-0000-0010-8000-00aa00389b71");
    static readonly Guid IidMediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
    const uint FirstVideo = 0xFFFFFFFC, AllStreams = 0xFFFFFFFE;
    const uint ReaderError = 1, ReaderEnd = 2;

    // COM through the vtable: slot numbers are the method's position in the interface
    static void* Fn(IntPtr p, int slot) => (*(void***)p)[slot];
    static void Release(IntPtr p) { if (p != IntPtr.Zero) ((delegate* unmanaged<IntPtr, uint>)Fn(p, 2))(p); }
    static int SetGuid(IntPtr a, Guid k, Guid v) => ((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)Fn(a, 24))(a, &k, &v);
    static int GetGuid(IntPtr a, Guid k, out Guid v) { Guid r; int hr = ((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)Fn(a, 10))(a, &k, &r); v = r; return hr; }
    static int GetU64(IntPtr a, Guid k, out ulong v) { ulong r; int hr = ((delegate* unmanaged<IntPtr, Guid*, ulong*, int>)Fn(a, 8))(a, &k, &r); v = r; return hr; }
    static string? GetString(IntPtr a, Guid k)
    {
        char* s; uint n;
        if (((delegate* unmanaged<IntPtr, Guid*, char**, uint*, int>)Fn(a, 13))(a, &k, &s, &n) < 0) return null;
        try { return new string(s, 0, (int)n); } finally { Marshal.FreeCoTaskMem((IntPtr)s); }
    }

    static bool _mfUp;
    static readonly object MfGate = new();
    static bool Startup()
    {
        lock (MfGate) { if (!_mfUp) _mfUp = MFStartup(0x20070, 0) >= 0; return _mfUp; }
    }

    // (activate objects, count) for all video capture devices; caller releases
    static IntPtr[] Enumerate()
    {
        if (!Startup() || MFCreateAttributes(out var attrs, 1) < 0) return Array.Empty<IntPtr>();
        try
        {
            if (SetGuid(attrs, SourceTypeKey, SourceTypeVidcap) < 0) return Array.Empty<IntPtr>();
            if (MFEnumDeviceSources(attrs, out var arr, out uint n) < 0) return Array.Empty<IntPtr>();
            var list = new IntPtr[n];
            for (int i = 0; i < n; i++) list[i] = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
            Marshal.FreeCoTaskMem(arr);
            return list;
        }
        finally { Release(attrs); }
    }

    public static List<string> ListCameras()
    {
        var names = new List<string>();
        try
        {
            foreach (var a in Enumerate()) { names.Add(GetString(a, FriendlyNameKey) ?? $"Camera {names.Count}"); Release(a); }
        }
        catch { }
        return names;
    }

    // ---- instance ----
    // A stream that delivers nothing for this long is dead. After the lid was shut and opened
    // ReadSample can remain blocked after closing and reopening a laptop lid.
    // Such a read can't be cancelled — shutting the media source down doesn't wake it (tested)
    // — but the shutdown does free the camera, and a fresh open of it streams normally. So the
    // stuck thread is abandoned (blocked for good, holding nothing the camera needs) and a new
    // one reopens the camera. A stream that fails outright is reopened by its own thread.
    const int StallMs = 3000;

    readonly object _gate = new();
    readonly ManualResetEventSlim _wake = new();   // cuts a reconnect wait short on Dispose
    int _index, _w, _h;
    Thread? _thread;
    int _gen;                     // capture thread generation; an older thread was abandoned
    volatile bool _stop;
    bool _failed;                 // capture has ended for good
    IntPtr _source;               // the live session's media source (guarded by _gate)
    long _lastSample;             // when the reader last delivered anything, intact or not
    byte[] _latest = new byte[256 * 1024], _work = new byte[256 * 1024];
    int _latestLen;
    long _seq, _consumed;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public double Fps { get; private set; }
    public long GoodFrames, CorruptFrames;
    /// Times the camera was reopened after its stream died or went silent.
    public int Reconnects { get; private set; }
    /// What ended the last session: a failing HRESULT, or 0 if it just went silent.
    public int LastError { get; private set; }

    /// True while no pictures are coming: the stream died, went silent, or is being reopened.
    public bool Down
    {
        get { lock (_gate) return _failed || _source == IntPtr.Zero || Environment.TickCount64 - _lastSample > StallMs; }
    }

    MjpgCamera() { }

    /// Opens camera #index in MJPG at the size closest to w×h; null if it can't (no Media
    /// Foundation, no MJPG mode) so the caller can fall back to another capture path.
    /// After that the camera looks after itself: a stream that dies or goes silent is closed
    /// and the camera reopened, quickly at first, then backing off to every 15 s.
    public static MjpgCamera? Open(int index, int w, int h)
    {
        var cam = new MjpgCamera { _index = index, _w = w, _h = h };
        // A slow driver can finish opening after the timeout. Its callback
        // must remain valid even after the caller moves on to DirectShow.
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (cam._gate) cam.StartThread(r => ready.TrySetResult(r));
        if (!ready.Task.Wait(15000) || !ready.Task.Result) { cam.Dispose(); return null; }
        return cam;
    }

    // under _gate
    void StartThread(Action<bool>? opened)
    {
        int gen = ++_gen;
        _thread = new Thread(() => Run(gen, opened)) { IsBackground = true, Name = "MJPG capture" };
        _thread.Start();
    }

    bool Current(int gen) => !_stop && gen == Volatile.Read(ref _gen);

    void Run(int gen, Action<bool>? first)
    {
        int delay = 0;
        while (Current(gen))
        {
            bool delivered = Session(gen, ref first);
            if (first != null) { first(false); break; }        // the very first open failed
            if (!Current(gen)) break;
            lock (_gate) Reconnects++;
            delay = delivered ? 500 : Math.Min(Math.Max(delay * 2, 1000), 15000);
            _wake.Wait(delay);
        }
        lock (_gate)
            if (gen == _gen) { _failed = true; Monitor.PulseAll(_gate); }
    }

    /// One open → read → close cycle. True if any frame arrived. `opened` is called (and
    /// cleared) once the camera is streaming; it is left set if the open failed.
    bool Session(int gen, ref Action<bool>? opened)
    {
        IntPtr source = IntPtr.Zero, reader = IntPtr.Zero;
        bool delivered = false;
        try
        {
            var all = Enumerate();
            for (int i = 0; i < all.Length; i++)
            {
                if (i == _index)
                {
                    var iid = IidMediaSource;
                    ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Fn(all[i], 33))(all[i], &iid, &source);
                }
                Release(all[i]);
            }
            if (source == IntPtr.Zero || MFCreateSourceReaderFromMediaSource(source, IntPtr.Zero, out reader) < 0)
                return false;

            // pick the camera's own MJPG mode: exact size if offered, else the closest
            IntPtr best = IntPtr.Zero; long bestScore = long.MaxValue;
            for (uint t = 0; ; t++)
            {
                IntPtr type;
                if (((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, int>)Fn(reader, 5))(reader, FirstVideo, t, &type) < 0) break;
                if (GetGuid(type, MtSubtype, out var sub) >= 0 && sub == SubtypeMjpg &&
                    GetU64(type, MtFrameSize, out var size) >= 0)
                {
                    int tw = (int)(size >> 32), th = (int)(size & 0xFFFFFFFF);
                    double fps = GetU64(type, MtFrameRate, out var fr) >= 0 && (fr & 0xFFFFFFFF) != 0
                        ? (fr >> 32) / (double)(fr & 0xFFFFFFFF) : 0;
                    long score = Math.Abs(tw * th - _w * _h) * 1000L - (long)(fps * 10);
                    if (score < bestScore)
                    {
                        Release(best); best = type; bestScore = score;
                        Width = tw; Height = th; Fps = fps;
                        continue;
                    }
                }
                Release(type);
            }
            if (best == IntPtr.Zero) return false;
            ((delegate* unmanaged<IntPtr, uint, int, int>)Fn(reader, 4))(reader, AllStreams, 0);
            ((delegate* unmanaged<IntPtr, uint, int, int>)Fn(reader, 4))(reader, FirstVideo, 1);
            int hr = ((delegate* unmanaged<IntPtr, uint, uint*, IntPtr, int>)Fn(reader, 7))(reader, FirstVideo, null, best);
            Release(best);
            if (hr < 0) return false;
            lock (_gate)
            {
                if (!Current(gen)) return false;
                _source = source;
                _lastSample = Environment.TickCount64;
            }
            opened?.Invoke(true); opened = null;

            // Keep only the newest frame: the consumer may look once a second, and a queue
            // would hand it a picture from seconds ago.
            while (Current(gen))
            {
                uint actual, flags; long ts; IntPtr sample = IntPtr.Zero;
                hr = ((delegate* unmanaged<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)Fn(reader, 9))
                    (reader, FirstVideo, 0, &actual, &flags, &ts, &sample);
                if (hr < 0 || (flags & (ReaderError | ReaderEnd)) != 0)
                {
                    if (Current(gen)) LastError = hr < 0 ? hr : 0;
                    Release(sample);
                    break;
                }
                if (sample == IntPtr.Zero) continue;
                delivered = true;
                IntPtr buf = IntPtr.Zero;
                if (((delegate* unmanaged<IntPtr, IntPtr*, int>)Fn(sample, 41))(sample, &buf) >= 0)
                {
                    byte* data; uint max, len;
                    if (((delegate* unmanaged<IntPtr, byte**, uint*, uint*, int>)Fn(buf, 3))(buf, &data, &max, &len) >= 0)
                    {
                        lock (_gate)
                        {
                            if (gen == _gen)
                            {
                                if (_latest.Length < len) _latest = new byte[len * 2];
                                new ReadOnlySpan<byte>(data, (int)len).CopyTo(_latest);
                                _latestLen = (int)len;
                                _seq++;
                                _lastSample = Environment.TickCount64;
                                Monitor.PulseAll(_gate);
                            }
                        }
                        ((delegate* unmanaged<IntPtr, int>)Fn(buf, 4))(buf);
                    }
                    Release(buf);
                }
                Release(sample);
            }
        }
        catch { }
        finally
        {
            lock (_gate)
                if (_source == source) _source = IntPtr.Zero;   // no one else may shut it down now
            Release(reader);
            if (source != IntPtr.Zero) { ShutdownSource(source); Release(source); }
        }
        return delivered;
    }

    static void ShutdownSource(IntPtr source) =>
        ((delegate* unmanaged<IntPtr, int>)Fn(source, 12))(source);   // IMFMediaSource::Shutdown

    // Called under _gate, from Read. The capture thread is stuck in a read: free the camera,
    // leave that thread behind and reopen on a new one.
    void RestartIfStalled()
    {
        if (_stop || _failed || _source == IntPtr.Zero || Environment.TickCount64 - _lastSample <= StallMs) return;
        ShutdownSource(_source);
        _source = IntPtr.Zero;
        LastError = 0;
        Reconnects++;
        StartThread(null);
    }

    /// Waits for the next intact frame and decodes it into dst (BGR). Damaged frames are
    /// skipped. False if the camera stopped or nothing intact arrived within timeoutMs.
    public bool Read(Mat dst, int timeoutMs = 2000, bool half = false)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (!_stop && Environment.TickCount64 < deadline)
        {
            int len;
            lock (_gate)
            {
                while (_seq == _consumed && !_failed && !_stop)
                {
                    long left = deadline - Environment.TickCount64;
                    if (left <= 0) { RestartIfStalled(); return false; }
                    Monitor.Wait(_gate, (int)left);
                }
                if (_seq == _consumed) return false;   // failed
                _consumed = _seq;
                len = _latestLen;
                if (_work.Length < len) _work = new byte[_latest.Length];
                Buffer.BlockCopy(_latest, 0, _work, 0, len);
            }
            if (JpegCheck.Check(_work.AsSpan(0, len)) == JpegCheck.Result.Corrupt)
            {
                Interlocked.Increment(ref CorruptFrames);
                continue;
            }
            Interlocked.Increment(ref GoodFrames);
            // half: libjpeg scales during decoding (DCT domain), about twice as fast as a full decode
            using var img = Cv2.ImDecode(_work.AsSpan(0, len), half ? ImreadModes.ReducedColor2 : ImreadModes.Color);
            if (img.Empty()) continue;
            img.CopyTo(dst);
            return true;
        }
        return false;
    }

    public void Dispose()
    {
        Thread? t;
        lock (_gate) { _stop = true; t = _thread; _thread = null; Monitor.PulseAll(_gate); }
        _wake.Set();
        if (t != null && !t.Join(1000))
            // stuck in a read that will never return: free the camera and leave the thread be
            lock (_gate)
                if (_source != IntPtr.Zero) { ShutdownSource(_source); _source = IntPtr.Zero; }
    }
}
