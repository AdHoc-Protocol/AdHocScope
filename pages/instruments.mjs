// The instruments of the front page, in the order of the root README ( by the sampling rate the firmware here reaches ).
//   name     INSTRUMENT of the instrument in common/protocol/AdHocScope.cs: the address of its screen, ?instrument=<name>
//   folder   its folder in the repository
//   real     the firmware and the common viewer ran on a real device
// build.mjs stops when the description knows an instrument that is not here, or the other way round.

export const instruments = [
    { name: "DSO150", folder: "DSO150", title: "DSO150", picture: "device.svg",
        line: "The famous build-it-yourself kit.", specs: "5 MS/s, 1 channel" },
    { name: "STM32F103 Blue Pill", folder: "STM32F103", title: "STM32F103 Blue Pill", picture: "device.svg", real: true,
        line: "A board for the price of a coffee becomes a scope with 8 logic inputs.", specs: "9 MS/s, 2 analog and 8 digital inputs" },
    { name: "FNIRSI DSO-TC3", folder: "DSO-TC3", title: "FNIRSI DSO-TC3", picture: "device.svg",
        line: "Scope, generator and component tester in a small blue box.", specs: "10 MS/s, 1 channel" },
    { name: "STM32G431", folder: "STM32G431", title: "STM32G431", picture: "device.svg", real: true,
        line: "A bare board with 16 analog inputs, 16 logic lines and two generators.", specs: "10 MS/s overclocked, 16 analog inputs" },
    { name: "STM32G474", folder: "STM32G474", title: "STM32G474", picture: "device.svg", real: true,
        line: "A bare board with 19 analog inputs, 16 logic lines and two generators.", specs: "10 MS/s, 19 analog inputs" },
    { name: "FNIRSI DSO-510", folder: "DSO-510", title: "FNIRSI DSO-510", picture: "device.svg", real: true,
        line: "The pocket scope where it all began. One channel and a signal generator.", specs: "48 MS/s, 1 channel" },
    { name: "FNIRSI 2C23T", folder: "FNIRSI-2C23T", title: "FNIRSI 2C23T", picture: "device.svg",
        line: "Scope, generator and multimeter in one hand.", specs: "50 MS/s, 2 channels (40 on HW4.0)" },
    { name: "FNIRSI 5012H", folder: "5012H", title: "FNIRSI 5012H", picture: "device.svg",
        line: "A yellow pocket scope that keeps 128K samples. It needs a new chip.", specs: "125 MS/s, 1 channel" },
    { name: "FNIRSI 2C53T", folder: "FNIRSI-2C53T", title: "FNIRSI 2C53T", picture: "device.svg",
        line: "The bigger relative. It takes new firmware over the cable.", specs: "125 MS/s, 2 channels" },
    { name: "FNIRSI 1013D", folder: "FNIRSI-1013D", title: "FNIRSI 1013D", picture: "device.svg",
        line: "A tablet with two channels and 200 million samples each second.", specs: "200 MS/s, 2 channels" },
    { name: "Hantek 2C42/2C72/2D42/2D72", folder: "Hantek-2xx2", title: "Hantek 2D72", picture: "device.svg",
        line: "New firmware in Rust for the whole 2C42 to 2D72 family.", specs: "200 MS/s on one channel (250 over the ADC rating)" },
    { name: "ZOYI ZT703S", folder: "ZT703S", title: "ZOYI ZT703S, ZT706S", picture: "device.svg",
        line: "A multimeter that is also a scope, with Wi-Fi after you solder a module.", specs: "280 MS/s on one channel, 140 on two" },
    { name: "OWON VDS3102", folder: "VDS3102", title: "OWON VDS3102", picture: "device.svg", real: true,
        line: "A box with no screen: two inputs, USB and a network port.", specs: "1 GS/s on one channel, 500 MS/s on two" },
];

// Screens of the viewer with a real board: [the file in the repository, the title, what it shows].
export const shots = [];
