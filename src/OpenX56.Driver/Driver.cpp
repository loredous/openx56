// A user-mode HID driver: Windows' own HID driver sits above it and asks it for reports. It gives Windows the X56's joystick, plus a
// keyboard and a mouse that press what the X56's controls are mapped to. Source.h says where the X56's own reports come from.
#include "Source.h"
#include "ThrottleRepair.h"
#include <cwchar>

using namespace openx56;

namespace {

constexpr size_t MaxInputReport = MaxJoystickReport, QueueLength = 64;

struct Device {
    WDFQUEUE reads; // Windows' waiting requests for the next report
    WDFTIMER timer;
    Source source;
    KeySet sentKeys;
    uint8_t joystick[MaxJoystickReport];
    size_t joystickSize; // 0 until the first report
    struct { uint8_t data[MaxInputReport]; size_t size; } waiting[QueueLength];
    size_t first, count;
};
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(Device, GetDevice)

// The stick and throttle share one process, so that the throttle's Mode switch can change what the stick does.
CRITICAL_SECTION gate;
Mapper mapper;
ThrottleRepair repair;
Device* attached[UnitCount];

class Lock {
public:
    Lock() { EnterCriticalSection(&gate); }
    ~Lock() { LeaveCriticalSection(&gate); }
    Lock(const Lock&) = delete;
    Lock& operator=(const Lock&) = delete;
};

// Everything from here through Publish needs the lock. It's also held while completing requests, to keep the reports in order.
void Pump(Device& device) {
    WDFREQUEST request;
    while (device.count > 0 && NT_SUCCESS(WdfIoQueueRetrieveNextRequest(device.reads, &request))) {
        const auto report = device.waiting[device.first];
        device.first = (device.first + 1) % QueueLength;
        device.count--;
        WDFMEMORY memory;
        auto status = WdfRequestRetrieveOutputMemory(request, &memory);
        if (NT_SUCCESS(status)) status = WdfMemoryCopyFromBuffer(memory, 0, const_cast<uint8_t*>(report.data), report.size);
        WdfRequestCompleteWithInformation(request, status, NT_SUCCESS(status) ? report.size : 0);
    }
}

void Queue(Device& device, const uint8_t* report, size_t size) {
    auto& slot = device.waiting[(device.first + device.count) % QueueLength];
    memcpy(slot.data, report, size);
    slot.size = size;
    device.count++;
}

void QueueKeys(Device& device) {
    uint8_t keyboard[KeyboardReportSize], mouse[MouseReportSize];
    BuildKeyboardReport(device.sentKeys, keyboard);
    BuildMouseReport(device.sentKeys, mouse);
    Queue(device, keyboard, sizeof keyboard);
    Queue(device, mouse, sizeof mouse);
}

// If Windows stops asking for reports, only the latest state is worth keeping.
void MakeRoom(Device& device) {
    if (device.count + 3 <= QueueLength) return;
    device.count = 0;
    if (device.joystickSize > 0) Queue(device, device.joystick, device.joystickSize);
    QueueKeys(device);
}

void PublishAll() {
    const auto now = GetTickCount64();
    auto next = mapper.NextChange(now);
    if (repair.Deadline() < next) next = repair.Deadline();
    if (next <= now) next = now + 1;
    for (size_t i = 0; i < UnitCount; i++) {
        if (attached[i] == nullptr) continue;
        auto& device = *attached[i];
        const auto keys = mapper.Keys(device.source.unit, now);
        if (keys != device.sentKeys) {
            MakeRoom(device);
            device.sentKeys = keys;
            QueueKeys(device);
        }
        if (next != Never) WdfTimerStart(device.timer, WDF_REL_TIMEOUT_IN_MS(next - now));
        Pump(device);
    }
}

// Takes a report as the X56 would send it.
void Publish(Device& device, const uint8_t* data, size_t size) {
    uint8_t report[MaxJoystickReport] = {JoystickReport};
    const size_t reportSize = 1 + 2 * size;
    memcpy(report + 1, data, size);
    memcpy(report + 1 + size, data, size);
    mapper.Update(device.source.unit, report + 1, size, GetTickCount64());
    if (device.joystickSize != reportSize || memcmp(device.joystick, report, reportSize) != 0) {
        MakeRoom(device);
        memcpy(device.joystick, report, reportSize);
        device.joystickSize = reportSize;
        Queue(device, report, reportSize);
    }
    PublishAll();
}

NTSTATUS SetFeature([[maybe_unused]] WDFDEVICE handle, WDFREQUEST request) {
    void* buffer;
    size_t size;
    const auto status = WdfRequestRetrieveInputBuffer(request, 1, &buffer, &size);
    if (!NT_SUCCESS(status)) return status;
    const auto data = static_cast<const uint8_t*>(buffer);
    if (data[0] == TableReport && size >= 3) {
        const size_t tableSize = data[1] | data[2] << 8;
        if (tableSize > size - 3) return STATUS_INVALID_PARAMETER;
        Lock lock;
        if (!mapper.Load(data + 3, tableSize)) return STATUS_INVALID_PARAMETER;
        PublishAll();
        return STATUS_SUCCESS;
    }
#ifdef OPENX56_PRETEND
    const size_t reportSize = UsbReportSize(GetDevice(handle)->source.unit);
    if (data[0] == PretendReport && size >= 1 + reportSize) {
        Receive(handle, data + 1, reportSize);
        return STATUS_SUCCESS;
    }
#endif
    return STATUS_INVALID_PARAMETER;
}

NTSTATUS Reply(WDFREQUEST request, const void* data, size_t size) {
    WDFMEMORY memory;
    auto status = WdfRequestRetrieveOutputMemory(request, &memory);
    if (NT_SUCCESS(status)) status = WdfMemoryCopyFromBuffer(memory, 0, const_cast<void*>(data), size);
    if (NT_SUCCESS(status)) WdfRequestSetInformation(request, size);
    return status;
}

NTSTATUS GetFeature(WDFREQUEST request) {
    void* id;
    const auto status = WdfRequestRetrieveInputBuffer(request, 1, &id, nullptr);
    if (!NT_SUCCESS(status)) return status;
    if (*static_cast<const uint8_t*>(id) != StatusReport) return STATUS_INVALID_PARAMETER;
    uint8_t report[StatusReportSize];
    {
        Lock lock;
        BuildStatusReport(mapper.EntryCount(), report);
    }
    return Reply(request, report, sizeof report);
}

NTSTATUS ReplyWithString(Device& device, WDFREQUEST request) {
    void* buffer;
    auto status = WdfRequestRetrieveInputBuffer(request, sizeof(ULONG), &buffer, nullptr);
    if (!NT_SUCCESS(status)) return status;
    wchar_t text[127] = {}; // As long as a USB string can be, with its end
    status = ReadString(device.source, *static_cast<const ULONG*>(buffer) & 0xFFFF, text, ARRAYSIZE(text));
    return NT_SUCCESS(status) ? Reply(request, text, (wcslen(text) + 1) * sizeof(wchar_t)) : status;
}

EVT_WDF_IO_QUEUE_IO_DEVICE_CONTROL OnRequest;
void OnRequest(WDFQUEUE queue, WDFREQUEST request, size_t, size_t, ULONG code) {
    const auto handle = WdfIoQueueGetDevice(queue);
    auto& device = *GetDevice(handle);
    NTSTATUS status;
    switch (code) {
    case IOCTL_HID_READ_REPORT: {
        Lock lock;
        status = WdfRequestForwardToIoQueue(request, device.reads);
        if (NT_SUCCESS(status)) {
            Pump(device);
            return;
        }
        break;
    }
    case IOCTL_HID_GET_DEVICE_DESCRIPTOR: {
        HID_DESCRIPTOR hid = {sizeof hid, HID_HID_DESCRIPTOR_TYPE, 0x0100, 0, 1, {{HID_REPORT_DESCRIPTOR_TYPE, static_cast<USHORT>(device.source.descriptorSize)}}};
        status = Reply(request, &hid, sizeof hid);
        break;
    }
    case IOCTL_HID_GET_REPORT_DESCRIPTOR:
        status = Reply(request, device.source.descriptor, device.source.descriptorSize);
        break;
    case IOCTL_HID_GET_DEVICE_ATTRIBUTES:
        status = Reply(request, &device.source.attributes, sizeof device.source.attributes);
        break;
    case IOCTL_HID_GET_STRING:
        status = ReplyWithString(device, request);
        break;
    case IOCTL_UMDF_HID_SET_FEATURE:
        status = SetFeature(handle, request);
        break;
    case IOCTL_UMDF_HID_GET_FEATURE:
        status = GetFeature(request);
        break;
    default:
        status = STATUS_NOT_IMPLEMENTED;
        break;
    }
    WdfRequestComplete(request, status);
}

EVT_WDF_TIMER OnTimer;
void OnTimer(WDFTIMER) {
    Lock lock;
    uint8_t report[ThrottleRepair::Size];
    const auto throttle = attached[static_cast<size_t>(Unit::Throttle)];
    if (throttle != nullptr && repair.Expire(report, GetTickCount64())) Publish(*throttle, report, sizeof report);
    else PublishAll();
}

EVT_WDF_DEVICE_PREPARE_HARDWARE OnPrepare;
NTSTATUS OnPrepare(WDFDEVICE handle, WDFCMRESLIST, WDFCMRESLIST) {
    auto& device = *GetDevice(handle);
    const auto status = PrepareSource(handle, device.source);
    if (!NT_SUCCESS(status)) return status;
    Lock lock;
    auto& place = attached[static_cast<size_t>(device.source.unit)];
    if (place != nullptr) return STATUS_DEVICE_ALREADY_ATTACHED; // Only one X56 at a time
    place = &device;
    return STATUS_SUCCESS;
}

EVT_WDF_DEVICE_RELEASE_HARDWARE OnRelease;
NTSTATUS OnRelease(WDFDEVICE handle, WDFCMRESLIST) {
    auto& device = *GetDevice(handle);
    Lock lock;
    auto& place = attached[static_cast<size_t>(device.source.unit)];
    if (place == &device) place = nullptr;
    return STATUS_SUCCESS;
}

EVT_WDF_DEVICE_D0_ENTRY OnPowerUp;
NTSTATUS OnPowerUp(WDFDEVICE handle, WDF_POWER_DEVICE_STATE) { return StartSource(handle, GetDevice(handle)->source); }

// Unplugged, uninstalled or going to sleep. Nothing would say that a held button was let go, so let go of its keys here.
EVT_WDF_DEVICE_D0_EXIT OnPowerDown;
NTSTATUS OnPowerDown(WDFDEVICE handle, WDF_POWER_DEVICE_STATE) {
    auto& device = *GetDevice(handle);
    StopSource(device.source); // Waits for a report that's being handled, which needs the lock.
    Lost(handle);
    return STATUS_SUCCESS;
}

NTSTATUS FindUnit(WDFDEVICE handle, Unit& unit) {
    wchar_t ids[256] = {};
    ULONG size;
    const auto status = WdfDeviceQueryProperty(handle, DevicePropertyHardwareID, sizeof ids - 2 * sizeof(wchar_t), ids, &size);
    if (!NT_SUCCESS(status)) return status;
    // The first is the test driver's.
    unit = wcsstr(ids, L"Throttle") != nullptr || wcsstr(ids, L"PID_A221") != nullptr ? Unit::Throttle : Unit::Stick;
    return STATUS_SUCCESS;
}

EVT_WDF_DRIVER_DEVICE_ADD OnDeviceAdd;
NTSTATUS OnDeviceAdd(WDFDRIVER, PWDFDEVICE_INIT init) {
    WdfFdoInitSetFilter(init); // Windows' HID driver is the one in charge of the device.
    WDF_PNPPOWER_EVENT_CALLBACKS events;
    WDF_PNPPOWER_EVENT_CALLBACKS_INIT(&events);
    events.EvtDevicePrepareHardware = OnPrepare;
    events.EvtDeviceReleaseHardware = OnRelease;
    events.EvtDeviceD0Entry = OnPowerUp;
    events.EvtDeviceD0Exit = OnPowerDown;
    WdfDeviceInitSetPnpPowerEventCallbacks(init, &events);

    WDF_OBJECT_ATTRIBUTES attributes;
    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attributes, Device);
    WDFDEVICE handle;
    auto status = WdfDeviceCreate(&init, &attributes, &handle);
    if (!NT_SUCCESS(status)) return status;
    auto& device = *GetDevice(handle); // Starts as zeros
    status = FindUnit(handle, device.source.unit);
    if (!NT_SUCCESS(status)) return status;

