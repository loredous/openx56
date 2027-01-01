// Checks the test driver from outside: sends it a mapping table and pretend X56 reports, and compares what Windows receives.
// Run it in the virtual machine, after installing the test driver. The keys it causes are caught, so they don't reach other programs.
#include <windows.h>
#define DIRECTINPUT_VERSION 0x0800
#include <dinput.h>
#include <cfgmgr32.h>
#include <hidsdi.h>
#include <cstdio>
#include <mutex>
#include <string>
#include <vector>
#include "../../src/OpenX56.Driver/Reports.h"
using namespace openx56;

static int failures = 0;
static std::mutex gate;
static std::string seen; // Keys and mouse buttons as Windows reports them, such as "+A -A"

static void Note(bool down, const std::string& name) {
    std::lock_guard<std::mutex> lock(gate);
    seen += (seen.empty() ? "" : " ") + std::string(down ? "+" : "-") + name;
}
static std::string TakeSeen() {
    std::lock_guard<std::mutex> lock(gate);
    return std::exchange(seen, {});
}
static LRESULT CALLBACK OnKey(int code, WPARAM w, LPARAM l) {
    if (code < 0) return CallNextHookEx(nullptr, code, w, l);
    const auto& k = *reinterpret_cast<KBDLLHOOKSTRUCT*>(l);
    char name[32];
    std::snprintf(name, sizeof name, "%02X", k.vkCode);
    Note(!(k.flags & LLKHF_UP), name);
    return 1;
}
static LRESULT CALLBACK OnMouse(int code, WPARAM w, LPARAM l) {
    if (code < 0 || w == WM_MOUSEMOVE || w == WM_MOUSEWHEEL) return CallNextHookEx(nullptr, code, w, l);
    Note(w == WM_LBUTTONDOWN || w == WM_RBUTTONDOWN || w == WM_MBUTTONDOWN || w == WM_XBUTTONDOWN, w == WM_XBUTTONDOWN || w == WM_XBUTTONUP ? "MouseX" : "Mouse");
    return 1;
}
static DWORD WINAPI Watch(void* ready) {
    const auto k = SetWindowsHookExW(WH_KEYBOARD_LL, OnKey, GetModuleHandleW(nullptr), 0);
    const auto m = SetWindowsHookExW(WH_MOUSE_LL, OnMouse, GetModuleHandleW(nullptr), 0);
    SetEvent(ready);
    MSG message;
    while (k && m && GetMessageW(&message, nullptr, 0, 0) > 0) {}
    return 0;
}

struct Half {
    HANDLE control = INVALID_HANDLE_VALUE, joystick = INVALID_HANDLE_VALUE;
    size_t reportSize = 0;
};

