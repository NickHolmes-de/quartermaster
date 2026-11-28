# Threat Model

What the project must defend, against whom, and which threats drive the rest of `docs/security/`. It runs STRIDE (spoofing, tampering, repudiation, information disclosure, denial of service, elevation of privilege) across each trust boundary, scores each threat, and ranks them; those that score highest are the driving threats, each with its mitigation and what remains of it accepted as a risk.

Threats are `T` and accepted risks `R`, numbered so that other documents can cite them, and a number is never reused. This document holds no requirements of its own: a mitigation cites the requirements that carry it (`<PREFIX>-1`).

## Method

Each threat is scored by likelihood and impact, each from 1 to 5, and its score is their product. A threat is scored as it would stand in the last phase with none of the mitigations, so that the score says what the mitigation is for. The "From" column gives the phase the threat begins in, when its actor can first carry it out, which is the latest phase its mitigation's requirements may be tagged with.

| | Likelihood | Impact |
|---|---|---|
| 1 | <Rare: …> | <Nuisance: …> |
| 2 | <Unlikely: …> | <Minor: …> |
| 3 | <Possible: …> | <Serious: …> |
| 4 | <Likely: …> | <Severe: …> |
| 5 | <Expected: …> | <Critical: …> |

The driving threats are those scoring <12> or more, and every threat of impact 5 whose likelihood is 2 or more, since a critical outcome is not made acceptable by being unlikely. Under each boundary, a STRIDE letter with no line was considered and found nothing beyond the lines given.

## Assets

Ranked, the first the most important.

1. **<Asset>**: <why it matters, and what its loss costs>.

## Actors

| Actor | Motive | Typical attacks | Threats | From |
|---|---|---|---|---|
| **<Actor>** | <what they want> | <how they go about it> | <T1> | `[<phase>]` |

## The Threats, by Boundary

L is likelihood, I impact, S the score. The mitigation column is short; the driving threats have theirs in full in "The Driving Threats".

### B1: <One Side and the Other>

| ID | Threat | STRIDE | L | I | S | From | Mitigation |
|---|---|---|---|---|---|---|---|
| T1 | **<Threat>**: <what happens> | <S, T, R, I, D, E> | <L> | <I> | <S> | `[<phase>]` | <the requirements that carry it, or "Driving, 1st"> |

## The Driving Threats

Ranked by score, the highest first, and among equal scores the higher impact first. A threat ranked above its score says why.

1. **T<n> <Threat>** (<S>). <The mitigation in full, citing the requirements that carry it; what remains, accepted as R<n>.>

## Accepted Risks

What remains of a driving threat after its mitigation, and the low threats as they stand, accepted by the developer, each with its reason and what reopens it. A risk's "Revisit" coming true runs the threat model again over it; the risk is then accepted again, narrowed, or given a mitigation.

| ID | Risk | Why it is accepted | Revisit |
|---|---|---|---|
| R1 | <what remains, citing its threats (T1)> | <the reason> | <what reopens it> |

## Running It Again

The threat model is run again over what changed, so that a new threat finds its mitigation before the phase that exposes it closes:

- **An architecture change** that moves a trust boundary: its ADR names running the threat model again as a consequence.
- **A phase starting**: its milestone scores again the threats that begin in it, for what it actually builds.
- **Something new crossing a boundary**: a new public endpoint, an outside service, or a new kind of input.
- **An incident**, or an accepted risk's "Revisit" coming true.

Running it again means walking STRIDE over the boundaries that changed, scoring new threats with new numbers and changed ones again, and moving a threat in or out of the driving threats as its score says. A threat that no longer applies is deleted, and its number is not reused. What it finds that is not fixed at once is filed as an issue with the `area:security` label.
