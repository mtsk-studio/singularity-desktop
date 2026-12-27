# Media storage proposal

Pending maintainer approval. No files have moved.

## Measurements

`git ls-tree -rl 4649837` reports 248 tracked files totaling 292,951,049 bytes (279.4 MiB). The local full clone had 263.73 MiB of packs according to `git count-objects -vH`. These are different measurements. Generated build outputs are excluded.

| Type | Bytes |
| --- | ---: |
| MP4 | 155,201,368 |
| WAV | 70,779,402 |
| WebP | 25,189,052 |
| PNG | 18,966,805 |
| Close animation BIN | 18,261,201 |
| WebM | 2,522,860 |

The largest file is `top-quarter.mp4` at 63,241,703 bytes. Move only the six MP4s, two WebMs and `close-hole-frames.bin` after approval. This removes 175,985,429 bytes (60.1%) from future source trees. Leave README images inline and keep audio out of any separate download while its rights are under review.

## Options

| Option | Build changes | Cost and trade-offs |
| --- | --- | --- |
| Git LFS | Track the nine paths in `.gitattributes`, enable `lfs: true` on the shared Windows checkout, install Git LFS locally, and fetch objects before tests. Keep the ledger check. | Convenient for frequent edits. Each changed version consumes its full size. Actions and contributor downloads use the owner's allowance. [GitHub includes](https://docs.github.com/en/billing/concepts/product-billing/git-lfs) 10 GiB each of storage and bandwidth on Free/Pro and 250 GiB each on Team/Enterprise Cloud. |
| GitHub release assets (recommended) | After separate publication approval, attach the nine files to a dedicated, non-latest media prerelease outside the app version scheme. Pin that tag and exact paths in source. Run the same download script locally and in both Windows jobs before test/build. | [GitHub documents](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases) a limit below 2 GiB per asset and no total release size or bandwidth limit. No LFS charges. Requires an extra initial download and continued availability of old media versions. |

For example, 100 full uncached fetches use 16.39 GiB. With an otherwise unused 10 GiB allowance and paid overages enabled, the illustrative bandwidth overage is about $0.56 using [GitHub's published metered rates](https://blog.github.com/changelog/2024-06-03-new-enterprise-accounts-have-metered-billing-for-git-lfs/) of $0.0875/GiB and $0.07/GiB-month for additional storage. Confirm the actual plan, budget and rates in the [calculator](https://github.com/pricing/calculator) before enabling billing. Jobs that fetch twice count twice. Runner time and artifact retention are separate for both options.

## Migration safeguards

Download only missing assets to temporary files. Verify SHA-256 against the checked-in ledger before moving them to their existing paths. Recheck any cache hits. Fail on missing or mismatched bytes and run the full distribution check. Preserve offline rebuilds once populated. Keep public release checks and the installed app unchanged. Never resolve media through the updater's latest release endpoint.

Either approach leaves existing blobs in Git history. A shallow checkout benefits immediately, while full clones still carry historical data. Rewriting history and publishing a media release would each require separate approval.
