# Scenarios storage design (Android)

## Goal

Keep user-installed BVE route and vehicle packages outside the Unity app bundle, in a user-managed folder named `Scenarios` at the top level of shared internal storage (alongside `Download` and `Documents`), matching the familiar BVE folder-management workflow.

Target path (when Android's document provider grants access):

`/storage/emulated/0/Scenarios/`

The app must not assume that this absolute path is directly readable. Android scoped-storage rules apply.

## Android access strategy

1. Prefer Android Storage Access Framework (SAF) with `ACTION_OPEN_DOCUMENT_TREE`.
2. Let the user grant access to the `Scenarios` directory (or to its parent only when the provider permits this and the app can safely locate/create the child directory).
3. Persist the returned tree URI permission with `takePersistableUriPermission`.
4. Store the URI in app-private preferences; do not store a hard-coded filesystem path.
5. Enumerate and read files through `DocumentsContract` / `ContentResolver` (or a Unity Android bridge), preserving relative paths.
6. Provide a "Change Scenarios folder" action in Settings and handle revoked permissions gracefully.
7. Never delete or rewrite user route files during scanning. Importing, extracting, or updating packages must be an explicit user action.

## Android version and provider limitations

Android versions and document providers can restrict which directories can be selected. In particular, do not assume every device permits selecting the shared-storage root or creating a sibling directory beside `Download`.

If the device does not permit granting access to the top-level `Scenarios` directory, show clear instructions for creating `Scenarios` in the file manager and then selecting that folder in the system picker. Do not silently fall back to an app-private directory, because that would violate the user's requested folder layout. Explain any device-specific limitation and offer a user-selected alternative only with consent.

Avoid requesting `MANAGE_EXTERNAL_STORAGE` ("all files access") by default. It is broad access and may be subject to Google Play policy review. Use SAF unless a separately justified distribution requirement is established.

## Scenario discovery

- Search recursively inside the granted tree for scenario files (initial target: `.txt` files whose first non-empty line identifies a BVE scenario format such as `BveTs Scenario`).
- Read scenario text using declared encoding where available; the supplied Osaka Monorail sample declares `shift_jis`.
- Parse keys such as `Title`, `Route`, `RouteTitle`, `Author`, `Comment`, `Image`, `VehicleTitle`, and `Vehicle`.
- Resolve route, vehicle, and image references relative to the scenario file's directory, not relative to the app's working directory.
- Preserve Windows-style backslash separators when resolving references.
- Support multiple route/vehicle candidates separated by `|` and their optional weights (for example, `* 5`) as data to parse; do not assume all entries are supported by the first implementation.
- Display unsupported commands or unresolved references as diagnostics rather than crashing.

## Supplied sample: Osaka Monorail Main Line Ver. 1.2

Inspection of the uploaded archive shows:
- A top-level `Scenarios/` directory.
- Four scenario files directly inside it:
  - `大阪モノレール本線_1107.txt`
  - `大阪モノレール本線_1705.txt`
  - `大阪モノレール本線_609.txt`
  - `大阪モノレール本線_615R.txt`
- The scenario files declare `BveTs Scenario 2.00:shift_jis`.
- The sample uses relative references under `hankyu5321\\OsakaMonorail\\...`, `hankyu5321\\OM1000\\...`, and `hankyu5321\\OM2000\\...`.
- Scenario metadata includes title, route title, author, comment, image, and vehicle candidates.

The archive also contains Windows DLL plug-ins. These must not be loaded on Android. Their features need native managed reimplementation or an explicit unsupported-feature notice.

## First implementation milestones

1. SAF folder selection and persisted permission.
2. Read-only recursive scenario discovery.
3. Scenario metadata parser with Shift_JIS support.
4. Scenario list UI showing title, route title, author, and image when available.
5. Relative path validation for route and vehicle references.
6. Diagnostics for missing files and unsupported features.

## Important boundaries

- Do not bundle the third-party sample route or vehicle assets in the public Git repository unless its author/license explicitly permits redistribution.
- Keep user scenario data outside `Assets/` and outside the app installation package.
- This document is a design specification, not a claim that the SAF bridge or BVE parser has already been implemented or tested.

## Implementation status

The following Unity C# foundation files have been added on the work branch:

- `UnityProject/Assets/BVE/Scripts/Scenarios/BveScenarioParser.cs`
  - Parses scenario header metadata: Title, RouteTitle, Author, Comment, Image, Route, Vehicle.
  - Splits pipe-separated references and reads optional numeric weights.
  - Normalizes Windows path separators to forward slashes.
  - Exposes byte decoding with the encoding named in the scenario header.
- `UnityProject/Assets/BVE/Scripts/Scenarios/BveScenarioCatalog.cs`
  - Defines the `IBveScenarioTree` platform boundary.
  - Recursively scans read-only through that provider and catalogs BVE scenario .txt files.
  - Ignores ordinary .txt files that do not have a BVE scenario header.
  - Reports read/decode errors as diagnostics instead of aborting the scan.

Not implemented or verified yet:

- Android SAF picker, persisted URI permissions, and a concrete `IBveScenarioTree` Android adapter.
- Shift_JIS code-page availability in the actual Unity Android runtime. `Encoding.GetEncoding("shift_jis")` may require a compatible code-page provider or platform decoding adapter.
- Scenario list UI, image loading, and route/vehicle file existence checks.
- Unity Editor compilation and Android device testing.

These files are an initial parser/catalog foundation, not a completed Android folder integration.


### Reference resolution foundation added

- Added `UnityProject/Assets/BVE/Scripts/Scenarios/BveScenarioReferenceResolver.cs`.
- Resolves Route/Vehicle-style references relative to the scenario file's directory.
- Normalizes Windows separators and dot segments.
- Rejects absolute paths, drive-qualified paths, and any combined path that escapes the selected Scenarios tree.
- Compares discovered paths case-insensitively and reports missing files without throwing.
- This is a pure path-resolution helper; it is now called by the catalog scanner for Route/Vehicle file-presence checks.

Still not implemented or verified:
- No concrete Android SAF tree provider or permission persistence.
- No scenario list UI and no actual route/vehicle command parsing.
- No Unity compilation, automated tests, or Android device verification.

- Updated `BveScenarioCatalog.Scan` to collect relative file paths from the selected tree and validate parsed Route/Vehicle references during catalog creation.
- Missing route/vehicle targets are appended to each scenario's diagnostics. This checks file presence only; it does not parse route or vehicle contents.


### Latest parser/catalog hardening

- The metadata parser now strips a UTF-8 BOM from the first meaningful line, so BOM-prefixed scenario headers can be recognized.
- Optional reference weights are accepted only when they are valid finite numbers greater than or equal to zero. Invalid values are reported as diagnostics.
- The catalog now validates the optional scenario preview-image path against the selected Scenarios tree, using the same relative-path and traversal protections as Route/Vehicle references. It checks existence only; image decoding/display is not implemented.
- These changes have been committed to the work branch. They have not been compiled or run in Unity, so they remain source-level changes pending verification.


### Scenario discovery hardening (latest)

- Catalog discovery now skips the three-byte UTF-8 BOM before inspecting the ASCII-compatible scenario header. This is important because otherwise a valid BOM-prefixed UTF-8 scenario could be rejected before reaching the parser.
- A provider returning null bytes is reported as a per-file diagnostic rather than causing an unhandled null-reference error.
- The parser now captures the optional `VehicleTitle` metadata field in addition to the previously supported fields.
- The catalog validates the optional `Image` reference for presence inside the selected tree. It does not yet decode or display the image.
- These are source-level changes only. No Unity compilation or runtime test has been performed.

### Manual verification cases prepared

When a Unity project and test provider are available, verify at least:

1. UTF-8 scenario with and without BOM is discovered.
2. Shift_JIS scenario is decoded correctly on the target Unity Android runtime.
3. A normal non-BVE .txt file is ignored.
4. Nested scenario files resolve Route, Vehicle, and Image paths relative to their own directory.
5. A reference using `..\` is accepted only when its normalized target remains inside the selected Scenarios tree.
6. Absolute paths, drive-qualified paths, and traversal outside the selected tree are rejected.
7. Missing references produce diagnostics and do not stop discovery of other scenarios.
8. A provider read failure or null byte result affects only that file, not the entire catalog scan.

The four Osaka Monorail scenario files remain a planned local validation set; their third-party route and vehicle assets must not be committed to this public repository without redistribution permission.


### Catalog-to-UI preparation

- `BveScenarioInfo` now retains normalized resolved Route and Vehicle paths, plus the resolved preview-image path when the referenced file exists. The original declared references and weights remain available.
- Added `BveScenarioListModel`, a Unity-UI-independent model for displaying, filtering, and selecting discovered scenarios.
- The list model filters by scenario title, route title, vehicle title, author, and source filename. It supports direct selection plus next/previous selection, suitable for later touch controls and external-keyboard navigation.
- Filtering preserves the selected scenario when it remains visible; otherwise the first visible result is selected. Empty results produce a null selected scenario.
- This is a data/model foundation only: no Unity Canvas, Android SAF bridge, file provider, route parser, or driving-screen transition has been implemented.
- Compilation and automated/runtime tests remain pending.

### Scenario launch-plan preparation

- Added `BveScenarioListModel.cs` as the UI-independent scenario filtering/selection model.
- Added `BveScenarioLaunchPlan.cs` to validate an explicitly selected Route candidate and, when supplied, Vehicle candidate.
- The launch plan carries normalized relative paths, declared weights, scenario identity, and the resolved preview-image path for the future loading layer.
- A missing/unselected Vehicle does not invalidate a valid Route selection; the result clearly reports that only Route preparation is complete and a vehicle must be selected separately.
- Invalid candidate indexes, missing files, and non-finite or negative weights are rejected with diagnostics.
- Important: building a launch plan does not read route/vehicle contents, interpret BVE route commands, instantiate a train, or start driving. It is only the hand-off contract for those future systems.

Current validation status:
- Source changes have been committed to the development branch.
- Unity compilation, automated tests, and Android runtime tests have not been performed. The repository still needs a complete Unity project structure and the Android SAF adapter before an APK can be produced.

### First-stage route text ingestion

- Added `BveRouteTextParser.cs` under `UnityProject/Assets/BVE/Scripts/Routes/`.
- Recognizes the `BveTs Map` header and its declared encoding name.
- Extracts distance markers and semicolon-delimited raw statements, preserving line numbers, current track position, and a basic command-name token.
- Handles quoted semicolons while splitting statements and strips simple unquoted `//` inline comments.
- Handles a UTF-8 BOM during byte-level header detection. Shift_JIS decoding still depends on code-page support in the eventual Unity Android runtime.
- Added `BveRouteLoader.cs` to connect a validated scenario launch plan to the selected `IBveScenarioTree` provider and route text parser.
- This is an ingestion/tokenization milestone only. It does not implement BVE command semantics, track/rail geometry, structures, signals, scenery, gradients, curves, sounds, vehicle loading, or driving physics. Unsupported or malformed files must still be reported rather than treated as playable.
- No Unity compilation, automated test, or Android device test has been performed.

### Route command argument tokenization

- Added BveRouteCommandTokenizer.cs as a generic tokenizer for the common .Command(arg1, arg2) statement shape.
- Route command records now retain the command name, raw statement, argument strings, optional suffix text, and whether parentheses were present.
- Commas inside quoted strings are not treated as argument separators; doubled quotes inside a quoted string are unescaped.
- The tokenizer checks for an unmatched closing parenthesis and unclosed quoted strings, reporting diagnostics while preserving the raw command.
- Arguments intentionally remain strings. No command-specific assumptions are made about Rail, Curve, Gradient, Structure, Signal, or other BVE commands yet.
- Recommended parser checks before interpreting a command: verify command name, expected argument count, numeric formats, and referenced file paths; preserve unknown commands as unsupported diagnostics rather than silently ignoring them.

Suggested isolated parser test inputs (not executed in Unity):
- BveTs Map 2.02:Shift_JIS followed by distance 0, .Rail(0), distance 25.5, and .Curve(300, 0).
- .Structure(0, "bridge, west") should produce two arguments, with the comma inside the quoted name retained.
- .Background("sky""blue") should preserve the escaped quote in its string argument.
- .Rail(0 should report an unmatched parenthesis.

No Unity compilation or automated test has been run; these are test cases for the next validation pass.


### Route timeline foundation

- Added `BveRouteTimeline.cs` to group parsed route commands by track position.
- Position groups are sorted in ascending distance order. Commands at the same distance retain their original source order.
- The model preserves generic command records and does not assume the meaning of `.Rail(...)`, `.RailStart(...)`, or other command chains. This avoids incorrectly treating syntax tokens as implemented track geometry.
- Invalid negative or non-finite positions and null command entries are skipped with diagnostics.
- The timeline is an intermediate representation for later multi-rail interpretation; it does not create rails, calculate coordinates, render scenery, or enable driving.
- Fixed doubled-quote handling in the command tokenizer's closing-parenthesis scan so parentheses inside escaped quoted strings are not mistaken for syntax.
- These source changes have not been compiled or tested in Unity. Multi-rail command semantics remain unimplemented.


### Conservative multi-rail index foundation

- Added `BveRouteRailIndex.cs` to collect integer-form `Rail(index)` expressions from the route timeline.
- Each recognized index records its source line, route distance, original statement, and chained suffix. Distinct indices are listed in numeric order; occurrences retain timeline/source order.
- The loader now exposes this index alongside the parsed document and distance timeline.
- This is deliberately only a syntax index. It does not yet assign subsequent commands to a rail, interpret `RailStart`/`RailEnd`, calculate track coordinates, connect rail segments, or render multiple tracks. Those semantics must be implemented against verified BVE5.8 command specifications.
- Non-integer, missing, or extra arguments on a `Rail` expression produce diagnostics. The original command remains in the route timeline.
- No Unity compilation, automated test, or Android runtime test has been performed.


### Chained route-command tokenization

- Added `BveRouteCommandChainTokenizer.cs` to split a statement into ordered command-expression segments when a dot follows a balanced parenthesized expression at top level.
- The route text parser now emits one command record per recognized segment, keeping the same route distance and source line.
- Parentheses and dots inside quoted arguments are not used as chain separators; doubled quotes are handled while scanning.
- This allows the existing Rail index collector to see the `Rail(index)` portion independently when a statement contains a chain such as `.Rail(2).SomeCommand(...)`.
- This is syntax handling only. It does not establish the semantics of any chained command, nor determine which rail subsequent geometry belongs to. Malformed and uncommon command forms still need broader validation.
- No Unity compilation or runtime test has been performed.


### Route parser quote handling and Rail usage summary

- Hardened inline-comment removal so doubled quotes inside a quoted argument do not accidentally end the quoted region. A literal `//` inside that string is therefore retained instead of being stripped as a comment.
- Removed the obsolete command-name extraction helper; command parsing now consistently goes through the tokenizer.
- Rail index entries now include the first and last route distances where each index was observed, plus an occurrence count. The detailed occurrence list still retains every source line and raw expression.
- These summary values describe syntax occurrences only. They must not be interpreted as physical rail start/end positions: the actual BVE command state model is not implemented yet.
- Changes are committed to the development branch. No Unity compilation or runtime tests have been run.

### Route command-chain validation update

- The command-chain tokenizer now exposes `TrySplit`, which reports unmatched closing parentheses, missing closing parentheses, and unclosed quoted strings.
- The route text parser records these issues with the source line number while retaining the parsed segments for diagnostics.
- The legacy `Split` method remains available and delegates to the validating implementation.
- This is syntax validation only; it does not confirm whether a command or its arguments are valid BVE5.8 semantics.
- No Unity compilation or Android runtime test has been performed for this update.
