#pragma once
#include "openosc/storage/stored_profile.hpp"

namespace openosc::calibration {
// The calibration files read their current, else previous, profile through the shared StoredProfile.
using ProfileStore = StoredProfile;
} // namespace openosc::calibration
