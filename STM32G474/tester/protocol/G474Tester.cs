using org.unirail.Meta;

namespace org.unirail.G474Tester
{
    /** packs
        <see cref='Calibration'/>Ă              0
        <see cref='Console.Bootloader'/>đ       15
        <see cref='Console.CounterSetup'/>ď     13
        <see cref='Console.Discharge'/>Ď        12
        <see cref='Console.GetState'/>ċ         9
        <see cref='Console.ProbeRun'/>Č         10
        <see cref='Console.Restart'/>Đ          14
        <see cref='Console.TransientRun'/>č     11
        <see cref='Device.Button'/>Ĉ            6
        <see cref='Device.CounterReading'/>ć    5
        <see cref='Device.Discharged'/>Ć        4
        <see cref='Device.Done'/>ĉ              7
        <see cref='Device.Info'/>ă              1
        <see cref='Device.ProbeReadings'/>Ą     2
        <see cref='Device.Problem'/>Ċ           8
        <see cref='Device.Problem.Code'/>Ĕ
        <see cref='Device.TransientData'/>ą     3
        <see cref='Drive'/>Ē
        <see cref='Pins'/>Ā
        <see cref='ProbeDrive'/>ÿ
        <see cref='SampleTime'/>ē
        <see cref='Step'/>ā
    */
    /** project
        <see cref='G474Tester'/>ǘǂƏġď

        hosts
        <see cref='Device'/>ÿ
        <see cref='Console'/>Ā

        connections
        <see cref='Usb'/>ÿ

        states
        <see cref='Usb.Start'/>ÿ
    */
    /**
        Protocol of the component tester on the STM32G474.

        The instrument is thin: it sets the three probes as told, waits, reads them - once ( ProbeRun ) or as a record in
        time around a switch of the pins ( TransientRun ) - and counts a frequency. What the part under test is, its
        pinout and its values are worked out by the program on the computer or the telephone.

        Probe TPx has four pins of the chip:
        .   r100  - through 100 ohm, the stiff drive ( TP1 PC4, TP2 PC10, TP3 PC11 )
        .   r680  - through 680 ohm ( PB9, PB10, PB15 )
        .   r470k - through 470 kohm; a converter to voltage can drive it too ( PA4, PA5, PA6 )
        .   read  - through 470 ohm into the converters, directly or through an amplifier of the chip as a follower
                    ( PA3, PA7, PB14 )

        Readings are averages of converter codes in sixteenths: 0 .. 65520 for 0 .. VDDA.

        After every run the probes are put to ground through 680 ohm.
    */
    public interface G474Tester
    {
        /// Steps of one ProbeRun.
        const int MAX_STEPS = 32;

        /// Points of one record of a TransientRun, each probe.
        const int MAX_POINTS = 1024;

        const int PROBES = 3;

        /// Words of the unique id of the chip.
        const int UID_WORDS = 3;

        /// What a pin of a probe does.
        enum Drive
        {
            Float,  // an input: it takes no part
            Low,    // to ground
            High,   // to VDDA
            Analog, // a converter from number to voltage drives it: only the 470 kohm pin
        }

        /// Time a converter samples before it converts, in its clocks of 42.5 MHz. A source of a higher resistance needs
        /// a longer one.
        enum SampleTime
        {
            C2, C6, C12, C24, C47, C92, C247, C640,
        }

        /// The pins of one probe.
        class ProbeDrive
        {
            Drive                      r100;
            Drive                      r680;
            Drive                      r470k;
            [MinMax(0, 4095)] ushort?  dac;    // the code of the converter while r470k is Analog
        }

        /// The pins of the three probes.
        class Pins
        {
            ProbeDrive tp1;
            ProbeDrive tp2;
            ProbeDrive tp3;
        }

        /// One static state: set the pins, wait, read all three probes.
        class Step
        {
            Pins                       pins;
            uint                       settle_us;
            [MinMax(1, 4096)] ushort   averages;
            SampleTime                 sample;
            bool                       buffered; // read through the followers: the probes are not loaded
        }

        /**
            The calibration of this instrument, kept in its flash as it is. A console works it out ( probes joined, then
            open ), writes it and reads it back with GetState. An empty one ( all zero ): nominal values.
        */
        class Calibration
        {
            [D(PROBES)] float[] pin_low_ohm;     // resistance of a driving pin to ground, [TP1 .. TP3]
            [D(PROBES)] float[] pin_high_ohm;    // to VDDA
            [D(PROBES)] float[] r100_ohm;        // the resistors as fitted
            [D(PROBES)] float[] r680_ohm;
            [D(PROBES)] float[] r470k_ohm;
            [D(PROBES)] float[] follower_offset; // codes: a follower reads this much more than the direct input
            [D(PROBES)] float[] lead_ohm;        // contacts and wires of a probe
            [D(PROBES)] float[] c0_pf;           // capacitance of the empty probes, pairs [TP1-TP2, TP1-TP3, TP2-TP3]
            [D(PROBES)] float[] esr_zero_ohm;    // the jump read with the probes joined, same pairs
        }

