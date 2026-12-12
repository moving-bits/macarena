// MacaroniCalibrate.exe – command-line tool for the automatic calibration
// Usage: MacaroniCalibrate.exe <file or folder> [...] [--force]

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MacaroniMacarena
{
    static class CalibrateTool
    {
        static readonly string[] Patterns = { "*.mp3", "*.wav", "*.wma", "*.m4a" };

        static int Main(string[] args)
        {
            bool force = false;
            List<string> files = new List<string>();
            foreach (string a in args)
            {
                if (a == "--force" || a == "-f" || a == "/f") { force = true; continue; }
                if (Directory.Exists(a))
                {
                    foreach (string p in Patterns) files.AddRange(Directory.GetFiles(a, p));
                }
                else files.Add(a);
            }

            if (files.Count == 0)
            {
                Console.WriteLine("Macaroni Macarena – automatic calibration");
                Console.WriteLine();
                Console.WriteLine("Usage:  MacaroniCalibrate.exe <audio file or folder> [...] [--force]");
                Console.WriteLine();
                Console.WriteLine("Creates a .cfg file (INF format) with tempo and offset next to each audio file.");
                Console.WriteLine("If the .cfg file already exists, it is only read; --force forces a new analysis.");
                return 1;
            }

            files.Sort(StringComparer.OrdinalIgnoreCase);
            int rc = 0;
            CultureInfo ci = CultureInfo.InvariantCulture;
            foreach (string f in files)
            {
                Console.WriteLine(Path.GetFileName(f));
                try
                {
                    bool fromFile;
                    string saveError;
                    DateTime t0 = DateTime.Now;
                    CalibrationResult r = Calibrator.LoadOrRun(f, force,
                        (phase, p) => { if (!Console.IsOutputRedirected) Console.Write("\r  {0} … {1,3} %   ", phase, (int)(p * 100)); },
                        out fromFile, out saveError);
                    if (!Console.IsOutputRedirected) Console.Write("\r                                  \r");
                    Console.WriteLine(string.Format(ci, "  Tempo {0:0.000} BPM, first step at {1} ms", r.Bpm, r.OffsetMs));
                    if (r.Confidence >= 0)
                        Console.WriteLine(string.Format(ci, "  Grid fits {0:0} % of the song, largest deviation {1:0} ms", r.Confidence * 100, r.MaxDriftMs));
                    if (fromFile)
                        Console.WriteLine("  (read from existing " + Path.GetFileName(CalibrationFile.PathFor(f)) + ", no analysis needed)");
                    else if (saveError != null)
                    {
                        Console.WriteLine("  ERROR saving the .cfg: " + saveError);
                        rc = 2;
                    }
                    else
                        Console.WriteLine(string.Format(ci, "  → {0} written ({1:0.0} s)", Path.GetFileName(CalibrationFile.PathFor(f)), (DateTime.Now - t0).TotalSeconds));
                }
                catch (Exception ex)
                {
                    Console.WriteLine();
                    Console.WriteLine("  ERROR: " + ex.Message);
                    rc = 2;
                }
            }
            return rc;
        }
    }
}
