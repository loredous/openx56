// Reads a real X56 over USB, on the interface that Windows' own HID driver normally reads. The only requests it sends are the ones
// that every USB joystick gets: its descriptors, its strings, and "report only changes". The X56's lights and settings are on other
// interfaces, which this driver never touches.
#include "ReadLoop.h"
#include "Source.h"
#include <new>

namespace openx56 {
namespace {

constexpr ULONG TimeoutMilliseconds = 2000;
constexpr UCHAR ReportDescriptorType = 0x22, SetIdle = 0x0A;

constexpr ULONG LargestPacket = 64;

struct UsbReader {
    WDFDEVICE device;
    Source& source;

    // One read at a time, so that reports can't be handled out of order. The X56 keeps the next one until it's asked.
    bool Read() {
        uint8_t report[LargestPacket];
        WDF_MEMORY_DESCRIPTOR memory;
        WDF_MEMORY_DESCRIPTOR_INIT_BUFFER(&memory, report, source.packetSize);
        ULONG size = 0;
        if (!NT_SUCCESS(WdfUsbTargetPipeReadSynchronously(source.pipe, WDF_NO_HANDLE, nullptr, &memory, &size))) return false;
        if (size > 0) Receive(device, report, size);
        return true;
    }
    void Reset() {
        WDF_REQUEST_SEND_OPTIONS options;
        WDF_REQUEST_SEND_OPTIONS_INIT(&options, WDF_REQUEST_SEND_OPTION_TIMEOUT);
        WDF_REQUEST_SEND_OPTIONS_SET_TIMEOUT(&options, WDF_REL_TIMEOUT_IN_MS(TimeoutMilliseconds));
        (void)WdfUsbTargetPipeResetSynchronously(source.pipe, WDF_NO_HANDLE, &options);
    }
    void Lost() { openx56::Lost(device); }
    bool Wait(unsigned milliseconds) { return WaitForSingleObject(source.stop, milliseconds) == WAIT_OBJECT_0; }
};

DWORD WINAPI ReadReports(void* context) {
    ReadUntilStopped(*static_cast<UsbReader*>(context));
    delete static_cast<UsbReader*>(context);
    return 0;
}

NTSTATUS Control(Source& source, WDF_USB_CONTROL_SETUP_PACKET& setup, void* data, ULONG size, ULONG* received) {
    WDF_MEMORY_DESCRIPTOR memory;
    if (data != nullptr) WDF_MEMORY_DESCRIPTOR_INIT_BUFFER(&memory, data, size);
    WDF_REQUEST_SEND_OPTIONS options;
    WDF_REQUEST_SEND_OPTIONS_INIT(&options, WDF_REQUEST_SEND_OPTION_TIMEOUT);
    WDF_REQUEST_SEND_OPTIONS_SET_TIMEOUT(&options, WDF_REL_TIMEOUT_IN_MS(TimeoutMilliseconds));
    return WdfUsbTargetDeviceSendControlTransferSynchronously(source.usb, WDF_NO_HANDLE, &options, &setup, data != nullptr ? &memory : nullptr, received);
}

NTSTATUS ReadReportDescriptor(Source& source, UCHAR interfaceNumber) {
    uint8_t configuration[512];
    USHORT size = sizeof configuration;
    auto status = WdfUsbTargetDeviceRetrieveConfigDescriptor(source.usb, configuration, &size);
    if (!NT_SUCCESS(status)) return status;
    uint8_t descriptor[1024];
    const size_t length = FindReportDescriptorSize(configuration, size, interfaceNumber);
    if (length == 0 || length > sizeof descriptor) return STATUS_DEVICE_CONFIGURATION_ERROR;

    WDF_USB_CONTROL_SETUP_PACKET setup;
    WDF_USB_CONTROL_SETUP_PACKET_INIT(&setup, BmRequestDeviceToHost, BmRequestToInterface, USB_REQUEST_GET_DESCRIPTOR, ReportDescriptorType << 8, interfaceNumber);
    ULONG received = 0;
    status = Control(source, setup, descriptor, static_cast<ULONG>(length), &received);
    if (!NT_SUCCESS(status)) return status;
    if (received != length) return STATUS_DEVICE_PROTOCOL_ERROR;
    source.descriptorSize = BuildDescriptor(descriptor, length, UsbReportSize(source.unit), false, source.descriptor, sizeof source.descriptor);
    return source.descriptorSize == 0 ? STATUS_DEVICE_CONFIGURATION_ERROR : STATUS_SUCCESS;
}

} // namespace

NTSTATUS PrepareSource(WDFDEVICE device, Source& source) {
    NTSTATUS status;
    if (source.usb == nullptr) {
        WDF_USB_DEVICE_CREATE_CONFIG create;
        WDF_USB_DEVICE_CREATE_CONFIG_INIT(&create, USBD_CLIENT_CONTRACT_VERSION_602);
        status = WdfUsbTargetDeviceCreateWithParameters(device, &create, WDF_NO_OBJECT_ATTRIBUTES, &source.usb);
        if (!NT_SUCCESS(status)) return status;
    }
    USB_DEVICE_DESCRIPTOR about;
    WdfUsbTargetDeviceGetDeviceDescriptor(source.usb, &about);
    source.attributes.Size = sizeof source.attributes;
    source.attributes.VendorID = about.idVendor;
    source.attributes.ProductID = about.idProduct;
    source.attributes.VersionNumber = about.bcdDevice;
    source.manufacturer = about.iManufacturer;
    source.product = about.iProduct;
    source.serial = about.iSerialNumber;

    WDF_USB_DEVICE_SELECT_CONFIG_PARAMS select;
    WDF_USB_DEVICE_SELECT_CONFIG_PARAMS_INIT_SINGLE_INTERFACE(&select);
    status = WdfUsbTargetDeviceSelectConfig(source.usb, WDF_NO_OBJECT_ATTRIBUTES, &select);
    if (!NT_SUCCESS(status)) return status;
    const auto usbInterface = select.Types.SingleInterface.ConfiguredUsbInterface;
    const auto number = WdfUsbInterfaceGetInterfaceNumber(usbInterface);

    source.pipe = nullptr;
    WDF_USB_PIPE_INFORMATION information;
    WDF_USB_PIPE_INFORMATION_INIT(&information);
    for (UCHAR i = 0; i < select.Types.SingleInterface.NumberConfiguredPipes && source.pipe == nullptr; i++) {
        const auto pipe = WdfUsbInterfaceGetConfiguredPipe(usbInterface, i, &information);
        if (information.PipeType == WdfUsbPipeTypeInterrupt && WdfUsbTargetPipeIsInEndpoint(pipe)) source.pipe = pipe;
    }
    if (source.pipe == nullptr || information.MaximumPacketSize > LargestPacket) return STATUS_DEVICE_CONFIGURATION_ERROR;
    source.packetSize = information.MaximumPacketSize;

    status = ReadReportDescriptor(source, number);
    if (!NT_SUCCESS(status)) return status;

    // Windows' own HID driver asks for this too. A device may refuse, and then it just reports more often.
    WDF_USB_CONTROL_SETUP_PACKET setup;
    WDF_USB_CONTROL_SETUP_PACKET_INIT_CLASS(&setup, BmRequestHostToDevice, BmRequestToInterface, SetIdle, 0, number);
    Control(source, setup, nullptr, 0, nullptr);
    return STATUS_SUCCESS;
}

NTSTATUS StartSource(WDFDEVICE device, Source& source) {
    const auto status = WdfIoTargetStart(WdfUsbTargetPipeGetIoTarget(source.pipe));
    if (!NT_SUCCESS(status)) return status;
    source.stop = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    const auto reader = new (std::nothrow) UsbReader{device, source};
    if (source.stop != nullptr && reader != nullptr) source.thread = CreateThread(nullptr, 0, ReadReports, reader, 0, nullptr);
    if (source.thread != nullptr) return STATUS_SUCCESS;
    delete reader;
    StopSource(source);
    return STATUS_INSUFFICIENT_RESOURCES;
}

void StopSource(Source& source) {
    if (source.stop != nullptr) SetEvent(source.stop);
    // Unlike stopping it, this also refuses a read that's just about to start, which would otherwise wait forever.
    if (source.pipe != nullptr) WdfIoTargetPurge(WdfUsbTargetPipeGetIoTarget(source.pipe), WdfIoTargetPurgeIoAndWait);
    if (source.thread != nullptr) {
        WaitForSingleObject(source.thread, INFINITE);
        CloseHandle(source.thread);
        source.thread = nullptr;
    }
    if (source.stop != nullptr) {
        CloseHandle(source.stop);
        source.stop = nullptr;
    }
}

NTSTATUS ReadString(Source& source, ULONG id, wchar_t* text, USHORT characters) {
    uint8_t index;
    switch (id) {
    case HID_STRING_ID_IMANUFACTURER: index = source.manufacturer; break;
    case HID_STRING_ID_IPRODUCT: index = source.product; break;
    case HID_STRING_ID_ISERIALNUMBER: index = source.serial; break;
    default: return STATUS_INVALID_PARAMETER;
    }
    if (index == 0) return STATUS_NOT_FOUND;
    WDF_REQUEST_SEND_OPTIONS options;
    WDF_REQUEST_SEND_OPTIONS_INIT(&options, WDF_REQUEST_SEND_OPTION_TIMEOUT);
    WDF_REQUEST_SEND_OPTIONS_SET_TIMEOUT(&options, WDF_REL_TIMEOUT_IN_MS(TimeoutMilliseconds));
    USHORT got = static_cast<USHORT>(characters - 1);
    const auto status = WdfUsbTargetDeviceQueryString(source.usb, WDF_NO_HANDLE, &options, reinterpret_cast<PUSHORT>(text), &got, index, 0x0409);
    if (NT_SUCCESS(status)) text[got < characters ? got : characters - 1] = 0;
    return status;
}

} // namespace openx56
