#ifdef OPENOSC_APPLICATION
#include "openosc/gd32h737/usb/instrument_function.hpp"
#include "openosc/board/current.hpp"
#include "openosc/platform/dma_memory.hpp"
#include "openosc/usb/tmc_recovery.hpp"
#include <algorithm>
#include <cstring>

// The instrument's composite function (USBTMC interface 0, CDC ACM interfaces 1 and 2) over the
// GD32H737 device stack: the same descriptors, sessions and USBTMC split transactions as the
// STM32 build's class driver, behind usb::InstrumentClass.
namespace openosc::usb {
InstrumentClass instrument OPENOSC_DMA_DATA;

void receive(unsigned index) {
    CriticalSection lock;
    auto &pipe = instrument.pipes[index];
    if (!instrument.configured) return;
    pipe.receiveReady = false;
    pipe.received = pipe.consumed = 0;
    gd32::usb::controller.receive(index ? 3 : 1, pipe.receive, sizeof pipe.receive);
}
bool current(unsigned index, uint32_t generation) {
    return instrument.configured && instrument.generation == generation && !(instrument.clearMask & (1U << index));
}
void haltTmcOut(uint32_t generation) {
    CriticalSection lock;
    if (current(0, generation)) gd32::usb::controller.stall(0x01);
}
bool transmit(unsigned index, size_t size, uint32_t generation) {
    CriticalSection lock;
    auto &pipe = instrument.pipes[index];
    if (!current(index, generation) || pipe.transmitBusy || size > TransferBytes) return false;
    pipe.transmitBusy = true;
    if (!gd32::usb::controller.transmit(index ? 0x83 : 0x81, pipe.transmit, size)) {
        pipe.transmitBusy = false;
        return false;
    }
    return true;
}
} // namespace openosc::usb

namespace openosc::gd32::usb {
InstrumentFunction instrumentFunction;
namespace {
using openosc::usb::instrument;
using openosc::usb::tmcRecovery;
using openosc::usb::TmcRecovery;

// Development VID/PID, shared with Recovery. The product/class strings distinguish the modes.
const uint8_t deviceDescriptor_[] = {18, 1, 0, 2, 0xef, 2, 1, 64, 0x83, 4, 0x2a, 0x57, 0, 2, 1, 2, 3, 1};
const uint8_t configuration_[] = {
    9,2,0x4b,0,2,1,4,0xc0,0x32,
    8,0x0b,0,2,2,2,1,5,
    9,4,0,0,1,2,2,1,5,
    5,0x24,0,0x10,1,
    5,0x24,1,0,1,
    4,0x24,2,2,
    5,0x24,6,0,1,
    7,5,0x82,3,8,0,0x10,
    9,4,1,0,2,0x0a,0,0,5,
    7,5,3,2,0x40,0,0,
    7,5,0x83,2,0x40,0,0
};
static_assert(sizeof configuration_ == 75);
enum : uint8_t { GetInterface = 10, SetInterface = 11 };

void resetSerialSession() {
    instrument.clearMask |= 2;
    // DTR changes only the byte-stream session: an active receive and an IN transfer stay
    // until their real completion.
    if (instrument.pipes[1].receiveReady) openosc::usb::receive(1);
}
} // namespace

const uint8_t *InstrumentFunction::deviceDescriptor() const { return deviceDescriptor_; }
const uint8_t *InstrumentFunction::configuration(uint16_t &size) const {
    size = sizeof configuration_;
    return configuration_;
}
const char *InstrumentFunction::string(uint8_t index) const {
    switch (index) {
    case 1: return "OpenOSC";
    case 2: return board::Current::InstrumentProduct;
    case 4: return "AdHoc serial";
    case 5: return "AdHoc";
    default: return nullptr;
    }
}
bool InstrumentFunction::hasEndpoint(uint8_t address) const {
    return address == 0x01 || address == 0x81 || address == 0x03 || address == 0x83 || address == 0x82;
}

bool InstrumentFunction::configure(bool on) {
    if (!on) {
        instrument.configured = false;
        ++instrument.generation;
        tmcRecovery.reset(instrument.generation); // Bus reset or a new configuration (4.2.1.1, rule 7).
        for (uint8_t ep : {uint8_t(0x01), uint8_t(0x81), uint8_t(0x03), uint8_t(0x83), uint8_t(0x82)}) controller.close(ep);
        return true;
    }
    for (uint8_t ep : {uint8_t(1), uint8_t(3)})
        if (!controller.open(ep, EndpointType::Bulk, 64) || !controller.open(ep | 0x80, EndpointType::Bulk, 64)) return false;
    if (!controller.open(0x82, EndpointType::Interrupt, 8)) return false;
    instrument.configured = true;
    ++instrument.generation;
    instrument.dtr = false;
    instrument.clearMask |= 3;
    tmcRecovery.reset(instrument.generation); // SET_CONFIGURATION (USBTMC Table 17): a new session.
    for (unsigned i = 0; i < 2; ++i) {
        instrument.pipes[i].transmitBusy = false;
        openosc::usb::receive(i);
    }
    return true;
}

Reply InstrumentFunction::request(const SetupPacket &r) {
    auto *data = instrument.control;
    std::memset(data, 0, sizeof instrument.control);
    const auto send = [&](unsigned count) { return Reply::send(data, uint16_t(std::min<unsigned>(count, r.length))); };
    const uint8_t type = (r.requestType >> 5) & 3;
    if (type == 0) {
        if (r.request == GetInterface && r.index < 2 && !r.value && r.length == 1) return send(1);
        if (r.request == SetInterface && r.index < 2 && !r.value && !r.length) {
            return Reply::status();
        }
        return Reply::stall();
    }
    if (type != 1) return Reply::stall();
    if (r.index == 0 && (r.requestType & 31) == 1) { // CDC ACM.
        if (r.request == 0x21 && r.requestType == 0xa1 && r.length == 7) return Reply::send(instrument.lineCoding, 7);
        if (r.request == 0x20 && r.requestType == 0x21 && r.length == 7) return Reply::receive(instrument.lineCoding, 7);
        if (r.request == 0x22 && r.requestType == 0x21 && !r.length) {
            const bool dtr = r.value & 1;
            if (dtr != instrument.dtr) resetSerialSession();
            instrument.dtr = dtr;
            return Reply::status();
        }
        if (r.request == 0x23 && r.requestType == 0x21 && !r.length) return Reply::status();
        return Reply::stall();
    }
    return Reply::stall();
}

void InstrumentFunction::dataIn(uint8_t ep) {
    if (ep == 1 || ep == 3) instrument.pipes[ep == 1 ? 0 : 1].transmitBusy = false;
}

void InstrumentFunction::dataOut(uint8_t ep, uint32_t size) {
    if (ep != 1 && ep != 3) return;
    auto &pipe = instrument.pipes[ep == 1 ? 0 : 1];
    pipe.received = uint16_t(std::min<uint32_t>(size, sizeof pipe.receive));
    pipe.consumed = 0;
    pipe.receiveReady = true;
}
} // namespace openosc::gd32::usb
#endif
