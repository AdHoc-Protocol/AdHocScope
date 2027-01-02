# AdHoc-uPlot

The chart library of this page: <https://github.com/AdHoc-Protocol/AdHoc-uPlot>, built with `npm run build` from its
source of 28 December 2026 ( newer than what the repository holds now ). Kept from its `dist/`: the ES module, the
stylesheet and the type declarations ( no source map, no `<script>` build ). `LICENSE` is the one of that library.
`adhoc-uplot.es.d.ts` is added here, so that TypeScript finds the declarations from the path the viewer imports.

The library draws lines through WebGPU on a canvas of its own: a chart whose pixels the page copies ( the saved
picture of the screen and of the frequency response ) takes `gpu: false`.