static void Find(Half (&halves)[2]) {
    GUID hid;
    HidD_GetHidGuid(&hid);
    ULONG length = 0;
    if (CM_Get_Device_Interface_List_SizeW(&length, &hid, nullptr, CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != CR_SUCCESS) return;
    std::vector<wchar_t> paths(length);
    if (CM_Get_Device_Interface_ListW(&hid, nullptr, paths.data(), length, CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != CR_SUCCESS) return;
    for (auto p = paths.data(); *p; p += wcslen(p) + 1) {
        const auto h = CreateFileW(p, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr);
        if (h == INVALID_HANDLE_VALUE) continue;
        wchar_t maker[64] = {}, product[64] = {};
        PHIDP_PREPARSED_DATA data;
        HIDP_CAPS caps = {};
        if (HidD_GetManufacturerString(h, maker, sizeof maker) && !wcscmp(maker, L"OpenX56") && HidD_GetProductString(h, product, sizeof product) && HidD_GetPreparsedData(h, &data)) {
            HidP_GetCaps(data, &caps);
            HidD_FreePreparsedData(data);
            const int unit = wcsstr(product, L"throttle") ? 1 : 0;
            std::printf("%ls: usage %04X:%04X, input %u, feature %u bytes, %u button and %u value groups\n", product, caps.UsagePage, caps.Usage,
                caps.InputReportByteLength, caps.FeatureReportByteLength, caps.NumberInputButtonCaps, caps.NumberInputValueCaps);
            if (caps.UsagePage == 1 && caps.Usage == 4) { halves[unit].control = halves[unit].joystick = h; halves[unit].reportSize = caps.InputReportByteLength; continue; }
        }
        CloseHandle(h);
    }
}

static bool SendTable(HANDLE h, const std::vector<TableEntry>& entries) {
    std::vector<uint8_t> r(TableReportSize);
    const TableHeader header{TableHeader::ExpectedMagic, TableHeader::ExpectedVersion, static_cast<uint16_t>(entries.size())};
    const size_t size = sizeof header + entries.size() * sizeof(TableEntry);
    r[0] = TableReport; r[1] = static_cast<uint8_t>(size); r[2] = static_cast<uint8_t>(size >> 8);
    memcpy(&r[3], &header, sizeof header);
    if (!entries.empty()) memcpy(&r[3 + sizeof header], entries.data(), entries.size() * sizeof(TableEntry));
    return HidD_SetFeature(h, r.data(), static_cast<ULONG>(r.size())) != 0;
}

// Sends a pretend report with these buttons (or a hat position), and returns the joystick report that Windows got.
static std::vector<uint8_t> Press(const Half& half, bool isThrottle, std::initializer_list<int> buttons, int hat = 0) {
    uint8_t r[PretendReportSize] = {PretendReport};
    const auto set = [&r](int bit) { r[1 + bit / 8] |= static_cast<uint8_t>(1 << (bit % 8)); };
    static uint8_t counter = 0; // Changes an axis, so that there's always a new report to wait for
    r[1] = ++counter;
    for (int b : buttons) set((isThrottle ? 20 : 48) + b);
    for (int i = 0; i < 4; i++) if (hat >> i & 1) set(44 + i);
    std::vector<uint8_t> got(half.reportSize);
    OVERLAPPED o = {};
    o.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    DWORD n = 0;
    HidD_FlushQueue(half.joystick);
    ReadFile(half.joystick, got.data(), static_cast<DWORD>(got.size()), nullptr, &o);
    const bool sent = HidD_SetFeature(half.control, r, sizeof r) != 0;
    if (!sent) std::printf("  couldn't send a report: error %lu\n", GetLastError());
    if (!sent || WaitForSingleObject(o.hEvent, 1000) != WAIT_OBJECT_0) { CancelIoEx(half.joystick, &o); GetOverlappedResult(half.joystick, &o, &n, TRUE); got.clear(); }
    else if (!GetOverlappedResult(half.joystick, &o, &n, FALSE)) got.clear();
    CloseHandle(o.hEvent);
    Sleep(120); // Longer than a tap, and shorter than the delay before a held key repeats
    return got;
}

// Sends a trigger press that's hidden from games, and checks that the app's own report still has it.
static bool AppSeesHiddenTrigger(const Half& stick) {
    const auto r = Press(stick, false, {0});
    constexpr size_t size = UsbReportSize(Unit::Stick);
    return r.size() == 1 + 2 * size && r[0] == JoystickReport && (r[1 + 6] & 1) == 0 && (r[1 + size + 6] & 1) != 0;
}

// What a game that uses DirectInput finds.
struct Game {
    IDirectInput8W* input = nullptr;
    IDirectInputDevice8W* devices[2] = {};
    int entries[2] = {}; // Joysticks and other devices, but not keyboards and mice

    static BOOL CALLBACK OnDevice(const DIDEVICEINSTANCEW* d, void* context) {
        auto& game = *static_cast<Game*>(context);
        const auto type = GET_DIDEVICE_TYPE(d->dwDevType);
        if (LOWORD(d->guidProduct.Data1) != 0x0738 || type == DI8DEVTYPE_KEYBOARD || type == DI8DEVTYPE_MOUSE) return DIENUM_CONTINUE;
        const int unit = HIWORD(d->guidProduct.Data1) == 0xA221 ? 1 : 0;
        game.entries[unit]++;
        if (type != DI8DEVTYPE_DEVICE && game.devices[unit] == nullptr) (void)game.input->CreateDevice(d->guidInstance, &game.devices[unit], nullptr);
        return DIENUM_CONTINUE;
    }
    Game() {
        if (FAILED(DirectInput8Create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8W, reinterpret_cast<void**>(&input), nullptr))) return;
        input->EnumDevices(DI8DEVCLASS_ALL, OnDevice, this, DIEDFL_ATTACHEDONLY);
        const auto window = CreateWindowExW(0, L"STATIC", L"", WS_OVERLAPPED, 0, 0, 1, 1, nullptr, nullptr, nullptr, nullptr);
        for (auto d : devices) {
            if (d == nullptr) continue;
            d->SetDataFormat(&c_dfDIJoystick2);
            d->SetCooperativeLevel(window, DISCL_BACKGROUND | DISCL_NONEXCLUSIVE);
            d->Acquire();
        }
    }
    std::string Describe(int unit) const {
        DIDEVCAPS caps = {sizeof caps};
        if (devices[unit] == nullptr || FAILED(devices[unit]->GetCapabilities(&caps))) return "no joystick, " + std::to_string(entries[unit]) + " entries";
        return std::to_string(entries[unit]) + " entry, " + std::to_string(caps.dwAxes) + " axes, " + std::to_string(caps.dwButtons) + " buttons, " + std::to_string(caps.dwPOVs) + " hats";
    }
    // The buttons that are on, such as "4 33", or why they can't be read
    std::string Buttons(int unit) const {
        DIJOYSTATE2 state = {};
        if (devices[unit] == nullptr) return "no joystick";
        devices[unit]->Poll();
        if (const auto result = devices[unit]->GetDeviceState(sizeof state, &state); FAILED(result)) return "error " + std::to_string(result);
        std::string on;
        for (int i = 0; i < 128; i++) if (state.rgbButtons[i] & 0x80) on += (on.empty() ? "" : " ") + std::to_string(i);
        return on;
    }
};

// How many entries the driver says it's using, or -1.
static int EntriesInUse(HANDLE h) {
    std::vector<uint8_t> r(TableReportSize);
    r[0] = StatusReport;
    if (!HidD_GetFeature(h, r.data(), static_cast<ULONG>(r.size())) || r[1] != TableHeader::ExpectedVersion || r[2] != 0) return -1;
    return r[3] | r[4] << 8;
}

static void Check(const char* what, bool ok, const std::string& detail = {}) {
    if (!ok) failures++;
    std::printf("%s  %s%s%s\n", ok ? "PASS" : "FAIL", what, detail.empty() ? "" : ": ", detail.c_str());
}
static void CheckText(const char* what, const std::string& got, const std::string& want) {
    Check(what, got == want, got == want ? got : "expected [" + want + "], got [" + got + "]");
}
static void CheckKeys(const char* what, const std::string& want) {
    CheckText(what, TakeSeen(), want);
}
static bool ButtonIsOn(const std::vector<uint8_t>& report, bool isThrottle, int button) {
    const int bit = (isThrottle ? 20 : 48) + button;
    return !report.empty() && (report[1 + bit / 8] >> (bit % 8) & 1);
}

int main() {
    Half halves[2];
    Find(halves);
    for (int i = 0; i < 2; i++)
        if (halves[i].control == INVALID_HANDLE_VALUE || halves[i].joystick == INVALID_HANDLE_VALUE) {
            std::printf("FAIL  The pretend %s wasn't found\n", i ? "throttle" : "stick");
            return 2;
        }
    auto& stick = halves[0];
    auto& throttle = halves[1];
    const auto ready = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    CloseHandle(CreateThread(nullptr, 0, Watch, ready, 0, nullptr));
    WaitForSingleObject(ready, 3000);

    constexpr uint8_t A = 0x04, B = 0x05, F = 0x09, Ctrl = 0xE0, Back = 0xF4;
    const Game game;
    CheckText("DirectInput finds the stick", game.Describe(0), "1 entry, 5 axes, 17 buttons, 1 hats");
    CheckText("DirectInput finds the throttle", game.Describe(1), "1 entry, 8 axes, 36 buttons, 0 hats");
    Check("The driver starts with no table", EntriesInUse(stick.control) == 0);
    Check("Send a table", SendTable(stick.control, {
        {0, 0, 0, 0, {A}}, {0, 0, 1, 0, {Ctrl, F}}, {0, 0, 2, 0, {Back}}, {0, 0, PovUp, 0, {B}}, {0, 1, 5, 1, {B}}, {1, 0, 0, 0, {B}}}));
    Check("Refuse a bad table", !SendTable(stick.control, {{0, 0, 40, 0, {A}}}));
    Check("Both halves report the table", EntriesInUse(stick.control) == 6 && EntriesInUse(throttle.control) == 6);
    Press(stick, false, {});
    Press(throttle, true, {33});
    CheckKeys("Nothing pressed at first", "");

    auto r = Press(stick, false, {0, 4});
    CheckKeys("Trigger presses A", "+41");
    Check("Games don't see the mapped trigger", !r.empty() && !ButtonIsOn(r, false, 0));
    Check("Games still see button D", ButtonIsOn(r, false, 4));
    CheckText("A DirectInput game sees only button D", game.Buttons(0), "4");
    Press(stick, false, {}); CheckKeys("A is let go", "-41");
    Check("The app sees the mapped trigger", AppSeesHiddenTrigger(stick)); Press(stick, false, {}); TakeSeen();
    Press(stick, false, {1}); CheckKeys("Button A presses Ctrl and F", "+A2 +46");
    Press(stick, false, {}); TakeSeen();
    Press(stick, false, {2}); Press(stick, false, {}); CheckKeys("Button B presses the mouse's back button", "+MouseX -MouseX");
    Press(stick, false, {}, 1); Press(stick, false, {}); CheckKeys("POV up presses B", "+42 -42");
    Press(throttle, true, {33, 5}); CheckKeys("SW1 taps B", "+42 -42");
    CheckText("A DirectInput game sees only the Mode switch", game.Buttons(1), "33");
    Press(throttle, true, {33}); CheckKeys("Nothing more when SW1 goes off", "");
    Press(stick, false, {0}); TakeSeen();
    Press(throttle, true, {34}); CheckKeys("Changing the Mode switch lets go of the stick's key", "-41");
    Press(stick, false, {}); Press(stick, false, {0}); CheckKeys("The trigger presses B in M2", "+42");
    Check("Turn mapping off", SendTable(throttle.control, {})); Sleep(100); CheckKeys("B is let go", "-42");
    Press(stick, false, {}); r = Press(stick, false, {0});
    Check("Games see the trigger again", ButtonIsOn(r, false, 0)); CheckKeys("The trigger presses nothing", "");
    CheckText("A DirectInput game sees the trigger again", game.Buttons(0), "0");
    Press(stick, false, {}); Press(throttle, true, {33});
    std::printf("\n%s\n", failures ? "SOMETHING FAILED" : "EVERYTHING PASSED");
    return failures != 0;
}
