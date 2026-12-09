---
slug: binary-answer-bytes
status: archived
blocked-on: none           # for parked docs: what's blocking + ref
areas: CLI
author: the VION-514 session, for Jonas Bertsch
created: 2026-12-09
updated: 2026-12-09
supersedes: none           # path of a superseded change doc, or none
---

# Deliver an answer that is neither JSON nor text byte for byte, or to `--output`'s file

> Change doc — one in-flight change. The `Spec delta` below is distilled into the current-truth
> pages under `docs/specs/` in the implementation PR, then this doc is archived
> (`spec-change.ps1 archive <slug>`). Process: `docs/spec-process.md`. Never put change narrative
> inline in a spec page — it lives here.

## At a glance

### Summary

`vion` reads every answer as text and writes it back with a line ending, so a zip or an image comes
out corrupt: `vion integrator twincat-connection get` exits 0 and writes a TwinCAT connection bundle
that does not open (VION-514). This change keys the reading on the answer's media type. A body that
is neither `text/*` nor JSON is kept as bytes and written unchanged, to standard output or to the
file a new `-o, --output <file>` names. It is refused when it would go to a terminal, or into the
document `--json` or `api --include` writes.

### Spec implications

`cli.md` gains three criteria under *What comes back* and amends one under *The written commands*.
`AC-CLI-003.7` is new: a binary answer's bytes go to standard output or to `--output`'s file
unchanged, and an answer of any other media type renders as it does today, whether `--output` is
given or not. `AC-CLI-003.8` is new: a binary answer bound for a terminal is refused, exit 2.
`AC-CLI-003.9` is new: a binary answer under `--json` is refused as the error object, exit 2.
`AC-CLI-006.7` (`api --include`) gains a refusal clause for a binary answer, beside its existing
`--wait` refusal. `AC-CLI-003.1` is unchanged: a refusal under `--json` is the `error` object it
already admits. `AC-CLI-006.5` is unchanged: `api` renders a binary answer as any command does, and
a new test carries it. The *What comes back* prose names the third kind of answer. The help
snapshot gains the `--output` line on every derived command and on `api`.

### Decisions

- `D1` — A binary answer's bytes go to standard output by default; `-o, --output <file>` writes
  them to that file instead, and `-` names standard output. Ratified: brief § Constraints 1.
- `D2` — A binary answer bound for a terminal is refused after the answer, by its media type, with
  exit 2, and nothing of the body is written. Ratified: brief § Constraints 2.
- `D3` — A `text/*` answer, `text/csv` among them, keeps today's rendering. Ratified: brief §
  Constraints 3.
- `D4` — Under `--json`, a binary answer is refused as the `error` object, exit 2. This holds with
  `--output` too, and the file is not written. Decide-and-document (brief § Constraints 4 leaves it
  to this session). Why: it fits `AC-CLI-003.1` as written, and one rule covers both cases. The
  alternative was to write the bytes to `--output`'s file and a JSON receipt to standard output.
  That is a new document shape, and it amends `AC-CLI-003.1` for one combination of flags. A
  script that wants the file drops `--json` for that call.
- `D5` — Under `api --include`, a binary answer is refused with exit 2 in both modes, before
  anything is written: no status line and no headers. In JSON mode the refusal is the `error`
  object. Decide-and-document (§ Constraints 4). Why: the bytes cannot follow text headers on
  standard output, and the JSON document has no place for them. Two alternatives were set aside.
  Writing the headers to standard output and the bytes to `--output`'s file adds a combination to
  specify. Putting `"body": null` in the document is false, because the answer did have a body.
  The refusal joins `AC-CLI-006.7`'s existing `--wait` refusal.
- `D6` — An answer is binary when it has a body and a media type that is neither `text/*` nor JSON.
  JSON is the existing test: the media type ends in `json`, which covers `application/json` and
  `application/problem+json`. An answer with no media type is read as text, as it is today. The
  decision is made once, in `ApiClient.SendAsync`, which reads every answer; nothing is keyed per
  operation or on the committed document. Decide-and-document. Why: brief § Scope rules out keying
  per operation and on the snapshot. The zip's schema is `{"type":"string"}` with no `format: binary`.
- `D7` — `--output` is an option on every derived command and on `api`, not a recursive global.
  Those are the commands that render an answer from the API; on `auth` or `context` it would mean
  nothing. It joins the derive step's list of the tool's own option names, so any future operation
  parameter named `output` gets the `-param` suffix (`AC-CLI-001.4`). Decide-and-document.
- `D8` — `--output` with an answer that is not binary leaves the file alone, and the answer renders
  as it would without the flag. Read off D1, which scopes `--output` to a binary answer's bytes. Its
  help says so. Writing every answer to the file is wider work; see Reviewer's question 2.
- `D9` — The missing seam is `CliServices.OutStream`, the stream `Out` writes to. Production opens
  standard output once, for both. A test composes a `MemoryStream` under a UTF-8 `StreamWriter`, so
  it reads standard output as the bytes the process would write. Decide-and-document, per
  `testing-conventions.md` § 2.

### Reviewer's questions

1. (b) D4 and D5 refuse instead of carrying the bytes somewhere under `--json` and `--include`. Is
   that too strict for a script that passes `--json` on every call? The refusal message says what
   to drop. OUTCOME: shipped as the session's call, D4 and D5, which brief § Constraints 4 left to
   it; open to the reviewer on the pull request.
