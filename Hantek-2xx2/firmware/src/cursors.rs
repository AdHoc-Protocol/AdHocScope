//! The cursors: two lines along the time and two along the voltage that
//! the keys move over the traces, and what is between them. Where they
//! are is kept in pixels of the screen, as the level of the trigger is:
//! a cursor stays where it is when the time base, V/div or a position
//! changes, and what it reads is another then. See "Cursors" in
//! `design/ui.md`.
//!
//! Without the hardware and without floats. Its tests run on the
//! computer: `rustc --edition 2024 --test src/cursors.rs -o /tmp/cursors
//! && /tmp/cursors`.

/// A cursor of the time is this many columns right of the middle of the
/// grid: the grid is 300 columns.
pub const X_MIN: i16 = -150;
pub const X_MAX: i16 = 149;
/// A cursor of the voltage is this many counts above the middle of the
/// grid, as the level of the trigger is: the grid is 200 rows.
pub const Y_MIN: i16 = -99;
pub const Y_MAX: i16 = 100;
/// Pixels of a division.
const DIVISION: i64 = 25;
/// Where `reset` puts them: two divisions either side of the middle.
const RESET: i16 = 50;

/// Which cursors are on the screen.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Mode {
    Off,
    Time,
    Voltage,
    Both,
}

impl Mode {
    pub const ALL: [Self; 4] = [Self::Off, Self::Time, Self::Voltage, Self::Both];

    pub fn index(self) -> u8 {
        Self::ALL.iter().position(|&m| m == self).unwrap_or(0) as u8
    }

    pub fn name(self) -> &'static str {
        match self {
            Self::Off => "Off",
            Self::Time => "Time",
            Self::Voltage => "Voltage",
            Self::Both => "Both",
        }
    }

    /// The one a key goes to from this one.
    pub fn next(self) -> Self {
        Self::ALL[(usize::from(self.index()) + 1) % Self::ALL.len()]
    }

    pub fn time(self) -> bool {
        matches!(self, Self::Time | Self::Both)
    }

    pub fn voltage(self) -> bool {
        matches!(self, Self::Voltage | Self::Both)
    }
}

/// Which of the two cursors the arrow keys move.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Moved {
    A,
    B,
    /// Both, as far apart as they are.
    Both,
}

impl Moved {
    pub fn name(self) -> &'static str {
        match self {
            Self::A => "Move A",
            Self::B => "Move B",
            Self::Both => "Move A+B",
        }
    }

    pub fn next(self) -> Self {
        match self {
            Self::A => Self::B,
            Self::B => Self::Both,
            Self::Both => Self::A,
        }
    }

    /// Whether cursor A and cursor B are moved.
    pub fn each(self) -> [bool; 2] {
        [self != Self::B, self != Self::A]
    }

    /// The one whose place is told: A if both are moved.
    pub fn first(self) -> usize {
        usize::from(self == Self::B)
    }
}

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Cursors {
    pub mode: Mode,
    pub moved: Moved,
    /// A and B of the time: columns right of the middle of the grid.
    pub x: [i16; 2],
    /// A and B of the voltage: counts above the middle of the grid.
    pub y: [i16; 2],
}

impl Cursors {
    pub const START: Self = Self {
        mode: Mode::Off,
        moved: Moved::A,
        x: [-RESET, RESET],
        y: [RESET, -RESET],
    };

    /// Whether the places are ones a cursor can have.
    pub fn valid(&self) -> bool {
        self.x.iter().all(|x| (X_MIN..=X_MAX).contains(x))
            && self.y.iter().all(|y| (Y_MIN..=Y_MAX).contains(y))
    }

    /// Puts the cursors back where they were at first.
    pub fn reset(&mut self) {
        self.x = Self::START.x;
        self.y = Self::START.y;
    }

    /// Moves the cursors of the voltage (`vertical`) or of the time by
    /// `by` pixels, up or to the right if that is more than 0: those
    /// that `moved` says. Two that are moved together stay as far apart
    /// as they are, so they stop when one is at the edge. Tells whether
    /// anything moved.
    pub fn step(&mut self, vertical: bool, by: i16) -> bool {
        let (places, min, max) = if vertical {
            (&mut self.y, Y_MIN, Y_MAX)
        } else {
            (&mut self.x, X_MIN, X_MAX)
        };
        let each = self.moved.each();
        // As far as all that are moved can go.
        let mut by = by;
        for (place, _) in places.iter().zip(each).filter(|&(_, moved)| moved) {
            by = by.clamp(min - *place, max - *place);
        }
        for (place, _) in places.iter_mut().zip(each).filter(|&(_, moved)| moved) {
            *place += by;
        }
        by != 0
    }
}

/// The time of a cursor after the trigger in ps: `x` and `position`,
/// where the trigger is, in columns right of the middle of the grid, and
/// the time base in ns/div.
pub fn time_ps(x: i16, position: i16, division_ns: u64) -> i64 {
    (i64::from(x) - i64::from(position)) * division_ns as i64 * 1000 / DIVISION
}

