---
trace: enforced
---

# The `vion` command line

What `vion`, the platform's operator CLI, guarantees a person at a shell and a script in a pipeline.
Its command tree, options and help are derived from the committed document `openapi/v1.json`; what
this page states is the written layer around it — how a command is named and typed, what a call
sends, what comes back on which stream, how the tool refuses. Area code `CLI`, anchored by the help
snapshot `docs/snapshots/help.txt`, every command's `--help`, which `scripts/derive.ps1` regenerates
from the document. Process: [`../spec-process.md`](../spec-process.md).

The spine is the order a caller meets the tool: the tree and its options, a call on the wire, what
comes back, the written commands.

Two rules of dale-sdk's `dale` tool are adopted as they stand and cited rather than restated:
`dale-sdk/AC-CLI-001.8` — output is UTF-8 whatever the console's encoding, verified by the same probe —
and `dale-sdk/AC-CLI-001.10` — a JSON document the tool writes itself (`ops`, an error object) has
camel-cased members, strings for enumerations and indentation. The stream rule is `vion`'s own
(below): JSON mode keeps notices on standard error, where `dale` suppresses them.

## The tree is derived

A command exists exactly when an operation does; the one verb beside them, `watch`, exists
exactly when a channel is handed out, and is [`watch.md`](watch.md)'s. The `system` domain — device and bridge protocols,
and the catalog read the tool calls itself — stays out of the tree, reachable through `api`. The
four context values and the dry-run flag are globals, never derived options, so that one value has
one spelling on every command.

- `AC-CLI-001.1` (Ubiquitous): THE SYSTEM SHALL offer one command `vion <domain> <aggregate> <verb>` for every operation of the committed document whose domain is `tenant`, `integrator`, `platform` or `me`, the aggregate and verb being the operationId's segments in kebab case, and no derived command for any other operation.
- `AC-CLI-001.2` (Optional): WHERE an operation is `deprecated` THE SYSTEM SHALL keep its command invocable, leave it out of its parent's help, and state in the command's own help that it is deprecated and, where the document gives one, its `x-sunset`.
- `AC-CLI-001.3` (Ubiquitous): THE SYSTEM SHALL take every path and query parameter of an operation as an option named by the parameter's name in kebab case and typed by its schema, except `tenantId`, `integratorId`, `platformId` and `projectId`, which the context supplies, and `dryRun`, which `--dry-run` carries.
- `AC-CLI-001.4` (Unwanted): IF a derived option's name equals a global option's name THEN THE SYSTEM SHALL name the derived option with the suffix `-param` and show that name in help.
- `AC-CLI-001.5` (Unwanted): IF `cli.json` names an operationId the committed document lacks THEN THE SYSTEM SHALL fail the derive step naming the entry.
- `AC-CLI-001.6` (Ubiquitous): THE SYSTEM SHALL describe each derived command by its operation's description and, in the command's own help, its `x-stability-level` where it is `stable`, and each derived option by its parameter's description in help.
- `AC-CLI-001.7` (Optional): WHERE a derived command is hidden, by `cli.json` or because its operation is `deprecated`, THE SYSTEM SHALL still print its own help when it is asked for.

## A call on the wire

Every derived command takes one path from the table to the request: the context fills the root, the
options fill the rest, the body comes from `--input` and the pairs, and the operation's capabilities
decide which flags apply. A refusal happens before anything is sent.