2. (c, proposal — not blocking this change) Should `--output` write *any* answer to the file,
   curl's `-o`? The case for it: under Windows PowerShell 5.1, `>` re-encodes text, so `text/csv`
   and JSON output would gain the same protection the bundle gets here. The cost: `AC-CLI-003.1`
   would need amending for `--json --output`, because standard output would then be empty.
   Recommendation: a follow-up issue if the engineering VM's scripts need it. This change does not
   do it. One more argument for it came from the automated security review of the branch: with D8,
   an answer the host labelled `text/*`, or sent with no media type, would print to standard output
   even with `--output` given. A private key would then reach a terminal if cloud-api ever served
   the bundle that way. Today it serves `application/zip`
   (`Cloud.Api/TenantApis/RemoteAccess/Services/Twincat/TwincatConnectionBundle.cs:13`).
   OUTCOME: not decided here; put to the operator in VION-514's REPORT, under Questions.
3. (b) D6 reads XML (`application/xml`) as binary, because cloud-api serves none. Is XML worth
   naming as text now? OUTCOME: shipped as D6; open to the reviewer on the pull request.

---

## Full design

**Reading** (`Vion.Cli/Http/ApiClient.cs`). `SendAsync` today calls `ReadAsStringAsync` for every
answer (`ApiClient.cs:115`). The media type now decides first. A binary one is read with
`ReadAsByteArrayAsync` into a new `ApiResponse.Bytes`, and `Text` and `Json` stay null. Any other
is read as before. `ApiResponse` also carries `MediaType`, which the refusals name.

**Rendering** (`Vion.Cli/Rendering/Renderer.cs`). `Render` gains the `--output` value. On a
successful answer with `Bytes`, it handles these cases in order:

1. under `--json`, throw `UsageException`, which `Guard` reports as the error object with exit 2;
2. with `--output <file>`, write the bytes to the file;
3. with standard output a terminal, throw `UsageException` naming `--output` and redirection;
4. otherwise, flush `Out` and write the bytes to `OutStream`.

An error answer never writes its body. `ApiError.From` reads only `Json` and `Text`, so an error
with a binary body is reported by its status. `RenderIncluded` refuses a binary answer before
writing its status line (D5).

**The option** (`Vion.Cli/Commands/GlobalOptions.cs`). A new `AnswerOptions` holds `--output`,
mirroring `BodyOptions`. `CliTree` holds one instance. `DerivedCommands` adds it to every command
and `ApiCommand` adds it to `api`, and both pass its value to `Render`. `whoami` and the watch's
refused registration call `Render` without it, because their answers are JSON.

**The seam** (`Vion.Cli/Infrastructure/CliServices.cs`). `OutStream` is the stream under `Out`.
`Out` already flushes on every write in production. `Render` flushes it before writing bytes, so
text written earlier on standard output always comes before the bytes.

---

## Drift checkpoints

> One line per divergence discovered during implementation:
> `YYYY-MM-DD: <what changed and why>`. Never inline in a spec page. A checkpoint that fixes a
> CLASS bug states the sibling sweep (done / N/A / handed off).

- _(none yet — append as implementation diverges from Full design)_

---

## Spec delta (to distill)

> The machine-readable change, one line per id. Grammar:
> `<OP> <ID> -> <target> : <payload>`
>
> - `OP` ∈ `ADDED` | `MODIFIED` | `REMOVED`
> - `target` is **repo-root-relative** (normally `docs/specs/<page>.md`)
> - `payload`: for `ADDED`/`MODIFIED` the EARS text; for `REMOVED` the reason
>
> On the implementation PR each line is applied into the named target; `spec-change.ps1 archive`
> refuses until every line is applied. The `ID` must be an exact token greppable in the target
> after distill (backticks stripped) — a real `AC-`/`SYS-` id in an area this repo owns, never an
> ad-hoc label and never another repo's area. A criterion the delta declares unreachable carries
> its `GAP: <reason>` marker on the delta line.

- ADDED AC-CLI-003.7 -> docs/specs/cli.md : WHEN a successful answer carries a media type that is neither `text/*` nor JSON THE SYSTEM SHALL write its body byte for byte to the file `--output` names, else to standard output, `-` naming standard output, and SHALL render an answer of any other media type as without `--output`.
- ADDED AC-CLI-003.8 -> docs/specs/cli.md : IF a successful answer of a media type neither `text/*` nor JSON is bound for standard output and standard output is a terminal THEN THE SYSTEM SHALL write none of its body, refuse naming `--output` and redirection, and exit 2.
- ADDED AC-CLI-003.9 -> docs/specs/cli.md : IF a successful answer of a media type neither `text/*` nor JSON comes back under `--json` THEN THE SYSTEM SHALL write none of its body, to standard output or to `--output`'s file, report the refusal as the error object naming the media type and `--json`, and exit 2.
- MODIFIED AC-CLI-006.7 -> docs/specs/cli.md : WHERE `api` is given `--include` THE SYSTEM SHALL write the answer's status and headers to standard output before the body in table mode, and under `--json` one object with `status`, `headers` and `body` whatever the status, and SHALL refuse `--wait` beside it with exit 2, and a successful answer of a media type neither `text/*` nor JSON with exit 2, writing none of the answer.

---

## Tasks

> One-commit tasks, each tagged with ≥1 AC id. Ephemeral — they live and die with this change doc.
> Plain list, no checkboxes — the PR's per-task commits are the completion record.

- `T-001` (`AC-CLI-003.7`): the `OutStream` seam, with the test harness reading standard output as bytes; the byte-for-byte test, proven red on the pre-fix rendering.
- `T-002` (`AC-CLI-003.7`, `AC-CLI-006.5`): read a binary answer as bytes, write it to standard output or `--output`'s file; `--output` on every derived command and `api`; the derive list and the help snapshot.
- `T-003` (`AC-CLI-003.8`, `AC-CLI-003.9`, `AC-CLI-006.7`): the three refusals.
- `T-004`: distill into `cli.md`, archive this doc.
