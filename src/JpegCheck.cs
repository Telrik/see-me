namespace SeeMe;

// Validates a baseline JPEG (as sent by a UVC webcam in MJPG mode) by walking the entropy-coded
// data: every MCU must Huffman-decode cleanly and the data must end exactly at EOI. A frame with
// USB packets missing either runs out of data early or desyncs into an invalid code.
internal static class JpegCheck
{
    public enum Result { Ok, Corrupt, Unsupported }

    static readonly byte[] DcLumBits = { 0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 };
    static readonly byte[] DcChrBits = { 0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0 };
    static readonly byte[] DcVals = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
    static readonly byte[] AcLumBits = { 0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7d };
    static readonly byte[] AcLumVals = {
        0x01,0x02,0x03,0x00,0x04,0x11,0x05,0x12,0x21,0x31,0x41,0x06,0x13,0x51,0x61,0x07,
        0x22,0x71,0x14,0x32,0x81,0x91,0xa1,0x08,0x23,0x42,0xb1,0xc1,0x15,0x52,0xd1,0xf0,
        0x24,0x33,0x62,0x72,0x82,0x09,0x0a,0x16,0x17,0x18,0x19,0x1a,0x25,0x26,0x27,0x28,
        0x29,0x2a,0x34,0x35,0x36,0x37,0x38,0x39,0x3a,0x43,0x44,0x45,0x46,0x47,0x48,0x49,
        0x4a,0x53,0x54,0x55,0x56,0x57,0x58,0x59,0x5a,0x63,0x64,0x65,0x66,0x67,0x68,0x69,
        0x6a,0x73,0x74,0x75,0x76,0x77,0x78,0x79,0x7a,0x83,0x84,0x85,0x86,0x87,0x88,0x89,
        0x8a,0x92,0x93,0x94,0x95,0x96,0x97,0x98,0x99,0x9a,0xa2,0xa3,0xa4,0xa5,0xa6,0xa7,
        0xa8,0xa9,0xaa,0xb2,0xb3,0xb4,0xb5,0xb6,0xb7,0xb8,0xb9,0xba,0xc2,0xc3,0xc4,0xc5,
        0xc6,0xc7,0xc8,0xc9,0xca,0xd2,0xd3,0xd4,0xd5,0xd6,0xd7,0xd8,0xd9,0xda,0xe1,0xe2,
        0xe3,0xe4,0xe5,0xe6,0xe7,0xe8,0xe9,0xea,0xf1,0xf2,0xf3,0xf4,0xf5,0xf6,0xf7,0xf8,
        0xf9,0xfa };
    static readonly byte[] AcChrBits = { 0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 0x77 };
    static readonly byte[] AcChrVals = {
        0x00,0x01,0x02,0x03,0x11,0x04,0x05,0x21,0x31,0x06,0x12,0x41,0x51,0x07,0x61,0x71,
        0x13,0x22,0x32,0x81,0x08,0x14,0x42,0x91,0xa1,0xb1,0xc1,0x09,0x23,0x33,0x52,0xf0,
        0x15,0x62,0x72,0xd1,0x0a,0x16,0x24,0x34,0xe1,0x25,0xf1,0x17,0x18,0x19,0x1a,0x26,
        0x27,0x28,0x29,0x2a,0x35,0x36,0x37,0x38,0x39,0x3a,0x43,0x44,0x45,0x46,0x47,0x48,
        0x49,0x4a,0x53,0x54,0x55,0x56,0x57,0x58,0x59,0x5a,0x63,0x64,0x65,0x66,0x67,0x68,
        0x69,0x6a,0x73,0x74,0x75,0x76,0x77,0x78,0x79,0x7a,0x82,0x83,0x84,0x85,0x86,0x87,
        0x88,0x89,0x8a,0x92,0x93,0x94,0x95,0x96,0x97,0x98,0x99,0x9a,0xa2,0xa3,0xa4,0xa5,
        0xa6,0xa7,0xa8,0xa9,0xaa,0xb2,0xb3,0xb4,0xb5,0xb6,0xb7,0xb8,0xb9,0xba,0xc2,0xc3,
        0xc4,0xc5,0xc6,0xc7,0xc8,0xc9,0xca,0xd2,0xd3,0xd4,0xd5,0xd6,0xd7,0xd8,0xd9,0xda,
        0xe2,0xe3,0xe4,0xe5,0xe6,0xe7,0xe8,0xe9,0xea,0xf2,0xf3,0xf4,0xf5,0xf6,0xf7,0xf8,
        0xf9,0xfa };

