#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// A room-view take loaded on the PC (see <see cref="TakeFiles"/>): the MIDI events, the eye poses of
    /// every app frame (keyboard space) and, once the Quest video has been matched, which app moment and
    /// framing every video frame shows. All times are on the MIDI timeline: 0 = the beep.
    /// </summary>
    public class TakeData
    {
        public struct MidiEvent { public double time; public byte status, data1, data2; }

        /// <summary>One app frame: its frame number (the strip's code), time and eyes (keyboard space).</summary>
        public struct EyeRow { public int frame; public double time; public Pose center, left; }

        /// <summary>
        /// One frame of the take in the Quest video: the app moment it shows, and the framing (focal length
        /// and centre in pixels of the full video frame, for the left eye: pixel x = focal * x/z + cx,
        /// pixel y (down) = -focal * y/z + cy).
        /// </summary>
        public struct SyncRow { public int videoFrame; public double videoTime, time; public bool decoded; public float focal, cx, cy; }

        public string basePath;
        public TakeInfo info;
        public readonly List<MidiEvent> midi = new List<MidiEvent>();
        public readonly List<EyeRow> rows = new List<EyeRow>();

        public readonly List<SyncRow> sync = new List<SyncRow>();
        public string syncVideo = "";
        public int videoWidth, videoHeight;
        public double videoFps;
        public string syncReport = "";

        public double Length => info != null && info.length > 0 ? info.length : (midi.Count > 0 ? midi[midi.Count - 1].time : 0);

        /// <summary>Loads base.mid, base.take.json and base.frames.csv (and base.sync.csv when there is one).</summary>
        public static TakeData Load(string midiPath)
        {
            var d = new TakeData { basePath = Path.ChangeExtension(midiPath, null) };
            string b = d.basePath;
            if (!File.Exists(b + TakeFiles.Info) || !File.Exists(b + TakeFiles.Frames))
                throw new FileNotFoundException("This take has no head movement saved with it (" + Path.GetFileName(b + TakeFiles.Frames) +
                                                " is missing). Only takes recorded in room view have it.");
            d.info = JsonUtility.FromJson<TakeInfo>(File.ReadAllText(b + TakeFiles.Info));
            if (d.info.strip == null) d.info.strip = new SyncStrip();
            if (File.Exists(midiPath)) d.midi.AddRange(ReadMidi(midiPath));

            var c = CultureInfo.InvariantCulture;
            foreach (var row in ReadCsv(b + TakeFiles.Frames))
            {
                if (row.Length < 16) continue;
                d.rows.Add(new EyeRow
                {
                    frame = int.Parse(row[0], c),
                    time = double.Parse(row[1], c),
                    center = ParsePose(row, 2),
                    left = ParsePose(row, 9),
                });
            }
            if (d.rows.Count == 0) throw new InvalidDataException("The take's frame list is empty.");
            d.LoadSync();
            return d;
        }

        /// <summary>The left eye relative to the centre eye (constant; the median of the take).</summary>
        public Pose LeftFromCenter()
        {
            var row = rows[rows.Count / 2];
            return Mul(Inverse(row.center), row.left);
        }

        /// <summary>The left eye at a take time (keyboard space), between the two nearest app frames.</summary>
        public Pose LeftEyeAt(double time)
        {
            int i = Search(time);
            var a = rows[Mathf.Clamp(i, 0, rows.Count - 1)];
            var b = rows[Mathf.Clamp(i + 1, 0, rows.Count - 1)];
            float k = b.time > a.time ? Mathf.Clamp01((float)((time - a.time) / (b.time - a.time))) : 0f;
            return new Pose(Vector3.Lerp(a.left.position, b.left.position, k), Quaternion.Slerp(a.left.rotation, b.left.rotation, k));
        }

        int Search(double time)
        {
            int lo = 0, hi = rows.Count - 1, found = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (rows[mid].time <= time) { found = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            return found;
        }

        // ------------------------------------------------------------------ sync file

        public bool HasSync => sync.Count > 0;

        public void SaveSync()
        {
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("# video=").Append(syncVideo).Append('\n');
            sb.Append("# width=").Append(videoWidth).Append('\n');
            sb.Append("# height=").Append(videoHeight).Append('\n');
            sb.Append("# fps=").Append(videoFps.ToString("0.######", c)).Append('\n');
            foreach (string line in syncReport.Split('\n'))
                if (line.Trim().Length > 0) sb.Append("# report=").Append(line.TrimEnd()).Append('\n');
            sb.Append("videoFrame,videoTime,time,decoded,focal,cx,cy\n");
            foreach (var s in sync)
            {
                sb.Append(s.videoFrame).Append(',')
                  .Append(s.videoTime.ToString("0.000000", c)).Append(',')
                  .Append(s.time.ToString("0.000000", c)).Append(',')
                  .Append(s.decoded ? 1 : 0).Append(',')
                  .Append(s.focal.ToString("0.00", c)).Append(',')
                  .Append(s.cx.ToString("0.00", c)).Append(',')
                  .Append(s.cy.ToString("0.00", c)).Append('\n');
            }
            File.WriteAllText(basePath + TakeFiles.Sync, sb.ToString());
        }

        public bool LoadSync()
        {
            sync.Clear();
            string path = basePath + TakeFiles.Sync;
            if (!File.Exists(path)) return false;
            var c = CultureInfo.InvariantCulture;
            var report = new StringBuilder();
            bool header = true;
            foreach (string line in File.ReadLines(path))
            {
                if (line.StartsWith("#"))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string key = line.Substring(1, eq - 1).Trim(), value = line.Substring(eq + 1);
                    if (key == "video") syncVideo = value;
                    else if (key == "width") videoWidth = int.Parse(value, c);
                    else if (key == "height") videoHeight = int.Parse(value, c);
                    else if (key == "fps") videoFps = double.Parse(value, c);
                    else if (key == "report") report.AppendLine(value);
                    continue;
                }
                if (header) { header = false; continue; }
                var r = line.Split(',');
                if (r.Length < 7) continue;
                sync.Add(new SyncRow
                {
                    videoFrame = int.Parse(r[0], c),
                    videoTime = double.Parse(r[1], c),
                    time = double.Parse(r[2], c),
                    decoded = r[3] == "1",
                    focal = float.Parse(r[4], c),
                    cx = float.Parse(r[5], c),
                    cy = float.Parse(r[6], c),
                });
            }
            syncReport = report.ToString();
            return sync.Count > 0;
        }

        // ------------------------------------------------------------------ pose math

        public static Pose Mul(Pose a, Pose b) => new Pose(a.position + a.rotation * b.position, a.rotation * b.rotation);

        public static Pose Inverse(Pose p)
        {
            Quaternion inv = Quaternion.Inverse(p.rotation);
            return new Pose(inv * -p.position, inv);
        }

        // ------------------------------------------------------------------ files

        static Pose ParsePose(string[] row, int start)
        {
            float F(int i) => float.Parse(row[start + i], CultureInfo.InvariantCulture);
            var q = new Quaternion(F(3), F(4), F(5), F(6));
            if (q.x == 0 && q.y == 0 && q.z == 0 && q.w == 0) q = Quaternion.identity;
            return new Pose(new Vector3(F(0), F(1), F(2)), q.normalized);
        }

        static IEnumerable<string[]> ReadCsv(string path)
        {
            bool header = true;
            foreach (string line in File.ReadLines(path))
            {
                if (header) { header = false; continue; }
                if (line.Length == 0) continue;
                yield return line.Split(',');
            }
        }

        /// <summary>Reads a Standard MIDI File (format 0 or 1) into events with times in seconds.</summary>
        public static List<MidiEvent> ReadMidi(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            int pos = 0;
            uint U32() { uint v = (uint)(b[pos] << 24 | b[pos + 1] << 16 | b[pos + 2] << 8 | b[pos + 3]); pos += 4; return v; }
            int U16() { int v = b[pos] << 8 | b[pos + 1]; pos += 2; return v; }
            int VarLen() { int v = 0; byte c; do { c = b[pos++]; v = (v << 7) | (c & 0x7F); } while ((c & 0x80) != 0); return v; }

            if (Encoding.ASCII.GetString(b, 0, 4) != "MThd") throw new InvalidDataException("Not a MIDI file: " + path);
            pos = 4;
            uint headerLength = U32();
            U16(); // format
            int tracks = U16();
            int division = U16();
            pos = 8 + (int)headerLength;
            if ((division & 0x8000) != 0) throw new InvalidDataException("SMPTE-timed MIDI files are not supported.");

            var raw = new List<(long tick, int order, byte s, byte d1, byte d2)>();
            var tempos = new List<(long tick, int micros)> { (0, 500000) };
            int order = 0;
            for (int t = 0; t < tracks && pos + 8 <= b.Length; t++)
            {
                string id = Encoding.ASCII.GetString(b, pos, 4);
                pos += 4;
                int length = (int)U32();
                int end = pos + length;
                if (id != "MTrk") { pos = end; continue; }
                long tick = 0;
                byte running = 0;
                while (pos < end)
                {
                    tick += VarLen();
                    byte status = b[pos];
                    if (status == 0xFF)
                    {
                        pos++;
                        byte type = b[pos++];
                        int len = VarLen();
                        if (type == 0x51 && len == 3) tempos.Add((tick, b[pos] << 16 | b[pos + 1] << 8 | b[pos + 2]));
                        pos += len;
                        continue;
                    }
                    if (status == 0xF0 || status == 0xF7) { pos++; pos += VarLen(); continue; }
                    if ((status & 0x80) != 0) { running = status; pos++; }
                    int type2 = running & 0xF0;
                    byte d1 = b[pos++];
                    byte d2 = (type2 == 0xC0 || type2 == 0xD0) ? (byte)0 : b[pos++];
                    raw.Add((tick, order++, running, d1, d2));
                }
                pos = end;
            }

            tempos.Sort((x, y) => x.tick.CompareTo(y.tick));
            raw.Sort((x, y) => x.tick != y.tick ? x.tick.CompareTo(y.tick) : x.order.CompareTo(y.order));
            var result = new List<MidiEvent>(raw.Count);
            foreach (var e in raw)
            {
                // Seconds = sum over tempo segments up to this tick.
                double seconds = 0;
                for (int i = 0; i < tempos.Count; i++)
                {
                    long from = tempos[i].tick;
                    if (from >= e.tick) break;
                    long to = i + 1 < tempos.Count ? Math.Min(tempos[i + 1].tick, e.tick) : e.tick;
                    seconds += (to - from) * (tempos[i].micros * 1e-6) / division;
                }
                result.Add(new MidiEvent { time = seconds, status = e.s, data1 = e.d1, data2 = e.d2 });
            }
            return result;
        }
    }
}
#endif
