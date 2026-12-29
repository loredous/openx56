using OpenX56.Cli;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

public class ConfigTests
{
    private static readonly AxisField StickX = ReportLayout.Stick.Axes[0];

    // Captured from a real X56.
    private const string StickFirstAxis =
        "303030303030303030303030303030303001" + "3F0B020030000100" + "3003E803E80000024A007C12";
    private const string ThrottleFirstAxis =
        "303030303030303030303030303030303001" + "3F" + "00000000000000000000000000000000000000000000" + "303059A6120330";

    [Theory]
    [InlineData(X56Unit.Stick, "X", "FF0B0200300001003003E803E80000024A007C12", 586, 0, 0x7C12)]
    [InlineData(X56Unit.Stick, "Y", "FF0B0200310001003103E803E80000024A007ACA", 586, 0, 0x7ACA)]
    [InlineData(X56Unit.Stick, "Rz", "FF0B0200350001003503E803E800000320000000", 800, 0, 0)]
    [InlineData(X56Unit.Throttle, "X", "FF0B0200300001003003E803E8000001F4010000", 500, 1, 0)]
    [InlineData(X56Unit.Throttle, "Y", "FF0B0200310001003103E803E8000001F4010000", 500, 1, 0)]
    [InlineData(X56Unit.Throttle, "Z", "FF0B0200320001003203E803E8000001F4010000", 500, 1, 0)]
    [InlineData(X56Unit.Throttle, "Rz", "FF0B0200350001003503E803E8000001F4000000", 500, 0, 0)]
    [InlineData(X56Unit.Throttle, "Slider", "FF0B0200360001003603E803E8000001F4000000", 500, 0, 0)]
    [InlineData(X56Unit.Throttle, "Dial", "FF0B0200370001003703E803E8000001F4000000", 500, 0, 0)]
    public void Parses_captured_replies_and_rebuilds_them(X56Unit unit, string name, string reply, int curvature, byte profile, int hallZero)
    {
        var axis = ReportLayout.For(unit).Axes.Single(a => a.Name == name);
        var settings = new AxisConfiguration(1000, 1000, 0, curvature, profile, hallZero);
        Assert.Equal(settings, AxisMessages.Parse(axis, Padded(reply)));

        // The message that would apply these settings is the same block with a different command byte.
        var expected = Padded(reply)[1..];
        expected[1] = 0x01;
        Assert.Equal([.. expected, 0], AxisChange.SettingsMessage(axis, settings).Bytes);
    }

    [Fact]
    public void Puts_each_new_setting_in_its_own_place()
    {
        var bytes = AxisChange.SettingsMessage(StickX, new(1, 2, 3, 0x0204, 1, 0x0506)).Bytes;
        Assert.Equal([0, 1, 0, 2, 0, 3, 2, 4, 1, 5, 6], bytes.Skip(8).Take(11));
    }

    [Fact]
    public void Finish_is_a_fixed_message_and_its_own_command()
    {
        Assert.Equal([0x01, 0x01, .. new byte[62]], AxisChange.Finish.Bytes);
        Assert.True(ConfigOptions.TryParse(["--finish", "--device", "throttle"], out var options, out _));
        Assert.Equal(new ConfigOptions(ConfigAction.Finish, X56Unit.Throttle, null), options);
    }

    [Fact]
    public void Refuses_to_build_bad_changes()
    {
        var miniStick = ReportLayout.Stick.Axes.Single(a => a.Usage == 0x33);
        Assert.Throws<ArgumentException>(() => AxisChange.SettingsMessage(miniStick, new(1000, 1000, 0, 500, 0, 0)));
        Assert.Throws<ArgumentException>(() => AxisChange.SettingsMessage(StickX, new(1001, 1000, 0, 500, 0, 0)));
        Assert.Throws<ArgumentException>(() => AxisChange.SettingsMessage(StickX, new(1000, 1000, 0, 500, 2, 0)));
        Assert.Throws<ArgumentException>(() => AxisChange.SettingsMessage(StickX, new(1000, 1000, 0, 500, 0, 65536)));
    }

    [Fact]
    public void Parses_new_settings()
    {
        Assert.True(ConfigOptions.TryParse(["--device", "stick", "--axis", "X", "--dry-run", "--set",
            "xsat=900,ysat=800,deadband=20,curvature=586,profile=j,center=31762"], out var options, out _));
        Assert.Equal(new AxisConfiguration(900, 800, 20, 586, 1, 31762), options.NewSettings);
        Assert.Equal(ConfigAction.Preview, options.Action);

        // The restore command must be accepted and mean the same thing.
        Assert.True(ConfigOptions.TryParse(["--device", "stick", "--axis", "X", "--send", "--set",
            ConfigOptions.FormatSettings(options.NewSettings!)], out var restore, out _));
        Assert.Equal((ConfigAction.Change, options.NewSettings), (restore.Action, restore.NewSettings));
    }

