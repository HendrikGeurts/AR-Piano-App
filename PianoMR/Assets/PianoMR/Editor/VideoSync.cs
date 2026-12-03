using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PianoMR.EditorTools
{
    /// <summary>
    /// Finds a room-view take in the Quest's own video recording. Every video frame of the take shows the
    /// sync strip (<see cref="SyncStrip"/>): its two coloured end squares give the video's framing (focal
    /// length and centre, from where they sit), and its code squares give the app frame the video frame
    /// shows, so which head pose and which moment of the MIDI. The result is saved as base.sync.csv
    /// (<see cref="TakeData.SaveSync"/>), which <see cref="TakeReplay"/> renders from.
    ///
    /// Only the top half of the video is read (the strip sits about 27 degrees up), at half size.
    /// </summary>
    public static class VideoSync
    {
        struct Found
        {
            public int row;                // matched app frame (index into take.rows), -1 = none
            public bool otherCode;         // a valid code that belongs to another take
            public bool fit;               // both end squares found
            public float s, u0, v0, error; // framing in half-size band pixels
        }

        /// <summary>Analyses <paramref name="video"/> for <paramref name="take"/> and saves base.sync.csv. False (with a message) when it fails.</summary>
        public static bool Run(TakeData take, string video, string ffmpeg, out string message)
        {
            message = "";
            string ffprobe = ProbePath(ffmpeg);
            if (!Probe(ffprobe, video, out int width, out int height, out double fpsGuess, out message)) return false;
            List<double> times = FrameTimes(ffprobe, video);

            SyncStrip strip = take.info.strip;
            Pose centerToLeft = TakeData.Inverse(take.LeftFromCenter());
            Vector2 Tan(Vector3 centerSpace)
            {
                Vector3 q = centerToLeft.position + centerToLeft.rotation * centerSpace;
                return new Vector2(q.x / q.z, q.y / q.z);
            }
            var markerTan = new[] { Tan(strip.MarkerPosition(0)), Tan(strip.MarkerPosition(1)) };
            var cellTan = new Vector2[strip.Cells];
            for (int i = 0; i < strip.Cells; i++) cellTan[i] = Tan(strip.CellPosition(i));

            var rowByCode = new Dictionary<uint, int>();
            for (int i = 0; i < take.rows.Count; i++) rowByCode[(uint)take.rows[i].frame & strip.Mask] = i;

            // The top half of the video, at half size, as raw RGB.
            int bw = width / 2, bh = (height / 2) / 2;
            int frameBytes = bw * bh * 3;
            var log = new StringBuilder();
            var p = new Process
            {
                StartInfo = new ProcessStartInfo(ffmpeg,
                    $"-v error -i \"{video}\" -an -vf \"crop=iw:ih/2:0:0,scale={bw}:{bh}:flags=area\" -fps_mode passthrough -f rawvideo -pix_fmt rgb24 -")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                },
            };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
            try
            {
                p.Start();
                p.BeginErrorReadLine();
            }
            catch (Exception e)
            {
                message = $"Could not run ffmpeg ({ffmpeg}): {e.Message}. Install it (winget install ffmpeg) or set its path.";
                return false;
            }

            var found = new List<Found>(Math.Max(16, times.Count));
            var img = new byte[frameBytes];
            Stream stdout = p.StandardOutput.BaseStream;
            var detector = new Detector(bw, bh, strip, markerTan, cellTan, rowByCode);
            int total = Math.Max(1, times.Count);
            bool cancelled = false;
            try
            {
                while (ReadFull(stdout, img))
                {
                    found.Add(detector.Frame(img));
                    if (found.Count % 30 == 0 &&
                        EditorUtility.DisplayCancelableProgressBar("Finding the take in the video",
                            $"Frame {found.Count} of {total}", (float)found.Count / total))
                    {
                        cancelled = true;
                        break;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (!p.HasExited)
                {
                    try { if (cancelled) p.Kill(); else p.WaitForExit(); } catch (Exception) { }
                }
            }
            if (cancelled) { message = "Cancelled."; return false; }
            if (found.Count == 0) { message = "ffmpeg read no frames from the video:\n" + log; return false; }

            // Frame times: from the container when they match the decoded frames, else evenly spaced.
            if (times.Count != found.Count)
            {
                times = new List<double>(found.Count);
                for (int i = 0; i < found.Count; i++) times.Add(i / fpsGuess);
            }
            double t0 = times[0];
            for (int i = 0; i < times.Count; i++) times[i] -= t0;
            double fps = FrameRate(times, fpsGuess);

            return Build(take, video, width, height, fps, times, found, out message);
        }

        // ------------------------------------------------------------------ putting it together

        static bool Build(TakeData take, string video, int width, int height, double fps, List<double> times, List<Found> found, out string message)
        {
            int otherTakes = found.Count(f => f.otherCode && f.row < 0);

            // The app clock runs alongside the video clock: drop codes that don't fit that (misreads).
            var offsets = new List<double>();
            for (int i = 0; i < found.Count; i++)
                if (found[i].row >= 0) offsets.Add(take.rows[found[i].row].time - times[i]);
            if (offsets.Count == 0)
            {
                message = $"This take isn't in this video: none of its {found.Count} frames shows this take's sync strip" +
                          (otherTakes > 0 ? $" ({otherTakes} frames show a strip with another take's code)." : " (no strip found at all).") +
                          "\nCheck that you picked the Quest video recorded during this take, and that the take was played in room view.";
                return false;
            }
            double offset = Median(offsets);
            int lastRow = -1;
            var used = new int[found.Count];
            for (int i = 0; i < found.Count; i++)
            {
                used[i] = -1;
                int row = found[i].row;
                if (row < 0 || row <= lastRow) continue;
                if (Math.Abs(take.rows[row].time - times[i] - offset) > 0.15) continue;
                used[i] = row;
                lastRow = row;
            }
            int first = Array.FindIndex(used, r => r >= 0), lastFrame = Array.FindLastIndex(used, r => r >= 0);
            int count = lastFrame - first + 1;

            // Framing: per frame from the end squares, smoothed (median over about a second).
            var fits = new List<(int frame, float s, float u0, float v0, float error)>();
            for (int i = first; i <= lastFrame; i++)
                if (found[i].fit) fits.Add((i, found[i].s, found[i].u0, found[i].v0, found[i].error));
            if (fits.Count == 0) { message = "The strip's end squares weren't found in the take's frames."; return false; }
            float gs = Median(fits.Select(f => f.s)), gu = Median(fits.Select(f => f.u0)), gv = Median(fits.Select(f => f.v0));

            take.sync.Clear();
            int decoded = 0, k = 0;
            int window = Mathf.Max(5, (int)Math.Round(fps * 0.5));
            for (int i = first; i <= lastFrame; i++)
            {
                double time;
                bool isDecoded = used[i] >= 0;
                if (isDecoded)
                {
                    time = take.rows[used[i]].time;
                    decoded++;
                }
                else
                {
                    int a = i - 1, b = i + 1;
                    while (a >= first && used[a] < 0) a--;
                    while (b <= lastFrame && used[b] < 0) b++;
                    if (a >= first && b <= lastFrame)
                    {
                        double ta = take.rows[used[a]].time, tb = take.rows[used[b]].time;
                        time = ta + (tb - ta) * (times[i] - times[a]) / Math.Max(1e-6, times[b] - times[a]);
                    }
                    else time = times[i] + offset;
                }

                while (k < fits.Count && fits[k].frame < i - window) k++;
                var near = new List<float>[3] { new List<float>(), new List<float>(), new List<float>() };
                for (int j = k; j < fits.Count && fits[j].frame <= i + window; j++)
                {
                    near[0].Add(fits[j].s);
                    near[1].Add(fits[j].u0);
                    near[2].Add(fits[j].v0);
                }
                float s = near[0].Count > 0 ? Median(near[0]) : gs;
                float u0 = near[1].Count > 0 ? Median(near[1]) : gu;
                float v0 = near[2].Count > 0 ? Median(near[2]) : gv;

                take.sync.Add(new TakeData.SyncRow
                {
                    videoFrame = i,
                    videoTime = times[i],
                    time = time,
                    decoded = isDecoded,
                    // Half-size band pixels to full video pixels (pixel centres).
                    focal = s * 2f,
                    cx = u0 * 2f + 0.5f,
                    cy = v0 * 2f + 0.5f,
                });
            }

            float focal = gs * 2f;
            double fov = 2 * Math.Atan(width * 0.5 / focal) * Mathf.Rad2Deg;
            var spread = offsets.Select(o => Math.Abs(o - offset)).OrderBy(o => o).ToList();
            double spread90 = spread[Math.Min(spread.Count - 1, (int)(spread.Count * 0.9))];
            var c = CultureInfo.InvariantCulture;
            var report = new StringBuilder();
            report.AppendLine($"Video: {width}x{height}, {fps.ToString("0.##", c)} fps, {found.Count} frames ({Clock(times[found.Count - 1])}).");
            report.AppendLine($"Take {take.info.take} found at {Clock(times[first])} to {Clock(times[lastFrame])}: {count} frames; " +
                              $"the beep (MIDI time 0) is {(0 - take.sync[0].time).ToString("0.000", c)} s into the cut clips.");
            report.AppendLine($"Strip read in {decoded} of {count} frames ({100.0 * decoded / count:0}%); the rest are filled in between.");
            report.AppendLine($"Framing: {fov.ToString("0.0", c)} degrees across, centre {(gu * 2f + 0.5f - width * 0.5f).ToString("+0;-0", c)} / " +
                              $"{(gv * 2f + 0.5f - height * 0.5f).ToString("+0;-0", c)} px from the middle, end-square fit error " +
                              $"{Median(fits.Select(f => f.error)) * 2f:0.0} px.");
            report.AppendLine($"App vs video clock: 90% of frames within {spread90 * 1000:0} ms of a steady offset.");

            take.syncVideo = video;
            take.videoWidth = width;
            take.videoHeight = height;
            take.videoFps = fps;
            take.syncReport = report.ToString();
            take.SaveSync();
            message = take.syncReport;
            return true;
        }

        static string Clock(double seconds) => $"{(int)(seconds / 60)}:{seconds % 60:00.00}";

        // ------------------------------------------------------------------ image

        static bool ReadFull(Stream s, byte[] buffer)
        {
            int got = 0;
            while (got < buffer.Length)
            {
                int n = s.Read(buffer, got, buffer.Length - got);
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        static bool IsMarker(int which, int r, int g, int b) => which == 0
            ? g > 150 && r < 120 && b < 120 && g - Math.Max(r, b) > 80
            : r > 150 && b > 150 && g < 120 && Math.Min(r, b) - g > 80;

        struct Blob { public Vector2 center; public int area; }

        /// <summary>
        /// Finds the strip in one frame. The end squares are found as solid square blobs of their colour;
        /// a green / magenta pair counts only when the framing it gives is plausible and the code squares
        /// between them read as a code of this take (with the right parity). Once found, the next frame
        /// looks near the same place first.
        /// </summary>
        class Detector
        {
            readonly int _w, _h;
            readonly SyncStrip _strip;
            readonly Vector2[] _markerTan, _cellTan;
            readonly Dictionary<uint, int> _rowByCode;
            readonly float _markerTanSize;
            readonly int[] _seen, _queue;
            int _stamp;
            bool _locked;
            Vector2 _lockA, _lockB;

            public Detector(int w, int h, SyncStrip strip, Vector2[] markerTan, Vector2[] cellTan, Dictionary<uint, int> rowByCode)
            {
                _w = w; _h = h; _strip = strip; _markerTan = markerTan; _cellTan = cellTan; _rowByCode = rowByCode;
                _markerTanSize = strip.Size(strip.markerSize) / strip.distance;
                _seen = new int[w * h];
                _queue = new int[w * h];
            }

            public Found Frame(byte[] img)
            {
                var f = new Found { row = -1 };
                if (_locked)
                {
                    const int r = 40;
                    var a = Blobs(img, 0, (int)_lockA.x - r, (int)_lockA.y - r, (int)_lockA.x + r, (int)_lockA.y + r);
                    var b = Blobs(img, 1, (int)_lockB.x - r, (int)_lockB.y - r, (int)_lockB.x + r, (int)_lockB.y + r);
                    if (TryPairs(img, a, b, ref f)) return f;
                }
                _locked = false;
                TryPairs(img, Blobs(img, 0, 0, 0, _w - 1, _h - 1), Blobs(img, 1, 0, 0, _w - 1, _h - 1), ref f);
                return f;
            }

            bool TryPairs(byte[] img, List<Blob> greens, List<Blob> magentas, ref Found f)
            {
                var pairs = new List<(float error, Blob g, Blob m, float s, float u0, float v0)>();
                foreach (var g in greens)
                    foreach (var m in magentas)
                    {
                        float dx = m.center.x - g.center.x;
                        if (dx <= 0 || Mathf.Abs(m.center.y - g.center.y) > 0.15f * dx) continue;
                        if (!Fit(_markerTan, g.center, m.center, _w, out float s, out float u0, out float v0, out float error) || error > 4f) continue;
                        // Both squares about the size the framing says they should be.
                        float side = s * _markerTanSize, expected = side * side;
                        if (g.area < expected * 0.35f || g.area > expected * 2.5f || m.area < expected * 0.35f || m.area > expected * 2.5f) continue;
                        pairs.Add((error, g, m, s, u0, v0));
                    }
                pairs.Sort((x, y) => x.error.CompareTo(y.error));
                foreach (var p in pairs)
                {
                    if (!ReadCode(img, _w, _h, _cellTan, p.s, p.u0, p.v0, _strip, out uint code)) continue;
                    if (!_rowByCode.TryGetValue(code, out int row))
                    {
                        f.otherCode = true; // a valid code, but another take's (or a lucky misread)
                        continue;
                    }
                    f.row = row;
                    f.fit = true;
                    f.s = p.s; f.u0 = p.u0; f.v0 = p.v0; f.error = p.error;
                    _locked = true;
                    _lockA = p.g.center;
                    _lockB = p.m.center;
                    return true;
                }
                return false;
            }

            /// <summary>Solid, roughly square blobs of marker colour inside the box (largest first, at most 12).</summary>
            List<Blob> Blobs(byte[] img, int which, int x0, int y0, int x1, int y1)
            {
                x0 = Mathf.Clamp(x0, 0, _w - 1); x1 = Mathf.Clamp(x1, 0, _w - 1);
                y0 = Mathf.Clamp(y0, 0, _h - 1); y1 = Mathf.Clamp(y1, 0, _h - 1);
                var result = new List<Blob>();
                _stamp++;
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        int start = y * _w + x;
                        if (_seen[start] == _stamp || !Match(img, which, start)) continue;
                        // Flood fill (4 neighbours) within the box.
                        int head = 0, tail = 0, area = 0;
                        int minX = x, maxX = x, minY = y, maxY = y;
                        double sx = 0, sy = 0;
                        _seen[start] = _stamp;
                        _queue[tail++] = start;
                        while (head < tail)
                        {
                            int i = _queue[head++];
                            int px = i % _w, py = i / _w;
                            area++;
                            sx += px; sy += py;
                            if (px < minX) minX = px; if (px > maxX) maxX = px;
                            if (py < minY) minY = py; if (py > maxY) maxY = py;
                            if (px > x0) Visit(img, which, i - 1, ref tail);
                            if (px < x1) Visit(img, which, i + 1, ref tail);
                            if (py > y0) Visit(img, which, i - _w, ref tail);
                            if (py < y1) Visit(img, which, i + _w, ref tail);
                        }
                        if (area < 30 || area > 8000) continue;
                        int bwid = maxX - minX + 1, bhei = maxY - minY + 1;
                        float aspect = (float)bwid / bhei;
                        if (aspect < 0.6f || aspect > 1.6f || area < 0.55f * bwid * bhei) continue;
                        result.Add(new Blob { center = new Vector2((float)(sx / area), (float)(sy / area)), area = area });
                    }
                }
                result.Sort((a, b) => b.area.CompareTo(a.area));
                if (result.Count > 12) result.RemoveRange(12, result.Count - 12);
                return result;
            }

            void Visit(byte[] img, int which, int i, ref int tail)
            {
                if (_seen[i] == _stamp || !Match(img, which, i)) return;
                _seen[i] = _stamp;
                _queue[tail++] = i;
            }

            static bool Match(byte[] img, int which, int pixel)
            {
                int i = pixel * 3;
                return IsMarker(which, img[i], img[i + 1], img[i + 2]);
            }
        }

        /// <summary>
        /// Framing from the two end squares: pixel x = s * tan x + u0, pixel y = -s * tan y + v0 (square
        /// pixels, no roll). Least squares over the 4 coordinates; error = the leftover per coordinate.
        /// </summary>
        static bool Fit(Vector2[] tan, Vector2 pa, Vector2 pb, int w, out float s, out float u0, out float v0, out float error)
        {
            Vector2 mt = (tan[0] + tan[1]) * 0.5f, mp = (pa + pb) * 0.5f;
            Vector2 dt = tan[0] - mt, dp = pa - mp; // the other point is the mirror image
            float den = dt.x * dt.x + dt.y * dt.y;
            s = den > 1e-9f ? (dt.x * dp.x - dt.y * dp.y) / den : 0f;
            u0 = mp.x - s * mt.x;
            v0 = mp.y + s * mt.y;
            Vector2 ea = new Vector2(s * tan[0].x + u0 - pa.x, -s * tan[0].y + v0 - pa.y);
            Vector2 eb = new Vector2(s * tan[1].x + u0 - pb.x, -s * tan[1].y + v0 - pb.y);
            error = Mathf.Sqrt((ea.sqrMagnitude + eb.sqrMagnitude) / 4f);
            // A plausible lens: between about 50 and 140 degrees across.
            float nominal = w * 0.5f;
            return s > nominal * 0.35f && s < nominal * 2.2f;
        }

        static bool ReadCode(byte[] img, int w, int h, Vector2[] cellTan, float s, float u0, float v0, SyncStrip strip, out uint code)
        {
            code = 0;
            var lum = new float[cellTan.Length];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int c = 0; c < cellTan.Length; c++)
            {
                int px = Mathf.RoundToInt(s * cellTan[c].x + u0), py = Mathf.RoundToInt(-s * cellTan[c].y + v0);
                if (px < 2 || py < 2 || px >= w - 2 || py >= h - 2) return false;
                float sum = 0f;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int i = ((py + dy) * w + px + dx) * 3;
                        sum += 0.299f * img[i] + 0.587f * img[i + 1] + 0.114f * img[i + 2];
                    }
                lum[c] = sum / 9f;
                lo = Mathf.Min(lo, lum[c]);
                hi = Mathf.Max(hi, lum[c]);
            }
            if (hi - lo < 60f) return false; // no contrast: not the strip
            float threshold = (lo + hi) * 0.5f;
            var on = new bool[cellTan.Length];
            for (int c = 0; c < on.Length; c++) on[c] = lum[c] > threshold;
            return strip.Decode(on, out code);
        }

        // ------------------------------------------------------------------ ffprobe

        public static string ProbePath(string ffmpeg)
        {
            if (!string.IsNullOrEmpty(ffmpeg) && Path.IsPathRooted(ffmpeg))
            {
                string probe = Path.Combine(Path.GetDirectoryName(ffmpeg), "ffprobe.exe");
                if (File.Exists(probe)) return probe;
            }
            return "ffprobe";
        }

        static bool Probe(string ffprobe, string video, out int width, out int height, out double fps, out string message)
        {
            width = height = 0;
            fps = 30;
            message = "";
            string output = RunText(ffprobe, $"-v error -select_streams v:0 -show_entries stream=width,height,avg_frame_rate -of default=nw=1 \"{video}\"", out string error);
            if (output == null) { message = $"Could not run ffprobe ({ffprobe}): {error}"; return false; }
            foreach (string line in output.Split('\n'))
            {
                string[] kv = line.Trim().Split('=');
                if (kv.Length != 2) continue;
                if (kv[0] == "width") int.TryParse(kv[1], out width);
                else if (kv[0] == "height") int.TryParse(kv[1], out height);
                else if (kv[0] == "avg_frame_rate")
                {
                    string[] r = kv[1].Split('/');
                    if (r.Length == 2 && double.TryParse(r[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double a) &&
                        double.TryParse(r[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double b) && b > 0 && a > 0)
                        fps = a / b;
                }
            }
            if (width <= 0 || height <= 0) { message = "ffprobe found no video in " + video + "\n" + error; return false; }
            return true;
        }

        /// <summary>Presentation times of all video frames (from the packets, without decoding), sorted.</summary>
        static List<double> FrameTimes(string ffprobe, string video)
        {
            var times = new List<double>();
            string output = RunText(ffprobe, $"-v error -select_streams v:0 -show_entries packet=pts_time -of csv=p=0 \"{video}\"", out _);
            if (output == null) return times;
            foreach (string line in output.Split('\n'))
                if (double.TryParse(line.Trim().TrimEnd(','), NumberStyles.Float, CultureInfo.InvariantCulture, out double t)) times.Add(t);
            times.Sort();
            return times;
        }

        /// <summary>
        /// The steady frame rate the cut clips get: the average over the whole video, rounded when it is
        /// nearly whole. Not the most common gap: the Quest records its 72 Hz display at 30 fps by taking
        /// every 2nd or 3rd display frame, so its gaps alternate between 1/36 s and 1/24 s.
        /// </summary>
        static double FrameRate(List<double> times, double fallback)
        {
            if (times.Count < 3) return fallback;
            double span = times[times.Count - 1] - times[0];
            if (span <= 0) return fallback;
            double fps = (times.Count - 1) / span;
            double round = Math.Round(fps);
            return Math.Abs(fps - round) < 0.01 * round ? round : fps;
        }

        static string RunText(string exe, string args, out string error)
        {
            error = "";
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                });
                var err = p.StandardError.ReadToEndAsync();
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                error = err.Result;
                return output;
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
        }

        static float Median(IEnumerable<float> values)
        {
            var list = values.OrderBy(v => v).ToList();
            return list.Count == 0 ? 0f : list[list.Count / 2];
        }

        static double Median(List<double> values)
        {
            var list = values.OrderBy(v => v).ToList();
            return list[list.Count / 2];
        }
    }
}
