# Singularity 1.2.0 validation

These results summarize local checks on the Windows renderer and installer. See the [release](https://github.com/mtsk-studio/singularity-desktop/releases/tag/v1.2.0) for the public binary and its SHA-256 checksum.

## Graphics and recovery

The native renderer matched three reference starfields pixel for pixel. Recompiling all 22 shader outputs produced identical bytecode. Checks covered independent star, nebula and debris layers, both disc views, cinematic effects, icon paths and pause and resume.

In the browser fallback, clearing the background canvas while orbital stars continued to move reproduced the missing sky. Recovery restored the distant stars, nebula and debris even without a graphics restoration event. The original Windows trigger remains unknown.

## Memory under load

Two 360-frame playback runs on the versioned build peaked at 90.2 and 99.5 MiB of private resident memory. Separate full-scene stress runs sampled the renderer every 50 ms, including transitions.

| Final workload | Samples | Private resident | Commit | Total working set |
| --- | ---: | ---: | ---: | ---: |
| Delayed frames and three 2.5 second interruptions | 1,701 | 137.31 | 161.04 | 225.34 |
| Concurrent Inno Setup LZMA2/max compression of the non-video payload | 1,593 | 113.29 | 140.70 | 199.69 |

Playback resumed after all three interruptions. Private resident memory excludes shared pages. Commit includes nonresident allocations. The working set also counts shared pages. The 100-150 MiB target applies to normal native playback. Short peaks, multiple displays, drivers and other effects can push usage higher.

## Graphics activity and battery policy

Each mode ran in a separate desktop renderer during development. Edge and Top used a 1080-square live target with 10,000 stars, dust and debris. Video used 260 stars. Each stage included 28 memory samples. GPU values show mean activity on the busiest matching process engine after initialization.

| Mode | Stage | Mean private MiB | Peak sample MiB | CPU % of one core | GPU 3D % | GPU decode % |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Edge | Playing | 109.0 | 115.1 | 8.1 | 16.21 | 0 |
| Edge | Paused | 115.2 | 115.3 | 0.2 | 0 | 0 |
| Edge | Battery policy | 108.8 | 116.3 | 0.9 | 0 | 0 |
| Edge | Resumed | 121.8 | 121.9 | 8.0 | 16.32 | 0 |
| Top | Playing | 118.5 | 118.5 | 15.7 | 28.35 | 0 |
| Top | Paused | 118.5 | 118.5 | 0.2 | 0 | 0 |
| Top | Battery policy | 112.0 | 119.6 | 1.3 | 0 | 0 |
| Top | Resumed | 125.0 | 125.1 | 13.9 | 24.64 | 0 |
| Video | Playing | 108.5 | 113.1 | 18.9 | 7.52 | 13.91 |
| Video | Paused | 107.4 | 109.2 | 2.3 | 0 | 0 |
| Video | Battery policy | 75.7 | 101.2 | 1.0 | 0 | 0 |
| Video | Resumed | 155.5 | 160.3 | 20.6 | 6.61 | 17.95 |

The simulated battery transition switched to a static image and a 125 ms idle timer. Both GPU counters fell to zero. The resumed video peak exceeded the memory target. Earlier stress runs under concurrent load reached 195 MiB. These observations do not establish a memory cap or isolate battery drain. A physical discharge measurement included other work and had no app-off baseline.

## Installation and updates

The offline Windows Server 2025 evaluation VM exercised the production installer before the version bump. Its development build still reported 1.1.0. The public 1.2.0 binary has a different checksum.

- Upgrading public 1.0.0 kept the current account's settings. All 367 payload files matched their expected hashes.
- After per-user removal, installation under Program Files retained preferences and registered the startup service. A separate standard account started the app through the service after opting in.
- Repair worked while the wallpaper was active. Canceling removal kept the process, data and service. Confirming removal cleared the installation, account data and service. The guest stalled during restart and required a cold boot to check for leftovers. Shared WebView2 remained installed.
- The 1.1.0 updater detected public 1.2.0 and verified the complete 265,642,553-byte download, SHA-256 checksum and embedded version. The download check stopped before launching setup.

Remaining coverage includes more Windows 10 and 11 client configurations, mixed-DPI displays, alternate administrator credentials, multiple populated accounts during removal and interrupts during active audio or icon recovery. See the [signing requirements](../build/README.md#signed-builds) for separate distribution checks.
