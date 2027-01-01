// Decides which keys the X56's controls press, and which of its own buttons games don't see. It follows the same rules as
// MappingEngine in OpenX56.Core. It uses no Windows functions, so that it can be tested as an ordinary program.
#pragma once
#include <cstddef>
#include <cstdint>

namespace openx56 {

enum class Unit : uint8_t { Stick, Throttle };
constexpr size_t UnitCount = 2, ModeCount = 3, ControlCount = 64, MaxKeys = 8;

// A control is its button's number from 0, or one of these for a direction of the POV hat.
constexpr uint8_t PovUp = 60, PovRight = 61, PovDown = 62, PovLeft = 63;

// A key is its usage on the HID keyboard page: 0x04 to 0x73, or a modifier from 0xE0 to 0xE7. These are the mouse buttons.
constexpr uint8_t MouseFirst = 0xF1, MouseLast = 0xF5;

constexpr uint64_t TapMilliseconds = 50;
constexpr uint64_t Never = ~0ull;

#pragma pack(push, 1)
// The table that the app gives the driver: a header, then its entries.
struct TableHeader {
    static constexpr uint32_t ExpectedMagic = 0x4D363558; // "X56M"
    static constexpr uint16_t ExpectedVersion = 1;
    uint32_t magic;
    uint16_t version;
    uint16_t count;
};
struct TableEntry {
    uint8_t mode; // The Mode switch's position: 0 to 2 for M1, M2 and S1
    uint8_t unit;
    uint8_t control;
    uint8_t tap;           // 1 presses the keys briefly, and 0 holds them
    uint8_t keys[MaxKeys]; // Unused ones are 0, and come last
};
#pragma pack(pop)

struct KeySet {
    uint32_t bits[8] = {};
    void Add(uint8_t key) { bits[key / 32] |= 1u << (key % 32); }
    bool Has(uint8_t key) const { return (bits[key / 32] >> (key % 32) & 1) != 0; }
    bool operator==(const KeySet& other) const;
    bool operator!=(const KeySet& other) const { return !(*this == other); }
};

// Not safe to call from two threads at once.
class Mapper {
public:
    // Checks the whole table before using any of it. Releases every key. A table with no entries turns mapping off.
    bool Load(const uint8_t* data, size_t size);
    size_t EntryCount() const { return entryCount_; }

    // Takes a report as it arrives over USB, without a report ID, and takes the mapped buttons out of it.
    // Returns false and leaves it alone if it isn't the expected length.
    bool Update(Unit unit, uint8_t* report, size_t size, uint64_t now);
    void Disconnect(Unit unit);

    // The keys that half is holding down. A change on the throttle can also change the stick's, because of the Mode switch.
    KeySet Keys(Unit unit, uint64_t now) const;
    // When a tap next ends, or Never.
    uint64_t NextChange(uint64_t now) const;

private:
    struct Mapping {
        uint8_t keys[MaxKeys];
        uint8_t tap;
    };
    struct UnitState {
        bool isKnown;
        uint64_t pressed, holding, hidden; // One bit for each control
        uint64_t tapEnds[ControlCount];
    };

    bool IsMapped(size_t unit, unsigned control) const { return table_[mode_][unit][control].keys[0] != 0; }
    void ReleaseAll();
    void SetMode(uint8_t mode);

    Mapping table_[ModeCount][UnitCount][ControlCount] = {};
    UnitState units_[UnitCount] = {};
    size_t entryCount_ = 0;
    uint8_t mode_ = 0; // M1 until the throttle reports it. Unplugging the throttle doesn't change it.
};

} // namespace openx56
