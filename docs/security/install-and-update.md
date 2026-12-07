# The Install and Its Updates

What the installer, the app's updates and uninstalling must do, so that a new way for code to reach the PC can't bring someone else's code, and so that nothing of Velopack's reaches the player's data. The install, the update and the uninstall are ADR 0045's. Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `INSTALL`. The threats these answer are T51 to T55 and T58 to T61, and from `[Public]` T56, in `docs/security/threats-by-boundary.md` "B12: The Install, Its Updates and the PC". The packing on the developer's PC is `docs/security/development.md` "The Package", and the named events the uninstall uses are `docs/security/local-endpoints.md` "The Named Events".

## The Install and Its Folders

Velopack's `Setup.exe` installs the app into `%LOCALAPPDATA%\MagsApp`, with the app in `current\` and Velopack's `Update.exe` beside it. The player's data stays in the app's own folder under the local application data (DATA-1), apart from it. An update replaces `current\`, and uninstalling deletes the whole install folder, with anything written into it (T53, T54).

> **INSTALL-1** `[Install]` The installer MUST install the app per user and without elevation, into a folder of its own under the player's local application data unless the player names another, and MUST NOT give any account access to it beyond what Windows gives a new folder there, as DATA-2 says of the data folder (T53). The Visual C++ runtime's own installer, which Velopack starts only when the runtime is missing, asks for elevation itself (T59).

> **INSTALL-2** `[Install]` The background app MUST check, at its start and before it opens its log or writes anything, that its data folder is not the install's root, not inside it, and does not hold it, and MUST otherwise tell the player why, naming no path, and exit (T54). The install's root is the parent of the executable's folder when that folder is Velopack's `current\`, and otherwise the executable's folder, so that a copy run from `artifacts/publish/` is checked too.

> **INSTALL-3** `[Install]` Velopack's installer, its `Update.exe` and the app's install and uninstall hooks MUST NOT change or remove anything in the app's data folder (T54). The app's own shutdown, which the uninstall hook asks for (INSTALL-4), writes there as it always does. Taking the data away is the player's to do by hand, and the documents for the player say where it is.

## Uninstalling

Velopack runs the app's uninstall hook for at most 30 seconds, with no UI, before it deletes the install folder.

> **INSTALL-4** `[Install]` The uninstall hook MUST ask the running background app to quit as the tray's "Quit" does, and MUST wait for it to end, for at most 20 seconds, before Velopack removes a file, so that no write to the ledger is cut off (T54). A write cut off regardless is a torn record, which the ledger sets aside (DATA-9).

> **INSTALL-5** `[Install]` The uninstall hook MUST delete the Run key's value when it names this install's executable, and MUST NOT change it when it names another copy (T58).

## The Update Feed

The feed is a folder or a URL that the settings name, `updateFeed`, with none by default (ADR 0045). It carries no key and nothing of the player's, so the `CLOUD` rules on requests don't hold for it, and INSTALL-7 is its CLOUD-1. Nothing signs the feed or its packages: a package is trusted by the size and hashes the feed gives for it, so the feed is a source the player chose, and whoever can write it can list a package of their own (R19).

> **INSTALL-6** `[Install]` The app MUST look for an update only at the feed `updateFeed` names, and nowhere when it names none, which is the default. A feed MUST NOT be compiled into the executables, nor taken from Velopack's defaults, an environment variable or a response (T52). So the developer's feed is never in the repo or the executable.

> **INSTALL-7** `[Install]` A feed named by a URL MUST be read only over HTTPS, with Windows' certificate checks left on, and a redirect to an address that is not HTTPS MUST be refused. A URL that is not HTTPS MUST be refused with no request made, and the player told (T52). CLOUD-12 holds the model files' downloads to HTTPS the same way, though their address is the code's and the feed's is the player's.

> **INSTALL-8** `[Install]` The app MUST read the feed's own file up to a bound the code names, and MUST write a package no further than the size the feed gives for it, deleting what was written past it. A check or a download that fails MUST NOT be retried before the app's next start or the game's next stop (T60).

## Checking an Update Before It Is Applied

> **INSTALL-9** `[Install]` An update MUST be applied only once its full package was checked against the size and the SHA-256 that the feed gives for it. Each delta downloaded MUST be checked against its own entry's SHA-256 before it is used, and the full package rebuilt from deltas against the full release's SHA-256 before it is applied. An update whose feed entry gives no SHA-256, or whose package or delta differs, MUST be refused, and nothing of it kept (T51).

> **INSTALL-10** `[Install]` An update MUST be applied only for a package whose ID is the install's own and whose version is above the installed one, so that a feed can't roll the app back to an older build with a flaw since fixed (T51).

> **INSTALL-11** `[Install]` An update MUST be applied only while the game isn't running, at the app's start or on the player's click on the tray's item, and never by Velopack's own apply at start (`SetAutoApplyOnStartup(false)`), so that an update never stops a session (T55).

## What an Update Sends and Logs

> **INSTALL-12** `[Install]` The app's log MUST NOT hold the feed's path or URL or the install's path, since each may name the player's account, and an exception of Velopack's is logged as DATA-6 says. Velopack's library, in the app's process, MUST log through the app's log under this rule, or not at all. A test MUST give the feed and the install marker paths, run the check, the download and the apply through them, and fail if a marker appears in the log (T61). What Velopack's own executables log outside the app's process is accepted as R21.

> **INSTALL-13** `[Install]` A request to a feed MUST carry nothing about the player or the install but what Velopack sends to pick the package: the install's pack ID, its installed version, and the PC's architecture, operating system and runtime ID. It MUST carry no identifier that links one check to the next, and no value from the ledger or the settings, the feed's own address aside (T56, DATA-16).

> **INSTALL-14** `[Public]` A feed on a host that is not the player's own MUST be read on a timer of the app's own, never at the game's start or stop, so that its host doesn't learn when the player plays (T56). Written in full when publishing decides the default feed.

## Signing

Nothing is signed for now: the installer, the executables, the packages and the feed (ADR 0045). A package the developer builds on their own PC carries no mark of the web, so SmartScreen doesn't stop it, and only the developer installs the app. What that leaves open is accepted as R19. Signing is decided with publishing, since a downloaded, unsigned `Setup.exe` is what SmartScreen warns about, and a signature is what would let the app tell its own package from another (T31).