    WDF_TIMER_CONFIG timer;
    WDF_TIMER_CONFIG_INIT(&timer, OnTimer);
    timer.AutomaticSerialization = FALSE;
    WDF_OBJECT_ATTRIBUTES_INIT(&attributes);
    attributes.ParentObject = handle;
    status = WdfTimerCreate(&timer, &attributes, &device.timer);
    if (!NT_SUCCESS(status)) return status;

    WDF_IO_QUEUE_CONFIG queue;
    WDF_IO_QUEUE_CONFIG_INIT(&queue, WdfIoQueueDispatchManual);
    queue.PowerManaged = WdfFalse;
    status = WdfIoQueueCreate(handle, &queue, WDF_NO_OBJECT_ATTRIBUTES, &device.reads);
    if (!NT_SUCCESS(status)) return status;

    WDF_IO_QUEUE_CONFIG_INIT_DEFAULT_QUEUE(&queue, WdfIoQueueDispatchParallel);
    queue.EvtIoDeviceControl = OnRequest;
    return WdfIoQueueCreate(handle, &queue, WDF_NO_OBJECT_ATTRIBUTES, WDF_NO_HANDLE);
}

EVT_WDF_DRIVER_UNLOAD OnUnload;
void OnUnload(WDFDRIVER) { DeleteCriticalSection(&gate); }

} // namespace

