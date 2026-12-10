# Take Prices and Shops From UEX, and Everything Else From the Archive

## Status

Folded into docs/security/cloud-services.md "UEX's Terms" and "The Price Download", 2026-12-10.

## Context

The crew member's scenarios need facts that no source the app reads gives (`docs/crew-member.md` "The Facts and Their Sources"). Community services collect some of them. Calling one would be a new outside service (DATA-16), with its own terms, key and freshness. The question was #371, and the developer decided it in the session that answered it.

The probes of `Data.p4k` (#372, #373, `docs/game-data.md`) narrowed what the archive lacks:

- **It holds** ships, their cargo, fuel and stock loadouts, components and their stats, items, blueprints and their recipes, contracts with their factions and standings, and where each resource may be found.
- **It lacks** prices and which shop sells an item, which the game's servers set. The shop inventories it does hold are encrypted and likely stale (#375).
- **It also lacks** a refining method's yield, time and cost: there is only its name and a line of text.

The services, as their public pages describe them:

- **UEX** (`uexcorp.space`, API 2.0): commodity and item prices by terminal, from players' reports and trade logs. It needs a bearer token from an app the player registers, and allows 60 requests a minute. No licence or terms were found.
- **The Star Citizen Wiki API**: ships, items, places, missions and commodities, from the game's files. It needs a token from an account on the wiki.
- **Regolith**: mining places, ores and refining. No key or licence was found.
- **`scunpacked-data`**: the game's files unpacked as JSON. Its licence is not confirmed.

ADR 0018 already builds the places from the player's own archive, so that an answer matches the build the player plays.

## Decision

**The crew member reads everything the archive holds from the player's own archive. It takes only prices, and which shop sells an item, from a community service: UEX, with the player's own token, as whole public tables downloaded at most once a day. It uses UEX only once UEX's terms allow it.**

- **The archive comes first.** Ships, components, items, blueprints, contracts, factions and mining are read from `Data.p4k`, as ADR 0018 reads the places. No community service is asked for a fact the archive holds.
- **UEX alone**, for:
  - commodity buy and sell prices at each terminal;
  - which shop sells an item, and at what price;
  - fuel prices where UEX lists them.
- **No service for refining.** A refining method's yield and time stay unknown, and the crew member says so. A refinery job's time comes from the player, which is all "Where to Mine" needs.
- **The player's own token**: the player registers an app at UEX and gives the crew member its token. Giving it is their consent to the download. The token is kept as DATA-15 says. Without a token there is no download, and the crew member says prices and shops are not known.
- **Whole tables, once a day**: the download is UEX's tables of all prices, never a query for a place, an item or a commodity the player named, so that a request says nothing about what the player plans. It runs on its own, at most once a day, so that prices stay as fresh as UEX's reports without the player having to ask.
- **Kept on the PC and stamped**: the tables are kept with the time they were downloaded. An answer from them says the price is as players reported it, and how old the table is. Where they are kept is the store's design (#367).
- **The terms come first.** UEX is not called until its terms, or UEX's word, allow an app such as this one to use it. Checking them and writing the security requirements for the download is #379.

## Alternatives

- **A community service for the universe as a whole**, such as the Star Citizen Wiki API. Not chosen by the developer: a key for every player, the service's freshness and terms, and data that may not match the build the player plays. The probes showed that the archive holds almost all of it.
- **Regolith for refining as well.** Not chosen by the developer: a second outside service and its terms, for figures no scenario needs. "Where to Mine" needs only a job's time, which the player tells the crew member.
- **No community data.** Not chosen by the developer: "Avoiding an Empty Run" and "The Shopping List" would wait with no end in sight, since no other source gives prices.
- **Download on the player's command.** Not chosen by the developer: prices would go stale without the player noticing. Registering the token is already their consent.
- **Read the archive's encrypted shop inventories.** Not taken here: they would not give live prices anyway, and reading them is #375's question.

## Consequences

- What the crew member says of the universe matches the player's build, except for prices, which are the community's and are said to be.
- One outside service, one set of terms, and one token the player registers. A player who registers none loses only prices and shops.
- The app makes a request the player did not make at that moment. It is bounded and carries nothing about the player, but it is the first, so the threat model and `docs/security/cloud-services.md` gain requirements for it (#379).
- A UEX that changes its API, its terms or its limits takes prices away. The rest of the crew member is untouched.
- Prices are only as good as players' reports, so a price may be old or missing at a terminal.
- A refining method's yield and time are not known, and a scenario that would compare methods cannot.
