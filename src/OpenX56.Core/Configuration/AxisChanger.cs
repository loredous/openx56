using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenX56.Core.Input;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Configuration;

public enum ChangeOutcome
{
    /// <summary>Stopped before sending anything.</summary>
    NotSent,
    /// <summary>The axis now reports the requested settings.</summary>
    Confirmed,
    /// <summary>The axis reports something else.</summary>
    Different,
    /// <summary>Sending failed partway, so the axis may have only part of its new table.</summary>
    Incomplete,
    /// <summary>Everything was sent, but the settings couldn't be read back.</summary>
    Unknown,
}

/// <summary>Sending a change failed after it had started.</summary>
public sealed class IncompleteChangeException(Exception inner) : IOException(inner.Message, inner);

/// <param name="Before">Null when the settings couldn't be read first.</param>
/// <param name="After">Null when nothing was sent, or the settings couldn't be read back.</param>
public sealed record ChangeResult(
    ChangeOutcome Outcome, string Message, AxisConfiguration? Before = null, AxisConfiguration? After = null, string? BackupPath = null);

public sealed record AxisBackup(DateTimeOffset ReadAt, X56Unit Unit, string Axis, AxisConfiguration Settings);

/// <summary>Changes one axis's settings: reads them, saves them, sends the change, then reads them back.</summary>
/// <param name="save">Saves the old settings and returns where.</param>
/// <param name="pause">How long to wait after sending, and between attempts to read.</param>
public sealed class AxisChanger(
    Func<X56Unit, AxisField, Task<AxisReading>> read,
    Func<AxisBackup, string> save,
    Action<X56Unit, AxisField, AxisConfiguration> send,
    TimeSpan pause)
{
    private const int ReadAttempts = 3;
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultBackupFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenX56", "Axis backups");

    /// <summary>Creates a changer that uses the connected X56.</summary>
    public static AxisChanger ForDevice(string backupFolder) =>
        new(AxisSettings.ReadAsync, backup => SaveTo(backupFolder, backup), SendToDevice, TimeSpan.FromSeconds(1));

    // This can't be canceled, because stopping partway could leave the axis half configured.
    public async Task<ChangeResult> ChangeAsync(X56Unit unit, AxisField axis, AxisConfiguration wanted)
    {
        if (AxisChange.FindProblem(axis, wanted) is { } problem) return new(ChangeOutcome.NotSent, problem);

        var first = await ReadWithRetriesAsync(unit, axis);
        if (first.Settings is not { } before)
            return new(ChangeOutcome.NotSent, $"Couldn't read the current settings. {first.Problem}");
        if (wanted.HallZero != before.HallZero)
            return new(ChangeOutcome.NotSent, $"The stored center is {before.HallZero}. It's part of the calibration, so it can't be changed here.", before);

        string path;
        try { path = save(new(DateTimeOffset.Now, unit, axis.Name, before)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(ChangeOutcome.NotSent, $"Couldn't save the current settings. {e.Message}", before);
        }

        string? incomplete = null;
        try { send(unit, axis, wanted); }
        // Part of it may have arrived, so carry on and find out what the axis reports.
        catch (IncompleteChangeException e)
        {
            incomplete = $"Sending failed partway. {e.Message} The axis may have only part of its new table, so it may not respond properly. "
                + "Send the change again, or put the old settings back.";
        }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            return new(ChangeOutcome.NotSent, $"Couldn't start sending. {e.Message}", before);
        }

        await Task.Delay(pause);
        var second = await ReadWithRetriesAsync(unit, axis);
        // The stored settings say nothing about the table, so they can't show that an incomplete change worked.
        if (incomplete is not null) return new(ChangeOutcome.Incomplete, incomplete, before, second.Settings, path);
        if (second.Settings is not { } after)
            return new(ChangeOutcome.Unknown, $"Couldn't read the settings back. {second.Problem}", before, null, path);
        if (after != wanted)
            return new(ChangeOutcome.Different, after == before ? "The settings didn't change." : "The settings aren't what was requested.", before, after, path);
        return new(ChangeOutcome.Confirmed,
            (before == wanted ? "The settings are the same as before, as requested." : "The axis reports the new settings.")
                + " The response table can't be read back, so move the control and watch its reported position to check it.",
            before, after, path);
    }

    // A throttle has missed a read straight after a change, and another while its rotary was turning.
    private async Task<AxisReading> ReadWithRetriesAsync(X56Unit unit, AxisField axis)
    {
        for (var attempt = 1; ; attempt++)
        {
            var reading = await read(unit, axis);
            if (reading.Settings is not null || attempt == ReadAttempts) return reading;
            await Task.Delay(pause);
        }
    }

    /// <summary>Saves to a new file; it never overwrites one.</summary>
    public static string SaveTo(string folder, AxisBackup backup)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{backup.Unit}-{backup.Axis}-{backup.ReadAt:yyyyMMdd-HHmmss-fff}.json");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(file, backup, Readable);
        file.Flush(flushToDisk: true);
        return path;
    }

    private static void SendToDevice(X56Unit unit, AxisField axis, AxisConfiguration settings)
    {
        var device = HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit)
            ?? throw new InvalidOperationException($"The {unit.ToString().ToLowerInvariant()} wasn't found.");
        HidDevice.ChangeAxis(device, axis, settings);
    }
}
