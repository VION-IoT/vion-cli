---
slug: output-any-answer
status: in-flight          # proposed | in-flight | parked | archived
blocked-on: none           # for parked docs: what's blocking + ref
areas: CLI
author: the VION-514 session, for Jonas Bertsch
created: 2026-12-09
updated: 2026-12-09
supersedes: none           # path of a superseded change doc, or none
---

# `--output` takes any successful answer, as it arrived

> Change doc — one in-flight change. The `Spec delta` below is distilled into the current-truth
> pages under `docs/specs/` in the implementation PR, then this doc is archived
> (`spec-change.ps1 archive <slug>`). Process: `docs/spec-process.md`. Never put change narrative
> inline in a spec page — it lives here.

## At a glance

### Summary

`archive/2026-12-09-binary-answer-bytes.md` gave `-o, --output <file>` to a binary answer only:
any other answer rendered as if the flag were absent (its D8). That surprises a curl user, and it
leaves CSV and JSON exposed to Windows PowerShell 5.1's re-encoding `>`. It also means a body
labelled `text/*` would print to a terminal even with `--output` given. Now a file `--output`
names takes any successful answer, byte for byte as it arrived, and standard output carries none
of the body. Same pull request, VION-514, amendment 1.

### Spec implications

`cli.md` gains two criteria and rewords four. `AC-CLI-003.10` is new: the file takes the answer as
it arrived, under `--json` too, and after `--wait` the result as JSON. `AC-CLI-003.11` is new: an
error is reported as without `--output` and the file is left as it was. Four criteria are reworded:
- `AC-CLI-003.7` keeps only the standard-output half.
- `AC-CLI-003.9` narrows to `--json` with no file named.
- `AC-CLI-003.1` admits no document on standard output when the answer went to a file.
- `AC-CLI-006.7` refuses `--include` beside a file before sending.

`AC-CLI-003.8` is unchanged: its "bound for standard output" already excludes a file. The help
snapshot moves by `--output`'s description, on every page that carries it.

### Decisions

- `D1` — A file `--output` names takes a successful answer's body byte for byte, whatever its media
  type, and standard output gets none of it. `-` and no `--output` keep the per-media-type rules.
  Ratified: amendment 1, answer 1.
- `D2` — `--json --output <file>`: standard output carries nothing on a success, and the error
  object on a failure as before. `AC-CLI-003.1` is amended to say so, and `AC-CLI-003.9`'s refusal
  no longer applies once a file is named. Decide-and-document (amendment 1 leaves it to this
  session). Why: `--json` describes what standard output carries, and with a file named it carries
  no body. The exit code tells a script which case it has. Two alternatives were set aside. A
  receipt document (`{"output": …}`) is a new shape for one combination of flags. Refusing the
  pair before sending would break a script that passes `--json` on every call, the very case
  amendment 1 names.
- `D3` — An error answer with `--output` given is reported exactly as without the flag: standard
  error, or the error object under `--json`, exit 1. The file is not written, and an existing file
  is left as it was. Decide-and-document. Why: a failed fetch then cannot overwrite the previous
  good bundle with a problem document. curl does overwrite it unless given `--fail`; that is the
  case curl users reach for `--fail` to avoid.
- `D4` — `api --include` beside an `--output` naming a file is refused before sending, exit 2, as
  `--wait` already is. Decide-and-document. Why: `--include` writes the headers together with the
  body, and the file takes the body alone. The alternative was headers on standard output and the
  body in the file, plus a JSON document without `body` under `--json`. That adds two shapes to
  `AC-CLI-006.7` for a combination nobody has asked for. `--verbose` already puts the headers on
  standard error.
- `D5` — After `--wait`, the file takes the long-running operation's `result` as the JSON
  document `--json` writes. The host's body there is the whole operation, with its state and id,
  and the result has no bytes of its own. Decide-and-document. Why: the file should hold what the
  command answers, which is the result (`AC-CLI-008.2`). Writing the operation instead would make
  the file differ from what standard output shows.
- `D6` — An error answer whose body is neither JSON nor text keeps its empty message, and
  `"body": null` under `api --include --json`. Ratified: amendment 1, answer 2.

