---
name: "speckit-verify"
description: "QA acceptance step (team custom, step 8): turn spec.md acceptance scenarios and contracts/ into acceptance tests, run them, and write specs/NNN/qa-report.md with a Go/No-Go verdict. Run after speckit-implement. QA role only."
argument-hint: "Optional focus, e.g. 'only US1' or 'rerun failed'"
compatibility: "Requires spec-kit project structure with .specify/ directory"
metadata:
  author: "skillhub-team"
user-invocable: true
disable-model-invocation: true
---

## User Input

```text
$ARGUMENTS
```

You **MUST** consider the user input before proceeding (if not empty).

## Role check

Read `ROLE.local.md`. If the role is not `qa`, stop and tell the user this step belongs to QA (constitution, Workflow & Gates step 8); continue only if the user explicitly confirms.

## Steps

1. **Locate the feature.** Run `.specify/scripts/powershell/check-prerequisites.ps1 -Json -RequireSpec -RequireTasks -IncludeTasks` once from the repo root and parse `FEATURE_DIR` and `AVAILABLE_DOCS`. If it fails because you are not on the feature branch, ask the user for the feature directory and set `$env:SPECIFY_FEATURE_DIRECTORY` to it, then rerun.

2. **Load the single source of truth.** Read, from `FEATURE_DIR`: `spec.md` (required), `contracts/` and `quickstart.md` (if present), `tasks.md`, and any `checklists/*.md`. Also read `.specify/memory/constitution.md`. Do **not** derive expected behaviour from `src/` — the spec and contracts define what is correct; the code is what is under test.

3. **Build the traceability list.** Give every item an ID: each Acceptance Scenario (`US<n>-AS<m>`), each `FR-xxx`, each `SC-xxx`, each Edge Case, and each contract item (command / endpoint / error code).

4. **Write or update acceptance tests** under `tests/acceptance/` (and `tests/e2e/` for end-to-end flows), in C# with xUnit (Reqnroll for Gherkin where it helps). One test per scenario, named after its ID. Add negative and boundary cases from Edge Cases and contracts. You **MUST NOT** edit anything under `src/`; if the code is untestable without a change, record it as a defect.

5. **Run the tests** (`dotnet test` on the acceptance/e2e projects, plus the steps in `quickstart.md`). Capture the real command output.

6. **Write `FEATURE_DIR/qa-report.md`** from `.specify/templates/qa-report-template.md`:
   - Every traceability ID appears in a table with status 通過 / 失敗 / 未測. Anything not actually executed is 未測 — never write 通過 without evidence.
   - Each failure becomes a defect: 標題／重現步驟／預期結果／實際結果／嚴重度.
   - Verdict: **No-Go** if any Critical/High defect is open or any P1 scenario is 失敗/未測; **Conditional Go** if only Medium/Low remain (list them for PM); otherwise **Go**.

7. **Report** to the user: verdict, pass/fail/untested counts, open Critical/High defects, and the report path. If `ROLE.local.md` names a reply folder, also write this summary there.
