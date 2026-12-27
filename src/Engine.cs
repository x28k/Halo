using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Halo
{
    public enum Kind { Image, Gif, Video, Audio, Archive, Other }

    /// <summary>An error whose message is short enough to show to the user.</summary>
    public class HaloException : Exception
    {
        public HaloException(string message) : base(message) { }
    }

    public static class Tools
    {
        public static readonly string FFmpeg = FindFFmpeg();
        public static readonly string FFprobe = Sibling(FFmpeg, "ffprobe.exe");
        public static readonly string WinRar = FindWinRar();
        public static readonly string Rar = Sibling(WinRar, "Rar.exe");
        public static readonly string UnRar = Sibling(WinRar, "UnRAR.exe");
        public static readonly string Tar = Existing(Path.Combine(Environment.SystemDirectory, "tar.exe"));

        static string Existing(string path) { return File.Exists(path) ? path : null; }

        static string Sibling(string exe, string name)
        {
            return exe == null ? null : Existing(Path.Combine(Path.GetDirectoryName(exe), name));
        }

        static string FindFFmpeg()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            try
            {
                var packages = Path.Combine(local, @"Microsoft\WinGet\Packages");
                if (Directory.Exists(packages))
                    foreach (var p in Directory.GetDirectories(packages, "*FFmpeg*"))
                        foreach (var v in Directory.GetDirectories(p))
                        {
                            var exe = Existing(Path.Combine(v, @"bin\ffmpeg.exe"));
                            if (exe != null) return exe;
                        }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    var d = dir.Trim().Trim('"');
                    if (!Path.IsPathRooted(d)) continue;
                    var exe = Existing(Path.Combine(d, "ffmpeg.exe"));
                    if (exe != null) return exe;
                }
                catch (ArgumentException) { }
            }
            return null;
        }

        static string FindWinRar()
        {
            foreach (var v in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
            {
                var root = Environment.GetEnvironmentVariable(v);
                if (string.IsNullOrEmpty(root)) continue;
                var exe = Existing(Path.Combine(root, @"WinRAR\WinRAR.exe"));
                if (exe != null) return exe;
            }
            return null;
        }
    }

    public static class Formats
    {
        public const string Smaller = "Smaller", Extract = "Extract", Archive = "Archive", Back = "Back";

        static readonly HashSet<string> Images = Set("jpg png webp bmp ico tiff heic heif avif jfif");
        static readonly HashSet<string> Videos = Set("mp4 mkv mov webm avi wmv flv m4v mpg mpeg ts m2ts 3gp");
        static readonly HashSet<string> Audios = Set("mp3 wav flac m4a aac ogg opus wma");
        static readonly HashSet<string> Archives = Set("zip rar 7z tar tar.gz tgz tar.xz tar.bz2");

        static HashSet<string> Set(string s) { return new HashSet<string>(s.Split(' ')); }

        public static string Ext(string path)
        {
            var name = Path.GetFileName(path).ToLowerInvariant();
            foreach (var c in new[] { "tar.gz", "tar.xz", "tar.bz2" })
                if (name.EndsWith("." + c)) return c;
            var e = Path.GetExtension(name).TrimStart('.');
            return e == "jpeg" ? "jpg" : e == "tif" ? "tiff" : e;
        }

        public static string BaseName(string path)
        {
            var name = Path.GetFileName(path);
            if (Directory.Exists(path)) return name;
            var ext = Ext(path);
            if (ext.StartsWith("tar.")) return name.Substring(0, name.Length - ext.Length - 1);
            var b = Path.GetFileNameWithoutExtension(name);
            return b.Length == 0 ? name : b;
        }

        public static Kind KindOf(string path)
        {
            if (Directory.Exists(path)) return Kind.Other;
            var e = Ext(path);
            if (e == "gif") return Kind.Gif;
            if (Images.Contains(e)) return Kind.Image;
            if (Videos.Contains(e)) return Kind.Video;
            if (Audios.Contains(e)) return Kind.Audio;
            if (Archives.Contains(e)) return Kind.Archive;
            return Kind.Other;
        }

        static List<string> ArchiveTargets()
        {
            var l = new List<string> { "ZIP" };
            if (Tools.Rar != null) l.Add("RAR");
            if (Tools.Tar != null) { l.Add("7Z"); l.Add("TAR"); }
            return l;
        }

        /// <summary>The choices to show for a selection. Only offers what this PC can really do.</summary>
        public static List<string> For(IList<string> files, bool archiveMenu)
        {
            var kinds = files.Select(KindOf).Distinct().ToList();
            if (kinds.Count == 2 && kinds.Contains(Kind.Image) && kinds.Contains(Kind.Gif))
                kinds = new List<Kind> { Kind.Image };
            var kind = kinds.Count == 1 ? kinds[0] : Kind.Other;
            bool ff = Tools.FFmpeg != null;
            var media = new List<string>();

            if (kind == Kind.Image)
                media.AddRange(ff ? new[] { "PNG", "JPG", "WEBP", "GIF", "BMP", "ICO", "PDF", Smaller }
                                  : new[] { "PNG", "JPG", "GIF", "BMP", "ICO", "PDF", Smaller });
            else if (kind == Kind.Gif)
                media.AddRange(ff ? new[] { "MP4", "WEBP", "PNG", "JPG", "BMP", "ICO", "PDF" }
                                  : new[] { "PNG", "JPG", "BMP", "ICO", "PDF" });
            else if (kind == Kind.Video && ff)
                media.AddRange(new[] { "MP4", "MKV", "MOV", "WEBM", "AVI", "GIF", "MP3", Smaller });
            else if (kind == Kind.Audio && ff)
                media.AddRange(new[] { "MP3", "WAV", "FLAC", "M4A", "OGG", "OPUS" });

            var exts = files.Select(Ext).Distinct().ToList();
            string own = exts.Count == 1 ? exts[0].ToUpperInvariant() : null;

            if (kind == Kind.Archive)
            {
                var l = new List<string> { Extract };
                l.AddRange(ArchiveTargets().Where(t => t != own));
                return l;
            }
            if (media.Count == 0) return ArchiveTargets();
            if (archiveMenu)
            {
                var l = ArchiveTargets();
                l.Add(Back);
                return l;
            }
            media.Remove(own);
            media.Add(Archive);
            return media;
        }
    }

    public class Result
    {
        public readonly List<string> Saved = new List<string>();
        public readonly List<string> Errors = new List<string>();
        public int Skipped;
    }

    public class Engine
    {
        readonly CancellationToken cancel;
        readonly Action<double> progress; // 0..1, or -1 when unknown
        string temp;

        public Engine(CancellationToken cancel, Action<double> progress)
        {
            this.cancel = cancel;
            this.progress = progress;
        }

        /// <summary>Must run on an STA thread: WPF imaging is used for resizing.</summary>
        public Result Run(IList<string> files, string target)
        {
            var result = new Result();
            temp = Path.Combine(Path.GetTempPath(), "Halo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                bool packing = target == "ZIP" || target == "RAR" || target == "7Z" || target == "TAR";
                if (packing && !files.All(f => Formats.KindOf(f) == Kind.Archive))
                {
                    Guard(files[0], result, delegate { result.Saved.Add(Pack(files, target.ToLowerInvariant())); });
                    return result;
                }
                for (int i = 0; i < files.Count; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var file = files[i];
                    int index = i;
                    Action<double> part = p => progress(p < 0 ? (files.Count == 1 ? -1 : (double)index / files.Count)
                                                              : (index + Math.Min(p, 1)) / files.Count);
                    if (Formats.Ext(file).ToUpperInvariant() == target) { result.Skipped++; continue; }
                    part(-1);
                    Guard(file, result, delegate { result.Saved.Add(One(file, target, part)); });
                }
                return result;
            }
            finally
            {
                try { Directory.Delete(temp, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static void Guard(string file, Result result, Action work)
        {
            try { work(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                string m = e is HaloException ? e.Message
                    : e is UnauthorizedAccessException ? "No permission to save here"
                    : e is OutOfMemoryException ? "File is too large"
                    : e.Message;
                result.Errors.Add(Path.GetFileName(file) + ": " + Words.T(m));
            }
        }

        string One(string file, string target, Action<double> part)
        {
            var kind = Formats.KindOf(file);
            if (kind != Kind.Other && kind != Kind.Archive && new FileInfo(file).Length == 0)
                throw new HaloException("File is empty");
            switch (kind)
            {
                case Kind.Image: return ConvertImage(file, target);
                case Kind.Gif:
                    if (target == "MP4") return ConvertVideo(file, target, part);
                    if (target == "WEBP")
                    {
                        var o = Temp("webp");
                        FFmpeg(Q(file) + " -c:v libwebp_anim -loop 0 -q:v 80 " + Q(o), 0, part);
                        return Publish(o, file, "webp", "");
                    }
                    return ConvertImage(file, target);
                case Kind.Video: return ConvertVideo(file, target, part);
                case Kind.Audio: return ConvertAudio(file, target, part);
                case Kind.Archive:
                    if (target == Formats.Extract) return ExtractBeside(file);
                    return Repack(file, target.ToLowerInvariant());
            }
            throw new HaloException("This type is not supported");
        }

        // ---------- output helpers ----------

        string Temp(string ext) { return Path.Combine(temp, Guid.NewGuid().ToString("N") + "." + ext); }

        static string Unique(string dir, string name, string ext)
        {
            string dot = ext.Length == 0 ? "" : "." + ext;
            for (int i = 1; ; i++)
            {
                var p = Path.Combine(dir, name + (i == 1 ? "" : " (" + i + ")") + dot);
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }

        /// <summary>Moves a finished temp file next to the source. Never overwrites anything.</summary>
        string Publish(string made, string source, string ext, string suffix)
        {
            cancel.ThrowIfCancellationRequested();
            if (!File.Exists(made) || new FileInfo(made).Length == 0) throw new HaloException("Nothing was produced");
            var dest = Unique(Path.GetDirectoryName(source), Formats.BaseName(source) + suffix, ext);
            File.Move(made, dest);
            return dest;
        }

        string PublishSmaller(string made, string source, string ext)
        {
            if (new FileInfo(made).Length >= new FileInfo(source).Length)
                throw new HaloException("Already as small as it gets");
            return Publish(made, source, ext, " (small)");
        }

        // ---------- processes ----------

        static string Q(string s) { return "\"" + s + "\""; }

        int Exec(string exe, string args, Action<string> onLine, out string errors)
        {
            cancel.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = temp
            };
            var err = new StringBuilder();
            using (var p = new Process { StartInfo = info })
            {
                p.OutputDataReceived += (s, e) => { if (e.Data != null && onLine != null) onLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) if (err.Length < 20000) err.AppendLine(e.Data); };
                p.Start();
                p.StandardInput.Close();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                using (cancel.Register(() => { try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }))
                    p.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                lock (err) errors = err.ToString();
                return p.ExitCode;
            }
        }

        void FFmpeg(string args, double seconds, Action<double> part)
        {
            if (Tools.FFmpeg == null) throw new HaloException("FFmpeg is not installed");
            string errors;
            int code = Exec(Tools.FFmpeg, "-hide_banner -loglevel error -nostats -progress pipe:1 -y -i " + args, line =>
            {
                long us;
                if (seconds > 0 && line.StartsWith("out_time_us=") &&
                    long.TryParse(line.Substring(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out us) && us > 0)
                    part(Math.Min(0.99, us / 1e6 / seconds));
            }, out errors);
            if (code != 0)
            {
                Trace.WriteLine(errors);
                throw new HaloException(errors.Contains("No space left") ? "Disk is full" : "File could not be converted");
            }
        }

        class Media { public double Seconds; public string Video, Audio, Pixels; }

        Media Probe(string file)
        {
            var m = new Media();
            if (Tools.FFprobe == null) return m;
            string errors, type = null, codec = null, pix = null;
            bool cover = false;
            int code = Exec(Tools.FFprobe, "-v error -show_entries stream=codec_type,codec_name,pix_fmt:stream_disposition=attached_pic:format=duration -of default " + Q(file), line =>
            {
                if (line.StartsWith("[STREAM]")) { type = codec = pix = null; cover = false; }
                else if (line.StartsWith("codec_name=")) codec = line.Substring(11);
                else if (line.StartsWith("codec_type=")) type = line.Substring(11);
                else if (line.StartsWith("pix_fmt=")) pix = line.Substring(8);
                else if (line == "DISPOSITION:attached_pic=1") cover = true;
                else if (line.StartsWith("[/STREAM]"))
                {
                    if (type == "video" && !cover && m.Video == null) { m.Video = codec ?? "?"; m.Pixels = pix; }
                    if (type == "audio" && m.Audio == null) m.Audio = codec ?? "?";
                }
                else if (line.StartsWith("duration="))
                    double.TryParse(line.Substring(9), NumberStyles.Float, CultureInfo.InvariantCulture, out m.Seconds);
            }, out errors);
            if (code != 0) throw new HaloException("File is damaged or not supported");
            return m;
        }

        // ---------- video and audio ----------

        const string Even = "scale=trunc(iw/2)*2:trunc(ih/2)*2";

        string ConvertVideo(string file, string target, Action<double> part)
        {
            var m = Probe(file);
            if (target == "MP3")
            {
                if (Tools.FFprobe != null && m.Audio == null) throw new HaloException("This video has no sound");
                return Audio(file, target, m.Seconds, part);
            }
            if (Tools.FFprobe != null && m.Video == null) throw new HaloException("No video in this file");

            const string map = " -map 0:V:0 -map 0:a:0? -sn -dn ";
            const string h264 = "-c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p -c:a aac -b:a 192k ";
            string ext = target == Formats.Smaller ? "mp4" : target.ToLowerInvariant();
            string o = Temp(ext);

            if (target == "GIF")
            {
                const string size = "fps=15,scale='min(640,iw)':-1:flags=lanczos";
                var palette = Temp("png");
                FFmpeg(Q(file) + " -map 0:V:0 -vf \"" + size + ",palettegen=stats_mode=diff\" -frames:v 1 -update 1 " + Q(palette), 0, part);
                FFmpeg(Q(file) + " -i " + Q(palette) + " -filter_complex \"[0:V:0]" + size + "[v];[v][1:v]paletteuse=dither=bayer:bayer_scale=4\" -loop 0 " + Q(o), m.Seconds, part);
                return Publish(o, file, ext, "");
            }
            if (target == Formats.Smaller)
            {
                const string fit = "scale='trunc(min(1,1280/max(iw,ih))*iw/2)*2':'trunc(min(1,1280/max(iw,ih))*ih/2)*2'";
                FFmpeg(Q(file) + map + "-vf \"" + fit + "\" -c:v libx264 -preset medium -crf 28 -pix_fmt yuv420p -c:a aac -b:a 128k -movflags +faststart " + Q(o), m.Seconds, part);
                return PublishSmaller(o, file, ext);
            }
            if (target == "WEBM")
                FFmpeg(Q(file) + map + "-c:v libvpx-vp9 -crf 32 -b:v 0 -deadline good -cpu-used 5 -row-mt 1 -pix_fmt yuv420p -c:a libopus -ac 2 -b:a 128k " + Q(o), m.Seconds, part);
            else if (target == "AVI")
                FFmpeg(Q(file) + map + "-vf " + Even + " -c:v mpeg4 -q:v 3 -pix_fmt yuv420p -c:a libmp3lame -ac 2 -b:a 192k " + Q(o), m.Seconds, part);
            else
            {
                // Same codecs fit all three containers: repackage in seconds with no quality loss.
                bool copy = m.Video == "h264" && m.Pixels == "yuv420p" && (m.Audio == null || m.Audio == "aac" || m.Audio == "mp3");
                string fast = target == "MKV" ? "" : "-movflags +faststart ";
                bool done = false;
                if (copy)
                {
                    try { FFmpeg(Q(file) + map + "-c copy " + fast + Q(o), m.Seconds, part); done = true; }
                    catch (HaloException) { } // odd timestamps (common in AVI): encode instead
                }
                if (!done) FFmpeg(Q(file) + map + "-vf " + Even + " " + h264 + fast + Q(o), m.Seconds, part);
            }
            return Publish(o, file, ext, "");
        }

        string ConvertAudio(string file, string target, Action<double> part)
        {
            return Audio(file, target, Probe(file).Seconds, part);
        }

        string Audio(string file, string target, double seconds, Action<double> part)
        {
            string codec;
            switch (target)
            {
                case "MP3": codec = "-c:a libmp3lame -q:a 2"; break;
                case "WAV": codec = "-c:a pcm_s16le"; break;
                case "FLAC": codec = "-c:a flac"; break;
                case "M4A": codec = "-c:a aac -b:a 192k"; break;
                case "OGG": codec = "-c:a libvorbis -q:a 6"; break;
                default: codec = "-c:a libopus -b:a 128k"; break;
            }
            string ext = target.ToLowerInvariant(), o = Temp(ext);
            FFmpeg(Q(file) + " -map 0:a:0 -vn " + codec + " " + Q(o), seconds, part);
            return Publish(o, file, ext, "");
        }

        // ---------- images ----------

        string ConvertImage(string file, string target)
        {
            BitmapSource image = Load(file);
            cancel.ThrowIfCancellationRequested();
            if (target == Formats.Smaller) return SmallerImage(file, image);
            string ext = target.ToLowerInvariant(), o = Temp(ext);
            switch (target)
            {
                case "PNG": Encode(new PngBitmapEncoder(), image, o); break;
                case "JPG": Encode(new JpegBitmapEncoder { QualityLevel = 92 }, Flatten(image), o); break;
                case "BMP": Encode(new BmpBitmapEncoder(), Flatten(image), o); break;
                case "ICO": WriteIcon(image, o); break;
                case "PDF": WritePdf(Flatten(image), o); break;
                case "WEBP": FFmpeg(Q(TempPng(image)) + " -c:v libwebp -q:v 88 " + Q(o), 0, null); break;
                case "GIF":
                    if (Tools.FFmpeg == null) Encode(new GifBitmapEncoder(), image, o);
                    else FFmpeg(Q(TempPng(image)) + " -filter_complex \"split[a][b];[a]palettegen[p];[b][p]paletteuse\" " + Q(o), 0, null);
                    break;
                default: throw new HaloException("This type is not supported");
            }
            return Publish(o, file, ext, "");
        }

        string SmallerImage(string file, BitmapSource image)
        {
            double k = Math.Min(1.0, 1920.0 / Math.Max(image.PixelWidth, image.PixelHeight));
            if (k < 1) image = Resize(image, Math.Max(1, (int)Math.Round(image.PixelWidth * k)), Math.Max(1, (int)Math.Round(image.PixelHeight * k)));
            string ext = Formats.Ext(file);
            if (Tools.FFmpeg != null && (ext == "png" || ext == "webp"))
            {
                var o = Temp(ext);
                FFmpeg(Q(TempPng(image)) + (ext == "png"
                    ? " -filter_complex \"split[a][b];[a]palettegen[p];[b][p]paletteuse\" -pix_fmt pal8 "
                    : " -c:v libwebp -q:v 65 ") + Q(o), 0, null);
                return PublishSmaller(o, file, ext);
            }
            if (ext == "png")
            {
                var o = Temp("png");
                Encode(new PngBitmapEncoder(), image, o);
                return PublishSmaller(o, file, "png");
            }
            var j = Temp("jpg");
            Encode(new JpegBitmapEncoder { QualityLevel = 75 }, Flatten(image), j);
            return PublishSmaller(j, file, "jpg");
        }

        BitmapSource Load(string file)
        {
            try { return Decode(file); }
            catch (OutOfMemoryException) { throw; }
            catch (IOException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception)
            {
                // Windows has no codec for it: let FFmpeg try. Safe temp name, as FFmpeg treats % specially.
                if (Tools.FFmpeg == null) throw new HaloException("Picture is damaged or not supported");
                var copy = Temp(Formats.Ext(file));
                File.Copy(file, copy);
                var png = Temp("png");
                try { FFmpeg(Q(copy) + " -frames:v 1 -update 1 " + Q(png), 0, null); return Decode(png); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { throw new HaloException("Picture is damaged or not supported"); }
            }
        }

        static BitmapSource Decode(string file)
        {
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var d = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = d is IconBitmapDecoder ? d.Frames.OrderByDescending(f => f.PixelWidth).First() : d.Frames[0];
                BitmapSource b = frame;
                if (d is JpegBitmapDecoder || d is TiffBitmapDecoder) b = Orient(frame);
                // Bake the embedded colour profile in, so every output looks right without one.
                var profiles = frame.ColorContexts;
                if (profiles != null && profiles.Count > 0)
                {
                    try
                    {
                        var c = new ColorConvertedBitmap(b, profiles[0], new ColorContext(PixelFormats.Bgra32), PixelFormats.Bgra32);
                        b = new CachedBitmap(c, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    }
                    catch (OutOfMemoryException) { throw; }
                    catch (Exception) { }
                }
                var bgra = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                var cached = new CachedBitmap(bgra, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                cached.Freeze();
                return cached;
            }
        }

        static BitmapSource Orient(BitmapFrame frame)
        {
            int o = 1;
            try
            {
                var meta = frame.Metadata as BitmapMetadata;
                object v = meta == null ? null : meta.GetQuery("System.Photo.Orientation");
                if (v != null) o = Convert.ToInt32(v);
            }
            catch (Exception) { }
            BitmapSource b = frame;
            double angle = o == 3 ? 180 : (o == 5 || o == 6) ? 90 : (o == 7 || o == 8) ? 270 : 0;
            if (angle != 0) b = new TransformedBitmap(b, new RotateTransform(angle));
            if (o == 2 || o == 5 || o == 7) b = new TransformedBitmap(b, new ScaleTransform(-1, 1));
            if (o == 4) b = new TransformedBitmap(b, new ScaleTransform(1, -1));
            return b;
        }

        static BitmapSource Flatten(BitmapSource bgra)
        {
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 3;
            var target = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr24, null);
            var row = new byte[w * 4];
            var line = new byte[stride];
            for (int y = 0; y < h; y++)
            {
                var r = new Int32Rect(0, y, w, 1);
                bgra.CopyPixels(r, row, w * 4, 0);
                for (int x = 0, i = 0, j = 0; x < w; x++, i += 4, j += 3)
                {
                    int a = row[i + 3];
                    for (int c = 0; c < 3; c++) line[j + c] = (byte)((row[i + c] * a + 255 * (255 - a) + 127) / 255);
                }
                target.WritePixels(r, line, stride, 0);
            }
            return target;
        }

        static BitmapSource Draw(BitmapSource image, int width, int height, Rect where)
        {
            var v = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
            using (var dc = v.RenderOpen()) dc.DrawImage(image, where);
            var t = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            t.Render(v);
            return new FormatConvertedBitmap(t, PixelFormats.Bgra32, null, 0);
        }

        static BitmapSource Resize(BitmapSource image, int w, int h) { return Draw(image, w, h, new Rect(0, 0, w, h)); }

        static void Encode(BitmapEncoder encoder, BitmapSource image, string path)
        {
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var s = File.Create(path)) encoder.Save(s);
        }

        static byte[] Encode(BitmapEncoder encoder, BitmapSource image)
        {
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var s = new MemoryStream()) { encoder.Save(s); return s.ToArray(); }
        }

        string TempPng(BitmapSource image)
        {
            var p = Temp("png");
            Encode(new PngBitmapEncoder(), image, p);
            return p;
        }

        static void WriteIcon(BitmapSource image, string path)
        {
            var sizes = new[] { 256, 128, 64, 48, 32, 16 };
            var data = new List<byte[]>();
            foreach (int s in sizes)
            {
                double k = Math.Min((double)s / image.PixelWidth, (double)s / image.PixelHeight);
                double w = image.PixelWidth * k, h = image.PixelHeight * k;
                data.Add(Encode(new PngBitmapEncoder(), Draw(image, s, s, new Rect((s - w) / 2, (s - h) / 2, w, h))));
            }
            using (var o = new BinaryWriter(File.Create(path)))
            {
                o.Write((short)0); o.Write((short)1); o.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    o.Write((byte)sizes[i]); o.Write((byte)sizes[i]); // 256 is stored as 0
                    o.Write((short)0); o.Write((short)1); o.Write((short)32);
                    o.Write(data[i].Length); o.Write(offset);
                    offset += data[i].Length;
                }
                foreach (var d in data) o.Write(d);
            }
        }

        static void WritePdf(BitmapSource image, string path)
        {
            var jpg = Encode(new JpegBitmapEncoder { QualityLevel = 92 }, image);
            double k = Math.Min(0.75, 14400.0 / Math.Max(image.PixelWidth, image.PixelHeight));
            string w = (image.PixelWidth * k).ToString("0.##", CultureInfo.InvariantCulture);
            string h = (image.PixelHeight * k).ToString("0.##", CultureInfo.InvariantCulture);
            string content = "q " + w + " 0 0 " + h + " 0 0 cm /I Do Q";
            var at = new List<long>();
            using (var s = File.Create(path))
            {
                Action<string> put = t => { var b = Encoding.ASCII.GetBytes(t); s.Write(b, 0, b.Length); };
                put("%PDF-1.4\n");
                at.Add(s.Position); put("1 0 obj\n<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
                at.Add(s.Position); put("2 0 obj\n<</Type/Pages/Kids[3 0 R]/Count 1>>\nendobj\n");
                at.Add(s.Position); put("3 0 obj\n<</Type/Page/Parent 2 0 R/MediaBox[0 0 " + w + " " + h + "]/Resources<</XObject<</I 4 0 R>>>>/Contents 5 0 R>>\nendobj\n");
                at.Add(s.Position); put("4 0 obj\n<</Type/XObject/Subtype/Image/Width " + image.PixelWidth + "/Height " + image.PixelHeight + "/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode/Length " + jpg.Length + ">>\nstream\n");
                s.Write(jpg, 0, jpg.Length); put("\nendstream\nendobj\n");
                at.Add(s.Position); put("5 0 obj\n<</Length " + content.Length + ">>\nstream\n" + content + "\nendstream\nendobj\n");
                long xref = s.Position;
                put("xref\n0 6\n0000000000 65535 f \n");
                foreach (var a in at) put(a.ToString("0000000000") + " 00000 n \n");
                put("trailer\n<</Size 6/Root 1 0 R>>\nstartxref\n" + xref + "\n%%EOF\n");
            }
        }

        // ---------- archives ----------

        string Pack(IList<string> items, string ext)
        {
            progress(-1);
            var dir = Path.GetDirectoryName(items[0]);
            var name = items.Count == 1 ? Formats.BaseName(items[0]) : Path.GetFileName(dir);
            if (string.IsNullOrEmpty(name)) name = "Archive";
            var made = Temp(ext);
            PackTo(items, ext, made);
            cancel.ThrowIfCancellationRequested();
            var dest = Unique(dir, name, ext);
            File.Move(made, dest);
            return dest;
        }

        void PackTo(IList<string> items, string ext, string made)
        {
            string errors;
            if (ext == "zip")
            {
                if (Tools.WinRar != null &&
                    Exec(Tools.WinRar, "a -afzip -r -ep1 -ibck -inul -y -cfg- -- " + Q(made) + " " + string.Join(" ", items.Select(Q)), null, out errors) == 0
                    && File.Exists(made)) return;
                if (File.Exists(made)) File.Delete(made);
                using (var z = ZipFile.Open(made, ZipArchiveMode.Create, Encoding.UTF8))
                    foreach (var i in items) AddToZip(z, i, Path.GetFileName(i));
                return;
            }
            int code;
            if (ext == "rar")
            {
                if (Tools.Rar == null) throw new HaloException("RAR needs WinRAR");
                code = Exec(Tools.Rar, "a -r -ep1 -idq -y -cfg- -- " + Q(made) + " " + string.Join(" ", items.Select(Q)), null, out errors);
            }
            else
            {
                // "./" keeps names that start with @ or - from being read as options.
                var args = "-c --format " + (ext == "7z" ? "7zip" : "pax") + " -f " + Q(made);
                foreach (var i in items) args += " -C " + Q(Path.GetDirectoryName(i).Replace('\\', '/')) + " " + Q("./" + Path.GetFileName(i));
                code = Exec(Tools.Tar, args, null, out errors);
            }
            if (code != 0 || !File.Exists(made))
            {
                Trace.WriteLine(errors);
                throw new HaloException("Some files could not be read");
            }
        }

        void AddToZip(ZipArchive zip, string path, string entry)
        {
            cancel.ThrowIfCancellationRequested();
            if (Directory.Exists(path))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 && entry.Contains("/")) return; // links can loop
                var children = Directory.GetFileSystemEntries(path);
                if (children.Length == 0) zip.CreateEntry(entry + "/");
                foreach (var c in children) AddToZip(zip, c, entry + "/" + Path.GetFileName(c));
                return;
            }
            var e = zip.CreateEntry(entry, CompressionLevel.Optimal);
            var time = File.GetLastWriteTime(path);
            if (time.Year >= 1980 && time.Year < 2107) e.LastWriteTime = time;
            using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var to = e.Open())
            {
                var buffer = new byte[1 << 17];
                int n;
                while ((n = from.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    to.Write(buffer, 0, n);
                }
            }
        }

        string ExtractBeside(string file)
        {
            var dest = Unique(Path.GetDirectoryName(file), Formats.BaseName(file), "");
            Directory.CreateDirectory(dest);
            bool ok = false;
            try { ExtractTo(file, dest); ok = true; return dest; }
            finally
            {
                if (!ok) // only ever removes the folder created three lines up
                    try { Directory.Delete(dest, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        void ExtractTo(string file, string dest)
        {
            string ext = Formats.Ext(file), errors = "";
            int code;
            if (Tools.UnRar != null && ext == "rar")
                code = Exec(Tools.UnRar, "x -p- -o- -y -idq -cfg- -- " + Q(file) + " " + Q(dest + "\\\\"), null, out errors);
            else if (Tools.WinRar != null && ext == "zip")
                code = Exec(Tools.WinRar, "x -p- -o- -y -ibck -inul -cfg- -- " + Q(file) + " " + Q(dest + "\\\\"), null, out errors);
            else if (ext == "zip")
            {
                try { ZipFile.ExtractToDirectory(file, dest); code = 0; }
                catch (InvalidDataException) { code = 1; }
            }
            else
            {
                if (Tools.Tar == null) throw new HaloException("Windows tar is missing");
                code = Exec(Tools.Tar, "-x -f " + Q(file) + " -C " + Q(dest), null, out errors);
            }
            if (code != 0 || !Directory.EnumerateFileSystemEntries(dest).Any())
            {
                Trace.WriteLine(errors);
                throw new HaloException("Archive is damaged or has a password");
            }
        }

        string Repack(string file, string ext)
        {
            var dir = Path.Combine(temp, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            ExtractTo(file, dir);
            var made = Temp(ext);
            PackTo(Directory.GetFileSystemEntries(dir), ext, made);
            return Publish(made, file, ext, "");
        }
    }
}
