using OpenX56.Cli;
using OpenX56.Core;
using OpenX56.Core.Lighting;
using OpenX56.Core.Windows;

namespace OpenX56.Tests;

public class RgbTests
{
    // Feature reports declared by a real X56; the stick and throttle are the same.
    private static readonly Dictionary<byte, int> Declared = new() { [0x01] = 64, [0x08] = 17, [0x09] = 64, [0x0B] = 64 };

    [Fact]
    public void Builds_exact_bytes()
    {
        var messages = RgbMessages.Build(new RgbColor(0x12, 0x34, 0x56));
        Assert.Equal(2, messages.Count);
        Assert.Equal([0x09, 0x00, 0x03, 0x12, 0x34, 0x56, .. new byte[58]], messages[0].Bytes);
        Assert.Equal([0x01, 0x01, .. new byte[62]], messages[1].Bytes);
    }

    [Fact]
    public void Messages_fit_a_real_device_and_never_use_the_axis_reports()
    {
        var messages = RgbMessages.Build(new RgbColor(255, 255, 255));
        Assert.Empty(FeatureMessage.Check(messages, Declared));
        Assert.DoesNotContain(messages, m => m.ReportId is 0x08 or 0x0B);
    }

    [Fact]
    public void Check_reports_missing_and_wrong_sized_messages()
    {
        var problems = FeatureMessage.Check(RgbMessages.Build(default), new Dictionary<byte, int> { [0x09] = 32 });
        Assert.Equal(2, problems.Count);
        Assert.Contains("declares 32", problems[0]);
        Assert.Contains("doesn't declare message 0x01", problems[1]);
    }

    [Theory]
    [InlineData("00FF7f")]
    [InlineData("#00ff7F")]
    public void Parses_colors(string text)
    {
        Assert.True(RgbColor.TryParse(text, out var color));
        Assert.Equal(new RgbColor(0, 255, 127), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#FFF")]
    [InlineData("GG0000")]
    [InlineData("##00FF0")]
    [InlineData(" 0FF00")]
    [InlineData("0x00FF")]
    public void Rejects_bad_colors(string? text) => Assert.False(RgbColor.TryParse(text, out _));

    [Fact]
    public void Parses_options()
    {
        Assert.True(RgbOptions.TryParse(["--color", "FF0000", "--device", "stick", "--dry-run"], out var options, out _));
        Assert.Equal(new RgbOptions(RgbAction.Preview, new RgbColor(255, 0, 0), X56Unit.Stick), options);
    }

    [Fact]
    public void Parses_read_option()
    {
        Assert.True(RgbOptions.TryParse(["--read"], out var options, out _));
        Assert.Equal(new RgbOptions(RgbAction.Read, null, null), options);
    }

    [Theory]
    [InlineData("stick", X56Unit.Stick)]
    [InlineData("throttle", X56Unit.Throttle)]
    public void Parses_send_option(string device, X56Unit unit)
    {
        Assert.True(RgbOptions.TryParse(["--color", "FF0000", "--device", device, "--send"], out var options, out _));
        Assert.Equal(new RgbOptions(RgbAction.Send, new RgbColor(255, 0, 0), unit), options);
    }

    // This path does not exist, so even a broken check could not reach a real device.
    [Theory]
    [InlineData(X56Unit.Stick)]
    [InlineData(X56Unit.Throttle)]
    public void Send_refuses_the_joystick_interface(X56Unit unit)
    {
        var device = new HidInterface(@"\\?\not-a-device", unit, UsagePage: 1, Usage: 4, InputReportLength: 64);
        Assert.Throws<ArgumentException>(() => HidDevice.SendColor(device, default));
    }

    [Fact]
    public void Interprets_only_replies_in_the_known_layout()
    {
        var color = new RgbColor(1, 2, 3);
        Assert.Equal(color, RgbMessages.ReadColor([.. RgbMessages.Build(color)[0].Bytes]));
        Assert.Null(RgbMessages.ReadColor([0x09, .. new byte[63]])); // All zeros isn't proof of black.
        Assert.Null(RgbMessages.ReadColor([0x09, 0x00, 0x03]));
    }

    [Theory]
    [InlineData("without --color", "--read", "--color", "FF0000")]
    [InlineData("only one", "--read", "--dry-run")]
    [InlineData("only one", "--color", "FF0000", "--device", "stick", "--dry-run", "--send")]
    [InlineData("--read, --dry-run or --send", "--color", "FF0000")]
    [InlineData("--device stick", "--color", "FF0000", "--send")]
    [InlineData("--color", "--device", "stick", "--send")]
    [InlineData("--color", "--dry-run")]
    [InlineData("six hex digits", "--dry-run", "--color")]
    [InlineData("'stick' or 'throttle'", "--color", "FF0000", "--device", "both", "--dry-run")]
    [InlineData("Unknown", "--save")]
    public void Rejects_bad_options(string expectedError, params string[] args)
    {
        Assert.False(RgbOptions.TryParse(args, out _, out var error));
        Assert.Contains(expectedError, error);
    }
}
