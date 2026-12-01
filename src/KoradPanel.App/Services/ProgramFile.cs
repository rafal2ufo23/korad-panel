using System.Text.Json;

namespace KoradPanel.App.Services;

/// <summary>Programmed test file (JSON): repetitions + steps in table order.</summary>
public sealed class ProgramFile
{
    public const string Extension = "kprog";
    private const string FormatId = "KoradPanel.Program";

    public string Format { get; set; } = FormatId;
    public int Version { get; set; } = 1;
    public int Repetitions { get; set; } = 1;
    public List<ProgramStepData> Steps { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static async Task<ProgramFile> LoadAsync(string path)
    {
        await using var fs = File.OpenRead(path);
        var file = await JsonSerializer.DeserializeAsync<ProgramFile>(fs, Options)
                   ?? throw new InvalidDataException("Empty file.");
        if (file.Format != FormatId) throw new InvalidDataException("Not a KORAD Panel program file.");
        return file;
    }

    public async Task SaveAsync(string path)
    {
        await using var fs = File.Create(path);
        await JsonSerializer.SerializeAsync(fs, this, Options);
    }
}
