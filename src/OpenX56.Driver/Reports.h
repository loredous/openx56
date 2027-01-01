// The HID reports and descriptors that the driver gives Windows. Like Mapper, this uses no Windows functions.
#pragma once
#include "Mapper.h"

namespace openx56 {

enum ReportId : uint8_t { JoystickReport = 1, KeyboardReport, MouseReport, TableReport, StatusReport, PretendReport };

constexpr size_t KeyboardReportSize = 16, MouseReportSize = 4;
constexpr size_t MaxEntries = 3 * (33 + 18); // Every mappable control in every position
constexpr size_t TableReportSize = 1 + 2 + sizeof(TableHeader) + MaxEntries * sizeof(TableEntry); // The ID, the table's size, then the table
constexpr size_t MaxUsbReport = 13;                    // The throttle's
constexpr size_t UsbReportSize(Unit unit) { return unit == Unit::Stick ? 11 : MaxUsbReport; }
// The joystick's is the ID, then the X56's report without its mapped buttons for games, then the whole report again for the app.
constexpr size_t MaxJoystickReport = 1 + 2 * MaxUsbReport;
constexpr size_t StatusReportSize = 1 + 4;             // For the app: the ID, the table version this driver takes, then how many entries it's using
constexpr size_t PretendReportSize = 1 + MaxUsbReport; // The ID, then a report as it would arrive over USB

// Combines the X56's own descriptor with a keyboard and a mouse. What only the app uses goes inside the joystick, as private fields that
// games skip. It mustn't be a device of its own: DirectInput can run out of places for an X56's devices, and then leaves out the joystick.
// Returns the size, or 0 if the X56's descriptor isn't one that this understands, or it doesn't fit.
size_t BuildDescriptor(const uint8_t* x56, size_t x56Size, size_t usbReportSize, bool canPretend, uint8_t* out, size_t capacity);

// Finds how long an interface's HID report descriptor is, in a USB configuration descriptor. Returns 0 if it isn't there.
size_t FindReportDescriptorSize(const uint8_t* configuration, size_t size, uint8_t interfaceNumber);

void BuildStatusReport(size_t entryCount, uint8_t (&report)[StatusReportSize]);
void BuildKeyboardReport(const KeySet& keys, uint8_t (&report)[KeyboardReportSize]);
void BuildMouseReport(const KeySet& keys, uint8_t (&report)[MouseReportSize]);

} // namespace openx56
