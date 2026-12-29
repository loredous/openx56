using System.ComponentModel;
using System.IO;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

/// <summary>Uses a pretend axis, so nothing reaches a device.</summary>
public class AxisChangerTests
{
    private static readonly AxisField Dial = ReportLayout.Throttle.Axes.Single(a => a.Name == "Dial");
    private static readonly AxisConfiguration Old = new(1000, 1000, 0, 500, 0, 0), New = Old with { Deadband = 20 };

    private readonly List<string> _steps = [];
    private AxisConfiguration? _stored = Old;
    private Action<AxisConfiguration>? _onSend;
    private Exception? _saveError;
    private int _missedReplies;
    private string _missAfter = "send";

    private Task<ChangeResult> Change(AxisConfiguration wanted, AxisField? axis = null) => new AxisChanger(
        (_, _) => { _steps.Add("read"); if (_steps.Contains(_missAfter) && _missedReplies-- > 0) return Task.FromResult(new AxisReading(null, "No reply arrived.")); return Task.FromResult(_stored is null ? new AxisReading(null, "No reply arrived.") : new AxisReading(_stored, null)); },
        backup => { _steps.Add("save"); if (_saveError is not null) throw _saveError; Assert.Equal(_stored, backup.Settings); return "backup.json"; },
        (_, _, settings) => { _steps.Add("send"); if (_onSend is not null) _onSend(settings); else _stored = settings; }, TimeSpan.Zero)
        .ChangeAsync(X56Unit.Throttle, axis ?? Dial, wanted);

    [Fact]
    public async Task Reads_and_saves_before_sending_once_then_reads_back()
    {
        var result = await Change(New);
        Assert.Equal(["read", "save", "send", "read"], _steps);
        Assert.Equal((ChangeOutcome.Confirmed, Old, New, "backup.json"), (result.Outcome, result.Before, result.After, result.BackupPath));
    }

    [Fact]
    public async Task Reads_back_again_if_the_axis_is_slow_but_never_resends()
    {
        _missedReplies = 2;
        Assert.Equal(ChangeOutcome.Confirmed, (await Change(New)).Outcome);
        Assert.Equal(["read", "save", "send", "read", "read", "read"], _steps);
    }

    [Fact]
    public async Task Retries_the_first_read_but_sends_nothing_if_it_keeps_failing()
    {
        (_missAfter, _missedReplies) = ("read", 2);
        Assert.Equal(ChangeOutcome.Confirmed, (await Change(New)).Outcome);
        Assert.Equal(["read", "read", "read", "save", "send", "read"], _steps);

        _steps.Clear();
        _missedReplies = 3;
        Assert.Equal(ChangeOutcome.NotSent, (await Change(Old)).Outcome);
        Assert.Equal(["read", "read", "read"], _steps);
    }

    [Fact]
    public async Task Writing_the_same_values_does_not_claim_a_change()
    {
        var result = await Change(Old);
        Assert.Equal(ChangeOutcome.Confirmed, result.Outcome);
        Assert.Contains("same as before", result.Message);
    }

    [Fact]
    public async Task Sends_nothing_when_any_check_fails()
    {
        Assert.Equal(ChangeOutcome.NotSent, (await Change(New with { Curvature = 1001 })).Outcome);
        Assert.Equal(ChangeOutcome.NotSent, (await Change(New, ReportLayout.Stick.Axes.Single(a => a.Usage == 0x33))).Outcome);
        Assert.Equal(ChangeOutcome.NotSent, (await Change(New, ReportLayout.Stick.Axes[0])).Outcome);
        Assert.Equal(ChangeOutcome.NotSent, (await Change(New with { YSaturation = 99 })).Outcome);
        Assert.Empty(_steps); // Bad requests don't even read.

        Assert.Contains("calibration", (await Change(New with { HallZero = 5 })).Message);
        _saveError = new UnauthorizedAccessException("denied");
        Assert.Contains("denied", (await Change(New)).Message);
        _stored = null;
        Assert.Contains("No reply", (await Change(New)).Message);
        Assert.DoesNotContain("send", _steps);
    }

    [Fact]
    public async Task Reports_what_the_axis_says_after_a_problem()
    {
        _onSend = _ => { };
        Assert.Contains("didn't change", (await Change(New)).Message);

        _onSend = _ => throw new Win32Exception(31); // It couldn't even start.
        var unsent = await Change(New);
        Assert.Equal((ChangeOutcome.NotSent, null), (unsent.Outcome, unsent.After));

        // Even when the stored settings match, a partly sent table isn't a success.
        _onSend = _ => throw new IncompleteChangeException(new Win32Exception(31));
        foreach (var wanted in new[] { New, Old })
        {
            var failed = await Change(wanted);
            Assert.Equal((ChangeOutcome.Incomplete, Old, "backup.json"), (failed.Outcome, failed.After, failed.BackupPath));
            Assert.Contains("only part of its new table", failed.Message);
        }

        _onSend = _ => _stored = New with { Curvature = 1 };
        Assert.Contains("aren't what was requested", (await Change(New)).Message);

        _stored = Old;
        _onSend = _ => _stored = null;
        var lost = await Change(New);
        Assert.Equal((ChangeOutcome.Unknown, Old, "backup.json"), (lost.Outcome, lost.Before, lost.BackupPath));
    }

    [Fact]
    public void Backups_are_readable_and_never_overwritten()
    {
        var folder = Directory.CreateTempSubdirectory("openx56-test-").FullName;
        try
        {
            var backup = new AxisBackup(DateTimeOffset.Now, X56Unit.Stick, "X", Old);
            var path = AxisChanger.SaveTo(folder, backup);
            var options = new System.Text.Json.JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
            Assert.Equal(backup, System.Text.Json.JsonSerializer.Deserialize<AxisBackup>(File.ReadAllText(path), options));
            Assert.Contains("\"Stick\"", File.ReadAllText(path));
            Assert.Throws<IOException>(() => AxisChanger.SaveTo(folder, backup));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
