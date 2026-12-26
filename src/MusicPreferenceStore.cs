using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ServerKeybinds;

/// <summary>
/// Port-local durable music preferences: an opt-out set and a per-player volume percent. A choice applies
/// at once and is saved in the background, because a flushed write can hold its thread for over a second
/// while the disk catches up. Each save replaces the whole file atomically. A failed save is reported and
/// the choice is saved with the next one.
/// </summary>
internal sealed class MusicPreferenceStore
{
    public const int DefaultVolumePercent = 100;

    private readonly string _mutedPath;
    private readonly string _volumePath;
    private readonly object _gate = new();
    private readonly HashSet<string> _muted;
    private readonly Dictionary<string, int> _volumes;
    private readonly Action<string, Exception> _saveFailed;
    private bool _saveMuted, _saveVolumes, _saving;

    public MusicPreferenceStore(string mutedPath, string volumePath, Action<string, Exception> saveFailed)
    {
        _saveFailed = saveFailed;
        _mutedPath = mutedPath;
        _volumePath = volumePath;
        _muted = new HashSet<string>(ReadLines(mutedPath).Where(x => !string.IsNullOrWhiteSpace(x)), StringComparer.Ordinal);
        _volumes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string line in ReadLines(volumePath))
        {
            int tab = line.LastIndexOf('\t');
            if (tab <= 0) continue;
            string userId = line.Substring(0, tab);
            if (int.TryParse(line.Substring(tab + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent)
                && percent >= 0 && percent <= 100 && percent != DefaultVolumePercent)
                _volumes[userId] = percent;
        }
    }

    public bool IsMuted(string userId)
    {
        lock (_gate) return !string.IsNullOrWhiteSpace(userId) && _muted.Contains(userId);
    }

    /// <summary>0-100; <see cref="DefaultVolumePercent"/> when never chosen.</summary>
    public int VolumePercent(string userId)
    {
        lock (_gate) return !string.IsNullOrWhiteSpace(userId) && _volumes.TryGetValue(userId, out int percent) ? percent : DefaultVolumePercent;
    }

    public void SetMuted(string userId, bool muted)
    {
        ValidateUserId(userId);
        lock (_gate)
        {
            if (!(muted ? _muted.Add(userId) : _muted.Remove(userId))) return;
            _saveMuted = true;
            SaveInBackground();
        }
    }

    /// <summary>The default percent is stored as an absent record.</summary>
    public void SetVolumePercent(string userId, int percent)
    {
        ValidateUserId(userId);
        if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        lock (_gate)
        {
            if (VolumePercentUnlocked(userId) == percent) return;
            if (percent == DefaultVolumePercent) _volumes.Remove(userId); else _volumes[userId] = percent;
            _saveVolumes = true;
            SaveInBackground();
        }
    }

    /// <summary>Waits until every choice made so far has been written, for five seconds at most.</summary>
    public bool Finish()
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        lock (_gate)
        {
            while (_saving)
            {
                TimeSpan left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero) return false;
                Monitor.Wait(_gate, left);
            }
        }

        return true;
    }

    // Under the lock. While one save runs, further choices only mark their file, so a dragged slider is not one write per step.
    private void SaveInBackground()
    {
        if (_saving) return;
        _saving = true;
        Task.Run(SaveMarked);
    }

    private void SaveMarked()
    {
        while (true)
        {
            string path;
            string[] lines;
            lock (_gate)
            {
                if (_saveMuted)
                {
                    _saveMuted = false;
                    path = _mutedPath;
                    lines = _muted.OrderBy(x => x, StringComparer.Ordinal).ToArray();
                }
                else if (_saveVolumes)
                {
                    _saveVolumes = false;
                    path = _volumePath;
                    lines = _volumes.OrderBy(x => x.Key, StringComparer.Ordinal)
                        .Select(x => x.Key + "\t" + x.Value.ToString(CultureInfo.InvariantCulture)).ToArray();
                }
                else
                {
                    _saving = false;
                    Monitor.PulseAll(_gate);
                    return;
                }
            }

            try { WriteAtomic(path, lines); }
            catch (Exception ex) { _saveFailed(path, ex); }
        }
    }

    private int VolumePercentUnlocked(string userId) => _volumes.TryGetValue(userId, out int percent) ? percent : DefaultVolumePercent;

    private static void ValidateUserId(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId) || userId.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0)
            throw new ArgumentException("An authenticated single-line user ID is required.", nameof(userId));
    }

    private static string[] ReadLines(string path) => File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();

    private static void WriteAtomic(string path, IEnumerable<string> lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(string.Join("\n", lines));
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
