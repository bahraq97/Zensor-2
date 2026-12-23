using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Knows when each instrument can be heard in a song and where the beats are.
/// The data comes from two JSON files next to the song, so it can be corrected without changing code.
/// </summary>
/// <remarks>
/// Instrument file: list "instrumente" with "instrument" and "abschnitte" (start and ende in seconds).
/// Beat file: list "schlaege" with the time of every beat in seconds.
/// The beats are stored one by one because the band does not keep a constant tempo:
/// "Abfall" begins at about 153 BPM and ends at about 126 BPM.
/// </remarks>
public class ConcertTiming
{
    // The field names below are German because they have to match the JSON files.

    /// <summary>Content of the instrument file.</summary>
    [Serializable]
    private class InstrumentFile
    {
        public InstrumentEntry[] instrumente;
    }

    /// <summary>One instrument with all sections in which it is heard.</summary>
    [Serializable]
    private class InstrumentEntry
    {
        public string instrument;
        public Section[] abschnitte;
    }

    /// <summary>One section in seconds.</summary>
    [Serializable]
    private class Section
    {
        public float start;
        public float ende;
    }

    /// <summary>Content of the beat file.</summary>
    [Serializable]
    private class BeatFile
    {
        public float[] schlaege;
    }

    /// <summary>Tempo used when there is no beat file.</summary>
    private const float FallbackBeatsPerSecond = 130f / 60f;

    /// <summary>Sections of each instrument, sorted by time and without short gaps.</summary>
    private readonly Dictionary<string, List<Section>> _sections =
        new Dictionary<string, List<Section>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Time of every beat in seconds, or null.</summary>
    private readonly float[] _beats;

    /// <summary>Reads both files. Each of them can be null.</summary>
    /// <param name="instrumentFile">JSON file with the sections of the instruments.</param>
    /// <param name="beatFile">JSON file with the beats.</param>
    /// <param name="shortestPause">Gaps shorter than this many seconds are ignored, so nobody stops for a single breath.</param>
    /// <param name="leadTime">Seconds by which a section starts earlier, so the hands are ready when the instrument sets in.</param>
    public ConcertTiming(TextAsset instrumentFile, TextAsset beatFile, float shortestPause, float leadTime)
    {
        if (instrumentFile != null)
            ReadInstruments(instrumentFile.text, shortestPause, leadTime);

        if (beatFile != null)
        {
            _beats = JsonUtility.FromJson<BeatFile>(beatFile.text)?.schlaege;

            if (_beats == null || _beats.Length < 2)
            {
                Debug.LogWarning($"{nameof(ConcertTiming)}: no beats found in {beatFile.name}. A constant tempo is used.");
                _beats = null;
            }
        }
    }

    /// <summary>Whether the file contains this instrument.</summary>
    /// <param name="instrument">Name as written in the instrument file.</param>
    public bool HasInstrument(string instrument)
    {
        return !string.IsNullOrEmpty(instrument) && _sections.ContainsKey(instrument);
    }

    /// <summary>Whether an instrument is heard at a point in the song. Unknown instruments always play.</summary>
    /// <param name="instrument">Name as written in the instrument file.</param>
    /// <param name="time">Position in the song in seconds.</param>
    public bool IsHeard(string instrument, float time)
    {
        if (!HasInstrument(instrument))
            return true;

        foreach (Section section in _sections[instrument])
        {
            if (time >= section.start && time < section.ende)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Converts a time into a beat position. 12.5 means halfway between beat 12 and beat 13.
    /// </summary>
    /// <param name="time">Position in the song in seconds.</param>
    public float GetBeat(float time)
    {
        if (_beats == null)
            return time * FallbackBeatsPerSecond;

        // Index of the last beat before the given time. Before the first and after the last beat
        // the neighbouring beat distance is continued.
        int index = Array.BinarySearch(_beats, time);
        if (index < 0)
            index = ~index - 1;

        index = Mathf.Clamp(index, 0, _beats.Length - 2);

        return index + (time - _beats[index]) / (_beats[index + 1] - _beats[index]);
    }

    /// <summary>Reads the instrument file, starts every section a bit earlier and closes short gaps.</summary>
    private void ReadInstruments(string json, float shortestPause, float leadTime)
    {
        InstrumentFile file = JsonUtility.FromJson<InstrumentFile>(json);

        if (file?.instrumente == null)
        {
            Debug.LogWarning($"{nameof(ConcertTiming)}: the instrument file has no list \"instrumente\".");
            return;
        }

        foreach (InstrumentEntry entry in file.instrumente)
        {
            List<Section> merged = new List<Section>();
            Array.Sort(entry.abschnitte, (a, b) => a.start.CompareTo(b.start));

            foreach (Section section in entry.abschnitte)
            {
                Section last = merged.Count > 0 ? merged[merged.Count - 1] : null;

                if (last != null && section.start - last.ende < shortestPause)
                    last.ende = Mathf.Max(last.ende, section.ende);
                else
                    merged.Add(new Section { start = section.start - leadTime, ende = section.ende });
            }

            _sections[entry.instrument] = merged;
        }
    }
}
