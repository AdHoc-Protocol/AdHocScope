// Calculation of the front end of SCHEMATIC.md (the STM32G431 and the STM32G474): node docs/hardware/calc.mjs
// All of it is calculated from datasheets, not measured. If you change a value on the drawing, change it here.
const par = (...r) => 1 / r.reduce((s, x) => s + 1 / x, 0);
const f = (x, n = 4) => Number(x.toPrecision(n));

const V33 = 3.3, VNEG = -1.186 * (1 + 34.0e3 / 66.5e3);          // TPS72301: -1.186 V * (1 + R1 / R2)
const Rt = 453e3 + 453e3, Rb = 100e3, Ct = 22e-12;                // the divider
const Ra = 1.00e3, Rp = 2.00e3, Rf = 1.00e3, Rg = 2.00e3;         // the level shifter U1B
const Rf5 = 4.02e3, Rup = 2.00e3, Rdn = 2.00e3;                   // the x5 amplifier U3

// The chain, with an offset (volts) at the + input of each amplifier.
function chain(vin, r = {}, off = [0, 0, 0]) {
  const v = { Rt, Rb, Ra, Rp, Rf, Rg, Rf5, Rup, Rdn, ...r };
  const v1 = vin * v.Rb / (v.Rt + v.Rb) + off[0];                           // tap, then the follower U1A
  const p = (v1 / v.Ra + V33 / v.Rp) / (1 / v.Ra + 1 / v.Rp) + off[1];      // node P
  const a1 = p * (1 + v.Rf / v.Rg);                                         // U1B
  const vth = V33 * v.Rdn / (v.Rup + v.Rdn), rth = par(v.Rup, v.Rdn);
  const a5 = (a1 + off[2]) * (1 + v.Rf5 / rth) - vth * v.Rf5 / rth;         // U3
  return { v1, p, a1, a5 };
}
const zero = chain(0), one = chain(1);
const g1 = one.a1 - zero.a1, g5 = one.a5 - zero.a5;                // pin volts per input volt
const k = Rb / (Rt + Rb);

console.log('negative rail', f(VNEG, 3), 'V; across U1 and U2', f(V33 - VNEG, 3), 'V (TLV3542: 2.5 to 5.5 V)');
console.log('input resistance', f((Rt + Rb) / 1e3), 'kOhm; divider 1 :', f(1 / k));
const CbNeed = Ct * Rt / Rb, Cfix = 160e-12, stray = 11e-12;      // stray: BAV199, op-amp input, wiring (estimate)
console.log('lower capacitor needed', f(CbNeed * 1e12), 'pF; trimmer', f((CbNeed - Cfix - stray) * 1e12, 3),
  'pF (6..45 pF); with 22 pF +-5 %', f((CbNeed * 0.95 - Cfix - stray) * 1e12, 3), 'to', f((CbNeed * 1.05 - Cfix - stray) * 1e12, 3));
console.log('input capacitance of the divider', f(1e12 * Ct * CbNeed / (Ct + CbNeed), 3), 'pF, plus the socket and wires');
console.log('AC coupling corner', f(1 / (2 * Math.PI * (Rt + Rb) * 100e-9), 3), 'Hz with 100 nF');

for (const [name, g, z] of [['x1 pin', g1, zero.a1], ['x5 pin', g5, zero.a5]]) {
  const uv = V33 / 4095 / g * 1e6;
  console.log(`${name}: ${f(g, 5)} V/V, 0 V in -> ${f(z)} V = code ${f(z / V33 * 4095)}; pin 0..3.3 V = input ${f(-z / g, 4)} .. ${f((V33 - z) / g, 4)} V;`,
    `uv_per_code ${f(uv)} , zero_code ${f(z / V33 * 4095, 5)}; one code = ${f(uv / 1000, 3)} mV`);
  console.log(`   ADC noise of 0.9 codes RMS (measured on the G431 board, docs/CHIP.md) = ${f(0.9 * uv / 1000, 2)} mV at the input`);
}

