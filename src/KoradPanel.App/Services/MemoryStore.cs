namespace KoradPanel.App.Services;

/// <summary>Contents of one memory slot (M1–M5) of a power supply.</summary>
public sealed record MemorySlot(double Voltage, double Current);

/// <summary>
/// Known contents of the M1–M5 memories, per device (key = *IDN? answer, which includes the serial
/// number). The KORAD protocol cannot read memories directly, so slots are learned whenever a
/// memory is recalled/saved from the app or read with "Read memories", and persisted in settings.
/// </summary>
public sealed class MemoryStore(AppSettings settings, Action save)
{
    public const int Count = 5;

    public MemorySlot?[] Get(string? device)
    {
        var slots = new MemorySlot?[Count];
        if (device is not null && settings.Memories.TryGetValue(device, out var stored))
            for (var i = 0; i < Math.Min(Count, stored.Length); i++) slots[i] = stored[i];
        return slots;
    }

    public void Set(string? device, int memory, MemorySlot slot)
    {
        if (device is null || memory is < 1 or > Count) return;
        var slots = Get(device);
        slots[memory - 1] = slot;
        settings.Memories[device] = slots;
        save();
    }
}
