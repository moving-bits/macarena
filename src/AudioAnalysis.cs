// Macaroni Macarena – automatic calibration
// Decodes an audio file (Media Foundation, ships with Windows), detects the tempo,
// the beat grid and the start of a 16-beat phrase, and stores the result as
// <audiofile>.cfg in INF/INI format next to the audio file.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MacaroniMacarena
{
    class CalibrationResult
    {
        public double Bpm = 103;
        public int OffsetMs;
        public string Method = "auto";
        public double Confidence = -1;   // share of song segments that fit the fixed grid (0..1)
        public double MusicStartMs = -1;
        public double DurationMs = -1;
        public double MaxDriftMs = -1;
        public string Created = "";
    }

    // ------------------------------------------------------------------
    // .cfg file (INF format, UTF-16 with BOM as usual for Windows INF files)
    // ------------------------------------------------------------------
    static class CalibrationFile
    {
        const string Section = "Calibration";

        public static string PathFor(string audioPath) { return Path.ChangeExtension(audioPath, ".cfg"); }

        public static bool Exists(string audioPath)
        {
            return !string.IsNullOrEmpty(audioPath) && File.Exists(PathFor(audioPath));
        }

        public static bool TryLoad(string audioPath, out CalibrationResult r)
        {
            r = null;
            try
            {
                if (string.IsNullOrEmpty(audioPath)) return false;
                string p = PathFor(audioPath);
                if (!File.Exists(p)) return false;
                Dictionary<string, string> v = ReadSection(p, Section);
                double bpm = GetD(v, "bpm");
                if (bpm < 40 || bpm > 240) return false;
                r = new CalibrationResult();
                r.Bpm = bpm;
                int off;
                if (v.ContainsKey("offsetms") && int.TryParse(v["offsetms"], NumberStyles.Integer, CultureInfo.InvariantCulture, out off))
                    r.OffsetMs = off;
                if (v.ContainsKey("method")) r.Method = v["method"];
                if (v.ContainsKey("created")) r.Created = v["created"];
                r.Confidence = GetD(v, "confidence");
                r.MusicStartMs = GetD(v, "musicstartms");
                r.DurationMs = GetD(v, "durationms");
                r.MaxDriftMs = GetD(v, "maxdriftms");
                return true;
            }
            catch
            {
                r = null;
                return false;
            }
        }

        public static void Save(string audioPath, CalibrationResult r)
        {
            CultureInfo ci = CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; Macaroni Macarena – calibration for the screensaver");
            sb.AppendLine("; Bpm      = tempo in beats per minute");
            sb.AppendLine("; OffsetMs = time from the start of the song to the first dance step (milliseconds)");
            sb.AppendLine("; The values may be adjusted by hand. Delete this file = recalibrate.");
            sb.AppendLine();
            sb.AppendLine("[Version]");
            sb.AppendLine("Signature=\"$Windows NT$\"");
            sb.AppendLine("Format=1");
            sb.AppendLine();
            sb.AppendLine("[" + Section + "]");
            sb.AppendLine("File=\"" + Path.GetFileName(audioPath) + "\"");
            sb.AppendLine("Bpm=" + r.Bpm.ToString("0.000", ci));
            sb.AppendLine("OffsetMs=" + r.OffsetMs.ToString(ci));
            sb.AppendLine("Method=" + r.Method);
            if (r.Confidence >= 0) sb.AppendLine("Confidence=" + r.Confidence.ToString("0.00", ci));
            if (r.MaxDriftMs >= 0) sb.AppendLine("MaxDriftMs=" + r.MaxDriftMs.ToString("0", ci));
            if (r.MusicStartMs >= 0) sb.AppendLine("MusicStartMs=" + r.MusicStartMs.ToString("0", ci));
            if (r.DurationMs >= 0) sb.AppendLine("DurationMs=" + r.DurationMs.ToString("0", ci));
            if (string.IsNullOrEmpty(r.Created)) r.Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", ci);
            sb.AppendLine("Created=" + r.Created);
            File.WriteAllText(PathFor(audioPath), sb.ToString(), Encoding.Unicode);
        }

        // Apply values changed by hand (only write if something has changed)
        public static void UpdateManual(string audioPath, double bpm, int offsetMs)
        {
            CalibrationResult r;
            if (!TryLoad(audioPath, out r)) r = new CalibrationResult();
            if (Math.Abs(r.Bpm - bpm) < 0.0005 && r.OffsetMs == offsetMs && File.Exists(PathFor(audioPath))) return;
            r.Bpm = bpm;
            r.OffsetMs = offsetMs;
            r.Method = "manual";
            r.Created = "";
            Save(audioPath, r);
        }

        static double GetD(Dictionary<string, string> v, string k)
        {
            double d;
            return v.ContainsKey(k) && double.TryParse(v[k], NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : -1;
        }

        static Dictionary<string, string> ReadSection(string path, string section)
        {
            Dictionary<string, string> res = new Dictionary<string, string>();
            bool inSection = false;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[')
                {
                    int e = line.IndexOf(']');
                    inSection = e > 1 && string.Equals(line.Substring(1, e - 1).Trim(), section, StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inSection) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                if (val.Length >= 2 && val[0] == '"' && val[val.Length - 1] == '"') val = val.Substring(1, val.Length - 2);
                res[key] = val;
            }
            return res;
        }
    }

    // ------------------------------------------------------------------
    // Flow: load an existing .cfg or run a calibration
    // ------------------------------------------------------------------
    static class Calibrator
    {
        // progress(Phase, 0..1)
        public static CalibrationResult LoadOrRun(string audioPath, bool force, Action<string, double> progress,
                                                  out bool fromFile, out string saveError)
        {
            fromFile = false;
            saveError = null;
            CalibrationResult r;
            if (!force && CalibrationFile.TryLoad(audioPath, out r))
            {
                fromFile = true;
                return r;
            }

            int sr;
            double lastReport = -1;
            Action<string, double> report = (phase, p) =>
            {
                if (progress == null) return;
                if (p < 1 && Math.Abs(p - lastReport) < 0.01) return;
                lastReport = p;
                progress(phase, p);
            };
            float[] mono = AudioDecoder.DecodeMono(audioPath, 11025, out sr, p => report("Decoding", p));
            lastReport = -1;
            r = BeatAnalyzer.Analyze(mono, sr, p => report("Analyzing", p));
            try { CalibrationFile.Save(audioPath, r); }
            catch (Exception ex) { saveError = ex.Message; }
            return r;
        }
    }

    // ------------------------------------------------------------------
    // Decoding with Media Foundation (MP3, WMA, WAV, M4A/AAC …)
    // ------------------------------------------------------------------
    static class AudioDecoder
    {
        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSourceReader
        {
            void _GetStreamSelection();
            [PreserveSig] int SetStreamSelection(int streamIndex, [MarshalAs(UnmanagedType.Bool)] bool selected);
            void _GetNativeMediaType();
            [PreserveSig] int GetCurrentMediaType(int streamIndex, out IMFMediaType mediaType);
            [PreserveSig] int SetCurrentMediaType(int streamIndex, IntPtr reserved, IMFMediaType mediaType);
            void _SetCurrentPosition();
            [PreserveSig] int ReadSample(int streamIndex, int controlFlags, out int actualStreamIndex, out int streamFlags, out long timestamp, out IMFSample sample);
            void _Flush();
            void _GetServiceForStream();
            [PreserveSig] int GetPresentationAttribute(int streamIndex, [MarshalAs(UnmanagedType.LPStruct)] Guid attribute, IntPtr propVariant);
        }

        // IMFMediaType = IMFAttributes (30 methods) + its own; only the slots in use are spelled out
        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            void _GetItem(); void _GetItemType(); void _CompareItem(); void _Compare();
            [PreserveSig] int GetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, out int value);
            void _GetUINT64(); void _GetDouble(); void _GetGUID(); void _GetStringLength(); void _GetString();
            void _GetAllocatedString(); void _GetBlobSize(); void _GetBlob(); void _GetAllocatedBlob(); void _GetUnknown();
            void _SetItem(); void _DeleteItem(); void _DeleteAllItems(); void _SetUINT32(); void _SetUINT64(); void _SetDouble();
            [PreserveSig] int SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            void _a0(); void _a1(); void _a2(); void _a3(); void _a4(); void _a5(); void _a6(); void _a7(); void _a8(); void _a9();
            void _a10(); void _a11(); void _a12(); void _a13(); void _a14(); void _a15(); void _a16(); void _a17(); void _a18(); void _a19();
            void _a20(); void _a21(); void _a22(); void _a23(); void _a24(); void _a25(); void _a26(); void _a27(); void _a28(); void _a29();
            void _GetSampleFlags(); void _SetSampleFlags(); void _GetSampleTime(); void _SetSampleTime();
            void _GetSampleDuration(); void _SetSampleDuration(); void _GetBufferCount(); void _GetBufferByIndex();
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        }

        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr buffer, out int maxLength, out int currentLength);
            [PreserveSig] int Unlock();
        }

        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IMFMediaType mediaType);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
        static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IMFSourceReader reader);
        [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr pv);

        const int MF_VERSION = 0x00020070;
        const int FirstAudioStream = unchecked((int)0xFFFFFFFD);
        const int AllStreams = unchecked((int)0xFFFFFFFE);
        const int MediaSource = unchecked((int)0xFFFFFFFF);
        const int EndOfStream = 0x2;

        static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        static readonly Guid MF_PD_DURATION = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
        static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00AA00389B71");
        static readonly Guid MFAudioFormat_Float = new Guid("00000003-0000-0010-8000-00AA00389B71");

        static void Check(int hr, string what)
        {
            if (hr < 0) throw new IOException(what + " failed (HRESULT 0x" + hr.ToString("X8") + ")");
        }

        // Returns mono samples, downsampled to about targetRate
        public static float[] DecodeMono(string path, int targetRate, out int sampleRate, Action<double> progress)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Audio file not found.", path);
            Check(MFStartup(MF_VERSION, 0), "MFStartup");
            IMFSourceReader reader = null;
            try
            {
                Check(MFCreateSourceReaderFromURL(Path.GetFullPath(path), IntPtr.Zero, out reader), "Opening the audio file");
                Check(reader.SetStreamSelection(AllStreams, false), "Stream selection");
                Check(reader.SetStreamSelection(FirstAudioStream, true), "Stream selection");

                IMFMediaType want;
                Check(MFCreateMediaType(out want), "MFCreateMediaType");
                want.SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio);
                want.SetGUID(MF_MT_SUBTYPE, MFAudioFormat_Float);
                Check(reader.SetCurrentMediaType(FirstAudioStream, IntPtr.Zero, want), "Setting the output format");
                Marshal.ReleaseComObject(want);

                IMFMediaType cur;
                Check(reader.GetCurrentMediaType(FirstAudioStream, out cur), "Reading the output format");
                int rate, channels;
                Check(cur.GetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, out rate), "Sample rate");
                Check(cur.GetUINT32(MF_MT_AUDIO_NUM_CHANNELS, out channels), "Channel count");
                Marshal.ReleaseComObject(cur);
                if (rate <= 0 || channels <= 0) throw new IOException("Invalid audio format.");

                double duration100ns = GetDuration(reader);
                int decim = Math.Max(1, (int)Math.Round(rate / (double)targetRate));
                sampleRate = rate / decim;

                List<float[]> chunks = new List<float[]>();
                float[] outBuf = new float[1 << 16];
                int outPos = 0;
                double acc = 0;
                int accCount = 0;
                float[] tmp = new float[0];

                while (true)
                {
                    int idx, flags;
                    long ts;
                    IMFSample sample;
                    Check(reader.ReadSample(FirstAudioStream, 0, out idx, out flags, out ts, out sample), "Decoding");
                    if (sample != null)
                    {
                        IMFMediaBuffer buf;
                        Check(sample.ConvertToContiguousBuffer(out buf), "Buffer");
                        IntPtr p;
                        int max, len;
                        Check(buf.Lock(out p, out max, out len), "Locking the buffer");
                        int n = len / 4;
                        if (tmp.Length < n) tmp = new float[n];
                        Marshal.Copy(p, tmp, 0, n);
                        buf.Unlock();
                        Marshal.ReleaseComObject(buf);
                        Marshal.ReleaseComObject(sample);

                        for (int i = 0; i + channels <= n; i += channels)
                        {
                            double m = 0;
                            for (int c = 0; c < channels; c++) m += tmp[i + c];
                            acc += m / channels;
                            if (++accCount == decim)
                            {
                                outBuf[outPos++] = (float)(acc / decim);
                                acc = 0;
                                accCount = 0;
                                if (outPos == outBuf.Length)
                                {
                                    chunks.Add(outBuf);
                                    outBuf = new float[outBuf.Length];
                                    outPos = 0;
                                }
                            }
                        }
                        if (progress != null && duration100ns > 0) progress(Math.Min(1.0, ts / duration100ns));
                    }
                    if ((flags & EndOfStream) != 0) break;
                }

                float[] result = new float[chunks.Count * outBuf.Length + outPos];
                int o = 0;
                foreach (float[] ch in chunks) { Array.Copy(ch, 0, result, o, ch.Length); o += ch.Length; }
                Array.Copy(outBuf, 0, result, o, outPos);
                if (progress != null) progress(1.0);
                return result;
            }
            finally
            {
                if (reader != null) Marshal.ReleaseComObject(reader);
                MFShutdown();
            }
        }

        static double GetDuration(IMFSourceReader reader)
        {
            IntPtr pv = Marshal.AllocCoTaskMem(32);
            try
            {
                for (int i = 0; i < 32; i++) Marshal.WriteByte(pv, i, 0);
                if (reader.GetPresentationAttribute(MediaSource, MF_PD_DURATION, pv) < 0) return 0;
                long v = Marshal.ReadInt64(pv, 8);
                PropVariantClear(pv);
                return v;
            }
            catch { return 0; }
            finally { Marshal.FreeCoTaskMem(pv); }
        }
    }

    // ------------------------------------------------------------------
    // Beat and phrase detection
    // ------------------------------------------------------------------
    static class BeatAnalyzer
    {
        const int N = 512;      // FFT length (≈ 46 ms at 11 kHz)
        const int Hop = 64;     // hop size (≈ 5.8 ms)
        const int Bands = 12;   // bands for the timbre per beat

        public static CalibrationResult Analyze(float[] x, int sr, Action<double> progress)
        {
            int frames = (x.Length - N) / Hop;
            if (frames < 2000) throw new InvalidOperationException("The audio file is too short for a calibration.");
            double fr = sr / (double)Hop;

            // --- 1. Spectral flux (onset strength) and band energies per frame
            double[] win = new double[N];
            for (int i = 0; i < N; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N);
            int bins = N / 2;
            int[] bandOf = new int[bins + 1];
            for (int b = 0; b <= bins; b++)
            {
                double f = b * sr / (double)N;
                bandOf[b] = (f < 50 || f > 5000) ? -1 : Math.Min(Bands - 1, (int)(Bands * Math.Log(f / 50) / Math.Log(5000 / 50.0)));
            }
            double[] re = new double[N], im = new double[N];
            double[] prev = new double[bins + 1], cur = new double[bins + 1];
            double[] flux = new double[frames], rms = new double[frames];
            float[] bandE = new float[frames * Bands];

            for (int t = 0; t < frames; t++)
            {
                int s0 = t * Hop;
                double e = 0;
                for (int i = 0; i < N; i++)
                {
                    double v = x[s0 + i];
                    e += v * v;
                    re[i] = v * win[i];
                    im[i] = 0;
                }
                rms[t] = Math.Sqrt(e / N);
                Fft(re, im);
                double fl = 0;
                for (int b = 1; b <= bins; b++)
                {
                    double mag2 = re[b] * re[b] + im[b] * im[b];
                    double l = Math.Log(1 + 10 * Math.Sqrt(mag2));
                    cur[b] = l;
                    double d = l - prev[b];
                    if (d > 0 && t > 0) fl += d;
                    if (bandOf[b] >= 0) bandE[t * Bands + bandOf[b]] += (float)mag2;
                }
                flux[t] = fl;
                double[] sw = prev; prev = cur; cur = sw;
                if (progress != null && (t & 2047) == 0) progress(0.5 * t / frames);
            }

            // --- 2. Onset curve: subtract the local mean, smooth, normalize
            double[] O = new double[frames];
            int W = (int)(fr * 0.25);
            double run = 0;
            for (int t = 0; t < frames; t++)
            {
                run += flux[t];
                if (t - 2 * W - 1 >= 0) run -= flux[t - 2 * W - 1];
                int c = t - W;
                if (c >= 0) O[c] = Math.Max(0, flux[c] - run / (2 * W + 1));
            }
            O = Gauss(O, 1.5);
            double mean = 0;
            foreach (double v in O) mean += v;
            mean /= frames;
            if (mean <= 0) throw new InvalidOperationException("No rhythm was found in the file.");
            for (int t = 0; t < frames; t++) O[t] /= mean;

            // Music start: first frame above 5 % of the loud level
            double[] sorted = (double[])rms.Clone();
            Array.Sort(sorted);
            double loud = sorted[(int)(sorted.Length * 0.95)];
            int startFrame = 0;
            while (startFrame < frames - 1 && rms[startFrame] < loud * 0.05) startFrame++;
            int endFrame = frames - 1;
            while (endFrame > startFrame && rms[endFrame] < loud * 0.05) endFrame--;

            // --- 3. Tempo: comb filter over the onset curve (coarse, then fine)
            double bestBpm = 0, bestScore = -1, phase;
            for (double bpm = 70; bpm <= 180; bpm += 0.05)
            {
                double sc = Comb(O, fr * 60 / bpm, 1.0, startFrame, endFrame, out phase);
                double oct = Math.Log(bpm / 110.0, 2) / 0.8;
                sc *= Math.Exp(-0.5 * oct * oct);  // weak preference for danceable tempos
                if (sc > bestScore) { bestScore = sc; bestBpm = bpm; }
            }
            if (progress != null) progress(0.7);

            double fineBpm = bestBpm, finePhase = 0;
            bestScore = -1;
            for (double bpm = bestBpm - 0.08; bpm <= bestBpm + 0.08; bpm += 0.001)
            {
                double sc = Comb(O, fr * 60 / bpm, 0.2, startFrame, endFrame, out phase);
                if (sc > bestScore) { bestScore = sc; fineBpm = bpm; finePhase = phase; }
            }
            double P = fr * 60 / fineBpm;
            if (progress != null) progress(0.85);

            // --- 4. Does a fixed grid fit the whole song? (drift per 32 beats)
            int segOk = 0, segAll = 0;
            double maxDrift = 0;
            for (double segStart = finePhase; segStart + 32 * P < frames - 1; segStart += 32 * P)
            {
                double segScore = 0;
                for (int k = 0; k < 32; k++) segScore += Interp(O, segStart + k * P);
                if (segScore / 32 < 0.8 || segStart < startFrame || segStart + 32 * P > endFrame) continue;
                double bestD = 0, best = -1;
                for (double d = -0.2 * P; d <= 0.2 * P; d += 0.25)
                {
                    double s = 0;
                    for (int k = 0; k < 32; k++) s += Interp(O, segStart + k * P + d);
                    if (s > best) { best = s; bestD = d; }
                }
                double ms = Math.Abs(bestD) / fr * 1000;
                segAll++;
                if (ms <= 30) segOk++;
                maxDrift = Math.Max(maxDrift, ms);
            }

            // --- 5. Phrase start (which beat is "step 1" of 16)
            int K = (int)((frames - 1 - finePhase) / P) - 1;
            double[][] feat = new double[Math.Max(K, 0)][];
            for (int k = 0; k < K; k++)
            {
                double[] f = new double[Bands];
                int a = (int)(finePhase + k * P), b = (int)(finePhase + (k + 1) * P);
                for (int t = a; t < b; t++)
                    for (int j = 0; j < Bands; j++) f[j] += bandE[t * Bands + j];
                for (int j = 0; j < Bands; j++) f[j] = Math.Log(1e-6 + f[j] / Math.Max(1, b - a));
                feat[k] = f;
            }
            double[] phraseScore = new double[16];
            int[] widths = { 4, 8, 16 };
            double[] weights = { 0.25, 1.0, 1.0 };
            for (int wi = 0; wi < widths.Length; wi++)
            {
                int w = widths[wi];
                for (int k = w; k + w <= K; k++)
                {
                    double nov = Novelty(feat, k, w);
                    if (w == 4)
                        for (int m = k % 4; m < 16; m += 4) phraseScore[m] += weights[wi] * nov / 4;
                    else
                        phraseScore[k % 16] += weights[wi] * nov;
                }
            }
            int kStart = Math.Max(0, (int)Math.Ceiling((startFrame - finePhase) / P - 0.5));
            double maxPhrase = 0;
            foreach (double v in phraseScore) maxPhrase = Math.Max(maxPhrase, v);
            phraseScore[kStart % 16] += 0.15 * maxPhrase; // the start of the music is often a phrase start
            int bestM = 0;
            for (int m = 1; m < 16; m++) if (phraseScore[m] > phraseScore[bestM]) bestM = m;

            int kCycle = bestM;
            while (finePhase + kCycle * P < startFrame - P / 2) kCycle += 16;

            CalibrationResult r = new CalibrationResult();
            r.Bpm = Math.Round(fineBpm, 3);
            r.OffsetMs = (int)Math.Round(FrameMs(finePhase + kCycle * P, sr));
            r.Confidence = segAll > 0 ? segOk / (double)segAll : 0;
            r.MaxDriftMs = Math.Round(maxDrift);
            r.MusicStartMs = Math.Round(FrameMs(startFrame, sr));
            r.DurationMs = Math.Round(x.Length * 1000.0 / sr);
            r.Method = "auto";
            if (progress != null) progress(1.0);
            return r;
        }

        static double FrameMs(double frame, int sr)
        {
            return (frame * Hop + N / 2.0) * 1000.0 / sr;
        }

        static double Interp(double[] a, double p)
        {
            if (p < 0 || p >= a.Length - 1) return 0;
            int i = (int)p;
            double f = p - i;
            return a[i] * (1 - f) + a[i + 1] * f;
        }

        // Mean onset strength on a beat grid; returns the best phase
        static double Comb(double[] O, double period, double phaseStep, int from, int to, out double bestPhase)
        {
            double best = -1;
            bestPhase = 0;
            for (double ph = 0; ph < period; ph += phaseStep)
            {
                double s = 0;
                int n = 0;
                double p = ph;
                while (p < from) p += period;
                for (; p < to; p += period) { s += Interp(O, p); n++; }
                if (n == 0) continue;
                s /= n;
                if (s > best) { best = s; bestPhase = ph; }
            }
            return best;
        }

        static double Novelty(double[][] feat, int k, int w)
        {
            int dims = feat[0].Length;
            double d = 0;
            for (int j = 0; j < dims; j++)
            {
                double a = 0, b = 0;
                for (int i = k - w; i < k; i++) a += feat[i][j];
                for (int i = k; i < k + w; i++) b += feat[i][j];
                double diff = (b - a) / w;
                d += diff * diff;
            }
            return Math.Sqrt(d);
        }

        static double[] Gauss(double[] a, double sigma)
        {
            int r = (int)Math.Ceiling(sigma * 3);
            double[] k = new double[2 * r + 1];
            double sum = 0;
            for (int i = -r; i <= r; i++) { k[i + r] = Math.Exp(-0.5 * i * i / (sigma * sigma)); sum += k[i + r]; }
            double[] o = new double[a.Length];
            for (int t = 0; t < a.Length; t++)
            {
                double s = 0;
                for (int i = -r; i <= r; i++)
                {
                    int j = t + i;
                    if (j >= 0 && j < a.Length) s += a[j] * k[i + r];
                }
                o[t] = s / sum;
            }
            return o;
        }

        static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi;
                        re[a] += xr; im[a] += xi;
                        double nr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = nr;
                    }
                }
            }
        }
    }
}
