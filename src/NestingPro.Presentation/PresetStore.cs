using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NestingPro.Presentation;

public sealed class PresetStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Converters = { new JsonStringEnumConverter() } };

    public ImmutableArray<StudioPreset> Load()
    {
        var presets = StudioPreset.BuiltIn.ToDictionary(preset => preset.Name, StringComparer.OrdinalIgnoreCase);
        foreach (StudioPreset preset in Read<StudioPreset[]>(Path.Combine(folder, "presets.json")) ?? [])
        {
            preset.Validate();
            presets[preset.Name] = preset;
        }
        return [.. presets.Values];
    }

    public void Save(StudioPreset preset)
    {
        preset.Validate();
        StudioPreset[] customized = (Read<StudioPreset[]>(Path.Combine(folder, "presets.json")) ?? [])
            .Where(item => !item.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase)).Append(preset).ToArray();
        Write(Path.Combine(folder, "presets.json"), customized, true);
    }

    public StudioPreset Import(string file)
    {
        StudioPreset preset = Read<StudioPreset>(file) ?? throw new InvalidDataException("Preset file not found.");
        preset.Validate();
        return preset;
    }

    public void Export(StudioPreset preset, string file)
    {
        preset.Validate();
        Write(file, preset, false);
    }

    public WorkspaceSettings LoadSettings()
    {
        WorkspaceSettings settings = Read<WorkspaceSettings>(Path.Combine(folder, "workspace.json")) ?? new();
        if (!Enum.IsDefined(settings.Language) || !Enum.IsDefined(settings.Theme) ||
            !double.IsFinite(settings.Width) || settings.Width is < 760 or > 10000 ||
            !double.IsFinite(settings.Height) || settings.Height is < 560 or > 10000)
            throw new InvalidDataException("Invalid workspace settings.");
        settings.LastPreset?.Validate();
        return settings;
    }

    public void SaveSettings(WorkspaceSettings settings) => Write(Path.Combine(folder, "workspace.json"), settings, true);

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 2_000_000)
                throw new InvalidDataException("Preset file exceeds 2 MB.");
            return JsonSerializer.Deserialize<T>(file, Json) ?? throw new InvalidDataException("Empty preset data.");
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void Write<T>(string path, T value, bool replace)
    {
        string target = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Json);
                stream.Flush(true);
            }
            File.Move(temporary, target, replace);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