    sealed class Huff
    {
        public readonly int[] MaxCode = new int[18], ValPtr = new int[17], MinCode = new int[17];
        public readonly ushort[] Lut = new ushort[512];   // 9-bit lookahead: (length << 8) | value
        public readonly byte[] Vals;
        public Huff(ReadOnlySpan<byte> bits, ReadOnlySpan<byte> vals)
        {
            Vals = vals.ToArray();
            int code = 0, k = 0;
            for (int l = 1; l <= 16; l++)
            {
                ValPtr[l] = k; MinCode[l] = code;
                for (int i = 0; i < bits[l - 1]; i++, code++, k++)
                    if (l <= 9 && k < Vals.Length)
                        for (int sfx = 0; sfx < 1 << (9 - l); sfx++)
                            Lut[(code << (9 - l)) | sfx] = (ushort)((l << 8) | Vals[k]);
                MaxCode[l] = bits[l - 1] > 0 ? code - 1 : -1;
                code <<= 1;
            }
            MaxCode[17] = int.MaxValue;
        }
    }

    // Bit reader over entropy-coded data. Past the end of the data (a marker) it feeds zero
    // bits and counts them as padding, so "read into the padding" = the frame was cut short.
    ref struct Bits
    {
        readonly ReadOnlySpan<byte> _d;
        int _pos;          // next byte to load
        ulong _buf;        // bits, left-aligned
        int _cnt, _pad;    // bits held / of which zero padding past the data
        bool _atMarker;
        public Bits(ReadOnlySpan<byte> d, int pos) { _d = d; _pos = pos; _buf = 0; _cnt = 0; _pad = 0; _atMarker = false; }
        public int RealBits => _cnt - _pad;
        public bool Overrun => _cnt < _pad;
        public int Pos => _pos;
        public bool AtMarker => _atMarker;

        public void Fill()
        {
            while (_cnt <= 56)
            {
                int b = 0;
                if (!_atMarker)
                {
                    if (_pos >= _d.Length) _atMarker = true;
                    else
                    {
                        b = _d[_pos];
                        if (b == 0xFF)
                        {
                            if (_pos + 1 < _d.Length && _d[_pos + 1] == 0) _pos += 2;
                            else { _atMarker = true; b = 0; }
                        }
                        else _pos++;
                    }
                }
                if (_atMarker) _pad += 8;
                _buf |= (ulong)b << (56 - _cnt);
                _cnt += 8;
            }
        }
        public void Skip(int n)
        {
            if (n == 0) return;
            if (_cnt < n) Fill();
            _buf <<= n; _cnt -= n;
        }
        public int Decode(Huff h)
        {
            if (_cnt < 16) Fill();
            int e = h.Lut[(int)(_buf >> 55)];
            if (e != 0) { _buf <<= e >> 8; _cnt -= e >> 8; return e & 0xFF; }
            int code = (int)(_buf >> 48);
            for (int l = 10; l <= 16; l++)
            {
                int c = code >> (16 - l);
                if (c <= h.MaxCode[l])
                {
                    _buf <<= l; _cnt -= l;
                    int i = h.ValPtr[l] + c - h.MinCode[l];
                    return (uint)i < (uint)h.Vals.Length ? h.Vals[i] : -1;
                }
            }
            return -1;
        }
        // at a restart interval: the data must end here, padded to a byte, at RSTn
        public bool Restart(int n)
        {
            Fill();
            if (RealBits < 0 || RealBits >= 8 || !_atMarker) return false;
            if (_pos + 1 >= _d.Length || _d[_pos] != 0xFF || _d[_pos + 1] != 0xD0 + (n & 7)) return false;
            _pos += 2; _buf = 0; _cnt = 0; _pad = 0; _atMarker = false;
            return true;
        }
    }

