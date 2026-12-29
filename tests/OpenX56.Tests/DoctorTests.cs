using OpenX56.Core;
using OpenX56.Core.Diagnostics;

namespace OpenX56.Tests;

public class DoctorTests
{
    private static Probe<T> Found<T>(T value) where T : class => new(value, null);

    private static DeviceNode Device(X56Unit unit, uint problem = 0, params string[] stack) =>
        new($"HID\\{unit}", unit, $"X56 {unit}", "HIDClass", problem, "oem1.inf", "Logitech", "8.0.116.0", stack);

    private static JoystickCheck Joystick(X56Unit unit, bool live = true) => new(unit, Found<IReadOnlyList<string>>([]), Found<object>(live));

    private static readonly SystemSnapshot Healthy = new(
        Found<IReadOnlyList<DeviceNode>>([Device(X56Unit.Stick, 0, "hidgamepad", "SaiK2221", "HidUsb"), Device(X56Unit.Throttle, 0, "SaiKa221")]),
        Found<IReadOnlyList<JoystickCheck>>([Joystick(X56Unit.Stick), Joystick(X56Unit.Throttle)]),
        Found(X56Ids.AllUnits), Found(X56Ids.AllUnits), Found<IReadOnlyList<string>>([]));

    private static CheckStatus Status(Diagnosis diagnosis, string name) => diagnosis.Checks.Single(c => c.Name == name).Status;

    [Fact]
    public void Healthy_system_has_no_problems()
    {
        var result = Doctor.Examine(Healthy);
        Assert.False(result.HasProblems);
        Assert.Empty(result.NextSteps);
        Assert.Equal("hidgamepad, SaiK2221, SaiKa221", result.Checks.Single(c => c.Name == "Filter drivers").Detail);
    }

    [Fact]
    public void Original_fault_recommends_a_restart_before_driver_changes()
    {
        var result = Doctor.Examine(Healthy with
        {
            DirectInput = Found<IReadOnlyList<X56Unit>>([]),
            PendingRestartReasons = Found<IReadOnlyList<string>>(["Windows Update"]),
        });
        Assert.True(result.HasProblems);
        Assert.Contains("DirectInput can't see it", result.Summary);
        Assert.StartsWith("Restart Windows", result.NextSteps[0]);
        Assert.Contains("pending update", result.NextSteps[0]);
        Assert.Contains("drivers", result.NextSteps[^1]);
    }

    [Fact]
    public void Names_only_the_half_that_is_missing()
    {
        var result = Doctor.Examine(Healthy with { DirectInput = Found<IReadOnlyList<X56Unit>>([X56Unit.Stick]) });
        Assert.Contains("throttle", result.Summary);
        Assert.DoesNotContain("stick", result.Summary);
    }

    [Fact]
    public void Unplugged_unit_is_a_usb_problem_first()
    {
        var result = Doctor.Examine(Healthy with
        {
            Devices = Found<IReadOnlyList<DeviceNode>>([Device(X56Unit.Stick)]),
            DirectInput = Found<IReadOnlyList<X56Unit>>([X56Unit.Stick]),
        });
        Assert.Contains("can't see the throttle on USB", result.Summary);
    }

    [Fact]
    public void Device_error_is_reported()
    {
        var result = Doctor.Examine(Healthy with { Devices = Found<IReadOnlyList<DeviceNode>>([Device(X56Unit.Stick, 10), Device(X56Unit.Throttle)]) });
        Assert.Equal(CheckStatus.Failed, Status(result, "Device errors"));
        Assert.Contains("error", result.Summary);
    }

    [Fact]
    public void Failed_probe_is_unknown_rather_than_missing()
    {
        var result = Doctor.Examine(Healthy with { DirectInput = new(null, "boom") });
        Assert.Equal(CheckStatus.Unknown, Status(result, "DirectInput (Game Controllers)"));
        Assert.True(result.HasProblems);
        Assert.Contains("incomplete", result.Summary);
    }

    [Fact]
    public void Silent_device_is_not_a_fault_but_is_not_called_working()
    {
        var result = Doctor.Examine(Healthy with
        {
            Joysticks = Found<IReadOnlyList<JoystickCheck>>([Joystick(X56Unit.Stick, live: false), Joystick(X56Unit.Throttle)]),
        });
        Assert.False(result.HasProblems);
        Assert.Equal(CheckStatus.Info, Status(result, "Stick live input"));
        Assert.Contains("stick sent no input", result.Summary);
    }

    [Fact]
    public void Pending_restart_alone_is_a_warning()
    {
        var result = Doctor.Examine(Healthy with { PendingRestartReasons = Found<IReadOnlyList<string>>(["Windows Update"]) });
        Assert.False(result.HasProblems);
        Assert.Equal(CheckStatus.Warning, Status(result, "Pending restart"));
        Assert.Contains("restart is pending", result.Summary);
    }

    [Fact]
    public void Removed_driver_package_is_explained_without_failing()
    {
        var result = Doctor.Examine(Healthy with
        {
            Devices = Found<IReadOnlyList<DeviceNode>>([Device(X56Unit.Stick) with { DriverInf = "oem16.---" }, Device(X56Unit.Throttle)]),
        });
        Assert.False(result.HasProblems);
        var check = result.Checks.Single(c => c.Name == "Removed driver packages");
        Assert.Equal(CheckStatus.Info, check.Status);
        Assert.EndsWith("X56 Stick", check.Detail);
    }
}