void openx56::Receive(WDFDEVICE handle, const uint8_t* data, size_t size) {
    auto& device = *GetDevice(handle);
    if (size != UsbReportSize(device.source.unit)) return;
    Lock lock;
    if (device.source.unit == Unit::Throttle) {
        static_assert(ThrottleRepair::Size == UsbReportSize(Unit::Throttle));
        uint8_t report[ThrottleRepair::Size];
        memcpy(report, data, size);
        repair.Update(report, GetTickCount64());
        Publish(device, report, size);
    }
    else Publish(device, data, size);
}

void openx56::Lost(WDFDEVICE handle) {
    auto& device = *GetDevice(handle);
    Lock lock;
    if (attached[static_cast<size_t>(device.source.unit)] != &device) return;
    if (device.source.unit == Unit::Throttle) repair.Reset();
    mapper.Disconnect(device.source.unit);
    PublishAll();
}

extern "C" DRIVER_INITIALIZE DriverEntry;
extern "C" NTSTATUS DriverEntry(PDRIVER_OBJECT driver, PUNICODE_STRING path) {
    InitializeCriticalSection(&gate);
    WDF_DRIVER_CONFIG config;
    WDF_DRIVER_CONFIG_INIT(&config, OnDeviceAdd);
    config.EvtDriverUnload = OnUnload;
    const auto status = WdfDriverCreate(driver, path, WDF_NO_OBJECT_ATTRIBUTES, &config, WDF_NO_HANDLE);
    if (!NT_SUCCESS(status)) DeleteCriticalSection(&gate);
    return status;
}
