// Keeps reading reports until it's told to stop, however often a read fails. The X56's throttle has a failed read now and then, and
// Windows' own "continuous reader" was seen to stop for good after a single one.
#pragma once

namespace openx56 {

constexpr unsigned LongestRetryDelay = 500; // Milliseconds
constexpr unsigned FailuresUntilLost = 10;  // About a second in all

// 1 ms after the first failure, then twice as long each time
constexpr unsigned RetryDelay(unsigned failures) { return failures > 9 ? LongestRetryDelay : 1u << (failures - 1); }

// Io has:
//   bool Read()          waits for a report and handles it; false if that failed
//   void Reset()         clears the connection's error; the next Read shows whether it worked
//   void Lost()          called once if reads keep failing, to let go of any keys
//   bool Wait(unsigned)  waits that many milliseconds; true as soon as it's time to stop
template <typename Io>
void ReadUntilStopped(Io& io) {
    unsigned failed = 0;
    while (!io.Wait(0)) {
        if (io.Read()) {
            failed = 0;
            continue;
        }
        if (failed < FailuresUntilLost && ++failed == FailuresUntilLost) io.Lost();
        if (io.Wait(RetryDelay(failed))) return;
        io.Reset();
    }
}

} // namespace openx56
