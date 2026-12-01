# Sound a Word in Neither Lexicon From Its Parts, Then misaki's British Model

## Status

Superseded by 0021, 2026-12-01.

## Context

ADR 0015 decided that a word in neither Kokoro's lexicon nor the game's is spelled out letter by letter ("No word is skipped silently"), so that a gap is heard and can be fixed. `quartermaster voice lexicon-gaps` (#328) then counted 523 such words in the names the app can speak on the developer's store and ledger: 519 from the places, 2 from the ships and 2 from the app's own text. Spelling is not a fix for a list that long, and a new patch brings new names. **This supersedes ADR 0015's "No word is skipped silently" point**, and nothing else of it. The task was #329.

The developer decided before the comparison:

- Kokoro stays (ADR 0015).
- A mispronounced name is always better than a spelled one.
- `game-lexicon.txt` stays, as the overrides for names heard to sound bad.

**What the gaps are.** In the `--list` output they fall into five kinds:

- **Plurals and possessives** of words Kokoro knows: "operations", "gardens", "shepherd's", "answers". Kokoro's lexicon lacks many inflected forms.
- **Compounds** of words it knows: "datacenter", "medstation", "cloudrest", "shadowfall", "hydrofarm".
- **English surnames**: "Calhoun", "Hadley", "Breckinridge", "Brentworth".
- **Invented names**: "Thaquray", "Saktigar", "Wikelo", "Klipra".
- **Codes**: "HDMS", "BBR", "CJZ", "Mk", Roman numerals such as "XVI".

**The candidates**, each tried by a throwaway build on the same 55 words from the list (plurals, compounds, surnames, invented names and codes), and on a made-up debrief that uses them. Each was spoken by Kokoro's `bf_isabella` through sherpa-onnx 2.0.3's own tool, with the candidate's sounds as a third lexicon, beside today's spelling:

1. **The split, then rules in code.** First the split: a plural or possessive of a known word gets that word's sounds and the suffix, and a compound of known words gets its parts' sounds. The rest go through the letter-to-sound rules of NRL Report 7948 (Elovitz and others, 1976), 355 rules, read from John A. Wasser's public-domain C of 1985. Their phonemes are mapped onto Kokoro's British symbols, with a non-rhotic r and stress on the first full vowel.
2. **A model alone.** misaki's British fallback model, `PeterReid/graphemes_to_phonemes_en_gb`, is given every word. misaki is Kokoro's own text front end.
3. **The split, then the model** for what is left.

**What the model is.** It is a BART of one encoder layer and one decoder layer, with one attention head, `d_model` 128 and 752,000 parameters. It ships as one `model.safetensors` file of 3,011,692 bytes, in fp32. It reads letters and writes Kokoro's own symbols (the misaki British set: `A I Q W Y`, `ɑ ɒ ɔ ə ɛ ɜ ɪ ʊ ʌ`, `ː`, `ˈ ˌ`, `ᵊ`), so its output needs no mapping.

- **Training:** it was trained on misaki's British gold and silver lexicons, the same source as the `lexicon-gb-en.txt` the app already uses. No espeak-ng output was used, as far as its published training script shows.
- **Licence:** Hugging Face tags it Apache-2.0, as misaki and Kokoro are.
- **No runtime needed:** the model is small enough to run without onnxruntime. Its forward pass is about 200 lines of plain C#: embeddings, one self-attention, one cross-attention, two feed-forward layers and layer norms, decoded greedily. The weights are read straight from the safetensors file, whose format is an 8-byte length, a JSON header and the raw floats. No package and no reflection are involved.
- **Accuracy:** the model's repository states no accuracy. The test was the developer's ear.

**What each costs**, measured in the throwaway build (.NET 11, Release, JIT) on the 55 words, each run 20 times:

| | Rules | Model |
|---|---|---|
| Time per word | 0.003 ms | 10.6 ms, recomputing the whole decoder at each step, with no cache |
| Memory | Next to none | The 3 MB of weights |
| Load | 4 ms, parsing the C source | 3 ms |
| To ship and pin | Nothing: the rules are code | `model.safetensors`, 3 MB |

**How they sounded.**

- **The rules** were poor on names. "Thaquray" came out as "thack-wray", "Hydrofarm" lost its h and its o, and "Calhoun" became "call-hown".
- **The model** read the surnames and invented names plausibly. Its stress was sometimes off ("Calhoun", "Medstation").
- **The split** gave compounds the stress of their parts. With parts of three letters it also broke names that start with a short word ("Had-ley", "Lud-low", "Lev-ski"), so a part needs at least four letters.
- **On codes with no vowel** both candidates gave nonsense ("HDMS" became "ess-dee-em-z" from the model, and "d m z" from the rules).

**The developer listened to all four and chose the third.**

**How the sounds reach the voice.** sherpa-onnx loads its lexicon files once, as the voice is created, and the voice is not reloaded (ADR 0017). So a word's fallback sounds can't be added as a lexicon entry while the app runs. sherpa-onnx 2.0's C API takes a sentence as phonemes instead of text: `SherpaOnnxGenerationConfig.phoneme_codepoints`, through `SherpaOnnxOfflineTtsGenerateWithConfig`.

## Decision

**A word in neither lexicon is given sounds, never spelled out: from the lexicons when it is a plural, a possessive or a compound of words they hold, and otherwise from misaki's British fallback model, run in C#; the app turns every sentence into Kokoro's symbols itself and hands them to the voice as phonemes.**

- **The order for each word**:
  1. `game-lexicon.txt`, so that an override always wins.
  2. Kokoro's lexicon.
  3. A word with no vowel letter (`a e i o u y`) is spelled out, since it is an abbreviation and spelling it is how it is said ("HDMS", "BBR", "Mk").
  4. A plural or possessive of a known word gets that word's sounds and the suffix: `ɪ z` after a sibilant, `s` after a voiceless consonant, `z` otherwise.
  5. A compound of up to three known words, each part at least four letters, gets its parts' sounds, with the stress of the later parts made secondary. The longest first part is tried first.
  6. The model gives the rest.
- **The model** is `PeterReid/graphemes_to_phonemes_en_gb` at revision `d8357d5067fa26a5c34134d6bbcf4bbf000c0ac8`. Its `model.safetensors` is pinned by SHA-256 `4994f474bb6f4584076a4e98189caaec11aa3f773a0d82d5bc263a03dd07e703` (DEV-13).
  - **Its letter and symbol tables** come from the model's `config.json` and are constants in the code beside the pin, so that only the weights ship.
  - **It is run in C#**, with no package and no onnxruntime, decoded greedily up to its 64 positions.
  - **It ships beside the executable**: `scripts/publish.ps1` fetches it from its pinned address and checks it, as it does the DLLs. At 3 MB it is no burden to ship, and so the fallback is there wherever the voice is.
- **The app turns text into phonemes itself.** For each sentence, the voice is handed codepoints in Kokoro's symbols, never text:
  - each word's sounds are looked up or made in the order above, so the app holds Kokoro's lexicon's sounds as well as its words;
  - words are joined, and punctuation is kept, exactly as sherpa-onnx's own lexicon mode does. A test checks that one sentence of known words gives the same samples by both routes.
- **A word that gets no sounds** is left out: one whose letters the model does not know at all, or for which the model gives nothing.
- **The log counts** the words given the model's sounds and the words spelled out, never naming them, since a word can be text from the game. So the developer can tell when to listen for a name worth an override.

## Alternatives

- **The split, then the NRL rules**: no file to ship and almost no time. Not chosen: the rules read names badly, and the developer heard the difference.
- **The model alone**, without the split: simpler. Not chosen: compounds lost the stress of their parts, and a plural the lexicon holds the stem of is surer from the lexicon.
- **A larger model**: `northlight-ai/gpl-free-multilingual-g2p-onnx` (Apache-2.0), with 24 MB of int8 ONNX and a stated 14.7% phoneme error on unseen US words. It would need onnxruntime's C API and a mapping from IPA, for American output. Not tried, since the small British model was judged good enough.
- **`nekwo/misaki-en-us-g2p-onnx`**, the same kind of model as US English in ONNX. Not chosen: it gives American sounds, and it would need onnxruntime for a model this small.
- **Adding the fallback's sounds to a lexicon file and reloading the voice.** Not chosen: each reload adds memory that is never given back (ADR 0017).
- **Spelling every word in neither lexicon**, as ADR 0015 decided. Not chosen: the developer decided that a mispronounced name is better than a spelled one.

## Consequences

- No name is spelled out unless it has no vowel. A new patch's names are spoken without a lexicon change, and `game-lexicon.txt` stays for the names that sound bad.
- The app ships 3 MB more beside the executable. It holds 3 MB of weights while the voice is loaded, and Kokoro's lexicon's sounds as well as its words. The build task measures that memory.
- A word the model gives costs about 10 ms in the throwaway build. A cache of the decoder's past steps would cut it, but a sentence holds few such words.
- The speaking voice's text front end is the app's own code: the lexicon look-up, the joining of words and the punctuation. A change in how sherpa-onnx tokenises text no longer reaches it, and a test holds the two routes equal.
- The model's sounds are sometimes stressed wrongly. Such a name is fixed by an entry in `game-lexicon.txt`, as before.
- A name that is a code with vowels, such as "XVI", gets the model's sounds. A Roman numeral in a name is written as a number before it reaches the voice only if a later task decides to.
- The model's provenance rests on its repository's Apache-2.0 tag and its training script. The repository has no LICENSE file of its own.
