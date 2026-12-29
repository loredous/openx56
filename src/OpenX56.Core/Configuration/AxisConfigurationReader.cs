using OpenX56.Core.Input;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Configuration;

public static class AxisConfigurationReader
{
    /// <summary>Requests one axis's settings and waits for the answer.</summary>
    /// <returns>The raw reply, or null if none arrived in time.</returns>
    public static async Task<byte[]?> ReadAsync(HidInterface device, AxisField axis, TimeSpan timeout, CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        // Listen before asking, so a quick answer isn't missed.
        await using var stream = HidDevice.OpenForReading(device);
        var buffer = new byte[device.InputReportLength];
        var pending = stream.ReadAsync(buffer, limit.Token).AsTask();
        try
        {
            HidDevice.RequestAxis(device, axis);
            limit.CancelAfter(timeout);
            while (true)
            {
                var length = await pending;
                if (AxisMessages.IsReplyFor(axis, buffer.AsSpan(0, length))) return buffer[..length];
                pending = stream.ReadAsync(buffer, limit.Token).AsTask();
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return null; }
        finally
        {
            // Don't close the stream while a read is still using the buffer.
            limit.Cancel();
            await ((Task)pending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
