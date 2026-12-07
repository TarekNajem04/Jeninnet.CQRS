# Parity matrix checker

`extract-matrix.ps1` audits the maintained parity matrix, its gap register, and the task ledger.
It understands the current matrix shape: the same-shape table (92 rows), the transport table
(19 rows), and the adjacent-platform table (30 rows). Every row is identified by a section and a
number, for example `S1:62`, `S2:13`, or `S3:29`.

A row marked `●` is shipped. Every `◐`, `○`, or `—` row must be referenced by at least one task's
`Matrix rows` column in the task ledger; an uncovered row fails the script. A task that is
process-only rather than a product capability uses `—` in the same column.

The authoritative matrix, gap register, and task ledger are maintainer-only files and are not part
of the public snapshot. Supply their paths explicitly when running the audit.

## Usage

```powershell
pwsh ./scripts/parity/extract-matrix.ps1 `
  -MatrixPath <matrix.md> `
  -IndexPath <task-ledger.md> `
  -GapRegisterPath <gap-register.md>

pwsh ./scripts/parity/extract-matrix.ps1 -SelfTest
```

The self-test builds all fixtures in a temporary folder. It checks the three table shapes, a fully
covered matrix, a deliberately uncovered row (including the process exit code), an out-of-range
reference, a `TASK`-owned boundary row, a stale summary count, a stale support-share percentage,
and a ledger without the `Matrix rows` column.

## Options

| Option | Default | Purpose |
|---|---|---|
| `-MatrixPath` | none (required for an audit) | Matrix to audit |
| `-IndexPath` | none (required for an audit) | Maintainer task ledger |
| `-GapRegisterPath` | none (required for an audit) | Maintainer gap register |
| `-ExpectedSameShapeRows` | `92` | Same-shape table row count (`-ExpectedRows` is an alias) |
| `-ExpectedTransportRows` | `19` | Transport table row count |
| `-ExpectedAdjacentRows` | `30` | Adjacent-platform table row count |
| `-SelfTest` | off | Run the fixture tests instead of the repository audit |

Exit code `0` means every row is shipped or owned; `1` means at least one non-`●` row is
uncovered, a reference is invalid, or the matrix and ledger disagree.

## Task ledger contract

The checker reads columns by name, so column order may change. The required columns are `Task`,
`Title`, `Group`, `Priority`, `Status`, `Decision`, `Matrix rows`, and `Notes`. Supported decisions
are `SHIP`, `NEXT`, `TASK`, `ADR-BOUNDARY`, `RE-RUN`, `FINISH`, `EXTERNAL`, `POST-1.0`, and
`DONE / POST-1.0`. Supported gap-register statuses are `DONE`, `TASK`, `ADR`, `POST-1.0`,
`RE-RUN`, `EXTERNAL`, `FINISH`, and `NEXT`.

The checker also verifies:

- the summary counts and decision counts match the task rows;
- the support-share table matches the computed same-shape score (`●` = 1, `◐` = 0.5);
- every gap-register task exists in the ledger and its status agrees with the ledger decision;
- every open task appears in the gap register;
- a `○`/`—` row is not owned only by done tasks (a combined row may have a shipped half and an
  open half).

## CI

CI runs `extract-matrix.ps1 -SelfTest` on pull requests and the nightly schedule. The repository
audit is a maintainer gate because its inputs are local-only; run it before a release decision and
record the output with the release evidence.
