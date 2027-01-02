// Noise reject on small signals: the codes it asks beyond the level are a quarter of the swing, RejectCodes at most.
// With RejectCodes for every signal one of a few codes never armed, so it never triggered.
#include "openosc/acquisition/trigger_record.hpp"
#include <initializer_list>
#include <vector>
#include <unity.h>

using namespace openosc;
using namespace openosc::scope;

namespace {
constexpr uint32_t Samples = 4096, Period = 200;
std::vector<uint16_t> samples(Samples);

FrameView ring() {
    FrameMetadata metadata;
    metadata.samples = metadata.ring = Samples;
    metadata.layout = Layout::Linear;
    metadata.channels[1].enabled = false;
    metadata.samplesPerSecond = {1000000, 1};
    const uint16_t *banks[4]{samples.data()};
    return FrameView(metadata, banks, Samples);
}
// A square wave of `low` and `high` codes, rising at every whole period.
void square(int low, int high) {
    for (uint32_t i = 0; i < Samples; ++i) samples[i] = uint8_t(int8_t(i % Period < Period / 2 ? high : low));
}
TriggerSettings settings(Edge edge, int level) {
    TriggerSettings t;
    t.edge = edge;
    t.level = int16_t(level);
    t.reject = true;
    return t;
}
} // namespace

void setUp() {}
void tearDown() {}

void test_band_follows_the_swing() {
    const struct { int low, high, band; } cases[] = {{0, 0, 1}, {-1, 1, 1}, {-2, 3, 1}, {-4, 4, 2}, {-6, 6, 3}, {-8, 8, 4}, {-100, 100, 4}};
    for (const auto &c : cases) {
        square(c.low, c.high);
        TEST_ASSERT_EQUAL(c.band, TriggerSearch::rejectBand(ring(), Channel::Ch1));
    }
}
void test_small_signal_triggers() {
    square(-2, 3); // 5 codes: level - 4 is below it.
    for (const Edge edge : {Edge::Rising, Edge::Falling}) {
        uint32_t index = 0;
        TEST_ASSERT_TRUE(TriggerSearch::find(ring(), settings(edge, 0), index));
        TEST_ASSERT_EQUAL(edge == Edge::Rising ? Period : Period / 2, index);
        TEST_ASSERT_TRUE(TriggerSearch::nearest(ring(), settings(edge, 0), 2000, index));
    }
    const auto record = TriggerRecord::select(ring(), settings(Edge::Rising, 0), 2048, 2000);
    TEST_ASSERT_TRUE(record.valid() && record.metadata().triggered);
}
// A large signal keeps the whole band: chatter of fewer codes on the other slope is still no edge.
void test_large_signal_is_as_before() {
    square(-40, 40);
    for (uint32_t i = Period / 2; i < Samples; i += Period) { // 2 codes of ringing where it falls
        samples[i] = uint8_t(int8_t(-2)); samples[i + 1] = uint8_t(int8_t(2)); samples[i + 2] = uint8_t(int8_t(-2));
        samples[i + 3] = uint8_t(int8_t(2));
    }
    uint32_t index = 0;
    TEST_ASSERT_TRUE(TriggerSearch::nearest(ring(), settings(Edge::Rising, 0), Period / 2 + 2, index));
    TEST_ASSERT_TRUE(index % Period == 0);
    TriggerSettings open = settings(Edge::Rising, 0);
    open.reject = false;
    TEST_ASSERT_TRUE(TriggerSearch::nearest(ring(), open, Period / 2 + 2, index));
    TEST_ASSERT_TRUE(index % Period != 0); // Without reject the ringing is an edge.
}

int main() {
    UNITY_BEGIN();
    RUN_TEST(test_band_follows_the_swing);
    RUN_TEST(test_small_signal_triggers);
    RUN_TEST(test_large_signal_is_as_before);
    return UNITY_END();
}