        /**
            The instrument.
        */
        /**
            <see cref = 'InC'/>
        */
        struct Device : Host
        {
            /// Reply to GetState: what differs between instruments and builds. What is the same in all the console knows.
            public class Info
            {
                byte                    major;      // firmware version
                byte                    minor;
                byte                    patch;
                [D(UID_WORDS)] uint[]   uid;        // of the chip
                uint                    hse_hz;     // the crystal as measured, 0 - none
                ushort                  vdda_mv;    // the supply, measured: the reference of the converters
            }

            /// Reply to ProbeRun: one reading of each probe per step.
            public class ProbeReadings
            {
                ushort                          id;
                [D(MAX_STEPS)] ushort[,,]       tp1;
                [D(MAX_STEPS)] ushort[,,]       tp2;
                [D(MAX_STEPS)] ushort[,,]       tp3;
            }

            /**
                Reply to TransientRun. Point j was sampled ( j - pre + 1 ) * period_ticks - delay_ticks after the switch;
                the first point of a record may be off.
            */
            public class TransientData
            {
                ushort                          id;
                uint                            period_ticks;
                uint                            delay_ticks;
                ushort                          pre;
                [D(MAX_POINTS)] ushort[,,]      tp1;
                [D(MAX_POINTS)] ushort[,,]      tp2;
                [D(MAX_POINTS)] ushort[,,]      tp3;
            }

            /// Reply to Discharge: what is left on the probes.
            public class Discharged
            {
                ushort id;
                ushort tp1_mv;
                ushort tp2_mv;
                ushort tp3_mv;
                uint   took_ms;
            }

            /// The frequency on PA0, again and again while the counter is on.
            public class CounterReading
            {
                uint periods;     // whole periods of the input in span_ticks, 0 - no signal
                uint span_ticks;
                uint high_ticks;  // of one period of cycle_ticks: the part it was high; cycle_ticks 0 - not measured
                uint cycle_ticks;
                uint timer_hz;
            }

            /// The button of the board was pressed.
            public class Button { }

            /// A command was done.
            public class Done { }

            /// A command was not done.
            public class Problem
            {
                ushort id; // of the command, 0 - it had none
                Code   code;

                enum Code
                {
                    BadRequest,  // the pins or the times cannot be done as asked
                    ProbeLive,   // a probe holds a voltage that does not go
                    Busy,        // a run is under way
                    FlashFailed, // the calibration was not written
                }
            }
        }

        /**
            A client of the instrument.
        */
        /**
            <see cref = 'InTS'/>
            <see cref = 'InCS'/>
        */
        struct Console : Host
        {
            /// Ask for Info and Calibration.
            public class GetState { }

            /// Static states one after another.
            public class ProbeRun
            {
                ushort                   id;
                [D(MAX_STEPS)] Step[,,]  steps;
            }

            /**
                A record in time. Each repeat: the pins of before for settle_us, then the converters sample all probes
                every period_ticks; delay_ticks into the period of point pre the levels of the pins become those of
                after, and at point back_at those of back. Only Low and High may differ between the three: what floats or
                is Analog stays so. The points of all repeats are averaged.
            */
            public class TransientRun
            {
                ushort                           id;
                Pins                             before;
                Pins                             after;
                Pins?                            back;
                uint                             settle_us;
                SampleTime                       sample;
                bool                             buffered;
                uint                             period_ticks; // at least the conversion time, a multiple of 4
                uint                             delay_ticks;  // 1 .. period_ticks - 1: shifts the samples against the switch
                [MinMax(0, MAX_POINTS - 1)] ushort pre;
                [MinMax(0, MAX_POINTS - 1)] ushort back_at;    // with back
                [MinMax(2, MAX_POINTS)] ushort     points;
                [MinMax(1, 10_000)] ushort         repeats;
            }

            /// Empty what is connected to the probes; stops a run.
            public class Discharge
            {
                ushort id;
            }

            /// The frequency counter on PA0.
            public class CounterSetup
            {
                bool                           on;
                [MinMax(10, 10_000)] ushort    gate_ms;
            }

            /// Restart the firmware.
            public class Restart { }

            /// Restart into the bootloader of the chip ( USB DFU ), to take a new firmware.
            public class Bootloader { }
        }

        /// The USB port of the instrument ( its own interface, WebUSB ).
        [SendQueue(4)]
        interface Usb : Connects<Device, Console>
        {
            [l____________<(Device.Info, Device.ProbeReadings, Device.TransientData, Device.Discharged, Device.CounterReading, Device.Button, Device.Done, Device.Problem, Calibration)>/*Ā*/]
            [____________r<(Console.GetState, Console.ProbeRun, Console.TransientRun, Console.Discharge, Console.CounterSetup, Console.Restart, Console.Bootloader, Calibration)>/*ÿ*/]
            struct Start { }
        }
    }
}
