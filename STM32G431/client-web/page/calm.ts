// Live numbers made readable: what is written is the mean of what came since it was last written, and a difference that
// is only noise does not change it.

export class Calm {
    private sum: number[] = [];
    private count: number[] = [];
    private shown: (number | undefined)[] = [];
    private length = 0;
    private readonly noise: (index: number, value: number) => number;

    /** noise: how much the number at `index`, standing at `value`, may waver without being another number. */
    constructor(noise: (index: number, value: number) => number) {
        this.noise = noise;
    }

    add(values: readonly (number | undefined)[]): void {
        this.length = values.length;
        for (let i = 0; i < values.length; i++) {
            const v = values[i];
            if (v === undefined) continue;
            const mean = this.count[i] ? this.sum[i] / this.count[i] : v;
            // a jump is another signal: what came before says nothing of it
            if (Math.abs(v - mean) > Math.max(this.noise(i, mean) * 8, Math.abs(mean) * 0.1)) this.count[i] = 0;
            if (!this.count[i]) this.sum[i] = 0;
            this.sum[i] += v;
            this.count[i] = (this.count[i] || 0) + 1;
        }
    }

    /** What was written is of other settings: the next numbers are written as they come. */
    drop(): void {
        this.count.fill(0);
        this.shown.length = 0;
    }

    /** What to write now; the next mean starts anew. A number that did not come at all is undefined. */
    take(): (number | undefined)[] {
        for (let i = 0; i < this.length; i++) {
            const next = this.count[i] ? this.sum[i] / this.count[i] : undefined, was = this.shown[i];
            if (next === undefined || was === undefined || Math.abs(next - was) > this.noise(i, was)) this.shown[i] = next;
            this.count[i] = 0;
        }
        return this.shown.slice(0, this.length);
    }
}
