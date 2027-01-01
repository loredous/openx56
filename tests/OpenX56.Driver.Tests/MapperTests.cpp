#include "../../src/OpenX56.Driver/PretendDescriptors.h"
#include "../../src/OpenX56.Driver/ReadLoop.h"
#include "../../src/OpenX56.Driver/Reports.h"
#include "../../src/OpenX56.Driver/ThrottleRepair.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <initializer_list>
#include <vector>
using namespace openx56;

static int failures = 0, checks = 0;
#define CHECK(x) do { checks++; if (!(x)) { failures++; std::printf("FAILED line %d: %s\n", __LINE__, #x); } } while (0)

constexpr uint8_t A = 0x04, B = 0x05, F = 0x09, Ctrl = 0xE0, MouseLeft = 0xF1;
using Bytes = std::vector<uint8_t>;

static TableEntry Entry(int mode, Unit unit, int control, std::initializer_list<uint8_t> keys, bool tap = false) {
    TableEntry e{static_cast<uint8_t>(mode), static_cast<uint8_t>(unit), static_cast<uint8_t>(control), static_cast<uint8_t>(tap), {}};
    size_t i = 0;
    for (auto k : keys) e.keys[i++] = k;
    return e;
}
static Bytes Table(std::initializer_list<TableEntry> entries) {
    TableHeader h{TableHeader::ExpectedMagic, TableHeader::ExpectedVersion, static_cast<uint16_t>(entries.size())};
    Bytes b(sizeof h + entries.size() * sizeof(TableEntry));
    std::memcpy(b.data(), &h, sizeof h);
    size_t at = sizeof h;
    for (auto& e : entries) { std::memcpy(&b[at], &e, sizeof e); at += sizeof e; }
    return b;
}
static bool Load(Mapper& m, const Bytes& b) { return m.Load(b.data(), b.size()); }
static void Set(Bytes& r, int bit) { r[bit / 8] |= static_cast<uint8_t>(1 << (bit % 8)); }
static bool Get(const Bytes& r, int bit) { return (r[bit / 8] >> (bit % 8) & 1) != 0; }
static Bytes Stick(std::initializer_list<int> buttons, int hat = 0) {
    Bytes r(11);
    r[0] = 0x34; r[1] = 0x82; r[9] = 0x7F; // Axes, which must never change
    for (int i = 0; i < 4; i++) if (hat >> i & 1) Set(r, 44 + i);
    for (int b : buttons) Set(r, 48 + b);
    return r;
}
static Bytes Throttle(int mode, std::initializer_list<int> buttons = {}) {
    Bytes r(13);
    if (mode >= 0) Set(r, 20 + 33 + mode);
    for (int b : buttons) Set(r, 20 + b);
    return r;
}
static Bytes Repair(ThrottleRepair& r, const Bytes& in, uint64_t now) {
    uint8_t report[ThrottleRepair::Size];
    std::memcpy(report, in.data(), sizeof report);
    r.Update(report, now);
    return Bytes(report, report + sizeof report);
}
static Bytes Send(Mapper& m, Unit u, Bytes r, uint64_t now = 1000) { CHECK(m.Update(u, r.data(), r.size(), now)); return r; }
static bool Is(const Mapper& m, Unit u, std::initializer_list<uint8_t> keys, uint64_t now = 1000) {
    KeySet want;
    for (auto k : keys) want.Add(k);
    return m.Keys(u, now) == want;
}

// A USB connection that gives these results in turn, then is told to stop while it waits for a report.
struct FakeUsb {
    std::vector<bool> results;
    size_t reads = 0;
    int resets = 0, lost = 0;
    unsigned waited = 0;
    bool stopInDelay = false, isStopping = false;
    bool Read() {
        if (reads < results.size()) return results[reads++];
        isStopping = true;
        return false;
    }
    void Reset() { resets++; }
    void Lost() { lost++; }
    bool Wait(unsigned milliseconds) {
        waited += milliseconds;
        if (milliseconds > 0 && stopInDelay) isStopping = true;
        return isStopping;
    }
};