/// The voltage of a cursor in uV at the tip of the probe: `y` and
/// `position`, where 0 V of the channel is, in counts above the middle,
/// and V/div in mV.
pub fn voltage_uv(y: i16, position: i8, division_mv: i32) -> i64 {
    (i64::from(y) - i64::from(position)) * i64::from(division_mv) * 1000 / DIVISION
}

/// The level of a cursor in the spectrum, in hundredths of a dBV: `y`
/// in counts above the middle, `top`, the level of the top of the grid,
/// and `count`, the hundredths of a dB of a count (`fft::count_cdb`).
pub fn level_cdb(y: i16, top: i32, count: i32) -> i32 {
    top - count * (Y_MAX as i32 - i32::from(y))
}

/// The frequency of a period in mHz; `None` for no time at all.
pub fn frequency_mhz(period_ps: i64) -> Option<u64> {
    let ps = period_ps.unsigned_abs();
    (ps > 0).then(|| (1_000_000_000_000_000 + ps / 2) / ps)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn modes_go_round() {
        let mut mode = Mode::Off;
        for expected in [Mode::Time, Mode::Voltage, Mode::Both, Mode::Off] {
            mode = mode.next();
            assert_eq!(mode, expected);
        }
        assert!(Mode::Both.time() && Mode::Both.voltage());
        assert!(!Mode::Time.voltage() && !Mode::Voltage.time());
        for (n, mode) in Mode::ALL.iter().enumerate() {
            assert_eq!(usize::from(mode.index()), n);
        }
    }

    #[test]
    fn one_cursor_moves_and_stops_at_the_edge() {
        let mut c = Cursors::START;
        assert!(c.step(false, 5));
        assert_eq!(c.x, [-45, 50]);
        c.moved = Moved::B;
        assert!(c.step(false, 500));
        assert_eq!(c.x, [-45, X_MAX]);
        assert!(!c.step(false, 1));
        assert!(c.step(true, -500));
        assert_eq!(c.y, [50, Y_MIN]);
        assert!(c.valid());
    }

    #[test]
    fn two_cursors_keep_their_distance() {
        let mut c = Cursors::START;
        c.moved = Moved::Both;
        assert!(c.step(false, 500));
        assert_eq!(c.x, [X_MAX - 100, X_MAX]);
        assert!(!c.step(false, 5));
        assert!(c.step(true, 500));
        assert_eq!(c.y, [Y_MAX, Y_MAX - 100]);
        c.reset();
        assert_eq!((c.x, c.y), (Cursors::START.x, Cursors::START.y));
        assert_eq!(c.moved, Moved::Both);
    }

    #[test]
    fn time_of_a_cursor() {
        // 1 ms/div: a column is 40 us. Two divisions right of the
        // trigger, which is in the middle.
        assert_eq!(time_ps(50, 0, 1_000_000), 2_000_000_000);
        // The trigger a division to the right: one division after it.
        assert_eq!(time_ps(50, 25, 1_000_000), 1_000_000_000);
        assert_eq!(time_ps(-50, 0, 1_000_000), -2_000_000_000);
        // 5 ns/div: a column is 200 ps.
        assert_eq!(time_ps(1, 0, 5), 200);
        // 500 s/div does not overflow.
        assert_eq!(time_ps(X_MIN, 225, 500_000_000_000), -7_500_000_000_000_000);
    }

    #[test]
    fn voltage_of_a_cursor() {
        // 500 mV/div: a count is 20 mV.
        assert_eq!(voltage_uv(50, 0, 500), 1_000_000);
        // 0 V of the channel a division below the middle.
        assert_eq!(voltage_uv(50, -25, 500), 1_500_000);
        assert_eq!(voltage_uv(-50, 0, 500), -1_000_000);
        // 10 V/div with a probe of 1000X.
        assert_eq!(voltage_uv(Y_MAX, 0, 10_000_000), 40_000_000_000);
    }

    #[test]
    fn frequency_of_a_period() {
        // 1 ms is 1 kHz.
        assert_eq!(frequency_mhz(1_000_000_000), Some(1_000_000));
        assert_eq!(frequency_mhz(-1_000_000_000), Some(1_000_000));
        assert_eq!(frequency_mhz(0), None);
    }

    #[test]
    fn levels() {
        // The top of the grid at 10 dBV, 10 dB/div.
        assert_eq!(level_cdb(Y_MAX, 1000, 40), 1000);
        assert_eq!(level_cdb(Y_MAX - 25, 1000, 40), 0);
        assert_eq!(level_cdb(0, 1000, 40), -3000);
        // 2 dB/div.
        assert_eq!(level_cdb(Y_MAX - 25, 1000, 8), 800);
    }
}
