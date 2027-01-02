// src/math.ts
var j = Math, pt = j.PI, R = j.abs, sr = j.floor, i = j.round, a = j.fround, o = j.ceil, s = j.min, c = j.max, l = j.pow, u = j.sqrt, d = j.sign, f = j.log10, p = j.log2, m = 1e400, h = (e, t = 1) => j.sinh(e) * t, g = (e, t = 1) => j.asinh(e / t);
function _(e, t, n) {
	return s(c(e, t), n);
}
function v(e, t = 0) {
	if (Number.isInteger(e)) return e;
	let n = 10 ** t;
	return i(e * n * (1 + 2 ** -52)) / n;
}
var y = /* @__PURE__ */ new Map();
function b(e) {
	let [t, n = "0"] = ("" + e).split("e");
	return c(0, (t.split(".")[1] ?? "").length - +n);
}
var x = /\.\d*?(?=9{6,}|0{6,})/gm;
function S(e) {
	if (Number.isInteger(e) || y.has(e)) return e;
	let t = `${e}`, n = t.match(x);
	if (n == null) return e;
	if (t.indexOf("e-") != -1) {
		let [e, n] = t.split("e");
		return +`${S(+e)}e${n}`;
	}
	return v(e, n[0].length - 1);
}
function C(e, t, n, r) {
	return r ? S(e(S(t / n)) * n) : e(t / n) * n;
}
function w(e, t, n = !0) {
	return C(v, e, t, n);
}
function T(e, t, n = !0) {
	return C(o, e, t, n);
}
function E(e, t, n = !0) {
	return C(sr, e, t, n);
}
// src/utils.ts
function D(e) {
	return typeof e == "function" ? e : () => e;
}
var O = () => {}, k = (e) => e, A = (e, t) => t, ee = (e) => void 0, e = (e) => !0, te = [], ne = [void 0, void 0];
function re(e) {
	throw Error("uPlot: " + e);
}
function ie(e) {
	return Object.keys(e);
}
var ae = (e) => typeof e == "string", oe = queueMicrotask;
function se(e, t = 1024) {
	let n = /* @__PURE__ */ new Map();
	return (r) => {
		let i = n.get(r);
		return i === void 0 && (n.size >= t && n.clear(), n.set(r, i = e(r))), i;
	};
}
function M(e) {
	if (e == null) return !1;
	let t = e.constructor;
	return t === void 0 || t === Object;
}
function ce(e) {
	if (Array.isArray(e)) {
		let t = e.find((e) => e != null);
		if (Array.isArray(t) || M(t)) {
			let t = Array(e.length);
			for (let n = 0; n < e.length; n++) t[n] = ce(e[n]);
			return t;
		}
		return e.slice();
	}
	if (M(e)) {
		let t = {};
		for (let n in e) Object.hasOwn(e, n) && n !== "__proto__" && (t[n] = ce(e[n]));
		return t;
	}
	return e;
}
function le(e, ...t) {
	for (let n of t) {
		if (n === void 0) continue;
		let t = n;
		for (let n in t) if (Object.hasOwn(t, n) && n !== "__proto__") {
			let r = e[n], i = t[n];
			M(r) && M(i) ? le(r, i) : e[n] = ce(i);
		}
	}
	return e;
}
// src/data.ts
var ue = (e, t = NaN) => e != null && e === e && e !== t;
function N(e, t, n = 0, r = t.length - 1) {
	for (; 1 < r - n;) {
		let i = n + r >> 1;
		t[i] < e ? n = i : r = i;
	}
	return e - t[n] <= t[r] - e ? n : r;
}
var de = /* @__PURE__ */ new Float64Array(2);
function fe(e, t, n, r, i, a, o, s = NaN) {
	let c = 1e400, l = -1e400;
	if (r != 0) {
		let u = t, d = n;
		for (; u <= d && !P(e[a + u & o], i, s);) u++;
		for (; d >= u && !P(e[a + d & o], i, s);) d--;
		let f = e[a + u & o], p = e[a + d & o];
		u <= d && P(f, i, s) && P(p, i, s) && (c = r == 1 ? f : p, l = r == 1 ? p : f);
	} else for (let r = t; r <= n; r++) {
		let t = e[a + r & o];
		t != null && (!i || t > 0) && (t < c && t !== s && (c = t), t > l && t !== s && (l = t));
	}
	de[0] = c, de[1] = l;
}
function P(e, t, n) {
	return ue(e, n) && (!t || e > 0);
}
function pe(e) {
	for (let t = 1; t < e.length; t++) if (e[t] < e[t - 1]) return !1;
	return !0;
}
function me(e, t) {
	let n = [];
	for (let r = 0, i = 0; r < e.length || i < t.length;) {
		let a = i == t.length || r < e.length && e[r] <= t[i] ? e[r++] : t[i++];
		(n.length == 0 || a !== n[n.length - 1]) && n.push(a);
	}
	return n;
}
function F(e, t, n) {
	for (let r = 0, i = -1; r < t.length; r++) {
		let a = t[r];
		if (a <= i) continue;
		let o = a - 1;
		for (; 0 <= o && e[o] == null;) e[o--] = null;
		for (o = a + 1; o < n && e[o] == null;) e[i = o++] = null;
	}
}
function he([e, ...t]) {
	let n = Array.from(e, (e, t) => t);
	return n.sort((t, n) => e[t] - e[n]), [n.map((t) => e[t]), ...t.map((e) => n.map((t) => e[t]))];
}
// src/range.ts
function ge(e, t, n, r, i = [0, 0]) {
	n == 2 && (r = !0);
	let a = d(e), s = d(t);
	e == t && (a == -1 ? (e *= n, t /= n) : (e /= n, t *= n));
	let c = n == 10 ? f : p, u = c(R(e)), m = c(R(t)), h = a == 1 ? sr(u) : o(u), g = s == 1 ? o(m) : sr(m), _ = l(n, h), y = l(n, g);
	return n == 10 && (h < 0 && (_ = v(_, -h)), g < 0 && (y = v(y, -g))), r ? (e = _ * a, t = y * s) : (e = E(e, l(n, sr(u)), !1), t = T(t, l(n, sr(m)), !1)), i[0] = e, i[1] = t, i;
}
function _e(e, t, n, r, i = [0, 0]) {
	let a = ge(e, t, n, r, i);
	return e == 0 && (a[0] = 0), t == 0 && (a[1] = 0), a;
}
var et = .1, tt = {
	mode: "within-pad",
	pad: et
}, nt = {
	pad: 0,
	soft: void 0,
	mode: "never"
}, rt = {
	min: nt,
	max: nt
};
function it(e, t, n, r, i = [0, 0]) {
	return i[0] = e, i[1] = t, at(i, n, r), i;
}
function at(e, t, n) {
	let r = e[0], i = e[1];
	typeof t == "number" && (nt.pad = t, nt.soft = n ? 0 : void 0, nt.mode = n ? "within-pad" : "never", t = rt);
	let a = t.min, o = t.max, u = a.pad ?? 0, d = o.pad ?? 0, p = a.hard ?? -1e400, h = o.hard ?? 1e400, g = a.soft ?? 1e400, _ = o.soft ?? -1e400, y = a.mode ?? "never", b = o.mode ?? "never", x = i - r, S = c(R(r), R(i)), C = R(f(S) - f(x));
	(x < 1e-24 || 10 < C) && (x = 0, r == 0 || i == 0) && (x = 1e-24, y == "beyond-pad" && g != 1e400 && (u = 0), b == "beyond-pad" && _ != -1e400 && (d = 0));
	let w = x || S || 1e3, D = l(10, sr(f(w))), O = v(E(r - w * (x == 0 ? r == 0 ? .1 : 1 : u), D / 10), 24), k = r >= g && (y == "always" || y == "within-pad" && O <= g || y == "beyond-pad" && g <= O) ? g : m, A = c(p, O < k && r >= k ? k : s(k, O)), ee = v(T(i + w * (x == 0 ? i == 0 ? .1 : 1 : d), D / 10), 24), j = i <= _ && (b == "always" || b == "within-pad" && _ <= ee || b == "beyond-pad" && ee <= _) ? _ : -m, te = s(h, _ < ee && i <= j ? j : c(j, ee));
	return A == te && A == 0 && (te = 100), e[0] = A, e[1] = te, e;
}
function ot(e) {
	return e[0] === e[0] && e[1] === e[1];
}
function st(e, t) {
	return t;
}
function ct(e, t) {
	return ot(t) ? at(t, et, !0) : ne;
}
function lt(e, t, n) {
	return ot(t) ? ge(t[0], t[1], e.scales[n].log, !0, t) : ne;
}
function ut(e, t, n) {
	return ot(t) ? _e(t[0], t[1], e.scales[n].log, !0, t) : ne;
}
function dt(e, t, n) {
	return n / 10;
}
// src/axis.ts
function I(e, t, n, r) {
	let i = [], a = r.map(b);
	for (let o = t; o < n; o++) {
		let t = R(o), n = v(l(e, o), t);
		for (let s = 0; s < r.length; s++) {
			let c = (0 <= o ? 0 : t) + (a[s] <= o ? 0 : a[s]), l = e == 10 ? +`${r[s]}e${o}` : v(r[s] * n, c);
			i.push(l), y.set(l, c);
		}
	}
	return i;
}
var ft = (e) => e % 1 == 0, L = [
	1,
	2,
	2.5,
	5
], t = I(10, -32, 0, L), n = I(10, 0, 32, L), mt = n.filter(ft), ht = t.concat(n);
function gt(e, t, n, r, i, a) {
	let o = c(R(e), R(t)), s = o == 0 ? 1 : sr(f(o)) + 1, l = t - e;
	a[0] = a[1] = 0;
	for (let e = N(i / r * l, n); e < n.length; e++) {
		let t = n[e], o = r * t / l;
		if (i <= o && s + (t < 5 ? y.get(t) ?? b(t) : 0) <= 17) {
			a[0] = t, a[1] = o;
			break;
		}
	}
	return a;
}
function _t(e, t, n, r, i, a, o, s = []) {
	let c = 0, l = y.get(i) ?? b(i);
	for (let e = o ? n : v(T(n, i), l); e <= r;) {
		s[c++] = Object.is(e, -0) ? 0 : e;
		let t = v(e + i, l);
		if (t <= e) break;
		e = t;
	}
	return s.length = c, s;
}
function en(e, t, n, r, i, a, o, s = []) {
	let c = 0;
	if (!(0 < n)) return s.length = 0, s;
	let u = e.scales[e.axes[t].scale].log || 10, d = tn(l(u, sr((u == 10 ? f : p)(n))), u), m = d, h = tn(d * u, u);
	do
		m >= n && (s[c++] = m), m += d, u == 10 && !y.has(m) && (m = v(m, y.get(d))), m >= h && (d = m, h = tn(d * u, u));
	while (m <= r);
	return s.length = c, s;
}
function tn(e, t) {
	return t == 10 ? ht[N(e, ht)] : e;
}
function nn(e, t, n, r, i, a, o, s = []) {
	let l = e.scales[e.axes[t].scale].asinh || 1, u = r >= 0 && n <= 0, d = 0;
	if (n < -l) {
		let i = en(e, t, c(l, -r), -n, 0, 0, !1, rn);
		for (let e = i.length - 1; e >= 0; e--) s[d++] = -i[e];
	} else s[d++] = -l;
	if (u && (s[d++] = 0), r > l) {
		let i = en(e, t, c(l, n), r, 0, 0, !1, rn);
		for (let e = 0; e < i.length; e++) s[d++] = i[e];
	} else s[d++] = l;
	return s.length = d, s;
}
var rn = [], an = /./, on = /[12357]/, sn = /[125]/, cn = /1/, ln = se((e) => e.toExponential()[+(e < 0)]);
function un(e, t, n, r, i, a) {
	let o = e.length;
	for (let s = 0; s < o; s++) {
		let c = e[s];
		a[s] = t == "asinh" && c == 0 || (i ? o - 1 - s : s) % r == 0 && n.test(ln(c)) ? c : void 0;
	}
	return a.length = o, a;
}
function dn(e, t, n, r, i, a = []) {
	let s = e.axes[n], c = s.scale, l = s._space, u = e.scales[c].distr, d = (t) => e.valToPos(t, c), f = d(10), p = d(9) - f >= l ? an : d(7) - f >= l ? on : d(5) - f >= l ? sn : cn;
	if (p == cn) {
		let e = R(d(1) - f);
		if (e < l) return un(t, u, p, o(l / e), !0, a);
	}
	return un(t, u, p, 1, !1, a);
}
function fn(e, t, n, r, i, a = []) {
	let s = e.axes[n], c = s.scale, l = s._space, u = R(e.valToPos(1, c) - e.valToPos(2, c));
	return u < l ? un(t, "log", an, o(l / u), !0, a) : t;
}
var pn = new Intl.NumberFormat(), mn = (e) => pn.format(e), hn = se(mn);
function gn(e, t, n, r, i, a = []) {
	if (i !== void 0 && 0 < i && i < .001) return function(e, t, n) {
		let r = _n(s(y.get(t) ?? b(t), 20)), i = sr(f(t));
		for (let t = 0; t < e.length; t++) {
			let a = e[t];
			n[t] = a === void 0 ? "" : a == 0 || R(a) >= .001 ? r.format(a) : Number(a.toPrecision(s(17, c(1, sr(f(R(a))) - i + 2)))).toExponential();
		}
		return n.length = e.length, n;
	}(t, i, a);
	for (let e = 0; e < t.length; e++) {
		let n = t[e];
		a[e] = n === void 0 ? "" : hn(n);
	}
	return a.length = t.length, a;
}
var _n = se((e) => new Intl.NumberFormat(void 0, { maximumFractionDigits: e }));
function er(e) {
	let t = /* @__PURE__ */ new WeakMap();
	return (n, r, i, a, o, s) => {
		let c = t.get(s);
		if (c === void 0) t.set(s, c = {
			splits: [],
			incr: NaN
		});
		else if (o === c.incr && function(e, t) {
			if (e.length != t.length) return !1;
			for (let n = 0; n < e.length; n++) if (e[n] !== t[n]) return !1;
			return !0;
		}(r, c.splits)) return s;
		c.splits.length = r.length;
		for (let e = 0; e < r.length; e++) c.splits[e] = r[e];
		return c.incr = o, e(n, r, i, a, o, s);
	};
}
function tr(e, t) {
	let n = 0, r = 0;
	return e = e.replace(/(\d+)px/, (e, a) => (r = +a, (n = i(r * t)) + "px")), [
		e,
		n,
		r
	];
}
function nr(e, t) {
	e.show && (rr(e._font, t), rr(e._labelFont, t));
}
function rr(e, t) {
	let n = i(e[2] * t);
	e[0] = e[0].replace(/[0-9.]+px/, n + "px"), e[1] = n;
}
var ir = {
	top: 0,
	right: 1,
	bottom: 2,
	left: 3
}, ar = [
	"top",
	"right",
	"bottom",
	"left"
];
function or(e, t, n) {
	let r = ir[t];
	return (n[r + 1 & 3] || n[r + 3 & 3]) && !n[r] ? i(50 / (r & 1 ? 2 : 3)) : 0;
}
// src/date.ts
var r = [
	"January",
	"February",
	"March",
	"April",
	"May",
	"June",
	"July",
	"August",
	"September",
	"October",
	"November",
	"December"
], cr = [
	"Sunday",
	"Monday",
	"Tuesday",
	"Wednesday",
	"Thursday",
	"Friday",
	"Saturday"
], lr = (e) => e.slice(0, 3), ur = {
	MMMM: r,
	MMM: r.map(lr),
	WWWW: cr,
	WWW: cr.map(lr)
}, dr = (e) => (e < 10 ? "0" : "") + e, fr = [
	0,
	31,
	59,
	90,
	120,
	151,
	181,
	212,
	243,
	273,
	304,
	334
], z = (e) => e % 4 == 0 && (e % 100 != 0 || e % 400 == 0), pr = (e) => e.getHours() >= 12, B = {
	YYYY: (e) => e.getFullYear(),
	YY: (e) => (e.getFullYear() + "").slice(2),
	MMMM: (e, t) => t.MMMM[e.getMonth()],
	MMM: (e, t) => t.MMM[e.getMonth()],
	MM: (e) => dr(e.getMonth() + 1),
	M: (e) => e.getMonth() + 1,
	DD: (e) => dr(e.getDate()),
	D: (e) => e.getDate(),
	WWWW: (e, t) => t.WWWW[e.getDay()],
	WWW: (e, t) => t.WWW[e.getDay()],
	HH: (e) => dr(e.getHours()),
	H: (e) => e.getHours(),
	h: (e) => {
		let t = e.getHours();
		return t == 0 ? 12 : t > 12 ? t - 12 : t;
	},
	AA: (e) => pr(e) ? "PM" : "AM",
	aa: (e) => pr(e) ? "pm" : "am",
	a: (e) => pr(e) ? "p" : "a",
	mm: (e) => dr(e.getMinutes()),
	m: (e) => e.getMinutes(),
	ss: (e) => dr(e.getSeconds()),
	s: (e) => e.getSeconds(),
	fff: (e) => ((e) => (e < 10 ? "00" : e < 100 ? "0" : "") + e)(e.getMilliseconds())
};
function mr(e, t = ur) {
	let n = [];
	for (let t of e.matchAll(/\{([a-z]+)\}|[^{]+|\{/gi)) n.push(t[1] !== void 0 && Object.hasOwn(B, t[1]) ? B[t[1]] : t[0]);
	return (e) => {
		let r = "";
		for (let i = 0; i < n.length; i++) {
			let a = n[i];
			r += typeof a == "string" ? a : a(e, t);
		}
		return r;
	};
}
var hr = new Intl.DateTimeFormat().resolvedOptions().timeZone, V = /* @__PURE__ */ new Map(), H = 864e5, gr = 1024, _r = /GMT(?:([+\-\u2212])(\d+):(\d+)(?::(\d+))?)?/;
function ei(e, t) {
	let n = e.format(t), r = _r.exec(n);
	if (r == null) throw Error("uPlot.tzDate: unexpected date format: " + n);
	return r[1] === void 0 ? 0 : (r[1] == "+" ? -1 : 1) * (60 * r[2] + +r[3] + (r[4] === void 0 ? 0 : r[4] / 60));
}
var U = class e extends Date {
	tz = void 0;
	#e = void 0;
	#t = 0;
	constructor(t) {
		super(t), t instanceof e && (this.tz = t.tz, this.#e = t.#e, this.#t = t.#t);
	}
	setTimeZone(e) {
		this.tz = e || hr;
		let t = this.getTime();
		return this.#t = e === "UTC" || e === "Etc/UTC" ? 0 : function(e, t) {
			let n = function(e) {
				let t = V.get(e);
				if (t === void 0) {
					let n = new Intl.DateTimeFormat("en-US", {
						hour: "numeric",
						timeZoneName: "longOffset",
						timeZone: e
					});
					V.set(e, t = {
						format: n.format.bind(n),
						days: /* @__PURE__ */ new Map()
					});
				}
				return t;
			}(e), r = Math.floor(t / H), i = n.days.get(r);
			if (i === void 0) {
				let e = ei(n, r * H);
				n.days.size >= gr && n.days.clear(), n.days.set(r, i = e == ei(n, r * H + H - 1) ? e : NaN);
			}
			return i === i ? i : ei(n, t);
		}(this.tz, t), this.#e = /* @__PURE__ */ new Date(t - this.#t * 6e4), this;
	}
	getFullYear() {
		return this.#e === void 0 ? super.getFullYear() : this.#e.getUTCFullYear();
	}
	getMonth() {
		return this.#e === void 0 ? super.getMonth() : this.#e.getUTCMonth();
	}
	getDate() {
		return this.#e === void 0 ? super.getDate() : this.#e.getUTCDate();
	}
	getHours() {
		return this.#e === void 0 ? super.getHours() : this.#e.getUTCHours();
	}
	getMinutes() {
		return this.#e === void 0 ? super.getMinutes() : this.#e.getUTCMinutes();
	}
	getSeconds() {
		return this.#e === void 0 ? super.getSeconds() : this.#e.getUTCSeconds();
	}
	getMilliseconds() {
		return this.#e === void 0 ? super.getMilliseconds() : this.#e.getUTCMilliseconds();
	}
	getDay() {
		return this.#e === void 0 ? super.getDay() : this.#e.getUTCDay();
	}
	getTimezoneOffset() {
		return this.#e === void 0 ? super.getTimezoneOffset() : this.#t;
	}
};
function ti(e, t) {
	return new U(e).setTimeZone(t);
}
function ni(e, t) {
	let n = e instanceof U ? e.tz || hr : void 0, r = t === 4 ? e.getDate() - 1 : t === 5 ? function(e) {
		let t = e.getMonth();
		return fr[t] + (t > 1 && z(e.getFullYear()) ? 1 : 0) + e.getDate();
	}(e) - 1 : 0, i = e.getTime() - (e.getMilliseconds() + e.getSeconds() * 1e3 + e.getMinutes() * 6e4 + e.getHours() * 36e5 + r * 24 * 36e5), a = n === void 0 ? new Date(i) : ti(i, n), o = a.getHours() * 60 + a.getMinutes();
	if (o == 0) return a;
	let s = i + (o > 720 ? 1440 - o : -o) * 6e4, c = n === void 0 ? new Date(s) : ti(s, n);
	return o <= 720 && c.getHours() >= 12 ? a : c;
}
// src/strings.ts
var ri = "width", ii = "height", ai = "bottom", oi = "left", si = "right", ci = "mousemove", li = "mouseleave", ui = "dblclick", di = "xrange", fi = "change", pi = "dppxchange", mi = "uplot", hi = "u-hz", gi = "u-vt", _i = "u-title", ea = "u-wrap", ta = "u-under", na = "u-slide", ra = "u-over", ia = "u-probe", aa = "u-axis", oa = "u-off", sa = "u-cursor-x", ca = "u-cursor-y", la = "u-cursor-pt", ua = "u-legend", da = "u-inline", fa = "u-series", pa = "u-marker", ma = "u-label", ha = "u-value", ga = "{YYYY}", _a = "\n" + ga, eo = "{M}/{D}", to = "\n" + eo, W = to + "/{YY}", no = "{aa}", ro = "{h}:{mm}" + no, io = "\n" + ro, ao = ":{ss}", oo = 256, so = /* @__PURE__ */ new WeakMap();
function G(e) {
	let t = so.get(e);
	return t === void 0 && so.set(e, t = se(e, oo)), t;
}
function K(e) {
	let t = e * 1e3, n = t * 60, r = n * 60, a = r * 24, o = a * 30, s = a * 365, c = (e == 1 ? I(10, 0, 3, L).filter(ft) : I(10, -3, 0, L)).concat([
		t,
		t * 5,
		t * 10,
		t * 15,
		t * 30,
		n,
		n * 5,
		n * 10,
		n * 15,
		n * 30,
		r,
		r * 2,
		r * 3,
		r * 4,
		r * 6,
		r * 8,
		r * 12,
		a,
		a * 2,
		a * 3,
		a * 4,
		a * 5,
		a * 6,
		a * 7,
		a * 8,
		a * 9,
		a * 10,
		a * 15,
		o,
		o * 2,
		o * 3,
		o * 4,
		o * 6,
		s,
		s * 2,
		s * 5,
		s * 10,
		s * 25,
		s * 50,
		s * 100
	]), l = [
		[
			s,
			ga,
			void 0,
			void 0,
			void 0,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			a * 28,
			"{MMM}",
			_a,
			void 0,
			void 0,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			a,
			eo,
			_a,
			void 0,
			void 0,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			r,
			"{h}" + no,
			W,
			void 0,
			to,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			n,
			ro,
			W,
			void 0,
			to,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			t,
			ao,
			W + " " + ro,
			void 0,
			to + " " + ro,
			void 0,
			io,
			void 0,
			1
		],
		[
			e,
			ao + ".{fff}",
			W + " " + ro,
			void 0,
			to + " " + ro,
			void 0,
			io,
			void 0,
			1
		]
	], u = 0;
	function d(e, t, n, r, i) {
		return t <= i && (t >= r && (e[u++] = t), t < t + n);
	}
	function f(e, t, n, r, i, a) {
		let o = t + T(n - t, r);
		for (; d(e, o, r, i, a);) o += r;
	}
	return {
		incrs: c,
		stamps: l,
		splitsFor: function(t) {
			let c = G(t), l = NaN, p = NaN;
			return (h, g, _, y, b, x, S, C = []) => {
				u = 0;
				let w = b <= r;
				if (w && l <= _ && _ < p) return f(C, l, v(i(_ / e) * e, 3), b, _, y), C.length = u, C;
				let T = b >= s, E = b >= o && b < s, D = b >= a && b < o, O = b > r && b < a, k = t(_), A = v(ni(k, T || E ? 5 : D ? 4 : 3).getTime() * e, 3);
				if (w) k.getTime() === i(_ / e) && (l = A, p = A + 23 * r), f(C, A, v(k.getTime() * e, 3), b, _, y);
				else if (D) {
					let t = b / a, r = -m;
					for (let i = A + b * sr((k.getDate() - 1) / t);; i += b) {
						let a = c(i), o = a.getHours() * 60 + a.getMinutes();
						if (o != 0) {
							let e = i + (o >= 720 ? 1440 - o : -o) * n, t = c(e);
							(o >= 720 || t.getDate() == a.getDate()) && (i = e, a = t);
						}
						if ((a.getDate() - 1) % t > 0 && (i = ni(a, 4).getTime() * e) > r && i - C[u - 1] < b * .7 && u--, i <= r || !d(C, i, b, _, y)) break;
						r = i;
					}
				} else if (E || T) {
					let t = E ? 32 : 366, n = E ? 4 : 5, r = (E ? b / o : b / s) * t * a, i = T ? A - k.getFullYear() % (b / s) * 365 * a : A;
					for (let t = i; t = ni(c(t), n).getTime() * e, d(C, t, r, _, y); t += r);
				} else if (O) {
					let e = b / r;
					for (let t = A + b * sr(k.getHours() / e); c(t).getHours() % e > 0 && (t += c(t - r).getHours() % e == 0 ? -r : r), d(C, t, b, _, y); t += b);
				}
				return C.length = u, C;
			};
		}
	};
}
var co = K(1), lo = K(.001);
function uo(e, t) {
	return e.map((e) => {
		let n = (n) => n === void 0 ? void 0 : t(e[8] == 0 ? n : e[1] + n);
		return [
			e[0],
			t(e[1]),
			n(e[2]),
			n(e[3]),
			n(e[4]),
			n(e[5]),
			n(e[6]),
			n(e[7])
		];
	});
}
function fo(e, t) {
	let n = G(e), r = /* @__PURE__ */ new Map();
	function i(e) {
		let t = r.get(e);
		return t === void 0 && r.set(e, t = se((t) => e(n(t)), oo)), t;
	}
	let a = /* @__PURE__ */ new WeakMap();
	return (e, r, o, s, c, l) => {
		let u = function(e, t) {
			for (let n = 0; n < e.length; n++) if (t >= e[n][0]) return e[n];
			return e[e.length - 1];
		}(t, c), d = a.get(l);
		d === void 0 && a.set(l, d = {
			incr: c,
			splits: [],
			labels: []
		});
		let f = d.incr == c ? d.splits.length : 0;
		d.incr = c;
		let p = 0, m = !1, h = NaN, g = NaN, _ = NaN, v = NaN, y = NaN, b = NaN;
		for (let e = 0; e < r.length; e++) {
			let t = r[e];
			if (t === void 0) {
				l[e] = void 0;
				continue;
			}
			for (; p < f && d.splits[p] < t;) p++;
			if (p < f && d.splits[p] === t && (e == 0 ? p == 0 : 0 < p && r[e - 1] !== void 0 && d.splits[p - 1] === r[e - 1])) {
				l[e] = d.labels[p], m = !1;
				continue;
			}
			let a = e - 1;
			for (; !m && 0 <= a && r[a] === void 0;) a--;
			if (!m && 0 <= a) {
				let e = n(r[a]);
				h = e.getFullYear(), g = e.getMonth(), _ = e.getDate(), v = e.getHours(), y = e.getMinutes(), b = e.getSeconds();
			}
			m = !0;
			let o = n(t), s = o.getFullYear(), c = o.getMonth(), x = o.getDate(), S = o.getHours(), C = o.getMinutes(), w = o.getSeconds(), T = s != h && u[2] || c != g && u[3] || x != _ && u[4] || S != v && u[5] || C != y && u[6] || w != b && u[7] || u[1];
			h = s, g = c, _ = x, v = S, y = C, b = w, l[e] = i(T)(t);
		}
		l.length = r.length, d.splits.length = d.labels.length = r.length;
		for (let e = 0; e < r.length; e++) d.splits[e] = r[e], d.labels[e] = l[e];
		return l;
	};
}
var po = "{YYYY}-{MM}-{DD} {h}:{mm}{aa}";
function mo(e, t) {
	let n = se((n) => t(e(n)), oo);
	return (e, t, r, i) => i === void 0 ? "--" : t == null || t !== t ? "" : n(t);
}
// src/ring.ts
var ho = class {
	head = 0;
	count = 0;
	appended = 0;
	prepended = 0;
	revision = 0;
	capacity;
	mask;
	x;
	#e = [];
	#t = 0;
	#n = 0;
	constructor(e) {
		(e < 2 || e & e - 1) && re("Ring capacity must be a power of two"), this.capacity = e, this.mask = e - 1, this.x = this.column(Float64Array);
	}
	column(e) {
		let t = new e(this.capacity);
		return this.#e.push(t), t;
	}
	get next() {
		return this.head + this.count & this.mask;
	}
	append(e) {
		this.count + this.#n === this.mask && (this.#n > 0 ? this.#n-- : (this.head = this.head + 1 & this.mask, this.count--));
		let t = this.next;
		return this.x[t] = e, this.count++, this.appended++, t;
	}
	reserve(e) {
		let t = this.mask - this.count;
		this.#t = e, this.#n = e < t ? e : t;
	}
	at(e) {
		return e < this.#t - this.#n ? -1 : this.head - this.#t + e & this.mask;
	}
	prepend() {
		let { x: e, mask: t, head: n } = this, r = this.#e, i = this.count > 0 ? e[n] : 1e400, a = i, o = 0;
		for (let s = 1; s <= this.#n; s++) {
			let c = n - s & t, l = e[c];
			if (!(l > 0 && l < i && l <= a)) continue;
			a = l, o++;
			let u = n - o & t;
			if (u !== c) for (let e = 0; e < r.length; e++) r[e][u] = r[e][c];
		}
		return this.head = n - o & t, this.count += o, this.prepended += o, this.#t = this.#n = 0, o;
	}
	changed() {
		this.revision++;
	}
	clear() {
		this.head = this.count = this.#t = this.#n = 0, this.revision++;
	}
}, 
// src/column.ts
go = { gapValue: NaN }, _o = [], es = [], ts = 1024, ns = /* @__PURE__ */ new WeakMap();
function rs(e, t) {
	let n = ns.get(e);
	return n === void 0 && ns.set(e, n = []), n[t / ts] ??= e.subarray(t, t + ts);
}
function is(e, t, n, r) {
	for (let i = n - n % ts; i < r; i += ts) t.set(rs(e, i), i);
}
var as = /* @__PURE__ */ new Set();
function os(e, t, n, r, i, a, o = 0) {
	let c = t.gapValue;
	if (!ArrayBuffer.isView(e)) {
		if (c !== c) return e;
		let t = es[o] ??= [];
		for (let o = i; o <= a; o++) {
			let i = n + o & r, a = e[i];
			t[i] = a === c ? null : a;
		}
		return t;
	}
	if (as.add(e.constructor), c !== c && e instanceof Float64Array) return e;
	let l = e.length, u = a - i + 1, d = _o[o];
	if ((d === void 0 || d.length < l) && (_o[o] = d = new Float64Array(l)), u <= 0) return d;
	let f = n + i & r, p = f + u;
	if (u < 64) for (let t = i; t <= a; t++) {
		let i = n + t & r;
		d[i] = e[i];
	}
	else 2 * u >= l ? d.set(e) : (is(e, d, f, s(p, l)), p > l && is(e, d, 0, p - l));
	if (c === c) for (let e = i; e <= a; e++) {
		let t = n + e & r;
		d[t] === c && (d[t] = NaN);
	}
	return d;
}
// src/live.ts
var ss = 8, cs = 25, ls = 15e3, us = class {
	edge = NaN;
	shown = NaN;
	newest = NaN;
	mark = NaN;
	at = 0;
	wait = 0;
	step = 0;
	jit = 0;
	seen = 0;
	odd = !1;
	moved = 0;
	sample(e, t, n) {
		let r = e - this.mark;
		if (!(0 <= r && r <= n)) {
			this.seen = 0, this.mark = this.newest = e, this.at = t;
			return;
		}
		this.newest = e;
		let i = t - this.at;
		if (r == 0 || i < ss) return;
		this.at = t, this.mark = e;
		let a = this.seen == 0 || this.seen == 1 && i * 3 < this.wait, o = !a && (i > this.wait * 3 + 50 || r > this.step * 4);
		if (o && this.seen == 2 && !this.odd) {
			this.odd = !0;
			return;
		}
		if (this.odd = !1, a || o) {
			this.wait = i, this.step = r, this.jit = 0, this.seen = 1;
			return;
		}
		let s = this.seen == 1 ? .5 : .2;
		this.jit += s * (R(i - this.wait) - this.jit), this.wait += s * (i - this.wait), this.step += s * (r - this.step), this.seen = 2;
	}
	reset() {
		this.seen = 0, this.mark = this.newest = NaN;
	}
	get on() {
		return this.seen == 2 && cs <= this.wait && this.wait <= ls;
	}
	get lag() {
		return this.step * (1.15 + s(.85, 2 * this.jit / this.wait));
	}
	expects(e, t) {
		return R(this.at + this.wait - e) < t;
	}
	stale(e) {
		return e - this.at > 4 * this.wait;
	}
	start(e, t) {
		this.edge = e, this.moved = t;
	}
	advance(e) {
		let t = this.step / this.wait, n = this.newest - this.lag + t * (e - this.at), r = n - this.edge, i = _(e - this.moved, 0, 100), a = r > 3 * this.step ? n : this.edge + t * i * _(1 + r / this.step, .5, 2);
		return this.moved = c(this.moved, e), this.edge = c(this.edge, s(a, this.newest));
	}
}, ds = /* @__PURE__ */ new Set(), q = 0, J = 0;
function fs(e) {
	e(J) || ds.delete(e);
}
function ps(e) {
	q = requestAnimationFrame(ps), J = e, ds.forEach(fs), ds.size == 0 && ms();
}
function ms() {
	cancelAnimationFrame(q), q = 0;
}
function hs(e) {
	ds.add(e), q ||= requestAnimationFrame(ps);
}
// src/dom.ts
var gs = typeof window < "u" ? window : void 0, _s = gs?.document, ec = 1, tc = void 0;
function nc() {
	!gs || tc !== void 0 && ec === gs.devicePixelRatio || (ec = gs.devicePixelRatio, tc?.removeEventListener(fi, nc), (tc = gs.matchMedia(`(min-resolution: ${ec - .001}dppx) and (max-resolution: ${ec + .001}dppx)`)).addEventListener(fi, nc), gs.dispatchEvent(new CustomEvent(pi)));
}
nc();
function rc(e, t) {
	t !== void 0 && e.classList.add(t);
}
function ic(e, t) {
	t !== void 0 && e.classList.remove(t);
}
function ac(e, t, n) {
	e.style[t] = n + "px";
}
function oc(e) {
	return typeof e == "object" && !!e && "nodeType" in e && e.nodeType === 1;
}
function sc(e, t, n, r) {
	let i = (n?.ownerDocument ?? _s ?? re("no DOM")).createElement(e);
	return t !== void 0 && (i.className = t), n?.insertBefore(i, r ?? null), i;
}
function cc(e, t) {
	return sc("div", e, t);
}
var lc = /* @__PURE__ */ new WeakMap();
function uc(e) {
	let t = lc.get(e);
	return t === void 0 && (t = {
		x: NaN,
		y: NaN,
		w: NaN,
		h: NaN,
		centered: !1,
		off: !1,
		bg: "",
		border: ""
	}, lc.set(e, t)), t;
}
var dc = [], fc = [];
function pc(e, t, n, r) {
	return (t & 8191) === t ? e[t] ??= n + t + r : n + t + r;
}
function mc(e, t, n, r, i, a) {
	let o = n < 0 || r < 0 || n > i || r > a;
	o !== t.off && e.classList.toggle(oa, t.off = o);
}
var hc = [];
function gc(e) {
	return e >= -16 && e < 8176 ? hc[e + 16] ??= e + "px" : e + "px";
}
function _c(e, t, n, r, i) {
	let a = uc(e);
	(t !== a.x || n !== a.y) && (t !== a.x && e.style.setProperty("--u-x", gc(a.x = t)), n !== a.y && e.style.setProperty("--u-y", gc(a.y = n)), mc(e, a, t, n, r, i));
}
function el(e, t, n, r, i) {
	let a = uc(e);
	(t !== a.x || n !== a.y) && (a.x = t, a.y = n, e.style.transform = n === 0 ? pc(dc, t, "translate(", "px,0px)") : pc(fc, n, "translate(0px,", "px)"), mc(e, a, t, n, r, i));
}
function tl(e, t, n) {
	let r = uc(e);
	(t !== r.bg || n !== r.border) && (r.bg = t, r.border = n, e.style.background = t, e.style.borderColor = n);
}
function nl(e, t, n, r) {
	let i = uc(e);
	(t !== i.w || n !== i.h || r !== i.centered) && (i.w = t, i.h = n, i.centered = r, e.style.width = t + "px", e.style.height = n + "px", e.style.marginLeft = r ? -t / 2 + "px" : "0", e.style.marginTop = r ? -n / 2 + "px" : "0");
}
var rl = [], il = [], al = 0, ol = 0;
function sl() {
	let e = rl, t = al;
	rl = il, il = e, al = ol = 0;
	for (let n = 0; n < t; n++) {
		let t = e[n];
		if (t !== void 0) {
			e[n] = void 0;
			try {
				t();
			} catch (e) {
				reportError(e);
			}
		}
	}
}
function cl(e) {
	let t = /* @__PURE__ */ new Map(), n;
	function r(e) {
		for (let n of e) t.get(n.target)?.(n.isIntersecting);
	}
	return {
		on(i, a) {
			typeof IntersectionObserver < "u" && (n ??= new IntersectionObserver(r, {
				rootMargin: e,
				scrollMargin: e
			}), t.set(i, a), n.observe(i));
		},
		off(e) {
			t.delete(e), n?.unobserve(e);
		}
	};
}
var ll = cl("200px"), ul = cl("1000px"), dl = { passive: !0 }, fl = {
	passive: !0,
	capture: !0
};
function pl(e, t, n, r) {
	t.addEventListener(e, n, typeof r == "object" ? r : r ? fl : dl);
}
// src/layer.ts
var ml = 64, hl = class {
	box;
	can;
	ctx;
	constructor(e, t) {
		let n = this.box = cc(na), r = this.can = sc("canvas");
		this.ctx = r.getContext("2d") ?? re("no canvas 2d context"), n.appendChild(r), e.insertBefore(n, t);
	}
	open(e, t, n, r, i, a) {
		let { box: s, can: c, ctx: l } = this, u = o(i / ml) * ml;
		c.width != u || c.height != r ? (c.width = u, c.height = r) : (l.setTransform(1, 0, 0, 1, 0, 0), l.clearRect(0, 0, u, r));
		let d = s.style, f = c.style;
		return d.display = "", d.left = e / a + "px", d.top = t / a + "px", d.width = n / a + "px", d.height = r / a + "px", f.width = u / a + "px", f.height = r / a + "px", f.transform = "", l.setTransform(1, 0, 0, 1, -e, -t), l;
	}
	slide(e) {
		this.can.style.transform = `translate3d(${-e}px,0,0)`;
	}
	hide() {
		let { box: e, can: t } = this;
		e.style.display = "none", t.width != 0 && (t.width = t.height = 0);
	}
}, 
// src/minMaxIndex.ts
gl = 5, _l = 32, eu = 10, tu = 1024;
function nu(e, t) {
	return e instanceof Float32Array || e instanceof Int16Array || e instanceof Uint16Array || e instanceof Int8Array || e instanceof Uint8Array || e instanceof Uint8ClampedArray ? new Float32Array(t) : new Float64Array(t);
}
var ru = /* @__PURE__ */ new WeakMap(), iu = /* @__PURE__ */ new WeakSet(), au = /* @__PURE__ */ new Float64Array(), ou = /* @__PURE__ */ new Uint8Array(), su = 0, Y = /* @__PURE__ */ new Float64Array(3);
function cu(e) {
	let t = ru.get(e);
	t !== void 0 && (t.dirty = !0, t.asked = -1);
}
function lu(e) {
	iu.add(e);
}
function uu(e, t, n) {
	let r = ru.get(e);
	if (r === void 0 || r.dirty || n >= r.len) return;
	let i = t >> gl, a = n >> gl;
	for (let t = i; t <= a; t++) ed(r, e, t);
	for (let e = r.m + i >> 1, t = r.m + a >> 1; t > 0; e >>= 1, t >>= 1) for (let n = t; n >= e && n > 0; n--) td(r, n);
	for (let e = t >> eu; e <= n >> eu; e++) nd(r, e);
}
function du(e, t, n = !1, r = go) {
	let i = e.length, a = r.gapValue, o = ru.get(e);
	if (o !== void 0 && !o.dirty && o.len == i && Object.is(o.gap, a)) return o;
	if (!(t * (iu.has(e) ? 16 : 2) < i)) {
		if (o === void 0 && (o = {
			len: 0,
			gap: a,
			m: 0,
			mn: au,
			mx: au,
			gp: ou,
			sgp: ou,
			dirty: !0,
			asked: -1
		}, ru.set(e, o)), !n && (o.asked == -1 || o.asked == su)) o.asked = su;
		else {
			if (o.len != i) {
				let t = c(1, i + _l - 1 >> gl);
				o.len = i, o.m = t, o.mn = nu(e, 2 * t), o.mx = nu(e, 2 * t), o.gp = new Uint8Array(2 * t), o.sgp = new Uint8Array((i >> eu) + 1);
			}
			if (o.gap = a, a === a) for (let t = 0; t < o.m; t++) ed(o, e, t);
			else (function(e) {
				return ArrayBuffer.isView(e) ? (as.add(e.constructor), !(e instanceof Float64Array)) : !1;
			})(e) ? function(e, t) {
				let n = gu ??= new Float64Array(ts);
				for (let r = 0; r < t.m; r += ts >> gl) {
					let i = r << gl;
					n.set(rs(e, i)), _u(n, i, t.len, r, s(t.m, r + (ts >> gl)), t.m, t.mn, t.mx, t.gp);
				}
			}(e, o) : _u(e, 0, i, 0, o.m, o.m, o.mn, o.mx, o.gp);
			for (let e = o.m - 1; e > 0; e--) td(o, e);
			for (let e = 0; e < o.sgp.length; e++) nd(o, e);
			return o.dirty = !1, o.asked = -1, o;
		}
	}
}
function fu(e, t, n, r, i, a) {
	X();
	let o = n + i & r, s = n + a & r;
	o <= s ? Z(e, t, o, s) : (Z(e, t, o, e.len - 1), Z(e, t, 0, s));
}
function pu(e, t, n, r, i, a, o) {
	let s = o == 1 ? 0 : 31, c = e.gap;
	for (; i != a; i += o) {
		let l = n + i & r;
		if ((l & 31) == s) {
			let t = mu(e, l, o), n = i + (t - 1) * o;
			if (t > 0 && (o == 1 ? n < a : n > a)) {
				i = n;
				continue;
			}
		}
		let u = t[l];
		if (u === null || u !== u || u === c) return i;
	}
	return a;
}
function mu(e, t, n) {
	return hu(t, eu, n, e.len) && e.sgp[t >> eu] == 0 ? tu : hu(t, gl, n, e.len) && e.gp[e.m + (t >> gl)] == 0 ? _l : 0;
}
function hu(e, t, n, r) {
	let i = (1 << t) - 1;
	return (e & i) == (n == 1 ? 0 : i) && (e >> t) + 1 << t <= r;
}
var gu;
function _u(e, t, n, r, i, a, o, c, l) {
	for (let u = r; u < i; u++) {
		let r = s(n, u + 1 << gl) - t, i = 1e400, d = -1e400, f = 0;
		for (let n = (u << gl) - t; n < r; n++) {
			let t = e[n];
			t == null || t !== t ? t !== void 0 && (f = 1) : (t < i && (i = t), t > d && (d = t));
		}
		o[a + u] = i, c[a + u] = d, l[a + u] = f;
	}
}
function ed(e, t, n) {
	X(), rd(t, e.gap, n << gl, s(n + 1 << gl, e.len) - 1), e.mn[e.m + n] = Y[0], e.mx[e.m + n] = Y[1], e.gp[e.m + n] = Y[2];
}
function td(e, t) {
	let n = t << 1, r = n + 1;
	e.mn[t] = e.mn[n] < e.mn[r] ? e.mn[n] : e.mn[r], e.mx[t] = e.mx[n] > e.mx[r] ? e.mx[n] : e.mx[r], e.gp[t] = e.gp[n] | e.gp[r];
}
function nd(e, t) {
	let n = t << 5, r = s(e.m, n + 32), i = 0;
	for (let t = n; t < r; t++) i |= e.gp[e.m + t];
	e.sgp[t] = i;
}
function X() {
	Y[0] = 1e400, Y[1] = -1e400, Y[2] = 0;
}
function Z(e, t, n, r) {
	let i = n >> gl, a = r >> gl;
	if (a - i < 2) {
		rd(t, e.gap, n, r);
		return;
	}
	rd(t, e.gap, n, (i + 1 << gl) - 1), rd(t, e.gap, a << gl, r);
	let o = e.mn, s = e.mx, c = e.gp, l = Y[0], u = Y[1], d = Y[2], f = e.m + i + 1, p = e.m + a;
	for (; f < p;) f & 1 && (o[f] < l && (l = o[f]), s[f] > u && (u = s[f]), d |= c[f], f++), p & 1 && (p--, o[p] < l && (l = o[p]), s[p] > u && (u = s[p]), d |= c[p]), f >>= 1, p >>= 1;
	Y[0] = l, Y[1] = u, Y[2] = d;
}
function rd(e, t, n, r) {
	let i = Y[0], a = Y[1], o = Y[2];
	for (let s = n; s <= r; s++) {
		let n = e[s];
		n == null || n !== n || n === t ? n !== void 0 && (o = 1) : (n < i && (i = n), n > a && (a = n));
	}
	Y[0] = i, Y[1] = a, Y[2] = o;
}
// src/paths/isolated.ts
var Q = (e, t) => e != null && e === e && e !== t, id = {
	show: !0,
	live: !0,
	isolate: !1,
	mount: O,
	markers: {
		show: !0,
		width: 2,
		stroke: 
		// src/defaults.ts
		function(e, t) {
			let n = e.series[t];
			return String(n.width ? n.stroke(e, t) : n.points.width ? n.points.stroke(e, t) : "");
		},
		fill: function(e, t) {
			return String(e.series[t].fill(e, t) ?? "");
		},
		dash: "solid"
	},
	idx: void 0,
	idxs: void 0,
	values: []
};
function ad(e, t, n, r) {
	return r === void 0 ? "--" : t == null || t !== t ? "" : mn(t);
}
var od = (e, t) => typeof e == "string" && e != "" ? e : typeof t == "string" ? t : "", sd = [0, 0], cd = {
	show: !0,
	x: !0,
	y: !0,
	move: function(e, t, n) {
		return sd[0] = t, sd[1] = n, sd;
	},
	points: {
		one: !1,
		show: function(e, t) {
			let n = e.cursor.points, r = cc(), i = n.size(e, t);
			ac(r, ri, i), ac(r, ii, i), ac(r, "marginLeft", i / -2), ac(r, "marginTop", i / -2);
			let a = n.width(e, t, i);
			return a && ac(r, "borderWidth", a), r;
		},
		size: function(e, t) {
			let n = e.series[t], r = e.cursor.idxs?.[t];
			return (r === void 0 ? void 0 : n.xy?.size?.[r]) ?? n.points.size;
		},
		width: 0,
		stroke: function(e, t) {
			let n = e.series[t].points;
			return od(n._stroke, n._fill);
		},
		fill: function(e, t) {
			let n = e.series[t].points;
			return od(n._fill, n._stroke);
		}
	},
	focus: {
		dist: function(e, t, n, r, i) {
			let a = e.series[t].xy;
			if (a === void 0) return r - i;
			let o = e.series[0].scale, s = e.valToPos(a.x[n], o) - (e.scales[o].ori == "horizontal" ? e.cursor.left : e.cursor.top);
			return u(s * s + (r - i) ** 2);
		},
		prox: -1,
		alpha: .3
	},
	hover: {
		skip: /* @__PURE__ */ new Set(),
		prox: void 0,
		bias: 0
	},
	sync: {
		key: void 0,
		setSeries: !1,
		x: !1,
		filters: {
			pub: e,
			sub: e
		},
		matchSeries: (e, t, n) => n
	},
	left: -10,
	top: -10,
	idx: void 0,
	dataIdx: void 0,
	idxs: void 0,
	event: void 0
}, ld = (e) => e.theme.text, ud = (e) => e.theme.grid, dd = (e) => e.theme.ticks, fd = (e) => e.theme.border, pd = {
	show: !0,
	stroke: ud,
	width: 2,
	filter: A
}, md = {
	show: !0,
	stroke: dd,
	width: 2,
	filter: A,
	size: 10
}, hd = {
	show: !1,
	stroke: fd,
	width: 2
}, gd = "12px system-ui, -apple-system, \"Segoe UI\", Roboto, \"Helvetica Neue\", Arial, \"Noto Sans\", sans-serif, \"Apple Color Emoji\", \"Segoe UI Emoji\", \"Segoe UI Symbol\", \"Noto Color Emoji\"", _d = {
	show: !0,
	scale: "x",
	stroke: ld,
	space: 50,
	gap: 5,
	alignTo: "inside",
	size: 50,
	labelGap: 0,
	labelSize: 30,
	labelFont: "bold " + gd,
	side: "bottom",
	grid: pd,
	ticks: md,
	border: hd,
	font: gd,
	lineGap: 1.5,
	rotate: 0
}, ef = le({}, _d, {
	scale: "y",
	space: 30,
	side: "left"
});
function tf(e, t) {
	let { scale: n, idxs: r } = e.series[0];
	if (r[1] < r[0]) return !1;
	let i = e._data[0], a = e.head, o = e.mask, s = e.valToPos(i[a + r[0] & o], n, !0), c = e.valToPos(i[a + r[1] & o], n, !0);
	return r[1] - r[0] <= R(c - s) / (e.series[t].points.space * e.pxRatio);
}
var nf = (e, t, n, r, i) => i, rf = {
	show: !0,
	alpha: 1,
	scale: "x",
	auto: !1,
	sorted: 1,
	min: m,
	max: -m,
	idxs: [0, 0]
}, af = {
	scale: "y",
	auto: !0,
	sorted: 0,
	show: !0,
	spanGaps: !1,
	gaps: nf,
	alpha: 1,
	points: {
		show: tf,
		filter: function(e, t, n, r) {
			let { idxs: i } = e.series[0];
			if (!(n || r === void 0 || e.series[t].points.show !== tf || i[1] < i[0])) return function(e, t, n, r, i, a, o, s) {
				let c = s.gapValue;
				if (!o) {
					for (; i <= a && !Q(e[t + i & n], c);) i++;
					for (; a > i && !Q(e[t + a & n], c);) a--;
					return i == a ? [i] : void 0;
				}
				let l = du(e, a - i + 1, !1, s), u = a + 1, d;
				for (let a = i; a < u;) {
					if (!Q(e[t + a & n], c)) {
						a++;
						continue;
					}
					let i = a - 1, o = a + 1;
					for (; i >= 0 && e[t + i & n] === void 0;) i--;
					for (; o < r && e[t + o & n] === void 0;) o++;
					let s = o >= r || !Q(e[t + o & n], c);
					if (s && (i < 0 || !Q(e[t + i & n], c)) && (d ??= []).push(a), s || o >= u) a = o;
					else if (l !== void 0) a = pu(l, e, t, n, o, u, 1);
					else for (a = o; a < u; a++) {
						let r = e[t + a & n];
						if (r === null || r !== r || r === c) break;
					}
				}
				return d;
			}(e._data[t], e.head, e.mask, e.count, i[0], i[1], r.length > 0, e.series[t]);
		}
	},
	values: void 0,
	min: m,
	max: -m,
	idxs: [0, 0]
}, of = {
	time: !0,
	auto: !0,
	hold: !0,
	distr: "linear",
	log: 10,
	asinh: 1,
	min: void 0,
	max: void 0,
	dir: 1,
	ori: "horizontal"
}, sf = le({}, of, {
	time: !1,
	ori: "vertical"
});
function cf(e, t, n, r = !1) {
	return (r ? [e[0], e[1]].concat(e.slice(2)) : e).map((e, r) => lf(e, r, t, n));
}
function lf(e, t, n, r) {
	return le({}, t == 0 ? n : r, e);
}
// src/gpu.ts
var uf = "\nstruct Line { color: vec4f, size: vec2f, shift: f32, r: f32 };\n@group(0) @binding(0) var<uniform> line: Line;\nstruct Vert { @builtin(position) pos: vec4f, @location(0) @interpolate(perspective, sample) p: vec2f, @location(1) @interpolate(flat) len: f32 };\n@vertex fn vs( @builtin(vertex_index) v: u32, @location(0) a: vec2f, @location(1) b: vec2f ) -> Vert {\n    var d = b - a;\n    let len = length( d );\n    d = select( vec2f( 1, 0 ), d / len, len > 0. );\n    let e = line.r + 1.;\n    let p = vec2f( select( len + e, -e, ( v & 1u ) == 0u ), select( e, -e, ( v & 2u ) == 0u ) );\n    let at = a + d * p.x + vec2f( -d.y, d.x ) * p.y + line.shift;\n    return Vert( vec4f( at.x / line.size.x * 2. - 1., 1. - at.y / line.size.y * 2., 0, 1 ), p, len );\n}\n@fragment fn fs( f: Vert ) -> @location(0) vec4f {\n    if( length( vec2f( max( max( -f.p.x, f.p.x - f.len ), 0. ), f.p.y ) ) > line.r ){ discard; }\n    return line.color;\n}", df = 4, ff = 256, pf = ff / 4, mf, hf = !1, gf = /* @__PURE__ */ new Set();
function _f() {
	setTimeout(ep);
}
function ep() {
	rp().catch(O);
}
var tp = !1;
function np() {
	for (let e of gf) e();
}
async function rp() {
	if (typeof navigator > "u" || !("gpu" in navigator)) {
		tp = !0;
		return;
	}
	let e = await navigator.gpu.requestAdapter();
	if (e === null || e.info.isFallbackAdapter) {
		tp = !0;
		return;
	}
	let t = await e.requestDevice(), n = navigator.gpu.getPreferredCanvasFormat(), r = t.createShaderModule({ code: uf }), i = t.createBindGroupLayout({ entries: [{
		binding: 0,
		visibility: GPUShaderStage.VERTEX | GPUShaderStage.FRAGMENT,
		buffer: { hasDynamicOffset: !0 }
	}] }), a = (e) => ({
		arrayStride: 8,
		stepMode: "instance",
		attributes: [{
			shaderLocation: e,
			offset: 0,
			format: "float32x2"
		}]
	});
	mf = {
		device: t,
		format: n,
		layout: i,
		pipeline: t.createRenderPipeline({
			layout: t.createPipelineLayout({ bindGroupLayouts: [i] }),
			vertex: {
				module: r,
				buffers: [a(0), a(1)]
			},
			fragment: {
				module: r,
				targets: [{ format: n }]
			},
			primitive: { topology: "triangle-strip" },
			multisample: { count: df }
		})
	}, t.lost.then(() => {
		mf = void 0, hf = !1, cp = lp = void 0, gp.clear(), np(), gf.size > 0 && (hf = !0, rp().catch(O));
	}), np();
}
var ip = /* @__PURE__ */ new Float32Array(), ap = /* @__PURE__ */ new Float32Array(), op = 0, sp = 0, cp, lp, up, dp = [], fp = 0, pp = [], mp = /* @__PURE__ */ new Uint32Array(1), hp = 7, gp = /* @__PURE__ */ new Map();
function _p({ device: e, format: t }, n, r) {
	let i = n * 65536 + r, a = gp.get(i);
	if (a === void 0) {
		let o = e.createTexture({
			size: [n, r],
			format: t,
			sampleCount: df,
			usage: GPUTextureUsage.RENDER_ATTACHMENT
		});
		gp.set(i, a = {
			texture: o,
			view: o.createView(),
			key: i,
			users: 0
		});
	}
	return a.users++, a;
}
function em(e, t) {
	let n = new Float32Array(c(t, 2 * e.length));
	return n.set(e), n;
}
function tm(e, t, n, r) {
	return t !== void 0 && t.size >= n.byteLength ? t : (t?.destroy(), e.createBuffer({
		size: n.byteLength,
		usage: r | GPUBufferUsage.COPY_DST
	}));
}
function nm() {
	if (mf !== void 0 && fp > 0) {
		let { device: e, pipeline: t, layout: n } = mf;
		cp = tm(e, cp, ip, GPUBufferUsage.VERTEX);
		let r = tm(e, lp, ap, GPUBufferUsage.UNIFORM);
		r !== lp && (lp = r, up = e.createBindGroup({
			layout: n,
			entries: [{
				binding: 0,
				resource: {
					buffer: r,
					size: 32
				}
			}]
		})), op > 0 && e.queue.writeBuffer(cp, 0, ip, 0, op), sp > 0 && e.queue.writeBuffer(r, 0, ap, 0, sp * pf);
		let i = e.createCommandEncoder();
		for (let e = 0; e < fp; e++) dp[e].encode(i, t, cp, up);
		pp[0] = i.finish(), e.queue.submit(pp);
	}
	dp.fill(void 0), fp = op = sp = 0;
}
var rm = /* @__PURE__ */ new Map(), im = class {
	can = sc("canvas");
	context = null;
	device = void 0;
	samples = void 0;
	pass = void 0;
	target = void 0;
	draws = /* @__PURE__ */ new Int32Array(112);
	count = 0;
	dirty = !1;
	constructor(e) {
		this.can.style.cssText = "position:absolute;left:0;top:0;width:100%;height:100%;pointer-events:none", e.after(this.can);
	}
	open(e, t) {
		let { can: n } = this;
		if (mf === void 0 || e == 0 || t == 0) return !1;
		let r = mf.device.limits.maxTextureDimension2D;
		if (e > r || t > r) return !1;
		if ((n.width != e || n.height != t) && (n.width = e, n.height = t), this.device !== mf.device) {
			if (this.context ??= n.getContext("webgpu"), this.context === null) return !1;
			this.context.configure({
				device: mf.device,
				format: mf.format,
				alphaMode: "premultiplied"
			}), this.device = mf.device, this.drop();
		}
		return this.samples?.key !== e * 65536 + t && (this.drop(), this.samples = _p(mf, e, t), this.target = {
			view: this.samples.view,
			loadOp: "clear",
			storeOp: "discard"
		}, this.pass = { colorAttachments: [this.target] }), ip.length == 0 && (ip = /* @__PURE__ */ new Float32Array(16384), ap = /* @__PURE__ */ new Float32Array(1024)), n.style.display = "", this.count = 0, this.dirty || (this.dirty = !0, dp[fp++] = this, fp == 1 && queueMicrotask(nm)), !0;
	}
	line(e, t, n, r, i) {
		let a = e.length <= t + (t >> 2), o = op + (a ? e.length : t);
		if (ip.length < o && (ip = em(ip, o)), ap.length < (sp + 1) * pf && (ap = em(ap, (sp + 1) * pf)), a) ip.set(e, op);
		else for (let n = 0; n < t; n++) ip[op + n] = e[n];
		let s = sp * pf;
		return ap.set(n, s), ap[s + 3] = 1, ap[s + 4] = this.can.width, ap[s + 5] = this.can.height, ap[s + 6] = i, ap[s + 7] = r / 2, this.first = op, this.segs = (t >> 1) - 1, op += t, sp++;
	}
	first = 0;
	segs = 0;
	clip(e, t, n, r, i) {
		let a = c(0, sr(t)), l = c(0, sr(n)), u = s(this.can.width, o(r)) - a, d = s(this.can.height, o(i)) - l;
		if (u <= 0 || d <= 0 || this.segs <= 0) return;
		let f = this.count * hp;
		if (f == this.draws.length) {
			let e = new Int32Array(2 * f);
			e.set(this.draws), this.draws = e;
		}
		let p = this.draws;
		p[f] = e, p[f + 1] = this.first, p[f + 2] = this.segs, p[f + 3] = a, p[f + 4] = l, p[f + 5] = u, p[f + 6] = d, this.count++;
	}
	encode(e, t, n, r) {
		if (!this.dirty || this.context === null || this.target === void 0) return;
		this.dirty = !1, this.target.resolveTarget = this.context.getCurrentTexture().createView();
		let i = e.beginRenderPass(this.pass), a = this.draws;
		i.setPipeline(t);
		for (let e = 0, t = this.count * hp; e < t; e += hp) {
			let t = a[e + 1] * 4;
			mp[0] = a[e] * ff, i.setBindGroup(0, r, mp, 0, 1), i.setVertexBuffer(0, n, t), i.setVertexBuffer(1, n, t + 8), i.setScissorRect(a[e + 3], a[e + 4], a[e + 5], a[e + 6]), i.draw(4, a[e + 2]);
		}
		i.end();
	}
	drop() {
		let e = this.samples;
		e !== void 0 && --e.users == 0 && (e.texture.destroy(), gp.get(e.key) === e && gp.delete(e.key)), this.samples = void 0, this.target = void 0, this.pass = void 0;
	}
	hide() {
		let { can: e } = this;
		this.dirty = !1, this.drop(), e.width != 0 && (e.style.display = "none", e.width = e.height = 0);
	}
}, 
// src/sync.ts
am = {};
function om(e) {
	let t = e === void 0 ? void 0 : am[e];
	if (t === void 0) {
		let n = [];
		t = {
			key: e,
			plots: n,
			sub(e) {
				n.push(e);
			},
			unsub(e) {
				let t = n.indexOf(e);
				t >= 0 && n.splice(t, 1);
			},
			pub(e, t, r, i, a, o, s, c) {
				for (let l = 0; l < n.length; l++) n[l] !== t && n[l].pub(e, t, r, i, a, o, s, c);
			}
		}, e !== void 0 && (am[e] = t);
	}
	return t;
}
// src/theme.ts
var sm = "var(--u-grid, color-mix(in srgb, currentColor 7%, transparent))", cm = {
	text: "var(--u-text, currentColor)",
	grid: sm,
	ticks: `var(--u-ticks, ${sm})`,
	border: `var(--u-border, ${sm})`,
	cursor: "var(--u-cursor, #607D8B)",
	bg: "var(--u-bg, Canvas)"
}, lm = {
	text: "outlineColor",
	grid: "borderTopColor",
	ticks: "borderRightColor",
	border: "borderBottomColor",
	cursor: "borderLeftColor",
	bg: "backgroundColor"
}, um = "rgba(0,0,0,0.07)", dm = {
	text: "#000",
	grid: um,
	ticks: um,
	border: um,
	cursor: "#607D8B",
	bg: "#fff"
}, fm = /* @__PURE__ */ new Set(), pm = !1, mm = 0;
function hm() {
	mm = 0, fm.forEach(gm);
}
function gm(e) {
	e();
}
function _m() {
	mm ||= requestAnimationFrame(hm);
}
function eh(e) {
	!pm && gs && function() {
		if (gs === void 0 || _s === void 0) return;
		pm = !0, gs.matchMedia("(prefers-color-scheme: dark)").addEventListener("change", _m);
		let e = new MutationObserver(_m);
		e.observe(_s.documentElement, { attributes: !0 }), _s.body && e.observe(_s.body, { attributes: !0 });
	}(), fm.add(e);
}
function th(e) {
	fm.delete(e);
}
function nh(e, t) {
	return e.series[t].xy?.x ?? e._data[0];
}
function rh(e, t) {
	return e.series[t].xy?.y ?? e._data[t];
}
function ih(e, t, n) {
	let r = e.series[t], i = e.scales[e.series[0].scale], a = e.scales[r.scale], o = nh(e, t), s = rh(e, t), { left: c, top: l, width: u, height: d } = e.bbox;
	return i.ori == "horizontal" ? n(r, o, s, i, a, e.valToPosH, e.valToPosV, c, l, u, d, s1, l1, d1, p1, h1) : n(r, o, s, i, a, e.valToPosV, e.valToPosH, l, c, d, u, c1, u1, f1, m1, g1);
}
var ah = /* @__PURE__ */ new Set(), oh = class {
	series;
	dataX;
	dataY;
	scaleX;
	scaleY;
	valToPosX;
	valToPosY;
	pxRound;
	xOff = 0;
	yOff = 0;
	xDim = 0;
	yDim = 0;
	hz = !0;
	dir = 1;
	head = 0;
	mask = 0;
	gap = NaN;
	maxGap = 1e400;
	kx = 0;
	bx = 0;
	ky = 0;
	by = 0;
	resolve(e, t) {
		ah.add(this);
		let n = e.series[t], r = e.scales[e.series[0].scale], i = e.scales[n.scale], a = e.bbox, o = r.ori == "horizontal";
		this.series = n, this.dataX = nh(e, t), this.dataY = rh(e, t), this.scaleX = r, this.scaleY = i, this.valToPosX = o ? e.valToPosH : e.valToPosV, this.valToPosY = o ? e.valToPosV : e.valToPosH, this.xOff = o ? a.left : a.top, this.yOff = o ? a.top : a.left, this.xDim = o ? a.width : a.height, this.yDim = o ? a.height : a.width, this.hz = o, this.dir = r.dir * (o ? 1 : -1), this.head = e.head, this.mask = e.mask, this.pxRound = n.pxRound, this.gap = n.gapValue, this.maxGap = n.maxGap;
		let s = this.xDim / (r._max - r._min), c = this.yDim / (i._max - i._min), l = o == (r.dir == -1), u = o != (i.dir == -1), d = r.distr == "linear" || r.distr == "ordinal", f = i.distr == "linear" || i.distr == "ordinal";
		return this.kx = d ? l ? -s : s : NaN, this.bx = l ? this.xOff + this.xDim + r._min * s : this.xOff - r._min * s, this.ky = f ? u ? -c : c : NaN, this.by = u ? this.yOff + this.yDim + i._min * c : this.yOff - i._min * c, this;
	}
	values(e, t) {
		return os(this.dataY, this, this.head, this.mask, e, t);
	}
	get gapValue() {
		return this.gap;
	}
	release() {
		this.series = this.dataX = this.dataY = this.scaleX = this.scaleY = void 0, this.valToPosX = this.valToPosY = void 0;
	}
	posX(e) {
		return this.kx === this.kx ? this.kx * e + this.bx : this.valToPosX(e, this.scaleX, this.xDim, this.xOff);
	}
	posY(e) {
		return this.ky === this.ky ? this.ky * e + this.by : this.valToPosY(e, this.scaleY, this.yDim, this.yOff);
	}
	pxX(e) {
		return this.pxRound(this.posX(e));
	}
	pxY(e) {
		return this.pxRound(this.posY(e));
	}
	lineTo(e, t, n) {
		this.hz ? e.lineTo(t, n) : e.lineTo(n, t);
	}
	vertex(e, t) {
		this.hz ? hh(e, t) : hh(t, e);
	}
}, sh = class {
	paths = [];
	n = 0;
	next() {
		return this.n++ & 255 || this.paths.push(new Path2D()), this.paths[this.paths.length - 1];
	}
};
function ch(e, t) {
	return e.width * t > 1 && e.dash === void 0;
}
var lh = /* @__PURE__ */ new WeakMap(), uh, dh, fh = 0;
function ph(e, t = 0) {
	let n = lh.get(e);
	n === void 0 && lh.set(e, n = {
		v: new Float32Array(c(2 * t, 256)),
		owner: void 0,
		spare: void 0
	});
	let r = n.owner;
	return r !== void 0 && (!r.drawn || e._paths === r) ? (r.seal(), n.spare = void 0) : n.spare = r ?? n.spare, n.owner = void 0, n.v.length < 2 * t && (n.v = new Float32Array(2 * t)), uh = n, dh = n.v, fh = 0, dh;
}
function mh(e) {
	fh = e;
}
function hh(e, t) {
	if (fh == dh.length) {
		let e = new Float32Array(2 * fh);
		e.set(dh), dh = uh.v = e;
	}
	dh[fh++] = e, dh[fh++] = t;
}
var gh = (e) => e;
function _h(e, t, n, r) {
	for (let i = n; i < r; i += 2) e.lineTo(gh(t[i]), gh(t[i + 1]));
}
function eg(e, t, n, r) {
	for (let i = n; i < r; i += 2) e.lineTo(gh(t[i]), gh(t[i + 1]));
}
function tg(e, t, n) {
	let r = t[n], i = t[n + 1], a = t[n - 2] - r, o = t[n - 1] - i, c = s(1, 1 / u(a * a + o * o));
	(a != 0 || o != 0) && e.moveTo(r + a * c, i + o * c);
}
function ng(e, t, n, r) {
	if (e === 0 || t === 0 || e > 0 != t > 0) return 0;
	let i = 3 * (n + r) / ((2 * r + n) / e + (r + 2 * n) / t);
	return isFinite(i) ? i : 0;
}
function rg(e, t, n, r, i, a) {
	let o = +!!r, s = 1 - o, c = t[2 * i + o], l = t[2 * i + s];
	if (e.moveTo(t[2 * i], t[2 * i + 1]), n == 2) {
		e.lineTo(t[2], t[3]);
		return;
	}
	let u = t[2 * i + 2 + o], d = t[2 * i + 2 + s], f = u - c, p = (d - l) / f, m = isFinite(p) ? p : 0;
	if (i > 0) {
		let e = c - t[2 * i - 2 + o];
		m = ng((l - t[2 * i - 2 + s]) / e, p, e, f);
	}
	for (let h = i; h < a; h++) {
		let i = 0, a = 0, g = 0, _ = 0, v = 0;
		h < n - 2 ? (a = t[2 * h + 4 + o], g = t[2 * h + 4 + s], _ = a - u, v = (g - d) / _, i = ng(p, v, f, _)) : isFinite(p) && (i = p);
		let y = c + f / 3, b = l + m * f / 3, x = u - f / 3, S = d - i * f / 3;
		r ? e.bezierCurveTo(b, y, S, x, d, u) : e.bezierCurveTo(y, b, x, S, u, d), m = i, c = u, l = d, u = a, d = g, f = _, p = v;
	}
}
var ig = class {
	clip = void 0;
	band = void 0;
	gaps = void 0;
	flags = 1;
	drawn = !1;
	v;
	len;
	kind;
	wide;
	whole = void 0;
	parts = void 0;
	chunked = !1;
	area = void 0;
	toX = 0;
	frX = 0;
	baseY = 0;
	hz = !0;
	constructor(e, t, n, r) {
		this.v = e, this.len = t, this.kind = n, this.wide = r;
	}
	vertices() {
		return this.kind == 0 ? this.v : void 0;
	}
	get pointsLength() {
		return this.len;
	}
	reset(e, t, n, r) {
		return this.v = e, this.len = t, this.kind = n, this.wide = r, this.whole = this.parts = this.area = this.clip = this.band = this.gaps = void 0, this.drawn = this.chunked = !1, this;
	}
	get stroke() {
		let e = this.whole;
		return e === void 0 && this.emit(e = this.whole = new Path2D()), e;
	}
	set stroke(e) {
		this.whole = e, this.parts = this.v = void 0, this.wide = !1;
	}
	get chunks() {
		if (!this.wide) return;
		let e = this.parts;
		if (e === void 0) {
			e = this.parts = [];
			for (let t = 0, n = this.chunkCount(); t < n; t++) {
				let n = new Path2D();
				this.emitChunk(n, t), e.push(n);
			}
		}
		return e;
	}
	get fill() {
		let e = this.area;
		return e === void 0 && (e = this.area = new Path2D(this.stroke), this.hz ? e.lineTo(this.toX, this.baseY) : e.lineTo(this.baseY, this.toX), this.hz ? e.lineTo(this.frX, this.baseY) : e.lineTo(this.baseY, this.frX)), e;
	}
	set fill(e) {
		this.area = e;
	}
	closeAt(e, t, n, r) {
		this.frX = e, this.toX = t, this.baseY = n, this.hz = r;
	}
	seal() {
		this.stroke, this.chunks, this.v = void 0;
	}
	direct(e) {
		let t = !this.drawn;
		return this.drawn = !0, this.chunked = e, t && this.v !== void 0 && (e ? this.parts : this.whole) === void 0;
	}
	trace(e) {
		if (this.kind == 0) {
			let t = this.v, n = this.len, r = this.chunked ? 128 : n;
			for (let i = 0, a = this.chunked ? n - 2 : s(n, 1); i < a; i += r) e.beginPath(), i != 0 && tg(e, t, i), eg(e, t, i, s(n, i + r + 2)), e.stroke();
		} else if (!this.chunked) e.beginPath(), this.emit(e), e.stroke();
		else for (let t = 0, n = this.chunkCount(); t < n; t++) e.beginPath(), this.emitChunk(e, t), e.stroke();
	}
	emit(e) {
		let t = this.v, n = this.len >> 1;
		this.kind == 0 ? _h(e, t, 0, this.len) : n > 1 && rg(e, t, n, this.kind == 2, 0, n - 1);
	}
	chunkCount() {
		let e = this.len >> 1;
		return e < 2 ? 0 : Math.ceil((e - 1) / 64);
	}
	emitChunk(e, t) {
		let n = this.v, r = t * 64;
		if (this.kind == 0) r != 0 && tg(e, n, 2 * r), _h(e, n, 2 * r, s(this.len, 2 * (r + 64) + 2));
		else {
			let t = this.len >> 1;
			rg(e, n, t, this.kind == 2, r, s(r + 64, t - 1));
		}
	}
}, ag = /* @__PURE__ */ new Float64Array(1024), og = /* @__PURE__ */ new Float64Array(1024), sg = /* @__PURE__ */ new Float64Array(1024), cg = /* @__PURE__ */ new Float64Array(1024), lg = /* @__PURE__ */ new Float64Array(1024), ug = /* @__PURE__ */ new Float64Array(1024), dg = sg, fg = cg, pg = lg, mg = ug, hg = !1, gg = /* @__PURE__ */ new Float32Array(), _g = 16;
function e_(e, t, n, r = !1) {
	let o = n - t + 1, l = s(o, i(e.xDim) + 4);
	ag.length < l && (ag = new Float64Array(l), og = new Float64Array(l), dg = new Float64Array(l), fg = new Float64Array(l), pg = new Float64Array(l), mg = new Float64Array(l)), sg = dg, cg = fg, lg = pg, ug = mg;
	let u = e.dataX, d = e.kx, f = e.bx;
	if (d !== d) {
		gg.length < u.length && (gg = new Float32Array(u.length));
		for (let r = t; r <= n; r++) {
			let t = e.head + r & e.mask;
			gg[t] = e.valToPosX(u[t], e.scaleX, e.xDim, e.xOff);
		}
		u = gg, d = 1, f = 0;
	} else {
		let r = u[e.head + (e.dir == 1 ? t : n) & e.mask], o = a(d);
		f = i((d - o) * r + f), d = o;
	}
	return t_[0] = d, t_[1] = f, r && e.dir == 1 && e.kx === e.kx ? function(e, t, n, r) {
		let a = t_[0], o = t_[1], l = e.dataX, u = e.dataY, d = i_.get(u) ?? 0, f = r_.get(e.series), p = s(r, i(e.xDim) + 4);
		if (f !== void 0 && f.ys === u && f.written === d && f.kx === a && (f.gap === e.gap || f.gap !== f.gap && e.gap !== e.gap) && 2 < f.n && p <= f.k.length) {
			let u = i(a * l[e.head + t & e.mask] + o) - o, d = i(a * l[e.head + n & e.mask] + o) - o, p = f.k, m = c(u, p[0]), h = s(p[f.n - 1], d);
			if (m < h) {
				let i = 0;
				for (; p[i] <= m;) i++;
				let a = i;
				for (; p[a] < h;) a++;
				let g = a - i;
				t_[2] = (g > 0 ? p[i] : h) + o;
				let _ = n_(e, l, t, o_(e, t, n) - 1, r), v = hg;
				g > 0 && i != _ && function(e, t, n, r) {
					e.k.copyWithin(t, n, r), e.vin.copyWithin(t, n, r), e.vout.copyWithin(t, n, r), e.vmin.copyWithin(t, n, r), e.vmax.copyWithin(t, n, r);
				}(f, _, i, a);
				for (let e = 0; e < _; e++) s_(f, e, e, o);
				t_[2] = h + o;
				let y = n_(e, l, o_(e, t, n), n, r), b = _ + g + y;
				for (let e = 0; e < y; e++) s_(f, _ + g + e, e, o);
				f.n = b, f.gapK = hg ? d : c(v ? h : -1e400, s(f.gapK, d)), sg = f.vin, cg = f.vout, lg = f.vmin, ug = f.vmax;
				for (let e = 0; e < b; e++) ag[e] = f.k[e] + o;
				return hg = f.gapK >= u, b;
			}
		}
		let m = n_(e, l, t, n, r);
		f === void 0 || f.k.length < p ? (f = {
			ys: u,
			written: d,
			gap: e.gap,
			kx: a,
			n: m,
			gapK: 0,
			k: new Float64Array(p),
			vin: new Float64Array(p),
			vout: new Float64Array(p),
			vmin: new Float64Array(p),
			vmax: new Float64Array(p)
		}, r_.set(e.series, f)) : (f.ys = u, f.written = d, f.gap = e.gap, f.kx = a, f.n = m), f.gapK = hg ? ag[m - 1] - o : -1e400;
		for (let e = 0; e < m; e++) s_(f, e, e, o);
		return m;
	}(e, t, n, o) : n_(e, u, t, n, o);
}
var t_ = /* @__PURE__ */ new Float64Array(3);
function n_(e, t, n, r, a) {
	let o = e.dir == 1 ? n : r, s = e.dir == 1 ? r + 1 : n - 1;
	if (t === e.dataX && a >= e.xDim * _g * (as.size > 2 ? 4 : 1)) {
		let n = du(e.dataY, a, !1, e);
		if (n !== void 0) return function(e, t, n, r, a, o, s, c) {
			let l = t_[0], u = t_[1], d = ag, f = og, p = sg, m = cg, h = lg, g = ug, _ = 0, v = !1, y = r, b = n.gap, x = o;
			for (; y != a;) {
				let r = i(l * e[s + y & c] + u), S = r + .5, C = y, w = a, T = y + x;
				if (o == 1 ? T < a : T > a) {
					if (l * e[s + T & c] + u >= S) {
						w = T;
						for (let t = o; T = w - t, o == 1 ? T > C : T < C; t *= 2) if (l * e[s + T & c] + u >= S) w = T;
						else {
							C = T;
							break;
						}
					} else C = T;
				}
				if (w == a) for (let t = o; T = C + t, o == 1 ? T < a : T > a; t *= 2) {
					if (l * e[s + T & c] + u >= S) {
						w = T;
						break;
					}
					C = T;
				}
				for (; w - C > 1 || C - w > 1;) {
					let t = C + w >> 1;
					l * e[s + t & c] + u >= S ? w = t : C = t;
				}
				if (x = w - y, fu(n, t, s, c, o == 1 ? y : C, o == 1 ? C : y), Y[2] && (v = !0), Y[0] <= Y[1]) {
					let e = y, n = t[s + e & c];
					for (; n == null || n !== n || n === b;) n = t[s + (e += o) & c];
					for (p[_] = n, e = C, n = t[s + e & c]; n == null || n !== n || n === b;) n = t[s + (e -= o) & c];
					m[_] = n, h[_] = Y[0], g[_] = Y[1], d[_] = r, f[_] = y, _++;
				}
				y = w;
			}
			return hg = v, _;
		}(t, e.dataY, n, o, s, e.dir, e.head, e.mask);
	}
	return function(e, t, n, r, a, o, s) {
		let c = t_[0], l = t_[1], u = ag, d = og, f = sg, p = cg, m = lg, h = ug, g = 0, _ = -1e400, v = 0, y = n, b = !1, x = !1, S = 0, C = 0, w = 0;
		for (let T = n; T != r; T += a) {
			let n = o + T & s, r = c * e[n] + l;
			r >= _ && (b && (p[g] = S, m[g] = C, h[g] = w, g++), v = i(r), _ = v + .5, y = T, b = !1);
			let a = t[n];
			a == null || a !== a ? a !== void 0 && (x = !0) : b ? (S = a, a < C ? C = a : a > w && (w = a)) : (u[g] = v, d[g] = y, f[g] = S = C = w = a, b = !0);
		}
		return b && (p[g] = S, m[g] = C, h[g] = w, g++), hg = x, g;
	}(t, e.values(n, r), o, s, e.dir, e.head, e.mask);
}
var r_ = /* @__PURE__ */ new WeakMap(), i_ = /* @__PURE__ */ new WeakMap();
function a_(e) {
	i_.set(e, (i_.get(e) ?? 0) + 1);
}
function o_(e, t, n) {
	let r = e.dataX, i = t_[0], a = t_[1], o = t_[2] - .5;
	for (n++; t < n;) {
		let s = t + n >> 1;
		i * r[e.head + s & e.mask] + a >= o ? n = s : t = s + 1;
	}
	return t;
}
function s_(e, t, n, r) {
	e.k[t] = ag[n] - r, e.vin[t] = sg[n], e.vout[t] = cg[n], e.vmin[t] = lg[n], e.vmax[t] = ug[n];
}
var c_ = {
	idx0: 0,
	idx1: 0
};
function l_(e, t, n) {
	let r = e.dataY, i = e.head, a = e.mask;
	for (; t <= n && !ue(r[i + t & a], e.gap);) t++;
	for (; n >= t && !ue(r[i + n & a], e.gap);) n--;
	return c_.idx0 = t, c_.idx1 = n, t <= n;
}
var u_ = (e, t) => e === null || e !== e || e === t, d_ = /* @__PURE__ */ new WeakMap();
function f_(e, t, n, r, i) {
	let { spanGaps: a } = e.series, o = e.maxGap !== 1e400;
	if (a && !o) return;
	let l = d_.get(e.series);
	return l === void 0 && d_.set(e.series, l = []), l.length = 0, !a && r && m_(e, t, n, i, du(e.dataY, n - t + 1, !1, e), l), o ? function(e, t, n, r) {
		let { dataX: i, dataY: a, head: o, mask: l, gap: u } = e, d = e.kx === e.kx ? c(e.maxGap, 1 / R(e.kx)) : e.maxGap, f = r.length;
		for (let f = t; f < n;) {
			let t = i[o + f & l], p = t + d, m = f, h = n + 1;
			for (let e = 1; m + e <= n; e *= 2) {
				if (i[o + m + e & l] > p) {
					h = m + e;
					break;
				}
				m += e;
			}
			for (; h - m > 1;) {
				let e = m + h >> 1;
				i[o + e & l] > p ? h = e : m = e;
			}
			let g = m;
			for (; g > f && !ue(a[o + g & l], u);) g--;
			if (g == f) {
				for (g = m + 1; g < n && !ue(a[o + g & l], u);) g++;
				let d = e.pxX(t), f = e.pxX(i[o + g & l]);
				d != f && r.push([s(d, f), c(d, f)]);
			}
			f = g;
		}
		return r.length == f ? r : function(e) {
			e.sort(p_);
			let t = 0;
			for (let n = 1; n < e.length; n++) {
				let r = e[t], i = e[n];
				i[0] <= r[1] ? r[1] = c(r[1], i[1]) : e[++t] = i;
			}
			return e.length = t + 1, e;
		}(r);
	}(e, t, n, l) : l;
}
var p_ = (e, t) => e[0] - t[0];
function m_(e, t, n, r, i = void 0, a = []) {
	let { dataX: o, dataY: s, head: l, mask: u, dir: d, gap: f } = e, p = d == 1 ? n + 1 : t - 1;
	for (let m = d == 1 ? t : n; (m = i === void 0 ? h_(s, f, l, u, m, p, d) : pu(i, s, l, u, m, p, d)) != p; m += d) {
		let t = m;
		for (; u_(s[l + m + d & u], f);) m += d;
		let n = e.pxX(o[l + (r <= 0 ? t - d : t) & u]), i = e.pxX(o[l + (r >= 0 ? m + d : m) & u]);
		if (!(i >= n)) continue;
		let p = a[a.length - 1];
		p !== void 0 && n <= p[1] ? p[1] = c(p[1], i) : a.push([n, i]);
	}
	return a;
}
function h_(e, t, n, r, i, a, o) {
	for (; i != a; i += o) {
		let a = e[n + i & r];
		if (a === null || a !== a || a === t) return i;
	}
	return a;
}
var g_ = 1e3;
function __(e, t, n, r, i, a) {
	if (e.length == 0) return;
	let o = new Path2D(), s = t == "horizontal" ? d1 : f1, c = r - g_, l = a + 2 * g_, u = n + i + g_, d = n - g_;
	for (let t of e) t[1] <= t[0] || (t[0] > d && s(o, d, c, t[0] - d, l), d = t[1]);
	return u > d && s(o, d, c, u - d, l), o;
}
function e1(e, t, n) {
	let r = e.scales[e.series[t].scale], i = r.min ?? NaN, a = r.max ?? NaN;
	return n == -1 ? i : n == 1 ? a : r.distr == "log" ? r.dir == 1 ? i : a : 0;
}
function t1(e, t) {
	let n = e.bands;
	for (let e = 0; e < n.length; e++) if (n[e].series[0] == t) return n[e];
}
function n1(e, t, n, r, i, a) {
	let o = new Path2D(t);
	return e.lineTo(o, i, a), e.lineTo(o, n, a), e.lineTo(o, n, r), o;
}
function r1(e, t, n, r, i, a, o, s, c, l = 0) {
	let u = n.series, d = ch(u, e.pxRatio), f = uh.spare, p = uh.owner = f === void 0 ? new ig(dh, fh, l, d) : f.reset(dh, fh, l, d), m = t1(e, t)?.dir ?? 0, h = function(e, t) {
		let n = 0, r = e.bands;
		for (let e = 0; e < r.length; e++) r[e].series[1] == t && (n |= r[e].dir == 1 ? 1 : 2);
		return n == 1 ? -1 : n == 2 ? 1 : n == 3 ? 2 : 0;
	}(e, t);
	if (p.closeAt(r, a, n.pxY(u.fillTo(e, t, m)), n.hz), c !== void 0) {
		let r = e.bbox, i = p.gaps = u.gaps(e, t, o, s, c);
		p.clip = n.hz ? __(i, "horizontal", r.left, r.top, r.width, r.height) : __(i, "vertical", r.top, r.left, r.height, r.width);
	}
	if (h != 0) {
		let e = n.pxY(n.scaleY.max ?? NaN), t = n.pxY(n.scaleY.min ?? NaN), o = p.stroke;
		p.band = h == 2 ? [n1(n, o, r, i, a, t), n1(n, o, r, i, a, e)] : n1(n, o, r, i, a, h == 1 ? e : t);
	}
	return p;
}
function i1(e) {
	return e == 0 ? k : e == 1 ? i : (t) => w(t, e);
}
var a1 = [
	0,
	0,
	0,
	0
];
function o1(e) {
	return e == 0 ? (e, t, n, r, i, a = 0, o = 0) => {
		a == 0 && o == 0 ? e.rect(t, n, r, i) : (a1[0] = a1[1] = s(a, r / 2, i / 2), a1[2] = a1[3] = s(o, r / 2, i / 2), e.roundRect(t, n, r, i, a1));
	} : (e, t, n, r, i, a = 0, o = 0) => {
		a == 0 && o == 0 ? e.rect(n, t, i, r) : (a1[1] = a1[2] = s(a, i / 2, r / 2), a1[0] = a1[3] = s(o, i / 2, r / 2), e.roundRect(n, t, i, r, a1));
	};
}
var s1 = (e, t, n) => {
	e.moveTo(t, n);
}, c1 = (e, t, n) => {
	e.moveTo(n, t);
}, l1 = (e, t, n) => {
	e.lineTo(t, n);
}, u1 = (e, t, n) => {
	e.lineTo(n, t);
}, d1 = o1(0), f1 = o1(1), p1 = (e, t, n, r, i, a) => {
	e.arc(t, n, r, i, a);
}, m1 = (e, t, n, r, i, a) => {
	e.arc(n, t, r, i, a);
}, h1 = (e, t, n, r, i, a, o) => {
	e.bezierCurveTo(t, n, r, i, a, o);
}, g1 = (e, t, n, r, i, a, o) => {
	e.bezierCurveTo(n, t, i, r, o, a);
};
// src/paths/points.ts
function _1() {
	let e = new oh();
	return (t, n, r, i, a) => {
		e.resolve(t, n);
		let o = e.series.points, s = o.width, c = o.size, l = v(s * t.pxRatio, 3), u = (c - s) / 2 * t.pxRatio, d = v(u * 2, 3), f = new sh(), p = new Path2D(), m = t.bbox;
		d1(p, m.left - d, m.top - d, m.width + d * 2, m.height + d * 2);
		let h = e.values(r, i);
		if (a !== void 0) for (let t of a) e0(e, h, f, t, u);
		else for (let t = r; t <= i; t++) e0(e, h, f, t, u);
		return {
			stroke: l > 0 ? f.paths : void 0,
			fill: f.paths,
			clip: p,
			flags: 3
		};
	};
}
function e0(e, t, n, r, i) {
	let a = e.head + r & e.mask, o = t[a];
	if (o == null || o !== o) return;
	let s = e.pxX(e.dataX[a]), c = e.pxY(o), l = n.next();
	e.hz ? (l.moveTo(s + i, c), l.arc(s, c, i, 0, pt * 2)) : (l.moveTo(c, s + i), l.arc(c, s, i, 0, pt * 2));
}
// src/paths/linear.ts
var t0 = !1, n0 = 4;
function r0(e) {
	let t = new oh();
	return (n, r, i, a) => {
		if (t.resolve(n, r), !l_(t, i, a)) return {
			stroke: new Path2D(),
			flags: 1
		};
		i = c_.idx0, a = c_.idx1;
		let o = a - i + 1, s = o >= t.xDim * 4, c = t.head + (t.dir == 1 ? i : a) & t.mask, l = t.head + (t.dir == 1 ? a : i) & t.mask, u = Math.abs(t.posX(t.dataX[l]) - t.posX(t.dataX[c])), d = s || u >= n0 * (o - 1) ? t.pxRound : k;
		s ? function(e, t) {
			if (e.ky === e.ky) {
				let n = ph(e.series, 4 * t), { hz: r, ky: i, by: a, pxRound: o } = e, s = ag, c = sg, l = cg, u = lg, d = ug, f = +!r, p = 1 - f, m = 0;
				for (let e = 0; e < t; e++) {
					let t = s[e], r = c[e], h = l[e], g = u[e], _ = d[e];
					n[m + f] = t, n[m + p] = o(i * r + a), m += 2, g != _ && (r != g && h != g && (n[m + f] = t, n[m + p] = o(i * g + a), m += 2), r != _ && h != _ && (n[m + f] = t, n[m + p] = o(i * _ + a), m += 2), n[m + f] = t, n[m + p] = o(i * h + a), m += 2);
				}
				mh(m);
			} else {
				ph(e.series, 4 * t);
				for (let n = 0; n < t; n++) {
					let t = ag[n], r = sg[n], i = cg[n], a = lg[n], o = ug[n];
					e.vertex(t, e.pxY(r)), a != o && (r != a && i != a && e.vertex(t, e.pxY(a)), r != o && i != o && e.vertex(t, e.pxY(o)), e.vertex(t, e.pxY(i)));
				}
			}
		}(t, e_(t, i, a, t.scaleX.distr != "ordinal")) : function(e, t, n, r) {
			let i = e.dir == 1 ? t : n, a = e.dir == 1 ? n + 1 : t - 1, o = ph(e.series, n - t + 1);
			e.kx === e.kx && e.ky === e.ky ? mh(function(e, t, n, r, i, a) {
				let { hz: o, dataX: s, dir: c, head: l, mask: u, kx: d, bx: f, ky: p, by: m, pxRound: h } = t, g = +!o, _ = 1 - g, v = 0, y = !1;
				for (let t = r; t != i; t += c) {
					let r = l + t & u, i = n[r];
					i == null || i !== i ? i !== void 0 && (y = !0) : (e[v + g] = a(d * s[r] + f), e[v + _] = h(p * i + m), v += 2);
				}
				return t0 = y, v;
			}(o, e, e.values(t, n), i, a, r)) : function(e, t, n, r) {
				let i = e.values(Math.min(t, n + 1), Math.max(t, n - 1)), a = !1;
				for (let o = t; o != n; o += e.dir) {
					let t = e.head + o & e.mask, n = i[t];
					n == null || n !== n || n === e.gap ? n !== void 0 && (a = !0) : e.vertex(r(e.posX(e.dataX[t])), e.pxY(n));
				}
				t0 = a;
			}(e, i, a, r);
		}(t, i, a, d);
		let f = f_(t, i, a, s ? hg : t0, e?.alignGaps ?? t.series.alignGaps ?? 0), p = d(t.posX(t.dataX[c])), m = d(t.posX(t.dataX[l]));
		return r1(n, r, t, p, t.pxY(t.dataY[c]), m, i, a, f);
	};
}
// src/paths/scatter.ts
function i0(e) {
	let t = new oh(), n = e?.palette;
	return (e, r) => {
		t.resolve(e, r);
		let i = t.series, a = i.xy;
		if (a === void 0) return;
		let { x: o, y: s, size: c, color: l } = a, u = i.points.size, d = e.pxRatio / 2, f = new sh(), p = [];
		for (let e = 0; e < o.length; e++) {
			let r = t.posX(o[e]), i = t.posY(s[e]), a = (c === void 0 ? u : c[e]) * d;
			if (!(r + a >= t.xOff && r - a <= t.xOff + t.xDim && i + a >= t.yOff && i - a <= t.yOff + t.yDim && a > 0)) continue;
			let m = (n === void 0 || l === void 0 ? f : p[l[e]] ??= new sh()).next(), h = t.hz ? r : i, g = t.hz ? i : r;
			m.moveTo(h + a, g), m.arc(h, g, a, 0, pt * 2);
		}
		let m = v(i.width * e.pxRatio, 3);
		if (n === void 0 || l === void 0) return {
			stroke: m > 0 ? f.paths : void 0,
			fill: f.paths
		};
		let h = /* @__PURE__ */ new Map(), g = [];
		return p.forEach((e, t) => {
			h.set(n[t], e.paths), g.push(...e.paths);
		}), {
			stroke: m > 0 ? g : void 0,
			fill: h
		};
	};
}
// src/uPlot.ts
var a0 = (e) => e === e ? e : void 0, o0 = class {
	min = NaN;
	max = NaN;
}, s0 = /* @__PURE__ */ new Set(), c0 = se((e) => e.split("\n"));
function l0() {
	for (let e of s0) e.syncRect(!0);
}
gs !== void 0 && (pl("resize", gs, l0), pl("scroll", gs, l0, !0), pl(pi, gs, () => tv.pxRatio = ec));
var u0 = r0(), d0 = _1(), f0 = i0(), p0 = 5;
function m0(e, t, n, r) {
	let i = t.valToPct(e);
	return r + n * (t.dir == -1 ? 1 - i : i);
}
function h0(e, t, n, r) {
	let i = t.valToPct(e);
	return r + n * (t.dir == -1 ? i : 1 - i);
}
function g0(e, t, n, r) {
	return t.ori == "horizontal" ? m0(e, t, n, r) : h0(e, t, n, r);
}
function _0(e, t, n) {
	let r = e == 1 ? co : lo, a = t || ((t) => new Date(i(t / e))), o = n || mr;
	return {
		tzDate: a,
		fmtDate: o,
		incrs: r.incrs,
		splits: r.splitsFor(a),
		vals: fo(a, uo(r.stamps, o)),
		seriesVal: mo(a, o(po))
	};
}
var ev = /* @__PURE__ */ new Map(), tv = class {
	pxRatio;
	bands;
	opts;
	head = 0;
	mask = 0;
	count = 0;
	loading = !1;
	follow = "auto";
	_data;
	padding;
	_padding;
	constructor(e, t, n) {
		var r;
		let a = this, d = [[]], p = d, x, S = 0, C = 0, T = 0, E = [], O = -10, j = -10, M = 0, N = 0xffffffff, P = 0;
		function pe(e, t) {
			a.head = M = e, a.count = P = t, a.mask = N;
		}
		pe(0, 0);
		function me(e, t, n = 0, r = P - 1) {
			let i = n, a = r;
			for (; n <= r;) {
				let i = n + r >> 1, a = t[M + i & N];
				if (a < e) n = i + 1;
				else if (a > e) r = i - 1;
				else return i;
			}
			return r < i ? i : n > a ? a : e - t[M + r & N] <= t[M + n & N] - e ? r : n;
		}
		let F = e.pxRatio ?? ec;
		function he(e) {
			F = a.pxRatio = e ?? ec;
			for (let e of pr) nr(e, F);
			fl(a.width, a.height, !0);
		}
		a.pxRatio = F, a.setPxRatio = he, a.valToPosH = m0, a.valToPosV = h0;
		let nt = !1;
		a.status = 0;
		let rt = a.root = cc(mi);
		e.id !== void 0 && (rt.id = e.id), rc(rt, e.class), e.title && (cc(_i, rt).textContent = e.title);
		let I = sc("canvas"), ft = a.ctx = I.getContext("2d") ?? re("no canvas 2d context"), L = ft, tn = cc(ea, rt), rn = e.gpu !== !1, an, on = !1;
		function sn() {
			a.redraw(!1);
		}
		let cn = new AbortController();
		function ln(e, t, n, r = !0) {
			t.addEventListener(e, n, {
				passive: r,
				signal: cn.signal
			});
		}
		let un = a.under = cc(ta, tn);
		tn.appendChild(I);
		let pn = a.over = cc(ra, tn), mn = a.theme = le({}, dm), hn = ie(cm), _n = sc("i", ia, rt);
		_n.style.color = "inherit";
		for (let e of hn) _n.style[lm[e]] = cm[e];
		let rr = getComputedStyle(_n);
		function sr() {
			let e = !1;
			for (let t = 0; t < hn.length; t++) {
				let n = hn[t], r = rr[lm[n]] || dm[n];
				r !== mn[n] && (mn[n] = r, e = !0);
			}
			e && nt && (dh++, cl ||= !!lo && 0 <= K.left, f1());
		}
		a.syncTheme = sr;
		let { data: cr, ...lr } = e;
		e = ce(lr), cr !== void 0 && (e.data = cr);
		for (let t of e.plugins ?? []) t.opts && (e = t.opts(a, e) || e);
		let ur = e.ms || .001, dr = cf(e.series ?? [], rf, af), fr = cf(e.axes ?? [], _d, ef, !0), z = a.series = [], pr = a.axes = [], B = a.scales = {}, hr = a.bands = [];
		a.opts = e;
		for (let t of e.bands ?? []) hr.push(mv(t));
		let V = dr[0]?.scale ?? rf.scale, H = dr.some((e) => e.xy !== void 0), gr = {
			axes: u_,
			series: uh
		}, _r = (e.drawOrder || ["axes", "series"]).map((e) => gr[e]);
		function ei(t) {
			if (B[t] !== void 0) return;
			let n = e.scales?.[t] ?? {}, r = n.from;
			r !== void 0 && ei(r);
			let i = le({}, r === void 0 ? t == V ? of : sf : B[r], n), o = i.range;
			if (r === void 0) {
				let e = i.time;
				if (t !== V || H && !e) {
					if (Array.isArray(o) && (o[0] === void 0 || o[1] === void 0)) {
						let e = o[0], t = o[1];
						o = {
							min: e === void 0 ? tt : {
								mode: "always",
								hard: e,
								soft: e
							},
							max: t === void 0 ? tt : {
								mode: "always",
								hard: t,
								soft: t
							}
						};
					}
					typeof o == "object" && !Array.isArray(o) && (o = function(e) {
						return (t, n) => ot(n) ? at(n, e, !1) : ne;
					}(o));
				}
				o ||= e ? st : i.distr == "log" ? lt : i.distr == "asinh" ? ut : t == V && !H ? st : ct;
			}
			let s = {
				...i,
				key: t,
				range: D(o),
				auto: D(r === void 0 && Array.isArray(o) ? !1 : i.auto),
				clamp: D(i.clamp || dt),
				fwd: i.fwd ?? k,
				bwd: i.bwd ?? k,
				valToPct: k,
				min: i.min,
				max: i.max,
				_min: NaN,
				_max: NaN,
				_range: [NaN, NaN]
			};
			s.valToPct = s.distr == "log" ? function(e, t) {
				return (n) => (f(0 < n ? n : t.clamp(e, n, t.min ?? NaN, t.max ?? NaN, t.key)) - t._min) / (t._max - t._min);
			}(a, s) : function(e) {
				switch (e.distr) {
					case "asinh": return (t) => (g(t, e.asinh) - e._min) / (e._max - e._min);
					case "custom": return (t) => (e.fwd(t) - e._min) / (e._max - e._min);
					default: return (t) => (t - e._min) / (e._max - e._min);
				}
			}(s), B[t] = s;
		}
		ei("x"), ei("y");
		for (let e of dr) ei(e.scale);
		for (let e of fr) ei(e.scale);
		for (let t in e.scales) ei(t);
		let U = B[V], ti = U.distr, ni = !H && U.time && ti == "linear" && U.smooth !== !1 ? new us() : void 0, fi = +(e.pxAlign ?? 1), na = +(e.pxAlign ?? (ni !== void 0 && U.span !== void 0 ? 0 : 1)), ga = i1(fi), _a = i1(na), eo = U.ori == "horizontal" ? m0 : h0, to = U.ori == "horizontal" ? h0 : m0;
		rc(rt, U.ori == "horizontal" ? hi : gi);
		let W = {}, no = {};
		for (let e in B) {
			let t = B[e];
			if (t.min === void 0 && t.max === void 0) continue;
			let n = W[e] = no[e] = new o0();
			n.min = t.min ?? NaN, n.max = t.max ?? NaN, t.min = t.max = void 0;
		}
		let ro = e.tzDate || e.fmtDate ? _0(ur, e.tzDate, e.fmtDate) : ((r = ev.get(ur)) === void 0 && ev.set(ur, r = _0(ur, void 0, void 0)), r), io = [], ao = le({}, id, e.legend), so = le({}, cd, e.cursor), G = a.legend = {
			...ao,
			idxs: io,
			markers: {
				...ao.markers,
				width: D(ao.markers.width),
				dash: D(ao.markers.dash),
				stroke: D(ao.markers.stroke),
				fill: D(ao.markers.fill)
			}
		}, K = a.cursor = {
			...so,
			idxs: io,
			dataIdx: so.dataIdx ?? function(e, t, n, r) {
				let i = z[t].xy;
				if (i !== void 0) return eu(t, i);
				if (t == 0 || n === void 0 || r === void 0) return n;
				let { skip: a, prox: o, bias: s } = K.hover, c = o(e, t, n, r) ?? 1e400, l = 0 <= c && c < 1e400, u = p[t], d = z[t].gapValue;
				if (!a.has(tu(u[M + n & N], d))) return l && c < R(_l(n)) ? void 0 : n;
				let f = -1, h = -1;
				if (s == 0 || s == -1) for (let e = n - 1; X <= e && f < 0; e--) a.has(tu(u[M + e & N], d)) || (f = e);
				if (s == 0 || s == 1) for (let e = n + 1; e <= Z && h < 0; e++) a.has(tu(u[M + e & N], d)) || (h = e);
				if (!(f < 0 && h < 0)) {
					if (l) {
						let e = f < 0 ? m : _l(f), t = h < 0 ? m : -_l(h);
						return e <= t ? e <= c ? f : void 0 : t <= c ? h : void 0;
					}
					return h < 0 ? f : f < 0 ? h : n - f <= h - n ? f : h;
				}
			},
			points: {
				...so.points,
				show: D(so.points.show),
				size: D(so.points.size),
				width: D(so.points.width),
				stroke: D(so.points.stroke),
				fill: D(so.points.fill)
			},
			hover: {
				...so.hover,
				prox: D(so.hover.prox),
				skip: new Set(so.hover.skip).add(void 0)
			}
		}, co = G.show, lo = K.show, po = G.markers, ho = sc("table", ua), ts = sc("tbody", void 0, ho), ns = [], rs = [], is = G.live ? G.columns : void 0, as = is !== void 0, ss = is?.length ?? +G.live;
		if (co) {
			if (rt.appendChild(ho), G.mount(a, ho), as) {
				let e = sc("tr", void 0, sc("thead", void 0, ho, ts));
				sc("th", void 0, e);
				for (let t of is) sc("th", ma, e).textContent = t;
			} else rc(ho, da), G.live && rc(ho, "u-live");
		}
		let cs = 0, ls = 0, q = 0, J = 0, fs = 0, ps = 0, _s = 0, tc = 0, nc = 0, lc = 0, uc = 0, dc = 0, fc = 0, pc = 0;
		a.bbox = {
			left: 0,
			top: 0,
			width: 0,
			height: 0
		};
		let mc = !1, hc = !1, gc = !1, cl = !1, dl = !1;
		function fl(e, t, n) {
			(n || e != a.width || t != a.height) && pl(e, t), d_(!1), gc = !0, hc = !0, f1();
		}
		function pl(e, t) {
			a.width = cs = q = e, a.height = ls = J = t, fs = ps = 0, function() {
				_u[0] = _u[1] = _u[2] = _u[3] = !1;
				for (let e = 0; e < pr.length; e++) {
					let t = pr[e];
					if (!t.show || !t._show) continue;
					let n = t._side, r = t._size + (t.label === void 0 ? 0 : t.labelSize);
					r <= 0 || (_u[n] = !0, n & 1 ? (q -= r, n == 3 && (fs += r)) : (J -= r, n == 0 && (ps += r)));
				}
				q -= nd[1] + nd[3], fs += nd[3], J -= nd[2] + nd[0], ps += nd[0];
			}(), function() {
				ml[0] = ps, ml[1] = fs + q, ml[2] = ps + J, ml[3] = fs;
				for (let e = 0; e < pr.length; e++) {
					let t = pr[e];
					t.show && t._show && (t._pos = gl(t._side, t._size), t.label !== void 0 && (t._lpos = gl(t._side, t.labelSize)));
				}
			}();
			let n = a.bbox;
			rg.clear(), uc = n.left = w(fs * F, .5), dc = n.top = w(ps * F, .5), fc = n.width = w(q * F, .5), pc = n.height = w(J * F, .5);
		}
		a.setSize = function({ width: e, height: t }) {
			fl(e, t);
		};
		let ml = [
			0,
			0,
			0,
			0
		];
		function gl(e, t) {
			let n = ml[e];
			return ml[e] += e + 1 & 2 ? t : -t, n;
		}
		function _l(e) {
			return K.left - eo(p[0][M + e & N], U, U.ori == "horizontal" ? q : J, 0);
		}
		function eu(e, t) {
			let { x: n, y: r, size: i } = t, o = z[e], s = B[o.scale], c = U.ori == "horizontal", l = c ? q : J, d = c ? J : q, f = c ? K.left : K.top, p = c ? K.top : K.left, h = K.hover.prox(a, e, 0, 0) ?? p0, g = m, _;
			for (let e = 0; e < n.length; e++) {
				let t = (i === void 0 ? o.points.size : i[e]) / 2, a = eo(n[e], U, l, 0) - f, c = to(r[e], s, d, 0) - p, m = u(a * a + c * c) - t;
				m <= 0 ? t < g && (g = t, _ = e) : g == 1e400 && m <= h && (h = m, _ = e);
			}
			return _;
		}
		function tu(e, t) {
			return e === t ? null : e;
		}
		let nu = (e) => K.event = e, ru = K.points, iu = K.focus, au = 0 <= iu.prox, ou = au && ru.one, pu = [], mu = [], hu = [];
		function gu(e, t) {
			let n = t == 0 ? void 0 : e.xy;
			t > 0 && n !== void 0 != H && re("uPlot: either every series of a chart has its own xy columns or none does.");
			let r = !H && B[e.scale].time, i = e.value, o = e.width ?? 1, s = +(e.pxAlign ?? na), l = D(e.stroke || void 0), u = function(e) {
				return v(3 + (e || 1) * 2, 3);
			}(c(1, o)), d = le({
				size: u,
				width: c(1, u * .2),
				stroke: l,
				space: u * 2,
				paths: d0
			}, e.points), f = t == 0, p = {
				...e,
				xy: n,
				_xRange: new o0(),
				value: typeof i == "function" ? i : r ? ae(i) ? mo(ro.tzDate, ro.fmtDate(i)) : ro.seriesVal : ad,
				label: e.label || (r ? "Time" : "Value"),
				width: o,
				paths: e.paths || (n === void 0 ? u0 : f0) || ee,
				fillTo: D(e.fillTo || e1),
				pxAlign: s,
				pxRound: i1(s),
				stroke: l,
				fill: D(e.fill || void 0),
				gaps: D(e.gaps),
				gapValue: f ? NaN : e.gapValue ?? NaN,
				maxGap: f ? m : e.maxGap ?? 1e400,
				min: NaN,
				max: NaN,
				points: {
					...d,
					show: D(n === void 0 && d.show),
					filter: D(d.filter),
					fill: D(d.fill),
					stroke: D(d.stroke),
					paths: D(d.paths),
					pxAlign: s,
					_stroke: void 0,
					_fill: void 0,
					_paths: void 0
				},
				_stroke: void 0,
				_fill: void 0,
				_paths: void 0,
				_focus: void 0,
				_paintAt: -1,
				_paintX: -1
			};
			if (z.splice(t, 0, p), dh++, co && function(e, t) {
				let n = [];
				if (rs.splice(t, 0, n), G.values.splice(t, 0, Array(is?.length ?? 1).fill(void 0)), t == 0 && (as || !G.live || H)) {
					ns.splice(t, 0, void 0);
					return;
				}
				let r = sc("tr", fa, ts, ts.childNodes[t]);
				ns.splice(t, 0, r), rc(r, e.class), e.show || rc(r, oa);
				let i = sc("th", void 0, r);
				if (po.show) {
					let e = cc(pa, i);
					if (0 < t) {
						let n = po.width(a, t);
						n && (e.style.border = `${n}px ${po.dash(a, t)} ${po.stroke(a, t)}`), e.style.background = po.fill(a, t);
					}
				}
				let o = cc(ma, i);
				oc(e.label) ? o.appendChild(e.label) : o.textContent = e.label, 0 < t && !po.show && (o.style.color = 0 < e.width ? po.stroke(a, t) : po.fill(a, t));
				for (let e = 0; e < ss; e++) n.push({
					node: sc("td", ha, r).appendChild(r.ownerDocument.createTextNode("--")),
					shown: "--"
				});
			}(p, t), lo) {
				let e = (ou ? t == 0 : 0 < t) ? function(e, t) {
					let n = ru.show(a, t);
					if (oc(n)) return rc(n, la), rc(n, e.class), _c(n, -10, -10, q, J), pn.insertBefore(n, pu[t] ?? null), n;
				}(p, t) : void 0;
				io.splice(t, 0, void 0), pu.splice(t, 0, e), mu.splice(t, 0, 0), hu.splice(t, 0, 0);
			}
			l3("addSeries", t);
		}
		a.addSeries = function(e, t = z.length) {
			let n = lf(e, t, rf, af);
			ei(n.scale), ny(void 0), gu(n, t);
		}, a.delSeries = function(e) {
			ny(void 0), z.splice(e, 1), dh++, co && (G.values.splice(e, 1), rs.splice(e, 1), ns.splice(e, 1)[0]?.remove()), lo && (io.splice(e, 1), pu.splice(e, 1)[0]?.remove(), mu.splice(e, 1), hu.splice(e, 1)), l3("delSeries", e);
		};
		let _u = [
			!1,
			!1,
			!1,
			!1
		];
		function ed(e, t) {
			let n = ir[e.side], r = B[e.scale] === void 0 ? n & 1 ? z[1].scale : V : e.scale, i = B[r], o = i.time;
			if (Array.isArray(e.incrs)) for (let t of e.incrs) y.has(t) || y.set(t, b(t));
			let s = {
				...e,
				scale: r,
				size: D(e.size),
				space: D(e.space),
				rotate: D(e.rotate),
				incrs: D(e.incrs || (i.distr == "ordinal" ? mt : o ? ro.incrs : ht)),
				splits: D(e.splits || (o && i.distr == "linear" ? ro.splits : i.distr == "log" ? en : i.distr == "asinh" ? nn : _t)),
				values: function(e, t) {
					return typeof e == "function" ? e : e === void 0 ? er(t ? ro.vals : gn) : ae(e) ? er(function(e, t) {
						let n = mr(t), r = se((t) => n(e(t)), oo);
						return (e, t, n, i, a, o) => {
							for (let e = 0; e < t.length; e++) {
								let n = t[e];
								o[e] = n === void 0 ? void 0 : r(n);
							}
							return o.length = t.length, o;
						};
					}(ro.tzDate, e)) : ((e) => Array.isArray(e[0]))(e) ? er(fo(ro.tzDate, uo(e, ro.fmtDate))) : () => e;
				}(e.values, o),
				filter: D(e.filter || ((i.distr == "log" || i.distr == "asinh") && i.log == 10 ? dn : i.distr == "log" && i.log == 2 ? fn : A)),
				stroke: D(e.stroke),
				grid: {
					...e.grid,
					stroke: D(e.grid.stroke)
				},
				ticks: {
					...e.ticks,
					stroke: D(e.ticks.stroke)
				},
				border: {
					...e.border,
					stroke: D(e.border.stroke)
				},
				_show: e.show,
				_side: n,
				_font: tr(e.font, F),
				_labelFont: tr(e.labelFont, F),
				_size: 0,
				_pos: 0,
				_lpos: 0,
				_space: 0,
				_rotate: 0,
				_found: [0, 0],
				_incr: 0,
				_incrs: [],
				_tickVals: [],
				_canOffs: [],
				_splits: [],
				_splitBuf: [],
				_wideBuf: [],
				_filtered: [],
				_values: [],
				_fmtBuf: [],
				_split: [],
				_lines: [],
				_wideFmt: [],
				_wideSplit: [],
				_wideLines: []
			};
			pr.push(s), s._size = s.show ? s.size(a, void 0, t, 0) : 0, 0 < s._size && (_u[n] = !0, s._el = cc(aa, tn));
		}
		let td = a.padding = (e.padding ?? [
			void 0,
			void 0,
			void 0,
			void 0
		]).map((e) => e === void 0 ? or : D(e)), nd = a._padding = [
			0,
			0,
			0,
			0
		], X = 0, Z = -1, rd = dr[0].idxs, Q = te, od = te, sd;
		function ld(e) {
			return z[e].xy?.x ?? Q;
		}
		function ud(e) {
			return z[e].xy?.y ?? p[e];
		}
		let dd = !1, fd = "auto";
		function pd(e) {
			a.follow = fd = e;
		}
		let md = !1;
		function hd(e, t) {
			let n = U.span;
			if (e === void 0 && t === void 0 || P == 0 && n !== void 0) return "auto";
			if (P == 0 || t === void 0) return "tail";
			let r = Q[M + P - 1 & N], i = ni !== void 0 && ni.on ? ni.lag : 0;
			if (e === void 0 || !(t >= r - i - (t - e) * .05)) return "none";
			if (n === void 0) return "tail";
			let a = r - Q[M & N], o = 0 < a && a < n ? a : n, s = o - (t - e), c = o < n ? 2 * i : 0;
			return -o * 1e-6 <= s && s <= c + o * 1e-6 ? "auto" : "tail";
		}
		function gd() {
			if (!(ti != "ordinal" || H)) {
				(sd === void 0 || sd.length != od.length) && (sd = new Int32Array(od.length));
				for (let e = 0; e < P; e++) sd[M + e & N] = e;
				p[0] = Q = sd;
			}
		}
		let tf = !1, nf = !1;
		function uf(e, t) {
			let n = H ? void 0 : t?.ring;
			d = H || e === void 0 || e.length == 0 ? [[]] : e, od = Q = d[0];
			let r = od.length;
			n !== void 0 && r !== n.capacity && re("uPlot.setData: the columns are not those of `ring`."), N = n === void 0 ? 0xffffffff : r - 1, H ? df() : pe(n?.head ?? 0, n?.count ?? r), p = ti == "ordinal" ? d.slice() : d, a.data = d, a._data = p, n !== void 0 && function(e) {
				if (e !== x || e.revision !== S || d.length !== E.length) return !1;
				for (let e = 0; e < d.length; e++) if (d[e] !== E[e]) return !1;
				let t = e.appended - C, n = e.prepended - T;
				return t + n > c(64, P >> 4) ? !1 : (up(c(0, P - t), P), up(0, s(n, P)), !0);
			}(n) || lp(), function(e) {
				if (x = e, e !== void 0) {
					S = e.revision, C = e.appended, T = e.prepended, E.length = d.length;
					for (let e = 0; e < d.length; e++) E[e] !== d[e] && (E[e] = d[e], lu(d[e]));
				}
			}(n), t?.fit !== !1 && pd("auto"), tf = !0, p1();
		}
		a.setData = uf;
		function df() {
			let e = 0;
			for (let t = 1; t < z.length; t++) e += z[t].xy?.x.length ?? 0;
			pe(0, e);
		}
		let ff = 0, pf = 0, ep = !0;
		function np(e) {
			return e.on && U.span !== void 0 && (fd == "tail" || fd == "auto" && U.auto(a, !0));
		}
		function rp(e, t, n) {
			if (fd == "tail") return t - n;
			let r = U.span ?? 0, i = Q[M & N], a = e.newest - i - e.lag;
			return N <= P && a < r ? t - a : c(i, t - r);
		}
		let ip = 0, ap = 0;
		function op() {
			dd = fd == "auto", $(V, ip, ni?.shown);
		}
		function sp(e) {
			let t = ni;
			if (t === void 0 || r1 || !m_ && rt.isConnected) return !1;
			let n = t.stale(e);
			if (fd == "none") return !n;
			let r = U.min, i = U.max;
			if (!np(t) || r === void 0 || i === void 0) return !1;
			i !== t.shown && (t.start(i, e), t.shown = i);
			let a = n ? c(i, t.newest) : t.advance(e), o = n || t.newest <= a, s = rp(t, a, i - r), l = U.ori == "horizontal" ? q : J, u = 1e3 / (typeof U.smooth == "number" ? U.smooth : 30), d = e - ap >= u - 4 && !t.expects(e, u / 2);
			return i < a && s < a && (o || d && (a - s) * .25 <= (a - i) * l) && (ap = e, ip = s, t.shown = a, function(e, t) {
				if (!tv || f_ || p_ || U.layer === !1 || !(t <= iv) || R(t - e - rv) > 1e-4 * rv) return !1;
				U.min = U._min = e, U.max = U._max = t, X = me(e, Q), Z = me(t, Q), 1 < Z - X && (Q[X + M & N] < e && X++, t < Q[Z + M & N] && Z--);
				for (let e = 0; e < z.length; e++) z[e].idxs[0] = X, z[e].idxs[1] = Z;
				let n = (t - nv) / rv * q;
				return i0?.slide(n), l0?.slide(n), l3("setScale", V), lo && 0 <= K.left && (dy(!1, !0), G.show && G.live && ay()), !0;
			}(s, a) || m1(op)), o && (t.shown = NaN), !o;
		}
		function cp() {
			ni !== void 0 && (function(e) {
				ds.delete(e) && ds.size == 0 && ms();
			}(sp), ni.shown = NaN);
		}
		function lp() {
			ep = !0;
			for (let e = 0; e < d.length; e++) {
				let t = d[e];
				t !== void 0 && (cu(t), a_(t));
			}
		}
		function up(e, t) {
			if (t <= e) return;
			let n = M + e & N, r = M + t - 1 & N;
			for (let e = 0; e < d.length; e++) n <= r ? uu(d[e], n, r) : (uu(d[e], n, N), uu(d[e], 0, r));
		}
		function dp() {
			dd = !0;
			let e, t;
			if (!H) {
				if (0 < P) {
					X = rd[0] = 0, Z = rd[1] = P - 1, e = Q[M & N], t = Q[M + Z & N];
					let n = U.span;
					n !== void 0 && (e < t - n || e == t) && (e = t - n), e == t && (ti == "log" ? [e, t] = ge(e, e, U.log, !1) : ti == "asinh" ? [e, t] = _e(e, e, U.log, !1) : U.time ? t = e + i(86400 / ur) : [e, t] = it(e, t, et, !0));
				} else X = rd[0] = 0, Z = rd[1] = -1;
			}
			$(V, e, t);
		}
		let fp, pp, mp, hp, gp, _p, em, tm, nm, am = 1;
		function sm() {
			fp = pp = mp = gp = _p = em = tm = nm = hp = void 0, am = 1;
		}
		function um(e, t, n, r, i, a) {
			let o = e ?? "#0000", s = n ?? te, c = r ?? "butt", l = i ?? "#0000", u = a ?? "round", d = t ?? 1;
			o != fp && (L.strokeStyle = fp = o), l != pp && (L.fillStyle = pp = l), d != mp && (L.lineWidth = mp = d), u != gp && (L.lineJoin = gp = u), c != _p && (L.lineCap = _p = c), s != hp && L.setLineDash(hp = s);
		}
		function fm(e, t, n, r) {
			t != pp && (L.fillStyle = pp = t), e != em && (L.font = em = e), n != tm && (L.textAlign = tm = n), r != nm && (L.textBaseline = nm = r);
		}
		let pm = new o0(), mm = {};
		function hm(e, t, n, r, i, o = 0, l = go) {
			if (i.length != 0 && e.auto(a, dd) && n.min !== n.min) {
				if (r.min !== r.min || r.max !== r.max) {
					let t = ni !== void 0 && ni.on && fd != "none" && X <= Z, n = H ? 0 : t ? c(0, X - 1) : X, a = H ? i.length - 1 : t ? P - 1 : Z, s = a - n + 1, u = !H && o == 0 && e.distr != "log" && s > 1024 ? du(i, s, s >= (U.ori == "horizontal" ? cs : ls) * F * 256, l) : void 0;
					if (u !== void 0) fu(u, i, M, N, n, a), r.min = Y[0], r.max = Y[1];
					else {
						let t = o == 0 ? os(i, l, M, N, n, a) : i;
						o == 0 ? fe(t, n, a, o, e.distr == "log", M, N) : fe(t, n, a, o, e.distr == "log", M, N, l.gapValue), r.min = de[0], r.max = de[1];
					}
				}
				t.min = s(t.min, r.min), t.max = c(t.max, r.max);
			}
		}
		function gm(e) {
			return e.min === void 0 || W[V] !== void 0 && !e._pin && !(md && e.hold) && e.auto(a, dd);
		}
		let _m = [], nh = 0;
		function rh(e) {
			let t = _m.indexOf(e);
			return 0 <= t && t < nh;
		}
		function ih(e, t) {
			return e.distr == "log" ? f(t) : e.distr == "asinh" ? g(t, e.asinh) : e.distr == "custom" ? e.fwd(t) : t;
		}
		function oh(e, t) {
			if (function(e, t) {
				if (!tg(e._paintAt, e._paintX)) return;
				let n = e.points;
				ph = !1, e._stroke = e.stroke(a, t), e._fill = e.fill(a, t), n._stroke = n.stroke === e.stroke ? e._stroke : n.stroke(a, t), n._fill = n.fill(a, t), e._paintAt = dh, e._paintX = ph ? fh : -1;
			}(e, t), e._paths !== void 0) return;
			let n, r;
			if (e.xy !== void 0) n = 0, r = e.xy.x.length - 1;
			else {
				let i = p[t], a = e.gapValue;
				for (n = _(X - 1, 0, P - 1), r = _(Z + 1, 0, P - 1); !ue(i[n + M & N], a) && 0 < n;) n--;
				for (; !ue(i[r + M & N], a) && r < P - 1;) r++;
			}
			e._paths = e.paths(a, t, n, r) ?? !1, e.points._paths = void 0;
		}
		function sh(e, t) {
			let n = e.points;
			if (n._paths === void 0) {
				let r = e._paths ? e._paths.gaps : void 0, i = n.show(a, t, X, Z, r), o = n.filter(a, t, i, r);
				n._paths = i || o ? n.paths(a, t, X, Z, o) ?? !1 : !1;
			}
		}
		function lh(e, t) {
			sh(e, t);
			let n = e.points;
			n._paths && function(e, t) {
				let n = v(e.width * F, 3), r = e._fill ?? (0 < n ? mn.bg : e._stroke);
				ag(e.pxAlign, n, 1), lg(e._stroke, n, e.dash, e.cap, r, t.stroke, t.fill, t.flags ?? 0, t.clip), ag(e.pxAlign, n, -1);
			}(n, n._paths);
		}
		function uh() {
			if (P <= 0) return;
			(uc != mh || dc != hh || fc != gh || pc != _h || F != eg) && (mh = uc, hh = dc, gh = fc, _h = pc, eg = F, dh++);
			let e = !1;
			for (let t = 1; t < z.length && !e; t++) e = !!z[t]._focus;
			(e &&= am != iu.alpha) && (L.globalAlpha = am = iu.alpha);
			for (let e = 1; e < z.length; e++) z[e].show && oh(z[e], e);
			(function() {
				if (!rn || tp || tv || am != 1 || hr.length > 0 || a3.draw?.length || a3.drawSeries?.length || _r[_r.length - 1] !== uh || I.parentNode !== tn || !rt.isConnected) return !1;
				let e = !1, t = 0;
				for (let n = 1; n < z.length; n++) {
					let r = z[n];
					if (!r.show) continue;
					let i = r._paths;
					if (i) {
						if (!(i instanceof ig) || i.vertices() === void 0 || r.alpha != 1 || e && r._fill) return !1;
						if (r._stroke && 0 < r.width) {
							if (r.dash?.length || !og(r._stroke) || !String(L.strokeStyle).startsWith("#") || i.clip !== void 0 && (i.gaps?.length ?? 0) > 32) return !1;
							e = !0, t += i.pointsLength / 2 * r.width * F;
						}
					}
					if (sh(r, n), r.points._paths) return !1;
				}
				return !e || t < 4e3 ? !1 : mf !== void 0 || (function(e) {
					gf.add(e), hf || (hf = !0, requestAnimationFrame(_f));
				}(sn), !1);
			})() && (on = (an ??= new im(I)).open(I.width, I.height));
			for (let e = 1; e < z.length; e++) {
				let t = z[e];
				if (!t.show) continue;
				let n = am;
				am != t.alpha && (L.globalAlpha = am = t.alpha), t._paths && sg(e, t, t._paths), lh(t, e), am != n && (L.globalAlpha = am = n), l3("drawSeries", e);
			}
			e && (L.globalAlpha = am = 1);
		}
		let dh = 0, fh = 0, ph = !1, mh = 0, hh = 0, gh = 0, _h = 0, eg = 0;
		function tg(e, t) {
			return e != dh || t >= 0 && t != fh;
		}
		function ng(e, t, n) {
			return (n !== e._high || tg(e._paintAt, e._paintX)) && (ph = !1, e._fill = e.fill(a, t, n), e._high = n, e._paintAt = dh, e._paintX = ph ? fh : -1), e._fill;
		}
		let rg = /* @__PURE__ */ new Map();
		function ag(e, t, n) {
			if (e != 1) return;
			let r = t % 2;
			r == 1 ? n == 1 ? L.translate(.5, .5) : L.translate(-.5, -.5) : r != 0 && L.translate(n * r / 2, n * r / 2);
		}
		function og(e) {
			if (!e) return !1;
			e != fp && (L.strokeStyle = fp = e);
			let t = L.strokeStyle;
			return typeof t == "string" && !t.startsWith("rgba") && !t.includes("/");
		}
		function sg(e, t, n) {
			var r;
			if (n.image !== void 0) {
				let { source: e, left: t, top: r, width: i, height: a } = n.image;
				L.imageSmoothingEnabled = !1, L.drawImage(e, t, r, i, a), L.imageSmoothingEnabled = !0;
				return;
			}
			let i = n._stroke === void 0 ? t._stroke : n._stroke, o = n._fill === void 0 ? t._fill : n._fill, l = v((n._width ?? t.width) * F, 3), u, d;
			if (n instanceof ig) {
				if (d = o || t1(a, e) !== void 0 ? n.fill : void 0, on && an !== void 0) n.direct(!1), function(e, t, n, r, i) {
					var a, o;
					let l = n.vertices();
					if (l === void 0 || !r || !(0 < i) || !og(r)) return;
					let u = t.pxAlign == 1 ? i % 2 : 0, d = u == 1 ? .5 : u / 2, f = e.line(l, n.pointsLength, (a = String(L.strokeStyle), (o = rm.get(a)) === void 0 && rm.set(a, o = Float32Array.of(parseInt(a.slice(1, 3), 16) / 255, parseInt(a.slice(3, 5), 16) / 255, parseInt(a.slice(5, 7), 16) / 255)), o), i, d), p = U.ori == "horizontal", m = i / 2 - d, h = uc - m, g = dc - m, _ = h + fc + i, v = g + pc + i, y = p ? _ : v, b = n.clip === void 0 ? void 0 : n.gaps, x = p ? h : g;
					for (let t = 0; b !== void 0 && t < b.length; t++) {
						let n = b[t];
						if (n[1] <= n[0]) continue;
						let r = s(n[0] + d, y);
						p ? e.clip(f, x, g, r, v) : e.clip(f, h, x, _, r), x = c(x, n[1] + d);
					}
					p ? e.clip(f, x, g, y, v) : e.clip(f, h, x, _, y);
				}(an, t, n, i, l), u = void 0;
				else {
					let e = ch(t, F) && am == 1 && og(i);
					u = n.direct(e) ? n : e ? n.chunks : n.stroke;
				}
			} else u = n.chunks !== void 0 && am == 1 && og(i) ? n.chunks : n.stroke, d = n.fill;
			ag(t.pxAlign, l, 1), function(e, t, n, r, i, a, o, s, c, l, u) {
				let d = !1;
				for (let f = 0; c != 0 && f < hr.length; f++) {
					let p = hr[f];
					if (p.series[0] != e) continue;
					let m = z[p.series[1]], h = m?._paths;
					if (!h) continue;
					let g = h.band;
					Array.isArray(g) && (g = p.dir == 1 ? g[0] : g[1]);
					let _ = ud(p.series[1]);
					m.show && g && cg(_, X, Z, m.gapValue) && (lg(t, n, r, i, ng(p, f, a) || a, o, s, c, l, u, h.clip, g), d = !0);
				}
				d || lg(t, n, r, i, a, o, s, c, l, u);
			}(e, i, l, t.dash, t.cap, o, u, d, n.flags ?? 0, ((r = rg.get(l)) === void 0 && ((r = new Path2D()).rect(uc - l / 2, dc - l / 2, fc + l, pc + l), rg.set(l, r)), r), n.clip), ag(t.pxAlign, l, -1);
		}
		function cg(e, t, n, r) {
			for (let i = t; i <= n; i++) {
				let t = e[M + i & N];
				if (t != null && t === t && t !== r) return !0;
			}
			return !1;
		}
		function lg(e, t, n, r, i, a, o, s, c, l, u, d) {
			um(e, t, n, r, i), (c || l || d) && (L.save(), c && L.clip(c), l && L.clip(l)), d ? (s & 3) == 3 ? (L.clip(d), u && L.clip(u), hg(i, o), mg(e, a, t)) : s & 2 ? (hg(i, o), L.clip(d), mg(e, a, t)) : s & 1 && (L.save(), L.clip(d), u && L.clip(u), hg(i, o), L.restore(), mg(e, a, t)) : (hg(i, o), mg(e, a, t)), (c || l || d) && L.restore();
		}
		function ug(e, t) {
			L.strokeStyle = t, fp = void 0, Array.isArray(e) ? e.forEach(fg) : L.stroke(e);
		}
		function dg(e, t) {
			L.fillStyle = t, pp = void 0, Array.isArray(e) ? e.forEach(pg) : L.fill(e);
		}
		function fg(e) {
			L.stroke(e);
		}
		function pg(e) {
			L.fill(e);
		}
		function mg(e, t, n) {
			0 < n && t !== void 0 && (t instanceof Map ? t.forEach(ug) : e && (t instanceof ig ? t.trace(L) : Array.isArray(t) ? t.forEach(fg) : L.stroke(t)));
		}
		function hg(e, t) {
			t !== void 0 && (t instanceof Map ? t.forEach(dg) : e && (Array.isArray(t) ? t.forEach(pg) : L.fill(t)));
		}
		function _g(e, t, n, r) {
			let i = pr[e], o = i._found ??= [0, 0];
			if (r <= 0) o[0] = o[1] = 0;
			else {
				let s = i._space = i.space(a, e, t, n, r);
				gt(t, n, i._incrs = i.incrs(a, e, t, n, r, s), r, s, o);
			}
			return o;
		}
		function e_(e, t, n, r, i, a, o, s, c, l) {
			ag(l, a, 1), um(o, a, s, c, o), L.beginPath();
			for (let a = 0; a < e.length; a++) t[a] !== void 0 && (n == 0 ? (L.moveTo(e[a], r), L.lineTo(e[a], i)) : (L.moveTo(r, e[a]), L.lineTo(i, e[a])));
			L.stroke(), ag(l, a, -1);
		}
		function t_(e) {
			let t = !0;
			for (let n = 0; n < pr.length; n++) {
				let r = pr[n];
				if (!r.show) continue;
				let i = B[r.scale];
				i.min !== void 0 != r._show && (r._show = i.min !== void 0, t = !1, d_(!1));
				let s = i.min, c = i.max;
				if (s === void 0 || c === void 0) continue;
				let l = r._side, u = _g(n, s, c, l & 1 ? J : q), d = u[1];
				if (d == 0) continue;
				let f = r._splits = r.splits(a, n, s, c, u[0], d, i.distr == "ordinal", r._splitBuf), p = f, m = u[0];
				if (i.distr == "ordinal") {
					p = r._tickVals, p.length = f.length;
					for (let e = 0; e < f.length; e++) p[e] = od[f[e] < P ? M + f[e] & N : od.length];
					m = od[f[1] + M & N] - od[f[0] + M & N];
				}
				r._tickVals = p, r._incr = m;
				let h = r._values = r.values(a, r.filter(a, p, n, d, m, r._filtered), n, d, m, r._fmtBuf);
				o_(h, r._split, r._lines), r._rotate = l == 2 ? r.rotate(a, h, n, d) : 0;
				let g = r._size;
				r._size = o(r.size(a, h, n, e)), g !== void 0 && r._size != g && (t = !1);
			}
			return t;
		}
		function n_(e) {
			let t = !0;
			for (let n = 0; n < 4; n++) {
				let r = td[n](a, ar[n], _u, e);
				r != nd[n] && (t = !1), nd[n] = r;
			}
			return t;
		}
		let r_ = [0], i_ = [1];
		function o_(e, t, n) {
			t.length = n.length = e.length;
			for (let r = 0; r < e.length; r++) {
				let i = e[r];
				i !== t[r] && (t[r] = i, n[r] = i === void 0 ? void 0 : c0("" + i));
			}
		}
		function s_(e, t, n, r) {
			r ? (L.save(), L.translate(t, n), L.rotate(r), L.fillText(e, 0, 0), L.restore()) : L.fillText(e, t, n);
		}
		function c_(e, t, n, r) {
			let o = e._side, s = i((e._lpos + e.labelGap * (o + 1 & 2 ? 1 : -1)) * F), c = typeof t == "function" ? t(a, n, e._found[0], e._found[1]) : t;
			fm(e._labelFont[0], r, "center", o == 2 ? "top" : ai), o & 1 ? (L.save(), L.translate(s, i(dc + pc / 2)), L.rotate((o == 3 ? -pt : pt) / 2), L.fillText(c, 0, 0), L.restore()) : L.fillText(c, i(uc + fc / 2), s);
		}
		let l_ = 0;
		function u_() {
			for (let e = 0; e < pr.length; e++) {
				let t = pr[e];
				if (!t.show || !t._show) continue;
				let n = t._side, r = n & 1, o = n + 1 & 2 ? 1 : -1, s = t.stroke(a, e), c = t._found[1], l = t.label, u = t.scale == V, d = l_ == 0 || l_ == 1, f = l_ == 0 || l_ == (u ? 3 : 1), p = l_ == 0 || l_ == (u ? 2 : 1);
				if (d && l !== void 0 && c_(t, l, e, s), c == 0) continue;
				let { ticks: m, grid: h, border: g } = t, _ = m.show ? m.size : 0, y = i(_ * F), b = i((t.alignTo == "outside" ? t._size - _ - t.gap : t.gap) * F), x = ga(t._pos * F), S = x + (y + b) * o, C = t._rotate == 0 ? 0 : t._rotate * -pt / 180, w = t.align == "left" ? oi : t.align == "right" ? si : 0 < C ? oi : C < 0 ? si : r == 0 ? "center" : n == 3 ? si : oi;
				fm(t._font[0], s, w, C || r == 1 ? "middle" : n == 2 ? "top" : ai);
				let T = t._splits, E = t._canOffs;
				E.length = T.length;
				let D = u ? na : fi, O = u ? _a : ga, k = B[t.scale], ee = r == 0 ? fc : pc, j = r == 0 ? uc : dc;
				if (k.distr == "linear") {
					let e = k.dir == -1 == (k.ori == "horizontal"), t = k._min, n = k._max - t;
					for (let r = 0; r < T.length; r++) {
						let a = (T[r] - t) / n, o = j + ee * (e ? 1 - a : a);
						E[r] = O === i ? i(o) : O(o);
					}
				} else for (let e = 0; e < T.length; e++) E[e] = O(g0(T[e], k, ee, j));
				let te = t._lines, ne = t._font[1] * t.lineGap;
				for (let e = 0; f && e < te.length; e++) {
					let t = te[e];
					if (t === void 0) continue;
					let n = r == 0 ? E[e] : S, i = r == 0 ? S : E[e];
					for (let e = 0; e < t.length; e++) s_(t[e], n, i + e * ne, C);
				}
				let re = t._tickVals, ie = t._incr;
				if (f && m.show && e_(E, m.filter === A ? re : m.filter(a, re, e, c, ie, t._filtered), r, x, x + y * o, v(m.width * F, 3), m.stroke(a, e), m.dash, m.cap, D), p && h.show) {
					let n = r == 0 ? dc : uc;
					e_(E, h.filter === A ? re : h.filter(a, re, e, c, ie, t._filtered), r, n, n + (r == 0 ? pc : fc), v(h.width * F, 3), h.stroke(a, e), h.dash, h.cap, D);
				}
				if (!d || !g.show) continue;
				let ae = r == 1 ? dc : uc;
				r_[0] = x, e_(r_, i_, 1 - r, ae, ae + (r == 1 ? pc : fc), v(g.width * F, 3), g.stroke(a, e), g.dash, g.cap, fi);
			}
			l_ == 0 && l3("drawAxes");
		}
		function d_(e) {
			for (let t = 1; t < z.length; t++) {
				let n = z[t];
				n._paths = void 0, e && (n.min = n.max = NaN, n._xRange.min = n._xRange.max = NaN);
			}
		}
		let f_ = !1, p_ = !1, m_ = !0, h_ = !1, g_ = !1, __ = !1, n1 = !1, r1 = !1, a1 = !1, o1 = [], s1 = [];
		function c1() {
			a1 = !1;
			for (let e = 0; e < o1.length; e++) u3(o1[e], s1[2 * e], s1[2 * e + 1]);
			o1.length = s1.length = 0;
		}
		function l1() {
			if (f_) {
				try {
					g1();
				} finally {
					f_ = !1;
				}
				u1();
			}
		}
		function u1() {
			r1 || (mc ? f1() : (tf || gc || hc) && requestAnimationFrame(f1));
		}
		let d1 = !1;
		function f1() {
			d1 = !0, p1();
		}
		function p1() {
			f_ || (f_ = !0, oe(l1));
		}
		function m1(e, t = !1) {
			f_ = d1 = !0, a1 = t;
			try {
				e(a), g1(!0);
			} finally {
				f_ = !1, a1 && 0 < o1.length ? queueMicrotask(c1) : a1 = !1;
			}
			u1();
		}
		a.batch = m1;
		function h1(e, t, n, r, i) {
			ac(e, oi, t), ac(e, "top", n), ac(e, ri, r), ac(e, ii, i);
		}
		function g1(e = !1) {
			r1 || (su++, tf && function() {
				tf = !1, dh++;
				let e = function() {
					if (ep || H || fd != "none" || nf || ti == "ordinal" || W[V] !== void 0 || Z < X) return !1;
					let e = M - ff & N, t = X - 1 - e, n = Z + 1 - e;
					if (e != 0 && t < 0 || Z >= pf - 1) return !1;
					for (let e = 1; e < z.length; e++) {
						let r = z[e];
						if (!r.show) continue;
						let i = p[e];
						if (0 <= t && !ue(i[M + t & N], r.gapValue) || !ue(i[M + n & N], r.gapValue)) return !1;
					}
					X -= e, Z -= e;
					for (let e = 0; e < z.length; e++) z[e].idxs[0] = X, z[e].idxs[1] = Z;
					return !0;
				}();
				ff = M, pf = P, ep = !1, e || (d1 = !0, gd(), d_(!0)), ti == "ordinal" && (gc = !0), l3("setData");
				let t = ni === void 0 ? 0 : performance.now();
				ni !== void 0 && function(e, t) {
					N != 0xffffffff && 0 < P ? e.sample(Q[M + P - 1 & N], t, U.span ?? 0) : e.reset();
				}(ni, t);
				let n = W[V], r = n ? a0(n.min) : U.min, i = n ? a0(n.max) : U.max;
				if (!(nf || e)) {
					if (ni !== void 0 && function(e, t, n, r) {
						if (!np(e) || t === void 0 || n === void 0) return !1;
						n !== e.shown && e.start(s(e.newest, c(n, e.newest - e.lag)), r);
						let i = e.advance(r), a = rp(e, i, n - t);
						return a < i && (dd ||= fd == "auto", $(V, a, i), e.shown = i, ap = r, (m_ || !rt.isConnected) && hs(sp), !0);
					}(ni, r, i, t)) md = !1;
					else if (!H && fd == "tail" && P > 0 && r !== void 0 && i !== void 0 && r < i) {
						let e = Q[M + P - 1 & N];
						md = !1, $(V, e - (i - r), e);
					} else fd == "auto" && U.auto(a, dd) ? (md = !1, dp()) : n === void 0 && $(V, U.min, U.max);
				}
				cl ||= 0 <= K.left, dl = !0;
			}(), mc && (mc = !1, function() {
				for (let e in B) W[e] === void 0 && gm(B[e]) && (W[e] = pm);
				for (let e in B) {
					let t = B[e].from;
					W[e] === void 0 && t !== void 0 && W[t] !== void 0 && (W[e] = pm);
				}
				W[V] !== void 0 && d_(!0);
				for (let e in W) {
					let t = W[e];
					if (t === void 0) continue;
					let n = B[e], r = mm[e] ??= new o0();
					if (t.min === t.min) r.min = t.min, r.max = t.max;
					else if (e != V || H) {
						if (P == 0 && n.from === void 0) {
							let t = n._range;
							t[0] = t[1] = NaN;
							let i = n.range(a, t, e);
							r.min = i[0] ?? NaN, r.max = i[1] ?? NaN;
						} else r.min = m, r.max = -m;
					} else r.min = n.min ?? NaN, r.max = n.max ?? NaN;
				}
				if (0 < P) {
					for (let e = 0; e < z.length; e++) {
						let t = z[e];
						if (!H) {
							let n = t.scale, r = W[n];
							if (r === void 0) continue;
							let i = mm[n];
							if (e == 0) {
								let e = B[n]._range;
								e[0] = i.min, e[1] = i.max;
								let r = B[n].range(a, e, n), o = r[0], s = r[1];
								i.min = o ?? NaN, i.max = s ?? NaN, i.min === i.min && i.max === i.max && (X = me(o, Q), Z = me(s, Q), 1 < Z - X && (Q[X + M & N] < i.min && X++, i.max < Q[Z + M & N] && Z--)), t.min = Q[X + M & N] ?? NaN, t.max = Q[Z + M & N] ?? NaN;
							} else t.show && t.auto && hm(B[n], i, r, t, p[e], t.sorted, t);
							t.idxs[0] = X, t.idxs[1] = Z;
						} else if (t.xy !== void 0 && t.show && t.auto) {
							let e = W[V], n = W[t.scale];
							e !== void 0 && hm(U, mm[V], e, t._xRange, t.xy.x), n !== void 0 && hm(B[t.scale], mm[t.scale], n, t, t.xy.y);
						}
					}
					for (let e in W) {
						let t = W[e], n = B[e];
						if (t === void 0 || n.from !== void 0 || t.min === t.min) continue;
						let r = mm[e], i = n._range;
						i[0] = r.min == 1e400 ? NaN : r.min, i[1] = r.max == -1e400 ? NaN : r.max;
						let o = n.range(a, i, e);
						r.min = o[0] ?? NaN, r.max = o[1] ?? NaN;
					}
				}
				for (let e in W) {
					let t = B[e];
					if (W[e] === void 0 || t.from === void 0) continue;
					let n = mm[t.from], r = mm[e], i = n === void 0 ? B[t.from].min ?? NaN : n.min;
					if (i !== i) r.min = r.max = NaN;
					else {
						let o = t._range;
						o[0] = i, o[1] = n === void 0 ? B[t.from].max ?? NaN : n.max;
						let s = t.range(a, o, e);
						r.min = s[0] ?? NaN, r.max = s[1] ?? NaN;
					}
				}
				nh = 0;
				for (let e in W) {
					if (W[e] === void 0) continue;
					let t = mm[e], n = B[e], r = a0(t.min), i = a0(t.max);
					(n.min !== r || n.max !== i) && (n.min = r, n.max = i, n._min = r === void 0 ? NaN : ih(n, r), n._max = i === void 0 ? NaN : ih(n, i), _m[nh++] = e);
				}
				for (let e = 0; e < nh; e++) _m[e] == V ? fh++ : dh++;
				for (let e in W) W[e] = void 0;
				if (nh > 0) {
					for (let e = 0; e < z.length; e++) rh(z[e].scale) && (z[e]._paths = void 0);
					gc = !0;
					for (let e = 0; e < nh; e++) l3("setScale", _m[e]);
					lo && 0 <= K.left && (cl = dl = !0);
				}
			}()), gc &&= (function() {
				for (let e = 1;; e++) {
					let t = t_(e), n = n_(e);
					if (e == 3 || t && n) break;
					pl(a.width, a.height), hc = !0;
				}
			}(), !1), hc &&= (function() {
				h1(un, fs, ps, q, J), h1(pn, fs, ps, q, J), ac(tn, ri, cs), ac(tn, ii, ls), n1 = !0;
				for (let e of pr) {
					let t = e._el;
					if (t === void 0) continue;
					if (!e._show) {
						rc(t, oa);
						continue;
					}
					let n = e._side, r = e._size, i = e._pos - (n + 1 & 2 ? 0 : r);
					n & 1 ? h1(t, i, ps, r, J) : h1(t, fs, i, q, r), ic(t, oa);
				}
				py(!0), (fs != _s || ps != tc || q != nc || J != lc) && (d_(!1), lo && !cl && 0 <= K.left && function(e, t) {
					K.left *= e, K.top *= t, uv && el(uv, i(K.left), 0, q, J), dv && el(dv, 0, i(K.top), q, J);
					for (let n = 0; n < pu.length; n++) {
						let r = pu[n];
						r !== void 0 && (mu[n] *= e, hu[n] *= t, _c(r, o(mu[n]), o(hu[n]), q, J));
					}
				}(q / nc, J / lc), _s = fs, tc = ps, nc = q, lc = J), l3("setSize");
			}(), !1), lo && cl && (dy(!1, !0), cl = !1), G.show && G.live && dl && (ay(), dl = !1), e || !nt ? r0() : d1 && (!m_ && rt.isConnected ? h_ = !0 : e0()), d1 = !1, nt || (nt = !0, a.status = 1, l3("ready")), dd = !1, nf = !1, f_ = !1);
		}
		function _1(e) {
			m_ = e, e && ni !== void 0 && ni.on && hs(sp), e && __ && dy(!0, !0), e && h_ && (h_ = !1, e0());
		}
		function e0() {
			p_ || (p_ = !0, function(e) {
				rl[al++] = e, ol ||= requestAnimationFrame(sl);
			}(r0));
		}
		function t0() {
			p_ && (p_ = !1, function(e) {
				let t = rl.indexOf(e);
				t >= 0 && (rl[t] = void 0), (t = il.indexOf(e)) >= 0 && (il[t] = void 0);
			}(r0));
		}
		function n0(e) {
			e ? g_ && e0() : rt.isConnected && I.parentNode === tn && (t0(), av(), an?.hide(), I.width = I.height = 0, g_ = n1 = h_ = !0);
		}
		function r0() {
			if (t0(), h_ = g_ = !1, !r1) {
				if (n1) {
					n1 = !1;
					let e = i(cs * F), t = i(ls * F);
					(I.width != e || I.height != t) && (I.width = e, I.height = t, sm());
				}
				if (0 < cs && 0 < ls) {
					if (L.clearRect(0, 0, I.width, I.height), on = !1, !function() {
						let e = ni, t = U.min, n = e?.newest ?? NaN, r = U.max;
						if (e === void 0 || U.layer === !1 || t === void 0 || r === void 0 || !np(e) || r !== e.shown || !(t < r && r <= n && n - t <= 3 * (r - t)) || U.ori != "horizontal" || U.dir != 1 || P == 0 || !m_ || !rt.isConnected || a3.draw?.length || a3.drawClear?.length || a3.drawSeries?.length || a3.drawAxes?.length || _r[0] !== u_ || 1 < function() {
							let e = 0;
							ov = void 0;
							for (let t = 0; t < pr.length; t++) {
								let n = pr[t];
								n.show && n._show && n.scale == V && (ov = n, e++);
							}
							return e;
						}()) return !1;
						let i = ov !== void 0 && ov._found[1] != 0 ? ov : void 0;
						l_ = 1, u_();
						let o = fc, s = q, c = Z, l = i?._splits, u = i?._tickVals, d = i?._lines, f = (n - t) / (r - t);
						try {
							tv = !0, nv = r, rv = r - t, iv = n, U.max = U._max = n, fc = a.bbox.width = o * f, q = s * f, Z = P - 1;
							for (let e = 0; e < z.length; e++) z[e].idxs[1] = Z;
							if (rg.clear(), d_(!1), i !== void 0) {
								let e = i._found[0], r = i._found[1], o = pr.indexOf(i);
								i._splits = i._tickVals = i.splits(a, o, t, n, e, r, !1, i._wideBuf), o_(i.values(a, i.filter(a, i._tickVals, o, r, e, i._filtered), o, r, e, i._wideFmt), i._wideSplit, i._wideLines), i._lines = i._wideLines;
							}
							let e = Math.floor(uc), c = Math.floor(dc);
							if (i0 ??= new hl(tn, pn), L = i0.open(e - 2, c - 2, Math.ceil(o) + 4, Math.ceil(pc) + 4, Math.ceil(o * f) + 4, F), sm(), l_ = 2, u_(), uh(), i !== void 0 && 0 < i._size) {
								let t = Math.ceil(30 * F), n = Math.floor((i._pos - (i._side + 1 & 2 ? 0 : i._size)) * F), r = Math.ceil(i._size * F);
								l0 ??= new hl(tn, pn), L = l0.open(e - t, n, Math.ceil(o) + 2 * t, r, Math.ceil(o * f) + 2 * t, F), sm(), l_ = 3, u_();
							} else l0?.hide();
						} finally {
							L = ft, l_ = 0, sm(), U.max = U._max = r, fc = a.bbox.width = o, q = s, Z = c;
							for (let e = 0; e < z.length; e++) z[e].idxs[1] = Z;
							i !== void 0 && (i._splits = l, i._tickVals = u, i._lines = d), rg.clear(), d_(!1);
						}
						return !0;
					}()) {
						av(), l3("drawClear");
						for (let e = 0; e < _r.length; e++) _r[e]();
						l3("draw");
					}
					on || an?.hide();
				}
			}
		}
		let i0, l0, tv = !1, nv = 0, rv = 0, iv = 0;
		function av() {
			tv && (tv = !1, i0?.hide(), l0?.hide());
		}
		let ov;
		function $(e, t, n) {
			let r = B[e];
			if (r.from !== void 0) return;
			if (P == 0) {
				let i = r._range;
				i[0] = t ?? NaN, i[1] = n ?? NaN;
				let o = r.range(a, i, e);
				t = a0(o[0] ?? NaN), n = a0(o[1] ?? NaN);
			}
			if (t !== void 0 && n !== void 0 && n < t) {
				let e = t;
				t = n, n = e;
			}
			if (t !== void 0 && !isFinite(t) || n !== void 0 && !isFinite(n) || 1 < P && t !== void 0 && n !== void 0 && n - t <= (R(t) + R(n)) * 2 ** -52) return;
			e == V && r.distr == "ordinal" && 0 < P && t !== void 0 && n !== void 0 && (tf && gd(), t = me(t, Q), n = me(n, Q), t == n && n++);
			let i = W[e] = no[e] ??= new o0();
			i.min = t ?? NaN, i.max = n ?? NaN, mc = !0, f1();
		}
		function sv(e, t) {
			e !== void 0 && !isFinite(e) || t !== void 0 && !isFinite(t) || (md = !1, nf = !0, e === void 0 && t === void 0 ? (pd("auto"), dp()) : ($(V, e, t), pd(hd(e, t))));
		}
		a.redraw = (e = !0) => {
			dh++, e ? (H && df(), lp(), gc = !0, cl ||= !!lo && 0 <= K.left, dl = !0, $(V, U.min, U.max)) : f1();
		}, a.setScale = (e, t) => {
			e == V ? (cp(), sv(t.min, t.max)) : (B[e]._pin = t.min !== void 0, $(e, t.min, t.max));
		};
		let cv = lo && K.x ? cc(sa, pn) : void 0, lv = lo && K.y ? cc(ca, pn) : void 0, uv = U.ori == "horizontal" ? cv : lv, dv = U.ori == "horizontal" ? lv : cv;
		function fv(e) {
			let t = z[e].show, n = ns[e];
			if (n !== void 0 && (t ? ic(n, oa) : rc(n, oa)), t || !lo) return;
			let r = pu[ou ? 0 : e];
			r !== void 0 && _c(r, -10, -10, q, J);
		}
		function pv(e, t, n, r) {
			if (t.focus !== void 0 && ny(e), t.show !== void 0 && dh++, t.show !== void 0) {
				let n = e ?? z.length - 1;
				for (let r = c(1, e ?? 1); r <= n; r++) {
					let e = z[r];
					e.show = t.show, fv(r), e.xy !== void 0 && $(V, void 0, void 0), $(e.scale, void 0, void 0);
				}
				f1();
			}
			n !== !1 && l3("setSeries", e, t), r && m3("setSeries", a, 0, 0, 0, 0, e, t);
		}
		function mv(e) {
			return {
				series: e.series,
				fill: D(e.fill || void 0),
				dir: e.dir ?? -1,
				_fill: void 0,
				_high: void 0,
				_paintAt: -1,
				_paintX: -1
			};
		}
		lo && (O = K.left, j = K.top), a.setSeries = pv, a.setBands = (e) => {
			hr.length = 0;
			for (let t of e) hr.push(mv(t));
			dh++, d_(!1), f1();
		};
		function hv(e, t) {
			z[e].alpha = t, lo && pu[e] !== void 0 && (pu[e].style.opacity = String(t));
			let n = ns[e];
			n !== void 0 && (n.style.opacity = String(t));
		}
		let gv, _v, ey, ty = { focus: !0 };
		function ny(e) {
			if (e == ey) return;
			let t = iu.alpha != 1;
			for (let n = +!!H; n < z.length; n++) {
				let r = e === void 0 || n == 0 || n == e;
				z[n]._focus = e === void 0 ? void 0 : r, t && hv(n, r ? 1 : iu.alpha);
			}
			ey = e, dh++, t && f1();
		}
		if (co) {
			let e = (e) => {
				let t = e.target;
				if (!oc(t) || t.closest("th") === null) return -1;
				let n = t.closest("." + fa), r = oc(n) ? ns.indexOf(n) : -1;
				return 0 < r ? r : -1;
			};
			ln("click", ho, (t) => {
				let n = e(t);
				if (!(n < 0)) {
					if (nu(t), (t.ctrlKey || t.metaKey) != G.isolate) {
						let e = !1;
						for (let t = 1; t < z.length; t++) e ||= t != n && !!z[t].show;
						for (let t = 1; t < z.length; t++) pv(t, { show: !e || t == n }, !0, d3.setSeries);
					} else pv(n, { show: !z[n].show }, !0, d3.setSeries);
				}
			}), au && (ln("mouseover", ho, (t) => {
				let n = e(t);
				n <= 0 || n == ey || (nu(t), pv(n, ty, !0, d3.setSeries));
			}), ln(li, ho, (e) => {
				nu(e), ey !== void 0 && pv(void 0, ty, !0, d3.setSeries);
			}));
		}
		function ry(e, t, n) {
			let r = B[t], i = r.ori == "horizontal" ? q : J;
			return t == V && (ph = !0), n && (e = e / F - (r.ori == "horizontal" ? fs : ps)), r.ori == "vertical" && (e = i - e), r.dir == -1 && (e = i - e), iy(r, r._min + (r._max - r._min) * (e / i));
		}
		function iy(e, t) {
			return e.distr == "log" ? l(10, t) : e.distr == "asinh" ? h(t, e.asinh) : e.distr == "custom" ? e.bwd(t) : t;
		}
		function ay(e, t) {
			if (e !== void 0) {
				if (e.idxs) for (let t = 0; t < e.idxs.length; t++) io[t] = e.idxs[t];
				else e.idx === void 0 || io.fill(e.idx);
				G.idx = io[0];
			}
			if (co && G.live) {
				for (let e = 0; e < z.length; e++) (0 < e || !H && !as) && oy(e, io[e]);
				if (co && G.live) for (let e = +!!H; e < z.length; e++) {
					if (e == 0 && as) continue;
					let t = G.values[e], n = rs[e];
					for (let e = 0; e < n.length; e++) {
						let r = n[e], i = t[e], a = i === void 0 ? "--" : String(i);
						r.shown !== a && (r.node.nodeValue = r.shown = a);
					}
				}
			}
			dl = !1, t !== !1 && l3("setLegend");
		}
		a.valToIdx = (e) => me(e, Q), a.posToIdx = (e, t) => me(ry(e, V, t), Q, X, Z), a.posToVal = ry, a.valToPos = (e, t, n) => {
			let r = B[t];
			return t == V && (ph = !0), r.ori == "horizontal" ? m0(e, r, n ? fc : q, n ? uc : 0) : h0(e, r, n ? pc : J, n ? dc : 0);
		}, a.setCursor = (e, t, n) => {
			O = e.left, j = e.top, dy(!1, t, n);
		}, a.setLegend = ay;
		function oy(e, t) {
			let n = z[e], r = G.values[e];
			as ? (r.fill(void 0), n.values?.(a, e, t, r)) : r[0] = t === void 0 ? void 0 : n.value(a, tu(ud(e)[M + t & N], n.gapValue), e, t);
		}
		function sy(e, t, n, r) {
			let i = pu[e];
			if (i === void 0) return;
			let s = ru.bbox?.(a, t), c = s ? 0 : ru.size(a, t), l = s ? s.left : U.ori == "horizontal" ? n : r, u = s ? s.top : U.ori == "horizontal" ? r : n;
			mu[e] = l, hu[e] = u, nl(i, s ? s.width : c, s ? s.height : c, s === void 0), tl(i, ru.fill(a, t), ru.stroke(a, t)), _c(i, o(l), o(u), q, J);
		}
		function cy() {
			return ey === void 0 ? gv <= iu.prox && _v : iu.prox < gv ? void 0 : _v != ey && _v;
		}
		let ly = 0, uy = 0;
		function dy(e, t, n) {
			__ = !1;
			let r = K.move(a, O, j);
			O = K.left = r[0], j = K.top = r[1], lo && (uv && el(uv, i(O), 0, q, J), dv && el(dv, 0, i(j), q, J));
			let o = U.ori == "horizontal" ? q : J, s = U.ori == "horizontal" ? J : q, c;
			if (gv = m, _v = void 0, O < 0 || P == 0 || !H && Z < X) {
				K.idx = void 0;
				for (let e of pu) e !== void 0 && _c(e, -10, -10, q, J);
				au && pv(void 0, ty, !0, !e && d3.setSeries), G.live && (io.fill(void 0), dl = !0);
			} else {
				let e, t = 0;
				H || (e = ry(U.ori == "horizontal" ? O : j, V), c = K.idx = me(e, Q, X, Z), t = eo(Q[M + c & N], U, o, 0));
				let n = U.ori == "horizontal" ? j : O;
				for (let r = +!!H; r < z.length; r++) {
					let i = z[r], l = ud(r), u = io[r], d = K.dataIdx(a, r, c, e), f = d === void 0 ? void 0 : l[M + d & N];
					if (dl ||= d != u || f != (u === void 0 ? void 0 : l[M + u & N]), io[r] = d, r == 0 || !i.show) continue;
					let p = d === void 0 ? -10 : d == c ? t : eo(ld(r)[M + d & N], U, o, 0), m = ue(f, i.gapValue) ? to(f, B[i.scale], s, 0) : -10;
					if (au && d !== void 0 && ue(f, i.gapValue)) {
						let e = R(iu.dist(a, r, d, m, n));
						e < gv && (gv = e, _v = r, ly = p, uy = m);
					}
					!ou && dl && sy(r, r, p, m);
				}
				ou && (dl || cy() !== !1) && (_v !== void 0 && gv <= iu.prox ? sy(0, _v, ly, uy) : function(e) {
					let t = pu[e];
					t !== void 0 && (mu[e] = hu[e] = -10, nl(t, 0, 0, !0), tl(t, "", ""), _c(t, -10, -10, q, J));
				}(0));
			}
			if (!e && (n && m3(ci, a, O, j, q, J, c), au)) {
				let e = cy();
				e !== !1 && pv(e, ty, !0, n && d3.setSeries);
			}
			dl && (G.idx = c, ay()), t !== !1 && l3("setCursor");
		}
		let fy;
		a._rect = () => fy ?? my();
		function py(e = !1) {
			e ? fy = void 0 : my();
		}
		function my() {
			let e = fy = pn.getBoundingClientRect();
			return l3("syncRect", e), e;
		}
		let hy = [], gy = [], _y = [], e2 = !1, t2 = 0, n2 = 0, r2 = 0, i2 = [], a2 = {}, o2 = {}, s2 = !1, c2 = fd, l2 = 1, u2 = 0, d2 = 0, f2 = 0, p2 = 0, m2, h2 = 0, g2 = 0;
		function _2() {
			let e = s(hy.length, 2);
			return h2 = e == 2 ? (gy[0] + gy[1]) / 2 : gy[0], g2 = e == 2 ? (_y[0] + _y[1]) / 2 : _y[0], e;
		}
		function e4() {
			return hy.length < 2 ? 0 : u((gy[0] - gy[1]) ** 2 + (_y[0] - _y[1]) ** 2);
		}
		function t4() {
			if (e2 = hy.length > 0) {
				_2(), t2 = h2, n2 = g2, r2 = e4(), i2.length = 0;
				for (let e in B) {
					let t = B[e];
					t.from !== void 0 || t.min === void 0 || e != V && !t.hold || (i2.push(e), a2[e] = t._min, o2[e] = t._max);
				}
			}
		}
		let n4 = 0, r4 = 0;
		function i4(e) {
			let t = fy ?? my();
			n4 = e.clientX - t.left, r4 = e.clientY - t.top;
		}
		function a4() {
			f2 ||= requestAnimationFrame(u4);
		}
		function o4(e, t) {
			let n = t / (e.ori == "horizontal" ? q : J);
			return e.ori == "vertical" == (e.dir == -1) ? n : 1 - n;
		}
		function s4(e, t, n, r, i, a) {
			let o = B[e], s = n - t, c = s * a, l = t + o4(o, r) * s - o4(o, i) * c;
			$(e, iy(o, l), iy(o, l + c));
		}
		let c4 = H || U.ori == "vertical";
		function l4() {
			if (e2) {
				let e = _2(), t = e4(), n = e == 2 && r2 > 0 && t > 0 ? r2 / t : 1;
				for (let e = 0; e < i2.length; e++) {
					let t = i2[e], r = B[t].ori == "horizontal";
					s4(t, a2[t], o2[t], r ? t2 : n2, r ? h2 : g2, t == V || c4 ? n : 1);
				}
				md = !0, s2 = !0;
			}
			if (l2 == 1) return;
			for (let e in B) {
				let t = B[e];
				if (t.from !== void 0 || t.min === void 0 || e != V && !(c4 && t.hold)) continue;
				let n = t.ori == "horizontal" ? u2 : d2;
				s4(e, t._min, t._max, n, n, l2);
			}
			md = !0, l2 = 1;
			let e = W[V];
			!e2 && e !== void 0 && pd(hd(a0(e.min), a0(e.max)));
		}
		function u4() {
			if (f2 = 0, !r1) {
				if ((e2 &&= hy.length > 0) || l2 != 1) {
					let e = e2;
					cl = !0, m1(l4), e || pd(hd(U.min, U.max)), m3(ci, a, O, j, q, J, K.idx ?? void 0), d3.x && U.min !== void 0 && U.max !== void 0 && m3(di, a, U.min, U.max, 0, 0, void 0);
				} else dy(!1, !0, !0);
			}
		}
		function d4() {
			pd("auto"), md = !1;
			for (let e in B) {
				let t = B[e];
				t._pin = !1, e != V && (t.min = t.max = void 0);
			}
			dp(), mc = !0, f1();
		}
		function f4(e) {
			if (hy.indexOf(e.pointerId) < 0) return;
			f2 && (cancelAnimationFrame(f2), u4());
			let t = hy.indexOf(e.pointerId);
			hy.splice(t, 1), gy.splice(t, 1), _y.splice(t, 1), t4(), e2 || (m2 = void 0, s2 ? pd(hd(U.min, U.max)) : (pd(c2), e.type == "pointerup" && e.pointerType != "mouse" && (e.timeStamp - p2 < 300 ? (p2 = 0, d4(), m3(ui, a, O, j, q, J, void 0)) : p2 = e.timeStamp)));
		}
		ln("pointerdown", pn, (e) => {
			if (e.button == 0) {
				e.preventDefault();
				try {
					pn.setPointerCapture(e.pointerId);
				} catch {}
				i4(e), e.isPrimary && (hy.length = gy.length = _y.length = 0), hy.push(e.pointerId), gy.push(n4), _y.push(r4), hy.length == 1 && (s2 = !1, c2 = fd, m2 = U.min ?? void 0, O = n4, j = r4), pd("none"), t4();
			}
		}, !1), ln("pointermove", pn, (e) => {
			let t = hy.indexOf(e.pointerId);
			t < 0 && hy.length > 0 || (t >= 0 && (e.pointerType == "mouse" || e.pointerType == "pen") && !(e.buttons & 1) ? f4(e) : (i4(e), t >= 0 && (gy[t] = n4, _y[t] = r4), hy.length <= 1 && (O = n4, j = r4), a4()));
		}), ln("pointerup", pn, f4), ln("pointercancel", pn, f4), ln("pointerleave", pn, () => {
			hy.length == 0 && (O = j = -10, a4());
		}), ln("pointerenter", pn, () => py(!0)), ln("wheel", pn, (e) => {
			e.preventDefault(), i4(e), O = u2 = n4, j = d2 = r4;
			let t = e.deltaY * (e.deltaMode == 1 ? 33 : e.deltaMode == 2 ? J : 1);
			l2 *= Math.exp(t * .001), a4();
		}, !1), ln(ui, pn, () => {
			d4(), m3(ui, a, O, j, q, J, void 0);
		}), e.pxRatio === void 0 && gs !== void 0 && ln(pi, gs, () => he()), ln("contextrestored", I, function() {
			sm(), d_(!1), f1();
		});
		let p4 = !1, m4 = !1, h4, g4, _4 = 0, e3 = 0, t3 = 0;
		function n3() {
			m4 = !1;
			let t = e.onLoadRange, n = U.min, r = U.max;
			if (r1 || t === void 0 || p4 || P == 0 || n === void 0 || r === void 0 || r <= n) return;
			let i = r - n, a = Q[M & N], o = Q[M + P - 1 & N], s = n < a - i * .01 ? "past" : r > o + i * .01 ? "future" : void 0;
			if (s === void 0) return;
			let l = function(e, t) {
				if (typeof e == "function") return e(t);
				let n = t.side == "past" ? t.bufMin - t.viewMin : t.viewMax - t.bufMax, r = R(t.velocity) * 1.5, i = R(t.gestureSpan) * 2, a = _(n + (e == "gap" ? 0 : e == "viewport" ? t.visibleSpan : e == "velocity" ? r : e == "gesture" ? i : c(t.visibleSpan, r, i)), n, t.visibleSpan * 8);
				return t.side == "past" ? {
					from: t.bufMin,
					to: t.bufMin - a
				} : {
					from: t.bufMax,
					to: t.bufMax + a
				};
			}(e.loadStrategy ?? "auto", {
				side: s,
				viewMin: n,
				viewMax: r,
				bufMin: a,
				bufMax: o,
				visibleSpan: i,
				velocity: t3,
				gestureSpan: m2 === void 0 ? 0 : n - m2
			});
			l !== void 0 && r3(t, s, l);
		}
		async function r3(e, t, n) {
			let r = M, i = P;
			p4 = a.loading = t;
			try {
				await e(n);
			} finally {
				p4 = a.loading = !1, (M !== r || P !== i) && queueMicrotask(n3);
			}
		}
		let i3 = {
			mousemove(e, t, n, r, i, a) {
				O = n < 0 || i <= 0 ? -10 : n * q / i, j = r < 0 || a <= 0 ? -10 : r * J / a, !m_ && rt.isConnected ? __ = !0 : dy(!0, !0);
			},
			dblclick: d4,
			[di](e, t, n, r) {
				d3.x && sv(n, r);
			},
			setSeries(e, t, n, r, i, o, s, c) {
				let l = d3.matchSeries(a, t, s);
				l != -1 && (l ?? 0) < z.length && c !== void 0 && pv(l, c, !0, !1);
			}
		};
		s0.add(a), a.syncRect = py;
		let a3 = a.hooks = {}, o3 = a3;
		function s3(e, t) {
			if (t === void 0) return;
			let n = a3[e] ??= [];
			Array.isArray(t) ? n.push(...t) : n.push(t);
		}
		function c3(e) {
			if (e !== void 0) for (let t of ie(e)) s3(t, e[t]);
		}
		c3(e.hooks);
		for (let t of e.plugins ?? []) c3(t.hooks);
		s3("setScale", (t, n) => function(t) {
			if (t != V || !e.onLoadRange) return;
			let n = U.min;
			if (n !== void 0) {
				let e = performance.now();
				h4 ??= /* @__PURE__ */ new Float64Array(64), g4 ??= /* @__PURE__ */ new Float64Array(64), e3 == 64 && (_4 = (_4 + 1) % 64, e3--);
				let t = (_4 + e3++) % 64;
				for (h4[t] = e, g4[t] = n; e - h4[_4] > 150;) _4 = (_4 + 1) % 64, e3--;
				let r = (e - h4[_4]) / 1e3;
				t3 = r > 0 ? (n - g4[_4]) / r : 0;
			}
			m4 || p4 || (m4 = !0, queueMicrotask(n3));
		}(n));
		function l3(e, t, n) {
			u3(e, t, n);
		}
		function u3(e, t, n) {
			if (a1) {
				o1.push(e), s1.push(t, n);
				return;
			}
			let r = o3[e];
			if (r !== void 0) for (let e = 0; e < r.length; e++) r[e](a, t, n);
		}
		let d3 = K.sync, f3 = d3.key, p3 = om(f3);
		function m3(e, t, n, r, i, a, o, s) {
			f3 !== void 0 && d3.filters.pub(e, t, n, r, i, a, o) && p3.pub(e, t, n, r, i, a, o, s);
		}
		p3.sub(a), a.pub = function(e, t, n, r, i, a, o, s) {
			d3.filters.sub(e, t, n, r, i, a, o) && i3[e]?.(void 0, t, n, r, i, a, o, s);
		}, a.destroy = function() {
			r1 || (r1 = !0, cn.abort(), t0(), f2 && cancelAnimationFrame(f2), cp(), p3.unsub(a), s0.delete(a), function() {
				for (let e of ah) e.release();
				ah.clear(), _o.length = es.length = 0, gg = /* @__PURE__ */ new Float32Array();
			}(), th(sr), ll.off(rt), ul.off(rt), rt.remove(), ho.remove(), av(), function(e) {
				gf.delete(e);
			}(sn), an?.hide(), I.parentNode === tn && (I.width = I.height = 0), l3("destroy"));
		};
		function h3() {
			if (r1) return;
			sr(), eh(sr), ll.on(rt, _1), ul.on(rt, n0), l3("init", e, t), uf(t || e.data, { fit: !1 });
			let n = W[V];
			n ? ($(V, a0(n.min), a0(n.max)), pd("none")) : dp(), cl = dl = !0, fl(e.width, e.height);
		}
		for (let e = 0; e < dr.length; e++) gu(dr[e], e);
		for (let e = 0; e < fr.length; e++) ed(fr[e], e);
		n_(0), typeof n == "function" ? n(a, h3) : (n?.appendChild(rt), h3());
	}
	root;
	status;
	width;
	height;
	ctx;
	bbox;
	get rect() {
		return this._rect();
	}
	_rect;
	cursor;
	legend;
	series;
	scales;
	axes;
	hooks;
	data;
	over;
	under;
	static pxRatio = ec;
	setPxRatio;
	valToPosH;
	valToPosV;
	redraw;
	batch;
	destroy;
	pub;
	setData;
	setScale;
	setCursor;
	setLegend;
	setSeries;
	addSeries;
	delSeries;
	setBands;
	setSize;
	posToIdx;
	posToVal;
	valToPos;
	valToIdx;
	syncRect;
	theme;
	syncTheme;
	static assign = le;
	static rangeNum = it;
	static rangeLog = ge;
	static rangeAsinh = _e;
	static fmtNum = mn;
	static fmtDate;
	static tzDate;
	static join;
	static addGap;
	static clipGaps;
	static orient = ih;
	static sync = om;
	static Ring = ho;
};
tv.join = function(e, t) {
	if (function(e) {
		let t = e[0][0];
		for (let n = 1; n < e.length; n++) {
			let r = e[n][0];
			if (r.length != t.length) return !1;
			if (r != t) {
				for (let e = 0; e < t.length; e++) if (r[e] != t[e]) return !1;
			}
		}
		return !0;
	}(e)) {
		let t = [e[0][0], ...e.flatMap((e) => e.slice(1))];
		return pe(t[0]) ? t : he(t);
	}
	e = e.map((e) => pe(e[0]) ? e : he(e));
	let n = e.map((e) => e[0]);
	for (; n.length > 1;) {
		let e = [];
		for (let t = 0; t < n.length; t += 2) e.push(t + 1 < n.length ? me(n[t], n[t + 1]) : n[t]);
		n = e;
	}
	let r = e.length > 1 ? n[0] : me(n[0], []), i = [r], a = r.length;
	for (let n = 0; n < e.length; n++) {
		let o = e[n], s = o[0];
		for (let e = 1; e < o.length; e++) {
			let c = o[e], l = Array(a).fill(void 0), u = t ? t[n][e] : 1, d = [];
			for (let e = 0, t = 0; e < c.length; e++) {
				let n = c[e];
				for (; r[t] < s[e];) t++;
				n === null ? u != 0 && (l[t] = null, u == 2 && d.push(t)) : l[t] = n;
			}
			F(l, d, a), i.push(l);
		}
	}
	return i;
}, tv.fmtDate = mr, tv.tzDate = function(e, t = hr) {
	return !t || t === hr ? new Date(e) : new U(e).setTimeZone(t);
}, tv.addGap = function(e, t, n) {
	let r = e[e.length - 1];
	r && r[0] == t ? r[1] = n : e.push([t, n]);
}, tv.clipGaps = __;
// src/paths/bars.ts
function nv({ align: e = 0, size: t = [
	.6,
	m,
	1
], gap: n = 0, radius: r = 0, disp: i = {}, each: a } = {}) {
	let o = D(typeof r == "number" ? [r, 0] : r), l = 1 - t[0], u = t[1] ?? 1e400, d = t[2] ?? 1, f = new oh(), p = [], h = [], g = [], v = /* @__PURE__ */ new Map();
	return (t, r, y, b) => {
		f.resolve(t, r);
		let { pxRatio: x } = t, { series: S, scaleX: C, scaleY: w, valToPosX: T, valToPosY: E, xOff: D, xDim: O, yOff: A, yDim: ee, head: j, mask: te, hz: ne } = f, { x0: re, size: ie, y0: ae, y1: oe } = i, se = n * x, M = o(t, r), ce = C.dir * (ne ? 1 : -1), le = ne ? d1 : f1, ue = t1(t, r), N = S.fillTo(t, r, ue?.dir ?? 0), de = S.pxRound(E(N, w, ee, A)), fe = re !== void 0 && ie !== void 0, P = fe ? 1 : e, pe = fe ? re.unit == "fraction" ? function(e, t, n, r, i, a) {
			a.length = e.length;
			for (let o = 0; o < e.length; o++) {
				let s = e[o];
				a[o] = s === void 0 ? void 0 : t.posToVal(r + s * i, n, !0);
			}
			return a;
		}(re.values(t, r, y, b), t, C.key, D, O, p) : re.values(t, r, y, b) : f.dataX, me = ue === void 0 && ae !== void 0 && oe !== void 0, F = me ? oe.values(t, r, y, b) : f.dataY, he = ue === void 0 ? me ? ae.values(t, r, y, b) : void 0 : os(rh(t, ue.series[1]), t.series[ue.series[1]], t.head, t.mask, y, b, 1), ge = S.pxRound(S.width * x), _e = !fe && a === void 0 && i.fill === void 0 && f.kx === f.kx && b - y >= O && (ge == 0 || ge >= .5), et = function(e, t, n, r, i, a, o, s, c, l, u) {
			let d = c, f = m, p = -1;
			for (let m = n; m <= r; m++) {
				let n = i + m & a;
				if (t[n] !== void 0) {
					if (p > -1) {
						let t = R(e[n] - e[p]);
						if (t < f && (f = t, (d = R(o(e[n], s, c, l) - o(e[p], s, c, l))) < u)) break;
					}
					p = n;
				}
			}
			return d;
		}(pe, f.dataY, y, b, j, te, T, C, O, D, +!!_e), tt = fe ? function(e, t, n, r, i, a, o, s, c) {
			let l = e.values(t, n, r, i)[0] ?? 0;
			return e.unit == "fraction" ? l * a : c(l, s, a, o) - c(0, s, a, o);
		}(ie, t, r, y, b, O, D, C, T) : 0, nt = fe ? et - tt + se : et * l + se, rt = nt < 1 ? 0 : nt, it = rt > 0;
		ge >= (fe ? tt : et - nt) / 2 && (ge = 0);
		let at = rt < 5 ? k : S.pxRound, ot = at(_(et - rt - (it ? ge : 0), d * x, u * x)), st = (P == 0 ? ot / 2 : P == ce ? 0 : ot) - P * ce * ((P == 0 ? se / 2 : 0) + (it ? ge / 2 : 0)), ct = i.fill !== void 0 && (ge == 0 || i.stroke !== void 0) ? rv(i.fill.values(t, r, y, b), h, v) : void 0, lt = ct !== void 0 && i.stroke !== void 0 && ge > 0 ? rv(i.stroke.values(t, r, y, b), g, v) : void 0, ut = new sh(), dt = (ne ? M[0] : M[1]) * ot, I = (ne ? M[1] : M[0]) * ot, ft = sr(ge / 2);
		if (_e && ge == 0 && et < 1) {
			let e = c(ot, 1), t = ot / 2 - st;
			he === void 0 ? function(e, t, n, r, i, a, o, l, u) {
				let d = e.bx;
				e.bx = d + r - .5;
				let f = e_(e, t, n);
				e.bx = d;
				for (let t = 0; t < f; t++) {
					let n = e.posY(lg[t]), r = e.posY(ug[t]), d = o(s(n, r, a)), f = o(c(n, r, a)) - d;
					f > 0 && u(l.next(), ag[t] + .5 - i / 2, d, i, f);
				}
			}(f, y, b, t, e, de, at, ut, le) : function(e, t, n, r, i, a, o, l, u, d, f) {
				let { dataX: p, head: m, mask: h } = e, g = NaN, _ = 0, v = 0;
				for (let y = t; y <= n; y++) {
					let t = m + y & h, n = r[t];
					if (n == null || n !== n || n === a) continue;
					let b = i[t] ?? 0;
					if (b !== b && (b = 0), n == b) continue;
					let x = sr(e.posX(p[t]) + o), S = e.posY(n), C = e.posY(b), w = u(s(S, C)), T = u(c(S, C));
					x === g && w <= v && T >= _ ? (w < _ && (_ = w), T > v && (v = T)) : (v > _ && f(d.next(), g + .5 - l / 2, _, l, v - _), g = x, _ = w, v = T);
				}
				v > _ && f(d.next(), g + .5 - l / 2, _, l, v - _);
			}(f, y, b, me ? F : f.values(y, b), he, N, t, e, at, ut, le);
		} else {
			let e = me ? F : f.values(y, b);
			for (let n = ce == 1 ? y : b; n >= y && n <= b; n += ce) {
				let i = j + n & te, o = e[i];
				if (o == null || o !== o) continue;
				if (he !== void 0) {
					let e = he[i] ?? 0;
					if (e !== e && (e = 0), o - e == 0) continue;
					de = E(e, w, ee, A);
				}
				let l = E(o, w, ee, A), u = at(T(pe[i], C, O, D) - st), d = at(c(l, de)), f = at(s(l, de)), p = d - f;
				if (o == N) continue;
				let m = o < 0 ? I : dt, h = o < 0 ? dt : I, g = f + ft, _ = c(0, p - ge);
				if (ct === void 0) le(ut.next(), u, g, ot, _, m, h);
				else {
					let e = lt?.atSlot[i], t = ct.atSlot[i];
					e && le(e.next(), u, g, ot, _, m, h), t && le(t.next(), u, g, ot, _, m, h);
				}
				a !== void 0 && (ne ? a(t, r, n, u - ge / 2, f, ot + ge, p) : a(t, r, n, f, u - ge / 2, p, ot + ge));
			}
		}
		let L = ge > 0, pt = {
			stroke: L ? ct === void 0 ? ut.paths : lt?.byColor ?? void 0 : void 0,
			fill: ct === void 0 ? ut.paths : ct.byColor,
			clip: void 0,
			band: void 0,
			flags: 0
		};
		return !L && ct === void 0 && (pt._fill = (S.width == 0 ? S._fill : S._stroke ?? S._fill) ?? void 0, pt._width = 0), pt;
	};
}
function rv(e, t, n) {
	let r = /* @__PURE__ */ new Map();
	t.length = e.length, n.clear();
	for (let i = 0; i < e.length; i++) {
		let a = e[i], o = a === void 0 ? void 0 : n.get(a);
		a !== void 0 && o === void 0 && (n.set(a, o = new sh()), r.set(a, o.paths)), t[i] = o;
	}
	return {
		byColor: r,
		atSlot: t
	};
}
// src/paths/dense.ts
var iv = /* @__PURE__ */ new Float64Array(3);
function av(e, t, n, r, i, a, o) {
	if (t !== void 0) {
		fu(t, e, n, r, i, a), iv[0] = Y[0], iv[1] = Y[1], iv[2] = +Y[2];
		return;
	}
	let s = 0;
	iv[0] = m, iv[1] = -m;
	for (let t = i; t <= a; t++) {
		let i = e[n + t & r];
		i !== void 0 && (i === null || i !== i || i === o ? s = 1 : (i < iv[0] && (iv[0] = i), i > iv[1] && (iv[1] = i)));
	}
	iv[2] = s;
}
function ov(e, t, n, r, i) {
	let { dataX: a, head: o, mask: s } = e, c = t, l = n + 1;
	for (let t = 1; c + t <= n; t *= 2) {
		if (r * e.posX(a[o + c + t & s]) >= i) {
			l = c + t;
			break;
		}
		c += t;
	}
	for (; l - c > 1;) {
		let t = c + l >> 1;
		r * e.posX(a[o + t & s]) >= i ? l = t : c = t;
	}
	return c;
}
// src/paths/candles.ts
var $ = /* @__PURE__ */ new Float64Array(4), sv = 0, cv = 1, lv = 2, uv = 3;
function dv(e, t, n, r, i, a, o) {
	for (;; i += o) {
		let o = e[n + i & r];
		if (o != null && o === o && o !== t) return o;
		if (i == a) return;
	}
}
function fv({ ohlc: e, style: t = "candle", up: n = "#4ab650", down: r = "#e54245", size: a = [
	.7,
	20,
	1
] } = {}) {
	let o = new oh();
	return (l, u, d, f) => {
		o.resolve(l, u);
		let { head: p, mask: m, hz: h } = o, g = o.dataX, v = f - d + 1;
		if (v <= 0) return;
		let [y, b, x] = e ?? [
			u - 3,
			u - 2,
			u - 1
		], S = rh(l, y), C = rh(l, b), w = rh(l, x), T = o.dataY, E = l.series[y].gapValue, D = l.series[b].gapValue, O = l.series[x].gapValue, k = o.gap, { pxRatio: A } = l, ee = h ? d1 : f1, j = c(1, i(o.series.width * A)), te = o.posX(g[p + d & m]), ne = o.posX(g[p + f & m]), re = te > ne ? -1 : 1, ie = new sh(), ae = new sh(), oe = (e, n) => {
			let r = ($[uv] >= $[sv] ? ie : ae).next(), a = o.pxY($[cv]), l = o.pxY($[lv]), u = o.pxY($[sv]), d = o.pxY($[uv]), f = i(e - n / 2), p = i(e - j / 2);
			if (ee(r, p, s(a, l), j, c(1, R(l - a))), t == "candle") ee(r, f, s(u, d), n, c(1, R(d - u)));
			else {
				let e = c(1, i(n / 2));
				ee(r, re == 1 ? p - e : p + j, i(u - j / 2), e, j), ee(r, re == 1 ? p + j : p - e, i(d - j / 2), e, j);
			}
		};
		if ((v > 1 ? R(ne - te) / (v - 1) : o.xDim) < 3 * A) {
			let e = c(2, i(3 * A)), t = du(C, v, !1, l.series[b]), n = du(w, v, !1, l.series[x]);
			for (let r = d; r <= f;) {
				let i = sr((o.posX(g[p + r & m]) - o.xOff) / e), a = o.xOff + i * e, s = ov(o, r, f, re, re == 1 ? a + e : -a + 1e-6), c = dv(S, E, p, m, r, s, 1), l = dv(T, k, p, m, s, r, -1);
				av(C, t, p, m, r, s, D), $[cv] = iv[1], av(w, n, p, m, r, s, O), $[lv] = iv[0], c !== void 0 && l !== void 0 && $[cv] > -1e400 && $[lv] < 1e400 && ($[sv] = c, $[uv] = l, oe(a + e / 2, e - 1)), r = s + 1;
			}
		} else {
			let e = o.xDim;
			for (let t = d + 1, n = te; t <= f; t++) {
				let r = o.posX(g[p + t & m]), i = R(r - n);
				i > 0 && i < e && (e = i), n = r;
			}
			let t = c(1, i(_(e * a[0], (a[2] ?? 1) * A, (a[1] ?? 1e400) * A)));
			for (let e = d; e <= f; e++) {
				let n = p + e & m, r = S[n], i = C[n], a = w[n], s = T[n];
				r != null && i != null && a != null && s != null && r + i + a + s === r + i + a + s && r !== E && i !== D && a !== O && s !== k && ($[sv] = r, $[cv] = i, $[lv] = a, $[uv] = s, oe(o.posX(g[n]), t));
			}
		}
		return {
			fill: /* @__PURE__ */ new Map([[n, ie.paths], [r, ae.paths]]),
			flags: 0,
			_width: 0
		};
	};
}
// src/paths/lanes.ts
var pv = /* @__PURE__ */ new Float64Array(1024), mv = /* @__PURE__ */ new Float64Array(1024), hv = 0, gv = 0, _v = 0;
function ey(e, t) {
	if (hv == pv.length) {
		let e = new Float64Array(2 * hv), t = new Float64Array(2 * hv);
		e.set(pv), t.set(mv), pv = e, mv = t;
	}
	pv[hv] = e, mv[hv++] = t;
}
var ty = /* @__PURE__ */ new Float64Array(1024), ny = /* @__PURE__ */ new Int32Array(1024), ry = 0, iy = 1;
function ay(e, t, n) {
	let { dataX: r, head: a, mask: o } = e;
	if (ry = 0, !(n - t + 1 <= e.xDim)) {
		iy = e.posX(r[a + t & o]) > e.posX(r[a + n & o]) ? -1 : 1;
		for (let s = t; s <= n;) {
			let t = i(e.posX(r[a + s & o])), c = ov(e, s, n, iy, iy * t + .5);
			if (ry == ty.length) {
				let e = new Float64Array(2 * ry), t = new Int32Array(2 * ry);
				e.set(ty), t.set(ny), ty = e, ny = t;
			}
			ty[ry] = t, ny[ry++] = c, s = c + 1;
		}
	}
}
function oy(e, t, n, r, a, o, s) {
	let { dataX: c, head: l, mask: u } = e, d = n.gapValue;
	if (hv = 0, ry == 0) {
		for (let n = r; n <= a; n++) {
			let r = l + n & u, a = t[r];
			a !== void 0 && ey(i(e.posX(c[r])), a === null || a === d ? NaN : a);
		}
		return;
	}
	let f = du(t, a - r + 1, !1, n), p = NaN;
	for (let e = 0, n = r; e < ry; e++) {
		let r = ty[e], i = ny[e];
		av(t, f, l, u, n, i, d);
		let a = iv[0] <= iv[1];
		if (a || iv[2] != 0) {
			let c = a ? iv[+!!s] : NaN;
			o == -1 && R(r - p) > 1 && ey(r - iy, sy(t, d, l, u, n, i, 1)), ey(r, c), o == 1 && (e + 1 == ry || R(ty[e + 1] - r) > 1) && ey(r + iy, sy(t, d, l, u, i, n, -1)), p = r;
		}
		n = i + 1;
	}
}
function sy(e, t, n, r, i, a, o) {
	for (; i != a && e[n + i & r] === void 0;) i += o;
	let s = e[n + i & r];
	return s == null || s === t ? NaN : s;
}
function cy(e, t, n, r) {
	let i = pv[e];
	t == 1 ? (gv = i, _v = e + 1 < hv ? pv[e + 1] : n ? r : i) : (gv = e > 0 ? pv[e - 1] : n ? r : hv > 1 ? 2 * i - pv[1] : i, _v = i);
}
function ly(e, t) {
	return e.dir == 1 == (t == 1) ? e.xOff + e.xDim : e.xOff;
}
var uy = [
	"#e54245",
	"#4ab650",
	"#f5a623",
	"#3b82f6",
	"#a855f7",
	"#14b8a6",
	"#ec4899",
	"#8b8b8b"
];
function dy({ colors: e = uy, size: t = .9, align: n = 1, dense: r = "min", extend: a = !1, lane: o } = {}) {
	let l = new oh(), u = typeof e == "function" ? e : (t) => e[(sr(t) % e.length + e.length) % e.length], d = r == "max";
	return (e, r, f, p) => {
		l.resolve(e, r);
		let [m, h] = o === void 0 ? [r - 1, e.series.length - 1] : o(e, r), g = l.yDim / h, v = g * (1 - t) / 2, y = i(l.yOff + g * m + v), b = c(1, i(l.yOff + g * (m + 1) - v) - y), x = l.hz ? d1 : f1, S = l.xOff - 2, C = l.xOff + l.xDim + 2, w = ly(l, n), T = /* @__PURE__ */ new Map(), E = /* @__PURE__ */ new Map(), D = l.series.stroke(e, r) !== void 0 && l.series.width > 0 ? new sh() : void 0;
		ay(l, f, p), oy(l, l.dataY, l, f, p, n, d);
		let O = NaN, k = 0, A = 0;
		for (let e = 0; e <= hv; e++) {
			let t = e < hv ? mv[e] : NaN;
			if (e < hv && (cy(e, n, a, w), t === O && gv == A)) {
				A = _v;
				continue;
			}
			let r = O === O ? u(O) : void 0;
			if (r !== void 0) {
				let e = E.get(r);
				e === void 0 && (E.set(r, e = new sh()), T.set(r, e.paths));
				let t = s(k, A), n = c(k, A), i = _(t, S, t == n ? l.xOff + l.xDim - 1 : C), a = c(1, _(n, S, C) - i);
				x(e.next(), i, y, a, b), D !== void 0 && x(D.next(), i, y, a, b);
			}
			O = t, k = gv, A = _v;
		}
		return D === void 0 ? {
			fill: T,
			flags: 0,
			_width: 0
		} : {
			stroke: D.paths,
			fill: T,
			flags: 0
		};
	};
}
var fy = Array.from({ length: 16 }, (e, t) => `hsl(${240 - t * 16} 80% 50%)`);
function py({ range: e, colors: t = fy, align: n = -1, dense: r = "max", extend: a = !1, rows: o }) {
	let l = new oh(), u = /* @__PURE__ */ new WeakMap(), d = r == "max", f;
	return (r, p, m, h) => {
		l.resolve(r, p), f ??= function(e) {
			let t = new OffscreenCanvas(1, 1).getContext("2d", { willReadFrequently: !0 });
			return Uint32Array.from(e, (e) => t === null ? 0 : (t.clearRect(0, 0, 1, 1), t.fillStyle = e, t.fillRect(0, 0, 1, 1), new Uint32Array(t.getImageData(0, 0, 1, 1).data.buffer)[0]));
		}(t);
		let g = o?.length ?? r.series.length - p, v = i(l.xDim);
		if (v <= 0 || g <= 0) return;
		let y = l.hz ? v : g, b = l.hz ? g : v, x = u.get(l.series);
		if (x === void 0 || x.can.width != y || x.can.height != b) {
			if ((x = function(e, t) {
				let n = new OffscreenCanvas(e, t), r = n.getContext("2d");
				if (r === null) return;
				let i = r.createImageData(e, t);
				return {
					can: n,
					ctx: r,
					img: i,
					px: new Uint32Array(i.data.buffer)
				};
			}(y, b)) === void 0) return;
			u.set(l.series, x);
		}
		let { px: S } = x, [C] = e, w = f.length / (e[1] - C), T = f.length - 1, E = ly(l, n);
		S.fill(0), ay(l, m, h);
		for (let e = 0; e < g; e++) {
			let t = o?.[e] ?? p + e;
			oy(l, rh(r, t), r.series[t], m, h, n, d);
			for (let t = 0; t < hv; t++) {
				let r = mv[t];
				if (r !== r) continue;
				cy(t, n, a, E);
				let o = i(s(gv, _v) - l.xOff), u = _(o, 0, v), d = _(c(i(c(gv, _v) - l.xOff), o + 1), 0, v), p = f[_(sr((r - C) * w), 0, T)];
				if (l.hz) for (let t = e * v + u, n = e * v + d; t < n; t++) S[t] = p;
				else for (let t = u; t < d; t++) S[t * g + e] = p;
			}
		}
		x.ctx.putImageData(x.img, 0, 0);
		let { left: D, top: O, width: k, height: A } = r.bbox;
		return {
			image: {
				source: x.can,
				left: D,
				top: O,
				width: k,
				height: A
			},
			flags: 0
		};
	};
}
// src/paths/spline.ts
var my = !1;
function hy(e) {
	let t = new oh(), n = r0(e);
	return (r, i, a, o) => {
		if (t.resolve(r, i), !l_(t, a, o)) return {
			stroke: new Path2D(),
			flags: 1
		};
		a = c_.idx0, o = c_.idx1;
		let s = o - a + 1;
		if (s >= t.xDim * 4) return n(r, i, a, o);
		let c = t.dir == 1 ? a : o, l = t.dir == 1 ? o + 1 : a - 1, u = ph(t.series, s), d = t.kx === t.kx && t.ky === t.ky ? function(e, t, n, r, i) {
			let { hz: a, dataX: o, dir: s, head: c, mask: l, kx: u, bx: d, ky: f, by: p, pxRound: m } = t, h = +!a, g = 1 - h, _ = 0, v = !1;
			for (let t = r; t != i; t += s) {
				let r = c + t & l, i = n[r];
				i == null || i !== i ? i !== void 0 && (v = !0) : (e[2 * _ + h] = m(u * o[r] + d), e[2 * _ + g] = m(f * i + p), _++);
			}
			return my = v, _;
		}(u, t, t.values(a, o), c, l) : function(e, t, n, r) {
			let i = e.values(Math.min(n, r + 1), Math.max(n, r - 1)), a = 0, o = !1;
			for (let s = n; s != r; s += e.dir) {
				let n = e.head + s & e.mask, r = i[n];
				r == null || r !== r || r === e.gap ? r !== void 0 && (o = !0) : (t[2 * a + +!e.hz] = e.pxX(e.dataX[n]), t[2 * a + +!!e.hz] = e.pxY(r), a++);
			}
			return my = o, a;
		}(t, u, c, l), f = f_(t, a, o, my, e?.alignGaps ?? t.series.alignGaps ?? 0), p = +!t.hz;
		return mh(2 * d), r1(r, i, t, u[p], u[1 - p], u[2 * d - 2 + p], a, o, f, t.hz ? 1 : 2);
	};
}
// src/paths/stepped.ts
function gy(e) {
	let t = e?.align ?? 1, n = e?.ascDesc ?? !1, r = e?.extend ?? !1, i = new oh();
	return (a, o, s, c) => {
		if (i.resolve(a, o), !l_(i, s, c)) return {
			stroke: new Path2D(),
			flags: 1
		};
		s = c_.idx0, c = c_.idx1;
		let l = i.head + (i.dir == 1 ? s : c) & i.mask, u = i.pxX(i.dataX[l]), d = i.pxY(i.dataY[l]), f = r && t == -1, p = r && t == 1;
		ph(i.series), f && i.vertex(i.xOff, d), i.vertex(u, d);
		let m = i.series.pxAlign == 1 && c - s >= i.xDim * 2 ? function(e, t, n, r, i, a) {
			let o = e_(e, t, n), s = e.dir, c = hg, l = o > 1 ? og[1] - s : s == 1 ? n : t;
			if (i = t2(e, s == 1 ? t : l, s == 1 ? l : n, r, i, a), a = _y, o > 1) {
				for (let t = 1; t < o - 1; t++) {
					let n = ag[t], o = e.pxY(sg[t]), s = e.pxY(cg[t]);
					if (o != a && (r == 1 ? e.vertex(n, a) : e.vertex(i, o)), e.vertex(n, o), lg[t] != ug[t]) {
						let r = e.pxY(lg[t]), i = e.pxY(ug[t]);
						r != o && r != s && e.vertex(n, r), i != o && i != s && e.vertex(n, i), e.vertex(n, s);
					}
					a = s, i = n;
				}
				let c = og[o - 1];
				i = t2(e, s == 1 ? c : t, s == 1 ? n : c, r, i, a);
			}
			return e2 = c, i;
		}(i, s, c, t, u, d) : t2(i, s, c, t, u, d), h = f ? i.xOff : u, g = p ? i.xOff + i.xDim : m, _ = f_(i, s, c, e2, e?.alignGaps ?? i.series.alignGaps ?? 0);
		if (p && i.vertex(g, _y), _ !== void 0) {
			let e = i.series.width * a.pxRatio / 2, r = n || t == 1 ? e : -e, o = n || t == -1 ? -e : e;
			for (let e of _) e[0] += r, e[1] += o;
		}
		return r1(a, o, i, h, d, g, s, c, _);
	};
}
var _y = 0, e2 = !1;
function t2(e, t, n, r, i, a) {
	let { dataX: o, head: s, mask: c, dir: l, gap: u } = e, d = e.values(t, n), f = !1;
	for (let p = l == 1 ? t : n; p >= t && p <= n; p += l) {
		let t = s + p & c, n = d[t];
		if (!ue(n, u)) {
			n !== void 0 && (f = !0);
			continue;
		}
		let l = e.pxX(o[t]), m = e.pxY(n);
		m != a && (r == 1 ? e.vertex(l, a) : e.vertex(i, m)), e.vertex(l, m), a = m, i = l;
	}
	return _y = a, e2 = f, i;
}
export { nv as bars, fv as candles, tv as default, py as heatmap, r0 as linear, _1 as points, i0 as scatter, hy as spline, gy as stepped, dy as timeline };

//# sourceMappingURL=adhoc-uplot.es.js.map