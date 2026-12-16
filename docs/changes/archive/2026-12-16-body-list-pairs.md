---
slug: body-list-pairs
status: archived
blocked-on: none           # for parked docs: what's blocking + ref
areas: CLI
author: the software-packages vion-cli session, for Jonas Bertsch
created: 2026-12-16
updated: 2026-12-16
supersedes: none           # path of a superseded change doc, or none
---

# A list in a JSON body: `key[]=value`, repeated

> Change doc — one in-flight change. The `Spec delta` below is distilled into the current-truth
> pages under `docs/specs/` in the implementation PR, then this doc is archived
> (`spec-change.ps1 archive <slug>`). Process: `docs/spec-process.md`. Never put change narrative
> inline in a spec page — it lives here.

## At a glance

### Summary

`vion` sets a list in a JSON body from the command line: `-f edgeGatewayIds[]=<id>`, repeated, adds
one value each time, as GitHub's command line writes it. Until now `-f` and `-F` set no list, so a body
holding a list of texts or ids needed a JSON document even for one value. It is one rule for every
operation's JSON body, `api`'s included. Source: the cross-repo spec
`architecture/specs/in-flight/2026-12-15-software-packages.md` § 15, question 21 (Jonas, 2026-12-16).

### Spec implications

`cli.md` § A call on the wire gains three criteria and rewords one. `AC-CLI-002.9` states the
dotted-key rule, which no criterion stated until now. `AC-CLI-002.10` is the list rule.
`AC-CLI-002.11` is the refusal of a misplaced `[]`, of a key given both with `[]` and without, and of
a list's name used as an object by a dotted key.
`AC-CLI-002.1` says "`--input` and the pairs", not "or": the two have always been combined.
In § The written commands, `AC-CLI-006.5` says that `api`'s JSON body is built as a derived command
builds it, and that a `GET`'s query takes each key as given. `AC-CLI-002.7`, the multipart body, is
unchanged, and a new test pins that a `[]` key stays a part name as given. The help snapshot moves
with the `-f` and `-F` descriptions.

### Decisions

- `D1` — One rule for every operation's JSON body, `api`'s included. Ratified: question 21.
- `D2` — `[]` only at the end of a key. A key with `[]` anywhere else is refused, exit 2, naming the
  pair; a list of objects stays a document (`--input`). Ratified: the brief, constraint 2.
- `D3` — A list key replaces what `--input`'s document holds at its leaf, as a dotted pair does: the
  first `[]` pair for a key starts a new list, the next ones append. Ratified: the brief, constraint 3;
  spec § 15.
- `D4` — The same key given with `[]` and without in one command is refused, exit 2, naming the key.
  Ratified: the brief, constraint 4.
- `D5` — A list keeps the order its values have on the command line, across `-f` and `-F`.
  Ratified: the brief, constraint 5. The hedge held: each pair's token is placed by its position
  among `ParseResult.Tokens`, found by reference. A consequence: every pair is applied in
  command-line order, not only a list's. A scalar key given twice now takes the value given last;
  until now a `-F` pair won over an `-f` pair whatever their order. Ratified: amendment 1, answer 2
  (Jonas, 2026-12-16), last-wins kept.
- `D6` — No syntax for an empty list; `--input` gives one. Ratified: the brief, constraint 6.
- `D7` — The help text. The derived JSON-body commands and `api` share one `-f` and one `-F` instance,
  whose descriptions say that `[]` appends "in a JSON body". A multipart command gets an `-f` instance
  of its own, as it already had for `-F`: "A text part: key=value, the key as given."
  Decide-and-document, and a stated deviation from the brief's letter. The brief asks for the JSON
  body's own `-f` instance and leaves `api` with today's text, because `api`'s `GET` sends a query.
  But `api` shares its `-F` with the JSON-body commands too, so that reading leaves `api`'s `-f` and
  `-F` saying different things, or needs a fourth instance for `api` alone. The words "in a JSON body"
  keep `api`'s help true on `GET`, and its `POST` does take a list (D1).
- `D8` — Left alone: a multipart body sends each pair as a text part under the key as given, and a
  `GET` through `api` sends each pair as a query parameter under the key as given (`tags%5B%5D=north`).
  Ratified: the brief, Scope.
- `D9` — A list's name used as an object too, by a dotted key reaching through it, is refused, exit 2,
  naming the list's key, as D4 refuses a key given with `[]` and without: in either order, at any
  depth (`-f a[]=1 -f a.b=2`, `-f a.b=2 -f a[]=1`, `-f x.a[]=1 -f x.a.b[]=2`). Ratified: amendment 1,
  answer 3 (Jonas, 2026-12-16).

### Reviewer's questions

1. (b) D7: is "in a JSON body" on `api`'s `-f` and `-F` the right fix? The alternative is a separate
   pair of instances for `api` that do not mention `[]`, so the list rule would be undocumented in
   `api`'s help. OUTCOME: accepted as shipped — amendment 1, answer 1 (Jonas, 2026-12-16).