- `AC-CLI-002.1` (Event-driven): WHEN a derived command runs THE SYSTEM SHALL send the operation's method to its path with each path parameter substituted and each given query option appended, and the JSON body built from `--input` and the `-f` and `-F` pairs.
- `AC-CLI-002.2` (Unwanted): IF a required path parameter has neither an option value nor a context value THEN THE SYSTEM SHALL refuse before sending, naming the option and `context use`, and exit 2.
- `AC-CLI-002.3` (Optional): WHERE the operation is `idempotent` THE SYSTEM SHALL send an `Idempotency-Key` header carrying `--idempotency-key`'s value or a fresh one, and SHALL report an answer carrying `Idempotency-Replayed: true` as a notice on standard error.
- `AC-CLI-002.4` (Optional): WHERE the operation is `versioned` THE SYSTEM SHALL send `If-Match` from `--if-match`, else from the `--input` document's `meta.version`, else from the version a `GET` on the operation's own path answers where the committed document has one, else from the version the aggregate's `get` answers for the row the operation's path addresses where the committed document has one, and SHALL otherwise refuse before sending with exit 2.
- `AC-CLI-002.5` (Optional): WHERE the operation's effect is `Irreversible` THE SYSTEM SHALL ask for confirmation on a terminal unless `--yes` is given, and SHALL refuse with exit 2 when standard input is not a terminal and `--yes` is absent.
- `AC-CLI-002.6` (Event-driven): WHEN `--dry-run` is given THE SYSTEM SHALL send `dryRun=true` on an operation flagged `dryRun` and refuse with exit 2 on any other operation and on a watch.
- `AC-CLI-002.7` (Optional): WHERE the operation takes `multipart/form-data` THE SYSTEM SHALL send `--file` as the schema's file part and each `-f` and `-F` pair as a text part, `-F`'s `@file` as the file's text, `@-` as standard input and any other value untyped, as given.
- `AC-CLI-002.8` (Unwanted): IF the environment answers a derived command with a 404 carrying no error body THEN THE SYSTEM SHALL say the operation is not in that environment's document and name `ops --live`.
- `AC-CLI-002.9` (Ubiquitous): THE SYSTEM SHALL set each `-f` and `-F` pair of a JSON body on the `--input` document, or on an empty object without one, as the member its key names, `-f`'s value a string and `-F`'s typed, a dotted key naming a member of a nested object that is created where the document has none, and replacing what the document holds there.
- `AC-CLI-002.10` (Ubiquitous): THE SYSTEM SHALL take a JSON-body pair whose key ends in `[]` as one value of a list under the key without `[]`, nesting as a dotted key does, the first such pair for a key replacing what the `--input` document holds there with a new list and each next one appending to it, in the order the pairs stand on the command line across `-f` and `-F`.
- `AC-CLI-002.11` (Unwanted): IF a JSON-body pair's key holds `[]` anywhere but at its end, or one command gives a key both with `[]` and without, or both with `[]` and as an object a dotted key reaches through, THEN THE SYSTEM SHALL refuse before sending, naming the pair or the key, and exit 2.

## What comes back

Two modes. In JSON mode standard output is the API's answer, verbatim, or one error object — nothing
a script has to strip; a watch's is one such document per line. In table mode a list is rows, anything else is key–value pairs, and a failure
goes to standard error. Notices — a replayed answer, a next cursor, a deprecated operation's warning — go to standard error in both.
An answer whose media type is neither text nor JSON — a zip, an image — is neither: its bytes go
unchanged to standard output, and never to a terminal or into a document. A file `--output` names
takes any successful answer in place of either mode, as it arrived.

- `AC-CLI-003.1` (Optional): WHERE `--json` is given THE SYSTEM SHALL write exactly one JSON document to standard output, the response body, an object with an `error` member, or under `api --include` an object with `status`, `headers` and `body`, or, on a watch, one JSON document per line, or none where a successful answer went to the file `--output` names, and every notice to standard error.
- `AC-CLI-003.2` (Optional): WHERE `--fields` names members THE SYSTEM SHALL project each row of a list and any other object to those members, by dotted path, in table and JSON mode alike.
- `AC-CLI-003.3` (Ubiquitous): THE SYSTEM SHALL render a list answer as a row table of its items' scalar members and any other object as a key–value table in table mode, and SHALL report a paged answer's `nextCursor` as a notice.
- `AC-CLI-003.4` (Event-driven): WHEN the API answers an error THE SYSTEM SHALL report its status and message and, where present, each `problems` entry, with its `targetId` where it has one, `requiredPermissions`, `currentVersion` and `exceptionId`, and exit 1.
- `AC-CLI-003.5` (Ubiquitous): THE SYSTEM SHALL exit 0 on success, 1 on a failed call or sign-in, 2 on a usage error, and 3 when a wait ends at its timeout with the work still running.
- `AC-CLI-003.6` (Event-driven): WHEN a derived command, `api` or `whoami` is answered with `Deprecation` on the request it sends for its operation THE SYSTEM SHALL write one notice to standard error naming the operation, or the method and path where `api` matches none, with the `Sunset` date and the `Link` of relation `deprecation` resolved against the environment's API URL where the answer carries them, and SHALL leave standard output and the exit code as they are without it.
- `AC-CLI-003.7` (Event-driven): WHEN a successful answer carries a media type that is neither `text/*` nor JSON and `--output` is absent or `-` THE SYSTEM SHALL write its body byte for byte to standard output.
- `AC-CLI-003.8` (Unwanted): IF a successful answer of a media type neither `text/*` nor JSON is bound for standard output and standard output is a terminal THEN THE SYSTEM SHALL write none of its body, refuse naming `--output` and redirection, and exit 2.
- `AC-CLI-003.9` (Unwanted): IF a successful answer of a media type neither `text/*` nor JSON comes back under `--json` and `--output` names no file THEN THE SYSTEM SHALL write none of its body, report the refusal as the error object naming the media type and `--json`, and exit 2.
- `AC-CLI-003.10` (Optional): WHERE `--output` names a file THE SYSTEM SHALL write to it a successful answer's body byte for byte as it arrived, whatever its media type and under `--json` too, or after `--wait` the long-running operation's `result` as JSON, and SHALL write none of it to standard output.
- `AC-CLI-003.11` (Unwanted): IF the API answers an error and `--output` names a file THEN THE SYSTEM SHALL report the error as without `--output` and leave the file as it was.

