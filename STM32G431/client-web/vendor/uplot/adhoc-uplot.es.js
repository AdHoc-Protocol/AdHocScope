// src/math.ts
var j = Math, pt = j.PI, R = j.abs, or = j.floor, i = j.round, a = j.fround, o = j.ceil, s = j.min, c = j.max, l = j.pow, u = j.sqrt, d = j.sign, f = j.log10, p = j.log2, m = 1e400, h = (e, t = 1) => j.sinh(e) * t, g = (e, t = 1) => j.asinh(e / t);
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
	return C(or, e, t, n);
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
function F(e) {
	for (let t = 1; t < e.length; t++) if (e[t] < e[t - 1]) return !1;
	return !0;
}
function pe(e, t) {
	let n = [];
	for (let r = 0, i = 0; r < e.length || i < t.length;) {
		let a = i == t.length || r < e.length && e[r] <= t[i] ? e[r++] : t[i++];
		(n.length == 0 || a !== n[n.length - 1]) && n.push(a);
	}
	return n;
}
function me(e, t, n) {
	for (let r = 0, i = -1; r < t.length; r++) {
		let a = t[r];
		if (a <= i) continue;
		let o = a - 1;
		for (; 0 <= o && e[o] == null;) e[o--] = null;
		for (o = a + 1; o < n && e[o] == null;) e[i = o++] = null;
	}
}
function I([e, ...t]) {
	let n = Array.from(e, (e, t) => t);
	return n.sort((t, n) => e[t] - e[n]), [n.map((t) => e[t]), ...t.map((e) => n.map((t) => e[t]))];
}
// src/range.ts
function he(e, t, n, r, i = [0, 0]) {
	n == 2 && (r = !0);
	let a = d(e), s = d(t);
	e == t && (a == -1 ? (e *= n, t /= n) : (e /= n, t *= n));
	let c = n == 10 ? f : p, u = c(R(e)), m = c(R(t)), h = a == 1 ? or(u) : o(u), g = s == 1 ? o(m) : or(m), _ = l(n, h), y = l(n, g);
	return n == 10 && (h < 0 && (_ = v(_, -h)), g < 0 && (y = v(y, -g))), r ? (e = _ * a, t = y * s) : (e = E(e, l(n, or(u)), !1), t = T(t, l(n, or(m)), !1)), i[0] = e, i[1] = t, i;
}
function ge(e, t, n, r, i = [0, 0]) {
	let a = he(e, t, n, r, i);
	return e == 0 && (a[0] = 0), t == 0 && (a[1] = 0), a;
}
var _e = .1, et = {
	mode: "within-pad",
	pad: _e
}, tt = {
	pad: 0,
	soft: void 0,
	mode: "never"
}, nt = {
	min: tt,
	max: tt
};
function rt(e, t, n, r, i = [0, 0]) {
	return i[0] = e, i[1] = t, it(i, n, r), i;
}
function it(e, t, n) {
	let r = e[0], i = e[1];
	typeof t == "number" && (tt.pad = t, tt.soft = n ? 0 : void 0, tt.mode = n ? "within-pad" : "never", t = nt);
	let a = t.min, o = t.max, u = a.pad ?? 0, d = o.pad ?? 0, p = a.hard ?? -1e400, h = o.hard ?? 1e400, g = a.soft ?? 1e400, _ = o.soft ?? -1e400, y = a.mode ?? "never", b = o.mode ?? "never", x = i - r, S = c(R(r), R(i)), C = R(f(S) - f(x));
	(x < 1e-24 || 10 < C) && (x = 0, r == 0 || i == 0) && (x = 1e-24, y == "beyond-pad" && g != 1e400 && (u = 0), b == "beyond-pad" && _ != -1e400 && (d = 0));
	let w = x || S || 1e3, D = l(10, or(f(w))), O = v(E(r - w * (x == 0 ? r == 0 ? .1 : 1 : u), D / 10), 24), k = r >= g && (y == "always" || y == "within-pad" && O <= g || y == "beyond-pad" && g <= O) ? g : m, A = c(p, O < k && r >= k ? k : s(k, O)), ee = v(T(i + w * (x == 0 ? i == 0 ? .1 : 1 : d), D / 10), 24), j = i <= _ && (b == "always" || b == "within-pad" && _ <= ee || b == "beyond-pad" && ee <= _) ? _ : -m, te = s(h, _ < ee && i <= j ? j : c(j, ee));
	return A == te && A == 0 && (te = 100), e[0] = A, e[1] = te, e;
}
function at(e) {
	return e[0] === e[0] && e[1] === e[1];
}
function ot(e, t) {
	return t;
}
function st(e, t) {
	return at(t) ? it(t, _e, !0) : ne;
}
function ct(e, t, n) {
	return at(t) ? he(t[0], t[1], e.scales[n].log, !0, t) : ne;
}
function lt(e, t, n) {
	return at(t) ? ge(t[0], t[1], e.scales[n].log, !0, t) : ne;
}
function ut(e, t, n) {
	return n / 10;
}
// src/axis.ts
function L(e, t, n, r) {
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
var dt = (e) => e % 1 == 0, ft = [
	1,
	2,
	2.5,
	5
], t = L(10, -32, 0, ft), n = L(10, 0, 32, ft), mt = n.filter(dt), ht = t.concat(n);
function gt(e, t, n, r, i, a) {
	let o = c(R(e), R(t)), s = o == 0 ? 1 : or(f(o)) + 1, l = t - e;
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
	let u = e.scales[e.axes[t].scale].log || 10, d = z(l(u, or((u == 10 ? f : p)(n))), u), m = d, h = z(d * u, u);
	do
		m >= n && (s[c++] = m), m += d, u == 10 && !y.has(m) && (m = v(m, y.get(d))), m >= h && (d = m, h = z(d * u, u));
	while (m <= r);
	return s.length = c, s;
}
function z(e, t) {
	return t == 10 ? ht[N(e, ht)] : e;
}
function tn(e, t, n, r, i, a, o, s = []) {
	let l = e.scales[e.axes[t].scale].asinh || 1, u = r >= 0 && n <= 0, d = 0;
	if (n < -l) {
		let i = en(e, t, c(l, -r), -n, 0, 0, !1, nn);
		for (let e = i.length - 1; e >= 0; e--) s[d++] = -i[e];
	} else s[d++] = -l;
	if (u && (s[d++] = 0), r > l) {
		let i = en(e, t, c(l, n), r, 0, 0, !1, nn);
		for (let e = 0; e < i.length; e++) s[d++] = i[e];
	} else s[d++] = l;
	return s.length = d, s;
}
var nn = [], rn = /./, an = /[12357]/, on = /[125]/, sn = /1/, cn = se((e) => e.toExponential()[+(e < 0)]);
function ln(e, t, n, r, i, a) {
	let o = e.length;
	for (let s = 0; s < o; s++) {
		let c = e[s];
		a[s] = t == "asinh" && c == 0 || (i ? o - 1 - s : s) % r == 0 && n.test(cn(c)) ? c : void 0;
	}
	return a.length = o, a;
}
function un(e, t, n, r, i, a = []) {
	let s = e.axes[n], c = s.scale, l = s._space, u = e.scales[c].distr, d = (t) => e.valToPos(t, c), f = d(10), p = d(9) - f >= l ? rn : d(7) - f >= l ? an : d(5) - f >= l ? on : sn;
	if (p == sn) {
		let e = R(d(1) - f);
		if (e < l) return ln(t, u, p, o(l / e), !0, a);
	}
	return ln(t, u, p, 1, !1, a);
}
function dn(e, t, n, r, i, a = []) {
	let s = e.axes[n], c = s.scale, l = s._space, u = R(e.valToPos(1, c) - e.valToPos(2, c));
	return u < l ? ln(t, "log", rn, o(l / u), !0, a) : t;
}
var fn = new Intl.NumberFormat(), pn = (e) => fn.format(e), mn = se(pn);
function hn(e, t, n, r, i, a = []) {
	if (i !== void 0 && 0 < i && i < .001) return function(e, t, n) {
		let r = gn(s(y.get(t) ?? b(t), 20)), i = or(f(t));
		for (let t = 0; t < e.length; t++) {
			let a = e[t];
			n[t] = a === void 0 ? "" : a == 0 || R(a) >= .001 ? r.format(a) : Number(a.toPrecision(s(17, c(1, or(f(R(a))) - i + 2)))).toExponential();
		}
		return n.length = e.length, n;
	}(t, i, a);
	for (let e = 0; e < t.length; e++) {
		let n = t[e];
		a[e] = n === void 0 ? "" : mn(n);
	}
	return a.length = t.length, a;
}
var gn = se((e) => new Intl.NumberFormat(void 0, { maximumFractionDigits: e }));
function _n(e) {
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
function er(e, t) {
	let n = 0, r = 0;
	return e = e.replace(/(\d+)px/, (e, a) => (r = +a, (n = i(r * t)) + "px")), [
		e,
		n,
		r
	];
}
function tr(e, t) {
	e.show && (nr(e._font, t), nr(e._labelFont, t));
}
function nr(e, t) {
	let n = i(e[2] * t);
	e[0] = e[0].replace(/[0-9.]+px/, n + "px"), e[1] = n;
}
var rr = {
	top: 0,
	right: 1,
	bottom: 2,
	left: 3
}, ir = [
	"top",
	"right",
	"bottom",
	"left"
];
function ar(e, t, n) {
	let r = rr[t];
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
], sr = [
	"Sunday",
	"Monday",
	"Tuesday",
	"Wednesday",
	"Thursday",
	"Friday",
	"Saturday"
], cr = (e) => e.slice(0, 3), lr = {
	MMMM: r,
	MMM: r.map(cr),
	WWWW: sr,
	WWW: sr.map(cr)
}, ur = (e) => (e < 10 ? "0" : "") + e, dr = [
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
], fr = (e) => e % 4 == 0 && (e % 100 != 0 || e % 400 == 0), B = (e) => e.getHours() >= 12, pr = {
	YYYY: (e) => e.getFullYear(),
	YY: (e) => (e.getFullYear() + "").slice(2),
	MMMM: (e, t) => t.MMMM[e.getMonth()],
	MMM: (e, t) => t.MMM[e.getMonth()],
	MM: (e) => ur(e.getMonth() + 1),
	M: (e) => e.getMonth() + 1,
	DD: (e) => ur(e.getDate()),
	D: (e) => e.getDate(),
	WWWW: (e, t) => t.WWWW[e.getDay()],
	WWW: (e, t) => t.WWW[e.getDay()],
	HH: (e) => ur(e.getHours()),
	H: (e) => e.getHours(),
	h: (e) => {
		let t = e.getHours();
		return t == 0 ? 12 : t > 12 ? t - 12 : t;
	},
	AA: (e) => B(e) ? "PM" : "AM",
	aa: (e) => B(e) ? "pm" : "am",
	a: (e) => B(e) ? "p" : "a",
	mm: (e) => ur(e.getMinutes()),
	m: (e) => e.getMinutes(),
	ss: (e) => ur(e.getSeconds()),
	s: (e) => e.getSeconds(),
	fff: (e) => ((e) => (e < 10 ? "00" : e < 100 ? "0" : "") + e)(e.getMilliseconds())
};
function mr(e, t = lr) {
	let n = [];
	for (let t of e.matchAll(/\{([a-z]+)\}|[^{]+|\{/gi)) n.push(t[1] !== void 0 && Object.hasOwn(pr, t[1]) ? pr[t[1]] : t[0]);
	return (e) => {
		let r = "";
		for (let i = 0; i < n.length; i++) {
			let a = n[i];
			r += typeof a == "string" ? a : a(e, t);
		}
		return r;
	};
}
var V = new Intl.DateTimeFormat().resolvedOptions().timeZone, hr = /* @__PURE__ */ new Map(), H = 864e5, U = 1024, gr = /GMT(?:([+\-\u2212])(\d+):(\d+)(?::(\d+))?)?/;
function _r(e, t) {
	let n = e.format(t), r = gr.exec(n);
	if (r == null) throw Error("uPlot.tzDate: unexpected date format: " + n);
	return r[1] === void 0 ? 0 : (r[1] == "+" ? -1 : 1) * (60 * r[2] + +r[3] + (r[4] === void 0 ? 0 : r[4] / 60));
}
var ei = class e extends Date {
	tz = void 0;
	#e = void 0;
	#t = 0;
	constructor(t) {
		super(t), t instanceof e && (this.tz = t.tz, this.#e = t.#e, this.#t = t.#t);
	}
	setTimeZone(e) {
		this.tz = e || V;
		let t = this.getTime();
		return this.#t = e === "UTC" || e === "Etc/UTC" ? 0 : function(e, t) {
			let n = function(e) {
				let t = hr.get(e);
				if (t === void 0) {
					let n = new Intl.DateTimeFormat("en-US", {
						hour: "numeric",
						timeZoneName: "longOffset",
						timeZone: e
					});
					hr.set(e, t = {
						format: n.format.bind(n),
						days: /* @__PURE__ */ new Map()
					});
				}
				return t;
			}(e), r = Math.floor(t / H), i = n.days.get(r);
			if (i === void 0) {
				let e = _r(n, r * H);
				n.days.size >= U && n.days.clear(), n.days.set(r, i = e == _r(n, r * H + H - 1) ? e : NaN);
			}
			return i === i ? i : _r(n, t);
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
function W(e, t) {
	return new ei(e).setTimeZone(t);
}
function ti(e, t) {
	let n = e instanceof ei ? e.tz || V : void 0, r = t === 4 ? e.getDate() - 1 : t === 5 ? function(e) {
		let t = e.getMonth();
		return dr[t] + (t > 1 && fr(e.getFullYear()) ? 1 : 0) + e.getDate();
	}(e) - 1 : 0, i = e.getTime() - (e.getMilliseconds() + e.getSeconds() * 1e3 + e.getMinutes() * 6e4 + e.getHours() * 36e5 + r * 24 * 36e5), a = n === void 0 ? new Date(i) : W(i, n), o = a.getHours() * 60 + a.getMinutes();
	if (o == 0) return a;
	let s = i + (o > 720 ? 1440 - o : -o) * 6e4, c = n === void 0 ? new Date(s) : W(s, n);
	return o <= 720 && c.getHours() >= 12 ? a : c;
}
// src/strings.ts
var ni = "width", ri = "height", ii = "bottom", ai = "left", oi = "right", si = "mousemove", ci = "mouseleave", li = "dblclick", ui = "xrange", di = "change", fi = "dppxchange", pi = "uplot", mi = "u-hz", hi = "u-vt", gi = "u-title", _i = "u-wrap", ea = "u-under", ta = "u-slide", na = "u-over", ra = "u-probe", ia = "u-axis", aa = "u-off", oa = "u-cursor-x", sa = "u-cursor-y", ca = "u-cursor-pt", la = "u-legend", ua = "u-inline", da = "u-series", fa = "u-marker", pa = "u-label", ma = "u-value", ha = "{YYYY}", ga = "\n" + ha, _a = "{M}/{D}", eo = "\n" + _a, to = eo + "/{YY}", G = "{aa}", no = "{h}:{mm}" + G, ro = "\n" + no, io = ":{ss}", ao = 256, oo = /* @__PURE__ */ new WeakMap();
function so(e) {
	let t = oo.get(e);
	return t === void 0 && oo.set(e, t = se(e, ao)), t;
}
function K(e) {
	let t = e * 1e3, n = t * 60, r = n * 60, a = r * 24, o = a * 30, s = a * 365, c = (e == 1 ? L(10, 0, 3, ft).filter(dt) : L(10, -3, 0, ft)).concat([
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
			ha,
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
			ga,
			void 0,
			void 0,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			a,
			_a,
			ga,
			void 0,
			void 0,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			r,
			"{h}" + G,
			to,
			void 0,
			eo,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			n,
			no,
			to,
			void 0,
			eo,
			void 0,
			void 0,
			void 0,
			1
		],
		[
			t,
			io,
			to + " " + no,
			void 0,
			eo + " " + no,
			void 0,
			ro,
			void 0,
			1
		],
		[
			e,
			io + ".{fff}",
			to + " " + no,
			void 0,
			eo + " " + no,
			void 0,
			ro,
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
			let c = so(t), l = NaN, p = NaN;
			return (h, g, _, y, b, x, S, C = []) => {
				u = 0;
				let w = b <= r;
				if (w && l <= _ && _ < p) return f(C, l, v(i(_ / e) * e, 3), b, _, y), C.length = u, C;
				let T = b >= s, E = b >= o && b < s, D = b >= a && b < o, O = b > r && b < a, k = t(_), A = v(ti(k, T || E ? 5 : D ? 4 : 3).getTime() * e, 3);
				if (w) k.getTime() === i(_ / e) && (l = A, p = A + 23 * r), f(C, A, v(k.getTime() * e, 3), b, _, y);
				else if (D) {
					let t = b / a, r = -m;
					for (let i = A + b * or((k.getDate() - 1) / t);; i += b) {
						let a = c(i), o = a.getHours() * 60 + a.getMinutes();
						if (o != 0) {
							let e = i + (o >= 720 ? 1440 - o : -o) * n, t = c(e);
							(o >= 720 || t.getDate() == a.getDate()) && (i = e, a = t);
						}
						if ((a.getDate() - 1) % t > 0 && (i = ti(a, 4).getTime() * e) > r && i - C[u - 1] < b * .7 && u--, i <= r || !d(C, i, b, _, y)) break;
						r = i;
					}
				} else if (E || T) {
					let t = E ? 32 : 366, n = E ? 4 : 5, r = (E ? b / o : b / s) * t * a, i = T ? A - k.getFullYear() % (b / s) * 365 * a : A;
					for (let t = i; t = ti(c(t), n).getTime() * e, d(C, t, r, _, y); t += r);
				} else if (O) {
					let e = b / r;
					for (let t = A + b * or(k.getHours() / e); c(t).getHours() % e > 0 && (t += c(t - r).getHours() % e == 0 ? -r : r), d(C, t, b, _, y); t += b);
				}
				return C.length = u, C;
			};
		}
	};
}
var q = K(1), co = K(.001);
function lo(e, t) {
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
function uo(e, t) {
	let n = so(e), r = /* @__PURE__ */ new Map();
	function i(e) {
		let t = r.get(e);
		return t === void 0 && r.set(e, t = se((t) => e(n(t)), ao)), t;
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
var fo = "{YYYY}-{MM}-{DD} {h}:{mm}{aa}";
function po(e, t) {
	let n = se((n) => t(e(n)), ao);
	return (e, t, r, i) => i === void 0 ? "--" : t == null || t !== t ? "" : n(t);
}
// src/ring.ts
var mo = class {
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
ho = { gapValue: NaN }, go = [], _o = [], es = 1024, ts = /* @__PURE__ */ new WeakMap();
function ns(e, t) {
	let n = ts.get(e);
	return n === void 0 && ts.set(e, n = []), n[t / es] ??= e.subarray(t, t + es);
}
function rs(e, t, n, r) {
	for (let i = n - n % es; i < r; i += es) t.set(ns(e, i), i);
}
var is = /* @__PURE__ */ new Set();
function as(e, t, n, r, i, a, o = 0) {
	let c = t.gapValue;
	if (!ArrayBuffer.isView(e)) {
		if (c !== c) return e;
		let t = _o[o] ??= [];
		for (let o = i; o <= a; o++) {
			let i = n + o & r, a = e[i];
			t[i] = a === c ? null : a;
		}
		return t;
	}
	if (is.add(e.constructor), c !== c && e instanceof Float64Array) return e;
	let l = e.length, u = a - i + 1, d = go[o];
	if ((d === void 0 || d.length < l) && (go[o] = d = new Float64Array(l)), u <= 0) return d;
	let f = n + i & r, p = f + u;
	if (u < 64) for (let t = i; t <= a; t++) {
		let i = n + t & r;
		d[i] = e[i];
	}
	else 2 * u >= l ? d.set(e) : (rs(e, d, f, s(p, l)), p > l && rs(e, d, 0, p - l));
	if (c === c) for (let e = i; e <= a; e++) {
		let t = n + e & r;
		d[t] === c && (d[t] = NaN);
	}
	return d;
}
// src/live.ts
var os = 8, ss = 25, cs = 15e3, ls = class {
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
		if (r == 0 || i < os) return;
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
		return this.seen == 2 && ss <= this.wait && this.wait <= cs;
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
}, us = /* @__PURE__ */ new Set(), ds = 0, J = 0;
function Y(e) {
	e(J) || us.delete(e);
}
function fs(e) {
	ds = requestAnimationFrame(fs), J = e, us.forEach(Y), us.size == 0 && ps();
}
function ps() {
	cancelAnimationFrame(ds), ds = 0;
}
function ms(e) {
	us.add(e), ds ||= requestAnimationFrame(fs);
}
// src/dom.ts
var hs = typeof window < "u" ? window : void 0, gs = hs?.document, _s = 1, ec = void 0;
function tc() {
	!hs || ec !== void 0 && _s === hs.devicePixelRatio || (_s = hs.devicePixelRatio, ec?.removeEventListener(di, tc), (ec = hs.matchMedia(`(min-resolution: ${_s - .001}dppx) and (max-resolution: ${_s + .001}dppx)`)).addEventListener(di, tc), hs.dispatchEvent(new CustomEvent(fi)));
}
tc();
function nc(e, t) {
	t !== void 0 && e.classList.add(t);
}
function rc(e, t) {
	t !== void 0 && e.classList.remove(t);
}
function ic(e, t, n) {
	e.style[t] = n + "px";
}
function ac(e) {
	return typeof e == "object" && !!e && "nodeType" in e && e.nodeType === 1;
}
function oc(e, t, n, r) {
	let i = (n?.ownerDocument ?? gs ?? re("no DOM")).createElement(e);
	return t !== void 0 && (i.className = t), n?.insertBefore(i, r ?? null), i;
}
function sc(e, t) {
	return oc("div", e, t);
}
var cc = /* @__PURE__ */ new WeakMap();
function lc(e) {
	let t = cc.get(e);
	return t === void 0 && (t = {
		x: NaN,
		y: NaN,
		w: NaN,
		h: NaN,
		centered: !1,
		off: !1,
		bg: "",
		border: ""
	}, cc.set(e, t)), t;
}
var uc = [], dc = [];
function fc(e, t, n, r) {
	return (t & 8191) === t ? e[t] ??= n + t + r : n + t + r;
}
function pc(e, t, n, r, i, a) {
	let o = n < 0 || r < 0 || n > i || r > a;
	o !== t.off && e.classList.toggle(aa, t.off = o);
}
var mc = [];
function hc(e) {
	return e >= -16 && e < 8176 ? mc[e + 16] ??= e + "px" : e + "px";
}
function gc(e, t, n, r, i) {
	let a = lc(e);
	(t !== a.x || n !== a.y) && (t !== a.x && e.style.setProperty("--u-x", hc(a.x = t)), n !== a.y && e.style.setProperty("--u-y", hc(a.y = n)), pc(e, a, t, n, r, i));
}
function _c(e, t, n, r, i) {
	let a = lc(e);
	(t !== a.x || n !== a.y) && (a.x = t, a.y = n, e.style.transform = n === 0 ? fc(uc, t, "translate(", "px,0px)") : fc(dc, n, "translate(0px,", "px)"), pc(e, a, t, n, r, i));
}
function el(e, t, n) {
	let r = lc(e);
	(t !== r.bg || n !== r.border) && (r.bg = t, r.border = n, e.style.background = t, e.style.borderColor = n);
}
function tl(e, t, n, r) {
	let i = lc(e);
	(t !== i.w || n !== i.h || r !== i.centered) && (i.w = t, i.h = n, i.centered = r, e.style.width = t + "px", e.style.height = n + "px", e.style.marginLeft = r ? -t / 2 + "px" : "0", e.style.marginTop = r ? -n / 2 + "px" : "0");
}
var nl = [], rl = [], il = 0, al = 0;
function ol() {
	let e = nl, t = il;
	nl = rl, rl = e, il = al = 0;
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
function sl(e) {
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
var cl = sl("200px"), ll = sl("1000px"), ul = { passive: !0 }, dl = {
	passive: !0,
	capture: !0
};
function fl(e, t, n, r) {
	t.addEventListener(e, n, typeof r == "object" ? r : r ? dl : ul);
}
// src/layer.ts
var pl = 64, ml = class {
	box;
	can;
	ctx;
	constructor(e, t) {
		let n = this.box = sc(ta), r = this.can = oc("canvas");
		this.ctx = r.getContext("2d") ?? re("no canvas 2d context"), n.appendChild(r), e.insertBefore(n, t);
	}
	open(e, t, n, r, i, a) {
		let { box: s, can: c, ctx: l } = this, u = o(i / pl) * pl;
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
hl = 5, gl = 32, _l = 10, eu = 1024;
function tu(e, t) {
	return e instanceof Float32Array || e instanceof Int16Array || e instanceof Uint16Array || e instanceof Int8Array || e instanceof Uint8Array || e instanceof Uint8ClampedArray ? new Float32Array(t) : new Float64Array(t);
}
var nu = /* @__PURE__ */ new WeakMap(), ru = /* @__PURE__ */ new WeakSet(), iu = /* @__PURE__ */ new Float64Array(), au = /* @__PURE__ */ new Uint8Array(), ou = 0, X = /* @__PURE__ */ new Float64Array(3);
function su(e) {
	let t = nu.get(e);
	t !== void 0 && (t.dirty = !0, t.asked = -1);
}
function cu(e) {
	ru.add(e);
}
function lu(e, t, n) {
	let r = nu.get(e);
	if (r === void 0 || r.dirty || n >= r.len) return;
	let i = t >> hl, a = n >> hl;
	for (let t = i; t <= a; t++) _u(r, e, t);
	for (let e = r.m + i >> 1, t = r.m + a >> 1; t > 0; e >>= 1, t >>= 1) for (let n = t; n >= e && n > 0; n--) ed(r, n);
	for (let e = t >> _l; e <= n >> _l; e++) td(r, e);
}
function uu(e, t, n = !1, r = ho) {
	let i = e.length, a = r.gapValue, o = nu.get(e);
	if (o !== void 0 && !o.dirty && o.len == i && Object.is(o.gap, a)) return o;
	if (!(t * (ru.has(e) ? 16 : 2) < i)) {
		if (o === void 0 && (o = {
			len: 0,
			gap: a,
			m: 0,
			mn: iu,
			mx: iu,
			gp: au,
			sgp: au,
			dirty: !0,
			asked: -1
		}, nu.set(e, o)), !n && (o.asked == -1 || o.asked == ou)) o.asked = ou;
		else {
			if (o.len != i) {
				let t = c(1, i + gl - 1 >> hl);
				o.len = i, o.m = t, o.mn = tu(e, 2 * t), o.mx = tu(e, 2 * t), o.gp = new Uint8Array(2 * t), o.sgp = new Uint8Array((i >> _l) + 1);
			}
			if (o.gap = a, a === a) for (let t = 0; t < o.m; t++) _u(o, e, t);
			else (function(e) {
				return ArrayBuffer.isView(e) ? (is.add(e.constructor), !(e instanceof Float64Array)) : !1;
			})(e) ? function(e, t) {
				let n = hu ??= new Float64Array(es);
				for (let r = 0; r < t.m; r += es >> hl) {
					let i = r << hl;
					n.set(ns(e, i)), gu(n, i, t.len, r, s(t.m, r + (es >> hl)), t.m, t.mn, t.mx, t.gp);
				}
			}(e, o) : gu(e, 0, i, 0, o.m, o.m, o.mn, o.mx, o.gp);
			for (let e = o.m - 1; e > 0; e--) ed(o, e);
			for (let e = 0; e < o.sgp.length; e++) td(o, e);
			return o.dirty = !1, o.asked = -1, o;
		}
	}
}
function du(e, t, n, r, i, a) {
	nd();
	let o = n + i & r, s = n + a & r;
	o <= s ? Z(e, t, o, s) : (Z(e, t, o, e.len - 1), Z(e, t, 0, s));
}
function fu(e, t, n, r, i, a, o) {
	let s = o == 1 ? 0 : 31, c = e.gap;
	for (; i != a; i += o) {
		let l = n + i & r;
		if ((l & 31) == s) {
			let t = pu(e, l, o), n = i + (t - 1) * o;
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
function pu(e, t, n) {
	return mu(t, _l, n, e.len) && e.sgp[t >> _l] == 0 ? eu : mu(t, hl, n, e.len) && e.gp[e.m + (t >> hl)] == 0 ? gl : 0;
}
function mu(e, t, n, r) {
	let i = (1 << t) - 1;
	return (e & i) == (n == 1 ? 0 : i) && (e >> t) + 1 << t <= r;
}
var hu;
function gu(e, t, n, r, i, a, o, c, l) {
	for (let u = r; u < i; u++) {
		let r = s(n, u + 1 << hl) - t, i = 1e400, d = -1e400, f = 0;
		for (let n = (u << hl) - t; n < r; n++) {
			let t = e[n];
			t == null || t !== t ? t !== void 0 && (f = 1) : (t < i && (i = t), t > d && (d = t));
		}
		o[a + u] = i, c[a + u] = d, l[a + u] = f;
	}
}
function _u(e, t, n) {
	nd(), Q(t, e.gap, n << hl, s(n + 1 << hl, e.len) - 1), e.mn[e.m + n] = X[0], e.mx[e.m + n] = X[1], e.gp[e.m + n] = X[2];
}
function ed(e, t) {
	let n = t << 1, r = n + 1;
	e.mn[t] = e.mn[n] < e.mn[r] ? e.mn[n] : e.mn[r], e.mx[t] = e.mx[n] > e.mx[r] ? e.mx[n] : e.mx[r], e.gp[t] = e.gp[n] | e.gp[r];
}
function td(e, t) {
	let n = t << 5, r = s(e.m, n + 32), i = 0;
	for (let t = n; t < r; t++) i |= e.gp[e.m + t];
	e.sgp[t] = i;
}
function nd() {
	X[0] = 1e400, X[1] = -1e400, X[2] = 0;
}
function Z(e, t, n, r) {
	let i = n >> hl, a = r >> hl;
	if (a - i < 2) {
		Q(t, e.gap, n, r);
		return;
	}
	Q(t, e.gap, n, (i + 1 << hl) - 1), Q(t, e.gap, a << hl, r);
	let o = e.mn, s = e.mx, c = e.gp, l = X[0], u = X[1], d = X[2], f = e.m + i + 1, p = e.m + a;
	for (; f < p;) f & 1 && (o[f] < l && (l = o[f]), s[f] > u && (u = s[f]), d |= c[f], f++), p & 1 && (p--, o[p] < l && (l = o[p]), s[p] > u && (u = s[p]), d |= c[p]), f >>= 1, p >>= 1;
	X[0] = l, X[1] = u, X[2] = d;
}
function Q(e, t, n, r) {
	let i = X[0], a = X[1], o = X[2];
	for (let s = n; s <= r; s++) {
		let n = e[s];
		n == null || n !== n || n === t ? n !== void 0 && (o = 1) : (n < i && (i = n), n > a && (a = n));
	}
	X[0] = i, X[1] = a, X[2] = o;
}
// src/paths/isolated.ts
var rd = (e, t) => e != null && e === e && e !== t, id = {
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
	return r === void 0 ? "--" : t == null || t !== t ? "" : pn(t);
}
var $ = (e, t) => typeof e == "string" && e != "" ? e : typeof t == "string" ? t : "", od = [0, 0], sd = {
	show: !0,
	x: !0,
	y: !0,
	move: function(e, t, n) {
		return od[0] = t, od[1] = n, od;
	},
	points: {
		one: !1,
		show: function(e, t) {
			let n = e.cursor.points, r = sc(), i = n.size(e, t);
			ic(r, ni, i), ic(r, ri, i), ic(r, "marginLeft", i / -2), ic(r, "marginTop", i / -2);
			let a = n.width(e, t, i);
			return a && ic(r, "borderWidth", a), r;
		},
		size: function(e, t) {
			let n = e.series[t], r = e.cursor.idxs?.[t];
			return (r === void 0 ? void 0 : n.xy?.size?.[r]) ?? n.points.size;
		},
		width: 0,
		stroke: function(e, t) {
			let n = e.series[t].points;
			return $(n._stroke, n._fill);
		},
		fill: function(e, t) {
			let n = e.series[t].points;
			return $(n._fill, n._stroke);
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
}, cd = (e) => e.theme.text, ld = (e) => e.theme.grid, ud = (e) => e.theme.ticks, dd = (e) => e.theme.border, fd = {
	show: !0,
	stroke: ld,
	width: 2,
	filter: A
}, pd = {
	show: !0,
	stroke: ud,
	width: 2,
	filter: A,
	size: 10
}, md = {
	show: !1,
	stroke: dd,
	width: 2
}, hd = "12px system-ui, -apple-system, \"Segoe UI\", Roboto, \"Helvetica Neue\", Arial, \"Noto Sans\", sans-serif, \"Apple Color Emoji\", \"Segoe UI Emoji\", \"Segoe UI Symbol\", \"Noto Color Emoji\"", gd = {
	show: !0,
	scale: "x",
	stroke: cd,
	space: 50,
	gap: 5,
	alignTo: "inside",
	size: 50,
	labelGap: 0,
	labelSize: 30,
	labelFont: "bold " + hd,
	side: "bottom",
	grid: fd,
	ticks: pd,
	border: md,
	font: hd,
	lineGap: 1.5,
	rotate: 0
}, _d = le({}, gd, {
	scale: "y",
	space: 30,
	side: "left"
});
function ef(e, t) {
	let { scale: n, idxs: r } = e.series[0];
	if (r[1] < r[0]) return !1;
	let i = e._data[0], a = e.head, o = e.mask, s = e.valToPos(i[a + r[0] & o], n, !0), c = e.valToPos(i[a + r[1] & o], n, !0);
	return r[1] - r[0] <= R(c - s) / (e.series[t].points.space * e.pxRatio);
}
var tf = (e, t, n, r, i) => i, nf = {
	show: !0,
	alpha: 1,
	scale: "x",
	auto: !1,
	sorted: 1,
	min: m,
	max: -m,
	idxs: [0, 0]
}, rf = {
	scale: "y",
	auto: !0,
	sorted: 0,
	show: !0,
	spanGaps: !1,
	gaps: tf,
	alpha: 1,
	points: {
		show: ef,
		filter: function(e, t, n, r) {
			let { idxs: i } = e.series[0];
			if (!(n || r === void 0 || e.series[t].points.show !== ef || i[1] < i[0])) return function(e, t, n, r, i, a, o, s) {
				let c = s.gapValue;
				if (!o) {
					for (; i <= a && !rd(e[t + i & n], c);) i++;
					for (; a > i && !rd(e[t + a & n], c);) a--;
					return i == a ? [i] : void 0;
				}
				let l = uu(e, a - i + 1, !1, s), u = a + 1, d;
				for (let a = i; a < u;) {
					if (!rd(e[t + a & n], c)) {
						a++;
						continue;
					}
					let i = a - 1, o = a + 1;
					for (; i >= 0 && e[t + i & n] === void 0;) i--;
					for (; o < r && e[t + o & n] === void 0;) o++;
					let s = o >= r || !rd(e[t + o & n], c);
					if (s && (i < 0 || !rd(e[t + i & n], c)) && (d ??= []).push(a), s || o >= u) a = o;
					else if (l !== void 0) a = fu(l, e, t, n, o, u, 1);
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
}, af = {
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
}, of = le({}, af, {
	time: !1,
	ori: "vertical"
});
function sf(e, t, n, r = !1) {
	return (r ? [e[0], e[1]].concat(e.slice(2)) : e).map((e, r) => cf(e, r, t, n));
}
function cf(e, t, n, r) {
	return le({}, t == 0 ? n : r, e);
}
// src/gpu.ts
var lf = "\nstruct Line { color: vec4f, size: vec2f, shift: f32, r: f32 };\n@group(0) @binding(0) var<uniform> line: Line;\nstruct Vert { @builtin(position) pos: vec4f, @location(0) @interpolate(perspective, sample) p: vec2f, @location(1) @interpolate(flat) len: f32 };\n@vertex fn vs( @builtin(vertex_index) v: u32, @location(0) a: vec2f, @location(1) b: vec2f ) -> Vert {\n    var d = b - a;\n    let len = length( d );\n    d = select( vec2f( 1, 0 ), d / len, len > 0. );\n    let e = line.r + 1.;\n    let p = vec2f( select( len + e, -e, ( v & 1u ) == 0u ), select( e, -e, ( v & 2u ) == 0u ) );\n    let at = a + d * p.x + vec2f( -d.y, d.x ) * p.y + line.shift;\n    return Vert( vec4f( at.x / line.size.x * 2. - 1., 1. - at.y / line.size.y * 2., 0, 1 ), p, len );\n}\n@fragment fn fs( f: Vert ) -> @location(0) vec4f {\n    if( length( vec2f( max( max( -f.p.x, f.p.x - f.len ), 0. ), f.p.y ) ) > line.r ){ discard; }\n    return line.color;\n}", uf = 4, df = 256, ff = df / 4, pf, mf = !1, hf = /* @__PURE__ */ new Set();
function gf() {
	for (let e of hf) e();
}
async function _f() {
	if (typeof navigator > "u" || !("gpu" in navigator)) return;
	let e = await navigator.gpu.requestAdapter();
	if (e === null || e.info.isFallbackAdapter) return;
	let t = await e.requestDevice(), n = navigator.gpu.getPreferredCanvasFormat(), r = t.createShaderModule({ code: lf }), i = t.createBindGroupLayout({ entries: [{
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
	pf = {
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
			multisample: { count: uf }
		})
	}, t.lost.then(() => {
		pf = void 0, mf = !1, ip = ap = void 0, fp.clear(), gf(), hf.size > 0 && (mf = !0, _f().catch(O));
	}), gf();
}
var ep = /* @__PURE__ */ new Float32Array(), tp = /* @__PURE__ */ new Float32Array(), np = 0, rp = 0, ip, ap, op, sp = [], cp = 0, lp = [], up = /* @__PURE__ */ new Uint32Array(1), dp = 7, fp = /* @__PURE__ */ new Map();
function pp({ device: e, format: t }, n, r) {
	let i = n * 65536 + r, a = fp.get(i);
	if (a === void 0) {
		let o = e.createTexture({
			size: [n, r],
			format: t,
			sampleCount: uf,
			usage: GPUTextureUsage.RENDER_ATTACHMENT
		});
		fp.set(i, a = {
			texture: o,
			view: o.createView(),
			key: i,
			users: 0
		});
	}
	return a.users++, a;
}
function mp(e, t) {
	let n = new Float32Array(c(t, 2 * e.length));
	return n.set(e), n;
}
function hp(e, t, n, r) {
	return t !== void 0 && t.size >= n.byteLength ? t : (t?.destroy(), e.createBuffer({
		size: n.byteLength,
		usage: r | GPUBufferUsage.COPY_DST
	}));
}
function gp() {
	if (pf !== void 0 && cp > 0) {
		let { device: e, pipeline: t, layout: n } = pf;
		ip = hp(e, ip, ep, GPUBufferUsage.VERTEX);
		let r = hp(e, ap, tp, GPUBufferUsage.UNIFORM);
		r !== ap && (ap = r, op = e.createBindGroup({
			layout: n,
			entries: [{
				binding: 0,
				resource: {
					buffer: r,
					size: 32
				}
			}]
		})), np > 0 && e.queue.writeBuffer(ip, 0, ep, 0, np), rp > 0 && e.queue.writeBuffer(r, 0, tp, 0, rp * ff);
		let i = e.createCommandEncoder();
		for (let e = 0; e < cp; e++) sp[e].encode(i, t, ip, op);
		lp[0] = i.finish(), e.queue.submit(lp);
	}
	sp.fill(void 0), cp = np = rp = 0;
}
var _p = /* @__PURE__ */ new Map(), em = class {
	can = oc("canvas");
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
		if (pf === void 0 || e == 0 || t == 0) return !1;
		let r = pf.device.limits.maxTextureDimension2D;
		if (e > r || t > r) return !1;
		if ((n.width != e || n.height != t) && (n.width = e, n.height = t), this.device !== pf.device) {
			if (this.context ??= n.getContext("webgpu"), this.context === null) return !1;
			this.context.configure({
				device: pf.device,
				format: pf.format,
				alphaMode: "premultiplied"
			}), this.device = pf.device, this.drop();
		}
		return this.samples?.key !== e * 65536 + t && (this.drop(), this.samples = pp(pf, e, t), this.target = {
			view: this.samples.view,
			loadOp: "clear",
			storeOp: "discard"
		}, this.pass = { colorAttachments: [this.target] }), ep.length == 0 && (ep = /* @__PURE__ */ new Float32Array(16384), tp = /* @__PURE__ */ new Float32Array(1024)), n.style.display = "", this.count = 0, this.dirty || (this.dirty = !0, sp[cp++] = this, cp == 1 && queueMicrotask(gp)), !0;
	}
	line(e, t, n, r, i) {
		let a = e.length <= t + (t >> 2), o = np + (a ? e.length : t);
		if (ep.length < o && (ep = mp(ep, o)), tp.length < (rp + 1) * ff && (tp = mp(tp, (rp + 1) * ff)), a) ep.set(e, np);
		else for (let n = 0; n < t; n++) ep[np + n] = e[n];
		let s = rp * ff;
		return tp.set(n, s), tp[s + 3] = 1, tp[s + 4] = this.can.width, tp[s + 5] = this.can.height, tp[s + 6] = i, tp[s + 7] = r / 2, this.first = np, this.segs = (t >> 1) - 1, np += t, rp++;
	}
	first = 0;
	segs = 0;
	clip(e, t, n, r, i) {
		let a = c(0, or(t)), l = c(0, or(n)), u = s(this.can.width, o(r)) - a, d = s(this.can.height, o(i)) - l;
		if (u <= 0 || d <= 0 || this.segs <= 0) return;
		let f = this.count * dp;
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
		for (let e = 0, t = this.count * dp; e < t; e += dp) {
			let t = a[e + 1] * 4;
			up[0] = a[e] * df, i.setBindGroup(0, r, up, 0, 1), i.setVertexBuffer(0, n, t), i.setVertexBuffer(1, n, t + 8), i.setScissorRect(a[e + 3], a[e + 4], a[e + 5], a[e + 6]), i.draw(4, a[e + 2]);
		}
		i.end();
	}
	drop() {
		let e = this.samples;
		e !== void 0 && --e.users == 0 && (e.texture.destroy(), fp.get(e.key) === e && fp.delete(e.key)), this.samples = void 0, this.target = void 0, this.pass = void 0;
	}
	hide() {
		let { can: e } = this;
		this.dirty = !1, this.drop(), e.width != 0 && (e.style.display = "none", e.width = e.height = 0);
	}
}, 
// src/sync.ts
tm = {};
function nm(e) {
	let t = e === void 0 ? void 0 : tm[e];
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
		}, e !== void 0 && (tm[e] = t);
	}
	return t;
}
// src/theme.ts
var rm = "var(--u-grid, color-mix(in srgb, currentColor 7%, transparent))", im = {
	text: "var(--u-text, currentColor)",
	grid: rm,
	ticks: `var(--u-ticks, ${rm})`,
	border: `var(--u-border, ${rm})`,
	cursor: "var(--u-cursor, #607D8B)",
	bg: "var(--u-bg, Canvas)"
}, am = {
	text: "outlineColor",
	grid: "borderTopColor",
	ticks: "borderRightColor",
	border: "borderBottomColor",
	cursor: "borderLeftColor",
	bg: "backgroundColor"
}, om = "rgba(0,0,0,0.07)", sm = {
	text: "#000",
	grid: om,
	ticks: om,
	border: om,
	cursor: "#607D8B",
	bg: "#fff"
}, cm = /* @__PURE__ */ new Set(), lm = !1, um = 0;
function dm() {
	um = 0, cm.forEach(fm);
}
function fm(e) {
	e();
}
function pm() {
	um ||= requestAnimationFrame(dm);
}
function mm(e) {
	!lm && hs && function() {
		if (hs === void 0 || gs === void 0) return;
		lm = !0, hs.matchMedia("(prefers-color-scheme: dark)").addEventListener("change", pm);
		let e = new MutationObserver(pm);
		e.observe(gs.documentElement, { attributes: !0 }), gs.body && e.observe(gs.body, { attributes: !0 });
	}(), cm.add(e);
}
function hm(e) {
	cm.delete(e);
}
function gm(e, t) {
	return e.series[t].xy?.x ?? e._data[0];
}
function _m(e, t) {
	return e.series[t].xy?.y ?? e._data[t];
}
function eh(e, t, n) {
	let r = e.series[t], i = e.scales[e.series[0].scale], a = e.scales[r.scale], o = gm(e, t), s = _m(e, t), { left: c, top: l, width: u, height: d } = e.bbox;
	return i.ori == "horizontal" ? n(r, o, s, i, a, e.valToPosH, e.valToPosV, c, l, u, d, r1, a1, s1, l1, d1) : n(r, o, s, i, a, e.valToPosV, e.valToPosH, l, c, d, u, i1, o1, c1, u1, f1);
}
var th = /* @__PURE__ */ new Set(), nh = class {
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
		th.add(this);
		let n = e.series[t], r = e.scales[e.series[0].scale], i = e.scales[n.scale], a = e.bbox, o = r.ori == "horizontal";
		this.series = n, this.dataX = gm(e, t), this.dataY = _m(e, t), this.scaleX = r, this.scaleY = i, this.valToPosX = o ? e.valToPosH : e.valToPosV, this.valToPosY = o ? e.valToPosV : e.valToPosH, this.xOff = o ? a.left : a.top, this.yOff = o ? a.top : a.left, this.xDim = o ? a.width : a.height, this.yDim = o ? a.height : a.width, this.hz = o, this.dir = r.dir * (o ? 1 : -1), this.head = e.head, this.mask = e.mask, this.pxRound = n.pxRound, this.gap = n.gapValue, this.maxGap = n.maxGap;
		let s = this.xDim / (r._max - r._min), c = this.yDim / (i._max - i._min), l = o == (r.dir == -1), u = o != (i.dir == -1), d = r.distr == "linear" || r.distr == "ordinal", f = i.distr == "linear" || i.distr == "ordinal";
		return this.kx = d ? l ? -s : s : NaN, this.bx = l ? this.xOff + this.xDim + r._min * s : this.xOff - r._min * s, this.ky = f ? u ? -c : c : NaN, this.by = u ? this.yOff + this.yDim + i._min * c : this.yOff - i._min * c, this;
	}
	values(e, t) {
		return as(this.dataY, this, this.head, this.mask, e, t);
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
		this.hz ? dh(e, t) : dh(t, e);
	}
}, rh = class {
	paths = [];
	n = 0;
	next() {
		return this.n++ & 255 || this.paths.push(new Path2D()), this.paths[this.paths.length - 1];
	}
};
function ih(e, t) {
	return e.width * t > 1 && e.dash === void 0;
}
var ah = /* @__PURE__ */ new WeakMap(), oh, sh, ch = 0;
function lh(e, t = 0) {
	let n = ah.get(e);
	n === void 0 && ah.set(e, n = {
		v: new Float32Array(c(2 * t, 256)),
		owner: void 0,
		spare: void 0
	});
	let r = n.owner;
	return r !== void 0 && (!r.drawn || e._paths === r) ? (r.seal(), n.spare = void 0) : n.spare = r ?? n.spare, n.owner = void 0, n.v.length < 2 * t && (n.v = new Float32Array(2 * t)), oh = n, sh = n.v, ch = 0, sh;
}
function uh(e) {
	ch = e;
}
function dh(e, t) {
	if (ch == sh.length) {
		let e = new Float32Array(2 * ch);
		e.set(sh), sh = oh.v = e;
	}
	sh[ch++] = e, sh[ch++] = t;
}
var fh = (e) => e;
function ph(e, t, n, r) {
	for (let i = n; i < r; i += 2) e.lineTo(fh(t[i]), fh(t[i + 1]));
}
function mh(e, t, n, r) {
	for (let i = n; i < r; i += 2) e.lineTo(fh(t[i]), fh(t[i + 1]));
}
function hh(e, t, n) {
	let r = t[n], i = t[n + 1], a = t[n - 2] - r, o = t[n - 1] - i, c = s(1, 1 / u(a * a + o * o));
	(a != 0 || o != 0) && e.moveTo(r + a * c, i + o * c);
}
function gh(e, t, n, r) {
	if (e === 0 || t === 0 || e > 0 != t > 0) return 0;
	let i = 3 * (n + r) / ((2 * r + n) / e + (r + 2 * n) / t);
	return isFinite(i) ? i : 0;
}
function _h(e, t, n, r, i, a) {
	let o = +!!r, s = 1 - o, c = t[2 * i + o], l = t[2 * i + s];
	if (e.moveTo(t[2 * i], t[2 * i + 1]), n == 2) {
		e.lineTo(t[2], t[3]);
		return;
	}
	let u = t[2 * i + 2 + o], d = t[2 * i + 2 + s], f = u - c, p = (d - l) / f, m = isFinite(p) ? p : 0;
	if (i > 0) {
		let e = c - t[2 * i - 2 + o];
		m = gh((l - t[2 * i - 2 + s]) / e, p, e, f);
	}
	for (let h = i; h < a; h++) {
		let i = 0, a = 0, g = 0, _ = 0, v = 0;
		h < n - 2 ? (a = t[2 * h + 4 + o], g = t[2 * h + 4 + s], _ = a - u, v = (g - d) / _, i = gh(p, v, f, _)) : isFinite(p) && (i = p);
		let y = c + f / 3, b = l + m * f / 3, x = u - f / 3, S = d - i * f / 3;
		r ? e.bezierCurveTo(b, y, S, x, d, u) : e.bezierCurveTo(y, b, x, S, u, d), m = i, c = u, l = d, u = a, d = g, f = _, p = v;
	}
}
var eg = class {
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
			for (let i = 0, a = this.chunked ? n - 2 : s(n, 1); i < a; i += r) e.beginPath(), i != 0 && hh(e, t, i), mh(e, t, i, s(n, i + r + 2)), e.stroke();
		} else if (!this.chunked) e.beginPath(), this.emit(e), e.stroke();
		else for (let t = 0, n = this.chunkCount(); t < n; t++) e.beginPath(), this.emitChunk(e, t), e.stroke();
	}
	emit(e) {
		let t = this.v, n = this.len >> 1;
		this.kind == 0 ? ph(e, t, 0, this.len) : n > 1 && _h(e, t, n, this.kind == 2, 0, n - 1);
	}
	chunkCount() {
		let e = this.len >> 1;
		return e < 2 ? 0 : Math.ceil((e - 1) / 64);
	}
	emitChunk(e, t) {
		let n = this.v, r = t * 64;
		if (this.kind == 0) r != 0 && hh(e, n, 2 * r), ph(e, n, 2 * r, s(this.len, 2 * (r + 64) + 2));
		else {
			let t = this.len >> 1;
			_h(e, n, t, this.kind == 2, r, s(r + 64, t - 1));
		}
	}
}, tg = /* @__PURE__ */ new Float64Array(1024), ng = /* @__PURE__ */ new Float64Array(1024), rg = /* @__PURE__ */ new Float64Array(1024), ig = /* @__PURE__ */ new Float64Array(1024), ag = /* @__PURE__ */ new Float64Array(1024), og = /* @__PURE__ */ new Float64Array(1024), sg = rg, cg = ig, lg = ag, ug = og, dg = !1, fg = /* @__PURE__ */ new Float32Array(), pg = 16;
function mg(e, t, n, r = !1) {
	let o = n - t + 1, l = s(o, i(e.xDim) + 4);
	tg.length < l && (tg = new Float64Array(l), ng = new Float64Array(l), sg = new Float64Array(l), cg = new Float64Array(l), lg = new Float64Array(l), ug = new Float64Array(l)), rg = sg, ig = cg, ag = lg, og = ug;
	let u = e.dataX, d = e.kx, f = e.bx;
	if (d !== d) {
		fg.length < u.length && (fg = new Float32Array(u.length));
		for (let r = t; r <= n; r++) {
			let t = e.head + r & e.mask;
			fg[t] = e.valToPosX(u[t], e.scaleX, e.xDim, e.xOff);
		}
		u = fg, d = 1, f = 0;
	} else {
		let r = u[e.head + (e.dir == 1 ? t : n) & e.mask], o = a(d);
		f = i((d - o) * r + f), d = o;
	}
	return hg[0] = d, hg[1] = f, r && e.dir == 1 && e.kx === e.kx ? function(e, t, n, r) {
		let a = hg[0], o = hg[1], l = e.dataX, u = e.dataY, d = e_.get(u) ?? 0, f = _g.get(e.series), p = s(r, i(e.xDim) + 4);
		if (f !== void 0 && f.ys === u && f.written === d && f.kx === a && (f.gap === e.gap || f.gap !== f.gap && e.gap !== e.gap) && 2 < f.n && p <= f.k.length) {
			let u = i(a * l[e.head + t & e.mask] + o) - o, d = i(a * l[e.head + n & e.mask] + o) - o, p = f.k, m = c(u, p[0]), h = s(p[f.n - 1], d);
			if (m < h) {
				let i = 0;
				for (; p[i] <= m;) i++;
				let a = i;
				for (; p[a] < h;) a++;
				let g = a - i;
				hg[2] = (g > 0 ? p[i] : h) + o;
				let _ = gg(e, l, t, n_(e, t, n) - 1, r), v = dg;
				g > 0 && i != _ && function(e, t, n, r) {
					e.k.copyWithin(t, n, r), e.vin.copyWithin(t, n, r), e.vout.copyWithin(t, n, r), e.vmin.copyWithin(t, n, r), e.vmax.copyWithin(t, n, r);
				}(f, _, i, a);
				for (let e = 0; e < _; e++) r_(f, e, e, o);
				hg[2] = h + o;
				let y = gg(e, l, n_(e, t, n), n, r), b = _ + g + y;
				for (let e = 0; e < y; e++) r_(f, _ + g + e, e, o);
				f.n = b, f.gapK = dg ? d : c(v ? h : -1e400, s(f.gapK, d)), rg = f.vin, ig = f.vout, ag = f.vmin, og = f.vmax;
				for (let e = 0; e < b; e++) tg[e] = f.k[e] + o;
				return dg = f.gapK >= u, b;
			}
		}
		let m = gg(e, l, t, n, r);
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
		}, _g.set(e.series, f)) : (f.ys = u, f.written = d, f.gap = e.gap, f.kx = a, f.n = m), f.gapK = dg ? tg[m - 1] - o : -1e400;
		for (let e = 0; e < m; e++) r_(f, e, e, o);
		return m;
	}(e, t, n, o) : gg(e, u, t, n, o);
}
var hg = /* @__PURE__ */ new Float64Array(3);
function gg(e, t, n, r, a) {
	let o = e.dir == 1 ? n : r, s = e.dir == 1 ? r + 1 : n - 1;
	if (t === e.dataX && a >= e.xDim * pg * (is.size > 2 ? 4 : 1)) {
		let n = uu(e.dataY, a, !1, e);
		if (n !== void 0) return function(e, t, n, r, a, o, s, c) {
			let l = hg[0], u = hg[1], d = tg, f = ng, p = rg, m = ig, h = ag, g = og, _ = 0, v = !1, y = r, b = n.gap, x = o;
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
				if (x = w - y, du(n, t, s, c, o == 1 ? y : C, o == 1 ? C : y), X[2] && (v = !0), X[0] <= X[1]) {
					let e = y, n = t[s + e & c];
					for (; n == null || n !== n || n === b;) n = t[s + (e += o) & c];
					for (p[_] = n, e = C, n = t[s + e & c]; n == null || n !== n || n === b;) n = t[s + (e -= o) & c];
					m[_] = n, h[_] = X[0], g[_] = X[1], d[_] = r, f[_] = y, _++;
				}
				y = w;
			}
			return dg = v, _;
		}(t, e.dataY, n, o, s, e.dir, e.head, e.mask);
	}
	return function(e, t, n, r, a, o, s) {
		let c = hg[0], l = hg[1], u = tg, d = ng, f = rg, p = ig, m = ag, h = og, g = 0, _ = -1e400, v = 0, y = n, b = !1, x = !1, S = 0, C = 0, w = 0;
		for (let T = n; T != r; T += a) {
			let n = o + T & s, r = c * e[n] + l;
			r >= _ && (b && (p[g] = S, m[g] = C, h[g] = w, g++), v = i(r), _ = v + .5, y = T, b = !1);
			let a = t[n];
			a == null || a !== a ? a !== void 0 && (x = !0) : b ? (S = a, a < C ? C = a : a > w && (w = a)) : (u[g] = v, d[g] = y, f[g] = S = C = w = a, b = !0);
		}
		return b && (p[g] = S, m[g] = C, h[g] = w, g++), dg = x, g;
	}(t, e.values(n, r), o, s, e.dir, e.head, e.mask);
}
var _g = /* @__PURE__ */ new WeakMap(), e_ = /* @__PURE__ */ new WeakMap();
function t_(e) {
	e_.set(e, (e_.get(e) ?? 0) + 1);
}
function n_(e, t, n) {
	let r = e.dataX, i = hg[0], a = hg[1], o = hg[2] - .5;
	for (n++; t < n;) {
		let s = t + n >> 1;
		i * r[e.head + s & e.mask] + a >= o ? n = s : t = s + 1;
	}
	return t;
}
function r_(e, t, n, r) {
	e.k[t] = tg[n] - r, e.vin[t] = rg[n], e.vout[t] = ig[n], e.vmin[t] = ag[n], e.vmax[t] = og[n];
}
var i_ = {
	idx0: 0,
	idx1: 0
};
function a_(e, t, n) {
	let r = e.dataY, i = e.head, a = e.mask;
	for (; t <= n && !ue(r[i + t & a], e.gap);) t++;
	for (; n >= t && !ue(r[i + n & a], e.gap);) n--;
	return i_.idx0 = t, i_.idx1 = n, t <= n;
}
var o_ = (e, t) => e === null || e !== e || e === t, s_ = /* @__PURE__ */ new WeakMap();
function c_(e, t, n, r, i) {
	let { spanGaps: a } = e.series, o = e.maxGap !== 1e400;
	if (a && !o) return;
	let l = s_.get(e.series);
	return l === void 0 && s_.set(e.series, l = []), l.length = 0, !a && r && u_(e, t, n, i, uu(e.dataY, n - t + 1, !1, e), l), o ? function(e, t, n, r) {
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
			e.sort(l_);
			let t = 0;
			for (let n = 1; n < e.length; n++) {
				let r = e[t], i = e[n];
				i[0] <= r[1] ? r[1] = c(r[1], i[1]) : e[++t] = i;
			}
			return e.length = t + 1, e;
		}(r);
	}(e, t, n, l) : l;
}
var l_ = (e, t) => e[0] - t[0];
function u_(e, t, n, r, i = void 0, a = []) {
	let { dataX: o, dataY: s, head: l, mask: u, dir: d, gap: f } = e, p = d == 1 ? n + 1 : t - 1;
	for (let m = d == 1 ? t : n; (m = i === void 0 ? d_(s, f, l, u, m, p, d) : fu(i, s, l, u, m, p, d)) != p; m += d) {
		let t = m;
		for (; o_(s[l + m + d & u], f);) m += d;
		let n = e.pxX(o[l + (r <= 0 ? t - d : t) & u]), i = e.pxX(o[l + (r >= 0 ? m + d : m) & u]);
		if (!(i >= n)) continue;
		let p = a[a.length - 1];
		p !== void 0 && n <= p[1] ? p[1] = c(p[1], i) : a.push([n, i]);
	}
	return a;
}
function d_(e, t, n, r, i, a, o) {
	for (; i != a; i += o) {
		let a = e[n + i & r];
		if (a === null || a !== a || a === t) return i;
	}
	return a;
}
var f_ = 1e3;
function p_(e, t, n, r, i, a) {
	if (e.length == 0) return;
	let o = new Path2D(), s = t == "horizontal" ? s1 : c1, c = r - f_, l = a + 2 * f_, u = n + i + f_, d = n - f_;
	for (let t of e) t[1] <= t[0] || (t[0] > d && s(o, d, c, t[0] - d, l), d = t[1]);
	return u > d && s(o, d, c, u - d, l), o;
}
function m_(e, t, n) {
	let r = e.scales[e.series[t].scale], i = r.min ?? NaN, a = r.max ?? NaN;
	return n == -1 ? i : n == 1 ? a : r.distr == "log" ? r.dir == 1 ? i : a : 0;
}
function h_(e, t) {
	let n = e.bands;
	for (let e = 0; e < n.length; e++) if (n[e].series[0] == t) return n[e];
}
function g_(e, t, n, r, i, a) {
	let o = new Path2D(t);
	return e.lineTo(o, i, a), e.lineTo(o, n, a), e.lineTo(o, n, r), o;
}
function __(e, t, n, r, i, a, o, s, c, l = 0) {
	let u = n.series, d = ih(u, e.pxRatio), f = oh.spare, p = oh.owner = f === void 0 ? new eg(sh, ch, l, d) : f.reset(sh, ch, l, d), m = h_(e, t)?.dir ?? 0, h = function(e, t) {
		let n = 0, r = e.bands;
		for (let e = 0; e < r.length; e++) r[e].series[1] == t && (n |= r[e].dir == 1 ? 1 : 2);
		return n == 1 ? -1 : n == 2 ? 1 : n == 3 ? 2 : 0;
	}(e, t);
	if (p.closeAt(r, a, n.pxY(u.fillTo(e, t, m)), n.hz), c !== void 0) {
		let r = e.bbox, i = p.gaps = u.gaps(e, t, o, s, c);
		p.clip = n.hz ? p_(i, "horizontal", r.left, r.top, r.width, r.height) : p_(i, "vertical", r.top, r.left, r.height, r.width);
	}
	if (h != 0) {
		let e = n.pxY(n.scaleY.max ?? NaN), t = n.pxY(n.scaleY.min ?? NaN), o = p.stroke;
		p.band = h == 2 ? [g_(n, o, r, i, a, t), g_(n, o, r, i, a, e)] : g_(n, o, r, i, a, h == 1 ? e : t);
	}
	return p;
}
function e1(e) {
	return e == 0 ? k : e == 1 ? i : (t) => w(t, e);
}
var t1 = [
	0,
	0,
	0,
	0
];
function n1(e) {
	return e == 0 ? (e, t, n, r, i, a = 0, o = 0) => {
		a == 0 && o == 0 ? e.rect(t, n, r, i) : (t1[0] = t1[1] = s(a, r / 2, i / 2), t1[2] = t1[3] = s(o, r / 2, i / 2), e.roundRect(t, n, r, i, t1));
	} : (e, t, n, r, i, a = 0, o = 0) => {
		a == 0 && o == 0 ? e.rect(n, t, i, r) : (t1[1] = t1[2] = s(a, i / 2, r / 2), t1[0] = t1[3] = s(o, i / 2, r / 2), e.roundRect(n, t, i, r, t1));
	};
}
var r1 = (e, t, n) => {
	e.moveTo(t, n);
}, i1 = (e, t, n) => {
	e.moveTo(n, t);
}, a1 = (e, t, n) => {
	e.lineTo(t, n);
}, o1 = (e, t, n) => {
	e.lineTo(n, t);
}, s1 = n1(0), c1 = n1(1), l1 = (e, t, n, r, i, a) => {
	e.arc(t, n, r, i, a);
}, u1 = (e, t, n, r, i, a) => {
	e.arc(n, t, r, i, a);
}, d1 = (e, t, n, r, i, a, o) => {
	e.bezierCurveTo(t, n, r, i, a, o);
}, f1 = (e, t, n, r, i, a, o) => {
	e.bezierCurveTo(n, t, i, r, o, a);
};
// src/paths/points.ts
function p1() {
	let e = new nh();
	return (t, n, r, i, a) => {
		e.resolve(t, n);
		let o = e.series.points, s = o.width, c = o.size, l = v(s * t.pxRatio, 3), u = (c - s) / 2 * t.pxRatio, d = v(u * 2, 3), f = new rh(), p = new Path2D(), m = t.bbox;
		s1(p, m.left - d, m.top - d, m.width + d * 2, m.height + d * 2);
		let h = e.values(r, i);
		if (a !== void 0) for (let t of a) m1(e, h, f, t, u);
		else for (let t = r; t <= i; t++) m1(e, h, f, t, u);
		return {
			stroke: l > 0 ? f.paths : void 0,
			fill: f.paths,
			clip: p,
			flags: 3
		};
	};
}
function m1(e, t, n, r, i) {
	let a = e.head + r & e.mask, o = t[a];
	if (o == null || o !== o) return;
	let s = e.pxX(e.dataX[a]), c = e.pxY(o), l = n.next();
	e.hz ? (l.moveTo(s + i, c), l.arc(s, c, i, 0, pt * 2)) : (l.moveTo(c, s + i), l.arc(c, s, i, 0, pt * 2));
}
// src/paths/linear.ts
var h1 = !1;
function g1(e) {
	let t = new nh();
	return (n, r, i, a) => {
		if (t.resolve(n, r), !a_(t, i, a)) return {
			stroke: new Path2D(),
			flags: 1
		};
		i = i_.idx0, a = i_.idx1;
		let o = a - i + 1 >= t.xDim * 4;
		o ? function(e, t) {
			if (e.ky === e.ky) {
				let n = lh(e.series, 4 * t), { hz: r, ky: i, by: a, pxRound: o } = e, s = tg, c = rg, l = ig, u = ag, d = og, f = +!r, p = 1 - f, m = 0;
				for (let e = 0; e < t; e++) {
					let t = s[e], r = c[e], h = l[e], g = u[e], _ = d[e];
					n[m + f] = t, n[m + p] = o(i * r + a), m += 2, g != _ && (r != g && h != g && (n[m + f] = t, n[m + p] = o(i * g + a), m += 2), r != _ && h != _ && (n[m + f] = t, n[m + p] = o(i * _ + a), m += 2), n[m + f] = t, n[m + p] = o(i * h + a), m += 2);
				}
				uh(m);
			} else {
				lh(e.series, 4 * t);
				for (let n = 0; n < t; n++) {
					let t = tg[n], r = rg[n], i = ig[n], a = ag[n], o = og[n];
					e.vertex(t, e.pxY(r)), a != o && (r != a && i != a && e.vertex(t, e.pxY(a)), r != o && i != o && e.vertex(t, e.pxY(o)), e.vertex(t, e.pxY(i)));
				}
			}
		}(t, mg(t, i, a, t.scaleX.distr != "ordinal")) : function(e, t, n) {
			let r = e.dir == 1 ? t : n, i = e.dir == 1 ? n + 1 : t - 1, a = lh(e.series, n - t + 1);
			e.kx === e.kx && e.ky === e.ky ? uh(function(e, t, n, r, i) {
				let { hz: a, dataX: o, dir: s, head: c, mask: l, kx: u, bx: d, ky: f, by: p, pxRound: m } = t, h = +!a, g = 1 - h, _ = 0, v = !1;
				for (let t = r; t != i; t += s) {
					let r = c + t & l, i = n[r];
					i == null || i !== i ? i !== void 0 && (v = !0) : (e[_ + h] = m(u * o[r] + d), e[_ + g] = m(f * i + p), _ += 2);
				}
				return h1 = v, _;
			}(a, e, e.values(t, n), r, i)) : function(e, t, n) {
				let r = e.values(Math.min(t, n + 1), Math.max(t, n - 1)), i = !1;
				for (let a = t; a != n; a += e.dir) {
					let t = e.head + a & e.mask, n = r[t];
					n == null || n !== n || n === e.gap ? n !== void 0 && (i = !0) : e.vertex(e.pxX(e.dataX[t]), e.pxY(n));
				}
				h1 = i;
			}(e, r, i);
		}(t, i, a);
		let s = t.head + (t.dir == 1 ? i : a) & t.mask, c = t.head + (t.dir == 1 ? a : i) & t.mask, l = c_(t, i, a, o ? dg : h1, e?.alignGaps ?? t.series.alignGaps ?? 0);
		return __(n, r, t, t.pxX(t.dataX[s]), t.pxY(t.dataY[s]), t.pxX(t.dataX[c]), i, a, l);
	};
}
// src/paths/scatter.ts
function _1(e) {
	let t = new nh(), n = e?.palette;
	return (e, r) => {
		t.resolve(e, r);
		let i = t.series, a = i.xy;
		if (a === void 0) return;
		let { x: o, y: s, size: c, color: l } = a, u = i.points.size, d = e.pxRatio / 2, f = new rh(), p = [];
		for (let e = 0; e < o.length; e++) {
			let r = t.posX(o[e]), i = t.posY(s[e]), a = (c === void 0 ? u : c[e]) * d;
			if (!(r + a >= t.xOff && r - a <= t.xOff + t.xDim && i + a >= t.yOff && i - a <= t.yOff + t.yDim && a > 0)) continue;
			let m = (n === void 0 || l === void 0 ? f : p[l[e]] ??= new rh()).next(), h = t.hz ? r : i, g = t.hz ? i : r;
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
var e0 = (e) => e === e ? e : void 0, t0 = class {
	min = NaN;
	max = NaN;
}, n0 = /* @__PURE__ */ new Set(), r0 = se((e) => e.split("\n"));
function i0() {
	for (let e of n0) e.syncRect(!0);
}
hs !== void 0 && (fl("resize", hs, i0), fl("scroll", hs, i0, !0), fl(fi, hs, () => m0.pxRatio = _s));
var a0 = g1(), o0 = p1(), s0 = _1(), c0 = 5;
function l0(e, t, n, r) {
	let i = t.valToPct(e);
	return r + n * (t.dir == -1 ? 1 - i : i);
}
function u0(e, t, n, r) {
	let i = t.valToPct(e);
	return r + n * (t.dir == -1 ? i : 1 - i);
}
function d0(e, t, n, r) {
	return t.ori == "horizontal" ? l0(e, t, n, r) : u0(e, t, n, r);
}
function f0(e, t, n) {
	let r = e == 1 ? q : co, a = t || ((t) => new Date(i(t / e))), o = n || mr;
	return {
		tzDate: a,
		fmtDate: o,
		incrs: r.incrs,
		splits: r.splitsFor(a),
		vals: uo(a, lo(r.stamps, o)),
		seriesVal: po(a, o(fo))
	};
}
var p0 = /* @__PURE__ */ new Map(), m0 = class {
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
		let a = this, d = [[]], p = d, x, S = 0, C = 0, T = 0, E = [], j = -10, M = -10, N = 0, P = 0xffffffff, F = 0;
		function pe(e, t) {
			a.head = N = e, a.count = F = t, a.mask = P;
		}
		pe(0, 0);
		function me(e, t, n = 0, r = F - 1) {
			let i = n, a = r;
			for (; n <= r;) {
				let i = n + r >> 1, a = t[N + i & P];
				if (a < e) n = i + 1;
				else if (a > e) r = i - 1;
				else return i;
			}
			return r < i ? i : n > a ? a : e - t[N + r & P] <= t[N + n & P] - e ? r : n;
		}
		let I = e.pxRatio ?? _s;
		function tt(e) {
			I = a.pxRatio = e ?? _s;
			for (let e of pr) tr(e, I);
			fl(a.width, a.height, !0);
		}
		a.pxRatio = I, a.setPxRatio = tt, a.valToPosH = l0, a.valToPosV = u0;
		let nt = !1;
		a.status = 0;
		let L = a.root = sc(pi);
		e.id !== void 0 && (L.id = e.id), nc(L, e.class), e.title && (sc(gi, L).textContent = e.title);
		let dt = oc("canvas"), ft = a.ctx = dt.getContext("2d") ?? re("no canvas 2d context"), z = ft, nn = sc(_i, L), rn = e.gpu !== !1, an, on = !1;
		function sn() {
			a.redraw(!1);
		}
		rn && function(e) {
			hf.add(e), mf || (mf = !0, _f().catch(O));
		}(sn);
		let cn = new AbortController();
		function ln(e, t, n, r = !0) {
			t.addEventListener(e, n, {
				passive: r,
				signal: cn.signal
			});
		}
		let fn = a.under = sc(ea, nn);
		nn.appendChild(dt);
		let pn = a.over = sc(na, nn), mn = a.theme = le({}, sm), gn = ie(im), nr = oc("i", ra, L);
		nr.style.color = "inherit";
		for (let e of gn) nr.style[am[e]] = im[e];
		let or = getComputedStyle(nr);
		function sr() {
			let e = !1;
			for (let t = 0; t < gn.length; t++) {
				let n = gn[t], r = or[am[n]] || sm[n];
				r !== mn[n] && (mn[n] = r, e = !0);
			}
			e && nt && (uh++, ul ||= !!fo && 0 <= q.left, d1());
		}
		a.syncTheme = sr;
		let { data: cr, ...lr } = e;
		e = ce(lr), cr !== void 0 && (e.data = cr);
		for (let t of e.plugins ?? []) t.opts && (e = t.opts(a, e) || e);
		let ur = e.ms || .001, dr = sf(e.series ?? [], nf, rf), fr = sf(e.axes ?? [], gd, _d, !0), B = a.series = [], pr = a.axes = [], V = a.scales = {}, hr = a.bands = [];
		a.opts = e;
		for (let t of e.bands ?? []) hr.push(mv(t));
		let H = dr[0]?.scale ?? nf.scale, U = dr.some((e) => e.xy !== void 0), gr = {
			axes: l_,
			series: lh
		}, _r = (e.drawOrder || ["axes", "series"]).map((e) => gr[e]);
		function ei(t) {
			if (V[t] !== void 0) return;
			let n = e.scales?.[t] ?? {}, r = n.from;
			r !== void 0 && ei(r);
			let i = le({}, r === void 0 ? t == H ? af : of : V[r], n), o = i.range;
			if (r === void 0) {
				let e = i.time;
				if (t !== H || U && !e) {
					if (Array.isArray(o) && (o[0] === void 0 || o[1] === void 0)) {
						let e = o[0], t = o[1];
						o = {
							min: e === void 0 ? et : {
								mode: "always",
								hard: e,
								soft: e
							},
							max: t === void 0 ? et : {
								mode: "always",
								hard: t,
								soft: t
							}
						};
					}
					typeof o == "object" && !Array.isArray(o) && (o = function(e) {
						return (t, n) => at(n) ? it(n, e, !1) : ne;
					}(o));
				}
				o ||= e ? ot : i.distr == "log" ? ct : i.distr == "asinh" ? lt : t == H && !U ? ot : st;
			}
			let s = {
				...i,
				key: t,
				range: D(o),
				auto: D(r === void 0 && Array.isArray(o) ? !1 : i.auto),
				clamp: D(i.clamp || ut),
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
			}(s), V[t] = s;
		}
		ei("x"), ei("y");
		for (let e of dr) ei(e.scale);
		for (let e of fr) ei(e.scale);
		for (let t in e.scales) ei(t);
		let W = V[H], ti = W.distr, di = !U && W.time && ti == "linear" && W.smooth !== !1 ? new ls() : void 0, ta = +(e.pxAlign ?? 1), ha = +(e.pxAlign ?? (di !== void 0 && W.span !== void 0 ? 0 : 1)), ga = e1(ta), _a = e1(ha), eo = W.ori == "horizontal" ? l0 : u0, to = W.ori == "horizontal" ? u0 : l0;
		nc(L, W.ori == "horizontal" ? mi : hi);
		let G = {}, no = {};
		for (let e in V) {
			let t = V[e];
			if (t.min === void 0 && t.max === void 0) continue;
			let n = G[e] = no[e] = new t0();
			n.min = t.min ?? NaN, n.max = t.max ?? NaN, t.min = t.max = void 0;
		}
		let ro = e.tzDate || e.fmtDate ? f0(ur, e.tzDate, e.fmtDate) : ((r = p0.get(ur)) === void 0 && p0.set(ur, r = f0(ur, void 0, void 0)), r), io = [], oo = le({}, id, e.legend), so = le({}, sd, e.cursor), K = a.legend = {
			...oo,
			idxs: io,
			markers: {
				...oo.markers,
				width: D(oo.markers.width),
				dash: D(oo.markers.dash),
				stroke: D(oo.markers.stroke),
				fill: D(oo.markers.fill)
			}
		}, q = a.cursor = {
			...so,
			idxs: io,
			dataIdx: so.dataIdx ?? function(e, t, n, r) {
				let i = B[t].xy;
				if (i !== void 0) return eu(t, i);
				if (t == 0 || n === void 0 || r === void 0) return n;
				let { skip: a, prox: o, bias: s } = q.hover, c = o(e, t, n, r) ?? 1e400, l = 0 <= c && c < 1e400, u = p[t], d = B[t].gapValue;
				if (!a.has(tu(u[N + n & P], d))) return l && c < R(_l(n)) ? void 0 : n;
				let f = -1, h = -1;
				if (s == 0 || s == -1) for (let e = n - 1; Z <= e && f < 0; e--) a.has(tu(u[N + e & P], d)) || (f = e);
				if (s == 0 || s == 1) for (let e = n + 1; e <= Q && h < 0; e++) a.has(tu(u[N + e & P], d)) || (h = e);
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
		}, co = K.show, fo = q.show, mo = K.markers, es = oc("table", la), ts = oc("tbody", void 0, es), ns = [], rs = [], is = K.live ? K.columns : void 0, os = is !== void 0, ss = is?.length ?? +K.live;
		if (co) {
			if (L.appendChild(es), K.mount(a, es), os) {
				let e = oc("tr", void 0, oc("thead", void 0, es, ts));
				oc("th", void 0, e);
				for (let t of is) oc("th", pa, e).textContent = t;
			} else nc(es, ua), K.live && nc(es, "u-live");
		}
		let cs = 0, ds = 0, J = 0, Y = 0, fs = 0, gs = 0, ec = 0, tc = 0, cc = 0, lc = 0, uc = 0, dc = 0, fc = 0, pc = 0;
		a.bbox = {
			left: 0,
			top: 0,
			width: 0,
			height: 0
		};
		let mc = !1, hc = !1, sl = !1, ul = !1, dl = !1;
		function fl(e, t, n) {
			(n || e != a.width || t != a.height) && pl(e, t), u_(!1), sl = !0, hc = !0, d1();
		}
		function pl(e, t) {
			a.width = cs = J = e, a.height = ds = Y = t, fs = gs = 0, function() {
				_u[0] = _u[1] = _u[2] = _u[3] = !1;
				for (let e = 0; e < pr.length; e++) {
					let t = pr[e];
					if (!t.show || !t._show) continue;
					let n = t._side, r = t._size + (t.label === void 0 ? 0 : t.labelSize);
					r <= 0 || (_u[n] = !0, n & 1 ? (J -= r, n == 3 && (fs += r)) : (Y -= r, n == 0 && (gs += r)));
				}
				J -= nd[1] + nd[3], fs += nd[3], Y -= nd[2] + nd[0], gs += nd[0];
			}(), function() {
				hl[0] = gs, hl[1] = fs + J, hl[2] = gs + Y, hl[3] = fs;
				for (let e = 0; e < pr.length; e++) {
					let t = pr[e];
					t.show && t._show && (t._pos = gl(t._side, t._size), t.label !== void 0 && (t._lpos = gl(t._side, t.labelSize)));
				}
			}();
			let n = a.bbox;
			rg.clear(), uc = n.left = w(fs * I, .5), dc = n.top = w(gs * I, .5), fc = n.width = w(J * I, .5), pc = n.height = w(Y * I, .5);
		}
		a.setSize = function({ width: e, height: t }) {
			fl(e, t);
		};
		let hl = [
			0,
			0,
			0,
			0
		];
		function gl(e, t) {
			let n = hl[e];
			return hl[e] += e + 1 & 2 ? t : -t, n;
		}
		function _l(e) {
			return q.left - eo(p[0][N + e & P], W, W.ori == "horizontal" ? J : Y, 0);
		}
		function eu(e, t) {
			let { x: n, y: r, size: i } = t, o = B[e], s = V[o.scale], c = W.ori == "horizontal", l = c ? J : Y, d = c ? Y : J, f = c ? q.left : q.top, p = c ? q.top : q.left, h = q.hover.prox(a, e, 0, 0) ?? c0, g = m, _;
			for (let e = 0; e < n.length; e++) {
				let t = (i === void 0 ? o.points.size : i[e]) / 2, a = eo(n[e], W, l, 0) - f, c = to(r[e], s, d, 0) - p, m = u(a * a + c * c) - t;
				m <= 0 ? t < g && (g = t, _ = e) : g == 1e400 && m <= h && (h = m, _ = e);
			}
			return _;
		}
		function tu(e, t) {
			return e === t ? null : e;
		}
		let nu = (e) => q.event = e, ru = q.points, iu = q.focus, au = 0 <= iu.prox, fu = au && ru.one, pu = [], mu = [], hu = [];
		function gu(e, t) {
			let n = t == 0 ? void 0 : e.xy;
			t > 0 && n !== void 0 != U && re("uPlot: either every series of a chart has its own xy columns or none does.");
			let r = !U && V[e.scale].time, i = e.value, o = e.width ?? 1, s = +(e.pxAlign ?? ha), l = D(e.stroke || void 0), u = function(e) {
				return v(3 + (e || 1) * 2, 3);
			}(c(1, o)), d = le({
				size: u,
				width: c(1, u * .2),
				stroke: l,
				space: u * 2,
				paths: o0
			}, e.points), f = t == 0, p = {
				...e,
				xy: n,
				_xRange: new t0(),
				value: typeof i == "function" ? i : r ? ae(i) ? po(ro.tzDate, ro.fmtDate(i)) : ro.seriesVal : ad,
				label: e.label || (r ? "Time" : "Value"),
				width: o,
				paths: e.paths || (n === void 0 ? a0 : s0) || ee,
				fillTo: D(e.fillTo || m_),
				pxAlign: s,
				pxRound: e1(s),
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
			if (B.splice(t, 0, p), uh++, co && function(e, t) {
				let n = [];
				if (rs.splice(t, 0, n), K.values.splice(t, 0, Array(is?.length ?? 1).fill(void 0)), t == 0 && (os || !K.live || U)) {
					ns.splice(t, 0, void 0);
					return;
				}
				let r = oc("tr", da, ts, ts.childNodes[t]);
				ns.splice(t, 0, r), nc(r, e.class), e.show || nc(r, aa);
				let i = oc("th", void 0, r);
				if (mo.show) {
					let e = sc(fa, i);
					if (0 < t) {
						let n = mo.width(a, t);
						n && (e.style.border = `${n}px ${mo.dash(a, t)} ${mo.stroke(a, t)}`), e.style.background = mo.fill(a, t);
					}
				}
				let o = sc(pa, i);
				ac(e.label) ? o.appendChild(e.label) : o.textContent = e.label, 0 < t && !mo.show && (o.style.color = 0 < e.width ? mo.stroke(a, t) : mo.fill(a, t));
				for (let e = 0; e < ss; e++) n.push({
					node: oc("td", ma, r).appendChild(r.ownerDocument.createTextNode("--")),
					shown: "--"
				});
			}(p, t), fo) {
				let e = (fu ? t == 0 : 0 < t) ? function(e, t) {
					let n = ru.show(a, t);
					if (ac(n)) return nc(n, ca), nc(n, e.class), gc(n, -10, -10, J, Y), pn.insertBefore(n, pu[t] ?? null), n;
				}(p, t) : void 0;
				io.splice(t, 0, void 0), pu.splice(t, 0, e), mu.splice(t, 0, 0), hu.splice(t, 0, 0);
			}
			l3("addSeries", t);
		}
		a.addSeries = function(e, t = B.length) {
			let n = cf(e, t, nf, rf);
			ei(n.scale), ny(void 0), gu(n, t);
		}, a.delSeries = function(e) {
			ny(void 0), B.splice(e, 1), uh++, co && (K.values.splice(e, 1), rs.splice(e, 1), ns.splice(e, 1)[0]?.remove()), fo && (io.splice(e, 1), pu.splice(e, 1)[0]?.remove(), mu.splice(e, 1), hu.splice(e, 1)), l3("delSeries", e);
		};
		let _u = [
			!1,
			!1,
			!1,
			!1
		];
		function ed(e, t) {
			let n = rr[e.side], r = V[e.scale] === void 0 ? n & 1 ? B[1].scale : H : e.scale, i = V[r], o = i.time;
			if (Array.isArray(e.incrs)) for (let t of e.incrs) y.has(t) || y.set(t, b(t));
			let s = {
				...e,
				scale: r,
				size: D(e.size),
				space: D(e.space),
				rotate: D(e.rotate),
				incrs: D(e.incrs || (i.distr == "ordinal" ? mt : o ? ro.incrs : ht)),
				splits: D(e.splits || (o && i.distr == "linear" ? ro.splits : i.distr == "log" ? en : i.distr == "asinh" ? tn : _t)),
				values: function(e, t) {
					return typeof e == "function" ? e : e === void 0 ? _n(t ? ro.vals : hn) : ae(e) ? _n(function(e, t) {
						let n = mr(t), r = se((t) => n(e(t)), ao);
						return (e, t, n, i, a, o) => {
							for (let e = 0; e < t.length; e++) {
								let n = t[e];
								o[e] = n === void 0 ? void 0 : r(n);
							}
							return o.length = t.length, o;
						};
					}(ro.tzDate, e)) : ((e) => Array.isArray(e[0]))(e) ? _n(uo(ro.tzDate, lo(e, ro.fmtDate))) : () => e;
				}(e.values, o),
				filter: D(e.filter || ((i.distr == "log" || i.distr == "asinh") && i.log == 10 ? un : i.distr == "log" && i.log == 2 ? dn : A)),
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
				_font: er(e.font, I),
				_labelFont: er(e.labelFont, I),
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
			pr.push(s), s._size = s.show ? s.size(a, void 0, t, 0) : 0, 0 < s._size && (_u[n] = !0, s._el = sc(ia, nn));
		}
		let td = a.padding = (e.padding ?? [
			void 0,
			void 0,
			void 0,
			void 0
		]).map((e) => e === void 0 ? ar : D(e)), nd = a._padding = [
			0,
			0,
			0,
			0
		], Z = 0, Q = -1, rd = dr[0].idxs, $ = te, od = te, cd;
		function ld(e) {
			return B[e].xy?.x ?? $;
		}
		function ud(e) {
			return B[e].xy?.y ?? p[e];
		}
		let dd = !1, fd = "auto";
		function pd(e) {
			a.follow = fd = e;
		}
		let md = !1;
		function hd(e, t) {
			let n = W.span;
			if (e === void 0 && t === void 0 || F == 0 && n !== void 0) return "auto";
			if (F == 0 || t === void 0) return "tail";
			let r = $[N + F - 1 & P], i = di !== void 0 && di.on ? di.lag : 0;
			if (e === void 0 || !(t >= r - i - (t - e) * .05)) return "none";
			if (n === void 0) return "tail";
			let a = r - $[N & P], o = 0 < a && a < n ? a : n, s = o - (t - e), c = o < n ? 2 * i : 0;
			return -o * 1e-6 <= s && s <= c + o * 1e-6 ? "auto" : "tail";
		}
		function ef() {
			if (!(ti != "ordinal" || U)) {
				(cd === void 0 || cd.length != od.length) && (cd = new Int32Array(od.length));
				for (let e = 0; e < F; e++) cd[N + e & P] = e;
				p[0] = $ = cd;
			}
		}
		let tf = !1, lf = !1;
		function uf(e, t) {
			let n = U ? void 0 : t?.ring;
			d = U || e === void 0 || e.length == 0 ? [[]] : e, od = $ = d[0];
			let r = od.length;
			n !== void 0 && r !== n.capacity && re("uPlot.setData: the columns are not those of `ring`."), P = n === void 0 ? 0xffffffff : r - 1, U ? df() : pe(n?.head ?? 0, n?.count ?? r), p = ti == "ordinal" ? d.slice() : d, a.data = d, a._data = p, n !== void 0 && function(e) {
				if (e !== x || e.revision !== S || d.length !== E.length) return !1;
				for (let e = 0; e < d.length; e++) if (d[e] !== E[e]) return !1;
				let t = e.appended - C, n = e.prepended - T;
				return t + n > c(64, F >> 4) ? !1 : (lp(c(0, F - t), F), lp(0, s(n, F)), !0);
			}(n) || cp(), function(e) {
				if (x = e, e !== void 0) {
					S = e.revision, C = e.appended, T = e.prepended, E.length = d.length;
					for (let e = 0; e < d.length; e++) E[e] !== d[e] && (E[e] = d[e], cu(d[e]));
				}
			}(n), t?.fit !== !1 && pd("auto"), tf = !0, f1();
		}
		a.setData = uf;
		function df() {
			let e = 0;
			for (let t = 1; t < B.length; t++) e += B[t].xy?.x.length ?? 0;
			pe(0, e);
		}
		let ff = 0, gf = 0, ep = !0;
		function tp(e) {
			return e.on && W.span !== void 0 && (fd == "tail" || fd == "auto" && W.auto(a, !0));
		}
		function np(e, t, n) {
			if (fd == "tail") return t - n;
			let r = W.span ?? 0, i = $[N & P], a = e.newest - i - e.lag;
			return P <= F && a < r ? t - a : c(i, t - r);
		}
		let rp = 0, ip = 0;
		function ap() {
			dd = fd == "auto", ov(H, rp, di?.shown);
		}
		function op(e) {
			let t = di;
			if (t === void 0 || r1 || !p_ && L.isConnected) return !1;
			let n = t.stale(e);
			if (fd == "none") return !n;
			let r = W.min, i = W.max;
			if (!tp(t) || r === void 0 || i === void 0) return !1;
			i !== t.shown && (t.start(i, e), t.shown = i);
			let a = n ? c(i, t.newest) : t.advance(e), o = n || t.newest <= a, s = np(t, a, i - r), l = W.ori == "horizontal" ? J : Y, u = 1e3 / (typeof W.smooth == "number" ? W.smooth : 30), d = e - ip >= u - 4 && !t.expects(e, u / 2);
			return i < a && s < a && (o || d && (a - s) * .25 <= (a - i) * l) && (ip = e, rp = s, t.shown = a, function(e, t) {
				if (!ev || d_ || f_ || W.layer === !1 || !(t <= rv) || R(t - e - nv) > 1e-4 * nv) return !1;
				W.min = W._min = e, W.max = W._max = t, Z = me(e, $), Q = me(t, $), 1 < Q - Z && ($[Z + N & P] < e && Z++, t < $[Q + N & P] && Q--);
				for (let e = 0; e < B.length; e++) B[e].idxs[0] = Z, B[e].idxs[1] = Q;
				let n = (t - tv) / nv * J;
				return g0?.slide(n), _0?.slide(n), l3("setScale", H), fo && 0 <= q.left && (dy(!1, !0), K.show && K.live && ay()), !0;
			}(s, a) || p1(ap)), o && (t.shown = NaN), !o;
		}
		function sp() {
			di !== void 0 && (function(e) {
				us.delete(e) && us.size == 0 && ps();
			}(op), di.shown = NaN);
		}
		function cp() {
			ep = !0;
			for (let e = 0; e < d.length; e++) {
				let t = d[e];
				t !== void 0 && (su(t), t_(t));
			}
		}
		function lp(e, t) {
			if (t <= e) return;
			let n = N + e & P, r = N + t - 1 & P;
			for (let e = 0; e < d.length; e++) n <= r ? lu(d[e], n, r) : (lu(d[e], n, P), lu(d[e], 0, r));
		}
		function up() {
			dd = !0;
			let e, t;
			if (!U) {
				if (0 < F) {
					Z = rd[0] = 0, Q = rd[1] = F - 1, e = $[N & P], t = $[N + Q & P];
					let n = W.span;
					n !== void 0 && (e < t - n || e == t) && (e = t - n), e == t && (ti == "log" ? [e, t] = he(e, e, W.log, !1) : ti == "asinh" ? [e, t] = ge(e, e, W.log, !1) : W.time ? t = e + i(86400 / ur) : [e, t] = rt(e, t, _e, !0));
				} else Z = rd[0] = 0, Q = rd[1] = -1;
			}
			ov(H, e, t);
		}
		let dp, fp, pp, mp, hp, gp, tm, rm, om, cm = 1;
		function lm() {
			dp = fp = pp = hp = gp = tm = rm = om = mp = void 0, cm = 1;
		}
		function um(e, t, n, r, i, a) {
			let o = e ?? "#0000", s = n ?? te, c = r ?? "butt", l = i ?? "#0000", u = a ?? "round", d = t ?? 1;
			o != dp && (z.strokeStyle = dp = o), l != fp && (z.fillStyle = fp = l), d != pp && (z.lineWidth = pp = d), u != hp && (z.lineJoin = hp = u), c != gp && (z.lineCap = gp = c), s != mp && z.setLineDash(mp = s);
		}
		function dm(e, t, n, r) {
			t != fp && (z.fillStyle = fp = t), e != tm && (z.font = tm = e), n != rm && (z.textAlign = rm = n), r != om && (z.textBaseline = om = r);
		}
		let fm = new t0(), pm = {};
		function gm(e, t, n, r, i, o = 0, l = ho) {
			if (i.length != 0 && e.auto(a, dd) && n.min !== n.min) {
				if (r.min !== r.min || r.max !== r.max) {
					let t = di !== void 0 && di.on && fd != "none" && Z <= Q, n = U ? 0 : t ? c(0, Z - 1) : Z, a = U ? i.length - 1 : t ? F - 1 : Q, s = a - n + 1, u = !U && o == 0 && e.distr != "log" && s > 1024 ? uu(i, s, s >= (W.ori == "horizontal" ? cs : ds) * I * 256, l) : void 0;
					if (u !== void 0) du(u, i, N, P, n, a), r.min = X[0], r.max = X[1];
					else {
						let t = o == 0 ? as(i, l, N, P, n, a) : i;
						o == 0 ? fe(t, n, a, o, e.distr == "log", N, P) : fe(t, n, a, o, e.distr == "log", N, P, l.gapValue), r.min = de[0], r.max = de[1];
					}
				}
				t.min = s(t.min, r.min), t.max = c(t.max, r.max);
			}
		}
		function _m(e) {
			return e.min === void 0 || G[H] !== void 0 && !e._pin && !(md && e.hold) && e.auto(a, dd);
		}
		let eh = [], nh = 0;
		function rh(e) {
			let t = eh.indexOf(e);
			return 0 <= t && t < nh;
		}
		function ah(e, t) {
			return e.distr == "log" ? f(t) : e.distr == "asinh" ? g(t, e.asinh) : e.distr == "custom" ? e.fwd(t) : t;
		}
		function oh(e, t) {
			if (function(e, t) {
				if (!tg(e._paintAt, e._paintX)) return;
				let n = e.points;
				fh = !1, e._stroke = e.stroke(a, t), e._fill = e.fill(a, t), n._stroke = n.stroke === e.stroke ? e._stroke : n.stroke(a, t), n._fill = n.fill(a, t), e._paintAt = uh, e._paintX = fh ? dh : -1;
			}(e, t), e._paths !== void 0) return;
			let n, r;
			if (e.xy !== void 0) n = 0, r = e.xy.x.length - 1;
			else {
				let i = p[t], a = e.gapValue;
				for (n = _(Z - 1, 0, F - 1), r = _(Q + 1, 0, F - 1); !ue(i[n + N & P], a) && 0 < n;) n--;
				for (; !ue(i[r + N & P], a) && r < F - 1;) r++;
			}
			e._paths = e.paths(a, t, n, r) ?? !1, e.points._paths = void 0;
		}
		function sh(e, t) {
			let n = e.points;
			if (n._paths === void 0) {
				let r = e._paths ? e._paths.gaps : void 0, i = n.show(a, t, Z, Q, r), o = n.filter(a, t, i, r);
				n._paths = i || o ? n.paths(a, t, Z, Q, o) ?? !1 : !1;
			}
		}
		function ch(e, t) {
			sh(e, t);
			let n = e.points;
			n._paths && function(e, t) {
				let n = v(e.width * I, 3), r = e._fill ?? (0 < n ? mn.bg : e._stroke);
				ig(e.pxAlign, n, 1), cg(e._stroke, n, e.dash, e.cap, r, t.stroke, t.fill, t.flags ?? 0, t.clip), ig(e.pxAlign, n, -1);
			}(n, n._paths);
		}
		function lh() {
			if (F <= 0) return;
			(uc != ph || dc != mh || fc != hh || pc != gh || I != _h) && (ph = uc, mh = dc, hh = fc, gh = pc, _h = I, uh++);
			let e = !1;
			for (let t = 1; t < B.length && !e; t++) e = !!B[t]._focus;
			(e &&= cm != iu.alpha) && (z.globalAlpha = cm = iu.alpha);
			for (let e = 1; e < B.length; e++) B[e].show && oh(B[e], e);
			(function() {
				if (!rn || pf === void 0 || ev || cm != 1 || hr.length > 0 || a3.draw?.length || a3.drawSeries?.length || _r[_r.length - 1] !== lh || dt.parentNode !== nn || !L.isConnected) return !1;
				let e = !1, t = 0;
				for (let n = 1; n < B.length; n++) {
					let r = B[n];
					if (!r.show) continue;
					let i = r._paths;
					if (i) {
						if (!(i instanceof eg) || i.vertices() === void 0 || r.alpha != 1 || e && r._fill) return !1;
						if (r._stroke && 0 < r.width) {
							if (r.dash?.length || !ag(r._stroke) || !String(z.strokeStyle).startsWith("#") || i.clip !== void 0 && (i.gaps?.length ?? 0) > 32) return !1;
							e = !0, t += i.pointsLength / 2 * r.width * I;
						}
					}
					if (sh(r, n), r.points._paths) return !1;
				}
				return t < 4e3 ? !1 : e;
			})() && (on = (an ??= new em(dt)).open(dt.width, dt.height));
			for (let e = 1; e < B.length; e++) {
				let t = B[e];
				if (!t.show) continue;
				let n = cm;
				cm != t.alpha && (z.globalAlpha = cm = t.alpha), t._paths && og(e, t, t._paths), ch(t, e), cm != n && (z.globalAlpha = cm = n), l3("drawSeries", e);
			}
			e && (z.globalAlpha = cm = 1);
		}
		let uh = 0, dh = 0, fh = !1, ph = 0, mh = 0, hh = 0, gh = 0, _h = 0;
		function tg(e, t) {
			return e != uh || t >= 0 && t != dh;
		}
		function ng(e, t, n) {
			return (n !== e._high || tg(e._paintAt, e._paintX)) && (fh = !1, e._fill = e.fill(a, t, n), e._high = n, e._paintAt = uh, e._paintX = fh ? dh : -1), e._fill;
		}
		let rg = /* @__PURE__ */ new Map();
		function ig(e, t, n) {
			if (e != 1) return;
			let r = t % 2;
			r == 1 ? n == 1 ? z.translate(.5, .5) : z.translate(-.5, -.5) : r != 0 && z.translate(n * r / 2, n * r / 2);
		}
		function ag(e) {
			if (!e) return !1;
			e != dp && (z.strokeStyle = dp = e);
			let t = z.strokeStyle;
			return typeof t == "string" && !t.startsWith("rgba") && !t.includes("/");
		}
		function og(e, t, n) {
			var r;
			if (n.image !== void 0) {
				let { source: e, left: t, top: r, width: i, height: a } = n.image;
				z.imageSmoothingEnabled = !1, z.drawImage(e, t, r, i, a), z.imageSmoothingEnabled = !0;
				return;
			}
			let i = n._stroke === void 0 ? t._stroke : n._stroke, o = n._fill === void 0 ? t._fill : n._fill, l = v((n._width ?? t.width) * I, 3), u, d;
			if (n instanceof eg) {
				if (d = o || h_(a, e) !== void 0 ? n.fill : void 0, on && an !== void 0) n.direct(!1), function(e, t, n, r, i) {
					var a, o;
					let l = n.vertices();
					if (l === void 0 || !r || !(0 < i) || !ag(r)) return;
					let u = t.pxAlign == 1 ? i % 2 : 0, d = u == 1 ? .5 : u / 2, f = e.line(l, n.pointsLength, (a = String(z.strokeStyle), (o = _p.get(a)) === void 0 && _p.set(a, o = Float32Array.of(parseInt(a.slice(1, 3), 16) / 255, parseInt(a.slice(3, 5), 16) / 255, parseInt(a.slice(5, 7), 16) / 255)), o), i, d), p = W.ori == "horizontal", m = i / 2 - d, h = uc - m, g = dc - m, _ = h + fc + i, v = g + pc + i, y = p ? _ : v, b = n.clip === void 0 ? void 0 : n.gaps, x = p ? h : g;
					for (let t = 0; b !== void 0 && t < b.length; t++) {
						let n = b[t];
						if (n[1] <= n[0]) continue;
						let r = s(n[0] + d, y);
						p ? e.clip(f, x, g, r, v) : e.clip(f, h, x, _, r), x = c(x, n[1] + d);
					}
					p ? e.clip(f, x, g, y, v) : e.clip(f, h, x, _, y);
				}(an, t, n, i, l), u = void 0;
				else {
					let e = ih(t, I) && cm == 1 && ag(i);
					u = n.direct(e) ? n : e ? n.chunks : n.stroke;
				}
			} else u = n.chunks !== void 0 && cm == 1 && ag(i) ? n.chunks : n.stroke, d = n.fill;
			ig(t.pxAlign, l, 1), function(e, t, n, r, i, a, o, s, c, l, u) {
				let d = !1;
				for (let f = 0; c != 0 && f < hr.length; f++) {
					let p = hr[f];
					if (p.series[0] != e) continue;
					let m = B[p.series[1]], h = m?._paths;
					if (!h) continue;
					let g = h.band;
					Array.isArray(g) && (g = p.dir == 1 ? g[0] : g[1]);
					let _ = ud(p.series[1]);
					m.show && g && sg(_, Z, Q, m.gapValue) && (cg(t, n, r, i, ng(p, f, a) || a, o, s, c, l, u, h.clip, g), d = !0);
				}
				d || cg(t, n, r, i, a, o, s, c, l, u);
			}(e, i, l, t.dash, t.cap, o, u, d, n.flags ?? 0, ((r = rg.get(l)) === void 0 && ((r = new Path2D()).rect(uc - l / 2, dc - l / 2, fc + l, pc + l), rg.set(l, r)), r), n.clip), ig(t.pxAlign, l, -1);
		}
		function sg(e, t, n, r) {
			for (let i = t; i <= n; i++) {
				let t = e[N + i & P];
				if (t != null && t === t && t !== r) return !0;
			}
			return !1;
		}
		function cg(e, t, n, r, i, a, o, s, c, l, u, d) {
			um(e, t, n, r, i), (c || l || d) && (z.save(), c && z.clip(c), l && z.clip(l)), d ? (s & 3) == 3 ? (z.clip(d), u && z.clip(u), hg(i, o), mg(e, a, t)) : s & 2 ? (hg(i, o), z.clip(d), mg(e, a, t)) : s & 1 && (z.save(), z.clip(d), u && z.clip(u), hg(i, o), z.restore(), mg(e, a, t)) : (hg(i, o), mg(e, a, t)), (c || l || d) && z.restore();
		}
		function lg(e, t) {
			z.strokeStyle = t, dp = void 0, Array.isArray(e) ? e.forEach(dg) : z.stroke(e);
		}
		function ug(e, t) {
			z.fillStyle = t, fp = void 0, Array.isArray(e) ? e.forEach(pg) : z.fill(e);
		}
		function dg(e) {
			z.stroke(e);
		}
		function pg(e) {
			z.fill(e);
		}
		function mg(e, t, n) {
			0 < n && t !== void 0 && (t instanceof Map ? t.forEach(lg) : e && (t instanceof eg ? t.trace(z) : Array.isArray(t) ? t.forEach(dg) : z.stroke(t)));
		}
		function hg(e, t) {
			t !== void 0 && (t instanceof Map ? t.forEach(ug) : e && (Array.isArray(t) ? t.forEach(pg) : z.fill(t)));
		}
		function gg(e, t, n, r) {
			let i = pr[e], o = i._found ??= [0, 0];
			if (r <= 0) o[0] = o[1] = 0;
			else {
				let s = i._space = i.space(a, e, t, n, r);
				gt(t, n, i._incrs = i.incrs(a, e, t, n, r, s), r, s, o);
			}
			return o;
		}
		function _g(e, t, n, r, i, a, o, s, c, l) {
			ig(l, a, 1), um(o, a, s, c, o), z.beginPath();
			for (let a = 0; a < e.length; a++) t[a] !== void 0 && (n == 0 ? (z.moveTo(e[a], r), z.lineTo(e[a], i)) : (z.moveTo(r, e[a]), z.lineTo(i, e[a])));
			z.stroke(), ig(l, a, -1);
		}
		function e_(e) {
			let t = !0;
			for (let n = 0; n < pr.length; n++) {
				let r = pr[n];
				if (!r.show) continue;
				let i = V[r.scale];
				i.min !== void 0 != r._show && (r._show = i.min !== void 0, t = !1, u_(!1));
				let s = i.min, c = i.max;
				if (s === void 0 || c === void 0) continue;
				let l = r._side, u = gg(n, s, c, l & 1 ? Y : J), d = u[1];
				if (d == 0) continue;
				let f = r._splits = r.splits(a, n, s, c, u[0], d, i.distr == "ordinal", r._splitBuf), p = f, m = u[0];
				if (i.distr == "ordinal") {
					p = r._tickVals, p.length = f.length;
					for (let e = 0; e < f.length; e++) p[e] = od[f[e] < F ? N + f[e] & P : od.length];
					m = od[f[1] + N & P] - od[f[0] + N & P];
				}
				r._tickVals = p, r._incr = m;
				let h = r._values = r.values(a, r.filter(a, p, n, d, m, r._filtered), n, d, m, r._fmtBuf);
				a_(h, r._split, r._lines), r._rotate = l == 2 ? r.rotate(a, h, n, d) : 0;
				let g = r._size;
				r._size = o(r.size(a, h, n, e)), g !== void 0 && r._size != g && (t = !1);
			}
			return t;
		}
		function n_(e) {
			let t = !0;
			for (let n = 0; n < 4; n++) {
				let r = td[n](a, ir[n], _u, e);
				r != nd[n] && (t = !1), nd[n] = r;
			}
			return t;
		}
		let r_ = [0], i_ = [1];
		function a_(e, t, n) {
			t.length = n.length = e.length;
			for (let r = 0; r < e.length; r++) {
				let i = e[r];
				i !== t[r] && (t[r] = i, n[r] = i === void 0 ? void 0 : r0("" + i));
			}
		}
		function o_(e, t, n, r) {
			r ? (z.save(), z.translate(t, n), z.rotate(r), z.fillText(e, 0, 0), z.restore()) : z.fillText(e, t, n);
		}
		function s_(e, t, n, r) {
			let o = e._side, s = i((e._lpos + e.labelGap * (o + 1 & 2 ? 1 : -1)) * I), c = typeof t == "function" ? t(a, n, e._found[0], e._found[1]) : t;
			dm(e._labelFont[0], r, "center", o == 2 ? "top" : ii), o & 1 ? (z.save(), z.translate(s, i(dc + pc / 2)), z.rotate((o == 3 ? -pt : pt) / 2), z.fillText(c, 0, 0), z.restore()) : z.fillText(c, i(uc + fc / 2), s);
		}
		let c_ = 0;
		function l_() {
			for (let e = 0; e < pr.length; e++) {
				let t = pr[e];
				if (!t.show || !t._show) continue;
				let n = t._side, r = n & 1, o = n + 1 & 2 ? 1 : -1, s = t.stroke(a, e), c = t._found[1], l = t.label, u = t.scale == H, d = c_ == 0 || c_ == 1, f = c_ == 0 || c_ == (u ? 3 : 1), p = c_ == 0 || c_ == (u ? 2 : 1);
				if (d && l !== void 0 && s_(t, l, e, s), c == 0) continue;
				let { ticks: m, grid: h, border: g } = t, _ = m.show ? m.size : 0, y = i(_ * I), b = i((t.alignTo == "outside" ? t._size - _ - t.gap : t.gap) * I), x = ga(t._pos * I), S = x + (y + b) * o, C = t._rotate == 0 ? 0 : t._rotate * -pt / 180, w = t.align == "left" ? ai : t.align == "right" ? oi : 0 < C ? ai : C < 0 ? oi : r == 0 ? "center" : n == 3 ? oi : ai;
				dm(t._font[0], s, w, C || r == 1 ? "middle" : n == 2 ? "top" : ii);
				let T = t._splits, E = t._canOffs;
				E.length = T.length;
				let D = u ? ha : ta, O = u ? _a : ga, k = V[t.scale], ee = r == 0 ? fc : pc, j = r == 0 ? uc : dc;
				if (k.distr == "linear") {
					let e = k.dir == -1 == (k.ori == "horizontal"), t = k._min, n = k._max - t;
					for (let r = 0; r < T.length; r++) {
						let a = (T[r] - t) / n, o = j + ee * (e ? 1 - a : a);
						E[r] = O === i ? i(o) : O(o);
					}
				} else for (let e = 0; e < T.length; e++) E[e] = O(d0(T[e], k, ee, j));
				let te = t._lines, ne = t._font[1] * t.lineGap;
				for (let e = 0; f && e < te.length; e++) {
					let t = te[e];
					if (t === void 0) continue;
					let n = r == 0 ? E[e] : S, i = r == 0 ? S : E[e];
					for (let e = 0; e < t.length; e++) o_(t[e], n, i + e * ne, C);
				}
				let re = t._tickVals, ie = t._incr;
				if (f && m.show && _g(E, m.filter === A ? re : m.filter(a, re, e, c, ie, t._filtered), r, x, x + y * o, v(m.width * I, 3), m.stroke(a, e), m.dash, m.cap, D), p && h.show) {
					let n = r == 0 ? dc : uc;
					_g(E, h.filter === A ? re : h.filter(a, re, e, c, ie, t._filtered), r, n, n + (r == 0 ? pc : fc), v(h.width * I, 3), h.stroke(a, e), h.dash, h.cap, D);
				}
				if (!d || !g.show) continue;
				let ae = r == 1 ? dc : uc;
				r_[0] = x, _g(r_, i_, 1 - r, ae, ae + (r == 1 ? pc : fc), v(g.width * I, 3), g.stroke(a, e), g.dash, g.cap, ta);
			}
			c_ == 0 && l3("drawAxes");
		}
		function u_(e) {
			for (let t = 1; t < B.length; t++) {
				let n = B[t];
				n._paths = void 0, e && (n.min = n.max = NaN, n._xRange.min = n._xRange.max = NaN);
			}
		}
		let d_ = !1, f_ = !1, p_ = !0, g_ = !1, __ = !1, t1 = !1, n1 = !1, r1 = !1, i1 = !1, a1 = [], o1 = [];
		function s1() {
			i1 = !1;
			for (let e = 0; e < a1.length; e++) u3(a1[e], o1[2 * e], o1[2 * e + 1]);
			a1.length = o1.length = 0;
		}
		function c1() {
			if (d_) {
				try {
					h1();
				} finally {
					d_ = !1;
				}
				l1();
			}
		}
		function l1() {
			r1 || (mc ? d1() : (tf || sl || hc) && requestAnimationFrame(d1));
		}
		let u1 = !1;
		function d1() {
			u1 = !0, f1();
		}
		function f1() {
			d_ || (d_ = !0, oe(c1));
		}
		function p1(e, t = !1) {
			d_ = u1 = !0, i1 = t;
			try {
				e(a), h1(!0);
			} finally {
				d_ = !1, i1 && 0 < a1.length ? queueMicrotask(s1) : i1 = !1;
			}
			l1();
		}
		a.batch = p1;
		function m1(e, t, n, r, i) {
			ic(e, ai, t), ic(e, "top", n), ic(e, ni, r), ic(e, ri, i);
		}
		function h1(e = !1) {
			r1 || (ou++, tf && function() {
				tf = !1, uh++;
				let e = function() {
					if (ep || U || fd != "none" || lf || ti == "ordinal" || G[H] !== void 0 || Q < Z) return !1;
					let e = N - ff & P, t = Z - 1 - e, n = Q + 1 - e;
					if (e != 0 && t < 0 || Q >= gf - 1) return !1;
					for (let e = 1; e < B.length; e++) {
						let r = B[e];
						if (!r.show) continue;
						let i = p[e];
						if (0 <= t && !ue(i[N + t & P], r.gapValue) || !ue(i[N + n & P], r.gapValue)) return !1;
					}
					Z -= e, Q -= e;
					for (let e = 0; e < B.length; e++) B[e].idxs[0] = Z, B[e].idxs[1] = Q;
					return !0;
				}();
				ff = N, gf = F, ep = !1, e || (u1 = !0, ef(), u_(!0)), ti == "ordinal" && (sl = !0), l3("setData");
				let t = di === void 0 ? 0 : performance.now();
				di !== void 0 && function(e, t) {
					P != 0xffffffff && 0 < F ? e.sample($[N + F - 1 & P], t, W.span ?? 0) : e.reset();
				}(di, t);
				let n = G[H], r = n ? e0(n.min) : W.min, i = n ? e0(n.max) : W.max;
				if (!(lf || e)) {
					if (di !== void 0 && function(e, t, n, r) {
						if (!tp(e) || t === void 0 || n === void 0) return !1;
						n !== e.shown && e.start(s(e.newest, c(n, e.newest - e.lag)), r);
						let i = e.advance(r), a = np(e, i, n - t);
						return a < i && (dd ||= fd == "auto", ov(H, a, i), e.shown = i, ip = r, (p_ || !L.isConnected) && ms(op), !0);
					}(di, r, i, t)) md = !1;
					else if (!U && fd == "tail" && F > 0 && r !== void 0 && i !== void 0 && r < i) {
						let e = $[N + F - 1 & P];
						md = !1, ov(H, e - (i - r), e);
					} else fd == "auto" && W.auto(a, dd) ? (md = !1, up()) : n === void 0 && ov(H, W.min, W.max);
				}
				ul ||= 0 <= q.left, dl = !0;
			}(), mc && (mc = !1, function() {
				for (let e in V) G[e] === void 0 && _m(V[e]) && (G[e] = fm);
				for (let e in V) {
					let t = V[e].from;
					G[e] === void 0 && t !== void 0 && G[t] !== void 0 && (G[e] = fm);
				}
				G[H] !== void 0 && u_(!0);
				for (let e in G) {
					let t = G[e];
					if (t === void 0) continue;
					let n = V[e], r = pm[e] ??= new t0();
					if (t.min === t.min) r.min = t.min, r.max = t.max;
					else if (e != H || U) {
						if (F == 0 && n.from === void 0) {
							let t = n._range;
							t[0] = t[1] = NaN;
							let i = n.range(a, t, e);
							r.min = i[0] ?? NaN, r.max = i[1] ?? NaN;
						} else r.min = m, r.max = -m;
					} else r.min = n.min ?? NaN, r.max = n.max ?? NaN;
				}
				if (0 < F) {
					for (let e = 0; e < B.length; e++) {
						let t = B[e];
						if (!U) {
							let n = t.scale, r = G[n];
							if (r === void 0) continue;
							let i = pm[n];
							if (e == 0) {
								let e = V[n]._range;
								e[0] = i.min, e[1] = i.max;
								let r = V[n].range(a, e, n), o = r[0], s = r[1];
								i.min = o ?? NaN, i.max = s ?? NaN, i.min === i.min && i.max === i.max && (Z = me(o, $), Q = me(s, $), 1 < Q - Z && ($[Z + N & P] < i.min && Z++, i.max < $[Q + N & P] && Q--)), t.min = $[Z + N & P] ?? NaN, t.max = $[Q + N & P] ?? NaN;
							} else t.show && t.auto && gm(V[n], i, r, t, p[e], t.sorted, t);
							t.idxs[0] = Z, t.idxs[1] = Q;
						} else if (t.xy !== void 0 && t.show && t.auto) {
							let e = G[H], n = G[t.scale];
							e !== void 0 && gm(W, pm[H], e, t._xRange, t.xy.x), n !== void 0 && gm(V[t.scale], pm[t.scale], n, t, t.xy.y);
						}
					}
					for (let e in G) {
						let t = G[e], n = V[e];
						if (t === void 0 || n.from !== void 0 || t.min === t.min) continue;
						let r = pm[e], i = n._range;
						i[0] = r.min == 1e400 ? NaN : r.min, i[1] = r.max == -1e400 ? NaN : r.max;
						let o = n.range(a, i, e);
						r.min = o[0] ?? NaN, r.max = o[1] ?? NaN;
					}
				}
				for (let e in G) {
					let t = V[e];
					if (G[e] === void 0 || t.from === void 0) continue;
					let n = pm[t.from], r = pm[e], i = n === void 0 ? V[t.from].min ?? NaN : n.min;
					if (i !== i) r.min = r.max = NaN;
					else {
						let o = t._range;
						o[0] = i, o[1] = n === void 0 ? V[t.from].max ?? NaN : n.max;
						let s = t.range(a, o, e);
						r.min = s[0] ?? NaN, r.max = s[1] ?? NaN;
					}
				}
				nh = 0;
				for (let e in G) {
					if (G[e] === void 0) continue;
					let t = pm[e], n = V[e], r = e0(t.min), i = e0(t.max);
					(n.min !== r || n.max !== i) && (n.min = r, n.max = i, n._min = r === void 0 ? NaN : ah(n, r), n._max = i === void 0 ? NaN : ah(n, i), eh[nh++] = e);
				}
				for (let e = 0; e < nh; e++) eh[e] == H ? dh++ : uh++;
				for (let e in G) G[e] = void 0;
				if (nh > 0) {
					for (let e = 0; e < B.length; e++) rh(B[e].scale) && (B[e]._paths = void 0);
					sl = !0;
					for (let e = 0; e < nh; e++) l3("setScale", eh[e]);
					fo && 0 <= q.left && (ul = dl = !0);
				}
			}()), sl &&= (function() {
				for (let e = 1;; e++) {
					let t = e_(e), n = n_(e);
					if (e == 3 || t && n) break;
					pl(a.width, a.height), hc = !0;
				}
			}(), !1), hc &&= (function() {
				m1(fn, fs, gs, J, Y), m1(pn, fs, gs, J, Y), ic(nn, ni, cs), ic(nn, ri, ds), n1 = !0;
				for (let e of pr) {
					let t = e._el;
					if (t === void 0) continue;
					if (!e._show) {
						nc(t, aa);
						continue;
					}
					let n = e._side, r = e._size, i = e._pos - (n + 1 & 2 ? 0 : r);
					n & 1 ? m1(t, i, gs, r, Y) : m1(t, fs, i, J, r), rc(t, aa);
				}
				py(!0), (fs != ec || gs != tc || J != cc || Y != lc) && (u_(!1), fo && !ul && 0 <= q.left && function(e, t) {
					q.left *= e, q.top *= t, uv && _c(uv, i(q.left), 0, J, Y), dv && _c(dv, 0, i(q.top), J, Y);
					for (let n = 0; n < pu.length; n++) {
						let r = pu[n];
						r !== void 0 && (mu[n] *= e, hu[n] *= t, gc(r, o(mu[n]), o(hu[n]), J, Y));
					}
				}(J / cc, Y / lc), ec = fs, tc = gs, cc = J, lc = Y), l3("setSize");
			}(), !1), fo && ul && (dy(!1, !0), ul = !1), K.show && K.live && dl && (ay(), dl = !1), e || !nt ? h0() : u1 && (!p_ && L.isConnected ? g_ = !0 : _1()), u1 = !1, nt || (nt = !0, a.status = 1, l3("ready")), dd = !1, lf = !1, d_ = !1);
		}
		function g1(e) {
			p_ = e, e && di !== void 0 && di.on && ms(op), e && t1 && dy(!0, !0), e && g_ && (g_ = !1, _1());
		}
		function _1() {
			f_ || (f_ = !0, function(e) {
				nl[il++] = e, al ||= requestAnimationFrame(ol);
			}(h0));
		}
		function i0() {
			f_ && (f_ = !1, function(e) {
				let t = nl.indexOf(e);
				t >= 0 && (nl[t] = void 0), (t = rl.indexOf(e)) >= 0 && (rl[t] = void 0);
			}(h0));
		}
		function m0(e) {
			e ? __ && _1() : L.isConnected && dt.parentNode === nn && (i0(), iv(), an?.hide(), dt.width = dt.height = 0, __ = n1 = g_ = !0);
		}
		function h0() {
			if (i0(), g_ = __ = !1, !r1) {
				if (n1) {
					n1 = !1;
					let e = i(cs * I), t = i(ds * I);
					(dt.width != e || dt.height != t) && (dt.width = e, dt.height = t, lm());
				}
				if (0 < cs && 0 < ds) {
					if (z.clearRect(0, 0, dt.width, dt.height), on = !1, !function() {
						let e = di, t = W.min, n = e?.newest ?? NaN, r = W.max;
						if (e === void 0 || W.layer === !1 || t === void 0 || r === void 0 || !tp(e) || r !== e.shown || !(t < r && r <= n && n - t <= 3 * (r - t)) || W.ori != "horizontal" || W.dir != 1 || F == 0 || !p_ || !L.isConnected || a3.draw?.length || a3.drawClear?.length || a3.drawSeries?.length || a3.drawAxes?.length || _r[0] !== l_ || 1 < function() {
							let e = 0;
							av = void 0;
							for (let t = 0; t < pr.length; t++) {
								let n = pr[t];
								n.show && n._show && n.scale == H && (av = n, e++);
							}
							return e;
						}()) return !1;
						let i = av !== void 0 && av._found[1] != 0 ? av : void 0;
						c_ = 1, l_();
						let o = fc, s = J, c = Q, l = i?._splits, u = i?._tickVals, d = i?._lines, f = (n - t) / (r - t);
						try {
							ev = !0, tv = r, nv = r - t, rv = n, W.max = W._max = n, fc = a.bbox.width = o * f, J = s * f, Q = F - 1;
							for (let e = 0; e < B.length; e++) B[e].idxs[1] = Q;
							if (rg.clear(), u_(!1), i !== void 0) {
								let e = i._found[0], r = i._found[1], o = pr.indexOf(i);
								i._splits = i._tickVals = i.splits(a, o, t, n, e, r, !1, i._wideBuf), a_(i.values(a, i.filter(a, i._tickVals, o, r, e, i._filtered), o, r, e, i._wideFmt), i._wideSplit, i._wideLines), i._lines = i._wideLines;
							}
							let e = Math.floor(uc), c = Math.floor(dc);
							if (g0 ??= new ml(nn, pn), z = g0.open(e - 2, c - 2, Math.ceil(o) + 4, Math.ceil(pc) + 4, Math.ceil(o * f) + 4, I), lm(), c_ = 2, l_(), lh(), i !== void 0 && 0 < i._size) {
								let t = Math.ceil(30 * I), n = Math.floor((i._pos - (i._side + 1 & 2 ? 0 : i._size)) * I), r = Math.ceil(i._size * I);
								_0 ??= new ml(nn, pn), z = _0.open(e - t, n, Math.ceil(o) + 2 * t, r, Math.ceil(o * f) + 2 * t, I), lm(), c_ = 3, l_();
							} else _0?.hide();
						} finally {
							z = ft, c_ = 0, lm(), W.max = W._max = r, fc = a.bbox.width = o, J = s, Q = c;
							for (let e = 0; e < B.length; e++) B[e].idxs[1] = Q;
							i !== void 0 && (i._splits = l, i._tickVals = u, i._lines = d), rg.clear(), u_(!1);
						}
						return !0;
					}()) {
						iv(), l3("drawClear");
						for (let e = 0; e < _r.length; e++) _r[e]();
						l3("draw");
					}
					on || an?.hide();
				}
			}
		}
		let g0, _0, ev = !1, tv = 0, nv = 0, rv = 0;
		function iv() {
			ev && (ev = !1, g0?.hide(), _0?.hide());
		}
		let av;
		function ov(e, t, n) {
			let r = V[e];
			if (r.from !== void 0) return;
			if (F == 0) {
				let i = r._range;
				i[0] = t ?? NaN, i[1] = n ?? NaN;
				let o = r.range(a, i, e);
				t = e0(o[0] ?? NaN), n = e0(o[1] ?? NaN);
			}
			if (t !== void 0 && n !== void 0 && n < t) {
				let e = t;
				t = n, n = e;
			}
			if (t !== void 0 && !isFinite(t) || n !== void 0 && !isFinite(n) || 1 < F && t !== void 0 && n !== void 0 && n - t <= (R(t) + R(n)) * 2 ** -52) return;
			e == H && r.distr == "ordinal" && 0 < F && t !== void 0 && n !== void 0 && (tf && ef(), t = me(t, $), n = me(n, $), t == n && n++);
			let i = G[e] = no[e] ??= new t0();
			i.min = t ?? NaN, i.max = n ?? NaN, mc = !0, d1();
		}
		function sv(e, t) {
			e !== void 0 && !isFinite(e) || t !== void 0 && !isFinite(t) || (md = !1, lf = !0, e === void 0 && t === void 0 ? (pd("auto"), up()) : (ov(H, e, t), pd(hd(e, t))));
		}
		a.redraw = (e = !0) => {
			uh++, e ? (U && df(), cp(), sl = !0, ul ||= !!fo && 0 <= q.left, dl = !0, ov(H, W.min, W.max)) : d1();
		}, a.setScale = (e, t) => {
			e == H ? (sp(), sv(t.min, t.max)) : (V[e]._pin = t.min !== void 0, ov(e, t.min, t.max));
		};
		let cv = fo && q.x ? sc(oa, pn) : void 0, lv = fo && q.y ? sc(sa, pn) : void 0, uv = W.ori == "horizontal" ? cv : lv, dv = W.ori == "horizontal" ? lv : cv;
		function fv(e) {
			let t = B[e].show, n = ns[e];
			if (n !== void 0 && (t ? rc(n, aa) : nc(n, aa)), t || !fo) return;
			let r = pu[fu ? 0 : e];
			r !== void 0 && gc(r, -10, -10, J, Y);
		}
		function pv(e, t, n, r) {
			if (t.focus !== void 0 && ny(e), t.show !== void 0 && uh++, t.show !== void 0) {
				let n = e ?? B.length - 1;
				for (let r = c(1, e ?? 1); r <= n; r++) {
					let e = B[r];
					e.show = t.show, fv(r), e.xy !== void 0 && ov(H, void 0, void 0), ov(e.scale, void 0, void 0);
				}
				d1();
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
		fo && (j = q.left, M = q.top), a.setSeries = pv, a.setBands = (e) => {
			hr.length = 0;
			for (let t of e) hr.push(mv(t));
			uh++, u_(!1), d1();
		};
		function hv(e, t) {
			B[e].alpha = t, fo && pu[e] !== void 0 && (pu[e].style.opacity = String(t));
			let n = ns[e];
			n !== void 0 && (n.style.opacity = String(t));
		}
		let gv, _v, ey, ty = { focus: !0 };
		function ny(e) {
			if (e == ey) return;
			let t = iu.alpha != 1;
			for (let n = +!!U; n < B.length; n++) {
				let r = e === void 0 || n == 0 || n == e;
				B[n]._focus = e === void 0 ? void 0 : r, t && hv(n, r ? 1 : iu.alpha);
			}
			ey = e, uh++, t && d1();
		}
		if (co) {
			let e = (e) => {
				let t = e.target;
				if (!ac(t) || t.closest("th") === null) return -1;
				let n = t.closest("." + da), r = ac(n) ? ns.indexOf(n) : -1;
				return 0 < r ? r : -1;
			};
			ln("click", es, (t) => {
				let n = e(t);
				if (!(n < 0)) {
					if (nu(t), (t.ctrlKey || t.metaKey) != K.isolate) {
						let e = !1;
						for (let t = 1; t < B.length; t++) e ||= t != n && !!B[t].show;
						for (let t = 1; t < B.length; t++) pv(t, { show: !e || t == n }, !0, d3.setSeries);
					} else pv(n, { show: !B[n].show }, !0, d3.setSeries);
				}
			}), au && (ln("mouseover", es, (t) => {
				let n = e(t);
				n <= 0 || n == ey || (nu(t), pv(n, ty, !0, d3.setSeries));
			}), ln(ci, es, (e) => {
				nu(e), ey !== void 0 && pv(void 0, ty, !0, d3.setSeries);
			}));
		}
		function ry(e, t, n) {
			let r = V[t], i = r.ori == "horizontal" ? J : Y;
			return t == H && (fh = !0), n && (e = e / I - (r.ori == "horizontal" ? fs : gs)), r.ori == "vertical" && (e = i - e), r.dir == -1 && (e = i - e), iy(r, r._min + (r._max - r._min) * (e / i));
		}
		function iy(e, t) {
			return e.distr == "log" ? l(10, t) : e.distr == "asinh" ? h(t, e.asinh) : e.distr == "custom" ? e.bwd(t) : t;
		}
		function ay(e, t) {
			if (e !== void 0) {
				if (e.idxs) for (let t = 0; t < e.idxs.length; t++) io[t] = e.idxs[t];
				else e.idx === void 0 || io.fill(e.idx);
				K.idx = io[0];
			}
			if (co && K.live) {
				for (let e = 0; e < B.length; e++) (0 < e || !U && !os) && oy(e, io[e]);
				if (co && K.live) for (let e = +!!U; e < B.length; e++) {
					if (e == 0 && os) continue;
					let t = K.values[e], n = rs[e];
					for (let e = 0; e < n.length; e++) {
						let r = n[e], i = t[e], a = i === void 0 ? "--" : String(i);
						r.shown !== a && (r.node.nodeValue = r.shown = a);
					}
				}
			}
			dl = !1, t !== !1 && l3("setLegend");
		}
		a.valToIdx = (e) => me(e, $), a.posToIdx = (e, t) => me(ry(e, H, t), $, Z, Q), a.posToVal = ry, a.valToPos = (e, t, n) => {
			let r = V[t];
			return t == H && (fh = !0), r.ori == "horizontal" ? l0(e, r, n ? fc : J, n ? uc : 0) : u0(e, r, n ? pc : Y, n ? dc : 0);
		}, a.setCursor = (e, t, n) => {
			j = e.left, M = e.top, dy(!1, t, n);
		}, a.setLegend = ay;
		function oy(e, t) {
			let n = B[e], r = K.values[e];
			os ? (r.fill(void 0), n.values?.(a, e, t, r)) : r[0] = t === void 0 ? void 0 : n.value(a, tu(ud(e)[N + t & P], n.gapValue), e, t);
		}
		function sy(e, t, n, r) {
			let i = pu[e];
			if (i === void 0) return;
			let s = ru.bbox?.(a, t), c = s ? 0 : ru.size(a, t), l = s ? s.left : W.ori == "horizontal" ? n : r, u = s ? s.top : W.ori == "horizontal" ? r : n;
			mu[e] = l, hu[e] = u, tl(i, s ? s.width : c, s ? s.height : c, s === void 0), el(i, ru.fill(a, t), ru.stroke(a, t)), gc(i, o(l), o(u), J, Y);
		}
		function cy() {
			return ey === void 0 ? gv <= iu.prox && _v : iu.prox < gv ? void 0 : _v != ey && _v;
		}
		let ly = 0, uy = 0;
		function dy(e, t, n) {
			t1 = !1;
			let r = q.move(a, j, M);
			j = q.left = r[0], M = q.top = r[1], fo && (uv && _c(uv, i(j), 0, J, Y), dv && _c(dv, 0, i(M), J, Y));
			let o = W.ori == "horizontal" ? J : Y, s = W.ori == "horizontal" ? Y : J, c;
			if (gv = m, _v = void 0, j < 0 || F == 0 || !U && Q < Z) {
				q.idx = void 0;
				for (let e of pu) e !== void 0 && gc(e, -10, -10, J, Y);
				au && pv(void 0, ty, !0, !e && d3.setSeries), K.live && (io.fill(void 0), dl = !0);
			} else {
				let e, t = 0;
				U || (e = ry(W.ori == "horizontal" ? j : M, H), c = q.idx = me(e, $, Z, Q), t = eo($[N + c & P], W, o, 0));
				let n = W.ori == "horizontal" ? M : j;
				for (let r = +!!U; r < B.length; r++) {
					let i = B[r], l = ud(r), u = io[r], d = q.dataIdx(a, r, c, e), f = d === void 0 ? void 0 : l[N + d & P];
					if (dl ||= d != u || f != (u === void 0 ? void 0 : l[N + u & P]), io[r] = d, r == 0 || !i.show) continue;
					let p = d === void 0 ? -10 : d == c ? t : eo(ld(r)[N + d & P], W, o, 0), m = ue(f, i.gapValue) ? to(f, V[i.scale], s, 0) : -10;
					if (au && d !== void 0 && ue(f, i.gapValue)) {
						let e = R(iu.dist(a, r, d, m, n));
						e < gv && (gv = e, _v = r, ly = p, uy = m);
					}
					!fu && dl && sy(r, r, p, m);
				}
				fu && (dl || cy() !== !1) && (_v !== void 0 && gv <= iu.prox ? sy(0, _v, ly, uy) : function(e) {
					let t = pu[e];
					t !== void 0 && (mu[e] = hu[e] = -10, tl(t, 0, 0, !0), el(t, "", ""), gc(t, -10, -10, J, Y));
				}(0));
			}
			if (!e && (n && m3(si, a, j, M, J, Y, c), au)) {
				let e = cy();
				e !== !1 && pv(e, ty, !0, n && d3.setSeries);
			}
			dl && (K.idx = c, ay()), t !== !1 && l3("setCursor");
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
				for (let e in V) {
					let t = V[e];
					t.from !== void 0 || t.min === void 0 || e != H && !t.hold || (i2.push(e), a2[e] = t._min, o2[e] = t._max);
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
			let n = t / (e.ori == "horizontal" ? J : Y);
			return e.ori == "vertical" == (e.dir == -1) ? n : 1 - n;
		}
		function s4(e, t, n, r, i, a) {
			let o = V[e], s = n - t, c = s * a, l = t + o4(o, r) * s - o4(o, i) * c;
			ov(e, iy(o, l), iy(o, l + c));
		}
		let c4 = U || W.ori == "vertical";
		function l4() {
			if (e2) {
				let e = _2(), t = e4(), n = e == 2 && r2 > 0 && t > 0 ? r2 / t : 1;
				for (let e = 0; e < i2.length; e++) {
					let t = i2[e], r = V[t].ori == "horizontal";
					s4(t, a2[t], o2[t], r ? t2 : n2, r ? h2 : g2, t == H || c4 ? n : 1);
				}
				md = !0, s2 = !0;
			}
			if (l2 == 1) return;
			for (let e in V) {
				let t = V[e];
				if (t.from !== void 0 || t.min === void 0 || e != H && !(c4 && t.hold)) continue;
				let n = t.ori == "horizontal" ? u2 : d2;
				s4(e, t._min, t._max, n, n, l2);
			}
			md = !0, l2 = 1;
			let e = G[H];
			!e2 && e !== void 0 && pd(hd(e0(e.min), e0(e.max)));
		}
		function u4() {
			if (f2 = 0, !r1) {
				if ((e2 &&= hy.length > 0) || l2 != 1) {
					let e = e2;
					ul = !0, p1(l4), e || pd(hd(W.min, W.max)), m3(si, a, j, M, J, Y, q.idx ?? void 0), d3.x && W.min !== void 0 && W.max !== void 0 && m3(ui, a, W.min, W.max, 0, 0, void 0);
				} else dy(!1, !0, !0);
			}
		}
		function d4() {
			pd("auto"), md = !1;
			for (let e in V) {
				let t = V[e];
				t._pin = !1, e != H && (t.min = t.max = void 0);
			}
			up(), mc = !0, d1();
		}
		function f4(e) {
			if (hy.indexOf(e.pointerId) < 0) return;
			f2 && (cancelAnimationFrame(f2), u4());
			let t = hy.indexOf(e.pointerId);
			hy.splice(t, 1), gy.splice(t, 1), _y.splice(t, 1), t4(), e2 || (m2 = void 0, s2 ? pd(hd(W.min, W.max)) : (pd(c2), e.type == "pointerup" && e.pointerType != "mouse" && (e.timeStamp - p2 < 300 ? (p2 = 0, d4(), m3(li, a, j, M, J, Y, void 0)) : p2 = e.timeStamp)));
		}
		ln("pointerdown", pn, (e) => {
			if (e.button == 0) {
				e.preventDefault();
				try {
					pn.setPointerCapture(e.pointerId);
				} catch {}
				i4(e), e.isPrimary && (hy.length = gy.length = _y.length = 0), hy.push(e.pointerId), gy.push(n4), _y.push(r4), hy.length == 1 && (s2 = !1, c2 = fd, m2 = W.min ?? void 0, j = n4, M = r4), pd("none"), t4();
			}
		}, !1), ln("pointermove", pn, (e) => {
			let t = hy.indexOf(e.pointerId);
			t < 0 && hy.length > 0 || (t >= 0 && (e.pointerType == "mouse" || e.pointerType == "pen") && !(e.buttons & 1) ? f4(e) : (i4(e), t >= 0 && (gy[t] = n4, _y[t] = r4), hy.length <= 1 && (j = n4, M = r4), a4()));
		}), ln("pointerup", pn, f4), ln("pointercancel", pn, f4), ln("pointerleave", pn, () => {
			hy.length == 0 && (j = M = -10, a4());
		}), ln("pointerenter", pn, () => py(!0)), ln("wheel", pn, (e) => {
			e.preventDefault(), i4(e), j = u2 = n4, M = d2 = r4;
			let t = e.deltaY * (e.deltaMode == 1 ? 33 : e.deltaMode == 2 ? Y : 1);
			l2 *= Math.exp(t * .001), a4();
		}, !1), ln(li, pn, () => {
			d4(), m3(li, a, j, M, J, Y, void 0);
		}), e.pxRatio === void 0 && hs !== void 0 && ln(fi, hs, () => tt()), ln("contextrestored", dt, function() {
			lm(), u_(!1), d1();
		});
		let p4 = !1, m4 = !1, h4, g4, _4 = 0, e3 = 0, t3 = 0;
		function n3() {
			m4 = !1;
			let t = e.onLoadRange, n = W.min, r = W.max;
			if (r1 || t === void 0 || p4 || F == 0 || n === void 0 || r === void 0 || r <= n) return;
			let i = r - n, a = $[N & P], o = $[N + F - 1 & P], s = n < a - i * .01 ? "past" : r > o + i * .01 ? "future" : void 0;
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
			let r = N, i = F;
			p4 = a.loading = t;
			try {
				await e(n);
			} finally {
				p4 = a.loading = !1, (N !== r || F !== i) && queueMicrotask(n3);
			}
		}
		let i3 = {
			mousemove(e, t, n, r, i, a) {
				j = n < 0 || i <= 0 ? -10 : n * J / i, M = r < 0 || a <= 0 ? -10 : r * Y / a, !p_ && L.isConnected ? t1 = !0 : dy(!0, !0);
			},
			dblclick: d4,
			[ui](e, t, n, r) {
				d3.x && sv(n, r);
			},
			setSeries(e, t, n, r, i, o, s, c) {
				let l = d3.matchSeries(a, t, s);
				l != -1 && (l ?? 0) < B.length && c !== void 0 && pv(l, c, !0, !1);
			}
		};
		n0.add(a), a.syncRect = py;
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
			if (t != H || !e.onLoadRange) return;
			let n = W.min;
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
			if (i1) {
				a1.push(e), o1.push(t, n);
				return;
			}
			let r = o3[e];
			if (r !== void 0) for (let e = 0; e < r.length; e++) r[e](a, t, n);
		}
		let d3 = q.sync, f3 = d3.key, p3 = nm(f3);
		function m3(e, t, n, r, i, a, o, s) {
			f3 !== void 0 && d3.filters.pub(e, t, n, r, i, a, o) && p3.pub(e, t, n, r, i, a, o, s);
		}
		p3.sub(a), a.pub = function(e, t, n, r, i, a, o, s) {
			d3.filters.sub(e, t, n, r, i, a, o) && i3[e]?.(void 0, t, n, r, i, a, o, s);
		}, a.destroy = function() {
			r1 || (r1 = !0, cn.abort(), i0(), f2 && cancelAnimationFrame(f2), sp(), p3.unsub(a), n0.delete(a), function() {
				for (let e of th) e.release();
				th.clear(), go.length = _o.length = 0, fg = /* @__PURE__ */ new Float32Array();
			}(), hm(sr), cl.off(L), ll.off(L), L.remove(), es.remove(), iv(), function(e) {
				hf.delete(e);
			}(sn), an?.hide(), dt.parentNode === nn && (dt.width = dt.height = 0), l3("destroy"));
		};
		function h3() {
			if (r1) return;
			sr(), mm(sr), cl.on(L, g1), ll.on(L, m0), l3("init", e, t), uf(t || e.data, { fit: !1 });
			let n = G[H];
			n ? (ov(H, e0(n.min), e0(n.max)), pd("none")) : up(), ul = dl = !0, fl(e.width, e.height);
		}
		for (let e = 0; e < dr.length; e++) gu(dr[e], e);
		for (let e = 0; e < fr.length; e++) ed(fr[e], e);
		n_(0), typeof n == "function" ? n(a, h3) : (n?.appendChild(L), h3());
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
	static pxRatio = _s;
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
	static rangeNum = rt;
	static rangeLog = he;
	static rangeAsinh = ge;
	static fmtNum = pn;
	static fmtDate;
	static tzDate;
	static join;
	static addGap;
	static clipGaps;
	static orient = eh;
	static sync = nm;
	static Ring = mo;
};
m0.join = function(e, t) {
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
		return F(t[0]) ? t : I(t);
	}
	e = e.map((e) => F(e[0]) ? e : I(e));
	let n = e.map((e) => e[0]);
	for (; n.length > 1;) {
		let e = [];
		for (let t = 0; t < n.length; t += 2) e.push(t + 1 < n.length ? pe(n[t], n[t + 1]) : n[t]);
		n = e;
	}
	let r = e.length > 1 ? n[0] : pe(n[0], []), i = [r], a = r.length;
	for (let n = 0; n < e.length; n++) {
		let o = e[n], s = o[0];
		for (let e = 1; e < o.length; e++) {
			let c = o[e], l = Array(a).fill(void 0), u = t ? t[n][e] : 1, d = [];
			for (let e = 0, t = 0; e < c.length; e++) {
				let n = c[e];
				for (; r[t] < s[e];) t++;
				n === null ? u != 0 && (l[t] = null, u == 2 && d.push(t)) : l[t] = n;
			}
			me(l, d, a), i.push(l);
		}
	}
	return i;
}, m0.fmtDate = mr, m0.tzDate = function(e, t = V) {
	return !t || t === V ? new Date(e) : new ei(e).setTimeZone(t);
}, m0.addGap = function(e, t, n) {
	let r = e[e.length - 1];
	r && r[0] == t ? r[1] = n : e.push([t, n]);
}, m0.clipGaps = p_;
// src/paths/bars.ts
function h0({ align: e = 0, size: t = [
	.6,
	m,
	1
], gap: n = 0, radius: r = 0, disp: i = {}, each: a } = {}) {
	let o = D(typeof r == "number" ? [r, 0] : r), l = 1 - t[0], u = t[1] ?? 1e400, d = t[2] ?? 1, f = new nh(), p = [], h = [], g = [], v = /* @__PURE__ */ new Map();
	return (t, r, y, b) => {
		f.resolve(t, r);
		let { pxRatio: x } = t, { series: S, scaleX: C, scaleY: w, valToPosX: T, valToPosY: E, xOff: D, xDim: O, yOff: A, yDim: ee, head: j, mask: te, hz: ne } = f, { x0: re, size: ie, y0: ae, y1: oe } = i, se = n * x, M = o(t, r), ce = C.dir * (ne ? 1 : -1), le = ne ? s1 : c1, ue = h_(t, r), N = S.fillTo(t, r, ue?.dir ?? 0), de = S.pxRound(E(N, w, ee, A)), fe = re !== void 0 && ie !== void 0, P = fe ? 1 : e, F = fe ? re.unit == "fraction" ? function(e, t, n, r, i, a) {
			a.length = e.length;
			for (let o = 0; o < e.length; o++) {
				let s = e[o];
				a[o] = s === void 0 ? void 0 : t.posToVal(r + s * i, n, !0);
			}
			return a;
		}(re.values(t, r, y, b), t, C.key, D, O, p) : re.values(t, r, y, b) : f.dataX, pe = ue === void 0 && ae !== void 0 && oe !== void 0, me = pe ? oe.values(t, r, y, b) : f.dataY, I = ue === void 0 ? pe ? ae.values(t, r, y, b) : void 0 : as(_m(t, ue.series[1]), t.series[ue.series[1]], t.head, t.mask, y, b, 1), he = S.pxRound(S.width * x), ge = !fe && a === void 0 && i.fill === void 0 && f.kx === f.kx && b - y >= O && (he == 0 || he >= .5), _e = function(e, t, n, r, i, a, o, s, c, l, u) {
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
		}(F, f.dataY, y, b, j, te, T, C, O, D, +!!ge), et = fe ? function(e, t, n, r, i, a, o, s, c) {
			let l = e.values(t, n, r, i)[0] ?? 0;
			return e.unit == "fraction" ? l * a : c(l, s, a, o) - c(0, s, a, o);
		}(ie, t, r, y, b, O, D, C, T) : 0, tt = fe ? _e - et + se : _e * l + se, nt = tt < 1 ? 0 : tt, rt = nt > 0;
		he >= (fe ? et : _e - tt) / 2 && (he = 0);
		let it = nt < 5 ? k : S.pxRound, at = it(_(_e - nt - (rt ? he : 0), d * x, u * x)), ot = (P == 0 ? at / 2 : P == ce ? 0 : at) - P * ce * ((P == 0 ? se / 2 : 0) + (rt ? he / 2 : 0)), st = i.fill !== void 0 && (he == 0 || i.stroke !== void 0) ? g0(i.fill.values(t, r, y, b), h, v) : void 0, ct = st !== void 0 && i.stroke !== void 0 && he > 0 ? g0(i.stroke.values(t, r, y, b), g, v) : void 0, lt = new rh(), ut = (ne ? M[0] : M[1]) * at, L = (ne ? M[1] : M[0]) * at, dt = or(he / 2);
		if (ge && he == 0 && _e < 1) {
			let e = c(at, 1), t = at / 2 - ot;
			I === void 0 ? function(e, t, n, r, i, a, o, l, u) {
				let d = e.bx;
				e.bx = d + r - .5;
				let f = mg(e, t, n);
				e.bx = d;
				for (let t = 0; t < f; t++) {
					let n = e.posY(ag[t]), r = e.posY(og[t]), d = o(s(n, r, a)), f = o(c(n, r, a)) - d;
					f > 0 && u(l.next(), tg[t] + .5 - i / 2, d, i, f);
				}
			}(f, y, b, t, e, de, it, lt, le) : function(e, t, n, r, i, a, o, l, u, d, f) {
				let { dataX: p, head: m, mask: h } = e, g = NaN, _ = 0, v = 0;
				for (let y = t; y <= n; y++) {
					let t = m + y & h, n = r[t];
					if (n == null || n !== n || n === a) continue;
					let b = i[t] ?? 0;
					if (b !== b && (b = 0), n == b) continue;
					let x = or(e.posX(p[t]) + o), S = e.posY(n), C = e.posY(b), w = u(s(S, C)), T = u(c(S, C));
					x === g && w <= v && T >= _ ? (w < _ && (_ = w), T > v && (v = T)) : (v > _ && f(d.next(), g + .5 - l / 2, _, l, v - _), g = x, _ = w, v = T);
				}
				v > _ && f(d.next(), g + .5 - l / 2, _, l, v - _);
			}(f, y, b, pe ? me : f.values(y, b), I, N, t, e, it, lt, le);
		} else {
			let e = pe ? me : f.values(y, b);
			for (let n = ce == 1 ? y : b; n >= y && n <= b; n += ce) {
				let i = j + n & te, o = e[i];
				if (o == null || o !== o) continue;
				if (I !== void 0) {
					let e = I[i] ?? 0;
					if (e !== e && (e = 0), o - e == 0) continue;
					de = E(e, w, ee, A);
				}
				let l = E(o, w, ee, A), u = it(T(F[i], C, O, D) - ot), d = it(c(l, de)), f = it(s(l, de)), p = d - f;
				if (o == N) continue;
				let m = o < 0 ? L : ut, h = o < 0 ? ut : L, g = f + dt, _ = c(0, p - he);
				if (st === void 0) le(lt.next(), u, g, at, _, m, h);
				else {
					let e = ct?.atSlot[i], t = st.atSlot[i];
					e && le(e.next(), u, g, at, _, m, h), t && le(t.next(), u, g, at, _, m, h);
				}
				a !== void 0 && (ne ? a(t, r, n, u - he / 2, f, at + he, p) : a(t, r, n, f, u - he / 2, p, at + he));
			}
		}
		let ft = he > 0, pt = {
			stroke: ft ? st === void 0 ? lt.paths : ct?.byColor ?? void 0 : void 0,
			fill: st === void 0 ? lt.paths : st.byColor,
			clip: void 0,
			band: void 0,
			flags: 0
		};
		return !ft && st === void 0 && (pt._fill = (S.width == 0 ? S._fill : S._stroke ?? S._fill) ?? void 0, pt._width = 0), pt;
	};
}
function g0(e, t, n) {
	let r = /* @__PURE__ */ new Map();
	t.length = e.length, n.clear();
	for (let i = 0; i < e.length; i++) {
		let a = e[i], o = a === void 0 ? void 0 : n.get(a);
		a !== void 0 && o === void 0 && (n.set(a, o = new rh()), r.set(a, o.paths)), t[i] = o;
	}
	return {
		byColor: r,
		atSlot: t
	};
}
// src/paths/dense.ts
var _0 = /* @__PURE__ */ new Float64Array(3);
function ev(e, t, n, r, i, a, o) {
	if (t !== void 0) {
		du(t, e, n, r, i, a), _0[0] = X[0], _0[1] = X[1], _0[2] = +X[2];
		return;
	}
	let s = 0;
	_0[0] = m, _0[1] = -m;
	for (let t = i; t <= a; t++) {
		let i = e[n + t & r];
		i !== void 0 && (i === null || i !== i || i === o ? s = 1 : (i < _0[0] && (_0[0] = i), i > _0[1] && (_0[1] = i)));
	}
	_0[2] = s;
}
function tv(e, t, n, r, i) {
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
var nv = /* @__PURE__ */ new Float64Array(4), rv = 0, iv = 1, av = 2, ov = 3;
function sv(e, t, n, r, i, a, o) {
	for (;; i += o) {
		let o = e[n + i & r];
		if (o != null && o === o && o !== t) return o;
		if (i == a) return;
	}
}
function cv({ ohlc: e, style: t = "candle", up: n = "#4ab650", down: r = "#e54245", size: a = [
	.7,
	20,
	1
] } = {}) {
	let o = new nh();
	return (l, u, d, f) => {
		o.resolve(l, u);
		let { head: p, mask: m, hz: h } = o, g = o.dataX, v = f - d + 1;
		if (v <= 0) return;
		let [y, b, x] = e ?? [
			u - 3,
			u - 2,
			u - 1
		], S = _m(l, y), C = _m(l, b), w = _m(l, x), T = o.dataY, E = l.series[y].gapValue, D = l.series[b].gapValue, O = l.series[x].gapValue, k = o.gap, { pxRatio: A } = l, ee = h ? s1 : c1, j = c(1, i(o.series.width * A)), te = o.posX(g[p + d & m]), ne = o.posX(g[p + f & m]), re = te > ne ? -1 : 1, ie = new rh(), ae = new rh(), oe = (e, n) => {
			let r = (nv[ov] >= nv[rv] ? ie : ae).next(), a = o.pxY(nv[iv]), l = o.pxY(nv[av]), u = o.pxY(nv[rv]), d = o.pxY(nv[ov]), f = i(e - n / 2), p = i(e - j / 2);
			if (ee(r, p, s(a, l), j, c(1, R(l - a))), t == "candle") ee(r, f, s(u, d), n, c(1, R(d - u)));
			else {
				let e = c(1, i(n / 2));
				ee(r, re == 1 ? p - e : p + j, i(u - j / 2), e, j), ee(r, re == 1 ? p + j : p - e, i(d - j / 2), e, j);
			}
		};
		if ((v > 1 ? R(ne - te) / (v - 1) : o.xDim) < 3 * A) {
			let e = c(2, i(3 * A)), t = uu(C, v, !1, l.series[b]), n = uu(w, v, !1, l.series[x]);
			for (let r = d; r <= f;) {
				let i = or((o.posX(g[p + r & m]) - o.xOff) / e), a = o.xOff + i * e, s = tv(o, r, f, re, re == 1 ? a + e : -a + 1e-6), c = sv(S, E, p, m, r, s, 1), l = sv(T, k, p, m, s, r, -1);
				ev(C, t, p, m, r, s, D), nv[iv] = _0[1], ev(w, n, p, m, r, s, O), nv[av] = _0[0], c !== void 0 && l !== void 0 && nv[iv] > -1e400 && nv[av] < 1e400 && (nv[rv] = c, nv[ov] = l, oe(a + e / 2, e - 1)), r = s + 1;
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
				r != null && i != null && a != null && s != null && r + i + a + s === r + i + a + s && r !== E && i !== D && a !== O && s !== k && (nv[rv] = r, nv[iv] = i, nv[av] = a, nv[ov] = s, oe(o.posX(g[n]), t));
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
var lv = /* @__PURE__ */ new Float64Array(1024), uv = /* @__PURE__ */ new Float64Array(1024), dv = 0, fv = 0, pv = 0;
function mv(e, t) {
	if (dv == lv.length) {
		let e = new Float64Array(2 * dv), t = new Float64Array(2 * dv);
		e.set(lv), t.set(uv), lv = e, uv = t;
	}
	lv[dv] = e, uv[dv++] = t;
}
var hv = /* @__PURE__ */ new Float64Array(1024), gv = /* @__PURE__ */ new Int32Array(1024), _v = 0, ey = 1;
function ty(e, t, n) {
	let { dataX: r, head: a, mask: o } = e;
	if (_v = 0, !(n - t + 1 <= e.xDim)) {
		ey = e.posX(r[a + t & o]) > e.posX(r[a + n & o]) ? -1 : 1;
		for (let s = t; s <= n;) {
			let t = i(e.posX(r[a + s & o])), c = tv(e, s, n, ey, ey * t + .5);
			if (_v == hv.length) {
				let e = new Float64Array(2 * _v), t = new Int32Array(2 * _v);
				e.set(hv), t.set(gv), hv = e, gv = t;
			}
			hv[_v] = t, gv[_v++] = c, s = c + 1;
		}
	}
}
function ny(e, t, n, r, a, o, s) {
	let { dataX: c, head: l, mask: u } = e, d = n.gapValue;
	if (dv = 0, _v == 0) {
		for (let n = r; n <= a; n++) {
			let r = l + n & u, a = t[r];
			a !== void 0 && mv(i(e.posX(c[r])), a === null || a === d ? NaN : a);
		}
		return;
	}
	let f = uu(t, a - r + 1, !1, n), p = NaN;
	for (let e = 0, n = r; e < _v; e++) {
		let r = hv[e], i = gv[e];
		ev(t, f, l, u, n, i, d);
		let a = _0[0] <= _0[1];
		if (a || _0[2] != 0) {
			let c = a ? _0[+!!s] : NaN;
			o == -1 && R(r - p) > 1 && mv(r - ey, ry(t, d, l, u, n, i, 1)), mv(r, c), o == 1 && (e + 1 == _v || R(hv[e + 1] - r) > 1) && mv(r + ey, ry(t, d, l, u, i, n, -1)), p = r;
		}
		n = i + 1;
	}
}
function ry(e, t, n, r, i, a, o) {
	for (; i != a && e[n + i & r] === void 0;) i += o;
	let s = e[n + i & r];
	return s == null || s === t ? NaN : s;
}
function iy(e, t, n, r) {
	let i = lv[e];
	t == 1 ? (fv = i, pv = e + 1 < dv ? lv[e + 1] : n ? r : i) : (fv = e > 0 ? lv[e - 1] : n ? r : dv > 1 ? 2 * i - lv[1] : i, pv = i);
}
function ay(e, t) {
	return e.dir == 1 == (t == 1) ? e.xOff + e.xDim : e.xOff;
}
var oy = [
	"#e54245",
	"#4ab650",
	"#f5a623",
	"#3b82f6",
	"#a855f7",
	"#14b8a6",
	"#ec4899",
	"#8b8b8b"
];
function sy({ colors: e = oy, size: t = .9, align: n = 1, dense: r = "min", extend: a = !1, lane: o } = {}) {
	let l = new nh(), u = typeof e == "function" ? e : (t) => e[(or(t) % e.length + e.length) % e.length], d = r == "max";
	return (e, r, f, p) => {
		l.resolve(e, r);
		let [m, h] = o === void 0 ? [r - 1, e.series.length - 1] : o(e, r), g = l.yDim / h, v = g * (1 - t) / 2, y = i(l.yOff + g * m + v), b = c(1, i(l.yOff + g * (m + 1) - v) - y), x = l.hz ? s1 : c1, S = l.xOff - 2, C = l.xOff + l.xDim + 2, w = ay(l, n), T = /* @__PURE__ */ new Map(), E = /* @__PURE__ */ new Map(), D = l.series.stroke(e, r) !== void 0 && l.series.width > 0 ? new rh() : void 0;
		ty(l, f, p), ny(l, l.dataY, l, f, p, n, d);
		let O = NaN, k = 0, A = 0;
		for (let e = 0; e <= dv; e++) {
			let t = e < dv ? uv[e] : NaN;
			if (e < dv && (iy(e, n, a, w), t === O && fv == A)) {
				A = pv;
				continue;
			}
			let r = O === O ? u(O) : void 0;
			if (r !== void 0) {
				let e = E.get(r);
				e === void 0 && (E.set(r, e = new rh()), T.set(r, e.paths));
				let t = s(k, A), n = c(k, A), i = _(t, S, t == n ? l.xOff + l.xDim - 1 : C), a = c(1, _(n, S, C) - i);
				x(e.next(), i, y, a, b), D !== void 0 && x(D.next(), i, y, a, b);
			}
			O = t, k = fv, A = pv;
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
var cy = Array.from({ length: 16 }, (e, t) => `hsl(${240 - t * 16} 80% 50%)`);
function ly({ range: e, colors: t = cy, align: n = -1, dense: r = "max", extend: a = !1, rows: o }) {
	let l = new nh(), u = /* @__PURE__ */ new WeakMap(), d = r == "max", f;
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
		let { px: S } = x, [C] = e, w = f.length / (e[1] - C), T = f.length - 1, E = ay(l, n);
		S.fill(0), ty(l, m, h);
		for (let e = 0; e < g; e++) {
			let t = o?.[e] ?? p + e;
			ny(l, _m(r, t), r.series[t], m, h, n, d);
			for (let t = 0; t < dv; t++) {
				let r = uv[t];
				if (r !== r) continue;
				iy(t, n, a, E);
				let o = i(s(fv, pv) - l.xOff), u = _(o, 0, v), d = _(c(i(c(fv, pv) - l.xOff), o + 1), 0, v), p = f[_(or((r - C) * w), 0, T)];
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
var uy = !1;
function dy(e) {
	let t = new nh(), n = g1(e);
	return (r, i, a, o) => {
		if (t.resolve(r, i), !a_(t, a, o)) return {
			stroke: new Path2D(),
			flags: 1
		};
		a = i_.idx0, o = i_.idx1;
		let s = o - a + 1;
		if (s >= t.xDim * 4) return n(r, i, a, o);
		let c = t.dir == 1 ? a : o, l = t.dir == 1 ? o + 1 : a - 1, u = lh(t.series, s), d = t.kx === t.kx && t.ky === t.ky ? function(e, t, n, r, i) {
			let { hz: a, dataX: o, dir: s, head: c, mask: l, kx: u, bx: d, ky: f, by: p, pxRound: m } = t, h = +!a, g = 1 - h, _ = 0, v = !1;
			for (let t = r; t != i; t += s) {
				let r = c + t & l, i = n[r];
				i == null || i !== i ? i !== void 0 && (v = !0) : (e[2 * _ + h] = m(u * o[r] + d), e[2 * _ + g] = m(f * i + p), _++);
			}
			return uy = v, _;
		}(u, t, t.values(a, o), c, l) : function(e, t, n, r) {
			let i = e.values(Math.min(n, r + 1), Math.max(n, r - 1)), a = 0, o = !1;
			for (let s = n; s != r; s += e.dir) {
				let n = e.head + s & e.mask, r = i[n];
				r == null || r !== r || r === e.gap ? r !== void 0 && (o = !0) : (t[2 * a + +!e.hz] = e.pxX(e.dataX[n]), t[2 * a + +!!e.hz] = e.pxY(r), a++);
			}
			return uy = o, a;
		}(t, u, c, l), f = c_(t, a, o, uy, e?.alignGaps ?? t.series.alignGaps ?? 0), p = +!t.hz;
		return uh(2 * d), __(r, i, t, u[p], u[1 - p], u[2 * d - 2 + p], a, o, f, t.hz ? 1 : 2);
	};
}
// src/paths/stepped.ts
function fy(e) {
	let t = e?.align ?? 1, n = e?.ascDesc ?? !1, r = e?.extend ?? !1, i = new nh();
	return (a, o, s, c) => {
		if (i.resolve(a, o), !a_(i, s, c)) return {
			stroke: new Path2D(),
			flags: 1
		};
		s = i_.idx0, c = i_.idx1;
		let l = i.head + (i.dir == 1 ? s : c) & i.mask, u = i.pxX(i.dataX[l]), d = i.pxY(i.dataY[l]), f = r && t == -1, p = r && t == 1;
		lh(i.series), f && i.vertex(i.xOff, d), i.vertex(u, d);
		let m = i.series.pxAlign == 1 && c - s >= i.xDim * 2 ? function(e, t, n, r, i, a) {
			let o = mg(e, t, n), s = e.dir, c = dg, l = o > 1 ? ng[1] - s : s == 1 ? n : t;
			if (i = hy(e, s == 1 ? t : l, s == 1 ? l : n, r, i, a), a = py, o > 1) {
				for (let t = 1; t < o - 1; t++) {
					let n = tg[t], o = e.pxY(rg[t]), s = e.pxY(ig[t]);
					if (o != a && (r == 1 ? e.vertex(n, a) : e.vertex(i, o)), e.vertex(n, o), ag[t] != og[t]) {
						let r = e.pxY(ag[t]), i = e.pxY(og[t]);
						r != o && r != s && e.vertex(n, r), i != o && i != s && e.vertex(n, i), e.vertex(n, s);
					}
					a = s, i = n;
				}
				let c = ng[o - 1];
				i = hy(e, s == 1 ? c : t, s == 1 ? n : c, r, i, a);
			}
			return my = c, i;
		}(i, s, c, t, u, d) : hy(i, s, c, t, u, d), h = f ? i.xOff : u, g = p ? i.xOff + i.xDim : m, _ = c_(i, s, c, my, e?.alignGaps ?? i.series.alignGaps ?? 0);
		if (p && i.vertex(g, py), _ !== void 0) {
			let e = i.series.width * a.pxRatio / 2, r = n || t == 1 ? e : -e, o = n || t == -1 ? -e : e;
			for (let e of _) e[0] += r, e[1] += o;
		}
		return __(a, o, i, h, d, g, s, c, _);
	};
}
var py = 0, my = !1;
function hy(e, t, n, r, i, a) {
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
	return py = a, my = f, i;
}
export { h0 as bars, cv as candles, m0 as default, ly as heatmap, g1 as linear, p1 as points, _1 as scatter, dy as spline, fy as stepped, sy as timeline };