### Reviewer's questions

1. (b) D2 leaves standard output empty under `--json --output <file>` on a success. Does a script
   that reads standard output on exit 0 need more than the file? OUTCOME: shipped as D2; open to
   the reviewer on the pull request.
2. (b) D3 never writes the file on an error. Does anyone want curl's default, the error body in the
   file? OUTCOME: shipped as D3; open to the reviewer on the pull request.

---

## Full design

**Reading** (`Vion.Cli/Http/ApiClient.cs`). Every body is now read with `ReadAsByteArrayAsync`
into `ApiResponse.Body`. A body that is not binary is also read with `ReadAsStringAsync`; the
content is already buffered by `ResponseContentRead`, so the second read decodes it exactly as
before. `ApiResponse.Bytes`, which was set only for a binary body, becomes `Body` plus `IsBinary`.

**Rendering** (`Vion.Cli/Rendering/Renderer.cs`). On a success, after the notices on standard
error, a file named by `--output` is written first. The binary rules — the `--json` refusal, the
terminal refusal, writing to `OutStream` — apply only when no file is named. Every other rendering
follows unchanged. An error never reaches that branch, so the file is untouched (D3).

**The wait** (`Vion.Cli/Http/LongRunningWait.cs`). The `Succeeded` answer clears `Body` along
with `Text`, so the file gets `Json(result)` (D5) rather than the operation's body.

**`api`** (`Vion.Cli/Commands/ApiCommand.cs`). `--include` with `--output <file>` is refused
next to the `--wait` refusal, before the token is resolved (D4).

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

- ADDED AC-CLI-003.10 -> docs/specs/cli.md : WHERE `--output` names a file THE SYSTEM SHALL write to it a successful answer's body byte for byte as it arrived, whatever its media type and under `--json` too, or after `--wait` the long-running operation's `result` as JSON, and SHALL write none of it to standard output.
- ADDED AC-CLI-003.11 -> docs/specs/cli.md : IF the API answers an error and `--output` names a file THEN THE SYSTEM SHALL report the error as without `--output` and leave the file as it was.
- MODIFIED AC-CLI-003.7 -> docs/specs/cli.md : WHEN a successful answer carries a media type that is neither `text/*` nor JSON and `--output` is absent or `-` THE SYSTEM SHALL write its body byte for byte to standard output.
- MODIFIED AC-CLI-003.9 -> docs/specs/cli.md : IF a successful answer of a media type neither `text/*` nor JSON comes back under `--json` and `--output` names no file THEN THE SYSTEM SHALL write none of its body, report the refusal as the error object naming the media type and `--json`, and exit 2.
- MODIFIED AC-CLI-003.1 -> docs/specs/cli.md : WHERE `--json` is given THE SYSTEM SHALL write exactly one JSON document to standard output, the response body, an object with an `error` member, or under `api --include` an object with `status`, `headers` and `body`, or, on a watch, one JSON document per line, or none where a successful answer went to the file `--output` names, and every notice to standard error.
- MODIFIED AC-CLI-006.7 -> docs/specs/cli.md : WHERE `api` is given `--include` THE SYSTEM SHALL write the answer's status and headers to standard output before the body in table mode, and under `--json` one object with `status`, `headers` and `body` whatever the status, SHALL refuse `--wait` or an `--output` naming a file beside it with exit 2 before sending, and SHALL refuse a successful answer of a media type neither `text/*` nor JSON with exit 2, writing none of the answer.

---

## Tasks

> One-commit tasks, each tagged with ≥1 AC id. Ephemeral — they live and die with this change doc.
> Plain list, no checkboxes — the PR's per-task commits are the completion record.

- `T-001` (`AC-CLI-003.10`, `AC-CLI-003.11`, `AC-CLI-003.7`, `AC-CLI-003.9`, `AC-CLI-003.1`, `AC-CLI-006.7`): every body kept as bytes, a named file written first, the `--include` refusal, the tests and the help snapshot.
- `T-002`: distill into `cli.md`, archive this doc.