## Waiting for the outcome

An operation published `completion: LongRunningOperation` answers `202` with a long-running
operation, not its result. With `--wait` the tool follows it to its end and exits by it, so a job
reads one exit code; the start's answer is the first read, so a start already `Succeeded` — a dry
run always is — needs none. What is followed is read off the committed document and off the
answer's own headers, never named per operation. cloud-api's `cloud-api/AC-LRO-002.1`, `cloud-api/AC-LRO-002.4` and `cloud-api/AC-LRO-003.1`
are the contract being followed.

- `AC-CLI-008.1` (Optional): WHERE `--wait` is given and the operation is published `LongRunningOperation`, or is a `GET` answering a long-running operation, THE SYSTEM SHALL read the state from the answer and, while it is `Queued` or `Running`, read `Operation-Location`, else the path just read, again after each answer's `Retry-After` or two seconds, resolving the token again once when a read answers 401, until it is `Succeeded` or `Failed`.
- `AC-CLI-008.2` (Event-driven): WHEN a waited long-running operation ends `Succeeded` THE SYSTEM SHALL render its `result` as the command's answer, name its id where it has one as a notice, and exit 0.
- `AC-CLI-008.3` (Event-driven): WHEN a waited long-running operation ends `Failed` THE SYSTEM SHALL report its `error` as an error answer of the API and exit 1.
- `AC-CLI-008.4` (Unwanted): IF a wait reaches `--timeout`, fifteen minutes unless given, with the work `Queued` or `Running` THEN THE SYSTEM SHALL report that it is still running with its `Operation-Location` and `vion api GET <Operation-Location> --wait`, carry the last answer as `longRunningOperation` in the error object under `--json`, and exit 3.
- `AC-CLI-008.5` (Unwanted): IF a wait is interrupted, or a poll answers an error, THEN THE SYSTEM SHALL report that the work may still be running with its `Operation-Location` and the same pick-up command, and exit 1.
- `AC-CLI-008.6` (Optional): WHERE `--wait` is given and an answer carries `Operation-Location`, or a `GET`'s answer carries `Retry-After`, THE SYSTEM SHALL wait as for a long-running operation whatever the committed document publishes of the operation, reading `Operation-Location`, else the path just read.
- `AC-CLI-008.7` (Unwanted): IF `Operation-Location` names an origin other than the environment's API THEN THE SYSTEM SHALL refuse to follow it before sending the token and exit 1.
- `AC-CLI-008.8` (Event-driven): WHEN an answer carries `Operation-Location` and is rendered without being followed THE SYSTEM SHALL name it as a notice, with `--wait` where `--wait` is absent and with `vion api GET <Operation-Location> --wait` where the wait found no long-running operation in the answer.
- `AC-CLI-008.9` (Optional): WHERE `--wait` is given on an operation published `Response` that is not a `GET` answering a long-running operation, and the answer carries neither `Operation-Location` nor, on a `GET`, `Retry-After`, THE SYSTEM SHALL send and render as without `--wait`.

## Sign-in

A person signs in by device code, once per environment; automation hands a token in or signs in as a
service account. The token sources are tried in one order on every call.

- `AC-CLI-004.1` (Event-driven): WHEN `auth login` runs THE SYSTEM SHALL request a device code from the environment's realm with `client_id` `vion-cli` and the scopes `openid`, `user_impersonation` and `web_mqtt_access`, and SHALL print the verification URL and user code, opening the browser unless `--no-browser`.
- `AC-CLI-004.2` (State-driven): WHILE the token endpoint answers `authorization_pending` or `slow_down` THE SYSTEM SHALL keep polling at the granted interval, five seconds longer after `slow_down`, until a token, a refusal or the code's expiry.
- `AC-CLI-004.3` (Ubiquitous): THE SYSTEM SHALL keep credentials per environment in `credentials.json` under its home directory, readable by the owner only.
- `AC-CLI-004.4` (Ubiquitous): THE SYSTEM SHALL take the bearer token from, in order, `--token -` on standard input, `--client-id` with `--client-secret`, `VION_CLIENT_ID` with `VION_CLIENT_SECRET`, then the stored credentials, refreshing a stored token that expires within thirty seconds with its refresh token.
- `AC-CLI-004.5` (Unwanted): IF no credential source yields a token THEN THE SYSTEM SHALL refuse naming `auth login`, the automation variables and `--token`, and exit 1.
- `AC-CLI-004.6` (Event-driven): WHEN `auth logout` runs THE SYSTEM SHALL remove the environment's stored credentials and say whether any were stored.
- `AC-CLI-004.7` (Event-driven): WHEN `auth status` runs THE SYSTEM SHALL report, per stored environment, the subject, the expiry and whether a refresh token is held, and the source the next call would use.

