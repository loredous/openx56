#include "ThrottleRepair.h"
#include <cstdlib>
#include <cstring>

namespace openx56 {
namespace {

// The levers have 10 bits each: the left one is byte 0 and 2 bits of byte 1, and the right one the rest of byte 1 and 4 bits of byte 2.
// The other 4 bits of byte 2 and all of bytes 3 to 6 are buttons. Bytes 7 to 12 are the dials and the mini-stick.
constexpr size_t FirstAxis = 7;
constexpr uint8_t ButtonsInByte2 = 0xF0;
constexpr int LeverMax = 1023;
constexpr int LargestLeverStep = 128; // The levers were never seen to move more than 73 between two reports.
constexpr int LeverSlack = 12;        // How far a lever may be from where it was heading before that's suspicious
constexpr int SmallAxisStep = 3, LargestAxisStep = 16;
constexpr int CopySlack = 3, WideCopySlack = 12; // The wide one is for changes that a hand can't make, in case the lever sped up.
constexpr uint64_t StillMoving = 40;  // After a longer gap, a lever's last speed says nothing.

int Left(const uint8_t* r) { return r[0] | (r[1] & 3) << 8; }
int Right(const uint8_t* r) { return r[1] >> 2 | (r[2] & 15) << 6; }
int Clamp(int value, int low, int high) { return value < low ? low : value > high ? high : value; }

int CountBits(unsigned value) {
    int count = 0;
    for (; value != 0; value &= value - 1) count++;
    return count;
}

// Of the values that are the same as this one apart from the bits worth 'step', finds the closest to where the lever should be.
int Closest(int rest, int step, int count, int expected) {
    int best = rest;
    for (int i = 1; i < count; i++)
        if (std::abs(rest + i * step - expected) < std::abs(best - expected)) best = rest + i * step;
    return best;
}

} // namespace

void ThrottleRepair::Hold(size_t index, uint64_t until) {
    held_ |= 1u << index;
    if (deadline_ == Never || until > deadline_) deadline_ = until;
}

void ThrottleRepair::Update(uint8_t (&report)[Size], uint64_t now) {
    uint8_t in[Size];
    std::memcpy(in, report, Size);
    if (isKnown_) {
        const auto wasHeld = held_;
        held_ = 0;
        deadline_ = Never;
        const bool isMoving = now - time_ < StillMoving;

        // The copy is taken slightly after byte 0, so it's a little further along. Byte 0 wraps around as the lever moves.
        const int step = static_cast<int8_t>(in[0] - received_[0]);
        const auto looksCopied = [&](size_t i, bool isUnlikely) {
            const int slack = isUnlikely ? WideCopySlack : CopySlack;
            const int ahead = static_cast<int8_t>(in[i] - in[0]);
            return ahead >= (step < 0 ? 2 * step : 0) - slack && ahead <= (step > 0 ? 2 * step : 0) + slack;
        };
        // Takes the buttons that two reports in a row agree on, and holds back the rest.
        const auto repairButtons = [&](size_t i, uint8_t mask) {
            const auto old = static_cast<uint8_t>(repaired_[i] & mask), changed = static_cast<uint8_t>((in[i] & mask) ^ old);
            const bool isUnlikely = CountBits(changed & in[i]) >= 2;
            if (changed == 0 || !looksCopied(i, isUnlikely)) return;
            const auto doubtful = static_cast<uint8_t>(changed & ((wasHeld >> i & 1) != 0 ? in[i] ^ received_[i] : 0xFF));
            if (doubtful == 0) return;
            report[i] = static_cast<uint8_t>(report[i] ^ doubtful);
            Hold(i, now + (isUnlikely ? LongWait : ShortWait));
        };

        const int oldLeft = Left(repaired_), oldRight = Right(repaired_);
        const int expectedLeft = Clamp(oldLeft + (isMoving ? leftStep_ : 0), 0, LeverMax);
        const int expectedRight = Clamp(oldRight + (isMoving ? rightStep_ : 0), 0, LeverMax);
        const int rightError = std::abs(Right(in) - expectedRight);
        if ((wasHeld >> 2 & 1) == 0 && rightError >= 64 - LeverSlack && looksCopied(2, rightError >= LargestLeverStep)) {
            const int right = Closest(in[1] >> 2, 64, 16, expectedRight);
            report[2] = static_cast<uint8_t>((in[2] & ButtonsInByte2) | right >> 6);
            Hold(2, now + (rightError >= LargestLeverStep ? LongWait : ShortWait));
        }
        else if ((wasHeld >> 1 & 1) == 0) {
            const bool leftJumped = std::abs(Left(in) - oldLeft) >= LargestLeverStep;
            if (looksCopied(1, leftJumped) && (leftJumped || (rightError > LeverSlack && rightError < 64))) {
                const int left = Closest(in[0], 256, 4, expectedLeft), top = (in[2] & 15) << 6;
                const int right = Clamp(expectedRight, top, top | 63);
                report[1] = static_cast<uint8_t>(left >> 8 | (right & 63) << 2);
                Hold(1, now + (leftJumped ? LongWait : ShortWait));
            }
        }
        repairButtons(2, ButtonsInByte2);
        for (size_t i = 3; i < FirstAxis; i++) repairButtons(i, 0xFF);
        for (size_t i = FirstAxis; i < Size; i++) {
            const int change = std::abs(in[i] - repaired_[i]);
            if (change <= SmallAxisStep || (wasHeld >> i & 1) != 0 || !looksCopied(i, change > LargestAxisStep)) continue;
            report[i] = repaired_[i];
            Hold(i, now + (change > LargestAxisStep ? LongWait : ShortWait));
        }
        leftStep_ = Left(report) - oldLeft;
        rightStep_ = Right(report) - oldRight;
    }
    isKnown_ = true;
    time_ = now;
    std::memcpy(received_, in, Size);
    std::memcpy(repaired_, report, Size);
}

bool ThrottleRepair::Expire(uint8_t (&report)[Size], uint64_t now) {
    if (deadline_ == Never || now < deadline_) return false;
    held_ = 0;
    deadline_ = Never;
    std::memcpy(repaired_, received_, Size);
    std::memcpy(report, received_, Size);
    return true;
}

} // namespace openx56
