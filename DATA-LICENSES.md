# Data licenses

The source code and build scripts are [MIT](LICENSE). Data assets are licensed separately; the MIT grant does not relicense them.

| Asset | License | Provenance |
|---|---|---|
| `data/VietnameseRules.tsv` | [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | Independently authored VietSpell v3 rule table. |
| `data/JournalismRules.tsv` | [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | Independently authored VietSpell v6 editorial corrections and usage notes; embedded in the add-in assembly. |
| `lexicon-vi.bin` (generated; not in Git) | [CC BY-SA 4.0 International](https://creativecommons.org/licenses/by-sa/4.0/) | Vietnamese Wiktionary contributors via Wikimedia and the Kaikki/Wiktextract raw Vietnamese edition extraction. See [NOTICE](NOTICE). |
| `ngram-vi.bin` (generated; not in Git) | [CC BY-SA 4.0 International](https://creativecommons.org/licenses/by-sa/4.0/) | Vietnamese Wikipedia contributors via official Wikimedia XML dump (`viwiki-20261201-pages-articles1.xml-p1p832082.bz2`). See [NOTICE](NOTICE). |

## Pinned lexicon input (`lexicon-vi.bin`)

- **Archive:** [Kaikki raw extraction](https://kaikki.org/viwiktionary/raw-wiktextract-data.jsonl.gz)
- **Snapshot:** Wikimedia dump **2026-10-02**, extraction **2026-11-03**
- **SHA-256:** `1f0abd21982660b5fc2eff5eb3fbacbed2d9fe8f476af794dbed0d927ffb8187`
- **Source & attribution:** [Vietnamese Wiktionary](https://vi.wiktionary.org/) ([contributor histories](https://vi.wiktionary.org/wiki/Special:RecentChanges), [Wikimedia terms §7](https://foundation.wikimedia.org/wiki/Policy:Terms_of_Use#7._Licensing_of_Content)); extraction metadata: [Kaikki](https://kaikki.org/viwiktionary/rawdata.html), [Wiktextract](https://github.com/tatuylonen/wiktextract).
- **Changes (`tools/build_tier2_data.py`):** selected Vietnamese headwords by part of speech and sense tags; retained 1–3 syllable entries, normalized orthographic variants, removed duplicates, assigned sorted syllable IDs and serialized the indexes (`VSLX` v1). No glosses, examples, or LibreOffice dictionaries are included.

## Pinned n-gram corpus input (`ngram-vi.bin`)

- **Archive:** [Wikimedia Vietnamese Wikipedia dump (`pages-articles1`)](https://dumps.wikimedia.org/viwiki/20261201/viwiki-20261201-pages-articles1.xml-p1p832082.bz2)
- **Snapshot:** Wikimedia dump **2026-12-01** (`viwiki/20261201`, pages `p1p832082`)
- **Official Wikimedia SHA-1:** `b8040175c414cadd9710003925ae054909b85ccb`
- **SHA-256:** `564426089b2a122773c79fd9b37cc325cf25ae8cd38db78527e55f573d0028d7`
- **Source & attribution:** [Vietnamese Wikipedia](https://vi.wikipedia.org/) ([contributor histories](https://vi.wikipedia.org/wiki/Special:RecentChanges), [Wikimedia terms §7](https://foundation.wikimedia.org/wiki/Policy:Terms_of_Use#7._Licensing_of_Content), [dump status](https://dumps.wikimedia.org/viwiki/20261201/dumpstatus.json)).
- **Changes (`tools/build_ngram_data.py`):** extracted main-namespace prose paragraphs (excluding redirects, templates, tables, citations, and references/external-link sections), tokenized clauses into the canonical `lexicon-vi.bin` syllable ID space and sentinel tokens (`0..5`), counted unigrams/bigrams/trigrams, computed discounted Stupid Backoff log-probabilities, pruned by minimum frequency, quantized, delta-encoded, and Deflate-compressed into `VSNG` v1 pinned to the exact `lexicon-vi.bin` vocabulary hash. No LibreOffice dictionaries or commercial news corpora are included.

When distributing generated data assets, keep `NOTICE`, this file, the attribution links, and the CC BY-SA 4.0 license; do not apply additional restrictions to the CC BY-SA data.
