/// <reference path="./types.d.ts" />

// The class declaration AND its namespace merger live in `src/uPlot.ts` so tsc auto-emits
// both into `dist/uPlot.d.ts` - there's nothing here for consumers to drift against.
export { default } from './uPlot.js';
export * from './builders.js';