int main() {
    const auto S = Unit::Stick, T = Unit::Throttle;
    { // One failed read among many, as recorded from a real throttle, doesn't end the reading.
        FakeUsb usb;
        usb.results.assign(25023, true); usb.results.push_back(false); usb.results.insert(usb.results.end(), 1000, true);
        ReadUntilStopped(usb);
        CHECK(usb.reads == 26024); CHECK(usb.resets == 1); CHECK(usb.lost == 0); CHECK(usb.waited <= 2);
    }
    { // A long failure lets go of the keys once, slows down, and still recovers. So does the next one.
        FakeUsb usb;
        for (int i = 0; i < 2; i++) { usb.results.insert(usb.results.end(), 200, false); usb.results.push_back(true); }
        ReadUntilStopped(usb);
        CHECK(usb.reads == 402); CHECK(usb.resets == 400); CHECK(usb.lost == 2); CHECK(usb.waited > 2 * 190 * LongestRetryDelay);
    }
    { // Failures that come and go never count as a long one.
        FakeUsb usb;
        for (int i = 0; i < 100; i++) { usb.results.push_back(false); usb.results.push_back(true); }
        ReadUntilStopped(usb); CHECK(usb.reads == 200); CHECK(usb.lost == 0);
    }
    { // Stops at once, even between tries.
        FakeUsb usb;
        usb.results.assign(5, false); usb.stopInDelay = true;
        ReadUntilStopped(usb); CHECK(usb.reads == 1); CHECK(usb.resets == 0);
        FakeUsb before;
        before.isStopping = true; ReadUntilStopped(before); CHECK(before.reads == 0);
    }
    CHECK(RetryDelay(1) == 1); CHECK(RetryDelay(9) == 256); CHECK(RetryDelay(10) == 500); CHECK(RetryDelay(4000000000u) == 500);
    { // Without a table, nothing changes.
        Mapper m;
        auto r = Stick({0, 3, 16}, 2);
        CHECK(Send(m, S, r) == r); CHECK(Is(m, S, {}));
    }
    { // Hold, a combination, and hiding the button but nothing else.
        Mapper m;
        CHECK(Load(m, Table({Entry(0, S, 0, {A}), Entry(0, S, 1, {Ctrl, F})})));
        Send(m, S, Stick({}));
        auto r = Send(m, S, Stick({0, 2}));
        CHECK(r == Stick({2})); CHECK(Is(m, S, {A})); CHECK(Is(m, S, {A}, 999999));
        Send(m, S, Stick({0, 1})); CHECK(Is(m, S, {A, Ctrl, F}));
        Send(m, S, Stick({1})); CHECK(Is(m, S, {Ctrl, F}));
        Send(m, S, Stick({})); CHECK(Is(m, S, {}));
    }
    { // A key shared by two controls goes up when the last one lets go.
        Mapper m;
        Load(m, Table({Entry(0, S, 0, {A}), Entry(0, S, 1, {A, MouseLeft})}));
        Send(m, S, Stick({})); Send(m, S, Stick({0, 1})); Send(m, S, Stick({0})); CHECK(Is(m, S, {A}));
        Send(m, S, Stick({})); CHECK(Is(m, S, {}));
    }
    { // A tap ends by itself, even if the control stays on.
        Mapper m;
        Load(m, Table({Entry(0, T, 5, {B}, true)}));
        Send(m, T, Throttle(0)); Send(m, T, Throttle(0, {5}), 1000);
        CHECK(Is(m, T, {B}, 1049)); CHECK(m.NextChange(1000) == 1050); CHECK(Is(m, T, {}, 1050)); CHECK(m.NextChange(1050) == Never);
        auto r = Send(m, T, Throttle(0, {5}), 2000); CHECK(r == Throttle(0)); CHECK(Is(m, T, {}, 2000));
        Send(m, T, Throttle(0), 2100); Send(m, T, Throttle(0, {5}), 2200); Send(m, T, Throttle(0), 2210); CHECK(Is(m, T, {B}, 2220));
    }
    { // Switches that are already on press nothing, but are hidden.
        Mapper m;
        Load(m, Table({Entry(0, T, 5, {B})}));
        CHECK(Send(m, T, Throttle(0, {5})) == Throttle(0)); CHECK(Is(m, T, {}));
        Send(m, T, Throttle(0)); Send(m, T, Throttle(0, {5})); CHECK(Is(m, T, {B}));
        m.Disconnect(T); CHECK(Is(m, T, {}));
        Send(m, T, Throttle(0, {5})); CHECK(Is(m, T, {}));
    }
    { // The Mode switch on the throttle changes what the stick presses.
        Mapper m;
        Load(m, Table({Entry(0, S, 0, {A}), Entry(1, S, 0, {B}), Entry(2, S, 0, {B})}));
        Send(m, S, Stick({})); Send(m, S, Stick({0})); CHECK(Is(m, S, {A})); // M1 until the throttle reports
        Send(m, T, Throttle(1)); CHECK(Is(m, S, {}));
        CHECK(Send(m, S, Stick({0})) == Stick({})); CHECK(Is(m, S, {}));
        Send(m, S, Stick({})); Send(m, S, Stick({0})); CHECK(Is(m, S, {B}));
        Send(m, T, Throttle(-1)); CHECK(Is(m, S, {B})); // Between positions
        Send(m, T, Throttle(2)); CHECK(Is(m, S, {B})); // The same profile, so it isn't let go
        m.Disconnect(T); Send(m, S, Stick({})); Send(m, S, Stick({0})); CHECK(Is(m, S, {B}));
        CHECK(Send(m, T, Throttle(1)) == Throttle(1)); // Games still see the switch
    }
    { // A held button doesn't appear or disappear when the profile changes.
        Mapper m;
        Load(m, Table({Entry(0, S, 0, {A}), Entry(1, S, 1, {B})}));
        Send(m, S, Stick({})); Send(m, S, Stick({0})); Send(m, T, Throttle(1));
        CHECK(Send(m, S, Stick({0})) == Stick({}));
        Send(m, S, Stick({})); CHECK(Send(m, S, Stick({0})) == Stick({0}));
        Send(m, T, Throttle(0)); CHECK(Send(m, S, Stick({0})) == Stick({0})); CHECK(Is(m, S, {}));
    }
    { // The POV hat: 1 is up, 2 up-right, 3 right, 8 up-left.
        Mapper m;
        Load(m, Table({Entry(0, S, PovUp, {A}), Entry(0, S, PovLeft, {B})}));
        Send(m, S, Stick({}));
        CHECK(Send(m, S, Stick({}, 1)) == Stick({})); CHECK(Is(m, S, {A}));
        CHECK(Send(m, S, Stick({}, 2)) == Stick({}, 3)); CHECK(Is(m, S, {A}));
        CHECK(Send(m, S, Stick({}, 8)) == Stick({})); CHECK(Is(m, S, {A, B}));
        CHECK(Send(m, S, Stick({}, 5)) == Stick({}, 5)); CHECK(Is(m, S, {}));
        CHECK(Send(m, S, Stick({}, 15)) == Stick({}, 15));
    }
    { // Every mappable control is found, and hides only itself.
        for (int u = 0; u < 2; u++) for (int c = 0; c < (u ? 33 : 14); c++) {
            Mapper m;
            CHECK(Load(m, Table({Entry(0, static_cast<Unit>(u), c, {A})})));
            const auto none = u ? Throttle(0) : Stick({}); auto r = none;
            Set(r, (u ? 20 : 48) + c); CHECK(Get(r, (u ? 20 : 48) + c));
            Send(m, static_cast<Unit>(u), none); CHECK(Send(m, static_cast<Unit>(u), r) == none); CHECK(Is(m, static_cast<Unit>(u), {A}));
        }
    }
    { // A bad table is refused, and the one in use stays.
        Mapper m;
        const auto good = Table({Entry(0, S, 0, {A})});
        Load(m, good); Send(m, S, Stick({})); Send(m, S, Stick({0}));
        for (size_t n = 0; n < good.size(); n++) CHECK(!m.Load(good.data(), n));
        auto bad = good; bad.push_back(0); CHECK(!Load(m, bad));
        bad = good; bad[0]++; CHECK(!Load(m, bad));
        bad = good; bad[4] = 2; CHECK(!Load(m, bad));
        bad = good; bad[6] = 0xFF; bad[7] = 0xFF; CHECK(!Load(m, bad));
        CHECK(!Load(m, Table({Entry(3, S, 0, {A})}))); CHECK(!Load(m, Table({Entry(0, static_cast<Unit>(2), 0, {A})})));
        CHECK(!Load(m, Table({Entry(0, S, 14, {A})}))); CHECK(!Load(m, Table({Entry(0, T, 33, {A})}))); CHECK(!Load(m, Table({Entry(0, T, PovUp, {A})})));
        CHECK(!Load(m, Table({Entry(0, S, 200, {A})}))); CHECK(!Load(m, Table({Entry(0, S, 0, {})}))); CHECK(!Load(m, Table({Entry(0, S, 0, {A, 0, B})})));
        for (int k : {1, 3, 0x74, 0xDF, 0xE8, 0xF0, 0xF6, 0xFF}) CHECK(!Load(m, Table({Entry(0, S, 0, {static_cast<uint8_t>(k)})})));
        CHECK(!Load(m, Table({Entry(0, S, 0, {A}), Entry(0, S, 0, {B})}))); CHECK(!m.Load(nullptr, 0));
        CHECK(Is(m, S, {A}));
        CHECK(Load(m, Table({}))); CHECK(Is(m, S, {}));
        Send(m, S, Stick({})); CHECK(Send(m, S, Stick({0})) == Stick({0}));
    }
    { // The rotary beside the Mode switch isn't a button.
        Mapper m;
        Load(m, Table({Entry(0, S, 0, {A}), Entry(1, S, 0, {B})}));
        auto r = Throttle(0); r[7] = 0xFF;
        CHECK(Send(m, T, r) == r); Send(m, S, Stick({})); Send(m, S, Stick({0})); CHECK(Is(m, S, {A}));
    }
    { // Reports of another length are left alone.
        Mapper m;
        Load(m, Table({Entry(0, S, 0, {A})}));
        Bytes r(12, 0xFF); const auto before = r;
        CHECK(!m.Update(S, r.data(), r.size(), 0)); CHECK(r == before); CHECK(!m.Update(S, nullptr, 11, 0));
    }
    { // The pretend X56's descriptors describe reports of the right length, and gain a report ID.
        uint8_t out[512];
        const std::pair<Bytes, unsigned> halves[] = {{{std::begin(PretendStick), std::end(PretendStick)}, 11}, {{std::begin(PretendThrottle), std::end(PretendThrottle)}, 13}};
        for (const auto& [d, size] : halves) {
            unsigned bits = 0, reportSize = 0, reportCount = 0;
            for (size_t i = 0; i < d.size();) {
                const unsigned n = (d[i] & 3) == 3 ? 4 : d[i] & 3, tag = d[i] & 0xFC;
                if (tag == 0x74) reportSize = d[i + 1];
                if (tag == 0x94) reportCount = d[i + 1];
                if (tag == 0x80) bits += reportSize * reportCount;
                i += 1 + n;
            }
            CHECK(bits == size * 8);
            const auto n = BuildDescriptor(d.data(), d.size(), size, true, out, sizeof out);
            CHECK(n > d.size()); CHECK(out[4] == 0xA1 && out[6] == 0x85 && out[7] == JoystickReport && out[8] == d[6]); CHECK(out[n - 1] == 0xC0);
            // Only a joystick, a keyboard and a mouse. The joystick's report is the X56's twice, and only it has feature reports.
            Bytes collections; unsigned inputBits[4] = {}, id = 0, page = 0, usage = 0, depth = 0, bitSize = 0, count = 0;
            for (size_t i = 0; i < n;) {
                const unsigned length = (out[i] & 3) == 3 ? 4 : out[i] & 3, tag = out[i] & 0xFC;
                unsigned value = 0;
                for (unsigned k = 0; k < length; k++) value |= static_cast<unsigned>(out[i + 1 + k]) << (8 * k);
                if (tag == 0x04) page = value;
                if (tag == 0x08) usage = value;
                if (tag == 0x84) id = value;
                if (tag == 0x74) bitSize = value;
                if (tag == 0x94) count = value;
                if (tag == 0xA0 && depth++ == 0) { CHECK(page == 1); collections.push_back(static_cast<uint8_t>(usage)); }
                if (tag == 0xC0) depth--;
                if (tag == 0x80 && id < 4) inputBits[id] += bitSize * count;
                if (tag == 0xB0) CHECK(collections.size() == 1 && page == 0xFF56);
                i += 1 + length;
            }
            CHECK(depth == 0); CHECK((collections == Bytes{4, 6, 2}));
            CHECK(inputBits[JoystickReport] == 2 * size * 8 && inputBits[KeyboardReport] == (KeyboardReportSize - 1) * 8 && inputBits[MouseReport] == (MouseReportSize - 1) * 8);
            CHECK(BuildDescriptor(d.data(), d.size(), MaxUsbReport + 1, true, out, sizeof out) == 0);
            auto longer = d; longer.insert(longer.end(), {0x05, 0x01}); CHECK(BuildDescriptor(longer.data(), longer.size(), size, true, out, sizeof out) == 0);
            CHECK(BuildDescriptor(d.data(), d.size(), size, true, out, n) == n); CHECK(BuildDescriptor(d.data(), d.size(), size, true, out, n - 1) == 0);
            CHECK(BuildDescriptor(out, n, size, true, out, sizeof out) == 0); // It has report IDs already
            for (size_t cut = 0; cut < d.size(); cut++) CHECK(BuildDescriptor(d.data(), cut, size, true, out, sizeof out) == 0);
            auto twice = d; twice.insert(twice.end(), d.begin(), d.end()); CHECK(BuildDescriptor(twice.data(), twice.size(), size, true, out, sizeof out) == 0);
        }
    }
    { // Keys go in the right places.
        KeySet keys; keys.Add(A); keys.Add(0x73); keys.Add(0xE7); keys.Add(0xF5);
        uint8_t k[KeyboardReportSize], m[MouseReportSize];
        BuildKeyboardReport(keys, k); BuildMouseReport(keys, m);
        CHECK(k[0] == KeyboardReport && k[1] == 0x80 && k[2] == 1 && k[15] == 0x80 && k[8] == 0); CHECK(m[0] == MouseReport && m[1] == 0x10 && m[2] == 0 && m[3] == 0);
    }
    { // The descriptor's size is found for the right interface, and only in an intact USB configuration.
        const Bytes c = {9, 2, 77, 0, 3, 1, 0, 0x80, 50, 9, 4, 0, 0, 1, 3, 0, 0, 0, 9, 0x21, 0x11, 1, 0, 1, 0x22, 0x2C, 0x01, 7, 5, 0x81, 3, 64, 0, 1,
            9, 4, 1, 0, 1, 0xFF, 0, 0, 0, 7, 5, 4, 2, 64, 0, 0, 9, 4, 2, 0, 1, 3, 0, 0, 0, 9, 0x21, 0x11, 1, 0, 1, 0x22, 0x40, 0, 7, 5, 0x82, 3, 64, 0, 1};
        const auto size = [&c](size_t n, uint8_t number) { return FindReportDescriptorSize(c.data(), n, number); };
        CHECK(size(c.size(), 0) == 0x12C); CHECK(size(c.size(), 1) == 0); CHECK(size(c.size(), 2) == 0x40); CHECK(size(c.size(), 3) == 0);
        for (size_t cut = 0; cut < c.size(); cut++) CHECK(size(cut, 0) == (cut < 27 ? 0u : 0x12Cu));
        auto broken = c; broken[9] = 0; CHECK(FindReportDescriptorSize(broken.data(), broken.size(), 0) == 0);
    }
    { // The table that DriverTableTests.cs expects the app to build
        const Bytes table = {0x58, 0x35, 0x36, 0x4D, 1, 0, 4, 0, 0, 0, 0, 0, 0xE0, 0x09, 0, 0, 0, 0, 0, 0, 0, 0, 60, 1, 0x2C, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 5, 0, 0xF4, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0xE0, 0x09, 0, 0, 0, 0, 0, 0};
        Mapper m; uint8_t status[StatusReportSize];
        CHECK(m.EntryCount() == 0); CHECK(m.Load(table.data(), table.size())); CHECK(m.EntryCount() == 4);
        CHECK(!m.Load(table.data(), table.size() - 1)); CHECK(m.EntryCount() == 4); // A bad table changes nothing.
        BuildStatusReport(m.EntryCount(), status);
        CHECK(status[0] == StatusReport && status[1] == 1 && status[2] == 0 && status[3] == 4 && status[4] == 0);
        Send(m, S, Stick({})); Send(m, S, Stick({0})); CHECK(Is(m, S, {0xE0, 0x09}));
    }
    { // Two faults that a real throttle sent: three hat directions at once, and the mini-stick jumping. Only those bytes are put right.
        const Bytes hat[] = {{0xD6, 0x59, 7, 0, 0, 0, 0x20, 0x7F, 0x80, 0x80, 0x80, 0, 0}, {0xD3, 0x35, 7, 0, 0xCD, 0, 0x20, 0x7F, 0x80, 0x80, 0x80, 0, 0}, {0xC7, 0x1D, 7, 0, 0, 0, 0x20, 0x7F, 0x80, 0x80, 0x80, 0, 0}};
        const Bytes dial[] = {{0xFF, 0xFF, 15, 0, 0, 0, 0x20, 0x7F, 0x80, 0x80, 0x80, 0, 0}, {0xFF, 0xFF, 15, 0, 0, 0, 0x20, 0x7F, 0, 0x80, 0x80, 0, 0}};
        ThrottleRepair r;
        CHECK(Repair(r, hat[0], 1000) == hat[0]);
        auto fixed = hat[1]; fixed[4] = 0;
        CHECK(Repair(r, hat[1], 1008) == fixed); CHECK(Repair(r, hat[2], 1016) == hat[2]); CHECK(r.Deadline() == Never);
        r.Reset();
        CHECK(Repair(r, dial[0], 1000) == dial[0]); CHECK(Repair(r, dial[1], 1008) == dial[0]); CHECK(Repair(r, dial[0], 1016) == dial[0]);
    }
    { // Real presses. SW1 and SW2 are bits 1 and 2 of byte 3.
        uint8_t late[ThrottleRepair::Size];
        ThrottleRepair r;
        auto idle = Throttle(0), one = Throttle(0, {5}), two = Throttle(0, {5, 6});
        idle[0] = one[0] = two[0] = 0x80;
        Repair(r, idle, 1000);
        CHECK(Repair(r, one, 1100) == one); CHECK(Repair(r, idle, 1200) == idle); CHECK(Repair(r, two, 1300) == two); CHECK(r.Deadline() == Never); // Nothing like the lever
        // With the lever at the button's own value, a press could be a copy. It waits for the next report, or for a moment.
        idle[0] = one[0] = 2;
        r.Reset(); Repair(r, idle, 1000);
        CHECK(Repair(r, one, 1100) == idle); CHECK(Repair(r, one, 1108) == one); CHECK(r.Deadline() == Never);
        r.Reset(); Repair(r, idle, 1000);
        CHECK(Repair(r, one, 1100) == idle); CHECK(r.Deadline() == 1125);
        CHECK(!r.Expire(late, 1124)); CHECK(r.Expire(late, 1125)); CHECK(Bytes(late, late + sizeof late) == one); CHECK(r.Deadline() == Never); CHECK(!r.Expire(late, 2000));
        // Two at once, just like the lever, wait for longer. They still aren't lost.
        idle[0] = two[0] = 6;
        r.Reset(); Repair(r, idle, 1000);
        CHECK(Repair(r, two, 1100) == idle); CHECK(r.Deadline() == 1600); CHECK(r.Expire(late, 1600)); CHECK(Bytes(late, late + sizeof late) == two);
        // The Mode switch is a button here too, so a copy can't change the profile.
        auto mode = Throttle(0); mode[0] = 0xC5; auto copied = mode; copied[6] = 0xC4;
        r.Reset(); Repair(r, mode, 1000); CHECK(Repair(r, copied, 1008) == mode); CHECK(Repair(r, mode, 1016) == mode);
    }
    { // Both levers sweep up and down, with SW3 held for part of it. A copy goes into each byte in turn, and none is seen in the result.
        const auto at = [](int i) {
            const int step = i % 400, left = step < 200 ? step * 5 : (400 - step) * 5, right = 1000 - left;
            auto b = Throttle(0, {}); b[7] = 0x7F; b[8] = b[9] = b[10] = 0x80; b[11] = 0x7A; b[12] = 0x2D;
            if (i % 90 > 60) Set(b, 20 + 7);
            b[0] = static_cast<uint8_t>(left); b[1] = static_cast<uint8_t>(left >> 8 | (right & 63) << 2); b[2] = static_cast<uint8_t>(b[2] | right >> 6);
            return b;
        };
        const auto left = [](const Bytes& b) { return b[0] | (b[1] & 3) << 8; };
        const auto right = [](const Bytes& b) { return b[1] >> 2 | (b[2] & 15) << 6; };
        ThrottleRepair r;
        for (int i = 0; i < 4000; i++) {
            const auto truth = at(i), before = at(i > 0 ? i - 1 : 0);
            auto sent = truth;
            if (i > 2 && i % 10 == 5) sent[1 + i / 10 % 12] = static_cast<uint8_t>(left(truth) + (left(at(i + 1)) - left(truth)) / 2);
            const auto got = Repair(r, sent, 1000 + 8ull * i);
            for (size_t b = 3; b < 13; b++) CHECK(got[b] == truth[b] || got[b] == before[b]);
            CHECK((got[2] & 0xF0) == 0);
            CHECK(got[0] == truth[0]); CHECK(abs(left(got) - left(truth)) <= 10); CHECK(abs(right(got) - right(truth)) <= 24);
        }
    }
    std::printf("%d checks, %d failed\n", checks, failures);
    return failures != 0;
}