2. (b) D5: a scalar key given twice now takes the last value given, where before `-F` won over `-f`.
   Should it instead be refused, like D4? OUTCOME: accepted, last-wins kept — amendment 1, answer 2
   (Jonas, 2026-12-16).

3. (c) Review note 2: `-f a[]=1 -f a.b=2 -f a[]=3` sent `{"a":[3]}`, the dotted pair replacing the
   list. Refuse it? OUTCOME: changed — refused, D9; amendment 1, answer 3 (Jonas, 2026-12-16).

---

## Full design

**Reading the pairs** (`Vion.Cli/Commands/GlobalOptions.cs`, `BodyOptions.Read`). `BodyValues` holds
the pairs as one list of `BodyPair(Text, Typed)` in command-line order. Each value comes from its
option result's tokens and is sorted by the index of the same `Token` instance in
`ParseResult.Tokens`. The tokens are compared by reference, because two pairs can read alike.
`RawFields` and `Fields` stay on the record as filtered views, so the multipart body and `api`'s `GET`
query keep today's order, `-f` before `-F` (D8). `ForMultipart` yields `PartRawField` in place of
`RawField` (D7).

**Building the body** (`Vion.Cli/Http/BodyInput.cs`, `BuildJson`). Each pair is first read into a
`JsonMember`, its dotted path and whether it is a list. A key ending in `[]` drops it. `[]` left
anywhere in the path refuses the pair, and so does an empty path (D2). A path given both as a list and
as a value refuses the key (D4), and so does a list path that another pair's dotted path runs through
(D9). The refusals are `UsageException`, exit 2, before any request. Then
the pairs are set in order. A list member's first pair, tracked by path, puts a new `JsonArray` at the
leaf, and each later pair appends to it (D3). A list member that a later plain pair on a shorter
path has replaced starts a new list, following the dotted rule "a member of another shape is
replaced".

---

## Drift checkpoints

> One line per divergence discovered during implementation:
> `YYYY-MM-DD: <what changed and why>`. Never inline in a spec page. A checkpoint that fixes a
> CLASS bug states the sibling sweep (done / N/A / handed off).

- 2026-12-16: amendment 1 answer 3 — a dotted key through a list's name is refused (D9) where the
  first round replaced the list silently. Sibling sweep: N/A — the scalar-then-object case (`-f a=1
  -f a.b=2`) is today's dotted replace rule, outside the amendment.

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

- MODIFIED AC-CLI-002.1 -> docs/specs/cli.md : WHEN a derived command runs THE SYSTEM SHALL send the operation's method to its path with each path parameter substituted and each given query option appended, and the JSON body built from `--input` and the `-f` and `-F` pairs.
- ADDED AC-CLI-002.9 -> docs/specs/cli.md : THE SYSTEM SHALL set each `-f` and `-F` pair of a JSON body on the `--input` document, or on an empty object without one, as the member its key names, `-f`'s value a string and `-F`'s typed, a dotted key naming a member of a nested object that is created where the document has none, and replacing what the document holds there.
- ADDED AC-CLI-002.10 -> docs/specs/cli.md : THE SYSTEM SHALL take a JSON-body pair whose key ends in `[]` as one value of a list under the key without `[]`, nesting as a dotted key does, the first such pair for a key replacing what the `--input` document holds there with a new list and each next one appending to it, in the order the pairs stand on the command line across `-f` and `-F`.
- ADDED AC-CLI-002.11 -> docs/specs/cli.md : IF a JSON-body pair's key holds `[]` anywhere but at its end, or one command gives a key both with `[]` and without, THEN THE SYSTEM SHALL refuse before sending, naming the pair or the key, and exit 2.
- MODIFIED AC-CLI-002.11 -> docs/specs/cli.md : IF a JSON-body pair's key holds `[]` anywhere but at its end, or one command gives a key both with `[]` and without, or both with `[]` and as an object a dotted key reaches through, THEN THE SYSTEM SHALL refuse before sending, naming the pair or the key, and exit 2.
- MODIFIED AC-CLI-006.5 -> docs/specs/cli.md : WHEN `api <METHOD> <path>` runs THE SYSTEM SHALL send that request to the environment's API with the resolved token, the `-f` and `-F` pairs as the query on `GET`, each key as given, and otherwise as the JSON body a derived command builds from them, the write-safety headers and refusals of the operation whose template the path matches, and render the answer as any command's.

---

## Tasks

> One-commit tasks, each tagged with ≥1 AC id. Ephemeral — they live and die with this change doc.
> Plain list, no checkboxes — the PR's per-task commits are the completion record.

- `T-001` (`AC-CLI-002.9`, `AC-CLI-002.10`, `AC-CLI-002.11`, `AC-CLI-006.5`, `AC-CLI-002.1`): the pairs in command-line order, the list rule and its refusals, the multipart `-f` instance, the tests.
- `T-002`: the help snapshot, regenerated by `scripts/derive.ps1`.
- `T-003`: distill into `cli.md`, archive this doc.
- `T-004` (`AC-CLI-002.11`): amendment 1 — refuse a list's name used as an object (D9), record answers 1 and 2.
