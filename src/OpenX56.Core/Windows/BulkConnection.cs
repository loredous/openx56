using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OpenX56.Core.Configuration;

namespace OpenX56.Core.Windows;

/// <summary>The X56's "Bulk" USB interface, which receives response tables. It relies on Windows' WinUSB driver.</summary>
internal sealed class BulkConnection : IDisposable
{
    private const byte TablePipe = 0x04;
    private const int AccessDenied = 5, BulkPipe = 2, PacketLength = 64;
    private const uint ReadWrite = 0xC0000000, ShareReadWrite = 3, OpenExisting = 3, Overlapped = 0x40000000, TimeoutPolicy = 3;
    private static readonly Guid InterfaceClass = new("C418553E-0E0A-4D2F-AAB7-29C52D1163E4");

    private readonly SafeFileHandle _file;
    private nint _usb;

    [StructLayout(LayoutKind.Sequential)]
    private struct PipeInformation
    {
        public int Type;
        public byte Id;
        public ushort MaximumPacketSize;
        public byte Interval;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);
    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_Initialize(SafeFileHandle file, out nint usb);
    [DllImport("winusb.dll")]
    private static extern bool WinUsb_Free(nint usb);
    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_QueryPipe(nint usb, byte setting, byte index, out PipeInformation pipe);
    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_SetPipePolicy(nint usb, byte pipe, uint policy, uint length, in uint value);
    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_WritePipe(nint usb, byte pipe, byte[] data, uint length, out uint written, nint overlapped);

    /// <summary>Finds the interface without opening it.</summary>
    internal static string? Find(X56Unit unit) =>
        ConfigManager.PresentInterfaces(InterfaceClass).FirstOrDefault(path => X56Ids.FromDeviceId(path) == unit);

    /// <summary>Opens the interface and checks that it has the expected pipe. Sends no table.</summary>
    internal BulkConnection(X56Unit unit)
    {
        var path = Find(unit) ?? throw new InvalidOperationException("The X56's \"Bulk\" interface wasn't found, so the table can't be sent.");
        _file = CreateFileW(path, ReadWrite, ShareReadWrite, 0, OpenExisting, Overlapped, 0);
        try
        {
            if (_file.IsInvalid && Marshal.GetLastPInvokeError() == AccessDenied)
                throw new InvalidOperationException("Another program may be using the X56. Close Logitech's X56 software, including its HUD, and try again.");
            if (_file.IsInvalid || !WinUsb_Initialize(_file, out _usb)) throw new Win32Exception();
            CheckPipe();
            // Without a limit, a write could wait forever.
            if (!WinUsb_SetPipePolicy(_usb, TablePipe, TimeoutPolicy, sizeof(uint), 1000)) throw new Win32Exception();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Sends one table, in 64-byte parts like the Logitech profiler.</summary>
    internal void WriteTable(byte[] table)
    {
        if (table.Length is not (ResponseTable.RotaryLength or ResponseTable.LeverLength or ResponseTable.TwistLength or ResponseTable.StickLength)) throw new ArgumentException("The table has the wrong length.", nameof(table));
        foreach (var packet in table.Chunk(PacketLength))
        {
            if (!WinUsb_WritePipe(_usb, TablePipe, packet, PacketLength, out var written, 0)) throw new Win32Exception();
            if (written != PacketLength) throw new IOException("Only part of the table was sent.");
        }
    }

    public void Dispose()
    {
        if (_usb != 0) WinUsb_Free(_usb);
        _usb = 0;
        _file.Dispose();
    }

    private void CheckPipe()
    {
        for (byte index = 0; WinUsb_QueryPipe(_usb, 0, index, out var pipe); index++)
            if (pipe.Id == TablePipe && pipe.Type == BulkPipe && pipe.MaximumPacketSize == PacketLength) return;
        throw new InvalidOperationException("The X56's \"Bulk\" interface doesn't have the expected connection for tables.");
    }
}
