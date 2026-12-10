# Keep Kokoro With the Game's Lexicon, and Spell Out What Neither Holds

## Status

Folded into docs/voice-speaking.md "The Speaking Voice", 2026-12-10.

## Context

ADR 0020 decided that a word in neither Kokoro's lexicon nor the game's gets sounds instead of being spelled out:

- from the lexicons, for a plural, a possessive or a compound;
- otherwise from misaki's British model, run in C#;
- with the app handing the voice whole sentences as phonemes.

The developer accepted it after hearing the candidates (#329). **This supersedes ADR 0020 in full.**

The developer then weighed ADR 0020's cost against what it buys:

- **Memory is the constraint.** Star Citizen leaves a 16 GB PC little to spare, and the app already holds about 210 MB for speech-to-text and about 580 MB for Kokoro with voice on (ADR 0017).
- **ADR 0020 adds to that.** It needs the model's weights, about 3 MB, plus Kokoro's lexicon held with every word's sounds rather than its words alone. That lexicon is 192,000 entries, likely tens of MB.
- **It also adds code to keep.** The app would own its own text front end (joining words and punctuation as sherpa-onnx does), plus the model's forward pass.
- **The gain is modest.** The model's sounds were plausible, but often stressed wrongly. Spelled-out words are unwelcome, but the developer judged that the cure might be worse than the disease.

**The voice itself is to be reconsidered later**, so the choice made here is for now. These options came up in the same discussion, and are kept in #335 so that they are not lost:

- **A cloud voice.** Google's Chirp 3 HD has 1 million characters a month free, but needs a Cloud project with billing enabled.
- **Several voices behind one interface**, chosen by the player.
- **Newer local models that sherpa-onnx 2.0.3 already runs**: Kyutai's Pocket TTS and Supertone's Supertonic 3.

## Decision

**Kokoro stays the only voice, with Kokoro's lexicon and `game-lexicon.txt` as they are; a word in neither is spelled out and counted, as ADR 0015 decided, and the game's lexicon is grown by hand for the names worth fixing.**

- **ADR 0015's "No word is skipped silently" holds again**: a word in neither lexicon is spelled out letter by letter, and the log counts it without naming it.
- **`game-lexicon.txt` is the fix for a word heard spelled out**: one line in Kokoro's symbols, with the test of the words the app is known to say.
- **`quartermaster voice lexicon-gaps`** stays, to show which words would be spelled out and to pick the ones worth an entry.
- **Nothing is added to the app's memory for this**: no model, and no lexicon held with its sounds.

## Alternatives

- **ADR 0020**: split, then misaki's British model, with the app handing the voice phonemes. Not kept: its memory and its code cost more than the better-sounding names are worth on a 16 GB PC beside the game.
- **ADR 0020's split alone**, without the model. Plurals and possessives need the stem's sounds, so this still means holding Kokoro's lexicon with its sounds and handing the voice phonemes. Not chosen, for the same memory.
- **Splitting a compound in the text** ("datacenter" handed on as "data center"): no memory beyond the word list the app already holds, but it covers compounds only. Not decided here; it can be added later without a new ADR, since no word is then spelled.
- **Another voice**, cloud or local. Left to #335, so that it is weighed on its own.

## Consequences

- Names of the game not in either lexicon are still spelled out: 523 distinct words on the developer's store and ledger (#328). The common ones are fixed one entry at a time.
- The app's memory is unchanged by the speaking voice's words.
- #330 and #334, which built ADR 0020, are not to be done.
- The throwaway build of #329 stays outside the repo. Its table of the model's sounds can still guide a hand-written entry in `game-lexicon.txt`.
