// Some throttles now and then replace one byte of a report with a copy of the left lever's position, which looks like several
// switches going on at once, or a dial jumping. The next report is right again. This holds back a change that could be such a copy
// until the next report agrees with it. The fault was described by Lofwyr: https://github.com/Lofwyr-ch/x56-throttle-ghosting-fix
// Like Mapper, this uses no Windows functions, and isn't safe to call from two threads at once.
#pragma once
#include "Mapper.h"

namespace openx56 {

class ThrottleRepair {
public:
    static constexpr size_t Size = 13;
    // The throttle only reports changes, so the next report may not come. These are how long to wait for it: a short time if the
    // change could well be real, and a long one if it's something that a hand can't do.
    static constexpr uint64_t ShortWait = 25, LongWait = 500;

    // Takes a report as it arrives over USB, and changes it to what the controls are really doing.
    void Update(uint8_t (&report)[Size], uint64_t now);
    // When to call Expire, or Never.
    uint64_t Deadline() const { return deadline_; }
    // Lets through whatever is still held back, if its time is up. Returns whether that gave a new report.
    bool Expire(uint8_t (&report)[Size], uint64_t now);
    void Reset() { *this = ThrottleRepair(); }

private:
    void Hold(size_t index, uint64_t until);

    bool isKnown_ = false;
    uint8_t received_[Size] = {}, repaired_[Size] = {};
    unsigned held_ = 0; // One bit for each byte
    int leftStep_ = 0, rightStep_ = 0;
    uint64_t time_ = 0, deadline_ = Never;
};

} // namespace openx56
