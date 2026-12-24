# ADR-0012: Name matching and screening lists

- Status: Accepted
- Date: 2026-12-23

## Context
ADR-0003 compares the sorted names as one text. Measured with invented names, that misses real matches, the worst error
in screening: a missing second name or surname lowers the score too much, and a typo in a first letter changes the order.
The list must also be replaceable by a vendor's (ADR-0001), and an old screening must stay explainable.

## Decision
**Comparison.** The higher of two scores counts. This replaces the comparison rule of ADR-0003; the rest of it stands.
- *Sorted text:* Jaro–Winkler over the sorted tokens as one text.
- *Token alignment:* each token of the shorter name is paired with a different one of the longer name, best pair first,
  then by position. The score is the average, weighted by the length of the shorter name's tokens. It is 0 with fewer than
  two tokens or when a pair is below 0.80. With as many tokens, the shorter name has fewer letters, then comes first in
  ordinal order, so the direction never matters.
- Jaro–Winkler: prefix weight 0.1, up to 4 characters, only above a Jaro of 0.7. Half of an odd number of transposed
  characters keeps its fraction.
- Scores and pairs are rounded to 4 decimals and then compared. The threshold is 0.88 and is stored with each version.
- The rule has a version number in code, `NameMatching.RuleVersion`. Every change that can change a
  score, or which name of an entry is kept, raises it.
- **Version 2 (2026-12-24, Brief #15): an entry keeps its name with the highest score, and between equal scores the one with the higher
  sorted text, then the first.** Version 1 kept the first of equal scores. So a main name with one part more won over another name
  that was equal, and `DifferentName` was accepted (VT-R-025). No score changes, and past runs keep version 1.

**Normalization.** Unicode compatibility decomposition without marks, lower case, a fixed table for letters that do not
decompose, no apostrophes or invisible fillers, and honorifics removed at the start only.

**Lists.** `IScreeningListSource` has its editions in order, and the oldest one that is not published is offered (ADR-0021).
`VeriTier.Adapters.ScreeningLists` embeds synthetic ones, made by `scripts/new-screening-edition.ps1`; a test pins the SHA-256 of each. Publishing copies it into a new version that no code changes.
The newest version is the active one. An edition that breaks a rule throws, without names in the message.

| Customer | List | Sorted text | Alignment | Result |
| --- | --- | --- | --- | --- |
| Zorvan Quillmar | Zorvan Quillmar Bestrane | 0.7194 | 1.0000 | 1.0000 |
| Zorvan Quillmar | Zorvan Aldrec Quillmar Bestrane | 0.5165 | 1.0000 | 1.0000 |
| Belmira Tostrevo | Velmira Tostrevo | 0.5417 | 0.9556 | 0.9556 |
| Anselka Delatrovene | Anselka de la Trovene | 0.9810 | 0 | 0.9810 |
| Zorvan Quillmar | Zorvan Tostrevo | 0.5847 | 0 | 0.5847 |
| Zorvan Quillmar | Belmira Quillmar | 0.5727 | 0 | 0.5727 |

False pairs were counted on a set made for this ADR, not the one of Brief #07: 60,000 unrelated pairs of names built from
22 syllables, dense on purpose. Sorted text alone gave 46 and the rule 53, both on that set.

One customer against the 240 entries takes about 4 ms, and the longest customer name (100 one-letter tokens) about 11 ms.
With names of 100 characters on the list too, it takes about 75 ms (2026-12-23, Release build, development machine).

## Measured with demo data
2026-12-23, rule version 1, edition `2026-12` (240 entries). **Invented names do not predict the rate with real ones.**

On the 200 demo files, all 40 planted hits were found and no other file gave a hit. Eight planted files also hit a second
entry.

`MatchingMeasurement` in the unit tests, which a normal run skips, compares 5,000 generated customers with every entry. The
demo names share no syllables with the list and gave no hit at any threshold. The worst case is a name mixed from
words of the list. "Lost" counts matches of one person below the threshold, over all 240 entries.

| Threshold | 0.84 | 0.86 | **0.88** | 0.90 | 0.92 | 0.94 | 0.96 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Hits per customer, demo names | 0 | 0 | **0** | 0 | 0 | 0 | 0 |
| Hits per customer, words of the list mixed | 1.78 | 0.83 | **0.38** | 0.19 | 0.09 | 0.03 | 0.01 |
| Of these, weak | 8220 | 3833 | **1760** | 864 | 412 | 160 | 51 |
| Of these, strong | 675 | 322 | **153** | 65 | 36 | 11 | 6 |
| Lost, the six planted variations | 0 | 0 | **0** | 0 | 0 | 0 | 0 |
| Lost of 240, first letter of every word wrong | 16 | 16 | **22** | 33 | 81 | 221 | 239 |
| Lost of 240, an initial instead of the first name | 101 | 104 | **107** | 122 | 172 | 206 | 236 |

**The threshold stays at 0.88** (the owner's decision). 0.86 doubles the hits to recover 6 of 240, and 0.90 loses 11 more.

**Known weakness.** An initial instead of a first name loses 107 of 240. No threshold solves it: 0.84 still loses 101. The
answer would be a later change of the rule, with a new `RuleVersion`.

**Rule version 2**, measured on 2026-12-24: it keeps another name in none of the 48,000 pairs of the demo data, and in 8 of the 2,400,000
of `MatchingMeasurement`, all below the threshold. None of its 1,913 hits changes.

## Consequences
- There are more weak hits to dismiss. That is the price of not missing one.
- Known errors, labelled in `NameMatchingTests`: an initial often misses (measured above), and close surnames after an equal first name hit.
- Other alphabets are not transliterated, so a name does not match its Latin form, and letters that only look Latin pass
  as others. Marks are removed in every alphabet, so some of their letters merge.
- A customer name without a letter to compare throws instead of giving no hits. Saving and submitting refuse it before
  that, as `invalid` on both names (ADR-0013).
- Nothing in the database stops an owner from changing a published version.

## Rejected options
- **Sorted text alone:** misses real matches. **Alignment alone:** misses joined particles.
- **Every pairing of tokens:** a long name would make it explode.
- **Uploading the list:** an attack surface, and larger than the body limit.
- **List rows in a migration:** publishing would be a deploy, without an author.
- **Reading the source on every screening:** past runs could not be explained.
