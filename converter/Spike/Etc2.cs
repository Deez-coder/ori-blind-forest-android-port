// OriPort converter. GPL-3.0-or-later. DXT1/DXT5 -> ETC2, for phones whose GPU can't read DXT: Unity would unpack every
// texture to 4-8 times the memory (a tester's phone ran out: docs/PITFALLS.md). ETC2 has the same 4x4 blocks of the same
// size, so nothing else about a texture changes. Colour: ETC1's two modes plus ETC2's: planar (smooth gradients), T and H
// (two colours, e.g. the edge of a character against the flat colour its picture is cut out with).
using System.Buffers.Binary;

static class Etc2
{
    /// The whole texture (all mips), in place. dxt5: 16-byte blocks with alpha, else 8-byte DXT1.
    public static void Transcode(byte[] data, bool dxt5)
    {
        int step = dxt5 ? 16 : 8;
        Span<int> rgb = stackalloc int[48];
        Span<int> alpha = stackalloc int[16];
        ulong lastIn = 0, lastOut = 0, lastAIn = 0, lastAOut = 0; bool any = false, anyA = false;
        for (int at = 0; at + step <= data.Length; at += step)
        {
            var colour = data.AsSpan(at + (dxt5 ? 8 : 0), 8);
            if (dxt5)
            {
                ulong a = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at));
                if (!anyA || a != lastAIn) { DxtAlpha(a, alpha); lastAOut = Alpha(alpha); lastAIn = a; anyA = true; }
            }
            ulong c = BinaryPrimitives.ReadUInt64LittleEndian(colour);
            if (!any || c != lastIn) { DxtColour(c, dxt5, rgb); lastOut = Colour(rgb); lastIn = c; any = true; }   // long runs of one block are common
            if (dxt5) BinaryPrimitives.WriteUInt64BigEndian(data.AsSpan(at), lastAOut);
            BinaryPrimitives.WriteUInt64BigEndian(colour, lastOut);
        }
    }

    // ---- DXT in (row by row: pixel y * 4 + x)
    static void DxtColour(ulong b, bool four, Span<int> o)
    {
        int c0 = (int)(b & 0xffff), c1 = (int)(b >> 16 & 0xffff); uint idx = (uint)(b >> 32);
        Span<int> p = stackalloc int[12];
        for (int k = 0; k < 2; k++)
        {
            int c = k == 0 ? c0 : c1, r = c >> 11, g = c >> 5 & 63, bl = c & 31;
            p[k * 3] = r << 3 | r >> 2; p[k * 3 + 1] = g << 2 | g >> 4; p[k * 3 + 2] = bl << 3 | bl >> 2;
        }
        for (int k = 0; k < 3; k++)
            if (four || c0 > c1) { p[6 + k] = (2 * p[k] + p[3 + k] + 1) / 3; p[9 + k] = (p[k] + 2 * p[3 + k] + 1) / 3; }
            else { p[6 + k] = (p[k] + p[3 + k]) / 2; p[9 + k] = 0; }
        for (int i = 0; i < 16; i++, idx >>= 2)
        {
            int q = (int)(idx & 3) * 3;
            o[i * 3] = p[q]; o[i * 3 + 1] = p[q + 1]; o[i * 3 + 2] = p[q + 2];
        }
    }

    static void DxtAlpha(ulong b, Span<int> o)
    {
        int a0 = (int)(b & 255), a1 = (int)(b >> 8 & 255); ulong idx = b >> 16;
        Span<int> p = stackalloc int[8];
        p[0] = a0; p[1] = a1;
        if (a0 > a1) for (int i = 1; i < 7; i++) p[i + 1] = ((7 - i) * a0 + i * a1 + 3) / 7;
        else { for (int i = 1; i < 5; i++) p[i + 1] = ((5 - i) * a0 + i * a1 + 2) / 5; p[6] = 0; p[7] = 255; }
        for (int i = 0; i < 16; i++, idx >>= 3) o[i] = p[(int)(idx & 7)];
    }

    // ---- colour
    static readonly int[] Small = { 2, 5, 9, 13, 18, 24, 33, 47 }, Large = { 8, 17, 29, 42, 60, 80, 106, 183 };

    static ulong Colour(ReadOnlySpan<int> px)
    {
        // Sums of the four 2x2 quarters, then of the halves: 0 left, 1 right, 2 top, 3 bottom.
        Span<int> sum = stackalloc int[12]; sum.Clear();
        for (int i = 0; i < 16; i++)
            for (int k = 0; k < 3; k++) { int v = px[i * 3 + k]; sum[((i & 3) < 2 ? 0 : 3) + k] += v; sum[(i < 8 ? 6 : 9) + k] += v; }
        ulong best = 0; long bestError = long.MaxValue;
        Span<int> a = stackalloc int[3], b = stackalloc int[3], qa = stackalloc int[3], qb = stackalloc int[3];
        for (int flip = 0; flip < 2; flip++)
        {
            bool diff = true;
            for (int k = 0; k < 3; k++)
            {
                qa[k] = (sum[flip * 6 + k] * 31 + 1020) / 2040; qb[k] = (sum[flip * 6 + 3 + k] * 31 + 1020) / 2040;
                int d = qb[k] - qa[k];
                if (d < -4 || d > 3) diff = false;
            }
            ulong head;
            if (diff)
            {
                for (int k = 0; k < 3; k++) { a[k] = qa[k] << 3 | qa[k] >> 2; b[k] = qb[k] << 3 | qb[k] >> 2; }
                head = (ulong)qa[0] << 59 | (ulong)(uint)(qb[0] - qa[0] & 7) << 56 | (ulong)qa[1] << 51 | (ulong)(uint)(qb[1] - qa[1] & 7) << 48
                     | (ulong)qa[2] << 43 | (ulong)(uint)(qb[2] - qa[2] & 7) << 40 | 1UL << 33;
            }
            else
            {
                for (int k = 0; k < 3; k++)
                {
                    qa[k] = (sum[flip * 6 + k] * 15 + 1020) / 2040; qb[k] = (sum[flip * 6 + 3 + k] * 15 + 1020) / 2040;
                    a[k] = qa[k] * 17; b[k] = qb[k] * 17;
                }
                head = (ulong)qa[0] << 60 | (ulong)qb[0] << 56 | (ulong)qa[1] << 52 | (ulong)qb[1] << 48 | (ulong)qa[2] << 44 | (ulong)qb[2] << 40;
            }
            long e = Half(px, flip, 0, a, out int ta, out ulong ba);
            if (e >= bestError) continue;
            e += Half(px, flip, 1, b, out int tb, out ulong bb);
            if (e >= bestError) continue;
            bestError = e;
            best = head | (ulong)ta << 37 | (ulong)tb << 34 | (ulong)flip << 32 | ba | bb;
        }
        if (bestError > 48)
        {
            ulong planar = Planar(px, out long e);
            if (e < bestError) { best = planar; bestError = e; }
        }
        if (bestError > 400) TwoColours(px, ref best, ref bestError);
        return best;
    }

    // Half 0 or 1 of a block split left/right (flip 0) or top/bottom (flip 1), around one colour: the best table, its pixel bits, the error.
    static long Half(ReadOnlySpan<int> px, int flip, int half, ReadOnlySpan<int> c, out int table, out ulong bits)
    {
        Span<int> s = stackalloc int[8], where = stackalloc int[8];
        long fixedError = 0; int n = 0, top = 0;
        for (int i = 0; i < 16; i++)
        {
            int x = i & 3, y = i >> 2;
            if ((flip == 0 ? x >> 1 : y >> 1) != half) continue;
            int r = px[i * 3] - c[0], g = px[i * 3 + 1] - c[1], b = px[i * 3 + 2] - c[2];
            fixedError += r * r + g * g + b * b;
            int t = r + g + b; s[n] = t; if (t < 0) t = -t; if (t > top) top = t;
            where[n++] = x * 4 + y;
        }
        // A pixel's error with modifier m is (fixed part) + 3m^2 - 2ms: only s, the sum over r, g and b, matters.
        long best = long.MaxValue; table = 0;
        for (int t = 0; t < 8; t++)
        {
            int lo = Small[t], hi = Large[t], cut = 3 * (lo + hi); long e = 0;
            int elo = 3 * lo * lo, ehi = 3 * hi * hi;
            for (int i = 0; i < 8; i++) { int d = s[i] < 0 ? -2 * s[i] : 2 * s[i]; e += d < cut ? elo - lo * d : ehi - hi * d; }
            if (e < best) { best = e; table = t; }
            else if (lo * 3 > top) break;       // only getting worse
        }
        bits = 0;
        int limit = 3 * (Small[table] + Large[table]);
        for (int i = 0; i < 8; i++)
        {
            int d = s[i] < 0 ? -2 * s[i] : 2 * s[i];
            if (d >= limit) bits |= 1UL << where[i];
            if (s[i] < 0) bits |= 1UL << 16 + where[i];
        }
        return fixedError + best;
    }

    static ulong Planar(ReadOnlySpan<int> px, out long error)
    {
        Span<int> o = stackalloc int[3], h = stackalloc int[3], v = stackalloc int[3];
        error = 0;
        for (int k = 0; k < 3; k++)
        {
            int sum = 0, sx = 0, sy = 0;
            for (int i = 0; i < 16; i++) { int p = px[i * 3 + k]; sum += p; sx += p * (2 * (i & 3) - 3); sy += p * (2 * (i >> 2) - 3); }
            // Least squares: value = mean + (x - 1.5) sx / 40 + (y - 1.5) sy / 40.
            float bx = sx / 40f, by = sy / 40f, at = sum / 16f - 1.5f * (bx + by);
            int max = k == 1 ? 127 : 63;
            int Q(float f) => Math.Clamp((int)(f * max / 255f + 0.5f), 0, max);
            int X(int q) => k == 1 ? q << 1 | q >> 6 : q << 2 | q >> 4;
            o[k] = Q(at); h[k] = Q(at + 4 * bx); v[k] = Q(at + 4 * by);
            int eo = X(o[k]), eh = X(h[k]), ev = X(v[k]);
            for (int i = 0; i < 16; i++)
            {
                int d = Math.Clamp((i & 3) * (eh - eo) + (i >> 2) * (ev - eo) + 4 * eo + 2 >> 2, 0, 255) - px[i * 3 + k];
                error += d * d;
            }
        }
        ulong b = (ulong)o[0] << 57 | (ulong)(o[1] >> 6) << 56 | (ulong)(o[1] & 63) << 49 | (ulong)(o[2] >> 5) << 48 | (ulong)(o[2] >> 3 & 3) << 43
                | (ulong)(o[2] & 7) << 39 | (ulong)(h[0] >> 1) << 34 | 1UL << 33 | (ulong)(h[0] & 1) << 32 | (ulong)h[1] << 25 | (ulong)h[2] << 19
                | (ulong)v[0] << 13 | (ulong)v[1] << 6 | (ulong)v[2];
        // Planar is marked by blue overflowing in the differential mode; red and green must not.
        if ((b >> 58 & 1) != 0) b |= 1UL << 63;
        if ((b >> 50 & 1) != 0) b |= 1UL << 55;
        b |= (o[2] >> 3 & 3) + (o[2] >> 1 & 3) < 4 ? 1UL << 42 : 7UL << 45;
        return b;
    }

    // ---- two colours (T: one colour, and another with a lighter and a darker shade; H: a lighter and a darker shade of both)
    static readonly int[] Distance = { 3, 6, 11, 16, 23, 32, 41, 64 };

    static void TwoColours(ReadOnlySpan<int> px, ref ulong best, ref long bestError)
    {
        // The two pixels furthest apart on the channel that varies most, then the averages of the pixels nearest to each.
        int wide = 0, range = -1, lo = 0, hi = 0;
        for (int k = 0; k < 3; k++)
        {
            int l = 0, h = 0;
            for (int i = 1; i < 16; i++) { if (px[i * 3 + k] < px[l * 3 + k]) l = i; if (px[i * 3 + k] > px[h * 3 + k]) h = i; }
            int r = px[h * 3 + k] - px[l * 3 + k];
            if (r > range) { range = r; wide = k; lo = l; hi = h; }
        }
        if (range < 24) return;
        Span<int> a = stackalloc int[3], b = stackalloc int[3], ma = stackalloc int[3], mb = stackalloc int[3];
        ma.Clear(); mb.Clear();
        int na = 0, middle = px[lo * 3 + wide] + px[hi * 3 + wide];
        for (int i = 0; i < 16; i++)
        {
            bool low = 2 * px[i * 3 + wide] < middle;
            if (low) na++;
            for (int k = 0; k < 3; k++) if (low) ma[k] += px[i * 3 + k]; else mb[k] += px[i * 3 + k];
        }
        for (int k = 0; k < 3; k++)
        {
            a[k] = (px[lo * 3 + k] + 8) / 17; b[k] = (px[hi * 3 + k] + 8) / 17;
            ma[k] = (ma[k] * 2 / na + 17) / 34; mb[k] = (mb[k] * 2 / (16 - na) + 17) / 34;
        }
        T(px, a, b, ref best, ref bestError); T(px, b, a, ref best, ref bestError);
        T(px, a, mb, ref best, ref bestError); T(px, b, ma, ref best, ref bestError);
        H(px, ma, mb, ref best, ref bestError);
    }

    static void T(ReadOnlySpan<int> px, ReadOnlySpan<int> one, ReadOnlySpan<int> two, ref ulong best, ref long bestError)
    {
        Span<int> paint = stackalloc int[12];
        for (int d = 0; d < 8; d++)
        {
            for (int k = 0; k < 3; k++)
            {
                int c = two[k] * 17;
                paint[k] = one[k] * 17; paint[3 + k] = Math.Min(255, c + Distance[d]); paint[6 + k] = c; paint[9 + k] = Math.Max(0, c - Distance[d]);
            }
            if (!Paint(px, paint, bestError, out long e, out ulong bits)) continue;
            bestError = e;
            int top = one[0] >> 2, low = one[0] & 3;
            best = (ulong)top << 59 | (ulong)low << 56 | (ulong)one[1] << 52 | (ulong)one[2] << 48 | (ulong)two[0] << 44 | (ulong)two[1] << 40 | (ulong)two[2] << 36
                 | (ulong)(d >> 1) << 34 | 1UL << 33 | (ulong)(d & 1) << 32 | bits | (top + low < 4 ? 1UL << 58 : 7UL << 61);      // marked by red overflowing
        }
    }

    static void H(ReadOnlySpan<int> px, ReadOnlySpan<int> one, ReadOnlySpan<int> two, ref ulong best, ref long bestError)
    {
        // The distance's lowest bit is which colour comes first.
        int v1 = one[0] << 8 | one[1] << 4 | one[2], v2 = two[0] << 8 | two[1] << 4 | two[2];
        if (v1 == v2) return;
        Span<int> paint = stackalloc int[12];
        for (int d = 0; d < 8; d++)
        {
            bool swap = (d & 1) == 1 != v1 >= v2;
            var p = swap ? two : one; var q = swap ? one : two;
            for (int k = 0; k < 3; k++)
            {
                int c = p[k] * 17, f = q[k] * 17;
                paint[k] = Math.Min(255, c + Distance[d]); paint[3 + k] = Math.Max(0, c - Distance[d]);
                paint[6 + k] = Math.Min(255, f + Distance[d]); paint[9 + k] = Math.Max(0, f - Distance[d]);
            }
            if (!Paint(px, paint, bestError, out long e, out ulong bits)) continue;
            bestError = e;
            int top = (p[1] & 1) << 1 | p[2] >> 3, low = p[2] >> 1 & 3;
            best = (ulong)p[0] << 59 | (ulong)(p[1] >> 1) << 56 | (ulong)(p[1] & 1) << 52 | (ulong)(p[2] >> 3) << 51 | (ulong)(p[2] & 7) << 47
                 | (ulong)q[0] << 43 | (ulong)q[1] << 39 | (ulong)q[2] << 35 | (ulong)(d >> 2) << 34 | 1UL << 33 | (ulong)(d >> 1 & 1) << 32 | bits
                 | (top + low < 4 ? 1UL << 50 : 7UL << 53) | (ulong)(p[1] >> 3) << 63;          // marked by green overflowing; red must not
        }
    }

    // Each pixel's nearest of the four colours; false as soon as it is no better than `limit`.
    static bool Paint(ReadOnlySpan<int> px, ReadOnlySpan<int> paint, long limit, out long error, out ulong bits)
    {
        error = 0; bits = 0;
        for (int i = 0; i < 16; i++)
        {
            int near = int.MaxValue, pick = 0;
            for (int j = 0; j < 4; j++)
            {
                int r = px[i * 3] - paint[j * 3], g = px[i * 3 + 1] - paint[j * 3 + 1], b = px[i * 3 + 2] - paint[j * 3 + 2], d = r * r + g * g + b * b;
                if (d < near) { near = d; pick = j; }
            }
            error += near;
            if (error >= limit) return false;
            int at = (i & 3) * 4 + (i >> 2);
            bits |= (ulong)(pick & 1) << at | (ulong)(pick >> 1) << 16 + at;
        }
        return true;
    }

    // ---- alpha (EAC)
    static readonly sbyte[] Mods =
    {
        -3, -6, -9, -15, 2, 5, 8, 14,  -3, -7, -10, -13, 2, 6, 9, 12,  -2, -5, -8, -13, 1, 4, 7, 12,  -2, -4, -6, -13, 1, 3, 5, 12,
        -3, -6, -8, -12, 2, 5, 7, 11,  -3, -7, -9, -11, 2, 6, 8, 10,  -4, -7, -8, -11, 3, 6, 7, 10,  -3, -5, -8, -11, 2, 4, 7, 10,
        -2, -6, -8, -10, 1, 5, 7, 9,   -2, -5, -8, -10, 1, 4, 7, 9,   -2, -4, -8, -10, 1, 3, 7, 9,   -2, -5, -7, -10, 1, 4, 6, 9,
        -3, -4, -7, -10, 2, 3, 6, 9,   -1, -2, -3, -10, 0, 1, 2, 9,   -4, -6, -8, -9, 3, 5, 7, 8,    -3, -5, -7, -9, 2, 4, 6, 8,
    };

    static ulong Alpha(ReadOnlySpan<int> a)
    {
        int lo = 255, hi = 0;
        foreach (int v in a) { if (v < lo) lo = v; if (v > hi) hi = v; }
        if (lo == hi) return (ulong)lo << 56 | 1UL << 52 | 13UL << 48 | 0x924924924924UL;    // every pixel: index 4, modifier 0
        ulong best = 0; int bestError = int.MaxValue;
        for (int t = 0; t < 16; t++)
        {
            int min = Mods[t * 8 + 3], max = Mods[t * 8 + 7], m0 = (hi - lo + (max - min) / 2) / (max - min);
            for (int m = Math.Max(1, m0); m <= Math.Min(15, Math.Max(1, m0) + 1); m++)
            {
                int bas = Math.Clamp((lo + hi - m * (max + min)) / 2, 0, 255), error = 0; ulong bits = 0;
                for (int i = 0; i < 16 && error < bestError; i++)
                {
                    int want = a[i], pick = 0, pe = int.MaxValue;
                    for (int j = 0; j < 8; j++) { int d = Math.Clamp(bas + m * Mods[t * 8 + j], 0, 255) - want; d *= d; if (d < pe) { pe = d; pick = j; } }
                    error += pe;
                    bits |= (ulong)pick << 45 - 3 * ((i & 3) * 4 + (i >> 2));
                }
                if (error < bestError) { bestError = error; best = (ulong)bas << 56 | (ulong)m << 52 | (ulong)t << 48 | bits; if (error == 0) return best; }
            }
        }
        return best;
    }
}
