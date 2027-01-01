// Where a half's reports come from. UsbSource.cpp reads a real X56, and PretendSource.cpp stands in for one in the test driver.
#pragma once
#define WIN32_NO_STATUS
#include <windows.h>
#undef WIN32_NO_STATUS
#include <ntstatus.h>
#include <usb.h>
#include <wdf.h>
#include <wdfusb.h>
#include <hidport.h>
#include "Reports.h"

namespace openx56 {

struct Source {
    Unit unit;
    HID_DEVICE_ATTRIBUTES attributes;
    uint8_t descriptor[1536]; // The combined one that Windows gets
    size_t descriptorSize;
    WDFUSBDEVICE usb;
    WDFUSBPIPE pipe;
    ULONG packetSize;
    HANDLE thread, stop; // Reads reports until the event is set
    uint8_t manufacturer, product, serial; // The numbers of the X56's own strings
};

// Fills in everything but the unit. It can be called again if Windows moves the device's resources.
NTSTATUS PrepareSource(WDFDEVICE device, Source& source);
NTSTATUS StartSource(WDFDEVICE device, Source& source);
void StopSource(Source& source); // No reports arrive after this returns.
NTSTATUS ReadString(Source& source, ULONG id, wchar_t* text, USHORT characters);

// Driver.cpp's side: a report as it arrives over USB, without a report ID.
void Receive(WDFDEVICE device, const uint8_t* data, size_t size);
// Reports have stopped coming. They may start again.
void Lost(WDFDEVICE device);

} // namespace openx56
