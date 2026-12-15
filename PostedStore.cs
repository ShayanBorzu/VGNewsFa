using System.Text.Json;

namespace VGNewsFa;

/// <summary>Remembers which links were already handled, in a small JSON file.</summary>
public sealed class PostedStore
{
    const int MaxEntries = 3000;

    readonly string _path;
    readonly Dictionary<string, DateTimeOffset> _seen;

    public bool IsNew { get; }

    public PostedStore(string path)
    {
        _path = path;
        if (File.Exists(path))
        {
            _seen = JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(File.ReadAllText(path)) ?? new();
        }
        else
        {
            _seen = new();
            IsNew = true;
        }
    }

    public bool Contains(string id) => _seen.ContainsKey(id);

    public void Add(string id) => _seen[id] = DateTimeOffset.UtcNow;

    public void Save()
    {
        var trimmed = _seen
            .OrderByDescending(kv => kv.Value)
            .Take(MaxEntries)
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(trimmed, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _path, overwrite: true);
    }
}