// The amplifiers cannot reach their rails: 0.1 V typical, 0.3 V maximum (TLV3542, 1 kOhm load).
for (const s of [0.1, 0.3]) console.log(`with ${s} V lost at a rail: input ${f((VNEG + s) / k, 3)} .. ${f((V33 - s - 1.65) / k, 3)} V`);

// Protection: BAV199 to +3.3 V and to the negative rail.
for (const v of [15, 50, 100]) {
  const i = (v - V33 - 0.9) / Rt;
  console.log(`+${v} V at the input: ${f(i * 1e6, 3)} uA through the diode, ${f(v * v / (Rt + Rb) * 1e3, 3)} mW in the divider, ${f((v - V33 - 0.9) / 2, 3)} V on each 453k`);
}
const low = chain(-100, {}, [0, 0, 0]);
const v1c = VNEG, a1c = (v1c / Ra + V33 / Rp) / (1 / Ra + 1 / Rp) * (1 + Rf / Rg);
console.log(`-100 V: the tap stops near ${f(VNEG - 0.9, 3)} V (unclamped ${f(low.v1, 3)} V), U1B goes no lower than ${f(a1c, 3)} V (pin limit -0.3 V)`);

// The errors before a calibration: offset +-10 mV of each amplifier, 1 % R1 and R2, 0.1 % R3, R5 to R8 and R10 to R12.
let worst = { z1: 0, z5: 0, g1: 0, g5: 0 };
let seed = 1; const rnd = () => ((seed = seed * 16807 % 2147483647) / 2147483647) * 2 - 1;
for (let n = 0; n < 20000; n++) {
  const t = (x, p) => x * (1 + rnd() * p);
  const r = { Rt: t(Rt, 0.01), Rb: t(Rb, 0.001), Ra: t(Ra, 0.001), Rp: t(Rp, 0.001), Rf: t(Rf, 0.001), Rg: t(Rg, 0.001),
    Rf5: t(Rf5, 0.001), Rup: t(Rup, 0.001), Rdn: t(Rdn, 0.001) };
  const off = [rnd() * 0.01, rnd() * 0.01, rnd() * 0.01];
  const z = chain(0, r, off), o = chain(1, r, off);
  worst = { z1: Math.max(worst.z1, Math.abs(z.a1 - zero.a1) / g1), z5: Math.max(worst.z5, Math.abs(z.a5 - zero.a5) / g5),
    g1: Math.max(worst.g1, Math.abs((o.a1 - z.a1) / g1 - 1)), g5: Math.max(worst.g5, Math.abs((o.a5 - z.a5) / g5 - 1)) };
}
console.log(`without calibration, worst of 20000 trials: zero off by ${f(worst.z1, 2)} V (x1), ${f(worst.z5, 2)} V (x5); scale off by ${f(worst.g1 * 100, 2)} % (x1), ${f(worst.g5 * 100, 2)} % (x5)`);

// Bandwidth: amplifiers (GBW 90 MHz, 200 MHz at gain 1) and the node P with about 5 pF of stray capacitance.
const bw = (...x) => 1 / Math.sqrt(x.reduce((s, v) => s + 1 / v ** 2, 0));
const poleP = 1 / (2 * Math.PI * par(Ra, Rp) * 5e-12), pole5 = 90e6 / g5 * k;   // 90 MHz / noise gain of U3
const noiseGain5 = 1 + Rf5 / par(Rup, Rdn);
console.log(`bandwidth, estimate: x1 ${f(bw(200e6, poleP, 90e6 / (1 + Rf / Rg)) / 1e6, 2)} MHz, x5 ${f(bw(200e6, poleP, 90e6 / (1 + Rf / Rg), 90e6 / noiseGain5) / 1e6, 2)} MHz; sample rate 5.3 MS/s: half of it is 2.65 MHz`);

// Currents from the supplies (5.2 mA typical per amplifier).
const iNeg = 4 * 5.2 + 2 * (V33 - VNEG) / (Ra + Rp) * 1e3, i33 = 6 * 5.2 + 2 * 3 + 0.5;
console.log(`-1.8 V rail: up to ${f(iNeg, 2)} mA (TPS60403: 60 mA); 3.3 V: about ${f(i33, 2)} mA from the board`);
