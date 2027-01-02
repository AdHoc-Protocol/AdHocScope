# Releases

The workflow [release.yml](../workflows/release.yml) builds the viewer, the program (gateway) and the firmware on GitHub and
puts them into a release.

## Set it up once

The repository does not hold the code of the protocols: the workflow gets it from the AdHoc generator, and the generator
knows you by your personal volatile UUID
( [how to get one](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/GETTING_STARTED.md) ).

1. Repository **Settings** → **Secrets and variables** → **Actions** → **New repository secret**.
2. Name `ADHOC_UUID`, value your UUID.

The generator may replace the UUID during a generation. The workflow then warns, and the new one has to go into the
secret before the next run. To have the workflow do that itself, add a second secret `ADHOC_SECRETS_TOKEN`: a
fine-grained token for this repository alone with the permission "Secrets: read and write".

## Releases come by themselves

Every push to `main` builds everything and replaces the release with a new one, `v1.0.<run number>`. Only one release
exists at a time, so that no old commit stays behind a tag. "Run workflow" on the Actions page does the same by hand.

The release gets the viewer, the program for each system, one archive per instrument with the files that are written into
it, their SHA-256 sums and the licenses.

## The viewer and the program

| File of the release | What it is |
|:--|:--|
| `AdHocScope-viewer-<tag>.zip` | The web page, one file. |
| `AdHocScope-win-x64-<tag>.zip` | The program with the page, for Windows. Nothing has to be installed. |
| `AdHocScope-linux-x64-<tag>.tar.gz`, `-linux-arm64-`, `-osx-arm64-` | The same for Linux and macOS (arm64 and macOS were not tried). |

The runtime of the generator does not have the tap of the wire that the gateway reads packs with, so
[wiretap.py](wiretap.py) adds it. [apps.sh](apps.sh) builds both, and it runs on any Linux computer with the same tools.

## What firmware is released

| Released | Built to check only, not released |
|:--|:--|
| DSO-510, 5012H, DSO150, STM32F103, STM32G431, STM32G474 | DSO-TC3, FNIRSI-1013D, FNIRSI-2C23T, FNIRSI-2C53T, Hantek-2xx2, ZT703S |

The firmware of the second column is based on GPL projects, and the AdHoc runtime library in it has the PolyForm Shield
license, which the GPL does not go with: its binaries must not be given out. The DSO-TC3 image also needs FNIRSI's own
firmware. The OWON VDS3102 is not built here: its firmware is made for each instrument. The notes of the release and
the main README link to the place where the firmware of each of these instruments is got.

The build of one instrument is [build.sh](build.sh), and it runs on any Linux computer with the same tools.
