using System.IO;

namespace AITextHook.Frequency;

/// <summary>
/// Loads and exposes the JPDB frequency list CSV.
/// CSV columns: term, reading, frequency, kana_frequency
/// </summary>
public sealed class JpdbFrequencyData
{
    // term → frequency rank (1 = most frequent)
    private readonly Dictionary<string, int> _freq = new(StringComparer.Ordinal);

    public int TotalEntries => _freq.Count;

    /// <summary>
    /// Loads the CSV file. Safe to call from any thread.
    /// </summary>
    public void Load(string csvPath)
    {
        using var reader = new StreamReader(csvPath, System.Text.Encoding.UTF8);

        // Skip header line
        string? header = reader.ReadLine();
        if (header is null) return;

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Split on tab (JPDB CSV uses tab separators)
            var parts = line.Split('\t');
            if (parts.Length < 3) continue;

            string term = parts[0].Trim();
            if (!int.TryParse(parts[2].Trim(), out int rank)) continue;
            if (string.IsNullOrEmpty(term)) continue;

            // Keep the first (lowest) rank if duplicates exist
            _freq.TryAdd(term, rank);
        }
    }

    /// <summary>
    /// Returns the frequency rank for <paramref name="word"/>, or null if not found.
    /// </summary>
    public int? GetRank(string word)
    {
        if (string.IsNullOrEmpty(word)) return null;
        return _freq.TryGetValue(word, out int rank) ? rank : null;
    }
}