    // Many UVC cameras omit DHT. Their default tables are immutable and
    // identical for every frame, including frames discarded as corrupt.
    static readonly Huff DefaultDcLum = new(DcLumBits, DcVals);
    static readonly Huff DefaultDcChr = new(DcChrBits, DcVals);
    static readonly Huff DefaultAcLum = new(AcLumBits, AcLumVals);
    static readonly Huff DefaultAcChr = new(AcChrBits, AcChrVals);

    public static Result Check(ReadOnlySpan<byte> d)
    {
        if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) return Result.Corrupt;
        var dc = new Huff?[4]; var ac = new Huff?[4];
        int width = 0, height = 0, restart = 0, nf = 0;
        var cid = new int[4]; var ch = new int[4]; var cv = new int[4];
        int p = 2;
        while (true)
        {
            while (p < d.Length && d[p] != 0xFF) p++;          // tolerate fill
            while (p < d.Length && d[p] == 0xFF) p++;
            if (p + 2 >= d.Length) return Result.Corrupt;
            int m = d[p++];
            if (m == 0xD9) return Result.Corrupt;               // EOI before any scan
            int len = (d[p] << 8) | d[p + 1];
            if (len < 2 || p + len > d.Length) return Result.Corrupt;
            var seg = d.Slice(p + 2, len - 2);
            switch (m)
            {
                case 0xC0: case 0xC1:
                    if (seg.Length < 6) return Result.Corrupt;
                    if (seg[0] != 8) return Result.Unsupported;
                    height = (seg[1] << 8) | seg[2]; width = (seg[3] << 8) | seg[4]; nf = seg[5];
                    if (nf < 1 || nf > 4 || height == 0) return Result.Unsupported;
                    if (seg.Length != 6 + nf * 3) return Result.Corrupt;
                    for (int i = 0; i < nf; i++)
                    {
                        cid[i] = seg[6 + i * 3];
                        ch[i] = seg[7 + i * 3] >> 4;
                        cv[i] = seg[7 + i * 3] & 15;
                        if (ch[i] is < 1 or > 4 || cv[i] is < 1 or > 4) return Result.Corrupt;
                    }
                    break;
                case 0xC2: case 0xC3: case 0xC5: case 0xC6: case 0xC7: case 0xC9: case 0xCA: case 0xCB:
                case 0xCD: case 0xCE: case 0xCF:
                    return Result.Unsupported;                  // progressive / lossless / arithmetic
                case 0xC4:
                    for (int q = 0; q < seg.Length;)
                    {
                        if (seg.Length - q < 17 || (seg[q] & 0xEC) != 0) return Result.Corrupt;
                        int tc = seg[q] >> 4, th = seg[q] & 3; var bits = seg.Slice(q + 1, 16);
                        int n = 0, slots = 1;
                        foreach (var b in bits)
                        {
                            n += b;
                            slots = 2 * slots - b;
                            if (slots < 0) return Result.Corrupt;
                        }
                        if (n == 0 || n > 256 || n > seg.Length - q - 17) return Result.Corrupt;
                        var h = new Huff(bits, seg.Slice(q + 17, n));
                        if (tc == 0) dc[th] = h; else ac[th] = h;
                        q += 17 + n;
                    }
                    break;
                case 0xDD:
                    if (seg.Length != 2) return Result.Corrupt;
                    restart = (seg[0] << 8) | seg[1];
                    break;
                case 0xDA:
                    return Scan(d, p + len, seg, width, height, nf, cid, ch, cv, dc, ac, restart);
            }
            p += len;
        }
    }

    static Result Scan(ReadOnlySpan<byte> d, int start, ReadOnlySpan<byte> sos, int width, int height, int nf,
        int[] cid, int[] ch, int[] cv, Huff?[] dc, Huff?[] ac, int restart)
    {
        if (sos.Length < 4 || sos.Length != 4 + 2 * sos[0] || sos[0] == 0) return Result.Corrupt;
        int ns = sos[0];
        if (ns != nf || width == 0) return Result.Unsupported;   // non-interleaved multi-scan: skip
        // MJPEG streams usually omit DHT: fall back to the standard tables (ITU T.81 K.3)
        dc[0] ??= DefaultDcLum; dc[1] ??= DefaultDcChr;
        ac[0] ??= DefaultAcLum; ac[1] ??= DefaultAcChr;
        var sdc = new Huff[ns]; var sac = new Huff[ns]; var blocks = new int[ns];
        int hmax = 1, vmax = 1;
        for (int i = 0; i < nf; i++) { hmax = Math.Max(hmax, ch[i]); vmax = Math.Max(vmax, cv[i]); }
        for (int i = 0; i < ns; i++)
        {
            int id = sos[1 + i * 2], t = sos[2 + i * 2];
            int ci = Array.IndexOf(cid, id, 0, nf);
            if (ci < 0 || (t & 0xCC) != 0) return Result.Corrupt;
            var hd = dc[t >> 4]; var ha = ac[t & 15];
            if (hd == null || ha == null) return Result.Corrupt;
            sdc[i] = hd; sac[i] = ha;
            blocks[i] = ns == 1 ? 1 : ch[ci] * cv[ci];
        }
        int mx = ns == 1 ? (width + 7) / 8 : (width + 8 * hmax - 1) / (8 * hmax);
        int my = ns == 1 ? (height + 7) / 8 : (height + 8 * vmax - 1) / (8 * vmax);
        int total = mx * my;
        var br = new Bits(d, start);
        for (int mcu = 0; mcu < total; mcu++)
        {
            if (restart > 0 && mcu > 0 && mcu % restart == 0 && !br.Restart(mcu / restart - 1))
                return Result.Corrupt;
            for (int i = 0; i < ns; i++)
            {
                var hd = sdc[i]; var ha = sac[i];
                for (int b = 0; b < blocks[i]; b++)
                {
                    int s = br.Decode(hd);
                    if (s < 0 || s > 11) return Result.Corrupt;
                    br.Skip(s);
                    for (int k = 1; k < 64;)
                    {
                        int rs = br.Decode(ha);
                        if (rs < 0) return Result.Corrupt;
                        int r = rs >> 4, sz = rs & 15;
                        if (sz == 0) { if (r == 15) { k += 16; continue; } break; }
                        k += r; if (k > 63) return Result.Corrupt;
                        br.Skip(sz); k++;
                    }
                }
            }
            if (br.Overrun) return Result.Corrupt;               // data ran out mid-frame
        }
        // every MCU decoded: what is left must be byte padding (+ a few stray bytes) then EOI
        br.Fill();
        if (br.Overrun) return Result.Corrupt;
        int extra = br.RealBits / 8, p = br.Pos;
        if (!br.AtMarker)
            while (p + 1 < d.Length && !(d[p] == 0xFF && d[p + 1] != 0x00)) { p += d[p] == 0xFF ? 2 : 1; extra++; }
        while (p + 1 < d.Length && d[p] == 0xFF && d[p + 1] == 0xFF) p++;
        if (p + 1 >= d.Length || d[p] != 0xFF || d[p + 1] != 0xD9) return Result.Corrupt;
        return extra <= 8 ? Result.Ok : Result.Corrupt;
    }
}
