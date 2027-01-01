#include "Mapper.h"
#include <cstring>

namespace openx56 {
namespace {

// The same positions as ReportLayout.cs, less the 8 bits of the report ID, which isn't sent over USB.
struct Layout {
    size_t size;
    unsigned firstButton, buttonCount;
    uint64_t mappable;
    bool hasHat;
};
constexpr unsigned HatOffset = 44;
constexpr uint64_t HatMask = 0xFull << PovUp;
constexpr Layout Layouts[UnitCount] = {
    {11, 48, 17, 0x3FFF | HatMask, true}, // Nothing was found that works buttons 15 to 17.
    {13, 20, 36, 0x1FFFFFFFF, false},     // The last three are the Mode switch.
};
constexpr unsigned FirstModeButton = 33;

uint64_t ReadBits(const uint8_t* data, unsigned offset, unsigned count) {
    uint64_t value = 0;
    for (unsigned i = 0; i < count; i++) value |= static_cast<uint64_t>(data[(offset + i) / 8] >> ((offset + i) % 8) & 1) << i;
    return value;
}

void WriteBits(uint8_t* data, unsigned offset, unsigned count, uint64_t value) {
    for (unsigned i = 0; i < count; i++) {
        const auto bit = static_cast<uint8_t>(1u << ((offset + i) % 8));
        auto& target = data[(offset + i) / 8];
        target = static_cast<uint8_t>((value >> i & 1) ? target | bit : target & ~bit);
    }
}

// The hat reports 1 to 8, clockwise from up. Each is one direction or two: 1 is up, 2 right, 4 down and 8 left.
constexpr uint8_t HatDirections[9] = {0, 1, 3, 2, 6, 4, 12, 8, 9};

uint8_t HatFromDirections(uint64_t directions) {
    for (uint8_t i = 1; i < 9; i++)
        if (HatDirections[i] == directions) return i;
    return 0;
}

bool IsKey(uint8_t key) { return (key >= 0x04 && key <= 0x73) || (key >= 0xE0 && key <= 0xE7) || (key >= MouseFirst && key <= MouseLast); }

} // namespace

bool KeySet::operator==(const KeySet& other) const { return std::memcmp(bits, other.bits, sizeof bits) == 0; }

bool Mapper::Load(const uint8_t* data, size_t size) {
    TableHeader header;
    if (data == nullptr || size < sizeof header) return false;
    std::memcpy(&header, data, sizeof header);
    if (header.magic != TableHeader::ExpectedMagic || header.version != TableHeader::ExpectedVersion) return false;
    if (size != sizeof header + header.count * sizeof(TableEntry)) return false;

    uint64_t seen[ModeCount][UnitCount] = {};
    const uint8_t* entries = data + sizeof header;
    for (size_t i = 0; i < header.count; i++) {
        TableEntry e;
        std::memcpy(&e, entries + i * sizeof e, sizeof e);
        if (e.mode >= ModeCount || e.unit >= UnitCount || e.control >= ControlCount || e.tap > 1 || e.keys[0] == 0) return false;
        const uint64_t bit = 1ull << e.control;
        if (!(Layouts[e.unit].mappable & bit) || (seen[e.mode][e.unit] & bit)) return false;
        seen[e.mode][e.unit] |= bit;
        for (size_t k = 0; k < MaxKeys; k++)
            if (e.keys[k] != 0 ? !IsKey(e.keys[k]) || (k > 0 && e.keys[k - 1] == 0) : false) return false;
    }

    ReleaseAll();
    std::memset(table_, 0, sizeof table_);
    for (size_t i = 0; i < header.count; i++) {
        TableEntry e;
        std::memcpy(&e, entries + i * sizeof e, sizeof e);
        auto& mapping = table_[e.mode][e.unit][e.control];
        std::memcpy(mapping.keys, e.keys, sizeof e.keys);
        mapping.tap = e.tap;
    }
    entryCount_ = header.count;
    return true;
}

bool Mapper::Update(Unit unit, uint8_t* report, size_t size, uint64_t now) {
    const auto u = static_cast<size_t>(unit);
    const auto& layout = Layouts[u];
    if (report == nullptr || size != layout.size) return false;

    const uint64_t buttons = ReadBits(report, layout.firstButton, layout.buttonCount);
    uint64_t current = buttons;
    if (layout.hasHat) {
        const auto hat = ReadBits(report, HatOffset, 4);
        if (hat < 9) current |= static_cast<uint64_t>(HatDirections[hat]) << PovUp;
    }
    if (unit == Unit::Throttle) {
        // None of them is on while the switch is between two positions.
        for (uint8_t mode = 0; mode < ModeCount; mode++)
            if (buttons >> (FirstModeButton + mode) & 1) { SetMode(mode); break; }
    }
    current &= layout.mappable;

    auto& state = units_[u];
    const uint64_t started = current & ~state.pressed;
    state.holding &= current;
    state.hidden &= current;
    for (unsigned c = 0; c < ControlCount; c++) {
        if (!(started >> c & 1) || !IsMapped(u, c)) continue;
        // It stays hidden until it's let go, so that changing profiles can't make a held button appear in a game.
        state.hidden |= 1ull << c;
        // Switches can be on already when the X56 connects, and nobody has just used them.
        if (!state.isKnown) continue;
        if (table_[mode_][u][c].tap) state.tapEnds[c] = now + TapMilliseconds;
        else state.holding |= 1ull << c;
    }
    state.pressed = current;
    state.isKnown = true;

    if (state.hidden != 0) {
        const uint64_t hiddenButtons = state.hidden & ~HatMask;
        WriteBits(report, layout.firstButton, layout.buttonCount, buttons & ~hiddenButtons);
        if (layout.hasHat && (state.hidden & HatMask)) WriteBits(report, HatOffset, 4, HatFromDirections((current & ~state.hidden) >> PovUp));
    }
    return true;
}

void Mapper::Disconnect(Unit unit) { units_[static_cast<size_t>(unit)] = {}; }

KeySet Mapper::Keys(Unit unit, uint64_t now) const {
    const auto u = static_cast<size_t>(unit);
    KeySet keys;
    for (unsigned c = 0; c < ControlCount; c++) {
        if (!(units_[u].holding >> c & 1) && units_[u].tapEnds[c] <= now) continue;
        for (const auto key : table_[mode_][u][c].keys)
            if (key != 0) keys.Add(key);
    }
    return keys;
}

uint64_t Mapper::NextChange(uint64_t now) const {
    uint64_t next = Never;
    for (const auto& unit : units_)
        for (const auto end : unit.tapEnds)
            if (end > now && end < next) next = end;
    return next;
}

void Mapper::ReleaseAll() {
    for (auto& unit : units_) {
        unit.holding = 0;
        std::memset(unit.tapEnds, 0, sizeof unit.tapEnds);
    }
}

void Mapper::SetMode(uint8_t mode) {
    // Positions with the same profile have the same table, so turning between them doesn't let go of anything.
    if (std::memcmp(table_[mode], table_[mode_], sizeof table_[mode]) != 0) ReleaseAll();
    mode_ = mode;
}

} // namespace openx56