## Environments and contexts

Two environments are built in; another is defined by its URLs. A context names an environment and
the roots a call fills in; the flags and the `VION_*` variables override it per call.

- `AC-CLI-005.1` (Ubiquitous): THE SYSTEM SHALL know the environments `production` and `test` with their API, realm and broker URLs, and take any other environment's URLs from `context use --env <name> --api-url <url> --auth-url <url>`, with `--broker-url <url>` for its broker, kept in `config.json` under its home directory.
- `AC-CLI-005.2` (Event-driven): WHEN `context use` runs THE SYSTEM SHALL store the named context with its environment and whichever of integrator, tenant, project and platform were given, and make it current.
- `AC-CLI-005.3` (Ubiquitous): THE SYSTEM SHALL resolve the environment and each of integrator, tenant, project and platform from, in order, the command's option, the `VION_ENV`, `VION_API_URL`, `VION_AUTH_URL` and `VION_BROKER_URL` variables, then the current context.
- `AC-CLI-005.4` (Event-driven): WHEN `context list` or `context show` runs THE SYSTEM SHALL print the stored contexts with the current one marked, or the current context with its resolved URLs and values.

## The written commands

`ops` is the tree as a table, offline, the watches included; `ops --live` reads what an
environment serves and diffs it against the committed documents; `can-i` joins the environment's catalog with the caller's own
permissions as the dashboard does; `api` is the raw call for anything the tree does not name.

- `AC-CLI-006.1` (Event-driven): WHEN `ops` runs THE SYSTEM SHALL list, from the committed documents and without a request, every tree command with its operationId, protocol, method, path, effect, completion and flags, its stability and sunset among them — a watch with the operation of the event document that sends on its channel, the protocol the event document's servers declare, no method, path or stability, the effect of its channel's registration operation where the channel registers and `Read` otherwise, and completion `Stream` — and with `--all` the `system` operations too.
- `AC-CLI-006.2` (Event-driven): WHEN `ops --live` runs THE SYSTEM SHALL read the environment's two documents and print the operations added, removed or changed against the committed ones — in method, path, `x-vion-authorization`, `x-vion-capability`, `x-stability-level`, `deprecated` or `x-sunset` for the OpenAPI document, and in action, channel, parameters, message names, `x-vion-handedOutBy` or `x-vion-registeredBy` for the event document, never in a channel's address — exiting 0 only when none differ.
- `AC-CLI-006.3` (Event-driven): WHEN `can-i <operationId>` runs THE SYSTEM SHALL decide from the environment's catalog row and the context root's own permissions — a `Root` operation from the root set, a `Filtered` or `Scope` operation at `--project` from the held scope of that project else the root set, any other case allowed, an unlisted operation unknown — and exit 0 when allowed, 1 when denied and 2 when unknown.
- `AC-CLI-006.4` (Event-driven): WHEN `whoami` runs THE SYSTEM SHALL print the caller's identity and memberships with their ids from `me.identity.get`.
- `AC-CLI-006.5` (Event-driven): WHEN `api <METHOD> <path>` runs THE SYSTEM SHALL send that request to the environment's API with the resolved token, the `-f` and `-F` pairs as the query on `GET`, each key as given, and otherwise as the JSON body a derived command builds from them, the write-safety headers and refusals of the operation whose template the path matches, and render the answer as any command's.
- `AC-CLI-006.6` (Optional): WHERE `api` is given `--no-write-safety` THE SYSTEM SHALL send the method, path, query and body as given, with `Idempotency-Key` and `If-Match` only from `--idempotency-key` and `--if-match`, reading nothing before the request and refusing no `--dry-run`.
- `AC-CLI-006.7` (Optional): WHERE `api` is given `--include` THE SYSTEM SHALL write the answer's status and headers to standard output before the body in table mode, and under `--json` one object with `status`, `headers` and `body` whatever the status, SHALL refuse `--wait` or an `--output` naming a file beside it with exit 2 before sending, and SHALL refuse a successful answer of a media type neither `text/*` nor JSON with exit 2, writing none of the answer.