    [Fact]
    public void Finds_settings_in_a_captured_stick_report() =>
        Assert.Equal(new AxisConfiguration(1000, 1000, 0, 586, 0, 0x7C12),
            AxisMessages.ParseFirstAxis(StickX, Padded(StickFirstAxis)));

    [Fact]
    public void Does_not_mistake_a_captured_throttle_report_for_settings() =>
        Assert.Null(AxisMessages.ParseFirstAxis(ReportLayout.Throttle.Axes[0], Padded(ThrottleFirstAxis)));

    private static byte[] Padded(string hex) => Convert.FromHexString(hex.PadRight(128, '0'));

    // Built from the notes, not captured from a device: saturation 1000/1000, deadband 50, curvature 500, J, zero 0x8000.
    private static byte[] Reply()
    {
        var report = new byte[64];
        byte[] header = [0xFF, 0x0B, 0x02, 0x00, 0x30, 0x00, 0x01, 0x00, 0x30];
        header.CopyTo(report, 0);
        int[] words = [1000, 1000, 50, 500];
        for (var i = 0; i < words.Length; i++) Put(9 + i * 2, words[i]);
        report[17] = 1;
        Put(18, 0x8000);
        return report;

        void Put(int at, int value) => (report[at], report[at + 1]) = ((byte)(value >> 8), (byte)value);
    }

    [Fact]
    public void Every_axis_request_uses_the_read_command_and_carries_nothing_else()
    {
        foreach (var layout in new[] { ReportLayout.Stick, ReportLayout.Throttle })
            foreach (var axis in layout.Axes.Where(AxisMessages.IsDocumented))
                Assert.Equal([0x0B, 0x02, 0x00, (byte)axis.Usage, .. new byte[60]], AxisMessages.Request(axis).Bytes);
    }

    [Fact]
    public void Undocumented_axes_cannot_be_requested()
    {
        var miniStick = ReportLayout.Stick.Axes.Single(a => a.Usage == 0x33);
        Assert.Throws<ArgumentException>(() => AxisMessages.Request(miniStick));
    }

    [Fact]
    public void Parses_a_reply() =>
        Assert.Equal(new AxisConfiguration(1000, 1000, 50, 500, 1, 0x8000), AxisMessages.Parse(StickX, Reply()));

    [Fact]
    public void Does_not_guess_when_a_reply_is_unclear()
    {
        var otherAxis = Reply();
        otherAxis[4] = 0x31;
        Assert.Null(AxisMessages.Parse(StickX, otherAxis));

        var outOfRange = Reply();
        (outOfRange[9], outOfRange[10]) = (0xFF, 0xFF);
        Assert.Null(AxisMessages.Parse(StickX, outOfRange));

        Assert.Null(AxisMessages.Parse(StickX, Reply()[..19]));
    }

    [Fact]
    public void Parses_options()
    {
        Assert.True(ConfigOptions.TryParse(["--device", "throttle", "--axis", "slider", "--dry-run"], out var options, out _));
        Assert.Equal((ConfigAction.Preview, X56Unit.Throttle, "Slider"), (options.Action, options.Unit, options.Axis!.Name));
        Assert.True(ConfigOptions.TryParse(["--read"], out options, out _));
        Assert.Equal(new ConfigOptions(ConfigAction.Read, null, null), options);
    }

    [Theory]
    [InlineData("--request, --send or --finish")]
    [InlineData("with --device", "--finish")]
    [InlineData("no --axis", "--finish", "--device", "stick", "--axis", "X")]
    [InlineData("only one", "--finish", "--send")]
    [InlineData("all six", "--send", "--device", "stick", "--axis", "X")]
    [InlineData("--device and --axis", "--send", "--set", "xsat=1,ysat=1,deadband=1,curvature=1,profile=S,center=0")]
    [InlineData("only one", "--read", "--request")]
    [InlineData("without --axis", "--read", "--axis", "X")]
    [InlineData("--device and --axis", "--request", "--axis", "X")]
    [InlineData("X, Y, Rz.", "--request", "--device", "stick", "--axis", "Rx")]
    [InlineData("Unknown", "--write")]
    [InlineData("all six", "--dry-run", "--set", "curvature=500")]
    [InlineData("all six", "--dry-run", "--set", "xsat=1,ysat=1,deadband=1,curvature=-1,profile=S,center=0")]
    [InlineData("0 to 1000", "--dry-run", "--set", "xsat=1001,ysat=1,deadband=1,curvature=1,profile=S,center=0")]
    [InlineData("only works with --dry-run", "--request", "--set", "xsat=1,ysat=1,deadband=1,curvature=1,profile=S,center=0")]
    public void Rejects_bad_options(string expectedError, params string[] args)
    {
        Assert.False(ConfigOptions.TryParse(args, out _, out var error));
        Assert.Contains(expectedError, error);
    }
}
