// The test driver's pretend X56. Its reports come from a test program, through Driver.cpp.
#include "Source.h"
#include <cwchar>
#include "PretendDescriptors.h"

namespace openx56 {

NTSTATUS PrepareSource(WDFDEVICE, Source& source) {
    const bool isStick = source.unit == Unit::Stick;
    source.attributes.Size = sizeof source.attributes;
    source.attributes.VendorID = 0x0738;
    source.attributes.ProductID = isStick ? 0x2221 : 0xA221;
    source.attributes.VersionNumber = isStick ? 0x0014 : 0x0015;
    source.descriptorSize = isStick
        ? BuildDescriptor(PretendStick, sizeof PretendStick, UsbReportSize(source.unit), true, source.descriptor, sizeof source.descriptor)
        : BuildDescriptor(PretendThrottle, sizeof PretendThrottle, UsbReportSize(source.unit), true, source.descriptor, sizeof source.descriptor);
    return source.descriptorSize == 0 ? STATUS_DEVICE_CONFIGURATION_ERROR : STATUS_SUCCESS;
}

NTSTATUS StartSource(WDFDEVICE, Source&) { return STATUS_SUCCESS; }
void StopSource(Source&) {}

NTSTATUS ReadString(Source& source, ULONG id, wchar_t* text, USHORT characters) {
    const wchar_t* value;
    switch (id) {
    case HID_STRING_ID_IMANUFACTURER: value = L"OpenX56"; break;
    case HID_STRING_ID_IPRODUCT: value = source.unit == Unit::Stick ? L"Pretend X56 stick" : L"Pretend X56 throttle"; break;
    case HID_STRING_ID_ISERIALNUMBER: value = L"0"; break;
    default: return STATUS_INVALID_PARAMETER;
    }
    return wcscpy_s(text, characters, value) == 0 ? STATUS_SUCCESS : STATUS_BUFFER_TOO_SMALL;
}

} // namespace openx56
