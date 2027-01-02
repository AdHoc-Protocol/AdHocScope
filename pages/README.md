# The site on GitHub Pages

The front page of the project, with the [viewer](../viewer/README.md) running inside it in demo mode: a simulated
instrument in the page makes the signal, so a visitor needs no hardware.

| File | What it is |
|:--|:--|
| `build.mjs` | builds the viewer and writes the site into `pages/site` |
| `template/` | the front page: the page, its style, the oscilloscope behind the title and the script of the frame |
| `instruments.mjs` | the cards of the instruments, and the screenshots of real boards |
| `scenes.mjs` | the buttons of "Try this now": an instrument, a signal of the demo and what to say |
| `thumbs.mjs`, `thumbs/` | the pictures of the viewer on the cards and buttons, taken with Edge or Chrome |

The site is built **on your computer**, because the repository does not contain the generated code that the viewer
needs. A GitHub Actions job cannot build it from a clone of the repository.

## Build

Node.js 23 or newer.

1. Generate the code of the protocol: see [Get the code and build](../README.md#get-the-code-and-build).
2. Build:

   ```bash
   cd pages
   npm install
   node build.mjs
   ```

The site is in `pages/site`, which git ignores. `node build.mjs <folder>` writes it to another folder.

The script ends with an error and a list when the site must not be published: a card without its picture, an instrument
of the protocol that `instruments.mjs` does not have, a signal that the viewer does not have, a link that leads nowhere,
a part of the page whose license it cannot find.

| Option | What it does |
|:--|:--|
| `--repo=<folder>` | builds from another copy of the repository |
| `--source=<address>` | the address of the repository that the site links to, by default `https://github.com/AdHoc-Protocol/AdHocScope` |

## What is in the site

| Address | What it is |
|:--|:--|
| `/` | the front page |
| `/l/` | the viewer, the same page that `viewer/build.mjs` builds, with one script added: it starts in demo mode whatever its address says |
| `/l/?instrument=<name>&demo&signal=<id>` | the screen of one instrument with one signal |
| `/licenses.html` | the licenses of what is in the viewer and the credits of the pictures |

A visitor can still press disconnect on the live page and then **USB** to use a real instrument.

## Look at it before you publish

Serve the folder `pages/site` with any web server of static files and open its address in a browser.

## What gets published

The site holds **compiled** code. Anyone can download it:

- the viewer;
- the code that the AdHoc generator wrote for the viewer from the protocol description, compiled and minified. You may
  distribute it (see `LICENSE-GRANT.md` beside the generated code);
- the **AdHoc protocol runtime library**, compiled and minified. It has the PolyForm Shield license. The license requires
  that its notice and terms go with every copy: the script puts them on `licenses.html`;
- AdHoc-uPlot, Rough.js and the handwritten fonts, with their licenses on the same page;
- the pictures of the instruments, with their credits on the same page.

The site holds no firmware, no keys and no description files.

## Publish

The site lives in the branch `gh-pages` of this repository: one commit without history, so that the compiled code does
not come into `main` and does not grow the repository. GitHub serves it at
<https://adhoc-protocol.github.io/AdHocScope/> ( **Settings → Pages**, source **Deploy from a branch**, branch
`gh-pages`, folder `/` ).

Each time the viewer or the front page changes:

```bash
cd pages
node build.mjs
node thumbs.mjs          # new pictures of the viewer for the front page, then build once more
node build.mjs
cd site
git init -b gh-pages
git add -A
git commit -m "Demo site"
git push -f https://github.com/AdHoc-Protocol/AdHocScope.git gh-pages
rm -rf .git
```

All pages of one `github.io` account share the storage of the browser, so a setting that a visitor changes in one page of
the account, for example a folded panel, can show up in another.
