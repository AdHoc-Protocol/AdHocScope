// Calculation of the front end with the values of the drawings and of ANALOG.md: node docs/hardware/calc.mjs
// All of it is calculated from datasheets, not measured. If you change a value on a drawing, change it here.
const par = (...r) => 1 / r.reduce((s, x) => s + 1 / x, 0);
const f = (x, n = 3) => Number(x.toPrecision(n));
const rss = (...x) => Math.hypot(...x);

console.log('=== Variant B ( and C ): the divider');
const Rt = 475e3 + 475e3, Rb = 49.9e3, k = Rb / (Rt + Rb);
const Ct = 12e-12, Cb = Ct * Rt / Rb;
console.log('input, kOhm', f((Rt + Rb) / 1e3, 4), ' division 1 :', f(1 / k, 4),
  ' lower capacitor in all, pF', f(Cb * 1e12), ' input capacitance of the divider, pF', f(1e12 * Ct * Cb / (Ct + Cb)));

// the summing node P: output of the first stage, the DAC, minus 1.8 V
const Rs = 4.99e3, Rd = 1e3 + 3.92e3, Rn = 22e3 + 24.9e3, Vneg = -1.79;
const g = 1 / Rs + 1 / Rd + 1 / Rn, a = 1 / Rs / g, b = 1 / Rd / g, c = 1 / Rn / g;
const Rp = 1 / g;
console.log('P = ', f(a), '* V1 +', f(b), '* Vdac', f(c * Vneg), 'V;  resistance of the node', f(Rp), 'Ohm');

const string = [499, 249, 150, 100], sum = string.reduce((x, y) => x + y);
const G2 = [1, 2, 3].map(i => sum / string.slice(i).reduce((x, y) => x + y, 0));
const G1 = [1, (1800 + 200) / 200];
console.log('gains: first stage', G1, ' second', G2.map(x => f(x, 4)));

const GBW = 90e6, pole = 1 / (2 * Math.PI * Rp * 5e-12);     // 5 pF - stray capacitance of node P, an estimate
console.log('pole of node P, MHz', f(pole / 1e6));
console.log('\nG1 G2  total  input +-V bandw. MHz noise mV rms step mV Vdac for the middle');
for (const g1 of G1) for (const g2 of G2) {
  const total = a * g1 * g2, full = 1.65 / (total * k);
  const bw1 = g1 === 1 ? 200e6 : GBW / g1, bw2 = GBW / g2 > 100e6 ? 100e6 : GBW / g2;
  const bw = 1 / Math.sqrt(1 / bw1 ** 2 + 1 / bw2 ** 2 + 1 / pole ** 2);
  const e1 = rss(7.5e-9, 4.1e-9);                           // the op-amp and the 1k resistor before it
  const e2 = rss(7.5e-9, Math.sqrt(4 * 1.38e-23 * 300 * Rp)) / (a * g1);
  const noise = rss(rss(e1, e2) / k * Math.sqrt(1.57 * bw), Math.sqrt(1.38e-23 * 300 / Cb) / k);
  const dac = (1.65 / g2 - c * Vneg) / b;
  console.log(String(g1).padEnd(3), String(f(g2, 2)).padEnd(3), String(f(total)).padEnd(6), String(f(full)).padEnd(9),
    String(f(bw / 1e6, 2)).padEnd(11), String(f(noise * 1e3, 2)).padEnd(11), String(f(2 * full / 4096 * 1e3, 2)).padEnd(7), f(dac));
}
console.log('where the zero lands on the ADC at the ends of the DAC ( 0.2 and 3.1 V ):');
for (const g2 of G2) console.log('  G2 =', f(g2, 2), ' from', f(g2 * (b * 0.2 + c * Vneg), 2), 'to', f(g2 * (b * 3.1 + c * Vneg), 3), 'V');

console.log('\n=== Variant C, relay in the :1 position ( AD8066 follower, no divider )');
for (const g1 of G1) for (const g2 of G2) {
  const total = a * g1 * g2, full = 1.65 / total;
  const bw = 1 / Math.sqrt(1 / (GBW / g1) ** 2 * (g1 > 1) + 1 / (GBW / g2) ** 2 + 1 / pole ** 2);
  const noise = rss(7e-9, rss(7.5e-9, 4.1e-9), rss(7.5e-9, 6.4e-9) / (a * g1)) * Math.sqrt(1.57 * bw);
  console.log('  input +-', f(full), 'V  noise', f(noise * 1e6, 2), 'uV rms  step', f(2 * full / 4096 * 1e6, 2), 'uV');
}

console.log('\n=== Variant A: no chips, the gain is inside the chip');
const At = 453e3 + 453e3, Ab = 88.7e3 + 11.7e3, ak = Ab / (At + Ab);
console.log('input, kOhm', f((At + Ab) / 1e3, 4), ' Vtap = ', f(ak), '* Vin +', f(1 - ak), '* Vdac',
  ' lower capacitor in all, pF', f(22 * At / Ab), ' input capacitance, pF', f(22 * (22 * At / Ab) / (22 + 22 * At / Ab)));
for (const G of [1, 2, 4, 8, 16, 32, 64]) {
  const bw = 13e6 / G;                                      // gain bandwidth of the op-amp in the chip
  const noise = rss(90e-9 * Math.sqrt(1.57 * bw), Math.sqrt(1.38e-23 * 300 / 200e-12)) / ak;
  console.log('  x' + String(G).padEnd(3), 'input +-', String(f(1.65 / G / ak)).padEnd(6), 'V  Vdac', f(1.65 / G / (1 - ak)),
    'V  bandwidth', f(bw / 1e6, 2), 'MHz  noise', f(noise * 1e3, 2), 'mV rms  step', f(3.3 / G / ak / 4096 * 1e3, 2), 'mV');
}
console.log('pin leakage of 150 nA ( datasheet maximum ) gives at the input, mV', f(150e-9 * par(At, Ab) / ak * 1e3));

console.log('\n=== Other');
console.log('AC input with 100 nF: cut-off, Hz', f(1 / (2 * Math.PI * 1e6 * 100e-9)));
console.log('TPS72301 34.0k / 66.5k: output, V', f(-1.186 * (1 + 34 / 66.5)));
console.log('output to the ADC, 49.9 Ohm + 100 pF: cut-off, MHz', f(1 / (2 * Math.PI * 49.9 * 100e-12) / 1e6));
console.log('sampling of 2.5 clocks at 42.5 MHz, ns', f(2.5 / 42.5e6 * 1e9),
  ' time constants ( 49.9 Ohm into 100 + 5 pF )', f(2.5 / 42.5e6 / (49.9 * 105e-12), 2));