## Installing and updating

`vion` is installed by one line, `curl -fsSL …/install.sh | sh` on Linux or
`irm …/install.ps1 | iex` on Windows, both served from the latest release's downloads, into a folder
of the user's own with no root and no administrator. The script writes an **install record**,
`install.json` under the home directory, holding the path of the binary it placed and nothing else;
`update` replaces the binary at that path and leaves the record as it is. The record vouches for the
running binary when it names the process's own executable path. Only a binary
the record vouches for is replaced, and nothing on disk changes before the archive matched its
`.sha256`. A copy anything else placed is left to whatever placed it.

- `AC-CLI-007.1` (Event-driven): WHEN a command other than `update` runs on a terminal and the last check is older than a day THE SYSTEM SHALL read the latest release once, cache the result under its home directory, and name a newer version on standard error, with `vion update` where the install record vouches for the running binary and the release page otherwise.
- `AC-CLI-007.2` (Event-driven): WHEN `update` runs and the install record vouches for the running binary THE SYSTEM SHALL read the latest release, or the one `--version` names, and where it differs from the running version, newer for the latest, download this platform's archive and its `.sha256`, replace the binary at the recorded path with the archive's, leave the record as it is and print the running and the new version as `old → new`, and otherwise say so and change nothing.
- `AC-CLI-007.3` (Unwanted): IF `update` runs with no install record under the home directory, or one naming a binary other than the running one, THEN THE SYSTEM SHALL refuse before any request, naming the running binary, the install one-liner and no package manager, saying to update the copy the way it was installed, on Linux also that a copy placed by hand can be removed, and exit 2.
- `AC-CLI-007.4` (Unwanted): IF no archive is published for this platform, the release carries no archive or no `.sha256` for it, or the archive does not match its `.sha256`, THEN THE SYSTEM SHALL leave the binary and the install record as they were, name what is missing or both checksums, and exit 1.
- `AC-CLI-007.5` (Event-driven): WHEN `update --check` runs THE SYSTEM SHALL report the running version, the latest release or the one `--version` names, whether it is newer and whether the install record vouches for the running binary, write on standard error what `update` would refuse with where it does not, change nothing on disk, and exit 0.
- `AC-CLI-007.6` (Unwanted): IF the folder holding the recorded binary refuses the new file THEN THE SYSTEM SHALL leave the binary and the install record as they were, write the verified binary to a temporary file, print the command that places it, `sudo install` on Linux, and exit 1.
- `AC-CLI-007.7` (Optional): WHERE the platform is Windows THE SYSTEM SHALL move the binary `update` replaces aside beside it as `<name>.old`, and remove a `.old` left by an earlier `update`.
- `AC-CLI-007.8` (Unwanted): IF `update` is given `--dry-run` THEN THE SYSTEM SHALL refuse before any request, naming `vion update --check`, and exit 2.

The install scripts take `VION_VERSION`, a release to install, `VION_INSTALL_DIR`, the folder,
`VION_HOME`, where the record goes, and `VION_NO_MODIFY_PATH`.

- `AC-CLI-009.1` (Event-driven): WHEN `install.sh` or `install.ps1` runs THE SYSTEM SHALL download the latest release's archive for the platform, or `VION_VERSION`'s, verify it against its `.sha256`, place its binary in `VION_INSTALL_DIR`, else `XDG_BIN_HOME` or `~/.local/bin` on Linux and `%LOCALAPPDATA%\Programs\vion` on Windows, and write the install record naming it. GAP: the suite runs no shell script; proven by the pull request's round trip, after merge by a human on clean accounts
- `AC-CLI-009.2` (Unwanted): IF the release carries no archive or `.sha256` for the platform, or the two do not match, or the install folder is not writable THEN THE SYSTEM SHALL place nothing, name what was missing, mismatched or refused, and end unsuccessfully. GAP: the suite runs no shell script; proven by the pull request's round trip, after merge by a human on clean accounts
- `AC-CLI-009.3` (Event-driven): WHEN an install script has placed the binary THE SYSTEM SHALL put the install folder first on the user's PATH on Windows unless `VION_NO_MODIFY_PATH` is set, print the line that adds it on Linux where it is not on PATH, and name any other `vion` that comes first on PATH. GAP: the suite runs no shell script; proven by the pull request's round trip, after merge by a human on clean accounts
