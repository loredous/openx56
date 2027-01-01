#include "Reports.h"
#include <cstring>

namespace openx56 {
namespace {

constexpr uint8_t Low(size_t n) { return static_cast<uint8_t>(n & 0xFF); }
constexpr uint8_t High(size_t n) { return static_cast<uint8_t>(n >> 8); }

// Goes at the end of the joystick, where its report ID still applies. Units and physical ranges carry over from the X56's own part unless
// they're cleared. The number of raw bytes comes next.
constexpr uint8_t Private[] = {
    0x35, 0x00, 0x45, 0x00, 0x55, 0x00, 0x65, 0x00,
    0x06, 0x56, 0xFF, 0x15, 0x00, 0x26, 0xFF, 0x00, 0x75, 0x08, 0x09, 0x04, 0x95,
};
constexpr uint8_t PrivateFeatures[] = {
    0x81, 0x02,
    0x85, TableReport, 0x09, 0x02, 0x96, Low(TableReportSize - 1), High(TableReportSize - 1), 0xB1, 0x02,
    0x85, StatusReport, 0x09, 0x05, 0x95, StatusReportSize - 1, 0xB1, 0x02,
};
constexpr uint8_t Pretend[] = {0x85, PretendReport, 0x09, 0x03, 0x95, PretendReportSize - 1, 0xB1, 0x02};

constexpr uint8_t KeyboardAndMouse[] = {
    0xC0, // Ends the joystick
    // Keyboard: 8 modifiers, then one bit for each key from 0x04 to 0x73
    0x05, 0x01, 0x09, 0x06, 0xA1, 0x01, 0x85, KeyboardReport,
    0x05, 0x07, 0x19, 0xE0, 0x29, 0xE7, 0x15, 0x00, 0x25, 0x01, 0x75, 0x01, 0x95, 0x08, 0x81, 0x02,
    0x19, 0x04, 0x29, 0x73, 0x95, 0x70, 0x81, 0x02, 0xC0,
    // Mouse: 5 buttons, and movement that's always 0 because Windows expects a mouse to have it
    0x05, 0x01, 0x09, 0x02, 0xA1, 0x01, 0x85, MouseReport, 0x09, 0x01, 0xA1, 0x00,
    0x05, 0x09, 0x19, 0x01, 0x29, 0x05, 0x15, 0x00, 0x25, 0x01, 0x75, 0x01, 0x95, 0x05, 0x81, 0x02,
    0x75, 0x03, 0x95, 0x01, 0x81, 0x03,
    0x05, 0x01, 0x09, 0x30, 0x09, 0x31, 0x15, 0x81, 0x25, 0x7F, 0x75, 0x08, 0x95, 0x02, 0x81, 0x06, 0xC0, 0xC0,
};

// Finds where to put a report ID: just inside the only top-level collection. Returns 0 if there isn't exactly one that ends the descriptor,
// or it has IDs already.
size_t FindReportIdPlace(const uint8_t* d, size_t size) {
    size_t place = 0;
    int depth = 0;
    for (size_t i = 0; i < size;) {
        const uint8_t item = d[i];
        if (item == 0xFE) return 0; // A long item, which no device is known to use
        const size_t length = 1 + ((item & 3) == 3 ? 4 : (item & 3));
        if (i + length > size) return 0;
        i += length;
        switch (item & 0xFC) {
        case 0x84: return 0;
        case 0xA0:
            if (depth++ == 0) {
                if (place != 0) return 0;
                place = i;
            }
            break;
        case 0xC0:
            if (--depth < 0) return 0;
            break;
        }
    }
    return depth == 0 && place != 0 && d[size - 1] == 0xC0 ? place : 0;
}

} // namespace

size_t BuildDescriptor(const uint8_t* x56, size_t x56Size, size_t usbReportSize, bool canPretend, uint8_t* out, size_t capacity) {
    const size_t place = FindReportIdPlace(x56, x56Size);
    const size_t size = x56Size + 2 + sizeof Private + 1 + sizeof PrivateFeatures + (canPretend ? sizeof Pretend : 0) + sizeof KeyboardAndMouse - 1;
    if (place == 0 || usbReportSize > MaxUsbReport || size > capacity) return 0;
    auto add = [&out](const uint8_t* data, size_t n) { std::memcpy(out, data, n); out += n; };
    const uint8_t id[] = {0x85, JoystickReport}, count = Low(usbReportSize);
    add(x56, place);
    add(id, sizeof id);
    add(x56 + place, x56Size - place - 1); // All but its end
    add(Private, sizeof Private);
    add(&count, 1);
    add(PrivateFeatures, sizeof PrivateFeatures);
    if (canPretend) add(Pretend, sizeof Pretend);
    add(KeyboardAndMouse, sizeof KeyboardAndMouse);
    return size;
}

size_t FindReportDescriptorSize(const uint8_t* configuration, size_t size, uint8_t interfaceNumber) {
    constexpr uint8_t InterfaceType = 4, HidType = 0x21, ReportType = 0x22;
    bool isInside = false;
    for (size_t i = 0; i + 2 <= size;) {
        const uint8_t* d = configuration + i;
        const size_t length = d[0];
        if (length < 2 || length > size - i) return 0;
        if (d[1] == InterfaceType && length >= 9) isInside = d[2] == interfaceNumber;
        else if (d[1] == HidType && isInside)
            for (size_t at = 6; at + 3 <= length; at += 3)
                if (d[at] == ReportType) return d[at + 1] | d[at + 2] << 8;
        i += length;
    }
    return 0;
}

void BuildStatusReport(size_t entryCount, uint8_t (&report)[StatusReportSize]) {
    report[0] = StatusReport;
    report[1] = Low(TableHeader::ExpectedVersion);
    report[2] = High(TableHeader::ExpectedVersion);
    report[3] = Low(entryCount);
    report[4] = High(entryCount);
}

void BuildKeyboardReport(const KeySet& keys, uint8_t (&report)[KeyboardReportSize]) {
    std::memset(report, 0, sizeof report);
    report[0] = KeyboardReport;
    for (uint8_t i = 0; i < 8; i++)
        if (keys.Has(static_cast<uint8_t>(0xE0 + i))) report[1] |= static_cast<uint8_t>(1 << i);
    for (uint8_t i = 0; i < 0x70; i++)
        if (keys.Has(static_cast<uint8_t>(0x04 + i))) report[2 + i / 8] |= static_cast<uint8_t>(1 << (i % 8));
}

void BuildMouseReport(const KeySet& keys, uint8_t (&report)[MouseReportSize]) {
    std::memset(report, 0, sizeof report);
    report[0] = MouseReport;
    for (uint8_t i = 0; i < 5; i++)
        if (keys.Has(static_cast<uint8_t>(MouseFirst + i))) report[1] |= static_cast<uint8_t>(1 << i);
}

} // namespace openx56
