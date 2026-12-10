// OriPort platform layer. GPL-3.0-or-later.
// The game's log as a file on phones, for the launcher's "Export logs" (Advanced tab).
//
// Unity's Android player logs to logcat only, and logcat is a small ring buffer that rolls over within minutes
// (a user's run on 2026-12-09 was gone by the time the phone was connected). This writes every log message to
// <external files>/Player.log; the previous run is kept as Player-prev.log. Those are the names the launcher zips.
//
// Cheap by design: messages are queued from any thread and written by one background thread; a message that
// repeats is written once with a count (the game can log the same error every frame); the file stops growing at
// 16 MB.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

public static class OriPortLog
{
    const long MaxBytes = 16L * 1024 * 1024;

    static readonly Queue<string> s_queue = new Queue<string>();
    static readonly object s_lock = new object();
    static StreamWriter s_writer;
    static string s_last;
    static int s_repeats;
    static long s_written;
    static bool s_full;
    static readonly DateTime s_start = DateTime.Now;

    public static string FilePath { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        if (Application.platform != RuntimePlatform.Android || s_writer != null) return;
        try
        {
            string dir = Application.persistentDataPath;   // = getExternalFilesDir(null), the launcher's root
            FilePath = Path.Combine(dir, "Player.log");
            string prev = Path.Combine(dir, "Player-prev.log");
            if (File.Exists(FilePath))
            {
                // The three runs before are kept too: a tester often starts the game again before exporting.
                for (int i = 4; i >= 2; i--)
                {
                    string newer = Path.Combine(dir, i == 2 ? "Player-prev.log" : "Player-prev" + (i - 1) + ".log"), older = Path.Combine(dir, "Player-prev" + i + ".log");
                    if (!File.Exists(newer)) continue;
                    if (File.Exists(older)) File.Delete(older);
                    File.Move(newer, older);
                }
                File.Move(FilePath, prev);
            }
            s_writer = new StreamWriter(new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.Read),
                new UTF8Encoding(false), 64 * 1024);
            s_writer.WriteLine($"OriPort game log, started {s_start:yyyy-MM-dd HH:mm:ss}, {Application.version}, " +
                               $"Unity {Application.unityVersion}, {SystemInfo.deviceModel}, {SystemInfo.operatingSystem}");
            s_writer.Flush();
            Application.logMessageReceivedThreaded += OnLog;
            Application.quitting += Close;
            new Thread(WriterLoop) { IsBackground = true, Name = "OriPortLog" }.Start();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[OriPort] no log file: " + e.Message);
            s_writer = null;
        }
    }

    static void OnLog(string message, string stack, LogType type)
    {
        string key = type + message;
        lock (s_lock)
        {
            if (key == s_last) { s_repeats++; return; }
            FlushRepeatsLocked();
            s_last = key;
            var sb = new StringBuilder(message.Length + 32);
            sb.Append($"{(DateTime.Now - s_start).TotalSeconds,8:0.00} ").Append(Tag(type)).Append(' ').Append(message);
            if ((type == LogType.Exception || type == LogType.Error || type == LogType.Assert) && !string.IsNullOrEmpty(stack))
                sb.Append('\n').Append(stack.TrimEnd());
            s_queue.Enqueue(sb.ToString());
            Monitor.Pulse(s_lock);
        }
    }

    static void FlushRepeatsLocked()
    {
        if (s_repeats > 0) s_queue.Enqueue($"         (previous message repeated {s_repeats} more times)");
        s_repeats = 0;
    }

    static string Tag(LogType t) => t switch
    {
        LogType.Error => "E", LogType.Exception => "X", LogType.Assert => "A", LogType.Warning => "W", _ => "I",
    };

    static void WriterLoop()
    {
        var batch = new List<string>();
        while (true)
        {
            lock (s_lock)
            {
                // Wake for new lines, or every 2 s to write a pending repeat count.
                if (s_queue.Count == 0) Monitor.Wait(s_lock, 2000);
                if (s_queue.Count == 0 && s_repeats > 0) { FlushRepeatsLocked(); s_last = null; }
                while (s_queue.Count > 0) batch.Add(s_queue.Dequeue());
                if (s_writer == null) return;
            }
            if (batch.Count == 0) continue;
            try
            {
                foreach (var line in batch)
                {
                    if (s_full) break;
                    s_writer.WriteLine(line);
                    s_written += line.Length + 1;
                    if (s_written > MaxBytes) { s_writer.WriteLine("(log full: 16 MB; later messages are not written)"); s_full = true; }
                }
                s_writer.Flush();   // a crash must not lose what was logged before it
            }
            catch (Exception) { /* disk full or removed: logging must never take the game down */ }
            batch.Clear();
        }
    }

    static void Close()
    {
        lock (s_lock)
        {
            FlushRepeatsLocked();
            try
            {
                while (s_queue.Count > 0) s_writer?.WriteLine(s_queue.Dequeue());
                s_writer?.WriteLine("(game closed)");
                s_writer?.Dispose();
            }
            catch (Exception) { }
            s_writer = null;
            Monitor.Pulse(s_lock);
        }
    }
}
